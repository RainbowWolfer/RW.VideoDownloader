using CommunityToolkit.Mvvm.ComponentModel;
using RW.Common.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace RW.VideoDownloader.Core.Models;

public enum DownloadTaskStatus {
	Queued,
	Downloading,
	PostProcessing,
	Completed,
	Failed,
	Canceled
}

/// <summary>
/// 下载队列任务项（可绑定到 UI 列表并支持持久化）。
/// 放在零 UI 依赖的 Core 层：继承 CommunityToolkit.Mvvm 的 ObservableObject 即可同时被 UI 绑定与单元测试复用。
/// </summary>
public sealed partial class DownloadTaskItem : ObservableObject {
	private const int MaxLogLines = 500;
	private readonly Lock logLock = new();
	private readonly Queue<string> logLines = new();

	public string TaskId { get; init; } = Guid.NewGuid().ToString("N");
	public string Url { get; init; } = string.Empty;
	public string? ThumbnailUrl { get; init; }
	public string SaveDirectory { get; init; } = string.Empty;
	public string OutputTemplate { get; init; } = AppSettingsModel.DefaultFileNameTemplate;
	public QualityPresetKind Preset { get; init; } = QualityPresetKind.BestMp4;
	public string? CustomFormatId { get; init; }
	public string QualityBadge { get; init; } = "最佳";
	public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

	[ObservableProperty]
	private string title = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StatusText))]
	[NotifyPropertyChangedFor(nameof(IsActive))]
	[NotifyPropertyChangedFor(nameof(IsRunning))]
	[NotifyPropertyChangedFor(nameof(CanCancel))]
	[NotifyPropertyChangedFor(nameof(CanRetry))]
	[NotifyPropertyChangedFor(nameof(CanOpenLocation))]
	[NotifyPropertyChangedFor(nameof(IsIndeterminateProgress))]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private DownloadTaskStatus status = DownloadTaskStatus.Queued;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsIndeterminateProgress))]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private double progressPercent;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private long downloadedBytes;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsIndeterminateProgress))]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private long? totalBytes;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private double? speedBytesPerSec;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private double? etaSeconds;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private int currentStreamIndex;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private string statusDetail = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanOpenLocation))]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private string? outputFilePath;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ProgressSummaryText))]
	private string? errorMessage;

	[ObservableProperty]
	private DateTimeOffset? completedAt;

	public bool IsRunning => Status is DownloadTaskStatus.Downloading or DownloadTaskStatus.PostProcessing;
	public bool IsActive => Status is DownloadTaskStatus.Queued or DownloadTaskStatus.Downloading or DownloadTaskStatus.PostProcessing;
	public bool CanCancel => IsActive;
	public bool CanRetry => Status is DownloadTaskStatus.Failed or DownloadTaskStatus.Canceled;
	public bool CanOpenLocation => Status == DownloadTaskStatus.Completed || (OutputFilePath.IsNotBlank() && File.Exists(OutputFilePath));

	/// <summary>
	/// 严格受控的 ProgressBar 不确定动画门控：仅在活跃后处理或尚未拿到总字节数时为 true。
	/// </summary>
	public bool IsIndeterminateProgress =>
		Status == DownloadTaskStatus.PostProcessing ||
		(Status == DownloadTaskStatus.Downloading && TotalBytes is null && ProgressPercent <= 0.01);

	public string StatusText => Status switch {
		DownloadTaskStatus.Queued => "排队中",
		DownloadTaskStatus.Downloading => "下载中",
		DownloadTaskStatus.PostProcessing => "合成处理中",
		DownloadTaskStatus.Completed => "已完成",
		DownloadTaskStatus.Failed => "失败",
		DownloadTaskStatus.Canceled => "已取消",
		_ => "未知"
	};

	public string ProgressSummaryText {
		get {
			switch (Status) {
				case DownloadTaskStatus.Queued:
					return $"等待调度 · 保存至 {SaveDirectory}";
				case DownloadTaskStatus.Downloading:
					List<string> parts = [];
					if (CurrentStreamIndex >= 2) {
						parts.Add($"分流 {CurrentStreamIndex}（音频/附加流）");
					}
					if (TotalBytes is > 0) {
						parts.Add($"{ProgressPercent:0.0}%");
						parts.Add($"{DownloadedBytes.FileSizeToString()} / {TotalBytes.Value.FileSizeToString()}");
					} else if (ProgressPercent > 0.01) {
						parts.Add($"{ProgressPercent:0.0}%");
						if (DownloadedBytes > 0) {
							parts.Add($"已下载 {DownloadedBytes.FileSizeToString()}");
						}
					} else if (DownloadedBytes > 0) {
						parts.Add($"已下载 {DownloadedBytes.FileSizeToString()}");
					} else {
						parts.Add("正在连接并获取分流...");
					}
					if (SpeedBytesPerSec is > 0) {
						parts.Add($"{((long)SpeedBytesPerSec.Value).FileSizeToString()}/s");
					}
					if (EtaSeconds is > 0) {
						parts.Add($"剩余 {MediaParseResult.FormatDuration(EtaSeconds)}");
					}
					return string.Join(" · ", parts);
				case DownloadTaskStatus.PostProcessing:
					return StatusDetail.IsNotBlank()
						? $"正在使用 ffmpeg {StatusDetail}..."
						: "正在合成音视频 / 后处理...";
				case DownloadTaskStatus.Completed:
					long finalSize = TotalBytes ?? DownloadedBytes;
					if (finalSize <= 0 && OutputFilePath.IsNotBlank() && File.Exists(OutputFilePath)) {
						try {
							finalSize = new FileInfo(OutputFilePath).Length;
						} catch (Exception ex) {
							System.Diagnostics.Debug.WriteLine(ex);
						}
					}
					string sizePrefix = finalSize > 0 ? $"{finalSize.FileSizeToString()} · " : string.Empty;
					string targetText = OutputFilePath.IsNotBlank() ? OutputFilePath : SaveDirectory;
					return $"{sizePrefix}已保存至 {targetText}";
				case DownloadTaskStatus.Failed:
					return ErrorMessage.IsNotBlank() ? ErrorMessage : "下载失败，请查看日志排查";
				case DownloadTaskStatus.Canceled:
					return StatusDetail.IsNotBlank() ? StatusDetail : "任务已取消，可点击重试断点续传";
				default:
					return string.Empty;
			}
		}
	}

	public void AppendLog(string line) {
		if (line.IsBlank()) {
			return;
		}
		lock (logLock) {
			if (logLines.Count >= MaxLogLines) {
				_ = logLines.Dequeue();
			}
			logLines.Enqueue(line);
		}
	}

	public void ClearLogs() {
		lock (logLock) {
			logLines.Clear();
		}
	}

	public string GetLogSnapshot() {
		lock (logLock) {
			return string.Join(Environment.NewLine, logLines);
		}
	}

	public DownloadTaskRecord ToRecord() => new() {
		TaskId = TaskId,
		Url = Url,
		Title = Title,
		ThumbnailUrl = ThumbnailUrl,
		SaveDirectory = SaveDirectory,
		OutputTemplate = OutputTemplate,
		Preset = Preset,
		CustomFormatId = CustomFormatId,
		QualityBadge = QualityBadge,
		Status = Status,
		ProgressPercent = ProgressPercent,
		DownloadedBytes = DownloadedBytes,
		TotalBytes = TotalBytes,
		OutputFilePath = OutputFilePath,
		ErrorMessage = ErrorMessage,
		StatusDetail = StatusDetail,
		CreatedAt = CreatedAt,
		CompletedAt = CompletedAt
	};

	public static DownloadTaskItem FromRecord(DownloadTaskRecord record) {
		DownloadTaskStatus restoredStatus = record.Status;
		string detail = record.StatusDetail;
		if (restoredStatus is DownloadTaskStatus.Queued or DownloadTaskStatus.Downloading or DownloadTaskStatus.PostProcessing) {
			restoredStatus = DownloadTaskStatus.Canceled;
			detail = "上次退出时未完成，可点击重试断点续传";
		}

		return new DownloadTaskItem {
			TaskId = record.TaskId.IsNotBlank() ? record.TaskId : Guid.NewGuid().ToString("N"),
			Url = record.Url,
			Title = record.Title,
			ThumbnailUrl = record.ThumbnailUrl,
			SaveDirectory = record.SaveDirectory,
			OutputTemplate = record.OutputTemplate.IsNotBlank() ? record.OutputTemplate : AppSettingsModel.DefaultFileNameTemplate,
			Preset = record.Preset,
			CustomFormatId = record.CustomFormatId,
			QualityBadge = record.QualityBadge.IsNotBlank() ? record.QualityBadge : QualityPresetOption.GetByKind(record.Preset).BadgeText,
			Status = restoredStatus,
			ProgressPercent = record.ProgressPercent,
			DownloadedBytes = record.DownloadedBytes,
			TotalBytes = record.TotalBytes,
			OutputFilePath = record.OutputFilePath,
			ErrorMessage = record.ErrorMessage,
			StatusDetail = detail,
			CreatedAt = record.CreatedAt,
			CompletedAt = record.CompletedAt
		};
	}
}

public sealed class DownloadTaskRecord {
	public string TaskId { get; set; } = string.Empty;
	public string Url { get; set; } = string.Empty;
	public string Title { get; set; } = string.Empty;
	public string? ThumbnailUrl { get; set; }
	public string SaveDirectory { get; set; } = string.Empty;
	public string OutputTemplate { get; set; } = AppSettingsModel.DefaultFileNameTemplate;
	public QualityPresetKind Preset { get; set; } = QualityPresetKind.BestMp4;
	public string? CustomFormatId { get; set; }
	public string QualityBadge { get; set; } = "最佳";
	public DownloadTaskStatus Status { get; set; } = DownloadTaskStatus.Queued;
	public double ProgressPercent { get; set; }
	public long DownloadedBytes { get; set; }
	public long? TotalBytes { get; set; }
	public string? OutputFilePath { get; set; }
	public string? ErrorMessage { get; set; }
	public string StatusDetail { get; set; } = string.Empty;
	public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
	public DateTimeOffset? CompletedAt { get; set; }
}
