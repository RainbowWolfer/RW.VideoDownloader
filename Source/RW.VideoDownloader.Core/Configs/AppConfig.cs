namespace RW.VideoDownloader.Core.Configs;

/// <summary>
/// 应用级常量配置。
/// </summary>
public static class AppConfig {
	public const string CompanyName = "RainbowWolfer";
	public const string AppName = "RW.VideoDownloader";
	public const string AppDisplayName = "RW.VideoDownloader";
	public const string Copyright = "Copyright © 2026 RainbowWolfer. All rights reserved.";

	public static bool IsRelease {
		get {
#if RELEASE
			return true;
#else
			return false;
#endif
		}
	}

	public static string BuildMode => IsRelease ? "Release" : "Debug";
}
