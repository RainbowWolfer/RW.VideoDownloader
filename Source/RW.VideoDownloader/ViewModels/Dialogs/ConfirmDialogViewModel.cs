using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;

namespace RW.VideoDownloader.ViewModels.Dialogs;

public enum ConfirmDialogChoice {
	Canceled = 0,
	Primary = 1,
	Secondary = 2
}

public sealed partial class ConfirmDialogViewModel : ObservableObject {
	private readonly Window? dialogWindow;

	public string Title { get; }
	public string Message { get; }
	public string PrimaryButtonText { get; }
	public string SecondaryButtonText { get; }
	public string CancelButtonText { get; }
	public bool IsPrimaryDanger { get; }
	public bool HasSecondaryButton => SecondaryButtonText.IsNotBlank();

	public ConfirmDialogViewModel(
		Window? dialogWindow,
		string title,
		string message,
		string primaryButtonText,
		string cancelButtonText = "取消",
		string? secondaryButtonText = null,
		bool isPrimaryDanger = false) {

		this.dialogWindow = dialogWindow;
		Title = title;
		Message = message;
		PrimaryButtonText = primaryButtonText;
		CancelButtonText = cancelButtonText;
		SecondaryButtonText = secondaryButtonText ?? string.Empty;
		IsPrimaryDanger = isPrimaryDanger;
	}

	[RelayCommand]
	private void SelectPrimary() => dialogWindow?.Close(ConfirmDialogChoice.Primary);

	[RelayCommand]
	private void SelectSecondary() => dialogWindow?.Close(ConfirmDialogChoice.Secondary);

	[RelayCommand]
	private void Cancel() => dialogWindow?.Close(ConfirmDialogChoice.Canceled);
}
