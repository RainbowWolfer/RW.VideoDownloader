using RW.Common.Helpers;
using RW.VideoDownloader.Core.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Core.Services;

public sealed record ProcessRunResult(int ExitCode, string StandardOutput, string StandardError);

/// <summary>
/// yt-dlp 子进程封装：ArgumentList 安全传参、强制 UTF-8、取消时杀掉整个进程树。
/// </summary>
public sealed class YtDlpClient {
	public static YtDlpClient Instance { get; } = new();

	private YtDlpClient() {
	}

	public async Task<MediaParseResult> ParseAsync(
		string url,
		CancellationToken cancellationToken,
		bool preferSingleVideo = false,
		bool forcePlaylist = false) {

		string? ytDlpPath = ToolchainService.Instance.GetEffectiveYtDlpPath();
		if (ytDlpPath.IsBlank()) {
			throw new InvalidOperationException("尚未安装 yt-dlp，请先点击顶栏「获取 yt-dlp」按钮。");
		}

		AppSettingsModel settings = AppSettingsService.Instance.Model;
		IReadOnlyList<string> args = YtDlpArgumentBuilder.BuildParseArgs(url, settings, preferSingleVideo, forcePlaylist);
		ProcessRunResult result = await RunProcessAsync(ytDlpPath, args, onStdOutLine: null, onStdErrLine: null, cancellationToken);

		if (result.ExitCode != 0 || result.StandardOutput.IsBlank()) {
			string friendly = YtDlpOutputParser.TranslateFriendlyError(result.StandardError, settings);
			AppLog.Warn($"解析失败 ({result.ExitCode}): {url} | {result.StandardError}");
			throw new InvalidOperationException(friendly);
		}

		return YtDlpOutputParser.ParseMediaJson(result.StandardOutput, url);
	}

	public async Task<ProcessRunResult> RunDownloadAsync(
		DownloadTaskItem task,
		AppSettingsModel settings,
		Action<string> onOutputLine,
		CancellationToken cancellationToken) {

		string? ytDlpPath = ToolchainService.Instance.GetEffectiveYtDlpPath();
		if (ytDlpPath.IsBlank()) {
			throw new InvalidOperationException("尚未安装 yt-dlp，请先点击顶栏「获取 yt-dlp」按钮。");
		}

		string? ffmpegPath = ToolchainService.Instance.GetEffectiveFfmpegPath();
		string? ffmpegDir = ffmpegPath.IsNotBlank() ? Path.GetDirectoryName(ffmpegPath) : null;

		IReadOnlyList<string> args = YtDlpArgumentBuilder.BuildDownloadArgs(task, settings, ffmpegDir);
		task.AppendLog($"> \"{ytDlpPath}\" {FormatArgsForLog(args)}");

		return await RunProcessAsync(
			ytDlpPath,
			args,
			onStdOutLine: onOutputLine,
			onStdErrLine: onOutputLine,
			cancellationToken);
	}

	public static async Task<ProcessRunResult> RunProcessAsync(
		string executablePath,
		IReadOnlyList<string> arguments,
		Action<string>? onStdOutLine,
		Action<string>? onStdErrLine,
		CancellationToken cancellationToken) {

		ProcessStartInfo startInfo = new() {
			FileName = executablePath,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};

		startInfo.Environment["PYTHONUTF8"] = "1";
		startInfo.Environment["PYTHONIOENCODING"] = "utf-8";

		foreach (string arg in arguments) {
			startInfo.ArgumentList.Add(arg);
		}

		using Process process = new() { StartInfo = startInfo };
		StringBuilder stdOutBuilder = new();
		StringBuilder stdErrBuilder = new();

		if (!process.Start()) {
			throw new InvalidOperationException($"无法启动进程: {executablePath}");
		}

		using CancellationTokenRegistration registration = cancellationToken.Register(() => {
			try {
				if (!process.HasExited) {
					process.Kill(entireProcessTree: true);
				}
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		});

		Task readOutTask = ReadStreamAsync(process.StandardOutput, stdOutBuilder, onStdOutLine);
		Task readErrTask = ReadStreamAsync(process.StandardError, stdErrBuilder, onStdErrLine);

		try {
			await process.WaitForExitAsync(cancellationToken);
		} catch (OperationCanceledException) {
			try {
				if (!process.HasExited) {
					process.Kill(entireProcessTree: true);
				}
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
			await Task.WhenAll(IgnoreCancellationAsync(readOutTask), IgnoreCancellationAsync(readErrTask));
			throw;
		}

		await Task.WhenAll(readOutTask, readErrTask);
		return new ProcessRunResult(process.ExitCode, stdOutBuilder.ToString(), stdErrBuilder.ToString());
	}

	private static async Task ReadStreamAsync(StreamReader reader, StringBuilder buffer, Action<string>? onLine) {
		try {
			while (true) {
				string? line = await reader.ReadLineAsync();
				if (line is null) {
					break;
				}
				buffer.AppendLine(line);
				onLine?.Invoke(line);
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private static async Task IgnoreCancellationAsync(Task task) {
		try {
			await task;
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private static string FormatArgsForLog(IReadOnlyList<string> args) {
		List<string> quoted = [];
		foreach (string arg in args) {
			if (arg.Contains(' ') || arg.Contains('"')) {
				quoted.Add($"\"{arg.Replace("\"", "\\\"")}\"");
			} else {
				quoted.Add(arg);
			}
		}
		return string.Join(' ', quoted);
	}
}
