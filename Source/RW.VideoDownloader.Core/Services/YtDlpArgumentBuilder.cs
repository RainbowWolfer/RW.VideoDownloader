using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using System;
using System.Collections.Generic;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 纯无状态 yt-dlp 命令行参数构建器（供 ProcessStartInfo.ArgumentList 逐项添加）。
/// </summary>
public static class YtDlpArgumentBuilder {
	public const string DownloadProgressPrefix = "[RW_DL]";
	public const string PostProcessPrefix = "[RW_PP]";
	public const string DoneFilePathPrefix = "[RW_DONE]";

	public static IReadOnlyList<string> BuildCommonArgs(AppSettingsModel settings) {
		List<string> args = [
			"--ignore-config",
			"--encoding",
			"utf-8"
		];

		// 与 NetworkFactory 严格对齐三种代理语义：
		// - Manual: 显式传入用户代理地址
		// - None: 传入 --proxy "" 强制直连，避免 yt-dlp 隐式走系统代理而 HttpClient 直连造成行为分裂
		// - System: 不传 --proxy，让 yt-dlp 跟随系统代理
		if (settings.ProxyMode == ProxyMode.Manual) {
			string? proxyUrl = AppSettingsService.GetEffectiveProxyUrl(settings);
			if (proxyUrl.IsNotBlank()) {
				args.Add("--proxy");
				args.Add(proxyUrl);
			}
		} else if (settings.ProxyMode == ProxyMode.None) {
			args.Add("--proxy");
			args.Add(string.Empty);
		}

		switch (settings.CookiesMode) {
			case CookiesMode.FromBrowser when settings.CookiesBrowser.IsNotBlank(): {
				string spec = settings.CookiesBrowser.Trim();
				if (settings.CookiesBrowserProfile.IsNotBlank()) {
					spec = $"{spec}:{settings.CookiesBrowserProfile.Trim()}";
				}
				args.Add("--cookies-from-browser");
				args.Add(spec);
				break;
			}
			case CookiesMode.CookiesFile when settings.CookiesFilePath.IsNotBlank():
				args.Add("--cookies");
				args.Add(settings.CookiesFilePath.Trim());
				break;
		}

		return args;
	}

	public static IReadOnlyList<string> BuildParseArgs(
		string url,
		AppSettingsModel settings,
		bool preferSingleVideo = false,
		bool forcePlaylist = false) {

		List<string> args = [
			.. BuildCommonArgs(settings),
			"--dump-single-json",
			"--flat-playlist",
			"--no-warnings"
		];

		if (preferSingleVideo) {
			args.Add("--no-playlist");
		} else if (forcePlaylist) {
			args.Add("--yes-playlist");
		}

		args.Add("--");
		args.Add(url.Trim());
		return args;
	}

	/// <summary>
	/// 判断链接是否同时携带了单集标识与播放列表参数（例如 YouTube watch?v=xxx&amp;list=PLyyy 或 youtu.be/xxx?list=PLyyy）。
	/// 命中时默认优先秒解当前单视频，避免误拉取整套大合集。
	/// </summary>
	public static bool IsMixedVideoAndPlaylistUrl(string? url) {
		if (url.IsBlank() || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)) {
			return false;
		}

		string query = uri.Query;
		if (query.IsBlank() || !ContainsQueryKey(query, "list")) {
			return false;
		}

		string host = uri.Host.ToLowerInvariant();
		string path = uri.AbsolutePath;

		if (host.EndsWith("youtu.be", StringComparison.Ordinal)) {
			return path.Trim('/').Length > 0;
		}

		if (host.Contains("youtube.com", StringComparison.Ordinal)) {
			if (ContainsQueryKey(query, "v")) {
				return true;
			}
			if (path.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/live/", StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}

		return false;
	}

	private static bool ContainsQueryKey(string query, string key) {
		string trimmed = query.TrimStart('?');
		if (trimmed.IsBlank()) {
			return false;
		}

		string[] pairs = trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries);
		foreach (string pair in pairs) {
			int eqIdx = pair.IndexOf('=');
			string name = eqIdx >= 0 ? pair[..eqIdx] : pair;
			string val = eqIdx >= 0 ? pair[(eqIdx + 1)..] : string.Empty;
			if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase) && val.IsNotBlank()) {
				return true;
			}
		}

		return false;
	}

	public static IReadOnlyList<string> BuildUpdateArgs(AppSettingsModel settings) {
		List<string> args = [
			"--ignore-config",
			"--encoding",
			"utf-8"
		];

		// 与 NetworkFactory 严格对齐三种代理语义：
		// - Manual: 显式传入用户代理地址
		// - None: 传入 --proxy "" 强制直连，避免 yt-dlp 隐式走系统代理而 HttpClient 直连造成行为分裂
		// - System: 不传 --proxy，让 yt-dlp 跟随系统代理
		if (settings.ProxyMode == ProxyMode.Manual) {
			string? proxyUrl = AppSettingsService.GetEffectiveProxyUrl(settings);
			if (proxyUrl.IsNotBlank()) {
				args.Add("--proxy");
				args.Add(proxyUrl);
			}
		} else if (settings.ProxyMode == ProxyMode.None) {
			args.Add("--proxy");
			args.Add(string.Empty);
		}

		if (settings.UpdateChannel == UpdateChannel.Nightly) {
			args.Add("--update-to");
			args.Add("nightly");
		} else {
			args.Add("-U");
		}

		return args;
	}

	public static IReadOnlyList<string> BuildDownloadArgs(
		DownloadTaskItem task,
		AppSettingsModel settings,
		string? ffmpegDirectory) {

		List<string> args = [
			.. BuildCommonArgs(settings),
			"--newline",
			"--continue",
			"--no-playlist",
			"--progress-template",
			$"download:{DownloadProgressPrefix}|%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(progress.fragment_index)s|%(progress.fragment_count)s",
			"--progress-template",
			$"postprocess:{PostProcessPrefix}|%(progress.status)s|%(progress.postprocessor)s",
			"--print",
			$"after_move:{DoneFilePathPrefix}|%(filepath)s",
			// 关键避坑：--print 会隐式启用 --quiet 静默模式，导致 [RW_DL] 进度行与普通日志被吞掉；
			// 必须显式跟上 --no-quiet --progress，并用 --progress-delta 限制刷新频率约 4Hz 防刷爆 UI 队列。
			"--no-quiet",
			"--progress",
			"--progress-delta",
			"0.25"
		];

		if (ffmpegDirectory.IsNotBlank()) {
			args.Add("--ffmpeg-location");
			args.Add(ffmpegDirectory);
		}

		QualityPresetOption preset = QualityPresetOption.GetByKind(task.Preset);
		if (task.Preset == QualityPresetKind.CustomFormat && task.CustomFormatId.IsNotBlank()) {
			args.Add("-f");
			args.Add(task.CustomFormatId.Trim());
		} else if (preset.IsAudioOnly) {
			args.Add("-f");
			args.Add(preset.FormatSelector);
			args.Add("-x");
			if (preset.AudioFormat.IsNotBlank()) {
				args.Add("--audio-format");
				args.Add(preset.AudioFormat);
			}
			args.Add("--audio-quality");
			args.Add("0");
		} else {
			args.Add("-f");
			args.Add(preset.FormatSelector);
			if (preset.MergeToMp4) {
				args.Add("--merge-output-format");
				args.Add("mp4");
			}
		}

		string saveDir = task.SaveDirectory.IsNotBlank() ? task.SaveDirectory : settings.DefaultSaveDirectory;
		string template = task.OutputTemplate.IsNotBlank() ? task.OutputTemplate : AppSettingsModel.DefaultFileNameTemplate;

		args.Add("-P");
		args.Add(saveDir);
		args.Add("-o");
		args.Add(template);
		args.Add("--");
		args.Add(task.Url.Trim());

		return args;
	}
}
