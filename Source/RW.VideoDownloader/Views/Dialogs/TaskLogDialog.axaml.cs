using Avalonia.Controls;
using Avalonia.Threading;
using RW.VideoDownloader.ViewModels.Dialogs;
using System;
using System.ComponentModel;

namespace RW.VideoDownloader.Views.Dialogs;

public partial class TaskLogDialog : Window {
	private TaskLogDialogViewModel? attachedVm;

	public TaskLogDialog() {
		// 对话框 DataContext 由 AvaloniaWindowService.ShowTaskLogDialogAsync 创建并注入
		InitializeComponent();
		DataContextChanged += OnWindowDataContextChanged;
		Opened += OnWindowOpened;
		Closed += OnWindowClosed;
	}

	private void OnWindowDataContextChanged(object? sender, EventArgs e) {
		if (attachedVm is not null) {
			attachedVm.PropertyChanged -= OnViewModelPropertyChanged;
		}
		attachedVm = DataContext as TaskLogDialogViewModel;
		if (attachedVm is not null) {
			attachedVm.PropertyChanged += OnViewModelPropertyChanged;
		}
	}

	private void OnWindowOpened(object? sender, EventArgs e) => ScrollToBottomIfEnabled();

	private void OnWindowClosed(object? sender, EventArgs e) {
		if (attachedVm is not null) {
			attachedVm.PropertyChanged -= OnViewModelPropertyChanged;
			attachedVm.Detach();
			attachedVm = null;
		}
	}

	private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName is nameof(TaskLogDialogViewModel.LogContent) or nameof(TaskLogDialogViewModel.AutoScrollToEnd)) {
			ScrollToBottomIfEnabled();
		}
	}

	private void ScrollToBottomIfEnabled() {
		if (attachedVm is not { AutoScrollToEnd: true }) {
			return;
		}
		Dispatcher.UIThread.Post(() => {
			string? text = LogTextBox.Text;
			LogTextBox.CaretIndex = text?.Length ?? 0;
		}, DispatcherPriority.Background);
	}
}
