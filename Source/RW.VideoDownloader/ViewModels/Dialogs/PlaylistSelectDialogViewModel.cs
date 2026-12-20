using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace RW.VideoDownloader.ViewModels.Dialogs;

public sealed partial class SelectablePlaylistEntry : ObservableObject {
	public PlaylistEntryItem Entry { get; }

	[ObservableProperty]
	private bool isSelected = true;

	public int Index => Entry.Index;
	public string Title => Entry.Title;
	public string DurationText => Entry.DurationText;
	public string Uploader => Entry.Uploader;

	public SelectablePlaylistEntry(PlaylistEntryItem entry) {
		Entry = entry;
	}
}

public sealed record PlaylistSelectionResult(
	IReadOnlyList<PlaylistEntryItem> Entries,
	QualityPresetOption Preset,
	string SaveDirectory,
	bool CreateSubfolder);

public sealed partial class PlaylistSelectDialogViewModel : ObservableObject {
	private readonly Window? dialogWindow;
	private readonly IWindowInteractionService interactionService;
	private readonly List<SelectablePlaylistEntry> allEntries;

	public string PlaylistTitle { get; }
	public int TotalCount => allEntries.Count;
	public IReadOnlyList<QualityPresetOption> Presets { get; } = QualityPresetOption.PlaylistPresets;

	public ObservableCollection<SelectablePlaylistEntry> FilteredEntries { get; } = [];

	[ObservableProperty]
	private string searchKeyword = string.Empty;

	[ObservableProperty]
	private QualityPresetOption selectedPreset;

	[ObservableProperty]
	private string saveDirectory;

	[ObservableProperty]
	private bool createSubfolder;

	// [NotifyCanExecuteChangedFor]：当 SelectedCount 变化时，自动通知 ConfirmCommand 重新评估 CanConfirm()
	// （对应 WPF 中调用 CommandManager.InvalidateRequerySuggested() 或 DelegateCommand.RaiseCanExecuteChanged()）
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(ConfirmButtonText))]
	[NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
	private int selectedCount;

	public string ConfirmButtonText => $"加入下载队列（已选 {SelectedCount} 集）";

	public PlaylistSelectDialogViewModel(
		MediaParseResult playlist,
		Window? dialogWindow,
		IWindowInteractionService interactionService) {

		this.dialogWindow = dialogWindow;
		this.interactionService = interactionService;

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		PlaylistTitle = playlist.Title;
		selectedPreset = Presets.FirstOrDefault(p => p.Kind == settings.DefaultQualityPreset) ?? Presets[0];
		saveDirectory = settings.DefaultSaveDirectory;
		createSubfolder = settings.CreatePlaylistSubfolder;

		allEntries = playlist.Entries.Select(e => {
			SelectablePlaylistEntry item = new(e);
			item.PropertyChanged += (_, args) => {
				if (args.PropertyName == nameof(SelectablePlaylistEntry.IsSelected)) {
					UpdateSelectedCount();
				}
			};
			return item;
		}).ToList();

		ApplyFilter();
		UpdateSelectedCount();
	}

	partial void OnSearchKeywordChanged(string value) => ApplyFilter();

	private void ApplyFilter() {
		FilteredEntries.Clear();
		string key = SearchKeyword.TrimmedSafeString();
		foreach (SelectablePlaylistEntry entry in allEntries) {
			if (key.IsBlank() || entry.Title.Contains(key, StringComparison.OrdinalIgnoreCase) || entry.Uploader.Contains(key, StringComparison.OrdinalIgnoreCase)) {
				FilteredEntries.Add(entry);
			}
		}
	}

	private void UpdateSelectedCount() => SelectedCount = allEntries.Count(e => e.IsSelected);

	private bool CanConfirm() => SelectedCount > 0;

	[RelayCommand]
	private void SelectAllVisible() {
		foreach (SelectablePlaylistEntry entry in FilteredEntries) {
			entry.IsSelected = true;
		}
		UpdateSelectedCount();
	}

	[RelayCommand]
	private void InvertVisibleSelection() {
		foreach (SelectablePlaylistEntry entry in FilteredEntries) {
			entry.IsSelected = !entry.IsSelected;
		}
		UpdateSelectedCount();
	}

	[RelayCommand]
	private async Task BrowseSaveDirectoryAsync() {
		string? folder = await interactionService.PickFolderAsync("选择播放列表保存目录", SaveDirectory, dialogWindow);
		if (folder.IsNotBlank()) {
			SaveDirectory = folder;
		}
	}

	// CanExecute 绑定到 CanConfirm 方法，数量为 0 时确认按钮自动置灰禁用
	[RelayCommand(CanExecute = nameof(CanConfirm))]
	private void Confirm() {
		List<PlaylistEntryItem> chosen = allEntries
			.Where(e => e.IsSelected)
			.Select(e => e.Entry)
			.ToList();

		dialogWindow?.Close(new PlaylistSelectionResult(chosen, SelectedPreset, SaveDirectory, CreateSubfolder));
	}

	[RelayCommand]
	private void Cancel() => dialogWindow?.Close(null);
}
