using System.Collections.Generic;
using System.Linq;

namespace RW.VideoDownloader.Core.Models;

public enum QualityPresetKind {
	BestMp4,
	Video2160p,
	Video1080p,
	Video720p,
	AudioMp3,
	AudioM4a,
	AudioFlac,
	CustomFormat
}

/// <summary>
/// 画质/音频提取预设定义。
/// </summary>
public sealed record QualityPresetOption(
	QualityPresetKind Kind,
	string DisplayName,
	string BadgeText,
	string Description,
	string FormatSelector,
	bool IsAudioOnly,
	string? AudioFormat,
	bool MergeToMp4,
	bool RequiresFfmpeg) {

	public static IReadOnlyList<QualityPresetOption> All { get; } = [
		new(
			QualityPresetKind.BestMp4,
			"最佳画质 (MP4)",
			"最佳",
			"自动选择最高分辨率视频与音频并封装为 MP4",
			"bv*+ba/b",
			false,
			null,
			true,
			true),
		new(
			QualityPresetKind.Video2160p,
			"4K 超清 (2160p)",
			"4K",
			"最高 2160p 视频与音频合并为 MP4",
			"bv*[height<=2160]+ba/b[height<=2160]/b",
			false,
			null,
			true,
			true),
		new(
			QualityPresetKind.Video1080p,
			"1080p 高清",
			"1080p",
			"最高 1080p 视频与音频合并为 MP4",
			"bv*[height<=1080]+ba/b[height<=1080]/b",
			false,
			null,
			true,
			true),
		new(
			QualityPresetKind.Video720p,
			"720p 标清",
			"720p",
			"最高 720p 视频与音频合并为 MP4",
			"bv*[height<=720]+ba/b[height<=720]/b",
			false,
			null,
			true,
			true),
		new(
			QualityPresetKind.AudioMp3,
			"仅音频 (MP3)",
			"MP3",
			"提取音轨并转码为高品质 MP3（VBR 0）",
			"ba/b",
			true,
			"mp3",
			false,
			true),
		new(
			QualityPresetKind.AudioM4a,
			"仅音频 (M4A)",
			"M4A",
			"提取音轨并封装为 M4A",
			"ba[ext=m4a]/ba/b",
			true,
			"m4a",
			false,
			true),
		new(
			QualityPresetKind.AudioFlac,
			"仅音频 (FLAC)",
			"FLAC",
			"提取音轨并转为无损容器 FLAC",
			"ba/b",
			true,
			"flac",
			false,
			true),
		new(
			QualityPresetKind.CustomFormat,
			"自定义流",
			"自定义",
			"手动指定 yt-dlp format_id",
			string.Empty,
			false,
			null,
			false,
			false)
	];

	public static IReadOnlyList<QualityPresetOption> PlaylistPresets { get; } =
		All.Where(p => p.Kind != QualityPresetKind.CustomFormat).ToList();

	public static QualityPresetOption GetByKind(QualityPresetKind kind) =>
		All.FirstOrDefault(p => p.Kind == kind) ?? All[0];

	public override string ToString() => DisplayName;
}
