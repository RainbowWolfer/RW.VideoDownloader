using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RW.Common.Helpers;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Services;

/// <summary>
/// 面向虚拟化列表的异步网络图片附加属性（复用 ThumbnailLoaderService 内存缓存）。
/// 核心模型层（Core）不引用 Avalonia Bitmap，UI 层通过 services:AsyncImageLoader.SourceUrl="{Binding ThumbnailUrl}"
/// 即可按需异步加载缩略图，并在容器回收复用时自动取消旧请求、防止图片串位。
/// </summary>
public sealed class AsyncImageLoader {
	public static readonly AttachedProperty<string?> SourceUrlProperty =
		AvaloniaProperty.RegisterAttached<AsyncImageLoader, Image, string?>("SourceUrl");

	private static readonly AttachedProperty<CancellationTokenSource?> LoadCtsProperty =
		AvaloniaProperty.RegisterAttached<AsyncImageLoader, Image, CancellationTokenSource?>("LoadCts");

	static AsyncImageLoader() {
		SourceUrlProperty.Changed.AddClassHandler<Image>(OnSourceUrlChanged);
	}

	private AsyncImageLoader() {
	}

	public static string? GetSourceUrl(Image element) => element.GetValue(SourceUrlProperty);

	public static void SetSourceUrl(Image element, string? value) => element.SetValue(SourceUrlProperty, value);

	private static void OnSourceUrlChanged(Image image, AvaloniaPropertyChangedEventArgs e) {
		CancelPending(image);
		image.Source = null;

		string? url = e.NewValue as string;
		if (url.IsBlank() || Design.IsDesignMode) {
			return;
		}

		CancellationTokenSource cts = new();
		image.SetValue(LoadCtsProperty, cts);
		_ = LoadAndApplyAsync(image, url, cts);
	}

	private static async Task LoadAndApplyAsync(Image image, string url, CancellationTokenSource cts) {
		try {
			Bitmap? bitmap = await ThumbnailLoaderService.Instance.LoadAsync(url, cts.Token);
			if (bitmap is null || cts.IsCancellationRequested) {
				return;
			}

			Dispatcher.UIThread.Post(() => {
				if (!cts.IsCancellationRequested && string.Equals(GetSourceUrl(image), url, StringComparison.Ordinal)) {
					image.Source = bitmap;
				}
			});
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private static void CancelPending(Image image) {
		CancellationTokenSource? previous = image.GetValue(LoadCtsProperty);
		if (previous is null) {
			return;
		}

		image.SetValue(LoadCtsProperty, null);
		try {
			previous.Cancel();
			previous.Dispose();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}
}
