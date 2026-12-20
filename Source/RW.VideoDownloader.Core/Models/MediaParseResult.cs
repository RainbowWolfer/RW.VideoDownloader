using RW.Common.Helpers;
using System;
using System.Collections.Generic;

namespace RW.VideoDownloader.Core.Models;

/// <summary>
/// yt-dlp 解析后的单视频或播放列表元数据。
/// </summary>
public sealed class MediaParseResult {
	public bool IsPlaylist { get; init; }
	public string Id { get; init; } = string.Empty;
	public string Title { get; init; } = string.Empty;
	public string Uploader { get; init; } = string.Empty;
	public double? DurationSeconds { get; init; }
	public string? ThumbnailUrl { get; init; }
	public string OriginalUrl { get; init; } = string.Empty;
	public IReadOnlyList<MediaFormatItem> Formats { get; init; } = [];
	public IReadOnlyList<PlaylistEntryItem> Entries { get; init; } = [];

	public string DurationText => FormatDuration(DurationSeconds);

	public string SubtitleText {
		get {
			List<string> parts = [];
			if (Uploader.IsNotBlank()) {
				parts.Add(Uploader);
			}
			if (IsPlaylist) {
				parts.Add($"共 {Entries.Count} 集");
			} else if (DurationSeconds is > 0) {
				parts.Add(DurationText);
			}
			return string.Join(" · ", parts);
		}
	}

	public static string FormatDuration(double? seconds) {
		if (seconds is null || seconds.Value <= 0 || double.IsNaN(seconds.Value) || double.IsInfinity(seconds.Value)) {
			return "--:--";
		}

		TimeSpan span = TimeSpan.FromSeconds(seconds.Value);
		return span.TotalHours >= 1
			? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}"
			: $"{span.Minutes:D2}:{span.Seconds:D2}";
	}
}

public sealed class MediaFormatItem {
	public string FormatId { get; init; } = string.Empty;
	public string Extension { get; init; } = string.Empty;
	public string Resolution { get; init; } = string.Empty;
	public int? Height { get; init; }
	public double? Fps { get; init; }
	public string VideoCodec { get; init; } = string.Empty;
	public string AudioCodec { get; init; } = string.Empty;
	public long? FileSizeBytes { get; init; }
	public bool HasVideo { get; init; }
	public bool HasAudio { get; init; }
	public string FormatNote { get; init; } = string.Empty;

	public string DisplayLabel {
		get {
			List<string> parts = [$"{FormatId} ({Extension})"];
			if (HasVideo && !HasAudio) {
				parts.Add(Resolution.IsNotBlank() ? $"{Resolution} 仅视频" : "仅视频");
			} else if (!HasVideo && HasAudio) {
				parts.Add("仅音频");
			} else if (Resolution.IsNotBlank()) {
				parts.Add($"{Resolution} 音视频");
			}

			if (Fps is > 0) {
				parts.Add($"{Math.Round(Fps.Value)}fps");
			}

			if (FormatNote.IsNotBlank()) {
				parts.Add(FormatNote);
			}

			if (FileSizeBytes is > 0) {
				parts.Add(FileSizeBytes.Value.FileSizeToString());
			}

			return string.Join(" · ", parts);
		}
	}

	public override string ToString() => DisplayLabel;
}

public sealed class PlaylistEntryItem {
	public int Index { get; init; }
	public string Id { get; init; } = string.Empty;
	public string Title { get; init; } = string.Empty;
	public string Url { get; init; } = string.Empty;
	public double? DurationSeconds { get; init; }
	public string Uploader { get; init; } = string.Empty;

	public string DurationText => MediaParseResult.FormatDuration(DurationSeconds);
}
