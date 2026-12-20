using Avalonia.Data.Converters;
using RW.VideoDownloader.Core.Models;
using System;
using System.Globalization;

namespace RW.VideoDownloader.Converters;

/// <summary>
/// 布尔取反转换器。
/// 提示：Avalonia 编译期绑定在 IsVisible/IsEnabled 等属性上原生支持 "!Prop" 取反写法（如 IsVisible="{Binding !IsParsing}"），
/// 通常不再需要像 WPF 那样到处挂 InverseBooleanConverter；这里仅保留给双向绑定或特殊场景备用。
/// </summary>
public sealed class InverseBooleanConverter : IValueConverter {
	public static readonly InverseBooleanConverter Instance = new();

	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is bool b ? !b : true;

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is bool b ? !b : false;
}

/// <summary>
/// 状态枚举转布尔转换器：配合 XAML 的 Classes.xxx="{Binding Status, Converter=...}" 动态切换 CSS 样式类。
/// 为什么不直接在这里返回 Brush？因为 Avalonia 切换深浅色主题时不会自动重跑 IValueConverter，
/// 把颜色交给 SharedStyles.axaml 的 ThemeDictionaries + DynamicResource 才是惯用且无 Bug 的做法。
/// </summary>
public sealed class StatusEqualsConverter : IValueConverter {
	public static readonly StatusEqualsConverter IsQueued = new(DownloadTaskStatus.Queued);
	public static readonly StatusEqualsConverter IsActiveDownload = new(DownloadTaskStatus.Downloading, DownloadTaskStatus.PostProcessing);
	public static readonly StatusEqualsConverter IsCompleted = new(DownloadTaskStatus.Completed);
	public static readonly StatusEqualsConverter IsFailed = new(DownloadTaskStatus.Failed);
	public static readonly StatusEqualsConverter IsCanceled = new(DownloadTaskStatus.Canceled);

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
