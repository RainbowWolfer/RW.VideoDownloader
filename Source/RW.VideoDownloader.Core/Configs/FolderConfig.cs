using RW.Common.Attributes;
using RW.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace RW.VideoDownloader.Core.Configs;

/// <summary>
/// 跨平台应用目录配置（Windows 映射至 %LOCALAPPDATA%，Linux 映射至 ~/.local/share）。
/// </summary>
public static class FolderConfig {
	private static string? customAppRootOverride;

	public static string ExeFolder => AppDomain.CurrentDomain.BaseDirectory;

	public static string LocalFolder {
		get {
			string path = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			if (path.IsBlank()) {
				path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
			}
			return path;
		}
	}

	public static string LocalAppFolder => EnsureDirectory(
		customAppRootOverride.IsNotBlank()
			? customAppRootOverride
			: Path.Combine(LocalFolder, AppConfig.CompanyName, AppConfig.AppName));

	/// <summary>
	/// 仅供自动化测试在程序集初始化阶段覆盖根目录，避免污染用户正在使用的本地配置与队列文件。
	/// </summary>
	public static void UseCustomRootForTesting(string rootPath) {
		customAppRootOverride = rootPath;
	}

	[Initialize] public static string DataFolder => EnsureDirectory(Path.Combine(LocalAppFolder, "Data"));
	[Initialize] public static string ToolsFolder => EnsureDirectory(Path.Combine(LocalAppFolder, "Tools"));
	[Initialize] public static string LogsFolder => EnsureDirectory(Path.Combine(LocalAppFolder, "Logs"));
	[Initialize] public static string TempFolder => EnsureDirectory(Path.Combine(LocalAppFolder, "Temp"));

	public static string AppSettingsFilePath => Path.Combine(DataFolder, "AppSettings.json");
	public static string DownloadQueueFilePath => Path.Combine(DataFolder, "DownloadQueue.json");

	public static string DefaultDownloadFolder {
		get {
			string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (userProfile.IsNotBlank()) {
				string downloads = Path.Combine(userProfile, "Downloads");
				if (Directory.Exists(downloads)) {
					return downloads;
				}
			}

			string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
			if (videos.IsNotBlank()) {
				return EnsureDirectory(videos);
			}

			return EnsureDirectory(Path.Combine(LocalAppFolder, "Downloads"));
		}
	}

	public static void Initialize() {
		IEnumerable<PropertyInfo> initializeProperties = typeof(FolderConfig).GetPropertiesWithAttribute<InitializeAttribute>();
		foreach (PropertyInfo property in initializeProperties) {
			if (property.GetValue(null) is string path && path.IsNotBlank()) {
				_ = EnsureDirectory(path);
			}
		}
	}

	private static string EnsureDirectory(string path) {
		try {
			_ = Directory.CreateDirectory(path);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
		return path;
	}
}
