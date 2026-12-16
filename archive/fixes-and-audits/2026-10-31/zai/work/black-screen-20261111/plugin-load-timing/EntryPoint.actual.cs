using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Common;
using Dalamud.Configuration.Internal;
using Dalamud.Game;
using Dalamud.Hooking;
using Dalamud.Interface.Internal.Windows;
using Dalamud.Logging.Internal;
using Dalamud.Logging.Retention;
using Dalamud.Plugin.Internal;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Storage;
using Dalamud.Support;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Newtonsoft.Json;
using Reloaded.Hooks;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Tools;
using Serilog;
using Serilog.Configuration;
using Serilog.Core;
using Serilog.Events;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Dalamud;

public sealed class EntryPoint
{
	public delegate void InitDelegate(nint infoPtr, nint mainThreadContinueEvent);

	public static readonly LoggingLevelSwitch LogLevelSwitch = new LoggingLevelSwitch(LogEventLevel.Verbose);

	private static IHook<FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Delegates.Destroy>? globalFrameworkDestroyHook;

	public static void Initialize(nint infoPtr, nint mainThreadContinueEvent)
	{
		string value = Marshal.PtrToStringUTF8(infoPtr);
		DalamudStartInfo info = JsonConvert.DeserializeObject<DalamudStartInfo>(value);
		if ((info.BootWaitMessageBox & 4) != 0)
		{
			PInvoke.MessageBox(HWND.Null, "Press OK to continue (BeforeDalamudConstruct)", "Dalamud Boot", MESSAGEBOX_STYLE.MB_OK);
		}
		Thread thread = new Thread(() =>
		{
			RunThread(info, mainThreadContinueEvent);
		});
		thread.Name = "Dalamud EntryPoint";
		thread.Start();
	}

	internal static void InitLogging(string baseDirectory, bool logConsole, bool logSynchronously, string? logName)
	{
		string text = (logName.IsNullOrEmpty() ? "dalamud" : ("dalamud-" + logName));
		FileInfo logPath = new FileInfo(Path.Combine(baseDirectory, text + ".log"));
		FileInfo rolloverFile = new FileInfo(Path.Combine(baseDirectory, text + ".old.log"));
		Log.CloseAndFlush();
		RetentionBehaviour retentionBehaviour = new ReleaseRetentionBehaviour();
		retentionBehaviour.Apply(logPath, rolloverFile);
		LoggerConfiguration loggerConfiguration = new LoggerConfiguration().WriteTo.Sink(SerilogEventSink.Instance).MinimumLevel.ControlledBy(LogLevelSwitch);
		loggerConfiguration = ((!logSynchronously) ? loggerConfiguration.WriteTo.Async((LoggerSinkConfiguration a) =>
		{
			a.File(logPath.FullName, LogEventLevel.Verbose, "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}", null, 104857600L, null, buffered: false, shared: false, TimeSpan.FromSeconds(1L), RollingInterval.Infinite, rollOnFileSizeLimit: false, 31);
		}) : loggerConfiguration.WriteTo.File(logPath.FullName, LogEventLevel.Verbose, "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}", null, 104857600L, null, buffered: false, shared: false, null, RollingInterval.Infinite, rollOnFileSizeLimit: false, 31));
		if (logConsole)
		{
			loggerConfiguration = loggerConfiguration.WriteTo.Console();
		}
		Log.Logger = loggerConfiguration.CreateLogger();
	}

	internal unsafe static void SetupGlobalDestroyHook()
	{
		try
		{
			globalFrameworkDestroyHook = ReloadedHooks.Instance.CreateHook<FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Delegates.Destroy>(GlobalFrameworkDestroyDetour, (long)FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.StaticVirtualTablePointer->Destroy);
			globalFrameworkDestroyHook.Activate();
		}
		catch (Exception ex)
		{
			HookUtility.LogHookingErrorWithAddressSpaceInformation(ex, (nint)FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.StaticVirtualTablePointer->Destroy);
			throw;
		}
	}

	private unsafe static void LogAddressSpaceInfo()
	{
		PInvoke.GetSystemInfo(out var lpSystemInfo);
		Log.Information("lpMinimumApplicationAddress: {MinAddr:x}\tlpMaximumApplicationAddress: {MaxAddr:x}", (nint)lpSystemInfo.lpMinimumApplicationAddress, (nint)lpSystemInfo.lpMaximumApplicationAddress);
	}

	private static void RunThread(DalamudStartInfo info, nint mainThreadContinueEvent)
	{
		NativeLibrary.Load(Path.Combine(info.WorkingDirectory, "cimgui.dll"));
		InitLogging(info.LogPath, info.BootShowConsole, logSynchronously: true, info.LogName);
		SerilogEventSink.Instance.LogLine += SerilogOnLogLine;
		LogAddressSpaceInfo();
		ReliableFileStorage fs = new ReliableFileStorage(Path.GetDirectoryName(info.ConfigurationPath));
		DalamudConfiguration result = DalamudConfiguration.Load(info.ConfigurationPath, fs).GetAwaiter().GetResult();
		if (!result.LogSynchronously)
		{
			InitLogging(info.LogPath, info.BootShowConsole, result.LogSynchronously, info.LogName);
		}
		LogLevelSwitch.MinimumLevel = result.LogLevel;
		switch (info.UnhandledException)
		{
		case UnhandledExceptionHandlingMode.Default:
			AppDomain.CurrentDomain.UnhandledException += OnUnhandledExceptionDefault;
			break;
		case UnhandledExceptionHandlingMode.StallDebug:
			AppDomain.CurrentDomain.UnhandledException += OnUnhandledExceptionStallDebug;
			break;
		}
		TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
		try
		{
			if (info.DelayInitializeMs > 0)
			{
				Log.Information($"Waiting for {info.DelayInitializeMs}ms before starting a session.");
				Thread.Sleep(info.DelayInitializeMs);
			}
			Log.Information(new string('-', 80));
			Log.Information("Initializing a session..");
			if (string.IsNullOrEmpty(info.WorkingDirectory))
			{
				throw new Exception("Working directory was invalid");
			}
			Utilities.FasmBasePath = new DirectoryInfo(info.WorkingDirectory);
			CultureFixes.Apply();
			if (info.Platform != OSPlatform.Windows)
			{
				InitSymbolHandler(info);
			}
			Dalamud dalamud = new Dalamud(info, fs, result, mainThreadContinueEvent);
			Log.Information("This is Dalamud - Core: {GitHash}, CS: {CsGitHash} [{CsVersion}]", Versioning.GetScmVersion(), Versioning.GetGitHashClientStructs(), "9568");
			dalamud.WaitForUnload();
		}
		catch (Exception exception)
		{
			Log.Fatal(exception, "Unhandled exception on main thread.");
			ErrorHandling.ShowSystemIntegrityPolicyErrorIfApplicable(exception);
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
			switch (info.UnhandledException)
			{
			case UnhandledExceptionHandlingMode.Default:
				AppDomain.CurrentDomain.UnhandledException -= OnUnhandledExceptionDefault;
				break;
			case UnhandledExceptionHandlingMode.StallDebug:
				AppDomain.CurrentDomain.UnhandledException -= OnUnhandledExceptionStallDebug;
				break;
			}
			Log.Information("Session has ended.");
			Log.CloseAndFlush();
			SerilogEventSink.Instance.LogLine -= SerilogOnLogLine;
		}
	}

	private static void SerilogOnLogLine(object? sender, (string Line, LogEvent LogEvent) ev)
	{
		if (!LoadingDialog.IsGloballyHidden)
		{
			LoadingDialog.NewLogEntries.Enqueue(ev);
		}
		ConsoleWindow.NewLogEntries.Enqueue(ev);
		if (ev.LogEvent.Exception != null && ev.LogEvent.Level >= LogEventLevel.Warning)
		{
			Troubleshooting.LogException(ev.LogEvent.Exception, ev.Line);
		}
	}

	private static void InitSymbolHandler(DalamudStartInfo info)
	{
		try
		{
			if (!string.IsNullOrEmpty(info.AssetDirectory))
			{
				string text = Path.Combine(info.AssetDirectory, "UIRes", "pdb");
				string userSearchPath = ".;" + text;
				HANDLE currentProcess = PInvoke.GetCurrentProcess();
				PInvoke.SymCleanup(currentProcess);
				if (!PInvoke.SymInitialize(currentProcess, userSearchPath, true))
				{
					throw new Win32Exception();
				}
			}
		}
		catch (Exception exception)
		{
			Log.Error(exception, "SymbolHandler Initialize Failed.");
		}
	}

	private static void OnUnhandledExceptionDefault(object sender, UnhandledExceptionEventArgs args)
	{
		object exceptionObject = args.ExceptionObject;
		if (exceptionObject is Exception ex)
		{
			Log.Fatal(ex, "Unhandled exception on AppDomain");
			Troubleshooting.LogException(ex, "DalamudUnhandled");
			ErrorHandling.ShowSystemIntegrityPolicyErrorIfApplicable(ex);
			string value = "Further information could not be obtained";
			if (ex.TargetSite != null && ex.TargetSite.DeclaringType != null)
			{
				value = $"{ex.TargetSite.DeclaringType.Assembly.GetName().Name}, {ex.TargetSite.DeclaringType.FullName}::{ex.TargetSite.Name}";
			}
			string value2 = string.Empty;
			try
			{
				LocalPlugin localPlugin = Service<PluginManager>.GetNullable()?.FindCallingPlugin(new StackTrace(ex));
				if (localPlugin != null)
				{
					value2 = "Plugin that caused this:\n" + localPlugin.Name + "\n\nClick \"Yes\" and remove it.\n\n";
				}
			}
			catch
			{
			}
			Log.CloseAndFlush();
			ErrorHandling.CrashWithContext($"{ex}\n\n{value}\n\n{value2}");
		}
		else
		{
			Log.Fatal("Unhandled SEH object on AppDomain: {Object}", args.ExceptionObject);
			Log.CloseAndFlush();
		}
		Environment.Exit(-1);
	}

	private static void OnUnhandledExceptionStallDebug(object sender, UnhandledExceptionEventArgs args)
	{
		while (!Debugger.IsAttached)
		{
			Thread.Sleep(100);
		}
	}

	private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs args)
	{
		if (!args.Observed)
		{
			Log.Error(args.Exception, "Unobserved exception in Task.");
		}
	}

	private unsafe static bool GlobalFrameworkDestroyDetour(FFXIVClientStructs.FFXIV.Client.System.Framework.Framework* thisPtr)
	{
		global::Dalamud.Game.Framework nullable = Service<global::Dalamud.Game.Framework>.GetNullable();
		if (nullable != null && !nullable.IsFrameworkUnloading)
		{
			Log.Information("Framework::Destroy!");
			nullable.UnloadDalamud();
		}
		if (ServiceManager.IsUnloaded)
		{
			return globalFrameworkDestroyHook.OriginalFunction(thisPtr);
		}
		return false;
	}
}
