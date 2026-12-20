using RW.VideoDownloader.Core.Configs;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 轻量本地文件日志，记录诊断信息与已捕获异常。
/// </summary>
public static class AppLog {
	private static readonly Lock writeLock = new();

	public static void Info(string message) => Write("INFO", message);

	public static void Warn(string message) => Write("WARN", message);

	public static void Error(string message, Exception? exception = null) {
		if (exception is not null) {
			Debug.WriteLine(exception);
			Write("ERROR", $"{message}{Environment.NewLine}{exception}");
		} else {
			Write("ERROR", message);
		}
	}

	private static void Write(string level, string message) {
		string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}";
		Debug.WriteLine(line);
		try {
			string filePath = Path.Combine(FolderConfig.LogsFolder, $"app-{DateTime.Now:yyyyMMdd}.log");
			lock (writeLock) {
				File.AppendAllText(filePath, line + Environment.NewLine);
			}
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}
}
