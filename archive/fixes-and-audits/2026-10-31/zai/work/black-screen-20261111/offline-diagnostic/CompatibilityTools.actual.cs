using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Serilog;
using XIVLauncher.Common.Util;

namespace XIVLauncher.Common.Unix.Compatibility;

public class CompatibilityTools
{
	private DirectoryInfo toolDirectory;

	private DirectoryInfo dxvkDirectory;

	private DirectoryInfo dxmtDirectory;

	private StreamWriter logWriter;

	private const string WINE_XIV_RELEASE_URL = "https://s3.ffxiv.wang/xlcore/deps/wine/osx/xom-5.3.1/wine.tar.gz";

	private const string WINE_XIV_RELEASE_NAME = "wine";

	private const string SD_WINE_XIV_RELEASE_URL = "https://s3.ffxiv.wang/xlcore/deps/wine/ubuntu/wine-xiv-staging-fsync-git-ubuntu-10.8.r0.g47f77594.tar.xz";

	private const string SD_WINE_XIV_RELEASE_NAME = "wine-xiv-staging-fsync-git-10.8.r0.g47f77594";

	private readonly Dxvk.DxvkHudType hudType;

	private readonly bool gamemodeOn;

	private readonly string dxvkAsyncOn;

	private readonly int dxvkFrameLimit;

	private readonly bool dxmtEnabled;

	private readonly bool metalFxEnabled;

	private readonly int metalFxFactor;

	public bool IsToolReady { get; private set; }

	public WineSettings Settings { get; private set; }

	public static bool IsSteamDeckHardware => Directory.Exists("/home/deck");

	private string WineBinPath
	{
		get
		{
			if (Settings.StartupType != WineStartupType.Managed)
			{
				return Settings.CustomBinPath;
			}
			return Path.Combine(toolDirectory.FullName, IsSteamDeckHardware ? "wine-xiv-staging-fsync-git-10.8.r0.g47f77594" : "wine", "bin");
		}
	}

	private string WineLibPath
	{
		get
		{
			if (Settings.StartupType != WineStartupType.Managed)
			{
				return Path.Combine(Settings.CustomBinPath, "..", "lib");
			}
			return Path.Combine(toolDirectory.FullName, "wine", "lib");
		}
	}

	private string Wine64Path => Path.Combine(WineBinPath, "wine64");

	private string WineServerPath => Path.Combine(WineBinPath, "wineserver");

	public bool IsToolDownloaded
	{
		get
		{
			if (File.Exists(Wine64Path))
			{
				return Settings.Prefix.Exists;
			}
			return false;
		}
	}

	public CompatibilityTools(WineSettings wineSettings, Dxvk.DxvkHudType hudType, bool? gamemodeOn, bool? dxvkAsyncOn, int dxvkFrameLimit, DirectoryInfo toolsFolder, bool? dxmtEnabled, bool? metalFxEnabled, int? metalFxFactor)
	{
		Settings = wineSettings;
		this.hudType = hudType;
		this.gamemodeOn = gamemodeOn == true;
		this.dxvkAsyncOn = ((dxvkAsyncOn == true) ? "1" : "0");
		this.dxvkFrameLimit = dxvkFrameLimit;
		this.dxmtEnabled = dxmtEnabled == true;
		this.metalFxEnabled = metalFxEnabled == true;
		this.metalFxFactor = metalFxFactor ?? 2;
		toolDirectory = new DirectoryInfo(Path.Combine(toolsFolder.FullName, "beta"));
		dxvkDirectory = new DirectoryInfo(Path.Combine(toolsFolder.FullName, "dxvk"));
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			dxmtDirectory = new DirectoryInfo(Path.Combine(toolsFolder.FullName, "dxmt"));
		}
		logWriter = new StreamWriter(wineSettings.LogFile.FullName);
		if (wineSettings.StartupType == WineStartupType.Managed)
		{
			if (!toolDirectory.Exists)
			{
				toolDirectory.Create();
			}
			if (!dxvkDirectory.Exists)
			{
				dxvkDirectory.Create();
			}
			if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX) && !dxmtDirectory.Exists)
			{
				dxmtDirectory.Create();
			}
		}
		if (!wineSettings.Prefix.Exists)
		{
			wineSettings.Prefix.Create();
		}
	}

	public async Task EnsureTool(DirectoryInfo tempPath)
	{
		if (!File.Exists(Wine64Path))
		{
			Log.Information("Compatibility tool does not exist, downloading");
			await DownloadTool(tempPath).ConfigureAwait(continueOnCapturedContext: false);
			Log.Information("Download compatibility tool finished.");
		}
		EnsurePrefix();
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			await Dxvk.InstallDxvk(Settings.Prefix, dxvkDirectory).ConfigureAwait(continueOnCapturedContext: false);
		}
		else if (!dxmtEnabled)
		{
			await Dxmt.UninstallDxmt(Settings.Prefix, dxmtDirectory).ConfigureAwait(continueOnCapturedContext: false);
			await Dxvk.InstallDxvk(Settings.Prefix, dxvkDirectory).ConfigureAwait(continueOnCapturedContext: false);
		}
		else
		{
			await Dxmt.InstallDxmt(Settings.Prefix, dxmtDirectory).ConfigureAwait(continueOnCapturedContext: false);
		}
		IsToolReady = true;
	}

	private async Task DownloadTool(DirectoryInfo tempPath)
	{
		using HttpClient client = new HttpClient();
		client.DefaultRequestHeaders.Add("User-Agent", PlatformHelpers.GetVersion());
		string tempFilePath = Path.Combine(tempPath.FullName, $"{Guid.NewGuid()}");
		string wineUrl = (IsSteamDeckHardware ? "https://s3.ffxiv.wang/xlcore/deps/wine/ubuntu/wine-xiv-staging-fsync-git-ubuntu-10.8.r0.g47f77594.tar.xz" : "https://s3.ffxiv.wang/xlcore/deps/wine/osx/xom-5.3.1/wine.tar.gz");
		byte[] bytes = await client.GetByteArrayAsync(wineUrl).ConfigureAwait(continueOnCapturedContext: false);
		Log.Information("Downloaded wine from {Path}", wineUrl);
		await File.WriteAllBytesAsync(tempFilePath, bytes).ConfigureAwait(continueOnCapturedContext: false);
		Log.Information("Wine saved to {Path}", tempFilePath);
		PlatformHelpers.Untar(tempFilePath, toolDirectory.FullName);
		Log.Information("Wine unzipped to {Path}", tempFilePath);
		Log.Information("Compatibility tool successfully extracted to {Path}", toolDirectory.FullName);
		File.Delete(tempFilePath);
	}

	private void ResetPrefix()
	{
		Settings.Prefix.Refresh();
		if (Settings.Prefix.Exists)
		{
			Settings.Prefix.Delete(recursive: true);
		}
		Settings.Prefix.Create();
		EnsurePrefix();
	}

	public void EnsurePrefix()
	{
		RunInPrefix("cmd /c dir %userprofile%/Documents > nul").WaitForExit();
	}

	public Process RunInPrefix(string command, string workingDirectory = "", IDictionary<string, string> environment = null, bool redirectOutput = false, bool writeLog = false, bool wineD3D = false)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(Wine64Path);
		processStartInfo.Arguments = command;
		Log.Verbose("Running in prefix: {FileName} {Arguments}", processStartInfo.FileName, command);
		return RunInPrefix(processStartInfo, workingDirectory, environment, redirectOutput, writeLog, wineD3D);
	}

	public Process RunInPrefix(string[] args, string workingDirectory = "", IDictionary<string, string> environment = null, bool redirectOutput = false, bool writeLog = false, bool wineD3D = false)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(Wine64Path);
		foreach (string item in args)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		Log.Verbose("Running in prefix: {FileName} {Arguments}", processStartInfo.FileName, processStartInfo.ArgumentList.Aggregate(string.Empty, (string a, string b) => a + " " + b));
		return RunInPrefix(processStartInfo, workingDirectory, environment, redirectOutput, writeLog, wineD3D);
	}

	private void MergeDictionaries(StringDictionary a, IDictionary<string, string> b)
	{
		if (b == null)
		{
			return;
		}
		foreach (KeyValuePair<string, string> item in b)
		{
			if (a.ContainsKey(item.Key))
			{
				a[item.Key] = item.Value;
			}
			else
			{
				a.Add(item.Key, item.Value);
			}
		}
	}

	private Process RunInPrefix(ProcessStartInfo psi, string workingDirectory, IDictionary<string, string> environment, bool redirectOutput, bool writeLog, bool wineD3D)
	{
		psi.RedirectStandardOutput = redirectOutput;
		psi.RedirectStandardError = writeLog;
		psi.UseShellExecute = false;
		psi.WorkingDirectory = workingDirectory;
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			dictionary.Add("LANG", "en_US");
			dictionary.Add("MVK_ALLOW_METAL_FENCES", "1");
			dictionary.Add("MVK_CONFIG_FULL_IMAGE_VIEW_SWIZZLE", "1");
			dictionary.Add("MVK_CONFIG_RESUME_LOST_DEVICE", "1");
			dictionary.Add("DOTNET_EnableWriteXorExecute", "0");
			dictionary.Add("DXMT_CONFIG", $"d3d11.metalSpatialUpscaleFactor={metalFxFactor};d3d11.preferredMaxFrameRate={dxvkFrameLimit};");
			dictionary.Add("DXMT_METALFX_SPATIAL_SWAPCHAIN", metalFxEnabled ? "1" : "0");
		}
		dictionary.Add("WINEPREFIX", Settings.Prefix.FullName);
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			dictionary.Add("WINEDLLOVERRIDES", "msquic=,mscoree=n,b;d3d9,d3d11,d3d10core,dxgi=" + (wineD3D ? "b" : "n"));
		}
		else
		{
			dictionary.Add("WINEDLLOVERRIDES", "msquic=,mscoree=n,b;d3d11=" + (wineD3D ? "b" : "n") + ";dxgi=n,b");
		}
		if (!string.IsNullOrEmpty(Settings.DebugVars))
		{
			dictionary.Add("WINEDEBUG", Settings.DebugVars);
		}
		if (!string.IsNullOrEmpty(Settings.Env))
		{
			string[] array = Settings.Env.Split(';');
			for (int i = 0; i < array.Length; i++)
			{
				string[] array2 = array[i].Split('=');
				dictionary.Add(array2[0], array2[1]);
			}
		}
		dictionary.Add("XL_WINEONLINUX", "true");
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			dictionary.Add("XL_WINEONMAC", "true");
		}
		string text = Environment.GetEnvironmentVariable("LD_PRELOAD") ?? "";
		string value = hudType switch
		{
			Dxvk.DxvkHudType.None => "0", 
			Dxvk.DxvkHudType.Fps => "fps", 
			Dxvk.DxvkHudType.Full => "full", 
			_ => throw new ArgumentOutOfRangeException(), 
		};
		if (gamemodeOn && !text.Contains("libgamemodeauto.so.0"))
		{
			text = ((text == "") ? "libgamemodeauto.so.0" : (text + ":libgamemodeauto.so.0"));
		}
		dictionary.Add("DXVK_HUD", value);
		dictionary.Add("DXVK_ASYNC", dxvkAsyncOn);
		dictionary.Add("DXVK_STATE_CACHE_PATH", "C:\\");
		dictionary.Add("DXVK_LOG_PATH", "C:\\");
		dictionary.Add("DXVK_CONFIG_FILE", "C:\\ffxiv_dx11.conf");
		dictionary.Add("WINEESYNC", Settings.EsyncOn);
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			dictionary.Add("WINEMSYNC", Settings.MsyncOn);
		}
		else
		{
			dictionary.Add("WINEFSYNC", Settings.FsyncOn);
		}
		if (dxvkFrameLimit != 0)
		{
			dictionary.Add("DXVK_FRAME_RATE", dxvkFrameLimit.ToString());
		}
		dictionary.Add("LD_PRELOAD", text);
		MergeDictionaries(psi.EnvironmentVariables, dictionary);
		MergeDictionaries(psi.EnvironmentVariables, environment);
		Process process = new Process();
		process.StartInfo = psi;
		process.ErrorDataReceived += (object _, DataReceivedEventArgs errLine) =>
		{
			if (string.IsNullOrEmpty(errLine.Data))
			{
				return;
			}
			try
			{
				logWriter.WriteLine(errLine.Data);
				Console.Error.WriteLine(errLine.Data);
			}
			catch (Exception ex) when (ex is ArgumentOutOfRangeException || ex is OverflowException || ex is IndexOutOfRangeException)
			{
			}
		};
		process.Start();
		if (writeLog)
		{
			process.BeginErrorReadLine();
		}
		return process;
	}

	public int[] GetProcessIds(string executableName)
	{
		return (from l in RunInPrefix("winedbg --command \"info proc\"", "", null, redirectOutput: true).StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries)
			where l.Contains(executableName)
			select int.Parse(l.Substring(1, 8), NumberStyles.HexNumber)).ToArray();
	}

	public int GetProcessId(string executableName)
	{
		return GetProcessIds(executableName).FirstOrDefault();
	}

	public int GetUnixProcessId(int winePid)
	{
		string text = RunInPrefix("winedbg --command \"info procmap\"", "", null, redirectOutput: true).StandardOutput.ReadToEnd();
		if (text.Contains("syntax error\n"))
		{
			return 0;
		}
		return (from l in text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
			where int.TryParse(l.Substring(1, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result) && result == winePid
			select int.Parse(l.Substring(10, 8), NumberStyles.HexNumber)).ToArray().FirstOrDefault();
	}

	public string UnixToWinePath(string unixPath)
	{
		string[] args = new string[3] { "winepath", "--windows", unixPath };
		return RunInPrefix(args, "", null, redirectOutput: true).StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
	}

	public void AddRegistryKey(string key, string value, string data)
	{
		string[] args = new string[8] { "reg", "add", key, "/v", value, "/d", data, "/f" };
		RunInPrefix(args).WaitForExit();
	}

	public void Kill()
	{
		Process.Start(new ProcessStartInfo(WineServerPath)
		{
			Arguments = "-k",
			EnvironmentVariables = { 
			{
				"WINEPREFIX",
				Settings.Prefix.FullName
			} }
		});
	}
}
