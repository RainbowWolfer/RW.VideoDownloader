using RW.VideoDownloader.Core.Models;
using RW.VideoDownloader.Core.Services;
using Xunit;

namespace RW.VideoDownloader.Tests;

public class YtDlpOutputParserTests {
	[Fact]
	public void ParseMediaJson_SingleVideo_ParsesMetadataAndFormats() {
		const string json = """
			{
				"id": "abc123",
				"title": "测试视频标题",
				"uploader": "测试UP主",
				"duration": 185.5,
				"webpage_url": "https://www.bilibili.com/video/BV1test",
				"thumbnails": [
					{ "url": "https://img.example.com/small.jpg", "width": 320, "preference": 0 },
					{ "url": "https://img.example.com/large.jpg", "width": 1280, "preference": 1 }
				],
				"formats": [
					{ "format_id": "251", "ext": "webm", "vcodec": "none", "acodec": "opus", "resolution": "audio only", "filesize": 1200000 },
					{ "format_id": "137", "ext": "mp4", "vcodec": "avc1", "acodec": "none", "width": 1920, "height": 1080, "fps": 60, "filesize": 55000000 },
					{ "format_id": "22", "ext": "mp4", "vcodec": "avc1", "acodec": "mp4a", "width": 1280, "height": 720, "fps": 30, "filesize_approx": 25000000 }
				]
			}
			""";

		MediaParseResult result = YtDlpOutputParser.ParseMediaJson(json, "https://www.bilibili.com/video/BV1test");

		Assert.False(result.IsPlaylist);
		Assert.Equal("abc123", result.Id);
		Assert.Equal("测试视频标题", result.Title);
		Assert.Equal("03:05", result.DurationText);
		Assert.Equal("https://img.example.com/large.jpg", result.ThumbnailUrl);
		Assert.Equal(3, result.Formats.Count);
		Assert.Equal("22", result.Formats[0].FormatId);
		Assert.Equal("137", result.Formats[1].FormatId);
		Assert.Equal("251", result.Formats[2].FormatId);
	}

	[Fact]
	public void ParseMediaJson_Playlist_ResolvesRelativeYouTubeUrls() {
		const string json = """
			{
				"_type": "playlist",
				"id": "PL12345",
				"title": "合集示例",
				"entries": [
					{ "id": "vid1", "title": "第一集", "ie_key": "Youtube", "duration": 60 },
					{ "id": "vid2", "title": "第二集", "url": "https://www.youtube.com/watch?v=vid2", "duration": 120 }
				]
			}
			""";

		MediaParseResult result = YtDlpOutputParser.ParseMediaJson(json, "https://www.youtube.com/playlist?list=PL12345");

		Assert.True(result.IsPlaylist);
		Assert.Equal("合集示例", result.Title);
		Assert.Equal(2, result.Entries.Count);
		Assert.Equal("https://www.youtube.com/watch?v=vid1", result.Entries[0].Url);
		Assert.Equal("https://www.youtube.com/watch?v=vid2", result.Entries[1].Url);
	}

	[Fact]
	public void TryParseStructuredLine_HandlesDownloadPostProcessAndDone() {
		ParsedStructuredLine? dl = YtDlpOutputParser.TryParseStructuredLine("[RW_DL]|downloading|524288|NA|1048576|262144.5|2.0");
		Assert.NotNull(dl);
		Assert.Equal(StructuredLineKind.DownloadProgress, dl.Kind);
		Assert.Equal(524288, dl.DownloadedBytes);
		Assert.Equal(1048576, dl.TotalBytes);
		Assert.Equal(262144.5, dl.SpeedBytesPerSec);
		Assert.Equal(2.0, dl.EtaSeconds);

		ParsedStructuredLine? pp = YtDlpOutputParser.TryParseStructuredLine("[RW_PP]|started|Merger");
		Assert.NotNull(pp);
		Assert.Equal(StructuredLineKind.PostProcess, pp.Kind);
		Assert.Equal("Merger", pp.PostProcessor);

		ParsedStructuredLine? done = YtDlpOutputParser.TryParseStructuredLine(@"[RW_DONE]|D:\Downloads\Sample [abc].mp4");
		Assert.NotNull(done);
		Assert.Equal(StructuredLineKind.DoneFilePath, done.Kind);
		Assert.Equal(@"D:\Downloads\Sample [abc].mp4", done.FilePath);

		ParsedStructuredLine? frag = YtDlpOutputParser.TryParseStructuredLine("[RW_DL]|downloading|102400|NA|NA|51200|10|5|20");
		Assert.NotNull(frag);
		Assert.Equal(StructuredLineKind.DownloadProgress, frag.Kind);
		Assert.Null(frag.TotalBytes);
		Assert.Equal(25.0, frag.FragmentPercent);
	}

	[Fact]
	public void TranslateFriendlyError_RecognizesCommonFailures() {
		AppSettingsModel settings = new() { ProxyUrl = "socks5://127.0.0.1:10808" };

		Assert.Contains("Firefox", YtDlpOutputParser.TranslateFriendlyError("ERROR: Could not copy Chrome cookie database", settings));
		Assert.Contains("代理连接失败", YtDlpOutputParser.TranslateFriendlyError("ERROR: Unable to connect to proxy", settings));
		Assert.Contains("ffmpeg", YtDlpOutputParser.TranslateFriendlyError("ERROR: ffmpeg is not installed", settings));
		Assert.Contains("登录", YtDlpOutputParser.TranslateFriendlyError("ERROR: Sign in to confirm you're not a bot", settings));
	}
}
