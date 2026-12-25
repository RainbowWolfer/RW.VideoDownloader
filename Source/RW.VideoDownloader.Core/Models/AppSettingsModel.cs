using RW.VideoDownloader.Core.Configs;

namespace RW.VideoDownloader.Core.Models;

public enum ProxyMode {
	None,
	Manual,
	System
}

public enum CookiesMode {
	None,
	FromBrowser,
	CookiesFile
}

public enum UpdateChannel {
	Stable,
	Nightly
}

public enum ThemeMode {
	System,
	Light,
	Dark
}

/// <summary>
/// 应用设置持久化模型。
/// </summary>
public sealed class AppSettingsModel {
	public const string DefaultFileNameTemplate = "%(title)s [%(id)s].%(ext)s";
	public const string DefaultPlaylistTemplate = "%(playlist_title)s/%(playlist_index)02d - %(title)s [%(id)s].%(ext)s";
	public const string DefaultProxyUrl = "socks5://127.0.0.1:10808";

	public string DefaultSaveDirectory { get; set; } = FolderConfig.DefaultDownloadFolder;
	public string FileNameTemplate { get; set; } = DefaultFileNameTemplate;
	public bool CreatePlaylistSubfolder { get; set; } = true;
	public int MaxConcurrentDownloads { get; set; } = 2;

	public ProxyMode ProxyMode { get; set; } = ProxyMode.System;
	public string ProxyUrl { get; set; } = DefaultProxyUrl;

	public CookiesMode CookiesMode { get; set; } = CookiesMode.None;
	public string CookiesBrowser { get; set; } = "firefox";
	public string CookiesBrowserProfile { get; set; } = string.Empty;
	public string CookiesFilePath { get; set; } = string.Empty;

	public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.Stable;
	public string CustomYtDlpPath { get; set; } = string.Empty;
	public string CustomFfmpegPath { get; set; } = string.Empty;

	public ThemeMode ThemeMode { get; set; } = ThemeMode.System;
	public QualityPresetKind DefaultQualityPreset { get; set; } = QualityPresetKind.BestMp4;

	public double WindowWidth { get; set; } = 1040;
	public double WindowHeight { get; set; } = 780;

	public AppSettingsModel Clone() => new() {
		DefaultSaveDirectory = DefaultSaveDirectory,
		FileNameTemplate = FileNameTemplate,
		CreatePlaylistSubfolder = CreatePlaylistSubfolder,
		MaxConcurrentDownloads = MaxConcurrentDownloads,
		ProxyMode = ProxyMode,
		ProxyUrl = ProxyUrl,
		CookiesMode = CookiesMode,
		CookiesBrowser = CookiesBrowser,
		CookiesBrowserProfile = CookiesBrowserProfile,
		CookiesFilePath = CookiesFilePath,
		UpdateChannel = UpdateChannel,
		CustomYtDlpPath = CustomYtDlpPath,
		CustomFfmpegPath = CustomFfmpegPath,
		ThemeMode = ThemeMode,
		DefaultQualityPreset = DefaultQualityPreset,
		WindowWidth = WindowWidth,
		WindowHeight = WindowHeight
	};
}
