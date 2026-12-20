using Avalonia.Controls;

namespace RW.VideoDownloader.Views.Dialogs;

public partial class SettingsDialog : Window {
	public SettingsDialog() {
		// 对话框 DataContext 由 AvaloniaWindowService.ShowSettingsDialogAsync 创建并注入
		InitializeComponent();
	}
}
