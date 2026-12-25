using RW.Common.Helpers;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using System;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 全局应用设置服务（无容器静态单例）。
/// </summary>
public sealed class AppSettingsService : JsonSettingsServiceBase<AppSettingsModel> {
	public static AppSettingsService Instance { get; } = new();

	public event EventHandler? SettingsChanged;

	private AppSettingsService() {
	}

	public override string FilePath => FolderConfig.AppSettingsFilePath;

	public override AppSettingsModel GetDefaultModel() => new();

	public override void LoadSettings() {
		base.LoadSettings();
		NormalizeSettings(Model);
	}

	public void UpdateAndSave(AppSettingsModel updated) {
		NormalizeSettings(updated);
		Model = updated.Clone();
		SaveSettings();
		SettingsChanged?.Invoke(this, EventArgs.Empty);
	}

	public static string? GetEffectiveProxyUrl(AppSettingsModel settings) {
		if (settings.ProxyMode == ProxyMode.Manual && settings.ProxyUrl.IsNotBlank()) {
			return settings.ProxyUrl.Trim();
		}
		return null;
	}

	private static void NormalizeSettings(AppSettingsModel settings) {
		if (settings.DefaultSaveDirectory.IsBlank()) {
			settings.DefaultSaveDirectory = FolderConfig.DefaultDownloadFolder;
		}
		if (settings.FileNameTemplate.IsBlank()) {
			settings.FileNameTemplate = AppSettingsModel.DefaultFileNameTemplate;
		}
		settings.MaxConcurrentDownloads = Math.Clamp(settings.MaxConcurrentDownloads, 1, 5);
		settings.ProxyUrl = settings.ProxyUrl.TrimmedSafeString();
		settings.CookiesBrowser = settings.CookiesBrowser.IsBlank() ? "firefox" : settings.CookiesBrowser.Trim().ToLowerInvariant();
		settings.CookiesBrowserProfile = settings.CookiesBrowserProfile.TrimmedSafeString();
		settings.CookiesFilePath = settings.CookiesFilePath.TrimmedSafeString();
		settings.CustomYtDlpPath = settings.CustomYtDlpPath.TrimmedSafeString();
		settings.CustomFfmpegPath = settings.CustomFfmpegPath.TrimmedSafeString();
		settings.WindowWidth = double.IsFinite(settings.WindowWidth) ? Math.Clamp(settings.WindowWidth, 820, 3840) : 1040;
		settings.WindowHeight = double.IsFinite(settings.WindowHeight) ? Math.Clamp(settings.WindowHeight, 560, 2160) : 780;
	}
}
