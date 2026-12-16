using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Dalamud.Common.Game;
using Newtonsoft.Json;

namespace Dalamud.Common;

[Serializable]
public record DalamudStartInfo
{
	public LoadMethod LoadMethod { get; set; }

	public string? WorkingDirectory { get; set; }

	public string? ConfigurationPath { get; set; }

	public string? TempDirectory { get; set; }

	public string? LogPath { get; set; }

	public string? LogName { get; set; }

	public string? PluginDirectory { get; set; }

	public string? AssetDirectory { get; set; }

	public ClientLanguage Language { get; set; } = ClientLanguage.ChineseSimplified;

	[JsonConverter(typeof(OSPlatformConverter))]
	public OSPlatform Platform { get; set; }

	[JsonConverter(typeof(GameVersionConverter))]
	public GameVersion? GameVersion { get; set; }

	public string? TroubleshootingPackData { get; set; }

	public int DelayInitializeMs { get; set; }

	public bool NoLoadPlugins { get; set; }

	public bool NoLoadThirdPartyPlugins { get; set; }

	public string? BootLogPath { get; set; }

	public bool BootShowConsole { get; set; }

	public bool BootDebugDirectX { get; set; }

	public bool BootDisableFallbackConsole { get; set; }

	public int BootWaitMessageBox { get; set; }

	public bool BootWaitDebugger { get; set; }

	public bool BootVehEnabled { get; set; }

	public bool BootVehFull { get; set; }

	public bool BootEnableEtw { get; set; }

	public int BootDotnetOpenProcessHookMode { get; set; }

	public List<string>? BootEnabledGameFixes { get; set; }

	public List<string>? BootUnhookDlls { get; set; }

	public bool CrashHandlerShow { get; set; }

	public UnhandledExceptionHandlingMode UnhandledException { get; set; }

	public string? LauncherDirectory { get; set; }

	public DalamudStartInfo()
	{
		Platform = OSPlatform.Create("UNKNOWN");
	}
}
