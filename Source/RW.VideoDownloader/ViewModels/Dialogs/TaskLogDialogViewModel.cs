using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Services;
using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels.Dialogs;

public sealed partial class TaskLogDialogViewModel : ObservableObject {
	private readonly DownloadTaskItem task;
	private readonly Window? dialogWindow;
	private readonly IWindowInteractionService interactionService;
	private int refreshScheduled;
	private bool isDetached;

	public string TaskTitle => task.Title;
	public string TaskUrl => task.Url;
	public string StatusText => task.StatusText;

	[ObservableProperty]
	private string logContent = string.Empty;

	[ObservableProperty]
	private string copyButtonText = "复制日志";

	[ObservableProperty]
	private bool autoScrollToEnd = true;

	public TaskLogDialogViewModel(
		DownloadTaskItem task,
		Window? dialogWindow,
		IWindowInteractionService interactionService) {

		this.task = task;
		this.dialogWindow = dialogWindow;
		this.interactionService = interactionService;

		Refresh();

		task.LogUpdated += OnTaskLogUpdated;
		task.PropertyChanged += OnTaskPropertyChanged;
		if (dialogWindow is not null) {
			dialogWindow.Closed += OnDialogClosed;
		}
	}

	public void Detach() {
		if (isDetached) {
			return;
		}
		isDetached = true;
		task.LogUpdated -= OnTaskLogUpdated;
		task.PropertyChanged -= OnTaskPropertyChanged;
		if (dialogWindow is not null) {
			dialogWindow.Closed -= OnDialogClosed;
		}
	}

	private void OnDialogClosed(object? sender, EventArgs e) => Detach();

	private void OnTaskPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (isDetached) {
			return;
		}
		if (e.PropertyName == nameof(DownloadTaskItem.StatusText)) {
			Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(StatusText)));
		}
	}

	private void OnTaskLogUpdated(object? sender, EventArgs e) {
		if (isDetached) {
			return;
		}
		if (Interlocked.CompareExchange(ref refreshScheduled, 1, 0) == 0) {
			_ = ScheduleThrottledRefreshAsync();
		}
	}

	private async Task ScheduleThrottledRefreshAsync() {
		await Task.Delay(250);
		_ = Interlocked.Exchange(ref refreshScheduled, 0);
		if (isDetached) {
			return;
		}
		Dispatcher.UIThread.Post(() => {
			if (!isDetached) {
				Refresh();
			}
		});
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
