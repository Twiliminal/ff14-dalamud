using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CheapLoc;
using Dalamud.Bindings.ImGui;
using Dalamud.Common;
using Dalamud.Configuration.Internal;
using Dalamud.Game;
using Dalamud.Game.ClientState;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Player;
using Dalamud.Hooking;
using Dalamud.Hooking.Internal;
using Dalamud.Hooking.WndProcHook;
using Dalamud.Interface.ImGuiBackend;
using Dalamud.Interface.ImGuiBackend.Delegates;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.ImGuiNotification.EventArgs;
using Dalamud.Interface.ImGuiNotification.Internal;
using Dalamud.Interface.Internal.Asserts;
using Dalamud.Interface.Internal.DesignSystem;
using Dalamud.Interface.Internal.ReShadeHandling;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.ManagedFontAtlas.Internals;
using Dalamud.Interface.Style;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Dalamud.Interface.Windowing.Persistence;
using Dalamud.IoC.Internal;
using Dalamud.Logging.Internal;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using Dalamud.Utility.Timing;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Microsoft.Win32;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace Dalamud.Interface.Internal;

[ServiceManager.EarlyLoadedService]
[InherentDependency<WindowSystemPersistence>]
internal class InterfaceManager : IInternalDisposableService, IServiceType
{
	[UnmanagedFunctionPointer(CallingConvention.ThisCall)]
	private unsafe delegate void ReShadeDxgiSwapChainPresentDelegate(ReShadeDxgiSwapChain* swapChain, uint flags, DXGI_PRESENT_PARAMETERS* presentParams);

	[UnmanagedFunctionPointer(CallingConvention.ThisCall)]
	private unsafe delegate int DxgiSwapChainPresentDelegate(IDXGISwapChain* swapChain, uint syncInterval, uint flags);

	[UnmanagedFunctionPointer(CallingConvention.ThisCall)]
	private unsafe delegate int ResizeBuffersDelegate(IDXGISwapChain* swapChain, uint bufferCount, uint width, uint height, DXGI_FORMAT newFormat, uint swapChainFlags);

	private struct ReShadeDxgiSwapChain
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public unsafe IDXGISwapChain* AsIDxgiSwapChain()
		{
			return (IDXGISwapChain*)Unsafe.AsPointer<ReShadeDxgiSwapChain>(this);
		}
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate nint SetCursorDelegate(nint hCursor);

	[ServiceManager.ProvidedService]
	public class InterfaceManagerWithScene : IServiceType
	{
		public InterfaceManager Manager { get; init; }

		internal InterfaceManagerWithScene(InterfaceManager interfaceManager)
		{
			Manager = interfaceManager;
		}
	}

	public const float DefaultFontSizePt = 12f;

	public const float DefaultFontSizePx = 16f;

	private static readonly ModuleLog Log = ModuleLog.Create<InterfaceManager>();

	private readonly ConcurrentBag<IDeferredDisposable> deferredDisposeTextures = new ConcurrentBag<IDeferredDisposable>();

	private readonly ConcurrentBag<IDisposable> deferredDisposeDisposables = new ConcurrentBag<IDisposable>();

	[ServiceManager.ServiceDependency]
	private readonly DalamudConfiguration dalamudConfiguration = Service<DalamudConfiguration>.Get();

	[ServiceManager.ServiceDependency]
	private readonly global::Dalamud.Game.Framework framework = Service<global::Dalamud.Game.Framework>.Get();

	[ServiceManager.ServiceDependency]
	private readonly ClientState clientState = Service<ClientState>.Get();

	[ServiceManager.ServiceDependency]
	private readonly HookManager hookManager = Service<HookManager>.Get();

	[ServiceManager.ServiceDependency]
	private readonly WndProcHookManager wndProcHookManager = Service<WndProcHookManager>.Get();

	private readonly ConcurrentQueue<Action> runBeforeImGuiRender = new ConcurrentQueue<Action>();

	private readonly ConcurrentQueue<Action> runAfterImGuiRender = new ConcurrentQueue<Action>();

	private readonly AssertHandler assertHandler = new AssertHandler();

	private readonly GamepadAutoExit gamepadAutoExit = new GamepadAutoExit();

	private IWin32Backend? backend;

	private Hook<SetCursorDelegate>? setCursorHook;

	private Hook<ReShadeDxgiSwapChainPresentDelegate>? reShadeDxgiSwapChainPresentHook;

	private Hook<DxgiSwapChainPresentDelegate>? dxgiSwapChainPresentHook;

	private Hook<ResizeBuffersDelegate>? dxgiSwapChainResizeBuffersHook;

	private ObjectVTableHook<IDXGISwapChain4.Vtbl<IDXGISwapChain4>>? dxgiSwapChainHook;

	private ReShadeAddonInterface? reShadeAddonInterface;

	private IFontAtlas? dalamudAtlas;

	private ILockedImFont? defaultFontResourceLock;

	private TerraFX.Interop.Windows.HWND gameWindowHandle;

	private bool lastWantCapture;

	private bool isOverrideGameCursor = true;

	public static ImFontPtr DefaultFont => WhenFontsReady().DefaultFontHandle.LockUntilPostFrame().OrElse(ImGui.GetIO().FontDefault);

	public static ImFontPtr IconFont => WhenFontsReady().IconFontHandle.LockUntilPostFrame().OrElse(ImGui.GetIO().FontDefault);

	public static ImFontPtr IconFontFixedWidth => WhenFontsReady().IconFontFixedWidthHandle.LockUntilPostFrame().OrElse(ImGui.GetIO().FontDefault);

	public static ImFontPtr MonoFont => WhenFontsReady().MonoFontHandle.LockUntilPostFrame().OrElse(ImGui.GetIO().FontDefault);

	public FontHandle? DefaultFontHandle { get; private set; }

	public FontHandle? IconFontHandle { get; private set; }

	public FontHandle? IconFontFixedWidthHandle { get; private set; }

	public FontHandle? MonoFontHandle { get; private set; }

	public ImGuiIOPtr LastImGuiIoPtr { get; set; }

	public IImGuiBackend? Backend => backend;

	public bool OverrideGameCursor
	{
		get
		{
			return backend?.UpdateCursor ?? isOverrideGameCursor;
		}
		set
		{
			isOverrideGameCursor = value;
			if (backend != null)
			{
				backend.UpdateCursor = value;
			}
		}
	}

	public bool IsReady => backend != null;

	public bool IsDispatchingEvents { get; set; } = true;

	public bool IsMainThreadInPresent { get; private set; }

	public unsafe TerraFX.Interop.Windows.HWND GameWindowHandle
	{
		get
		{
			if ((nint)gameWindowHandle == 0L)
			{
				TerraFX.Interop.Windows.HWND hWND = default;
				fixed (char* lpszClass = &"FFXIVGAME".GetPinnableReference())
				{
					uint num = default;
					while ((hWND = TerraFX.Interop.Windows.Windows.FindWindowExW(default, hWND, lpszClass, null)) != default(TerraFX.Interop.Windows.HWND))
					{
						TerraFX.Interop.Windows.Windows.GetWindowThreadProcessId(hWND, &num);
						if (num == Environment.ProcessId && (bool)TerraFX.Interop.Windows.Windows.IsWindowVisible(hWND))
						{
							gameWindowHandle = hWND;
							break;
						}
					}
				}
			}
			return gameWindowHandle;
		}
	}

	public System.Threading.Tasks.Task FontBuildTask => WhenFontsReady().dalamudAtlas.BuildTask;

	public long CumulativePresentCalls { get; private set; }

	public bool ShowAsserts
	{
		get
		{
			return assertHandler.ShowAsserts;
		}
		set
		{
			assertHandler.ShowAsserts = value;
		}
	}

	public bool EnableVerboseAssertLogging
	{
		get
		{
			return assertHandler.EnableVerboseLogging;
		}
		set
		{
			assertHandler.EnableVerboseLogging = value;
		}
	}

	public event ImGuiBuildUiDelegate? Draw;

	public event Action? ResizeBuffers;

	public event Action? AfterBuildFonts;

	public event Action? DefaultGlobalScaleChanged;

	public event Action? DefaultFontChanged;

	public event Action? DefaultStyleChanged;

	private unsafe void ReShadeDxgiSwapChainOnPresentDetour(ReShadeDxgiSwapChain* swapChain, uint flags, DXGI_PRESENT_PARAMETERS* presentParams)
	{
		IImGuiBackend imGuiBackend = RenderDalamudCheckAndInitialize(swapChain->AsIDxgiSwapChain(), flags);
		if (imGuiBackend != null)
		{
			RenderDalamudDraw(imGuiBackend);
		}
		reShadeDxgiSwapChainPresentHook.Original(swapChain, flags, presentParams);
	}

	private unsafe int DxgiSwapChainPresentDetour(IDXGISwapChain* swapChain, uint syncInterval, uint flags)
	{
		IImGuiBackend imGuiBackend = RenderDalamudCheckAndInitialize(swapChain, flags);
		if (imGuiBackend != null)
		{
			RenderDalamudDraw(imGuiBackend);
		}
		return dxgiSwapChainPresentHook.Original(swapChain, syncInterval, flags);
	}

	private unsafe int AsHookDxgiSwapChainResizeBuffersDetour(IDXGISwapChain* swapChain, uint bufferCount, uint width, uint height, DXGI_FORMAT newFormat, uint swapChainFlags)
	{
		if (!SwapChainHelper.IsGameDeviceSwapChain(swapChain))
		{
			return dxgiSwapChainResizeBuffersHook.Original(swapChain, bufferCount, width, height, newFormat, swapChainFlags);
		}
		ResizeBuffers?.InvokeSafely();
		backend?.OnPreResize();
		int num = dxgiSwapChainResizeBuffersHook.Original(swapChain, bufferCount, width, height, newFormat, swapChainFlags);
		if (num == -2005270527)
		{
			Log.Error("invalid call to resizeBuffers");
		}
		backend?.OnPostResize((int)width, (int)height);
		return num;
	}

	private unsafe void ReShadeAddonInterfaceOnDestroySwapChain(ref ReShadeAddonInterface.ApiObject swapChain)
	{
		IDXGISwapChain* native = swapChain.GetNative<IDXGISwapChain>();
		if (backend?.IsAttachedToPresentationTarget((nint)native) ?? false)
		{
			backend?.OnPreResize();
		}
	}

	private unsafe void ReShadeAddonInterfaceOnInitSwapChain(ref ReShadeAddonInterface.ApiObject swapChain)
	{
		IDXGISwapChain* native = swapChain.GetNative<IDXGISwapChain>();
		bool? flag = backend?.IsAttachedToPresentationTarget((nint)native);
		DXGI_SWAP_CHAIN_DESC dXGI_SWAP_CHAIN_DESC = default;
		if (flag.HasValue && flag == true && !native->GetDesc(&dXGI_SWAP_CHAIN_DESC).FAILED)
		{
			backend?.OnPostResize((int)dXGI_SWAP_CHAIN_DESC.BufferDesc.Width, (int)dXGI_SWAP_CHAIN_DESC.BufferDesc.Height);
		}
	}

	private unsafe void ReShadeAddonInterfaceOnPresent(ref ReShadeAddonInterface.ApiObject runtime, ref ReShadeAddonInterface.ApiObject swapChain, ReadOnlySpan<RECT> sourceRect, ReadOnlySpan<RECT> destRect, ReadOnlySpan<RECT> dirtyRects)
	{
		IDXGISwapChain* native = swapChain.GetNative<IDXGISwapChain>();
		IImGuiBackend imGuiBackend = RenderDalamudCheckAndInitialize(native, 0u);
		if (imGuiBackend != null)
		{
			RenderDalamudDraw(imGuiBackend);
		}
	}

	private unsafe void ReShadeAddonInterfaceOnReShadeOverlay(ref ReShadeAddonInterface.ApiObject runtime)
	{
		IDXGISwapChain* native = runtime.GetNative<IDXGISwapChain>();
		IImGuiBackend imGuiBackend = RenderDalamudCheckAndInitialize(native, 0u);
		if (imGuiBackend != null)
		{
			RenderDalamudDraw(imGuiBackend);
		}
	}

	private unsafe int AsReShadeAddonDxgiSwapChainResizeBuffersDetour(IDXGISwapChain* swapChain, uint bufferCount, uint width, uint height, DXGI_FORMAT newFormat, uint swapChainFlags)
	{
		if (!SwapChainHelper.IsGameDeviceSwapChain(swapChain))
		{
			return dxgiSwapChainResizeBuffersHook.Original(swapChain, bufferCount, width, height, newFormat, swapChainFlags);
		}
		ResizeBuffers?.InvokeSafely();
		return dxgiSwapChainResizeBuffersHook.Original(swapChain, bufferCount, width, height, newFormat, swapChainFlags);
	}

	[ServiceManager.ServiceConstructor]
	private InterfaceManager()
	{
		framework.Update += FrameworkOnUpdate;
		clientState.Login += OnLogin;
	}

	void IInternalDisposableService.DisposeService()
	{
		clientState.Login -= OnLogin;
		assertHandler.Dispose();
		framework.RunOnFrameworkThread((Action)ClearHooks).Wait();
		Interlocked.Exchange(ref defaultFontResourceLock, null)?.Dispose();
		DefaultFontHandle?.Dispose();
		DefaultFontHandle = null;
		MonoFontHandle?.Dispose();
		MonoFontHandle = null;
		IconFontHandle?.Dispose();
		IconFontHandle = null;
		IconFontFixedWidthHandle?.Dispose();
		IconFontFixedWidthHandle = null;
		Interlocked.Exchange(ref dalamudAtlas, null)?.Dispose();
		Interlocked.Exchange(ref backend, null)?.Dispose();
	}

	public void RebuildFonts()
	{
		Log.Verbose("[FONT] RebuildFonts() called");
		dalamudAtlas?.BuildFontsAsync();
	}

	public void EnqueueDeferredDispose(IDeferredDisposable wrap)
	{
		deferredDisposeTextures.Add(wrap);
	}

	public void EnqueueDeferredDispose(IDisposable locked)
	{
		deferredDisposeDisposables.Add(locked);
	}

	public System.Threading.Tasks.Task RunBeforeImGuiRender(Action action)
	{
		TaskCompletionSource tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		runBeforeImGuiRender.Enqueue(() =>
		{
			try
			{
				action();
				tcs.SetResult();
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		return tcs.Task;
	}

	public Task<T> RunBeforeImGuiRender<T>(Func<T> func)
	{
		TaskCompletionSource<T> tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		runBeforeImGuiRender.Enqueue(() =>
		{
			try
			{
				tcs.SetResult(func());
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		return tcs.Task;
	}

	public System.Threading.Tasks.Task RunAfterImGuiRender(Action action)
	{
		TaskCompletionSource tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		runAfterImGuiRender.Enqueue(() =>
		{
			try
			{
				action();
				tcs.SetResult();
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		return tcs.Task;
	}

	public Task<T> RunAfterImGuiRender<T>(Func<T> func)
	{
		TaskCompletionSource<T> tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		runAfterImGuiRender.Enqueue(() =>
		{
			try
			{
				tcs.SetResult(func());
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		return tcs.Task;
	}

	public unsafe (long Used, long Available)? GetD3dMemoryInfo()
	{
		nint? num = backend?.DeviceHandle;
		bool flag;
		if (num.HasValue)
		{
			nint valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault != 0)
			{
				flag = false;
				goto IL_0040;
			}
		}
		flag = true;
		goto IL_0040;
		IL_0040:
		if (flag)
		{
			return null;
		}
		ComPtr<IDXGIDevice> comPtr = default;
		try
		{
			using ComPtr<IDXGIAdapter> comPtr2 = default;
			ComPtr<IDXGIAdapter4> comPtr3 = default;
			try
			{
				if (new ComPtr<IUnknown>((IUnknown*)backend.DeviceHandle).As(&comPtr).FAILED)
				{
					return null;
				}
				if (comPtr.Get()->GetAdapter(comPtr2.GetAddressOf()).FAILED)
				{
					return null;
				}
				if (comPtr2.As(&comPtr3).FAILED)
				{
					return null;
				}
				DXGI_QUERY_VIDEO_MEMORY_INFO dXGI_QUERY_VIDEO_MEMORY_INFO = default;
				comPtr3.Get()->QueryVideoMemoryInfo(0u, DXGI_MEMORY_SEGMENT_GROUP.DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &dXGI_QUERY_VIDEO_MEMORY_INFO);
				return ((long)dXGI_QUERY_VIDEO_MEMORY_INFO.CurrentUsage, (long)dXGI_QUERY_VIDEO_MEMORY_INFO.CurrentReservation);
			}
			finally
			{
				((IDisposable)comPtr3/*cast due to constrained. prefix*/).Dispose();
			}
		}
		finally
		{
			((IDisposable)comPtr/*cast due to constrained. prefix*/).Dispose();
		}
	}

	internal void SetImmersiveModeFromSystemTheme()
	{
		bool immersiveMode = IsSystemInDarkMode();
		SetImmersiveMode(immersiveMode);
	}

	internal bool IsSystemInDarkMode()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
			return registryKey?.GetValue("AppsUseLightTheme") as int? != 1;
		}
		catch
		{
			return false;
		}
	}

	internal unsafe void SetImmersiveMode(bool enabled)
	{
		if ((nint)GameWindowHandle == 0L)
		{
			throw new InvalidOperationException("Game window is not yet ready.");
		}
		uint num = (enabled ? 1u : 0u);
		PInvoke.DwmSetWindowAttribute(new global::Windows.Win32.Foundation.HWND(new IntPtr(GameWindowHandle.Value)), global::Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &num, 4u).ThrowOnFailure();
	}

	internal void InvokeGlobalScaleChanged()
	{
		DefaultGlobalScaleChanged.InvokeSafely();
	}

	internal void InvokeFontChanged()
	{
		DefaultFontChanged.InvokeSafely();
	}

	internal void InvokeStyleChanged()
	{
		DefaultStyleChanged.InvokeSafely();
	}

	private static InterfaceManager WhenFontsReady()
	{
		InterfaceManager nullable = Service<InterfaceManager>.GetNullable();
		IFontAtlas fontAtlas = nullable?.dalamudAtlas;
		if (fontAtlas == null)
		{
			throw new InvalidOperationException("Tried to access fonts before SetupHooks call.");
		}
		if (!fontAtlas.HasBuiltAtlas)
		{
			fontAtlas.BuildTask.GetAwaiter().GetResult();
		}
		return nullable;
	}

	private void OnLogin()
	{
		PlayerState nullable = Service<PlayerState>.GetNullable();
		if (nullable == null)
		{
			return;
		}
		ulong contentId = nullable.ContentId;
		if (contentId == 0L)
		{
			return;
		}
		string styleName = dalamudConfiguration.CharacterStyleAssignments.FirstOrDefault((CharacterStyleAssignment x) => x.ContentId == contentId)?.StyleName;
		if (styleName != null && styleName.Length > 0)
		{
			StyleModel styleModel = dalamudConfiguration.SavedStyles?.FirstOrDefault((StyleModel x) => x.Name == styleName);
			if (styleModel == null)
			{
				Log.Warning("Character style assignment references unknown style {StyleName}, ignoring", styleName);
				return;
			}
			Log.Verbose("Applying character style assignment: {StyleName} for ContentId {ContentId}", styleName, contentId);
			styleModel.Apply();
			dalamudConfiguration.ChosenStyle = styleName;
			InvokeStyleChanged();
			dalamudConfiguration.QueueSave();
		}
	}

	private unsafe void FrameworkOnUpdate(IFramework framework1)
	{
		if (FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance()->GetNetworkModuleProxy() == null)
		{
			return;
		}
		framework.Update -= FrameworkOnUpdate;
		try
		{
			SetupHooks(Service<FontAtlasFactory>.Get());
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Could not set up interface hooks");
			Service<InterfaceManagerWithScene>.ProvideException(exception);
			ClearHooks();
		}
	}

	private void ClearHooks()
	{
		wndProcHookManager.PreWndProc -= WndProcHookManagerOnPreWndProc;
		Interlocked.Exchange(ref setCursorHook, null)?.Dispose();
		Interlocked.Exchange(ref dxgiSwapChainPresentHook, null)?.Dispose();
		Interlocked.Exchange(ref reShadeDxgiSwapChainPresentHook, null)?.Dispose();
		Interlocked.Exchange(ref dxgiSwapChainResizeBuffersHook, null)?.Dispose();
		Interlocked.Exchange(ref dxgiSwapChainHook, null)?.Dispose();
		Interlocked.Exchange(ref reShadeAddonInterface, null)?.Dispose();
	}

	private unsafe IImGuiBackend? RenderDalamudCheckAndInitialize(IDXGISwapChain* swapChain, uint flags)
	{
		if ((flags & 1) != 0)
		{
			return null;
		}
		if (!SwapChainHelper.IsGameDeviceSwapChain(swapChain))
		{
			return null;
		}
		IImGuiBackend imGuiBackend = backend;
		IImGuiBackend result = imGuiBackend ?? InitBackend(swapChain);
		if (!dalamudAtlas.HasBuiltAtlas)
		{
			if (dalamudAtlas.BuildTask.Exception != null)
			{
				Log.Error(dalamudAtlas.BuildTask.Exception, "Failed to initialize Dalamud base fonts");
				Util.Fatal("Failed to initialize Dalamud base fonts.\nPlease report this error.", "Dalamud");
			}
			return null;
		}
		return result;
	}

	private void RenderDalamudDraw(IImGuiBackend activeBackend)
	{
		CumulativePresentCalls++;
		IsMainThreadInPresent = true;
		Action result;
		while (runBeforeImGuiRender.TryDequeue(out result))
		{
			result.InvokeSafely();
		}
		ImGuiIOPtr iO;
		if (dalamudConfiguration.IsDisableViewport || activeBackend.IsMainViewportFullScreen() || ImGui.GetPlatformIO().Monitors.Size == 1)
		{
			iO = ImGui.GetIO();
			iO.ConfigFlags &= ~ImGuiConfigFlags.ViewportsEnable;
		}
		else
		{
			iO = ImGui.GetIO();
			iO.ConfigFlags |= ImGuiConfigFlags.ViewportsEnable;
		}
		activeBackend.Render();
		PostImGuiRender();
		IsMainThreadInPresent = false;
	}

	private unsafe IImGuiBackend InitBackend(IDXGISwapChain* swapChain)
	{
		IWin32Backend win32Backend;
		using (Timings.Start("IM Scene Init", "InitBackend", "/_/Dalamud/Interface/Internal/InterfaceManager.cs", 696))
		{
			try
			{
				win32Backend = new Dx11Win32Backend(swapChain);
				assertHandler.Setup();
			}
			catch (DllNotFoundException exception)
			{
				Service<InterfaceManagerWithScene>.ProvideException(exception);
				Log.Error(exception, "Could not load ImGui dependencies.");
				Environment.Exit(-1);
				throw new InvalidOperationException();
			}
			DalamudStartInfo startInfo = Service<Dalamud>.Get().StartInfo;
			DalamudConfiguration configuration = Service<DalamudConfiguration>.Get();
			FileInfo fileInfo = new FileInfo(Path.Combine(Path.GetDirectoryName(startInfo.ConfigurationPath), "dalamudUI.ini"));
			try
			{
				if (fileInfo.Length > 1200000)
				{
					Log.Warning("dalamudUI.ini was over 1mb, deleting");
					fileInfo.CopyTo(Path.Combine(fileInfo.DirectoryName, $"dalamudUI-{DateTimeOffset.Now.ToUnixTimeSeconds()}.ini"));
					fileInfo.Delete();
				}
			}
			catch (FileNotFoundException)
			{
				Log.Warning("dalamudUI.ini did not exist, ImGUI will create a new one.");
			}
			catch (Exception exception2)
			{
				Log.Error(exception2, "Could not delete dalamudUI.ini");
			}
			win32Backend.UpdateCursor = isOverrideGameCursor;
			win32Backend.IniPath = fileInfo.FullName;
			win32Backend.BuildUi += Display;
			win32Backend.NewInputFrame += OnNewInputFrame;
			StyleModel.TransferOldModels();
			StyleModelV1[] builtInStyles = new StyleModelV1[3]
			{
				StyleModelV1.DalamudStandard,
				StyleModelV1.DalamudClassic,
				StyleModelV1.DalamudHazy
			};
			if (configuration.SavedStyles == null || configuration.SavedStyles.All((StyleModel x) => x.Name != builtInStyles[0].Name))
			{
				configuration.SavedStyles = ((IEnumerable<StyleModel>)builtInStyles).ToList();
				configuration.ChosenStyle = builtInStyles[0].Name;
			}
			for (int num = 0; num < builtInStyles.Length; num++)
			{
				if (configuration.SavedStyles.Count <= num || configuration.SavedStyles[num].Name != builtInStyles[num].Name)
				{
					configuration.SavedStyles.Insert(num, builtInStyles[num]);
				}
				else
				{
					configuration.SavedStyles[num] = builtInStyles[num];
				}
			}
			StyleModel styleModel = configuration.SavedStyles.FirstOrDefault((StyleModel x) => x.Name == configuration.ChosenStyle);
			if (styleModel == null)
			{
				styleModel = StyleModelV1.DalamudStandard;
				configuration.ChosenStyle = styleModel.Name;
				configuration.QueueSave();
			}
			styleModel.Apply();
			ImGuiIOPtr iO = ImGui.GetIO();
			iO.FontGlobalScale = configuration.GlobalUiScale;
			if (!configuration.IsDocking)
			{
				iO = ImGui.GetIO();
				iO.ConfigFlags &= ~ImGuiConfigFlags.DockingEnable;
			}
			else
			{
				iO = ImGui.GetIO();
				iO.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
			}
			if (!configuration.IsGamepadNavigationEnabled)
			{
				iO = ImGui.GetIO();
				iO.BackendFlags &= ~ImGuiBackendFlags.HasGamepad;
				iO = ImGui.GetIO();
				iO.ConfigFlags &= ~ImGuiConfigFlags.NavEnableSetMousePos;
			}
			else
			{
				iO = ImGui.GetIO();
				iO.BackendFlags |= ImGuiBackendFlags.HasGamepad;
				iO = ImGui.GetIO();
				iO.ConfigFlags |= ImGuiConfigFlags.NavEnableSetMousePos;
			}
			iO = ImGui.GetIO();
			iO.ConfigFlags &= ~ImGuiConfigFlags.NavEnableGamepad;
			ImGuiHelpers.MainViewport = ImGui.GetMainViewport();
			Log.Information("[IM] Scene & ImGui setup OK!");
		}
		backend = win32Backend;
		Service<InterfaceManagerWithScene>.Provide(new InterfaceManagerWithScene(this));
		wndProcHookManager.PreWndProc += WndProcHookManagerOnPreWndProc;
		return win32Backend;
	}

	private void WndProcHookManagerOnPreWndProc(WndProcEventArgs args)
	{
		if (args.Message == 26 && dalamudConfiguration.WindowIsImmersive && (MemoryHelper.EqualsZeroTerminatedWideString("ImmersiveColorSet", (nint)args.LParam) || MemoryHelper.EqualsZeroTerminatedWideString("VisualStyleChanged", (nint)args.LParam)))
		{
			SetImmersiveModeFromSystemTheme();
		}
		nint? num = backend?.ProcessWndProcW(args.Hwnd, args.Message, args.WParam, args.LParam);
		if (num.HasValue)
		{
			args.SuppressWithValue(num.Value);
		}
	}

	private void PostImGuiRender()
	{
		Action result;
		while (runAfterImGuiRender.TryDequeue(out result))
		{
			result.InvokeSafely();
		}
		if (!deferredDisposeTextures.IsEmpty)
		{
			int num = 0;
			IDeferredDisposable result2;
			while (deferredDisposeTextures.TryTake(out result2))
			{
				num++;
				result2.RealDispose();
			}
			Log.Verbose("[IM] Disposing {Count} textures", num);
		}
		if (!deferredDisposeDisposables.IsEmpty)
		{
			IDisposable result3;
			while (deferredDisposeDisposables.TryTake(out result3))
			{
				result3.Dispose();
			}
		}
	}

	private unsafe void SetupHooks(FontAtlasFactory fontAtlasFactory)
	{
		dalamudAtlas = fontAtlasFactory.CreateFontAtlas("InterfaceManager", FontAtlasAutoRebuildMode.Disable);
		using (dalamudAtlas.SuppressAutoRebuild())
		{
			DefaultFontHandle = (FontHandle)dalamudAtlas.NewDelegateFontHandle((IFontAtlasBuildToolkit e) =>
			{
				e.OnPreBuild((IFontAtlasBuildToolkitPreBuild tk) =>
				{
					tk.AddDalamudDefaultFont(-1f);
				});
			});
			IconFontHandle = (FontHandle)dalamudAtlas.NewDelegateFontHandle((IFontAtlasBuildToolkit e) =>
			{
				e.OnPreBuild((IFontAtlasBuildToolkitPreBuild tk) =>
				{
					SafeFontConfig fontConfig = new SafeFontConfig
					{
						SizePx = Service<FontAtlasFactory>.Get().DefaultFontSpec.SizePx,
						GlyphMinAdvanceX = 16f,
						GlyphMaxAdvanceX = 16f
					};
					tk.AddFontAwesomeIconFont(in fontConfig);
				});
			});
			IconFontFixedWidthHandle = (FontHandle)dalamudAtlas.NewDelegateFontHandle((IFontAtlasBuildToolkit e) =>
			{
				e.OnPreBuild((IFontAtlasBuildToolkitPreBuild tk) =>
				{
					SafeFontConfig fontConfig = new SafeFontConfig
					{
						SizePx = Service<FontAtlasFactory>.Get().DefaultFontSpec.SizePx,
						GlyphRanges = new ushort[3] { 32, 32, 0 }
					};
					tk.AddDalamudAssetFont(DalamudAsset.FontAwesomeFreeSolid, in fontConfig);
				});
			});
			MonoFontHandle = (FontHandle)dalamudAtlas.NewDelegateFontHandle((IFontAtlasBuildToolkit e) =>
			{
				e.OnPreBuild((IFontAtlasBuildToolkitPreBuild tk) =>
				{
					SafeFontConfig fontConfig = new SafeFontConfig
					{
						SizePx = Service<FontAtlasFactory>.Get().DefaultFontSpec.SizePx
					};
					tk.AddDalamudAssetFont(DalamudAsset.InconsolataRegular, in fontConfig);
				});
			});
			dalamudAtlas.BuildStepChange += (IFontAtlasBuildToolkit e) =>
			{
				e.OnPostBuild((IFontAtlasBuildToolkitPostBuild tk) =>
				{
					tk.CopyGlyphsAcrossFonts(tk.GetFont(DefaultFontHandle), tk.GetFont(MonoFontHandle), missingOnly: true);
					tk.CopyGlyphsAcrossFonts(tk.GetFont(IconFontHandle), tk.GetFont(IconFontFixedWidthHandle), missingOnly: true);
					tk.FitRatio(tk.GetFont(IconFontFixedWidthHandle));
				});
			};
			DefaultFontHandle.ImFontChanged += (IFontHandle _, ILockedImFont font) =>
			{
				ILockedImFont fontLocked = font.NewRef();
				framework.RunOnFrameworkThread(() =>
				{
					ImGui.GetIO().Handle->FontDefault = fontLocked.ImFont;
					defaultFontResourceLock?.Dispose();
					defaultFontResourceLock = fontLocked;
					AfterBuildFonts.InvokeSafely();
				});
			};
		}
		dalamudAtlas.BuildFontsAsync();
		SwapChainHelper.BusyWaitForGameDeviceSwapChain();
		DXGI_SWAP_CHAIN_DESC dXGI_SWAP_CHAIN_DESC = default;
		if (SwapChainHelper.GameDeviceSwapChain->GetDesc(&dXGI_SWAP_CHAIN_DESC).SUCCEEDED)
		{
			gameWindowHandle = dXGI_SWAP_CHAIN_DESC.OutputWindow;
		}
		try
		{
			if (Service<DalamudConfiguration>.Get().WindowIsImmersive)
			{
				SetImmersiveModeFromSystemTheme();
			}
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Could not enable immersive mode");
		}
		setCursorHook = Hook<SetCursorDelegate>.FromImport(null, "user32.dll", "SetCursor", 0u, SetCursorDetour);
		bool reShadeIsSignedByReShade = ReShadeAddonInterface.ReShadeIsSignedByReShade;
		bool flag = reShadeIsSignedByReShade;
		if (flag)
		{
			ReShadeHandlingMode reShadeHandlingMode = dalamudConfiguration.ReShadeHandlingMode;
			bool flag2 = (uint)(reShadeHandlingMode - 2) <= 1u;
			flag = flag2;
		}
		if (flag)
		{
			Log.Warning("Signed ReShade binary detected");
			Service<NotificationManager>.GetAsync().ContinueWith((Task<NotificationManager> nmt) => nmt.Result.AddNotification(new Notification
			{
				MinimizedText = Loc.Localize("ReShadeNoAddonSupportNotificationMinimizedText", "Wrong ReShade installation"),
				Content = Loc.Localize("ReShadeNoAddonSupportNotificationContent", "Your installation of ReShade does not have full addon support, and may not work with Dalamud and/or the game.\nDownload and install ReShade with full addon-support."),
				Type = NotificationType.Warning,
				InitialDuration = TimeSpan.MaxValue,
				ShowIndeterminateIfNoExpiry = false
			})).ContinueWith((Task<IActiveNotification> t) =>
			{
				t.Result.DrawActions += (INotificationDrawArgs _) =>
				{
					ImGuiHelpers.ScaledDummy(2f);
					if (DalamudComponents.PrimaryButton(Loc.Localize("LearnMore", "Learn more...")))
					{
						Util.OpenLink("https://dalamud.dev/news/2024/07/23/reshade/");
					}
				};
			});
		}
		Log.Information("===== S W A P C H A I N =====");
		StringBuilder stringBuilder = new StringBuilder();
		foreach (ProcessModule allReShadeModule in ReShadeAddonInterface.AllReShadeModules)
		{
			stringBuilder.Clear();
			stringBuilder.Append("ReShade detected: ");
			stringBuilder.Append(allReShadeModule.FileName).Append('(');
			stringBuilder.Append(allReShadeModule.FileVersionInfo.OriginalFilename);
			stringBuilder.Append("; ").Append(allReShadeModule.FileVersionInfo.ProductName);
			stringBuilder.Append("; ").Append(allReShadeModule.FileVersionInfo.ProductVersion);
			stringBuilder.Append("; ").Append(allReShadeModule.FileVersionInfo.FileDescription);
			stringBuilder.Append("; ").Append(allReShadeModule.FileVersionInfo.FileVersion);
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(4, 1, stringBuilder2);
			handler.AppendLiteral("@ 0x");
			handler.AppendFormatted(allReShadeModule.BaseAddress, "X");
			stringBuilder2.Append(ref handler);
			if (allReShadeModule != ReShadeAddonInterface.ReShadeModule)
			{
				stringBuilder.Append(" [ignored by Dalamud]");
			}
			Log.Information(stringBuilder.ToString());
		}
		if (ReShadeAddonInterface.AllReShadeModules.Length > 1)
		{
			Log.Warning("Multiple ReShade dlls are detected.");
		}
		ReShadeDxgiSwapChainPresentDelegate reShadeDxgiSwapChainPresentDelegate = null;
		DxgiSwapChainPresentDelegate dxgiSwapChainPresentDelegate = null;
		nint num = 0;
		ReShadeHandlingMode reShadeHandlingMode2 = dalamudConfiguration.ReShadeHandlingMode;
		ResizeBuffersDelegate resizeBuffersDelegate;
		if (ReShadeAddonInterface.ReShadeModule != null && reShadeHandlingMode2 != ReShadeHandlingMode.None)
		{
			if ((uint)reShadeHandlingMode2 <= 1u)
			{
				if (SwapChainHelper.UnwrapReShade())
				{
					Log.Information("Unwrapped ReShade");
				}
				else
				{
					Log.Warning("Could not unwrap ReShade");
				}
			}
			else if (dalamudConfiguration.SwapChainHookMode != SwapChainHelper.HookMode.VTable)
			{
				if ((uint)(reShadeHandlingMode2 - 2) > 1u)
				{
					if (reShadeHandlingMode2 == ReShadeHandlingMode.HookReShadeDxgiSwapChainOnPresent)
					{
						num = ReShadeAddonInterface.FindReShadeDxgiSwapChainOnPresent();
						if (num != 0)
						{
							Log.Information("Found ReShade::DXGISwapChain::on_present at {addr}", Util.DescribeAddress(num));
							reShadeDxgiSwapChainPresentDelegate = ReShadeDxgiSwapChainOnPresentDetour;
							resizeBuffersDelegate = AsHookDxgiSwapChainResizeBuffersDetour;
							goto IL_0511;
						}
						Log.Warning("ReShade::DXGISwapChain::on_present could not be found");
					}
				}
				else
				{
					if (ReShadeAddonInterface.TryRegisterAddon(out reShadeAddonInterface))
					{
						Log.Information("Registered as a ReShade addon");
						resizeBuffersDelegate = AsReShadeAddonDxgiSwapChainResizeBuffersDetour;
						goto IL_0511;
					}
					Log.Warning("Could not register as ReShade addon");
				}
			}
		}
		resizeBuffersDelegate = AsHookDxgiSwapChainResizeBuffersDetour;
		dxgiSwapChainPresentDelegate = DxgiSwapChainPresentDetour;
		goto IL_0511;
		IL_0511:
		SwapChainHelper.HookMode swapChainHookMode = dalamudConfiguration.SwapChainHookMode;
		if (swapChainHookMode == SwapChainHelper.HookMode.ByteCode || swapChainHookMode != SwapChainHelper.HookMode.VTable)
		{
			Log.Information("Hooking using bytecode...");
			dxgiSwapChainResizeBuffersHook = Hook<ResizeBuffersDelegate>.FromAddress((nint)SwapChainHelper.GameDeviceSwapChainVtbl->ResizeBuffers, resizeBuffersDelegate);
			Log.Information("Hooked IDXGISwapChain::ResizeBuffers using bytecode: {addr}", Util.DescribeAddress(dxgiSwapChainResizeBuffersHook.Address));
			if (dxgiSwapChainPresentDelegate != null)
			{
				dxgiSwapChainPresentHook = Hook<DxgiSwapChainPresentDelegate>.FromAddress((nint)SwapChainHelper.GameDeviceSwapChainVtbl->Present, dxgiSwapChainPresentDelegate);
				Log.Information("Hooked IDXGISwapChain::Present using bytecode: {addr}", Util.DescribeAddress(dxgiSwapChainPresentHook.Address));
			}
			if (reShadeDxgiSwapChainPresentDelegate != null && num != 0)
			{
				reShadeDxgiSwapChainPresentHook = Hook<ReShadeDxgiSwapChainPresentDelegate>.FromAddress(num, reShadeDxgiSwapChainPresentDelegate);
				Log.Information("Hooked ReShade::DXGISwapChain::on_present using bytecode: {addr}", Util.DescribeAddress(reShadeDxgiSwapChainPresentHook.Address));
			}
		}
		else
		{
			Log.Information("Hooking using VTable...");
			dxgiSwapChainHook = new ObjectVTableHook<IDXGISwapChain4.Vtbl<IDXGISwapChain4>>(SwapChainHelper.GameDeviceSwapChain);
			dxgiSwapChainResizeBuffersHook = dxgiSwapChainHook.CreateHook("ResizeBuffers", resizeBuffersDelegate);
			Log.Information("Hooked IDXGISwapChain::ResizeBuffers using VTable: {addr}", Util.DescribeAddress(dxgiSwapChainResizeBuffersHook.Address));
			if (dxgiSwapChainPresentDelegate != null)
			{
				dxgiSwapChainPresentHook = dxgiSwapChainHook.CreateHook("Present", dxgiSwapChainPresentDelegate);
				Log.Information("Hooked IDXGISwapChain::Present using VTable: {addr}", Util.DescribeAddress(dxgiSwapChainPresentHook.Address));
			}
			Log.Information("Detouring vtable at {addr}: {prev} to {new}", Util.DescribeAddress(dxgiSwapChainHook.Address), Util.DescribeAddress(dxgiSwapChainHook.OriginalVTableAddress), Util.DescribeAddress(dxgiSwapChainHook.OverridenVTableAddress));
		}
		setCursorHook.Enable();
		reShadeDxgiSwapChainPresentHook?.Enable();
		dxgiSwapChainResizeBuffersHook.Enable();
		dxgiSwapChainPresentHook?.Enable();
		dxgiSwapChainHook?.Enable();
		if (reShadeAddonInterface != null)
		{
			reShadeAddonInterface.InitSwapChain += ReShadeAddonInterfaceOnInitSwapChain;
			reShadeAddonInterface.DestroySwapChain += ReShadeAddonInterfaceOnDestroySwapChain;
			if (dalamudConfiguration.ReShadeHandlingMode == ReShadeHandlingMode.ReShadeAddonPresent)
			{
				reShadeAddonInterface.Present += ReShadeAddonInterfaceOnPresent;
			}
			else
			{
				reShadeAddonInterface.ReShadeOverlay += ReShadeAddonInterfaceOnReShadeOverlay;
			}
		}
	}

	private nint SetCursorDetour(nint hCursor)
	{
		if (lastWantCapture)
		{
			IWin32Backend? win32Backend = backend;
			if (win32Backend != null && !win32Backend.IsImGuiCursor(hCursor) && OverrideGameCursor)
			{
				return 0;
			}
		}
		if ((!(setCursorHook?.IsDisposed)) ?? false)
		{
			return setCursorHook.Original(hCursor);
		}
		return (nint)TerraFX.Interop.Windows.Windows.SetCursor((HCURSOR)hCursor);
	}

	private void OnNewInputFrame()
	{
		ImGuiIOPtr iO = ImGui.GetIO();
		DalamudInterface nullable = Service<DalamudInterface>.GetNullable();
		GamepadState nullable2 = Service<GamepadState>.GetNullable();
		KeyState nullable3 = Service<KeyState>.GetNullable();
		if (nullable == null || nullable2 == null || nullable3 == null)
		{
			return;
		}
		iO.ConfigFlags &= ~ImGuiConfigFlags.NoMouse;
		if (iO.WantTextInput)
		{
			nullable3.ClearAll();
		}
		bool flag = (iO.BackendFlags & ImGuiBackendFlags.HasGamepad) > ImGuiBackendFlags.None;
		nullable2.EnableGamepadNav = (iO.ConfigFlags & ImGuiConfigFlags.NavEnableGamepad) > ImGuiConfigFlags.None;
		if (flag && nullable2.Raw(GamepadButtons.L1) > 0f && nullable2.Pressed(GamepadButtons.L3) > 0f)
		{
			nullable2.EnableGamepadNav = !nullable2.EnableGamepadNav;
		}
		if (!nullable2.EnableGamepadNav || !this.dalamudConfiguration.AutoExitGamepadNavigation)
		{
			gamepadAutoExit.Reset();
		}
		else if (gamepadAutoExit.ShouldExit())
		{
			nullable2.EnableGamepadNav = false;
		}
		if (flag && (iO.ConfigFlags & ImGuiConfigFlags.NavEnableGamepad) > ImGuiConfigFlags.None)
		{
			bool down = nullable2.Raw(GamepadButtons.North) != 0f;
			bool down2 = nullable2.Raw(GamepadButtons.East) != 0f;
			bool down3 = nullable2.Raw(GamepadButtons.South) != 0f;
			bool down4 = nullable2.Raw(GamepadButtons.West) != 0f;
			bool down5 = nullable2.Raw(GamepadButtons.DpadUp) != 0f;
			bool down6 = nullable2.Raw(GamepadButtons.DpadRight) != 0f;
			bool down7 = nullable2.Raw(GamepadButtons.DpadDown) != 0f;
			bool down8 = nullable2.Raw(GamepadButtons.DpadLeft) != 0f;
			float num = ((nullable2.LeftStick.Y > 0f) ? (nullable2.LeftStick.Y / 100f) : 0f);
			float num2 = ((nullable2.LeftStick.X > 0f) ? (nullable2.LeftStick.X / 100f) : 0f);
			float num3 = ((nullable2.LeftStick.Y < 0f) ? ((0f - nullable2.LeftStick.Y) / 100f) : 0f);
			float num4 = ((nullable2.LeftStick.X < 0f) ? ((0f - nullable2.LeftStick.X) / 100f) : 0f);
			bool down9 = nullable2.Raw(GamepadButtons.L1) != 0f;
			bool down10 = nullable2.Raw(GamepadButtons.L2) != 0f;
			bool down11 = nullable2.Raw(GamepadButtons.R1) != 0f;
			bool down12 = nullable2.Raw(GamepadButtons.R2) != 0f;
			iO.AddKeyEvent(ImGuiKey.GamepadFaceUp, down);
			iO.AddKeyEvent(ImGuiKey.GamepadFaceRight, down2);
			iO.AddKeyEvent(ImGuiKey.GamepadFaceDown, down3);
			iO.AddKeyEvent(ImGuiKey.GamepadFaceLeft, down4);
			iO.AddKeyEvent(ImGuiKey.GamepadDpadUp, down5);
			iO.AddKeyEvent(ImGuiKey.GamepadDpadRight, down6);
			iO.AddKeyEvent(ImGuiKey.GamepadDpadDown, down7);
			iO.AddKeyEvent(ImGuiKey.GamepadDpadLeft, down8);
			iO.AddKeyAnalogEvent(ImGuiKey.GamepadLStickUp, num != 0f, num);
			iO.AddKeyAnalogEvent(ImGuiKey.GamepadLStickRight, num2 != 0f, num2);
			iO.AddKeyAnalogEvent(ImGuiKey.GamepadLStickDown, num3 != 0f, num3);
			iO.AddKeyAnalogEvent(ImGuiKey.GamepadLStickLeft, num4 != 0f, num4);
			iO.AddKeyEvent(ImGuiKey.GamepadL1, down9);
			iO.AddKeyEvent(ImGuiKey.GamepadL2, down10);
			iO.AddKeyEvent(ImGuiKey.GamepadR1, down11);
			iO.AddKeyEvent(ImGuiKey.GamepadR2, down12);
			if (nullable2.Pressed(GamepadButtons.R3) > 0f)
			{
				DalamudConfiguration dalamudConfiguration = Service<DalamudConfiguration>.Get();
				nullable.TogglePluginInstallerWindowTo(dalamudConfiguration.PluginInstallerOpen);
			}
		}
	}

	private void Display()
	{
		if (framework.IsFrameworkUnloading)
		{
			return;
		}
		LastImGuiIoPtr = ImGui.GetIO();
		lastWantCapture = LastImGuiIoPtr.WantCaptureMouse;
		WindowSystem.HasAnyWindowSystemFocus = false;
		WindowSystem.FocusedWindowSystemNamespace = string.Empty;
		WindowSystem.ShouldInhibitAtkCloseEvents = false;
		WindowSystem.ShouldInhibitAtkCollisions = false;
		if (IsDispatchingEvents)
		{
			try
			{
				Draw?.Invoke();
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Error when invoking global Draw");
				Util.Fatal("An internal error occurred while drawing the Dalamud UI and the game must close.\nPlease report this error.", "Dalamud");
			}
			Service<NotificationManager>.GetNullable()?.Draw();
		}
	}
}
