using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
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

		string? proxyUrl = AppSettingsService.GetEffectiveProxyUrl(settings);
		if (proxyUrl.IsNotBlank()) {
			args.Add("--proxy");
			args.Add(proxyUrl);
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

	public static IReadOnlyList<string> BuildParseArgs(string url, AppSettingsModel settings) {
		List<string> args = [
			.. BuildCommonArgs(settings),
			"--dump-single-json",
			"--flat-playlist",
			"--no-warnings",
			"--",
			url.Trim()
		];
		return args;
	}

	public static IReadOnlyList<string> BuildUpdateArgs(AppSettingsModel settings) {
		List<string> args = [
			"--ignore-config",
			"--encoding",
			"utf-8"
		];

		string? proxyUrl = AppSettingsService.GetEffectiveProxyUrl(settings);
		if (proxyUrl.IsNotBlank()) {
			args.Add("--proxy");
			args.Add(proxyUrl);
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
			$"download:{DownloadProgressPrefix}|%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s",
			"--progress-template",
			$"postprocess:{PostProcessPrefix}|%(progress.status)s|%(progress.postprocessor)s",
			"--print",
			$"after_move:{DoneFilePathPrefix}|%(filepath)s"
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
