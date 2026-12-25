using RW.Common.Helpers;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 全局下载队列与并发调度服务（无容器静态单例）。
/// </summary>
public sealed class DownloadQueueService {
	public static DownloadQueueService Instance { get; } = new();

	private static readonly JsonSerializerOptions SerializerOptions = new() {
		WriteIndented = true,
		PropertyNameCaseInsensitive = true,
		Converters = { new JsonStringEnumConverter() }
	};

	private readonly Lock scheduleLock = new();
	private readonly ConcurrentDictionary<string, CancellationTokenSource> runningCtsMap = new();
	// Core 层不引用 Avalonia 包，通过委托注入 UI 线程派发器（宿主启动时传入 Dispatcher.UIThread.Post）；
	// 单元测试未注入时默认为同步原地执行，解耦后台调度逻辑与 UI 框架。
	private Action<Action> uiPoster = static action => action();
	private bool shuttingDown;

	public ObservableCollection<DownloadTaskItem> Tasks { get; } = [];

	public bool HasActiveTasks => Tasks.Any(t => t.IsActive);

	public int ActiveTaskCount => Tasks.Count(t => t.IsActive);

	public bool HasActiveUrl(string? url) {
		string normalized = NormalizeUrlForComparison(url);
		if (normalized.IsBlank()) {
			return false;
		}
		return Tasks.Any(t => t.IsActive && string.Equals(NormalizeUrlForComparison(t.Url), normalized, StringComparison.OrdinalIgnoreCase));
	}

	private static string NormalizeUrlForComparison(string? url) =>
		url.TrimmedSafeString().TrimEnd('/');

	public event EventHandler? QueueStateChanged;

	private DownloadQueueService() {
	}

	public void ConfigureDispatcher(Action<Action> postToUi) => uiPoster = postToUi;

	public void LoadQueue() {
		string path = FolderConfig.DownloadQueueFilePath;
		if (!File.Exists(path)) {
			return;
		}

		try {
			string json = File.ReadAllText(path);
			List<DownloadTaskRecord>? records = JsonSerializer.Deserialize<List<DownloadTaskRecord>>(json, SerializerOptions);
			if (records is null) {
				return;
			}

			RunOnUi(() => {
				Tasks.Clear();
				foreach (DownloadTaskRecord record in records) {
					Tasks.Add(DownloadTaskItem.FromRecord(record));
				}
				NotifyStateChanged();
			});
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error("加载下载队列历史失败", ex);
		}
	}

	public void SaveQueue() {
		try {
			List<DownloadTaskRecord> snapshot = Tasks.Select(t => t.ToRecord()).ToList();
			string path = FolderConfig.DownloadQueueFilePath;
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir)) {
				_ = Directory.CreateDirectory(dir);
			}
			string tempPath = $"{path}.tmp";
			string json = JsonSerializer.Serialize(snapshot, SerializerOptions);
			File.WriteAllText(tempPath, json);
			File.Move(tempPath, path, overwrite: true);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error("保存下载队列失败", ex);
		}
	}

	public void Enqueue(DownloadTaskItem task) => EnqueueRange([task]);

	public void EnqueueRange(IEnumerable<DownloadTaskItem> items) {
		List<DownloadTaskItem> added = items.ToList();
		if (added.Count == 0) {
			return;
		}

		RunOnUi(() => {
			for (int i = added.Count - 1; i >= 0; i--) {
				Tasks.Insert(0, added[i]);
			}
			SaveQueue();
			NotifyStateChanged();
		});

		SchedulePending();
	}

	public void CancelTask(DownloadTaskItem task) {
		if (runningCtsMap.TryGetValue(task.TaskId, out CancellationTokenSource? cts)) {
			try {
				cts.Cancel();
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		}

		RunOnUi(() => {
			if (task.Status == DownloadTaskStatus.Queued) {
				task.Status = DownloadTaskStatus.Canceled;
				task.SpeedBytesPerSec = null;
				task.EtaSeconds = null;
				task.StatusDetail = "已取消，可点击重试继续下载";
				SaveQueue();
				NotifyStateChanged();
			}
		});
	}

	public void CancelAllActive() {
		List<DownloadTaskItem> active = Tasks.Where(t => t.IsActive).ToList();
		foreach (DownloadTaskItem task in active) {
			CancelTask(task);
		}
	}

	public void RetryTask(DownloadTaskItem task) {
		if (!task.CanRetry) {
			return;
		}

		RunOnUi(() => {
			task.ErrorMessage = null;
			task.StatusDetail = "准备重试（支持断点续传）";
			task.CurrentStreamIndex = 0;
			task.SpeedBytesPerSec = null;
			task.EtaSeconds = null;
			task.Status = DownloadTaskStatus.Queued;
			SaveQueue();
			NotifyStateChanged();
		});

		SchedulePending();
	}

	public void RemoveTask(DownloadTaskItem task, bool deleteResidualTempFiles = false) {
		if (task.IsActive) {
			CancelTask(task);
		}

		if (deleteResidualTempFiles) {
			_ = task.DeleteResidualTempFiles();
		}

		RunOnUi(() => {
			_ = Tasks.Remove(task);
			SaveQueue();
			NotifyStateChanged();
		});
	}

	public int ClearCompleted() {
		int removed = 0;
		RunOnUi(() => {
			List<DownloadTaskItem> completed = Tasks.Where(t => t.Status == DownloadTaskStatus.Completed).ToList();
			foreach (DownloadTaskItem item in completed) {
				if (Tasks.Remove(item)) {
					removed++;
				}
			}
			if (removed > 0) {
				SaveQueue();
				NotifyStateChanged();
			}
		});
		return removed;
	}

	public void Shutdown() {
		shuttingDown = true;
		foreach (KeyValuePair<string, CancellationTokenSource> pair in runningCtsMap) {
			try {
				pair.Value.Cancel();
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		}
		SaveQueue();
	}

	public void SchedulePending() {
		if (shuttingDown) {
			return;
		}

		List<DownloadTaskItem> toStart = [];
		lock (scheduleLock) {
			int maxConcurrent = Math.Clamp(AppSettingsService.Instance.Model.MaxConcurrentDownloads, 1, 5);
			int runningCount = runningCtsMap.Count;
			int availableSlots = maxConcurrent - runningCount;
			if (availableSlots <= 0) {
				return;
			}

			List<DownloadTaskItem> queued = Tasks
				.Where(t => t.Status == DownloadTaskStatus.Queued && !runningCtsMap.ContainsKey(t.TaskId))
				.Reverse()
				.Take(availableSlots)
				.ToList();

			foreach (DownloadTaskItem task in queued) {
				CancellationTokenSource cts = new();
				if (runningCtsMap.TryAdd(task.TaskId, cts)) {
					toStart.Add(task);
				} else {
					cts.Dispose();
				}
			}
		}

		foreach (DownloadTaskItem task in toStart) {
			if (runningCtsMap.TryGetValue(task.TaskId, out CancellationTokenSource? cts)) {
				_ = Task.Run(() => ExecuteTaskAsync(task, cts));
			}
		}
	}

	private sealed class ResolvedPathHolder {
		public string? FilePath { get; set; }
	}

	private async Task ExecuteTaskAsync(DownloadTaskItem task, CancellationTokenSource cts) {
		AppSettingsModel settingsSnapshot = AppSettingsService.Instance.Model.Clone();
		ResolvedPathHolder pathHolder = new();
		string lastErrorText = string.Empty;

		RunOnUi(() => {
			task.ErrorMessage = null;
			task.StatusDetail = string.Empty;
			task.CurrentStreamIndex = 0;
			task.DownloadedBytes = 0;
			task.TotalBytes = null;
			task.ProgressPercent = 0;
			task.SpeedBytesPerSec = null;
			task.EtaSeconds = null;
			task.Status = DownloadTaskStatus.Downloading;
			NotifyStateChanged();
		});

		try {
			ProcessRunResult result = await YtDlpClient.Instance.RunDownloadAsync(
				task,
				settingsSnapshot,
				line => HandleOutputLine(task, line, pathHolder),
				cts.Token);

			if (result.ExitCode == 0) {
				RunOnUi(() => {
					task.ProgressPercent = 100;
					task.SpeedBytesPerSec = null;
					task.EtaSeconds = null;
					if (pathHolder.FilePath.IsNotBlank()) {
						task.OutputFilePath = pathHolder.FilePath;
					}
					task.CompletedAt = DateTimeOffset.Now;
					task.Status = DownloadTaskStatus.Completed;
					SaveQueue();
					NotifyStateChanged();
				});
			} else {
				lastErrorText = YtDlpOutputParser.TranslateFriendlyError(result.StandardError, settingsSnapshot);
				AppLog.Warn($"下载失败 ({result.ExitCode}): {task.Url} | {result.StandardError}");
				RunOnUi(() => {
					task.SpeedBytesPerSec = null;
					task.EtaSeconds = null;
					task.ErrorMessage = lastErrorText;
					task.Status = DownloadTaskStatus.Failed;
					SaveQueue();
					NotifyStateChanged();
				});
			}
		} catch (OperationCanceledException) {
			RunOnUi(() => {
				task.SpeedBytesPerSec = null;
				task.EtaSeconds = null;
				task.StatusDetail = shuttingDown
					? "程序退出时已中止，下次可重试断点续传"
					: "已取消，可点击重试断点续传";
				task.Status = DownloadTaskStatus.Canceled;
				SaveQueue();
				NotifyStateChanged();
			});
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error($"执行下载任务异常: {task.Url}", ex);
			RunOnUi(() => {
				task.SpeedBytesPerSec = null;
				task.EtaSeconds = null;
				task.ErrorMessage = ex.Message;
				task.Status = DownloadTaskStatus.Failed;
				SaveQueue();
				NotifyStateChanged();
			});
		} finally {
			if (runningCtsMap.TryRemove(task.TaskId, out CancellationTokenSource? removed)) {
				removed.Dispose();
			}
			if (!shuttingDown) {
				SchedulePending();
			}
		}
	}

	private void HandleOutputLine(DownloadTaskItem task, string line, ResolvedPathHolder pathHolder) {
		ParsedStructuredLine? parsed = YtDlpOutputParser.TryParseStructuredLine(line);
		if (parsed is null) {
			task.AppendLog(line);
			string trimmedLine = line.TrimStart();
			const string destPrefix = "[download] Destination:";
			if (trimmedLine.StartsWith(destPrefix, StringComparison.OrdinalIgnoreCase)) {
				string destPath = trimmedLine[destPrefix.Length..].Trim();
				task.RegisterDestinationPath(destPath);
				RunOnUi(() => {
					task.CurrentStreamIndex++;
					task.TotalBytes = null;
					task.DownloadedBytes = 0;
					task.ProgressPercent = 0;
				});
			}
			return;
		}

		switch (parsed.Kind) {
			case StructuredLineKind.DownloadProgress:
				RunOnUi(() => {
					if (task.Status != DownloadTaskStatus.Downloading && task.Status != DownloadTaskStatus.PostProcessing) {
						return;
					}
					task.Status = DownloadTaskStatus.Downloading;
					task.DownloadedBytes = Math.Max(0, parsed.DownloadedBytes);
					task.TotalBytes = parsed.TotalBytes;
					if (parsed.TotalBytes is > 0) {
						task.ProgressPercent = Math.Clamp(parsed.DownloadedBytes * 100d / parsed.TotalBytes.Value, 0, 100);
					} else if (parsed.FragmentPercent is not null) {
						task.ProgressPercent = parsed.FragmentPercent.Value;
					}
					task.SpeedBytesPerSec = parsed.SpeedBytesPerSec;
					task.EtaSeconds = parsed.EtaSeconds;
				});
				break;

			case StructuredLineKind.PostProcess:
				task.AppendLog(line);
				RunOnUi(() => {
					if (parsed.Status.Equals("finished", StringComparison.OrdinalIgnoreCase)) {
						task.StatusDetail = "后处理即将完成";
					} else {
						task.Status = DownloadTaskStatus.PostProcessing;
						task.SpeedBytesPerSec = null;
						task.EtaSeconds = null;
						task.StatusDetail = MapPostProcessorName(parsed.PostProcessor);
					}
				});
				break;

			case StructuredLineKind.DoneFilePath:
				if (parsed.FilePath.IsNotBlank()) {
					pathHolder.FilePath = parsed.FilePath;
					task.AppendLog($"已输出文件: {parsed.FilePath}");
				}
				break;
		}
	}

	private static string MapPostProcessorName(string rawName) {
		if (rawName.Contains("Merger", StringComparison.OrdinalIgnoreCase)) {
			return "合并音视频";
		}
		if (rawName.Contains("ExtractAudio", StringComparison.OrdinalIgnoreCase)) {
			return "提取并转换音频";
		}
		if (rawName.Contains("VideoConvert", StringComparison.OrdinalIgnoreCase) || rawName.Contains("VideoRemux", StringComparison.OrdinalIgnoreCase)) {
			return "封装视频容器";
		}
		return "后处理";
	}

	private void RunOnUi(Action action) => uiPoster(action);

	private void NotifyStateChanged() => QueueStateChanged?.Invoke(this, EventArgs.Empty);
}
