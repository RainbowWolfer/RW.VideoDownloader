using RW.VideoDownloader.Core.Configs;
using System.IO;
using System.Runtime.CompilerServices;

namespace RW.VideoDownloader.Tests;

internal static class TestModuleInitializer {
	[ModuleInitializer]
	internal static void Initialize() {
		string isolatedRoot = Path.Combine(Path.GetTempPath(), "RW.VideoDownloader.Tests");
		FolderConfig.UseCustomRootForTesting(isolatedRoot);
	}
}
