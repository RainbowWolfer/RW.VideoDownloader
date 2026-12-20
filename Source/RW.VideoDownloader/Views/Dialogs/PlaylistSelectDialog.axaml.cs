using Avalonia.Controls;

namespace RW.VideoDownloader.Views.Dialogs;

public partial class PlaylistSelectDialog : Window {
	public PlaylistSelectDialog() {
		// 对话框 DataContext 由 AvaloniaWindowService.ShowPlaylistDialogAsync 创建并注入
		InitializeComponent();
	}
}
