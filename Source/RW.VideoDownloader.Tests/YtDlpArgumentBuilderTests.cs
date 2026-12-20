using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using System.Collections.Generic;
using Xunit;

namespace RW.VideoDownloader.Tests;

public class YtDlpArgumentBuilderTests {
	[Fact]
	public void BuildParseArgs_IncludesIgnoreConfigFlatPlaylistAndSeparator() {
		AppSettingsModel settings = new() {
			ProxyMode = ProxyMode.Manual,
			ProxyUrl = "socks5://127.0.0.1:10808",
			CookiesMode = CookiesMode.FromBrowser,
			CookiesBrowser = "firefox",
			CookiesBrowserProfile = "default-release"
		};

		IReadOnlyList<string> args = YtDlpArgumentBuilder.BuildParseArgs("https://www.youtube.com/watch?v=dQw4w9WgXcQ", settings);

		Assert.Contains("--ignore-config", args);
		Assert.Contains("--dump-single-json", args);
		Assert.Contains("--flat-playlist", args);
		Assert.Contains("--proxy", args);
		Assert.Contains("socks5://127.0.0.1:10808", args);
		Assert.Contains("--cookies-from-browser", args);
		Assert.Contains("firefox:default-release", args);
		Assert.Equal("--", args[^2]);
		Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", args[^1]);
	}

	[Fact]
	public void BuildDownloadArgs_AudioMp3_IncludesExtractAudioFlagsAndFfmpegLocation() {
		AppSettingsModel settings = new() {
			DefaultSaveDirectory = @"D:\Downloads",
			CookiesMode = CookiesMode.CookiesFile,
			CookiesFilePath = @"D:\cookies.txt"
		};
		DownloadTaskItem task = new() {
			Url = "https://www.bilibili.com/video/BV1xx411c7mD",
			SaveDirectory = @"D:\Music",
			OutputTemplate = "%(title)s.%(ext)s",
			Preset = QualityPresetKind.AudioMp3
		};

		IReadOnlyList<string> args = YtDlpArgumentBuilder.BuildDownloadArgs(task, settings, @"C:\Tools");

		Assert.Contains("-x", args);
		Assert.Contains("--audio-format", args);
		Assert.Contains("mp3", args);
		Assert.Contains("--ffmpeg-location", args);
		Assert.Contains(@"C:\Tools", args);
		Assert.Contains("--cookies", args);
		Assert.Contains(@"D:\cookies.txt", args);
		Assert.Contains("--no-playlist", args);
		Assert.Contains("--continue", args);
		Assert.Contains("--print", args);
		Assert.Contains("--no-quiet", args);
		Assert.Contains("--progress", args);
		Assert.Contains("--progress-delta", args);
		Assert.Equal("--", args[^2]);
	}

	[Fact]
	public void BuildCommonArgs_ProxyModesMatchNetworkFactorySemantics() {
		AppSettingsModel direct = new() { ProxyMode = ProxyMode.None };
		IReadOnlyList<string> directArgs = YtDlpArgumentBuilder.BuildCommonArgs(direct);
		int directProxyIdx = -1;
		for (int i = 0; i < directArgs.Count; i++) {
			if (directArgs[i] == "--proxy") {
				directProxyIdx = i;
				break;
			}
		}
		Assert.True(directProxyIdx >= 0);
		Assert.Equal(string.Empty, directArgs[directProxyIdx + 1]);

		AppSettingsModel system = new() { ProxyMode = ProxyMode.System };
		IReadOnlyList<string> systemArgs = YtDlpArgumentBuilder.BuildCommonArgs(system);
		Assert.DoesNotContain("--proxy", systemArgs);
	}

	[Fact]
	public void BuildDownloadArgs_CustomFormat_UsesExactFormatId() {
		AppSettingsModel settings = new();
		DownloadTaskItem task = new() {
			Url = "https://example.com/v",
			SaveDirectory = @"D:\Videos",
			Preset = QualityPresetKind.CustomFormat,
			CustomFormatId = "137+140"
		};

		IReadOnlyList<string> args = YtDlpArgumentBuilder.BuildDownloadArgs(task, settings, null);

		int fIndex = -1;
		for (int i = 0; i < args.Count; i++) {
			if (args[i] == "-f") {
				fIndex = i;
				break;
			}
		}

		Assert.True(fIndex >= 0);
		Assert.Equal("137+140", args[fIndex + 1]);
		Assert.DoesNotContain("--merge-output-format", args);
	}
}
