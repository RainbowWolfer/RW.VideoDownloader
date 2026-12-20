using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace RW.VideoDownloader.Core.Services;

public enum StructuredLineKind {
	None,
	DownloadProgress,
	PostProcess,
	DoneFilePath
}

public sealed record ParsedStructuredLine(
	StructuredLineKind Kind,
	string Status = "",
	long DownloadedBytes = 0,
	long? TotalBytes = null,
	double? SpeedBytesPerSec = null,
	double? EtaSeconds = null,
	string PostProcessor = "",
	string FilePath = "",
	double? FragmentPercent = null);

/// <summary>
/// 纯无状态 yt-dlp JSON 元数据、结构化进度行与错误文案解析器。
/// </summary>
public static class YtDlpOutputParser {
	public static MediaParseResult ParseMediaJson(string json, string originalUrl) {
		using JsonDocument doc = JsonDocument.Parse(json);
		JsonElement root = doc.RootElement;

		string type = GetString(root, "_type");
		bool isPlaylist = string.Equals(type, "playlist", StringComparison.OrdinalIgnoreCase)
			|| (root.TryGetProperty("entries", out JsonElement entriesCheck) && entriesCheck.ValueKind == JsonValueKind.Array);

		if (isPlaylist) {
			List<PlaylistEntryItem> entries = [];
			if (root.TryGetProperty("entries", out JsonElement entriesElement) && entriesElement.ValueKind == JsonValueKind.Array) {
				int index = 1;
				foreach (JsonElement item in entriesElement.EnumerateArray()) {
					if (item.ValueKind != JsonValueKind.Object) {
						continue;
					}

					string entryId = GetString(item, "id");
					string entryUrl = ResolveEntryUrl(item, entryId, originalUrl);
					if (entryUrl.IsBlank()) {
						continue;
					}

					string entryTitle = GetString(item, "title");
					if (entryTitle.IsBlank()) {
						entryTitle = entryId.IsNotBlank() ? entryId : $"未命名视频 {index}";
					}

					entries.Add(new PlaylistEntryItem {
						Index = index++,
						Id = entryId,
						Title = entryTitle,
						Url = entryUrl,
						DurationSeconds = GetDouble(item, "duration"),
						Uploader = GetString(item, "uploader").NotBlankCheck() ?? GetString(item, "channel")
					});
				}
			}

			return new MediaParseResult {
				IsPlaylist = true,
				Id = GetString(root, "id"),
				Title = GetString(root, "title").NotBlankCheck() ?? "播放列表",
				Uploader = GetString(root, "uploader").NotBlankCheck() ?? GetString(root, "channel"),
				ThumbnailUrl = ResolveBestThumbnail(root),
				OriginalUrl = originalUrl,
				Entries = entries
			};
		}

		List<MediaFormatItem> formats = [];
		if (root.TryGetProperty("formats", out JsonElement formatsElement) && formatsElement.ValueKind == JsonValueKind.Array) {
			foreach (JsonElement fmt in formatsElement.EnumerateArray()) {
				if (fmt.ValueKind != JsonValueKind.Object) {
					continue;
				}

				string formatId = GetString(fmt, "format_id");
				if (formatId.IsBlank()) {
					continue;
				}

				string vcodec = GetString(fmt, "vcodec");
				string acodec = GetString(fmt, "acodec");
				bool hasVideo = vcodec.IsNotBlank() && !string.Equals(vcodec, "none", StringComparison.OrdinalIgnoreCase);
				bool hasAudio = acodec.IsNotBlank() && !string.Equals(acodec, "none", StringComparison.OrdinalIgnoreCase);
				if (!hasVideo && !hasAudio) {
					continue;
				}

				int? height = GetInt(fmt, "height");
				int? width = GetInt(fmt, "width");
				string resolution = GetString(fmt, "resolution");
				if (resolution.IsBlank() && width is > 0 && height is > 0) {
					resolution = $"{width}x{height}";
				} else if (string.Equals(resolution, "audio only", StringComparison.OrdinalIgnoreCase)) {
					resolution = string.Empty;
				}

				long? size = GetLong(fmt, "filesize") ?? GetLong(fmt, "filesize_approx");

				formats.Add(new MediaFormatItem {
					FormatId = formatId,
					Extension = GetString(fmt, "ext"),
					Resolution = resolution,
					Height = height,
					Fps = GetDouble(fmt, "fps"),
					VideoCodec = vcodec,
					AudioCodec = acodec,
					FileSizeBytes = size,
					HasVideo = hasVideo,
					HasAudio = hasAudio,
					FormatNote = GetString(fmt, "format_note")
				});
			}
		}

		List<MediaFormatItem> sortedFormats = formats
			.OrderByDescending(f => f.HasVideo && f.HasAudio)
			.ThenByDescending(f => f.HasVideo)
			.ThenByDescending(f => f.Height ?? 0)
			.ThenByDescending(f => f.Fps ?? 0)
			.ThenByDescending(f => f.FileSizeBytes ?? 0)
			.ToList();

		return new MediaParseResult {
			IsPlaylist = false,
			Id = GetString(root, "id"),
			Title = GetString(root, "title").NotBlankCheck() ?? "未命名视频",
			Uploader = GetString(root, "uploader").NotBlankCheck() ?? GetString(root, "channel"),
			DurationSeconds = GetDouble(root, "duration"),
			ThumbnailUrl = ResolveBestThumbnail(root),
			OriginalUrl = GetString(root, "webpage_url").NotBlankCheck() ?? originalUrl,
			Formats = sortedFormats
		};
	}

	public static ParsedStructuredLine? TryParseStructuredLine(string? line) {
		if (line.IsBlank()) {
			return null;
		}

		string trimmed = line.Trim();

		if (trimmed.StartsWith($"{YtDlpArgumentBuilder.DownloadProgressPrefix}|", StringComparison.Ordinal)) {
			string[] parts = trimmed.Split('|');
			if (parts.Length < 7) {
				return null;
			}

			long downloaded = ParseFlexibleLong(parts[2]) ?? 0;
			long? total = ParseFlexibleLong(parts[3]) ?? ParseFlexibleLong(parts[4]);
			double? speed = ParseFlexibleDouble(parts[5]);
			double? eta = ParseFlexibleDouble(parts[6]);
			double? fragmentPercent = null;
			if (parts.Length >= 9) {
				double? fragIndex = ParseFlexibleDouble(parts[7]);
				double? fragCount = ParseFlexibleDouble(parts[8]);
				if (fragIndex is >= 0 && fragCount is > 0) {
					fragmentPercent = Math.Clamp(fragIndex.Value * 100d / fragCount.Value, 0, 100);
				}
			}

			return new ParsedStructuredLine(
				StructuredLineKind.DownloadProgress,
				Status: parts[1].Trim(),
				DownloadedBytes: downloaded,
				TotalBytes: total is > 0 ? total : null,
				SpeedBytesPerSec: speed is > 0 ? speed : null,
				EtaSeconds: eta is >= 0 ? eta : null,
				FragmentPercent: fragmentPercent);
		}

		if (trimmed.StartsWith($"{YtDlpArgumentBuilder.PostProcessPrefix}|", StringComparison.Ordinal)) {
			string[] parts = trimmed.Split('|');
			if (parts.Length < 3) {
				return null;
			}
			return new ParsedStructuredLine(
				StructuredLineKind.PostProcess,
				Status: parts[1].Trim(),
				PostProcessor: parts[2].Trim());
		}

		if (trimmed.StartsWith($"{YtDlpArgumentBuilder.DoneFilePathPrefix}|", StringComparison.Ordinal)) {
			string filePath = trimmed[(YtDlpArgumentBuilder.DoneFilePathPrefix.Length + 1)..].Trim();
			return new ParsedStructuredLine(
				StructuredLineKind.DoneFilePath,
				FilePath: filePath);
		}

		return null;
	}

	public static string TranslateFriendlyError(string stderr, AppSettingsModel settings) {
		if (stderr.IsBlank()) {
			return "执行失败，未收到具体错误输出，请查看日志";
		}

		string lower = stderr.ToLowerInvariant();

		if (lower.Contains("could not copy chrome cookie database")
			|| lower.Contains("failed to decrypt with dpapi")
			|| lower.Contains("could not find chrome cookies database")
			|| lower.Contains("permission denied") && lower.Contains("cookie")) {
			return "读取浏览器 Cookies 失败：请关闭对应浏览器后重试，或改用 Firefox / 导出 cookies.txt 文件";
		}

		if (lower.Contains("unable to connect to proxy") || lower.Contains("proxyerror") || lower.Contains("socks")) {
			return $"代理连接失败（当前：{settings.ProxyUrl}），请检查代理软件是否已启动";
		}

		if (lower.Contains("ffmpeg is not installed") || lower.Contains("ffmpeg not found") || lower.Contains("postprocessing: error")) {
			return "缺少 ffmpeg 或后处理失败，请在顶部点击「获取 ffmpeg」后重试";
		}

		if (lower.Contains("sign in to confirm") || lower.Contains("private video") || lower.Contains("members-only") || lower.Contains("login required")) {
			return "该视频需要登录验证，请在「设置」中启用 Firefox Cookies 或导入 cookies.txt";
		}

		if (lower.Contains("unsupported url")) {
			return "不支持该链接格式，请检查地址是否完整";
		}

		if (lower.Contains("video unavailable") || lower.Contains("has been removed")) {
			return "视频不可用、已被删除或存在地区限制";
		}

		if (lower.Contains("timed out") || lower.Contains("connection reset") || lower.Contains("network is unreachable")) {
			return "网络连接超时或被重置；若为海外站点，请在「设置」中启用代理";
		}

		string[] lines = stderr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string? errorLine = lines.LastOrDefault(l => l.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase));
		return errorLine ?? lines.LastOrDefault() ?? "执行失败，请查看日志";
	}

	private static string ResolveEntryUrl(JsonElement item, string entryId, string originalUrl) {
		string url = GetString(item, "url");
		if (url.IsNotBlank() && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) {
			return url;
		}

		string webpageUrl = GetString(item, "webpage_url");
		if (webpageUrl.IsNotBlank()) {
			return webpageUrl;
		}

		string ieKey = GetString(item, "ie_key").ToLowerInvariant();
		if (entryId.IsNotBlank()) {
			if (ieKey.Contains("youtube") || originalUrl.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) || originalUrl.Contains("youtu.be", StringComparison.OrdinalIgnoreCase)) {
				return $"https://www.youtube.com/watch?v={entryId}";
			}
			if (ieKey.Contains("bilibili") || originalUrl.Contains("bilibili.com", StringComparison.OrdinalIgnoreCase)) {
				return $"https://www.bilibili.com/video/{entryId}";
			}
		}

		return url;
	}

	private static string? ResolveBestThumbnail(JsonElement root) {
		string direct = GetString(root, "thumbnail");
		if (direct.IsNotBlank()) {
			return direct;
		}

		if (root.TryGetProperty("thumbnails", out JsonElement thumbs) && thumbs.ValueKind == JsonValueKind.Array) {
			string? bestUrl = null;
			int bestScore = -1;
			foreach (JsonElement thumb in thumbs.EnumerateArray()) {
				string url = GetString(thumb, "url");
				if (url.IsBlank()) {
					continue;
				}
				int score = GetInt(thumb, "preference") ?? 0;
				int width = GetInt(thumb, "width") ?? 0;
				int combined = score * 10000 + width;
				if (combined >= bestScore) {
					bestScore = combined;
					bestUrl = url;
				}
			}
			return bestUrl;
		}

		return null;
	}

	private static string GetString(JsonElement element, string propertyName) {
		if (!element.TryGetProperty(propertyName, out JsonElement value)) {
			return string.Empty;
		}
		return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
	}

	private static int? GetInt(JsonElement element, string propertyName) {
		if (!element.TryGetProperty(propertyName, out JsonElement value)) {
			return null;
		}
		if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int intVal)) {
			return intVal;
		}
		return null;
	}

	private static long? GetLong(JsonElement element, string propertyName) {
		if (!element.TryGetProperty(propertyName, out JsonElement value)) {
			return null;
		}
		if (value.ValueKind == JsonValueKind.Number) {
			if (value.TryGetInt64(out long longVal)) {
				return longVal;
			}
			if (value.TryGetDouble(out double doubleVal) && doubleVal >= 0) {
				return (long)doubleVal;
			}
		}
		return null;
	}

	private static double? GetDouble(JsonElement element, string propertyName) {
		if (!element.TryGetProperty(propertyName, out JsonElement value)) {
			return null;
		}
		if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double doubleVal)) {
			return doubleVal;
		}
		return null;
	}

	private static long? ParseFlexibleLong(string raw) {
		double? number = ParseFlexibleDouble(raw);
		if (number is null || number.Value < 0 || double.IsNaN(number.Value) || double.IsInfinity(number.Value)) {
			return null;
		}
		return (long)Math.Round(number.Value);
	}

	private static double? ParseFlexibleDouble(string raw) {
		string trimmed = raw.Trim();
		if (trimmed.IsBlank() || string.Equals(trimmed, "NA", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase)) {
			return null;
		}
		if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) {
			return value;
		}
		return null;
	}
}
