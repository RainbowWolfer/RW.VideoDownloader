using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using RW.VideoDownloader.Tests;
using System;

// 声明 Avalonia 无头测试入口类，与 [AvaloniaFact] 特性配对：
// 在不依赖物理显示器与桌面焦点的情况下运行完整 XAML 解析、绑定与 Skia 离屏渲染。
[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace RW.VideoDownloader.Tests;

public class TestAppBuilder {
	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<App>()
			// 启用 Skia 绘制后端 + UseHeadlessDrawing = false，可调用 window.CaptureRenderedFrame() 截取真实像素帧
			.UseSkia()
			.UseHeadless(new AvaloniaHeadlessPlatformOptions {
				UseHeadlessDrawing = false
			})
			.With(new FontManagerOptions {
				DefaultFamilyName = OperatingSystem.IsWindows() ? "Microsoft YaHei UI" : "Noto Sans CJK SC",
				FontFallbacks = [
					new FontFallback { FontFamily = new FontFamily("Microsoft YaHei UI") },
					new FontFallback { FontFamily = new FontFamily("Segoe UI") },
					new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") }
				]
			});
}
