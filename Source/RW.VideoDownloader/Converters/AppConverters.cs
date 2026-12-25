using Avalonia.Data.Converters;
using RW.VideoDownloader.Core.Models;
using System;
using System.Globalization;

namespace RW.VideoDownloader.Converters;

/// <summary>
/// 状态枚举转布尔转换器：配合 XAML 的 Classes.xxx="{Binding Status, Converter=...}" 动态切换 CSS 样式类。
/// 为什么不直接在这里返回 Brush？因为 Avalonia 切换深浅色主题时不会自动重跑 IValueConverter，
/// 把颜色交给 ThemeResources.axaml + BadgeStyles.axaml 的 ThemeDictionaries + DynamicResource 才是惯用且无 Bug 的做法。
/// </summary>
public sealed class StatusEqualsConverter : IValueConverter {
	public static readonly StatusEqualsConverter IsQueued = new(DownloadTaskStatus.Queued);
	public static readonly StatusEqualsConverter IsActiveDownload = new(DownloadTaskStatus.Downloading, DownloadTaskStatus.PostProcessing);
	public static readonly StatusEqualsConverter IsCompleted = new(DownloadTaskStatus.Completed);
	public static readonly StatusEqualsConverter IsFailed = new(DownloadTaskStatus.Failed);

	private readonly DownloadTaskStatus[] targets;

	private StatusEqualsConverter(params DownloadTaskStatus[] targets) {
		this.targets = targets;
	}

	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		if (value is not DownloadTaskStatus status) {
			return false;
		}
		foreach (DownloadTaskStatus target in targets) {
			if (status == target) {
				return true;
			}
		}
		return false;
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}
