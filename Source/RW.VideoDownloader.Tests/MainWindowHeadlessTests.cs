using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using RW.VideoDownloader.Services;
using RW.VideoDownloader.ViewModels;
using RW.VideoDownloader.ViewModels.Dialogs;
using RW.VideoDownloader.Views;
using RW.VideoDownloader.Views.Dialogs;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace RW.VideoDownloader.Tests;

public class MainWindowHeadlessTests {
	private sealed class StubInteractionService : IWindowInteractionService {
		public Task<string?> PickFolderAsync(string title, string? initialPath = null, Window? owner = null) => Task.FromResult<string?>(null);
		public Task<string?> PickFileAsync(string title, IReadOnlyList<string>? extensions = null, Window? owner = null) => Task.FromResult<string?>(null);
		public Task<string?> GetClipboardTextAsync() => Task.FromResult<string?>("https://www.bilibili.com/video/BV1test");
		public Task SetClipboardTextAsync(string text) => Task.CompletedTask;
		public Task<PlaylistSelectionResult?> ShowPlaylistDialogAsync(MediaParseResult playlist) => Task.FromResult<PlaylistSelectionResult?>(null);
		public Task<bool> ShowSettingsDialogAsync() => Task.FromResult(false);
		public Task ShowTaskLogDialogAsync(DownloadTaskItem task) => Task.CompletedTask;
	}

	// [AvaloniaFact] 会在 Avalonia 无头 UI 线程上执行测试，可以直接 new Window()、Show() 并断言可视树与绑定状态
	[AvaloniaFact]
	public void MainWindow_BindsAndFiltersQueueAndRespectsInputLimits() {
		DownloadQueueService.Instance.Tasks.Clear();

		MainWindow window = new();
		MainWindowViewModel vm = new(new StubInteractionService());
		window.DataContext = vm;
		window.Show();

		// GetVisualDescendants() 是 Avalonia 内置可视树遍历扩展方法（无需像 WPF 那样手写递归 VisualTreeHelper）；
		// 过滤 TemplatedParent is null 可排除第三方控件模板（如 NumericUpDown / ComboBox）内部自带的 TextBox。
		List<TextBox> textBoxes = window.GetVisualDescendants().OfType<TextBox>().Where(tb => tb.TemplatedParent is null).ToList();
		Assert.NotEmpty(textBoxes);
		foreach (TextBox tb in textBoxes) {
			Assert.True(tb.MaxLength > 0);
		}
		Assert.Contains(textBoxes, tb => tb.MaxLength == InputLimits.Url);

		// 验证队列筛选更新
		DownloadTaskItem completed = new() {
			Title = "已完成视频",
			Url = "https://example.com/1",
			Status = DownloadTaskStatus.Completed,
			ProgressPercent = 100
		};
		DownloadTaskItem failed = new() {
			Title = "失败视频",
			Url = "https://example.com/2",
			Status = DownloadTaskStatus.Failed,
			ErrorMessage = "网络超时"
		};

		DownloadQueueService.Instance.Tasks.Add(completed);
		DownloadQueueService.Instance.Tasks.Add(failed);

		Assert.Equal(2, vm.AllCount);
		Assert.Equal(1, vm.CompletedCount);
		Assert.Equal(1, vm.FailedCount);
		Assert.True(vm.HasCompletedTasks);

		vm.SetFilterCommand.Execute(QueueFilterMode.Completed);
		Assert.Single(vm.FilteredTasks);
		Assert.Equal("已完成视频", vm.FilteredTasks[0].Title);

		vm.SetFilterCommand.Execute(QueueFilterMode.Failed);
		Assert.Single(vm.FilteredTasks);
		Assert.Equal("失败视频", vm.FilteredTasks[0].Title);

		window.Close();
		DownloadQueueService.Instance.Tasks.Clear();
	}

	[AvaloniaFact]
	public void Dialogs_InstantiateAndBindCleanly() {
		StubInteractionService stub = new();

		SettingsDialog settingsDialog = new();
		settingsDialog.DataContext = new SettingsDialogViewModel(settingsDialog, stub);
		settingsDialog.Show();
		List<TextBox> settingsTextBoxes = settingsDialog.GetVisualDescendants().OfType<TextBox>().Where(tb => tb.TemplatedParent is null).ToList();
		Assert.Equal(7, settingsTextBoxes.Count);
		Assert.All(settingsTextBoxes, tb => Assert.True(tb.MaxLength > 0));
		settingsDialog.Close();

		MediaParseResult playlist = new() {
			IsPlaylist = true,
			Title = "测试合集",
			Entries = [
				new PlaylistEntryItem { Index = 1, Id = "1", Title = "EP1", Url = "https://example.com/1", DurationSeconds = 90 },
				new PlaylistEntryItem { Index = 2, Id = "2", Title = "EP2", Url = "https://example.com/2", DurationSeconds = 120 }
			]
		};
		PlaylistSelectDialog playlistDialog = new();
		PlaylistSelectDialogViewModel playlistVm = new(playlist, playlistDialog, stub);
		playlistDialog.DataContext = playlistVm;
		playlistDialog.Show();
		Assert.Equal(2, playlistVm.SelectedCount);
		playlistVm.SearchKeyword = "EP1";
		Assert.Single(playlistVm.FilteredEntries);
		playlistDialog.Close();

		DownloadTaskItem task = new() { Title = "日志测试", Url = "https://example.com/log" };
		task.AppendLog("line 1");
		TaskLogDialog logDialog = new();
		TaskLogDialogViewModel logVm = new(task, logDialog, stub);
		logDialog.DataContext = logVm;
		logDialog.Show();
		Assert.Contains("line 1", logVm.LogContent);
		logDialog.Close();
	}

	[AvaloniaFact]
	public void DesignData_ViewModels_PopulateCleanly() {
		DownloadQueueService.Instance.Tasks.Clear();

		MainWindowViewModel mainVm = DesignData.MainWindow;
		Assert.NotNull(mainVm.ParsedMedia);
		Assert.True(mainVm.AllCount >= 4);

		SettingsDialogViewModel settingsVm = DesignData.SettingsDialog;
		Assert.NotEmpty(settingsVm.ProxyTestResult);

		PlaylistSelectDialogViewModel playlistVm = DesignData.PlaylistSelectDialog;
		Assert.Equal(4, playlistVm.TotalCount);

		TaskLogDialogViewModel logVm = DesignData.TaskLogDialog;
		Assert.Contains("[RW_DL]", logVm.LogContent);

		DownloadQueueService.Instance.Tasks.Clear();
	}
}
