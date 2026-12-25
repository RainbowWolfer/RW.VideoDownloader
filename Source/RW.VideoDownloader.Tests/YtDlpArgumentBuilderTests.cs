using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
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
	public void IsMixedVideoAndPlaylistUrl_DistinguishesMixedFromPurePlaylistAndSingleVideo() {
		Assert.True(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PL12345"));
		Assert.True(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl("https://youtu.be/dQw4w9WgXcQ?list=RDdQw4w9WgXcQ"));
		Assert.True(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl("https://www.youtube.com/shorts/abc123XYZ?list=PL999"));

		Assert.False(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl("https://www.youtube.com/playlist?list=PL12345"));
		Assert.False(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl("https://www.youtube.com/watch?v=dQw4w9WgXcQ"));
		Assert.False(YtDlpArgumentBuilder.IsMixedVideoAndPlaylistUrl(string.Empty));
	}

	[Fact]
	public void BuildParseArgs_PreferSingleVideoAndForcePlaylist_EmitsExpectedFlags() {
		AppSettingsModel settings = new();
		const string mixedUrl = "https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PL12345";

		IReadOnlyList<string> singleFirstArgs = YtDlpArgumentBuilder.BuildParseArgs(mixedUrl, settings, preferSingleVideo: true);
		Assert.Contains("--no-playlist", singleFirstArgs);
		Assert.DoesNotContain("--yes-playlist", singleFirstArgs);

		IReadOnlyList<string> expandPlaylistArgs = YtDlpArgumentBuilder.BuildParseArgs(mixedUrl, settings, forcePlaylist: true);
		Assert.Contains("--yes-playlist", expandPlaylistArgs);
		Assert.DoesNotContain("--no-playlist", expandPlaylistArgs);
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

	[Fact]
	public void DownloadTaskItem_FindAndDeleteResidualTempFiles_CleansOnlyIncompleteResiduals() {
		string tempDir = Path.Combine(Path.GetTempPath(), "RW.VD.ResidualTest." + Guid.NewGuid().ToString("N"));
		_ = Directory.CreateDirectory(tempDir);
		try {
			string videoDest = Path.Combine(tempDir, "Demo [abc123].f137.mp4");
			string partFile = videoDest + ".part";
			string ytdlFile = videoDest + ".ytdl";
			string audioTemp = Path.Combine(tempDir, "Demo [abc123].f140.m4a");
			string unrelatedFile = Path.Combine(tempDir, "KeepMe.mp4");

			File.WriteAllBytes(partFile, [1, 2, 3, 4]);
			File.WriteAllBytes(ytdlFile, [5, 6]);
			File.WriteAllBytes(audioTemp, [7, 8, 9]);
			File.WriteAllBytes(unrelatedFile, [9, 9, 9]);

			DownloadTaskItem failedTask = new() {
				Title = "Demo",
				Url = "https://example.com/watch?v=abc123",
				SaveDirectory = tempDir,
				Status = DownloadTaskStatus.Canceled
			};
			failedTask.RegisterDestinationPath(videoDest);
			failedTask.RegisterDestinationPath(audioTemp);

			IReadOnlyList<FileInfo> found = failedTask.FindResidualTempFiles();
			Assert.Equal(3, found.Count);

			(int deletedCount, long freedBytes) = failedTask.DeleteResidualTempFiles();
			Assert.Equal(3, deletedCount);
			Assert.Equal(9L, freedBytes);
			Assert.False(File.Exists(partFile));
			Assert.False(File.Exists(ytdlFile));
			Assert.False(File.Exists(audioTemp));
			Assert.True(File.Exists(unrelatedFile));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}
}
