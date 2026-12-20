using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels.Dialogs;

public sealed record NamedOption<T>(T Value, string Label) {
	public override string ToString() => Label;
}

public sealed partial class SettingsDialogViewModel : ObservableObject {
	private readonly Window? dialogWindow;
	private readonly IWindowInteractionService interactionService;
	private CancellationTokenSource? testCts;

	public IReadOnlyList<NamedOption<ProxyMode>> ProxyModeOptions { get; } = [
		new(ProxyMode.System, "跟随系统代理（默认）"),
		new(ProxyMode.None, "直连（不使用代理）"),
		new(ProxyMode.Manual, "手动代理（推荐对接 v2rayN）")
	];

	public IReadOnlyList<NamedOption<CookiesMode>> CookiesModeOptions { get; } = [
		new(CookiesMode.None, "不使用 Cookies"),
		new(CookiesMode.FromBrowser, "从浏览器读取（推荐 Firefox）"),
		new(CookiesMode.CookiesFile, "导入 cookies.txt 文件")
	];

	public IReadOnlyList<NamedOption<string>> BrowserOptions { get; } = [
		new("firefox", "Firefox（Windows 下最稳定）"),
		new("edge", "Microsoft Edge"),
		new("chromium", "Chromium"),
		new("brave", "Brave"),
		new("chrome", "Google Chrome（可能受加密/锁限制）")
	];

	public IReadOnlyList<NamedOption<UpdateChannel>> UpdateChannelOptions { get; } = [
		new(UpdateChannel.Stable, "正式版（Stable）"),
		new(UpdateChannel.Nightly, "每夜版（Nightly）")
	];

	public IReadOnlyList<NamedOption<ThemeMode>> ThemeModeOptions { get; } = [
		new(ThemeMode.System, "跟随系统"),
		new(ThemeMode.Light, "浅色模式"),
		new(ThemeMode.Dark, "深色模式")
	];

	public IReadOnlyList<QualityPresetOption> DefaultPresetOptions { get; } = QualityPresetOption.PlaylistPresets;

	public string ToolsFolderPath => FolderConfig.ToolsFolder;

	[ObservableProperty] private string defaultSaveDirectory;
	[ObservableProperty] private string fileNameTemplate;
	[ObservableProperty] private bool createPlaylistSubfolder;
	[ObservableProperty] private int maxConcurrentDownloads;
	[ObservableProperty] private QualityPresetOption selectedDefaultPreset;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsManualProxy))]
	private NamedOption<ProxyMode> selectedProxyMode;

	[ObservableProperty] private string proxyUrl;
	[ObservableProperty] private bool isTestingProxy;
	[ObservableProperty] private string proxyTestResult = string.Empty;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(IsBrowserCookies))]
	[NotifyPropertyChangedFor(nameof(IsCookiesFile))]
	private NamedOption<CookiesMode> selectedCookiesMode;

	[ObservableProperty] private NamedOption<string> selectedBrowser;
	[ObservableProperty] private string cookiesBrowserProfile;
	[ObservableProperty] private string cookiesFilePath;

	[ObservableProperty] private NamedOption<UpdateChannel> selectedUpdateChannel;
	[ObservableProperty] private NamedOption<ThemeMode> selectedThemeMode;
	[ObservableProperty] private string customYtDlpPath;
	[ObservableProperty] private string customFfmpegPath;

	public bool IsManualProxy => SelectedProxyMode.Value == ProxyMode.Manual;
	public bool IsBrowserCookies => SelectedCookiesMode.Value == CookiesMode.FromBrowser;
	public bool IsCookiesFile => SelectedCookiesMode.Value == CookiesMode.CookiesFile;

	// 切离手动代理模式时清空上次测速文案，避免隐藏输入框后仍残留旧结果
	partial void OnSelectedProxyModeChanged(NamedOption<ProxyMode> value) {
		if (value.Value != ProxyMode.Manual) {
			ProxyTestResult = string.Empty;
		}
	}

	public SettingsDialogViewModel(Window? dialogWindow, IWindowInteractionService interactionService) {
		this.dialogWindow = dialogWindow;
		this.interactionService = interactionService;

		AppSettingsModel model = AppSettingsService.Instance.Model;
		defaultSaveDirectory = model.DefaultSaveDirectory;
		fileNameTemplate = model.FileNameTemplate;
		createPlaylistSubfolder = model.CreatePlaylistSubfolder;
		maxConcurrentDownloads = model.MaxConcurrentDownloads;
		selectedDefaultPreset = DefaultPresetOptions.FirstOrDefault(p => p.Kind == model.DefaultQualityPreset) ?? DefaultPresetOptions[0];

		selectedProxyMode = ProxyModeOptions.FirstOrDefault(o => o.Value == model.ProxyMode) ?? ProxyModeOptions[0];
		proxyUrl = model.ProxyUrl.IsNotBlank() ? model.ProxyUrl : AppSettingsModel.DefaultProxyUrl;

		selectedCookiesMode = CookiesModeOptions.FirstOrDefault(o => o.Value == model.CookiesMode) ?? CookiesModeOptions[0];
		selectedBrowser = BrowserOptions.FirstOrDefault(o => string.Equals(o.Value, model.CookiesBrowser, StringComparison.OrdinalIgnoreCase)) ?? BrowserOptions[0];
		cookiesBrowserProfile = model.CookiesBrowserProfile;
		cookiesFilePath = model.CookiesFilePath;

		selectedUpdateChannel = UpdateChannelOptions.FirstOrDefault(o => o.Value == model.UpdateChannel) ?? UpdateChannelOptions[0];
		selectedThemeMode = ThemeModeOptions.FirstOrDefault(o => o.Value == model.ThemeMode) ?? ThemeModeOptions[0];
		customYtDlpPath = model.CustomYtDlpPath;
		customFfmpegPath = model.CustomFfmpegPath;

		if (dialogWindow is not null) {
			dialogWindow.Closed += (_, _) => CancelProxyTest();
		}
	}

	private AppSettingsModel BuildDraftModel() => new() {
		DefaultSaveDirectory = DefaultSaveDirectory,
		FileNameTemplate = FileNameTemplate,
		CreatePlaylistSubfolder = CreatePlaylistSubfolder,
		MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, 1, 5),
		DefaultQualityPreset = SelectedDefaultPreset.Kind,
		ProxyMode = SelectedProxyMode.Value,
		ProxyUrl = ProxyUrl,
		CookiesMode = SelectedCookiesMode.Value,
		CookiesBrowser = SelectedBrowser.Value,
		CookiesBrowserProfile = CookiesBrowserProfile,
		CookiesFilePath = CookiesFilePath,
		UpdateChannel = SelectedUpdateChannel.Value,
		ThemeMode = SelectedThemeMode.Value,
		CustomYtDlpPath = CustomYtDlpPath,
		CustomFfmpegPath = CustomFfmpegPath
	};

	[RelayCommand]
	private async Task BrowseDefaultSaveDirectoryAsync() {
		string? folder = await interactionService.PickFolderAsync("选择默认下载目录", DefaultSaveDirectory, dialogWindow);
		if (folder.IsNotBlank()) {
			DefaultSaveDirectory = folder;
		}
	}

	[RelayCommand]
	private async Task BrowseCookiesFileAsync() {
		string? file = await interactionService.PickFileAsync("选择 cookies.txt 文件", ["txt"], dialogWindow);
		if (file.IsNotBlank()) {
			CookiesFilePath = file;
		}
	}

	[RelayCommand]
	private async Task BrowseCustomYtDlpAsync() {
		IReadOnlyList<string>? exts = OperatingSystem.IsWindows() ? ["exe"] : null;
		string? file = await interactionService.PickFileAsync("选择 yt-dlp 可执行文件", exts, dialogWindow);
		if (file.IsNotBlank()) {
			CustomYtDlpPath = file;
		}
	}

	[RelayCommand]
	private async Task BrowseCustomFfmpegAsync() {
		IReadOnlyList<string>? exts = OperatingSystem.IsWindows() ? ["exe"] : null;
		string? file = await interactionService.PickFileAsync("选择 ffmpeg 可执行文件", exts, dialogWindow);
		if (file.IsNotBlank()) {
			CustomFfmpegPath = file;
		}
	}

	[RelayCommand]
	private void OpenToolsFolder() => PlatformShellService.OpenFolder(FolderConfig.ToolsFolder);

	[RelayCommand]
	private void ResetFileNameTemplate() => FileNameTemplate = AppSettingsModel.DefaultFileNameTemplate;

	[RelayCommand]
	private async Task TestProxyAsync() {
		if (IsTestingProxy) {
			return;
		}

		CancelProxyTest();
		testCts = new CancellationTokenSource();
		IsTestingProxy = true;
		ProxyTestResult = "正在测试 GitHub 与 YouTube 连通性...";

		try {
			AppSettingsModel draft = BuildDraftModel();
			Task<ConnectivityTestResult> ghTask = NetworkFactory.TestConnectivityAsync("GitHub", "https://api.github.com/zen", draft, testCts.Token);
			Task<ConnectivityTestResult> ytTask = NetworkFactory.TestConnectivityAsync("YouTube", "https://www.youtube.com/generate_204", draft, testCts.Token);
			ConnectivityTestResult[] results = await Task.WhenAll(ghTask, ytTask);

			List<string> lines = [];
			foreach (ConnectivityTestResult result in results) {
				string mark = result.Success ? "✓" : "✕";
				lines.Add($"{mark} {result.TargetName}: {result.Message}");
			}
			ProxyTestResult = string.Join("   |   ", lines);
		} catch (OperationCanceledException) {
			ProxyTestResult = "测试已取消";
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			ProxyTestResult = $"测试失败: {ex.Message}";
		} finally {
			IsTestingProxy = false;
		}
	}

	[RelayCommand]
	private void Save() {
		AppSettingsModel draft = BuildDraftModel();
		AppSettingsService.Instance.UpdateAndSave(draft);
		App.ApplyThemeMode(draft.ThemeMode);
		dialogWindow?.Close(true);
	}

	[RelayCommand]
	private void Cancel() => dialogWindow?.Close(false);

	private void CancelProxyTest() {
		if (testCts is null) {
			return;
		}
		try {
			testCts.Cancel();
			testCts.Dispose();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		} finally {
			testCts = null;
		}
	}
}
