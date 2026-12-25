using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.ViewModels.Dialogs;
using RW.VideoDownloader.Views.Dialogs;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Services;

public interface IWindowInteractionService {
	Task<string?> PickFolderAsync(string title, string? initialPath = null, Window? owner = null);
	Task<string?> PickFileAsync(string title, IReadOnlyList<string>? extensions = null, Window? owner = null);
	Task<string?> GetClipboardTextAsync();
	Task SetClipboardTextAsync(string text);
	Task<PlaylistSelectionResult?> ShowPlaylistDialogAsync(MediaParseResult playlist);
	Task<bool> ShowSettingsDialogAsync();
	Task ShowTaskLogDialogAsync(DownloadTaskItem task);
	Task<ConfirmDialogChoice> ShowConfirmDialogAsync(
		string title,
		string message,
		string primaryText,
		string cancelText = "取消",
		string? secondaryText = null,
		bool isPrimaryDanger = false);
}

/// <summary>
/// 基于 Avalonia Window / StorageProvider / IClipboard 的跨平台界面交互服务。
/// 对比 WPF：
/// 1. 不能直接 new Win32 的 OpenFileDialog / FolderBrowserDialog，统一通过 TopLevel.StorageProvider 异步打开系统对话框；
/// 2. 没有全局静态 Clipboard 类，剪贴板同样挂在 TopLevel 上且所有读写 API 均为异步 Task；
/// 3. 模态对话框支持泛型 await dialog.ShowDialog&lt;TResult&gt;(owner) 直接返回强类型结果（WPF 只能同步阻塞返回 bool?）。
/// </summary>
public sealed class AvaloniaWindowService : IWindowInteractionService {
	private readonly Window mainWindow;

	public AvaloniaWindowService(Window mainWindow) {
		this.mainWindow = mainWindow;
	}

	public async Task<string?> PickFolderAsync(string title, string? initialPath = null, Window? owner = null) {
		// TopLevel 是窗口（桌面端）或顶层视图（移动端/Web）的抽象根；StorageProvider 与 Clipboard 都从它获取
		TopLevel? topLevel = TopLevel.GetTopLevel(owner ?? mainWindow);
		if (topLevel is null || !topLevel.StorageProvider.CanPickFolder) {
			return null;
		}

		IStorageFolder? startFolder = null;
		if (initialPath.IsNotBlank()) {
			startFolder = await topLevel.StorageProvider.TryGetFolderFromPathAsync(initialPath);
		}

		IReadOnlyList<IStorageFolder> picked = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions {
			Title = title,
			AllowMultiple = false,
			SuggestedStartLocation = startFolder
		});

		// 返回的 IStorageFolder 抽象了本地路径与沙箱 URI（Android/Web），桌面端用 TryGetLocalPath() 取真实文件系统路径
		return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
	}

	public async Task<string?> PickFileAsync(string title, IReadOnlyList<string>? extensions = null, Window? owner = null) {
		TopLevel? topLevel = TopLevel.GetTopLevel(owner ?? mainWindow);
		if (topLevel is null || !topLevel.StorageProvider.CanOpen) {
			return null;
		}

		List<FilePickerFileType> fileTypes = [];
		if (extensions is { Count: > 0 }) {
			List<string> patterns = [];
			foreach (string ext in extensions) {
				patterns.Add(ext.StartsWith("*.", System.StringComparison.Ordinal) ? ext : $"*.{ext.TrimStart('.')}");
			}
			fileTypes.Add(new FilePickerFileType("支持的文件") { Patterns = patterns });
		}
		fileTypes.Add(FilePickerFileTypes.All);

		IReadOnlyList<IStorageFile> picked = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
			Title = title,
			AllowMultiple = false,
			FileTypeFilter = fileTypes
		});

		// 返回的 IStorageFolder 抽象了本地路径与沙箱 URI（Android/Web），桌面端用 TryGetLocalPath() 取真实文件系统路径
		return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
	}

	public async Task<string?> GetClipboardTextAsync() {
		IClipboard? clipboard = TopLevel.GetTopLevel(mainWindow)?.Clipboard;
		if (clipboard is null) {
			return null;
		}
		// Avalonia 12 推荐使用 ClipboardExtensions.TryGetTextAsync / SetTextAsync（旧版 GetTextAsync 已移除或废弃）
		return await clipboard.TryGetTextAsync();
	}

	public async Task SetClipboardTextAsync(string text) {
		IClipboard? clipboard = TopLevel.GetTopLevel(mainWindow)?.Clipboard;
		if (clipboard is null) {
			return;
		}
		await clipboard.SetTextAsync(text);
	}

	public async Task<PlaylistSelectionResult?> ShowPlaylistDialogAsync(MediaParseResult playlist) {
		PlaylistSelectDialog dialog = new();
		PlaylistSelectDialogViewModel vm = new(playlist, dialog, this);
		dialog.DataContext = vm;
		// 真异步模态弹出：对话框内调用 dialog.Close(result) 即可将强类型结果直接返回给这里
		return await dialog.ShowDialog<PlaylistSelectionResult?>(mainWindow);
	}

	public async Task<bool> ShowSettingsDialogAsync() {
		SettingsDialog dialog = new();
		SettingsDialogViewModel vm = new(dialog, this);
		dialog.DataContext = vm;
		return await dialog.ShowDialog<bool>(mainWindow);
	}

	public async Task ShowTaskLogDialogAsync(DownloadTaskItem task) {
		TaskLogDialog dialog = new();
		TaskLogDialogViewModel vm = new(task, dialog, this);
		dialog.DataContext = vm;
		await dialog.ShowDialog(mainWindow);
	}

	public async Task<ConfirmDialogChoice> ShowConfirmDialogAsync(
		string title,
		string message,
		string primaryText,
		string cancelText = "取消",
		string? secondaryText = null,
		bool isPrimaryDanger = false) {

		ConfirmDialog dialog = new();
		ConfirmDialogViewModel vm = new(dialog, title, message, primaryText, cancelButtonText: cancelText, secondaryButtonText: secondaryText, isPrimaryDanger: isPrimaryDanger);
		dialog.DataContext = vm;
		ConfirmDialogChoice? result = await dialog.ShowDialog<ConfirmDialogChoice?>(mainWindow);
		return result ?? ConfirmDialogChoice.Canceled;
	}
}
