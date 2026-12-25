using Avalonia;
using Avalonia.Controls;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.ViewModels;
using System;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Views;

public partial class MainWindow : Window {
	private double lastNormalWidth;
	private double lastNormalHeight;
	private bool allowForceClose;
	private bool isConfirmingClose;

	public MainWindow() {
		// 由 Avalonia XAML 源生成器编译期生成（替代 WPF 的 BAML 运行时加载），
		// 本项目采用无容器模式，DataContext 由创建方（App.axaml.cs）显式注入。
		InitializeComponent();

		if (!Design.IsDesignMode) {
			AppSettingsModel settings = AppSettingsService.Instance.Model;
			Width = settings.WindowWidth;
			Height = settings.WindowHeight;
		}

		lastNormalWidth = Width;
		lastNormalHeight = Height;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
		base.OnPropertyChanged(change);
		if (change.Property == ClientSizeProperty && WindowState == WindowState.Normal) {
			Size size = ClientSize;
			if (size.Width >= MinWidth && size.Height >= MinHeight) {
				lastNormalWidth = Math.Round(size.Width);
				lastNormalHeight = Math.Round(size.Height);
			}
		}
	}

	protected override void OnClosing(WindowClosingEventArgs e) {
		base.OnClosing(e);
		if (e.Cancel) {
			return;
		}

		// 仅拦截用户主动点击关闭按钮 / Alt+F4（!e.IsProgrammatic）且有活跃下载任务的场景；空闲时 0ms 直接关闭
		if (!allowForceClose && !e.IsProgrammatic && DownloadQueueService.Instance.HasActiveTasks) {
			e.Cancel = true;
			if (!isConfirmingClose) {
				_ = PromptAndCloseAsync();
			}
			return;
		}

		PersistNormalWindowSize();
	}

	private async Task PromptAndCloseAsync() {
		isConfirmingClose = true;
		try {
			bool shouldClose = true;
			if (DataContext is MainWindowViewModel vm) {
				shouldClose = await vm.ConfirmCloseWhenActiveAsync();
			}
			if (shouldClose) {
				allowForceClose = true;
				Close();
			}
		} finally {
			isConfirmingClose = false;
		}
	}

	private void PersistNormalWindowSize() {
		if (Design.IsDesignMode) {
			return;
		}

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		double targetWidth = Math.Clamp(Math.Round(lastNormalWidth), 820, 3840);
		double targetHeight = Math.Clamp(Math.Round(lastNormalHeight), 560, 2160);
		if (Math.Abs(settings.WindowWidth - targetWidth) >= 1 || Math.Abs(settings.WindowHeight - targetHeight) >= 1) {
			settings.WindowWidth = targetWidth;
			settings.WindowHeight = targetHeight;
			AppSettingsService.Instance.SaveSettings();
		}
	}
}
