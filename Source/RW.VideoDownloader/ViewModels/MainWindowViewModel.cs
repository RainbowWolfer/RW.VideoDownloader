using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using RW.VideoDownloader.ViewModels.Dialogs;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels;

public enum QueueFilterMode {
	All,
	Active,
	Completed,
	Failed
}

/// <summary>
/// 主窗口 ViewModel。
/// 对比 DevExpressMvvm（RW 系列 WPF 模板）：
/// 1. 必须声明为 partial class，让 CommunityToolkit.Mvvm 源生成器在编译期补齐属性与命令代码；
/// 2. [ObservableProperty] 会把字段 xxx 自动生成为公开属性 Xxx（同时触发 PropertyChanged），严禁直接读写带下划线或小写的源字段，应走生成属性；
/// 3. [NotifyPropertyChangedFor(nameof(Computed))] 对应 WPF 中在 setter 里手动调用 RaisePropertyChanged(() =&gt; Computed)；
/// 4. [RelayCommand] 会把 XxxAsync() 自动生成为 XxxCommand（去掉 Async 后缀），对应 DevExpress 的 AsyncCommand / DelegateCommand。
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject {
	private readonly IWindowInteractionService interactionService;
	private CancellationTokenSource? parseCts;
	private CancellationTokenSource? thumbnailCts;
	private CancellationTokenSource? toastCts;
	private CancellationTokenSource? toolCts;

	public IReadOnlyList<QualityPresetOption> QualityPresets { get; } = QualityPresetOption.All;
	public ObservableCollection<DownloadTaskItem> FilteredTasks { get; } = [];
	public ObservableCollection<MediaFormatItem> AvailableFormats { get; } = [];

	[ObservableProperty] private string ytDlpVersionText = "yt-dlp 检测中...";
	[ObservableProperty] private bool ytDlpAvailable;
	[ObservableProperty] private string ffmpegVersionText = "ffmpeg 检测中...";
	[ObservableProperty] private bool ffmpegAvailable;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanOperateToolchain))]
	private bool isToolchainBusy;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(CanOperateToolchain))]
	private bool hasActiveDownloads;

	[ObservableProperty] private string toolchainStatusMessage = string.Empty;
	[ObservableProperty] private double toolchainProgressPercent;
	[ObservableProperty] private bool isToolchainProgressIndeterminate;

	[ObservableProperty] private bool isProxyEnabled;
	[ObservableProperty] private string proxyBadgeText = string.Empty;
	[ObservableProperty] private bool isDarkTheme;

	[ObservableProperty] private string urlInput = string.Empty;
	[ObservableProperty] private bool isParsing;
	[ObservableProperty] private string parseErrorMessage = string.Empty;
	[ObservableProperty] private MediaParseResult? parsedMedia;
	[ObservableProperty] private Bitmap? parsedThumbnail;
	[ObservableProperty] private QualityPresetOption selectedQualityPreset;
	[ObservableProperty] private MediaFormatItem? selectedCustomFormat;
	[ObservableProperty] private string saveDirectory;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsFilterAll))]
	[NotifyPropertyChangedFor(nameof(IsFilterActive))]
	[NotifyPropertyChangedFor(nameof(IsFilterCompleted))]
	[NotifyPropertyChangedFor(nameof(IsFilterFailed))]
	private QueueFilterMode activeFilter = QueueFilterMode.All;

	[ObservableProperty] private int allCount;
	[ObservableProperty] private int activeCount;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(HasCompletedTasks))]
	private int completedCount;

	[ObservableProperty] private int failedCount;
	[ObservableProperty] private bool isFilteredQueueEmpty = true;

	public bool HasCompletedTasks => CompletedCount > 0;

	[ObservableProperty] private string toastMessage = string.Empty;
	[ObservableProperty] private bool isToastVisible;

	public bool CanOperateToolchain => !IsToolchainBusy && !HasActiveDownloads;
	public bool HasSingleVideoParsed => ParsedMedia is { IsPlaylist: false };
	public bool HasPlaylistParsed => ParsedMedia is { IsPlaylist: true };
	public bool ShowCustomFormatPicker => HasSingleVideoParsed && SelectedQualityPreset.Kind == QualityPresetKind.CustomFormat;
	public bool ShowFfmpegMissingHint => HasSingleVideoParsed && SelectedQualityPreset.RequiresFfmpeg && !FfmpegAvailable;

	public bool IsFilterAll => ActiveFilter == QueueFilterMode.All;
	public bool IsFilterActive => ActiveFilter == QueueFilterMode.Active;
	public bool IsFilterCompleted => ActiveFilter == QueueFilterMode.Completed;
	public bool IsFilterFailed => ActiveFilter == QueueFilterMode.Failed;

	public string YtDlpActionText => YtDlpAvailable ? "更新" : "获取";
	public string ToolchainButtonTooltip => HasActiveDownloads
		? "下载队列中仍有活跃任务，请等待完成或取消后再更新工具链"
		: YtDlpAvailable
			? "主动检查并更新 yt-dlp 到最新版本"
			: "下载并安装官方 yt-dlp 到本地工具目录";

	public MainWindowViewModel(IWindowInteractionService interactionService) {
		this.interactionService = interactionService;

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		saveDirectory = settings.DefaultSaveDirectory;
		selectedQualityPreset = QualityPresets.FirstOrDefault(p => p.Kind == settings.DefaultQualityPreset) ?? QualityPresets[0];
		isDarkTheme = settings.ThemeMode == ThemeMode.Dark;
		SyncProxyIndicator(settings);

		DownloadQueueService.Instance.Tasks.CollectionChanged += OnQueueCollectionChanged;
		DownloadQueueService.Instance.QueueStateChanged += OnQueueStateChanged;
		ToolchainService.Instance.StatusChanged += OnToolchainStatusChanged;
		AppSettingsService.Instance.SettingsChanged += OnSettingsChanged;

		RebuildCountsAndFilter();
	}

	public async Task InitializeAsync() {
		await RefreshToolchainStatusAsync();
		if (!YtDlpAvailable) {
			ShowToast("未检测到 yt-dlp，请点击顶栏「获取」按钮自动安装");
		}
	}

	// 源生成器为每个 [ObservableProperty] 自动生成 partial void OnXxxChanged(T value) 钩子，
	// 只需按命名约定实现即可在值变化后联动计算属性或刷新列表（对应 DevExpress 的 changedCallback）。
	partial void OnParsedMediaChanged(MediaParseResult? value) {
		OnPropertyChanged(nameof(HasSingleVideoParsed));
		OnPropertyChanged(nameof(HasPlaylistParsed));
		OnPropertyChanged(nameof(ShowCustomFormatPicker));
		OnPropertyChanged(nameof(ShowFfmpegMissingHint));
	}

	partial void OnSelectedQualityPresetChanged(QualityPresetOption value) {
		OnPropertyChanged(nameof(ShowCustomFormatPicker));
		OnPropertyChanged(nameof(ShowFfmpegMissingHint));
	}

	partial void OnFfmpegAvailableChanged(bool value) => OnPropertyChanged(nameof(ShowFfmpegMissingHint));

	partial void OnYtDlpAvailableChanged(bool value) {
		OnPropertyChanged(nameof(YtDlpActionText));
		OnPropertyChanged(nameof(ToolchainButtonTooltip));
	}

	partial void OnHasActiveDownloadsChanged(bool value) => OnPropertyChanged(nameof(ToolchainButtonTooltip));

	partial void OnActiveFilterChanged(QueueFilterMode value) => RebuildCountsAndFilter();

	private void OnQueueCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildCountsAndFilter();

	private void OnQueueStateChanged(object? sender, EventArgs e) => RebuildCountsAndFilter();

	private void OnToolchainStatusChanged(object? sender, ToolchainStatus status) {
		Dispatcher.UIThread.Post(() => ApplyToolchainStatus(status));
	}

	private void OnSettingsChanged(object? sender, EventArgs e) {
		AppSettingsModel settings = AppSettingsService.Instance.Model;
		SyncProxyIndicator(settings);
		IsDarkTheme = settings.ThemeMode == ThemeMode.Dark;
		if (SaveDirectory.IsBlank()) {
			SaveDirectory = settings.DefaultSaveDirectory;
		}
		_ = RefreshToolchainStatusAsync();
	}

	private void SyncProxyIndicator(AppSettingsModel settings) {
		if (settings.ProxyMode == ProxyMode.Manual && settings.ProxyUrl.IsNotBlank()) {
			IsProxyEnabled = true;
			ProxyBadgeText = $"代理: {settings.ProxyUrl}";
		} else if (settings.ProxyMode == ProxyMode.System) {
			IsProxyEnabled = true;
			ProxyBadgeText = "系统代理";
		} else {
			IsProxyEnabled = false;
			ProxyBadgeText = "直连";
		}
	}

	private void ApplyToolchainStatus(ToolchainStatus status) {
		YtDlpAvailable = status.YtDlpAvailable;
		YtDlpVersionText = status.YtDlpAvailable
			? $"yt-dlp {status.YtDlpVersion}"
			: "yt-dlp 未安装";

		FfmpegAvailable = status.FfmpegAvailable;
		FfmpegVersionText = status.FfmpegAvailable
			? $"ffmpeg {status.FfmpegVersion}"
			: "ffmpeg 未安装";
	}

	private void RebuildCountsAndFilter() {
		ObservableCollection<DownloadTaskItem> all = DownloadQueueService.Instance.Tasks;
		AllCount = all.Count;
		ActiveCount = all.Count(t => t.IsActive);
		CompletedCount = all.Count(t => t.Status == DownloadTaskStatus.Completed);
		FailedCount = all.Count(t => t.Status is DownloadTaskStatus.Failed or DownloadTaskStatus.Canceled);
		HasActiveDownloads = ActiveCount > 0;

		List<DownloadTaskItem> filtered = ActiveFilter switch {
			QueueFilterMode.Active => all.Where(t => t.IsActive).ToList(),
			QueueFilterMode.Completed => all.Where(t => t.Status == DownloadTaskStatus.Completed).ToList(),
			QueueFilterMode.Failed => all.Where(t => t.Status is DownloadTaskStatus.Failed or DownloadTaskStatus.Canceled).ToList(),
			_ => all.ToList()
		};

		FilteredTasks.Clear();
		foreach (DownloadTaskItem item in filtered) {
			FilteredTasks.Add(item);
		}
		IsFilteredQueueEmpty = FilteredTasks.Count == 0;
	}

	[RelayCommand]
	private async Task RefreshToolchainStatusAsync() {
		try {
			ToolchainStatus status = await ToolchainService.Instance.RefreshStatusAsync();
			ApplyToolchainStatus(status);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error("刷新工具链状态失败", ex);
		}
	}

	// 对应 DevExpress 的 AsyncCommand：自动生成 UpdateOrInstallYtDlpCommand（自动去掉 Async 后缀）
	[RelayCommand]
	private async Task UpdateOrInstallYtDlpAsync() {
		if (!CanOperateToolchain) {
			return;
		}

		toolCts = new CancellationTokenSource();
		IsToolchainBusy = true;
		ToolchainProgressPercent = 0;
		IsToolchainProgressIndeterminate = true;
		ToolchainStatusMessage = YtDlpAvailable ? "正在检查 yt-dlp 更新..." : "正在下载 yt-dlp...";

		Progress<ToolchainProgress> progress = new(p => {
			ToolchainStatusMessage = p.Message;
			if (p.Percent is not null) {
				IsToolchainProgressIndeterminate = false;
				ToolchainProgressPercent = p.Percent.Value;
			} else {
				IsToolchainProgressIndeterminate = true;
			}
		});

		try {
			string message = await ToolchainService.Instance.InstallOrUpdateYtDlpAsync(progress, toolCts.Token);
			ShowToast(message);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error("更新/安装 yt-dlp 失败", ex);
			ShowToast($"yt-dlp 操作失败：{ex.Message}", 4500);
		} finally {
			IsToolchainBusy = false;
			IsToolchainProgressIndeterminate = false;
			ToolchainStatusMessage = string.Empty;
			toolCts.Dispose();
			toolCts = null;
		}
	}

	[RelayCommand]
	private async Task InstallFfmpegAsync() {
		if (!CanOperateToolchain) {
			return;
		}

		toolCts = new CancellationTokenSource();
		IsToolchainBusy = true;
		ToolchainProgressPercent = 0;
		IsToolchainProgressIndeterminate = true;
		ToolchainStatusMessage = "正在获取 ffmpeg...";

		Progress<ToolchainProgress> progress = new(p => {
			ToolchainStatusMessage = p.Message;
			if (p.Percent is not null) {
				IsToolchainProgressIndeterminate = false;
				ToolchainProgressPercent = p.Percent.Value;
			} else {
				IsToolchainProgressIndeterminate = true;
			}
		});

		try {
			string message = await ToolchainService.Instance.InstallFfmpegAsync(progress, toolCts.Token);
			ShowToast(message);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error("安装 ffmpeg 失败", ex);
			ShowToast($"ffmpeg 获取失败：{ex.Message}", 5000);
		} finally {
			IsToolchainBusy = false;
			IsToolchainProgressIndeterminate = false;
			ToolchainStatusMessage = string.Empty;
			toolCts.Dispose();
			toolCts = null;
		}
	}

	[RelayCommand]
	private async Task PasteUrlAsync() {
		string? text = await interactionService.GetClipboardTextAsync();
		if (text.IsNotBlank()) {
			UrlInput = text.Trim();
		} else {
			ShowToast("剪贴板中没有文本");
		}
	}

	[RelayCommand]
	private async Task ParseUrlAsync() {
		if (IsParsing) {
			return;
		}

		string url = UrlInput.TrimmedSafeString();
		if (url.IsBlank()) {
			ParseErrorMessage = "请输入视频或播放列表链接";
			return;
		}

		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? parsedUri) || (parsedUri.Scheme != "http" && parsedUri.Scheme != "https")) {
			ParseErrorMessage = "请输入有效的 http:// 或 https:// 视频地址";
			return;
		}

		if (!YtDlpAvailable) {
			ParseErrorMessage = "尚未安装 yt-dlp，请先点击顶栏「获取」按钮";
			return;
		}

		CancelParseInternal();
		parseCts = new CancellationTokenSource();
		IsParsing = true;
		ParseErrorMessage = string.Empty;

		try {
			MediaParseResult result = await YtDlpClient.Instance.ParseAsync(url, parseCts.Token);
			ParsedMedia = result;
			AvailableFormats.Clear();
			foreach (MediaFormatItem format in result.Formats) {
				AvailableFormats.Add(format);
			}
			SelectedCustomFormat = AvailableFormats.FirstOrDefault();

			LoadThumbnailInBackground(result.ThumbnailUrl);

			if (result.IsPlaylist) {
				if (result.Entries.Count == 0) {
					ShowToast("该播放列表为空或无法读取剧集");
				} else {
					await OpenPlaylistDialogAsync();
				}
			}
		} catch (OperationCanceledException) {
			ParseErrorMessage = "已取消解析";
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			ParseErrorMessage = ex.Message;
		} finally {
			IsParsing = false;
			parseCts?.Dispose();
			parseCts = null;
		}
	}

	[RelayCommand]
	private void CancelParse() => CancelParseInternal();

	[RelayCommand]
	private void ClearParsedMedia() {
		ParsedMedia = null;
		ParsedThumbnail = null;
		AvailableFormats.Clear();
		ParseErrorMessage = string.Empty;
	}

	[RelayCommand]
	private async Task OpenPlaylistDialogAsync() {
		if (ParsedMedia is not { IsPlaylist: true } playlist) {
			return;
		}

		PlaylistSelectionResult? selection = await interactionService.ShowPlaylistDialogAsync(playlist);
		if (selection is null || selection.Entries.Count == 0) {
			return;
		}

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		string template = selection.CreateSubfolder
			? AppSettingsModel.DefaultPlaylistTemplate
			: settings.FileNameTemplate;

		List<DownloadTaskItem> tasks = [];
		foreach (PlaylistEntryItem entry in selection.Entries) {
			tasks.Add(new DownloadTaskItem {
				Url = entry.Url,
				Title = entry.Title,
				ThumbnailUrl = playlist.ThumbnailUrl,
				SaveDirectory = selection.SaveDirectory,
				OutputTemplate = template,
				Preset = selection.Preset.Kind,
				QualityBadge = selection.Preset.BadgeText
			});
		}

		DownloadQueueService.Instance.EnqueueRange(tasks);
		ShowToast($"已将 {tasks.Count} 个播放列表任务加入下载队列");
	}

	[RelayCommand]
	private void EnqueueSingleVideo() {
		if (ParsedMedia is not { IsPlaylist: false } media) {
			return;
		}

		string? customId = null;
		string badge = SelectedQualityPreset.BadgeText;
		if (SelectedQualityPreset.Kind == QualityPresetKind.CustomFormat) {
			if (SelectedCustomFormat is null) {
				ShowToast("请先选择一个具体视频流");
				return;
			}
			customId = SelectedCustomFormat.FormatId;
			badge = SelectedCustomFormat.Resolution.IsNotBlank() ? SelectedCustomFormat.Resolution : customId;
		}

		string targetDir = SaveDirectory.IsNotBlank()
			? SaveDirectory
			: AppSettingsService.Instance.Model.DefaultSaveDirectory;

		DownloadTaskItem task = new() {
			Url = media.OriginalUrl,
			Title = media.Title,
			ThumbnailUrl = media.ThumbnailUrl,
			SaveDirectory = targetDir,
			OutputTemplate = AppSettingsService.Instance.Model.FileNameTemplate,
			Preset = SelectedQualityPreset.Kind,
			CustomFormatId = customId,
			QualityBadge = badge
		};

		DownloadQueueService.Instance.Enqueue(task);
		ShowToast("已加入下载队列");
	}

	[RelayCommand]
	private async Task BrowseSaveDirectoryAsync() {
		string? folder = await interactionService.PickFolderAsync("选择视频保存目录", SaveDirectory);
		if (folder.IsNotBlank()) {
			SaveDirectory = folder;
		}
	}

	[RelayCommand]
	private void SetFilter(QueueFilterMode filter) => ActiveFilter = filter;

	[RelayCommand]
	private void CancelTask(DownloadTaskItem? task) {
		if (task is not null) {
			DownloadQueueService.Instance.CancelTask(task);
		}
	}

	[RelayCommand]
	private void RetryTask(DownloadTaskItem? task) {
		if (task is not null) {
			DownloadQueueService.Instance.RetryTask(task);
		}
	}

	[RelayCommand]
	private void RemoveTask(DownloadTaskItem? task) {
		if (task is not null) {
			DownloadQueueService.Instance.RemoveTask(task);
		}
	}

	[RelayCommand]
	private void OpenTaskLocation(DownloadTaskItem? task) {
		if (task is not null) {
			PlatformShellService.RevealFileInExplorer(task.OutputFilePath, task.SaveDirectory);
		}
	}

	[RelayCommand]
	private async Task ShowTaskLogAsync(DownloadTaskItem? task) {
		if (task is not null) {
			await interactionService.ShowTaskLogDialogAsync(task);
		}
	}

	[RelayCommand]
	private void ClearCompletedTasks() {
		int count = DownloadQueueService.Instance.ClearCompleted();
		if (count > 0) {
			ShowToast($"已清理 {count} 条已完成记录");
		}
	}

	[RelayCommand]
	private void CancelAllActiveTasks() {
		if (!HasActiveDownloads) {
			return;
		}
		DownloadQueueService.Instance.CancelAllActive();
		ShowToast("正在取消全部活跃任务");
	}

	[RelayCommand]
	private void OpenDefaultDownloadFolder() {
		string dir = SaveDirectory.IsNotBlank()
			? SaveDirectory
			: AppSettingsService.Instance.Model.DefaultSaveDirectory;
		if (!Directory.Exists(dir)) {
			_ = Directory.CreateDirectory(dir);
		}
		PlatformShellService.OpenFolder(dir);
	}

	[RelayCommand]
	private void ToggleTheme() {
		AppSettingsModel draft = AppSettingsService.Instance.Model.Clone();
		ThemeMode next = IsDarkTheme ? ThemeMode.Light : ThemeMode.Dark;
		draft.ThemeMode = next;
		AppSettingsService.Instance.UpdateAndSave(draft);
		App.ApplyThemeMode(next);
		IsDarkTheme = next == ThemeMode.Dark;
	}

	[RelayCommand]
	private async Task OpenSettingsAsync() {
		bool saved = await interactionService.ShowSettingsDialogAsync();
		if (saved) {
			SaveDirectory = AppSettingsService.Instance.Model.DefaultSaveDirectory;
			ShowToast("设置已保存");
		}
	}

	public void ShowToast(string message, int durationMs = 3000) {
		toastCts?.Cancel();
		toastCts?.Dispose();
		toastCts = new CancellationTokenSource();
		CancellationToken token = toastCts.Token;

		ToastMessage = message;
		IsToastVisible = true;

		_ = Task.Run(async () => {
			try {
				await Task.Delay(durationMs, token);
				Dispatcher.UIThread.Post(() => IsToastVisible = false);
			} catch (OperationCanceledException) {
				// 被新提示覆盖
			}
		});
	}

	private void CancelParseInternal() {
		if (parseCts is null) {
			return;
		}
		try {
			parseCts.Cancel();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private void LoadThumbnailInBackground(string? url) {
		thumbnailCts?.Cancel();
		thumbnailCts?.Dispose();
		thumbnailCts = new CancellationTokenSource();
		CancellationToken token = thumbnailCts.Token;
		ParsedThumbnail = null;

		if (url.IsBlank()) {
			return;
		}

		_ = Task.Run(async () => {
			Bitmap? bitmap = await ThumbnailLoaderService.Instance.LoadAsync(url, token);
			if (bitmap is not null && !token.IsCancellationRequested) {
				Dispatcher.UIThread.Post(() => ParsedThumbnail = bitmap);
			}
		});
	}
}
