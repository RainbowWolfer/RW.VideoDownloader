using Avalonia.Controls;

namespace RW.VideoDownloader.Views.Dialogs;

public partial class TaskLogDialog : Window {
	public TaskLogDialog() {
		// 对话框 DataContext 由 AvaloniaWindowService.ShowTaskLogDialogAsync 创建并注入
		InitializeComponent();
	}
}
