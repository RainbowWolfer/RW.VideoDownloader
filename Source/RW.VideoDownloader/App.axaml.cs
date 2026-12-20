using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using RW.VideoDownloader.ViewModels;
using RW.VideoDownloader.Views;
using System;

namespace RW.VideoDownloader;

public partial class App : Application {
	public override void Initialize() {
		AvaloniaXamlLoader.Load(this);
		ApplyThemeMode(AppSettingsService.Instance.Model.ThemeMode);
	}

	// Avalonia 没有 WPF 的 StartupUri 写法，统一在这里根据当前 ApplicationLifetime 创建主界面。
	// 同一份 App 在桌面端是 IClassicDesktopStyleApplicationLifetime，在移动端/浏览器则是 ISingleViewApplicationLifetime。
	public override void OnFrameworkInitializationCompleted() {
		ServicePool.Initialize();
		ApplyThemeMode(AppSettingsService.Instance.Model.ThemeMode);

		// Dispatcher.UIThread 等价于 WPF 的 Application.Current.Dispatcher：
		// CheckAccess() + Post() 对应 WPF 的 CheckAccess() + BeginInvoke()（异步投递，避免渲染期嵌套 PushFrame 死锁）。
		DownloadQueueService.Instance.ConfigureDispatcher(action => {
			if (Dispatcher.UIThread.CheckAccess()) {
				action();
			} else {
				Dispatcher.UIThread.Post(action);
			}
		});

		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
			MainWindow mainWindow = new();
			AvaloniaWindowService windowService = new(mainWindow);
			MainWindowViewModel mainViewModel = new(windowService);
			mainWindow.DataContext = mainViewModel;
			// 赋值给 desktop.MainWindow 后框架会自动显示窗口，无需手动调用 mainWindow.Show()
			desktop.MainWindow = mainWindow;

			// 对应 WPF 的 Application.Exit 事件，用于优雅取消后台子进程并保存状态
			desktop.Exit += OnDesktopExit;
			// Opened 对应 WPF 的 Window.Loaded（窗口初次呈现后执行异步探测，避免卡住首帧）
			mainWindow.Opened += (_, _) => _ = mainViewModel.InitializeAsync();
		}

		base.OnFrameworkInitializationCompleted();
	}

	// 运行时切换 RequestedThemeVariant 会立即刷新所有使用 ThemeDictionaries + DynamicResource 的画刷，
	// 无需像 WPF 那样手动 Clear/Add ResourceDictionary。
	public static void ApplyThemeMode(ThemeMode mode) {
		if (Current is null) {
			return;
		}
		Current.RequestedThemeVariant = mode switch {
			ThemeMode.Light => ThemeVariant.Light,
			ThemeMode.Dark => ThemeVariant.Dark,
			_ => ThemeVariant.Default
		};
	}

	private static void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e) {
		DownloadQueueService.Instance.Shutdown();
		AppLog.Info("应用正常退出");
	}
}
