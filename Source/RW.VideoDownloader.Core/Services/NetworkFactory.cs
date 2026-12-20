using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Core.Services;

public sealed record ConnectivityTestResult(string TargetName, bool Success, int? StatusCode, long ElapsedMs, string Message);

/// <summary>
/// 统一创建遵循当前代理配置的 HttpClient（.NET 10 原生支持 socks5://、http://）。
/// </summary>
public static class NetworkFactory {
	public static HttpClient CreateHttpClient(AppSettingsModel? settings = null, TimeSpan? timeout = null) {
		AppSettingsModel effective = settings ?? AppSettingsService.Instance.Model;
		SocketsHttpHandler handler = new() {
			AutomaticDecompression = DecompressionMethods.All,
			PooledConnectionLifetime = TimeSpan.FromMinutes(2),
			ConnectTimeout = TimeSpan.FromSeconds(15)
		};

		ApplyProxy(handler, effective);

		HttpClient client = new(handler, disposeHandler: true) {
			Timeout = timeout ?? TimeSpan.FromSeconds(30)
		};
		client.DefaultRequestHeaders.UserAgent.ParseAdd("RW.VideoDownloader/0.1");
		return client;
	}

	private static void ApplyProxy(SocketsHttpHandler handler, AppSettingsModel settings) {
		switch (settings.ProxyMode) {
			case ProxyMode.None:
				handler.UseProxy = false;
				break;
			case ProxyMode.System:
				handler.UseProxy = true;
				break;
			case ProxyMode.Manual:
				string? rawUrl = AppSettingsService.GetEffectiveProxyUrl(settings);
				if (rawUrl.IsNotBlank() && Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri? proxyUri)) {
					handler.UseProxy = true;
					handler.Proxy = new WebProxy(proxyUri);
				} else {
					handler.UseProxy = false;
				}
				break;
		}
	}

	public static async Task<ConnectivityTestResult> TestConnectivityAsync(
		string targetName,
		string url,
		AppSettingsModel settings,
		CancellationToken cancellationToken) {

		Stopwatch stopwatch = Stopwatch.StartNew();
		try {
			using HttpClient client = CreateHttpClient(settings, TimeSpan.FromSeconds(10));
			using HttpRequestMessage request = new(HttpMethod.Get, url);
			using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
			stopwatch.Stop();
			int code = (int)response.StatusCode;
			bool ok = code is >= 200 and < 400;
			return new ConnectivityTestResult(targetName, ok, code, stopwatch.ElapsedMilliseconds, ok ? $"HTTP {code} ({stopwatch.ElapsedMilliseconds} ms)" : $"HTTP {code}");
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			throw;
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			stopwatch.Stop();
			return new ConnectivityTestResult(targetName, false, null, stopwatch.ElapsedMilliseconds, ex.Message);
		}
	}
}
