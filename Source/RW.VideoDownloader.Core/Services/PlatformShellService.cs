using RW.Common.Helpers;
using System;
using System.Diagnostics;
using System.IO;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 跨平台系统外壳辅助（打开目录、定位文件、Linux 可执行权限、PATH 探测）。
/// </summary>
public static class PlatformShellService {
	public static void OpenFolder(string folderPath) {
		if (folderPath.IsBlank()) {
			return;
		}

		try {
			if (!Directory.Exists(folderPath)) {
				_ = Directory.CreateDirectory(folderPath);
			}

			ProcessStartInfo startInfo = OperatingSystem.IsWindows()
				? new ProcessStartInfo("explorer.exe") { UseShellExecute = false }
				: OperatingSystem.IsMacOS()
					? new ProcessStartInfo("open") { UseShellExecute = false }
					: new ProcessStartInfo("xdg-open") { UseShellExecute = false };

			startInfo.ArgumentList.Add(folderPath);
			_ = Process.Start(startInfo);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error($"打开目录失败: {folderPath}", ex);
		}
	}

	public static void OpenFileWithDefaultApp(string? filePath, string fallbackFolder) {
		if (filePath.IsNotBlank() && File.Exists(filePath)) {
			try {
				if (OperatingSystem.IsWindows()) {
					ProcessStartInfo startInfo = new(filePath) { UseShellExecute = true };
					_ = Process.Start(startInfo);
					return;
				}

				ProcessStartInfo unixInfo = OperatingSystem.IsMacOS()
					? new ProcessStartInfo("open") { UseShellExecute = false }
					: new ProcessStartInfo("xdg-open") { UseShellExecute = false };
				unixInfo.ArgumentList.Add(filePath);
				_ = Process.Start(unixInfo);
				return;
			} catch (Exception ex) {
				Debug.WriteLine(ex);
				AppLog.Error($"打开媒体文件失败: {filePath}", ex);
			}
		}

		RevealFileInExplorer(filePath, fallbackFolder);
	}

	public static void RevealFileInExplorer(string? filePath, string fallbackFolder) {
		if (filePath.IsNotBlank() && File.Exists(filePath)) {
			try {
				if (OperatingSystem.IsWindows()) {
					ProcessStartInfo startInfo = new("explorer.exe") {
						UseShellExecute = false,
						Arguments = $"/select,\"{filePath}\""
					};
					_ = Process.Start(startInfo);
					return;
				}

				if (OperatingSystem.IsMacOS()) {
					ProcessStartInfo startInfo = new("open") { UseShellExecute = false };
					startInfo.ArgumentList.Add("-R");
					startInfo.ArgumentList.Add(filePath);
					_ = Process.Start(startInfo);
					return;
				}

				string? parentDir = Path.GetDirectoryName(filePath);
				if (parentDir.IsNotBlank()) {
					OpenFolder(parentDir);
					return;
				}
			} catch (Exception ex) {
				Debug.WriteLine(ex);
				AppLog.Error($"定位文件失败: {filePath}", ex);
			}
		}

		string fallback = fallbackFolder;
		if (filePath.IsNotBlank()) {
			string? dir = Path.GetDirectoryName(filePath);
			if (dir.IsNotBlank() && Directory.Exists(dir)) {
				fallback = dir;
			}
		}
		OpenFolder(fallback);
	}

	public static void EnsureExecutablePermission(string filePath) {
		if (OperatingSystem.IsWindows() || !File.Exists(filePath)) {
			return;
		}

		try {
			UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
				| UnixFileMode.GroupRead | UnixFileMode.GroupExecute
				| UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
			File.SetUnixFileMode(filePath, mode);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error($"设置可执行权限失败: {filePath}", ex);
		}
	}

	public static string? FindExecutableInPath(string baseName) {
		string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
		if (pathEnv.IsBlank()) {
			return null;
		}

		string fileName = OperatingSystem.IsWindows() && !baseName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
			? $"{baseName}.exe"
			: baseName;

		string[] directories = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string dir in directories) {
			try {
				string candidate = Path.Combine(dir, fileName);
				if (File.Exists(candidate)) {
					return candidate;
				}
			} catch (Exception ex) {
				Debug.WriteLine(ex);
			}
		}

		return null;
	}
}
