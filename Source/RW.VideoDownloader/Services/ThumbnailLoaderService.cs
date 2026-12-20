using Avalonia.Media.Imaging;
using RW.Common.Helpers;
using RW.VideoDownloader.Core.Services;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Services;

/// <summary>
/// 走统一代理配置的异步缩略图加载器（带轻量内存缓存）。
/// </summary>
public sealed class ThumbnailLoaderService {
	public static ThumbnailLoaderService Instance { get; } = new();

	private const int MaxCacheEntries = 48;
	private readonly ConcurrentDictionary<string, Bitmap> cache = new(StringComparer.Ordinal);
	private readonly ConcurrentQueue<string> insertionOrder = new();

	private ThumbnailLoaderService() {
	}

	public async Task<Bitmap?> LoadAsync(string? url, CancellationToken cancellationToken = default) {
		if (url.IsBlank()) {
			return null;
		}

		if (cache.TryGetValue(url, out Bitmap? cached)) {
			return cached;
		}

		try {
			using HttpClient client = NetworkFactory.CreateHttpClient(timeout: TimeSpan.FromSeconds(15));
			byte[] bytes = await client.GetByteArrayAsync(url, cancellationToken);
			await using MemoryStream stream = new(bytes);
			// Avalonia 的 Bitmap 基于 Skia 解码且默认线程安全：
			// 可直接在后台线程用 DecodeToWidth 按显示尺寸流式缩放解码，再直接赋给 UI 绑定属性，
			// 不像 WPF 的 BitmapImage 那样必须调用 Freeze() 否则跨线程访问就抛异常。
			Bitmap bitmap = Bitmap.DecodeToWidth(stream, 400);

			if (cache.TryAdd(url, bitmap)) {
				insertionOrder.Enqueue(url);
				while (insertionOrder.Count > MaxCacheEntries && insertionOrder.TryDequeue(out string? oldKey)) {
					_ = cache.TryRemove(oldKey, out _);
				}
			}

			return bitmap;
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			return null;
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			return null;
		}
	}
}
