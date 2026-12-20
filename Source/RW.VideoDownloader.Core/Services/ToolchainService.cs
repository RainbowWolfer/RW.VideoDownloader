using RW.Common.Helpers;
using RW.VideoDownloader.Core.Configs;
using RW.VideoDownloader.Core.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Core.Services;

public sealed record ToolchainStatus(
	bool YtDlpAvailable,
	string? YtDlpPath,
	string? YtDlpVersion,
	bool YtDlpIsManaged,
	bool FfmpegAvailable,
	string? FfmpegPath,
	string? FfmpegVersion,
	bool FfmpegIsManaged);

public sealed record ToolchainProgress(string Message, double? Percent = null);

/// <summary>
/// 自管 yt-dlp 与 ffmpeg 工具链检测、首次下载与主动更新服务。
/// </summary>
public sealed partial class ToolchainService {
	public static ToolchainService Instance { get; } = new();

	private const string YtDlpReleaseBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
	private const string YtDlpNightlyBase = "https://github.com/yt-dlp/yt-dlp-nightly-builds/releases/latest/download/";
	private const string FfmpegWin64Url = "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip";
	private const string FfmpegLinux64Url = "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-linux64-gpl.tar.xz";

	public ToolchainStatus CurrentStatus { get; private set; } = new(false, null, null, false, false, null, null, false);

	public event EventHandler<ToolchainStatus>? StatusChanged;

	private ToolchainService() {
	}

	public string ManagedYtDlpFileName => OperatingSystem.IsWindows()
		? "yt-dlp.exe"
		: RuntimeInformation.ProcessArchitecture == Architecture.Arm64
			? "yt-dlp_linux_aarch64"
			: "yt-dlp_linux";

	public string ManagedYtDlpPath => Path.Combine(FolderConfig.ToolsFolder, ManagedYtDlpFileName);

	public string ManagedFfmpegPath => Path.Combine(FolderConfig.ToolsFolder, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
	public string ManagedFfprobePath => Path.Combine(FolderConfig.ToolsFolder, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");

	public string? GetEffectiveYtDlpPath() {
		string custom = AppSettingsService.Instance.Model.CustomYtDlpPath;
		if (custom.IsNotBlank() && File.Exists(custom)) {
			return custom;
		}
		if (File.Exists(ManagedYtDlpPath)) {
			return ManagedYtDlpPath;
		}
		return null;
	}

	public string? GetEffectiveFfmpegPath() {
		string custom = AppSettingsService.Instance.Model.CustomFfmpegPath;
		if (custom.IsNotBlank() && File.Exists(custom)) {
			return custom;
		}
		if (File.Exists(ManagedFfmpegPath)) {
			return ManagedFfmpegPath;
		}
		if (!OperatingSystem.IsWindows()) {
			return PlatformShellService.FindExecutableInPath("ffmpeg");
		}
		return null;
	}

	public async Task<ToolchainStatus> RefreshStatusAsync(CancellationToken cancellationToken = default) {
		string? ytDlpPath = GetEffectiveYtDlpPath();
		string? ytDlpVersion = null;
		bool ytDlpManaged = ytDlpPath is not null && PathsEqual(ytDlpPath, ManagedYtDlpPath);
		if (ytDlpPath.IsNotBlank()) {
			ytDlpVersion = await ProbeVersionAsync(ytDlpPath, ["--version"], cancellationToken);
		}

		string? ffmpegPath = GetEffectiveFfmpegPath();
		string? ffmpegVersion = null;
		bool ffmpegManaged = ffmpegPath is not null && PathsEqual(ffmpegPath, ManagedFfmpegPath);
		if (ffmpegPath.IsNotBlank()) {
			string? raw = await ProbeVersionAsync(ffmpegPath, ["-version"], cancellationToken);
			ffmpegVersion = ExtractFfmpegVersion(raw);
		}

		CurrentStatus = new ToolchainStatus(
			YtDlpAvailable: ytDlpPath.IsNotBlank() && ytDlpVersion.IsNotBlank(),
			YtDlpPath: ytDlpPath,
			YtDlpVersion: ytDlpVersion,
			YtDlpIsManaged: ytDlpManaged,
			FfmpegAvailable: ffmpegPath.IsNotBlank() && ffmpegVersion.IsNotBlank(),
			FfmpegPath: ffmpegPath,
			FfmpegVersion: ffmpegVersion,
			FfmpegIsManaged: ffmpegManaged);

		StatusChanged?.Invoke(this, CurrentStatus);
		return CurrentStatus;
	}

	public async Task<string> InstallOrUpdateYtDlpAsync(
		IProgress<ToolchainProgress>? progress,
		CancellationToken cancellationToken) {

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		string? effectivePath = GetEffectiveYtDlpPath();
		bool isManaged = effectivePath is not null && PathsEqual(effectivePath, ManagedYtDlpPath);

		if (effectivePath.IsNotBlank() && isManaged) {
			progress?.Report(new ToolchainProgress("正在检查 yt-dlp 更新..."));
			string? oldVersion = CurrentStatus.YtDlpVersion;
			IReadOnlyList<string> updateArgs = YtDlpArgumentBuilder.BuildUpdateArgs(settings);
			ProcessRunResult updateResult = await YtDlpClient.RunProcessAsync(effectivePath, updateArgs, null, null, cancellationToken);
			string combined = $"{updateResult.StandardOutput}{Environment.NewLine}{updateResult.StandardError}".Trim();

			if (updateResult.ExitCode == 0) {
				ToolchainStatus status = await RefreshStatusAsync(cancellationToken);
				if (combined.Contains("up to date", StringComparison.OrdinalIgnoreCase)) {
					return $"yt-dlp 已是最新版本 ({status.YtDlpVersion ?? oldVersion ?? "未知"})";
				}
				return $"yt-dlp 更新完成：{oldVersion ?? "旧版本"} → {status.YtDlpVersion ?? "最新"}";
			}

			AppLog.Warn($"yt-dlp -U 失败 ({updateResult.ExitCode})，尝试重新下载: {combined}");
			progress?.Report(new ToolchainProgress("自带更新失败，正在重新拉取最新文件..."));
		} else if (effectivePath.IsNotBlank() && !isManaged) {
			throw new InvalidOperationException("当前正在使用自定义路径的 yt-dlp，请手动更新或清空自定义路径后再自动更新。");
		}

		string assetName = ManagedYtDlpFileName;
		string downloadUrl = (settings.UpdateChannel == UpdateChannel.Nightly ? YtDlpNightlyBase : YtDlpReleaseBase) + assetName;
		string tempFile = Path.Combine(FolderConfig.TempFolder, $"{assetName}.download.tmp");

		try {
			await DownloadFileWithProgressAsync(downloadUrl, tempFile, "yt-dlp", settings, progress, cancellationToken);
			_ = Directory.CreateDirectory(FolderConfig.ToolsFolder);
			File.Move(tempFile, ManagedYtDlpPath, overwrite: true);
			PlatformShellService.EnsureExecutablePermission(ManagedYtDlpPath);

			ToolchainStatus refreshed = await RefreshStatusAsync(cancellationToken);
			if (!refreshed.YtDlpAvailable) {
				throw new InvalidOperationException("yt-dlp 下载完成但无法正常执行，请检查文件是否完整或安全软件拦截。");
			}
			return $"yt-dlp 已安装就绪 ({refreshed.YtDlpVersion})";
		} finally {
			TryDeleteFile(tempFile);
		}
	}

	public async Task<string> InstallFfmpegAsync(
		IProgress<ToolchainProgress>? progress,
		CancellationToken cancellationToken) {

		AppSettingsModel settings = AppSettingsService.Instance.Model;

		if (OperatingSystem.IsWindows()) {
			string tempZip = Path.Combine(FolderConfig.TempFolder, "ffmpeg-win64-gpl.zip.tmp");
			string tempFfmpeg = Path.Combine(FolderConfig.TempFolder, "ffmpeg.exe.tmp");
			string tempFfprobe = Path.Combine(FolderConfig.TempFolder, "ffprobe.exe.tmp");
			try {
				await DownloadFileWithProgressAsync(FfmpegWin64Url, tempZip, "ffmpeg", settings, progress, cancellationToken);
				progress?.Report(new ToolchainProgress("正在解压 ffmpeg 与 ffprobe..."));

				await Task.Run(() => {
					using ZipArchive archive = ZipFile.OpenRead(tempZip);
					ZipArchiveEntry? ffmpegEntry = archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
					ZipArchiveEntry? ffprobeEntry = archive.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffprobe.exe", StringComparison.OrdinalIgnoreCase));

					if (ffmpegEntry is null) {
						throw new InvalidOperationException("压缩包中未找到 bin/ffmpeg.exe。");
					}

					ffmpegEntry.ExtractToFile(tempFfmpeg, overwrite: true);
					if (ffprobeEntry is not null) {
						ffprobeEntry.ExtractToFile(tempFfprobe, overwrite: true);
					}

					_ = Directory.CreateDirectory(FolderConfig.ToolsFolder);
					File.Move(tempFfmpeg, ManagedFfmpegPath, overwrite: true);
					if (File.Exists(tempFfprobe)) {
						File.Move(tempFfprobe, ManagedFfprobePath, overwrite: true);
					}
				}, cancellationToken);

				ToolchainStatus refreshed = await RefreshStatusAsync(cancellationToken);
				return refreshed.FfmpegAvailable
					? $"ffmpeg 已安装就绪 ({refreshed.FfmpegVersion})"
					: throw new InvalidOperationException("ffmpeg 解压完成但版本校验失败。");
			} finally {
				TryDeleteFile(tempZip);
				TryDeleteFile(tempFfmpeg);
				TryDeleteFile(tempFfprobe);
			}
		}

		if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64) {
			string? tarPath = PlatformShellService.FindExecutableInPath("tar");
			if (tarPath.IsBlank()) {
				throw new InvalidOperationException("未找到 tar 命令，请使用系统包管理器安装 ffmpeg（例如 sudo apt install ffmpeg）。");
			}

			string tempArchive = Path.Combine(FolderConfig.TempFolder, "ffmpeg-linux64-gpl.tar.xz.tmp");
			string extractDir = Path.Combine(FolderConfig.TempFolder, "ffmpeg-extract");
			try {
				await DownloadFileWithProgressAsync(FfmpegLinux64Url, tempArchive, "ffmpeg", settings, progress, cancellationToken);
				progress?.Report(new ToolchainProgress("正在解压 ffmpeg..."));

				if (Directory.Exists(extractDir)) {
					Directory.Delete(extractDir, recursive: true);
				}
				_ = Directory.CreateDirectory(extractDir);

				ProcessRunResult tarResult = await YtDlpClient.RunProcessAsync(tarPath, ["-xJf", tempArchive, "-C", extractDir], null, null, cancellationToken);
				if (tarResult.ExitCode != 0) {
					throw new InvalidOperationException($"解压 ffmpeg 失败，请手动执行 sudo apt install ffmpeg ({tarResult.StandardError.Trim()})");
				}

				string? extractedFfmpeg = Directory.EnumerateFiles(extractDir, "ffmpeg", SearchOption.AllDirectories)
					.FirstOrDefault(p => p.Contains("/bin/", StringComparison.Ordinal));
				string? extractedFfprobe = Directory.EnumerateFiles(extractDir, "ffprobe", SearchOption.AllDirectories)
					.FirstOrDefault(p => p.Contains("/bin/", StringComparison.Ordinal));

				if (extractedFfmpeg.IsBlank()) {
					throw new InvalidOperationException("解压后未找到 bin/ffmpeg。");
				}

				_ = Directory.CreateDirectory(FolderConfig.ToolsFolder);
				File.Move(extractedFfmpeg, ManagedFfmpegPath, overwrite: true);
				PlatformShellService.EnsureExecutablePermission(ManagedFfmpegPath);
				if (extractedFfprobe.IsNotBlank()) {
					File.Move(extractedFfprobe, ManagedFfprobePath, overwrite: true);
					PlatformShellService.EnsureExecutablePermission(ManagedFfprobePath);
				}

				ToolchainStatus refreshed = await RefreshStatusAsync(cancellationToken);
				return $"ffmpeg 已安装就绪 ({refreshed.FfmpegVersion})";
			} finally {
				TryDeleteFile(tempArchive);
				try {
					if (Directory.Exists(extractDir)) {
						Directory.Delete(extractDir, recursive: true);
					}
				} catch (Exception ex) {
					Debug.WriteLine(ex);
				}
			}
		}

		throw new PlatformNotSupportedException("当前平台请通过系统包管理器安装 ffmpeg，或在「设置」中指定 ffmpeg 路径。");
	}

	private static async Task DownloadFileWithProgressAsync(
		string url,
		string destinationPath,
		string displayName,
		AppSettingsModel settings,
		IProgress<ToolchainProgress>? progress,
		CancellationToken cancellationToken) {

		_ = Directory.CreateDirectory(Path.GetDirectoryName(destinationPath) ?? FolderConfig.TempFolder);
		progress?.Report(new ToolchainProgress($"正在连接并下载 {displayName}...", 0));

		using HttpClient client = NetworkFactory.CreateHttpClient(settings, TimeSpan.FromMinutes(10));
		using HttpResponseMessage response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
		_ = response.EnsureSuccessStatusCode();

		long? totalBytes = response.Content.Headers.ContentLength;
		await using Stream networkStream = await response.Content.ReadAsStreamAsync(cancellationToken);
		await using FileStream fileStream = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

		byte[] buffer = new byte[81920];
		long totalRead = 0;
		DateTimeOffset lastReport = DateTimeOffset.MinValue;

		while (true) {
			int read = await networkStream.ReadAsync(buffer, cancellationToken);
			if (read == 0) {
				break;
			}
			await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
			totalRead += read;

			DateTimeOffset now = DateTimeOffset.Now;
			if ((now - lastReport).TotalMilliseconds >= 120 || (totalBytes is > 0 && totalRead >= totalBytes.Value)) {
				lastReport = now;
				double? percent = totalBytes is > 0 ? Math.Clamp(totalRead * 100d / totalBytes.Value, 0, 100) : null;
				string text = totalBytes is > 0
					? $"正在下载 {displayName}: {totalRead.FileSizeToString()} / {totalBytes.Value.FileSizeToString()} ({percent:0.0}%)"
					: $"正在下载 {displayName}: {totalRead.FileSizeToString()}";
				progress?.Report(new ToolchainProgress(text, percent));
			}
		}
	}

	private static async Task<string?> ProbeVersionAsync(string path, IReadOnlyList<string> args, CancellationToken cancellationToken) {
		try {
			using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
			ProcessRunResult result = await YtDlpClient.RunProcessAsync(path, args, null, null, timeoutCts.Token);
			if (result.ExitCode != 0) {
				return null;
			}
			return result.StandardOutput
				.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.FirstOrDefault();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			return null;
		}
	}

	private static string? ExtractFfmpegVersion(string? firstLine) {
		if (firstLine.IsBlank()) {
			return null;
		}
		Match match = FfmpegVersionRegex().Match(firstLine);
		if (!match.Success) {
			return "已就绪";
		}
		string raw = match.Groups[1].Value;
		// 精简 git nightly 长版本号（如 N-130332-g6dcf0b21bd-20261219 -> N-130332）
		Match nightlyMatch = FfmpegNightlyShortRegex().Match(raw);
		return nightlyMatch.Success ? nightlyMatch.Groups[1].Value : raw;
	}

	private static bool PathsEqual(string left, string right) {
		StringComparison comparison = OperatingSystem.IsWindows()
			? StringComparison.OrdinalIgnoreCase
			: StringComparison.Ordinal;
		return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), comparison);
	}

	private static void TryDeleteFile(string path) {
		try {
			if (File.Exists(path)) {
				File.Delete(path);
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	[GeneratedRegex(@"ffmpeg version\s+([^\s]+)", RegexOptions.IgnoreCase)]
	private static partial Regex FfmpegVersionRegex();

	[GeneratedRegex(@"^(N-\d+)-g[0-9a-f]+", RegexOptions.IgnoreCase)]
	private static partial Regex FfmpegNightlyShortRegex();
}
