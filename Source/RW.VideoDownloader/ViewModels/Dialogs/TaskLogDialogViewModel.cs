using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Services;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels.Dialogs;

public sealed partial class TaskLogDialogViewModel : ObservableObject {
	private readonly DownloadTaskItem task;
	private readonly Window? dialogWindow;
	private readonly IWindowInteractionService interactionService;

	public string TaskTitle => task.Title;
	public string TaskUrl => task.Url;
	public string StatusText => task.StatusText;

	[ObservableProperty]
	private string logContent = string.Empty;

	[ObservableProperty]
	private string copyButtonText = "复制日志";

	public TaskLogDialogViewModel(
		DownloadTaskItem task,
		Window? dialogWindow,
		IWindowInteractionService interactionService) {

		this.task = task;
		this.dialogWindow = dialogWindow;
		this.interactionService = interactionService;
		Refresh();
	}

	[RelayCommand]
	private void Refresh() {
		string snapshot = task.GetLogSnapshot();
		LogContent = snapshot.IsNotBlank() ? snapshot : "（暂无输出日志）";
	}

	[RelayCommand]
	private async Task CopyAsync() {
		await interactionService.SetClipboardTextAsync(LogContent);
		CopyButtonText = "已复制";
	}

	[RelayCommand]
	private void Close() => dialogWindow?.Close();
}
