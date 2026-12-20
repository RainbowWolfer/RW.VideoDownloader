using RW.VideoDownloader.Core.Configs;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 无容器静态初始化入口。
/// </summary>
public static class ServicePool {
	private static bool initialized;

	public static void Initialize() {
		if (initialized) {
			return;
		}

		FolderConfig.Initialize();
		AppSettingsService.Instance.LoadSettings();
		DownloadQueueService.Instance.LoadQueue();
		initialized = true;
		AppLog.Info($"{AppConfig.AppName} 服务初始化完成 ({AppConfig.BuildMode})");
	}
}
