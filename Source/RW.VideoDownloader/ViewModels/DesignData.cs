using Avalonia.Controls;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using RW.VideoDownloader.ViewModels.Dialogs;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels;

/// <summary>
/// 设计器预览专用示例数据（对应 WPF 中配合 d:DataContext 使用的设计时 ViewModel）。
/// 原理说明：Avalonia XAML 编译器会把 Design.DataContext 包装在 Design.IsDesignMode 条件内，
/// 正常运行时不会访问本类，因此零运行时开销。
/// </summary>
public static class DesignData {
	private sealed class DesignInteractionService : IWindowInteractionService {
		public Task<string?> PickFolderAsync(string title, string? initialPath = null, Window? owner = null) => Task.FromResult<string?>(null);
		public Task<string?> PickFileAsync(string title, IReadOnlyList<string>? extensions = null, Window? owner = null) => Task.FromResult<string?>(null);
		public Task<string?> GetClipboardTextAsync() => Task.FromResult<string?>(null);
		public Task SetClipboardTextAsync(string text) => Task.CompletedTask;
		public Task<PlaylistSelectionResult?> ShowPlaylistDialogAsync(MediaParseResult playlist) => Task.FromResult<PlaylistSelectionResult?>(null);
		public Task<bool> ShowSettingsDialogAsync() => Task.FromResult(false);
		public Task ShowTaskLogDialogAsync(DownloadTaskItem task) => Task.CompletedTask;
		public Task<ConfirmDialogChoice> ShowConfirmDialogAsync(
			string title,
			string message,
			string primaryText,
			string cancelText = "取消",
			string? secondaryText = null,
			bool isPrimaryDanger = false) => Task.FromResult(ConfirmDialogChoice.Canceled);
	}

	private static readonly DesignInteractionService StubService = new();

	static DesignData() {
		// 仅在 IDE 设计器进程中隔离目录，确保预览器绝不触碰用户真实的 %LOCALAPPDATA% 配置与队列
		if (Design.IsDesignMode) {
			FolderConfig.UseCustomRootForTesting(Path.Combine(Path.GetTempPath(), "RW.VideoDownloader.DesignTime"));
		}
	}

	public static MainWindowViewModel MainWindow { get; } = CreateMainWindow();

	public static SettingsDialogViewModel SettingsDialog { get; } = CreateSettingsDialog();

	public static PlaylistSelectDialogViewModel PlaylistSelectDialog { get; } = CreatePlaylistSelectDialog();

	public static TaskLogDialogViewModel TaskLogDialog { get; } = CreateTaskLogDialog();

	public static ConfirmDialogViewModel ConfirmDialog { get; } = CreateConfirmDialog();

	private static MainWindowViewModel CreateMainWindow() {
		DownloadQueueService queue = DownloadQueueService.Instance;
		if (queue.Tasks.Count == 0) {
			queue.Tasks.Add(new DownloadTaskItem {
				Title = "正在下载的 1080p 演示视频 — Avalonia 12 跨平台实践",
				Url = "https://www.youtube.com/watch?v=demo1",
				SaveDirectory = @"C:\Users\Demo\Downloads",
				QualityBadge = "1080p",
				Status = DownloadTaskStatus.Downloading,
				ProgressPercent = 64.2,
				DownloadedBytes = 67_318_579,
				TotalBytes = 104_857_600,
				SpeedBytesPerSec = 9_227_468,
				EtaSeconds = 4
			});
			queue.Tasks.Add(new DownloadTaskItem {
				Title = "音视频合成示例 — 正在使用 ffmpeg 封装 MP4",
				Url = "https://www.bilibili.com/video/BV1demo2",
				SaveDirectory = @"C:\Users\Demo\Downloads",
				QualityBadge = "4K",
				Status = DownloadTaskStatus.PostProcessing,
				ProgressPercent = 100,
				StatusDetail = "合并音视频"
			});
			queue.Tasks.Add(new DownloadTaskItem {
				Title = "已完成示例视频 — 【官方 MV】",
				Url = "https://www.bilibili.com/video/BV1GJ411x7h7",
				SaveDirectory = @"C:\Users\Demo\Downloads",
				OutputFilePath = @"C:\Users\Demo\Downloads\Sample.mp4",
				QualityBadge = "720p",
				Status = DownloadTaskStatus.Completed,
				ProgressPercent = 100,
				TotalBytes = 13_232_638
			});
			queue.Tasks.Add(new DownloadTaskItem {
				Title = "需要登录权限的示例视频",
				Url = "https://www.youtube.com/watch?v=demo4",
				SaveDirectory = @"C:\Users\Demo\Downloads",
				QualityBadge = "最佳",
				Status = DownloadTaskStatus.Failed,
				ErrorMessage = "该视频需要登录验证，请在「设置」中启用 Firefox Cookies 或导入 cookies.txt"
			});
		}

		return new MainWindowViewModel(StubService) {
			YtDlpAvailable = true,
			YtDlpVersionText = "yt-dlp 2026.12.12",
			FfmpegAvailable = true,
			FfmpegVersionText = "ffmpeg N-130332",
			IsProxyEnabled = true,
			ProxyBadgeText = "系统代理",
			UrlInput = "https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLdemo123",
			SaveDirectory = @"C:\Users\Demo\Downloads",
			CanExpandAssociatedPlaylist = true,
			ParsedMedia = new MediaParseResult {
				IsPlaylist = false,
				Id = "BV1GJ411x7h7",
				Title = "【示例预览】Avalonia 12 + .NET 10 跨平台视频下载器",
				Uploader = "RainbowWolfer",
				DurationSeconds = 212,
				OriginalUrl = "https://www.bilibili.com/video/BV1GJ411x7h7"
			}
		};
	}

	private static SettingsDialogViewModel CreateSettingsDialog() => new(null, StubService) {
		ProxyTestResult = "✓ GitHub: HTTP 200 (412 ms)   |   ✓ YouTube: HTTP 204 (268 ms)"
	};

	private static PlaylistSelectDialogViewModel CreatePlaylistSelectDialog() {
		MediaParseResult playlist = new() {
			IsPlaylist = true,
			Title = "C# 与 Avalonia 跨平台开发实战合集",
			Entries = [
				new PlaylistEntryItem { Index = 1, Id = "p1", Title = "第 01 集：搭建无容器精简项目骨架", Url = "https://example.com/1", DurationSeconds = 745 },
				new PlaylistEntryItem { Index = 2, Id = "p2", Title = "第 02 集：Semi.Avalonia 主题与深浅色适配", Url = "https://example.com/2", DurationSeconds = 1120 },
				new PlaylistEntryItem { Index = 3, Id = "p3", Title = "第 03 集：yt-dlp 结构化进度解析与进程树取消", Url = "https://example.com/3", DurationSeconds = 980 },
				new PlaylistEntryItem { Index = 4, Id = "p4", Title = "第 04 集：Inno Setup 7 打包与 Linux 发布", Url = "https://example.com/4", DurationSeconds = 830 }
			]
		};
		return new PlaylistSelectDialogViewModel(playlist, null, StubService);
	}

	private static TaskLogDialogViewModel CreateTaskLogDialog() {
		DownloadTaskItem task = new() {
			Title = "【示例预览】任务输出日志",
			Url = "https://www.bilibili.com/video/BV1GJ411x7h7",
			Status = DownloadTaskStatus.Downloading
		};
		task.AppendLog("[BiliBili] Extracting URL: https://www.bilibili.com/video/BV1GJ411x7h7");
		task.AppendLog("[info] BV1GJ411x7h7: Downloading 1 format(s): 30280");
		task.AppendLog("[download] Destination: C:\\Users\\Demo\\Downloads\\Sample.m4a");
		task.AppendLog("[RW_DL]|downloading|2621440|5408198|NA|1843200|1.5|NA|NA");
		task.AppendLog("[RW_PP]|started|Merger");
		return new TaskLogDialogViewModel(task, null, StubService);
	}

	private static ConfirmDialogViewModel CreateConfirmDialog() => new(
		dialogWindow: null,
		title: "清理残留临时分片",
		message: "检测到该未完成任务在磁盘上留有 2 个临时文件（共 48.6 MB）。是否一并删除这些残留文件？",
		primaryButtonText: "删除分片并移除",
		cancelButtonText: "取消",
		secondaryButtonText: "仅移除记录",
		isPrimaryDanger: true);
}
