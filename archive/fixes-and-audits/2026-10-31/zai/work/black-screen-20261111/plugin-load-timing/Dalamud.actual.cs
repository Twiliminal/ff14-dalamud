using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Common;
using Dalamud.Configuration.Internal;
using Dalamud.Game;
using Dalamud.Hooking.Internal.Verification;
using Dalamud.Plugin.Internal;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Storage;
using Dalamud.Utility;
using Dalamud.Utility.Timing;
using FFXIVClientStructs.Interop.Generated;
using InteropGenerator.Runtime;
using Serilog;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Diagnostics.Debug;

namespace Dalamud;

[ServiceManager.ProvidedService]
internal sealed class Dalamud : IServiceType
{
	private static int shownServiceError;

	private readonly ManualResetEvent unloadSignal;

	internal DalamudStartInfo StartInfo { get; private set; }

	internal DirectoryInfo AssetDirectory => new DirectoryInfo(StartInfo.AssetDirectory);

	private nint DefaultExceptionFilter { get; }

	private nint DebugExceptionFilter { get; }

	public Dalamud(DalamudStartInfo info, ReliableFileStorage fs, DalamudConfiguration configuration, nint mainThreadContinueEvent)
	{
		StartInfo = info;
		unloadSignal = new ManualResetEvent(initialState: false);
		unloadSignal.Reset();
		DirectoryInfo directoryInfo = new DirectoryInfo(Path.Combine(StartInfo.WorkingDirectory, "cachedSigs"));
		try
		{
			if (!directoryInfo.Exists)
			{
				directoryInfo.Create();
			}
		}
		catch (UnauthorizedAccessException)
		{
			string path = Path.GetDirectoryName(StartInfo.ConfigurationPath) ?? throw new DirectoryNotFoundException("Could not determine the configuration directory.");
			string name = new DirectoryInfo(StartInfo.WorkingDirectory).Name;
			DirectoryInfo directoryInfo2 = new DirectoryInfo(Path.Combine(path, "cachedSigs", name));
			Log.Information("Signature cache directory {Path} is not writable, falling back to {Fallback}", directoryInfo.FullName, directoryInfo2.FullName);
			directoryInfo = directoryInfo2;
			if (!directoryInfo.Exists)
			{
				directoryInfo.Create();
			}
		}
		TargetSigScanner targetSigScanner;
		using (Timings.Start("SigScanner Init", ".ctor", "/_/Dalamud/Dalamud.cs", 87))
		{
			targetSigScanner = new TargetSigScanner(doCopy: true, new FileInfo(Path.Combine(directoryInfo.FullName, $"{StartInfo.GameVersion}.json")));
		}
		ServiceManager.InitializeProvidedServices(this, fs, configuration, targetSigScanner, Localization.FromAssets(info.AssetDirectory, configuration.LanguageOverride));
		SetupClientStructsResolver(directoryInfo);
		EntryPoint.SetupGlobalDestroyHook();
		if (configuration.DevMode == true)
		{
			using (Timings.Start("HookVerifier Init", ".ctor", "/_/Dalamud/Dalamud.cs", 109))
			{
				HookVerifier.Initialize();
			}
		}
		ServiceManager.InitializeEarlyLoadableServices().ContinueWith((Task t) =>
		{
			if (!t.IsCompletedSuccessfully)
			{
				HandleServiceInitFailure(t);
			}
		});
		ServiceManager.BlockingResolved.ContinueWith((Task t) =>
		{
			if (t.IsCompletedSuccessfully)
			{
				KickoffGameThread();
			}
			else
			{
				HandleServiceInitFailure(t);
			}
			void KickoffGameThread()
			{
				Log.Verbose("=============== GAME THREAD KICKOFF ===============");
				Timings.Event("Game thread kickoff", ".ctor", "/_/Dalamud/Dalamud.cs", 116);
				PInvoke.SetEvent(new HANDLE(mainThreadContinueEvent));
			}
		});
		DefaultExceptionFilter = SetExceptionHandler(IntPtr.Zero);
		SetExceptionHandler(DefaultExceptionFilter);
		Log.Debug($"SE default exception filter at {new IntPtr(DefaultExceptionFilter):X}");
		DebugExceptionFilter = targetSigScanner.ScanText("40 55 53 57 48 8D AC 24 70 AD FF FF");
		Log.Debug($"SE debug exception filter at {((IntPtr)DebugExceptionFilter).ToInt64():X}");
		static void HandleServiceInitFailure(Task t)
		{
			Log.Error(t.Exception, "Service initialization failure");
			if (Interlocked.CompareExchange(ref shownServiceError, 1, 0) == 0)
			{
				ErrorHandling.ShowSystemIntegrityPolicyErrorIfApplicable(t.Exception);
				Util.Fatal($"Dalamud failed to load all necessary services.\nThe game will continue, but you may not be able to use plugins.\n\n{t.Exception}", "Dalamud", exit: false);
			}
		}
	}

	public static void RestartGame()
	{
		RaiseException(305419896u, 0u, 0u, IntPtr.Zero);
		Process.GetCurrentProcess().Kill();
		[DllImport("kernel32.dll", EntryPoint = "RaiseException")]
		[return: MarshalAs(UnmanagedType.Bool)]
		static extern void RaiseException(uint dwExceptionCode, uint dwExceptionFlags, uint nNumberOfArguments, nint lpArguments);
	}

	public void Unload()
	{
		Log.Information("Trigger unload");
		bool flag = Service<DalamudConfiguration>.GetNullable()?.ReportShutdownCrashes ?? true;
		bool flag2 = Service<PluginManager>.GetNullable()?.InstalledPlugins.Any((LocalPlugin x) => x.IsDev) ?? false;
		if (!flag && !flag2)
		{
			PInvoke.CreateMutex(new SECURITY_ATTRIBUTES
			{
				nLength = (uint)Unsafe.SizeOf<SECURITY_ATTRIBUTES>()
			}, false, "DALAMUD_CRASHES_NO_MORE");
		}
		Task.Run(() =>
		{
			ServiceManager.UnloadAllServices();
			unloadSignal.Set();
		});
	}

	public void WaitForUnload()
	{
		unloadSignal.WaitOne();
		unloadSignal.Dispose();
	}

	internal void UseDefaultExceptionHandler()
	{
		SetExceptionHandler(DefaultExceptionFilter);
	}

	internal void UseDebugExceptionHandler()
	{
		SetExceptionHandler(DebugExceptionFilter);
	}

	internal void UseNoExceptionHandler()
	{
		SetExceptionHandler(IntPtr.Zero);
	}

	private unsafe static nint SetExceptionHandler(nint newFilter)
	{
		delegate* unmanaged[Stdcall]<EXCEPTION_POINTERS*, int> obj = PInvoke.SetUnhandledExceptionFilter((delegate* unmanaged[Stdcall]<EXCEPTION_POINTERS*, int>)newFilter);
		Log.Debug("Set ExceptionFilter to {0}, old: {1}", newFilter, (nint)obj);
		return (nint)obj;
	}

	private void SetupClientStructsResolver(DirectoryInfo cacheDir)
	{
		using (Timings.Start("CS Resolver Init", "SetupClientStructsResolver", "/_/Dalamud/Dalamud.cs", 261))
		{
			Resolver.GetInstance.Setup(Service<TargetSigScanner>.Get().SearchBase, $"{StartInfo.GameVersion}", new FileInfo(Path.Combine(cacheDir.FullName, "cs.json")));
			Addresses.Register();
			Resolver.GetInstance.Resolve();
		}
	}
}
