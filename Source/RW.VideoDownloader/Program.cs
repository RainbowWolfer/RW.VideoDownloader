using Avalonia;
using Avalonia.Media;
using RW.VideoDownloader.Core.Services;
using System;

namespace RW.VideoDownloader;

internal static class Program {
	// 与 WPF 隐式生成的 App.g.cs 不同，Avalonia 保留显式 Program.Main 入口：
	// 注意：在 StartWithClassicDesktopLifetime 启动完成之前，不要调用任何依赖 Avalonia UI 上下文/Dispatcher 的 API。
	[STAThread]
	public static void Main(string[] args) {
		try {
			ServicePool.Initialize();
			// StartWithClassicDesktopLifetime 启动标准桌面窗口生命周期（内部会创建主窗口并进入消息循环）
			_ = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
		} catch (Exception ex) {
			AppLog.Error("应用启动或运行期未捕获异常", ex);
			throw;
		}
	}

	// 方法名与签名是 Avalonia 约定：IDE 设计器预览和无头测试都会复用这里的配置
	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<App>()
			// 自动探测并选择当前 OS 的窗口后端（Windows: Win32、Linux: X11/Wayland、macOS: Native）
			.UsePlatformDetect()
			// 显式配置跨平台中文字体回退链，避免 Linux 或无头渲染环境下出现中文“豆腐块”
			.With(new FontManagerOptions {
				DefaultFamilyName = OperatingSystem.IsWindows()
					? "Microsoft YaHei UI"
					: OperatingSystem.IsMacOS()
						? "PingFang SC"
						: "Noto Sans CJK SC",
				FontFallbacks = [
					new FontFallback { FontFamily = new FontFamily("Microsoft YaHei UI") },
					new FontFallback { FontFamily = new FontFamily("Segoe UI") },
					new FontFallback { FontFamily = new FontFamily("PingFang SC") },
					new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
					new FontFallback { FontFamily = new FontFamily("WenQuanYi Micro Hei") }
				]
			})
#if DEBUG
			// 与 csproj 中的 AvaloniaUI.DiagnosticsSupport 配对，启用 F12 DevTools 调试面板
			.WithDeveloperTools()
#endif
			// 将 Avalonia 内部警告（如资源查找失败、绑定问题）输出到 Trace / 调试控制台
			.LogToTrace();
}
