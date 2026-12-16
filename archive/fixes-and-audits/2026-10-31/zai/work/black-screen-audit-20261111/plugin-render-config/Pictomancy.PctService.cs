using System;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit;
using KamiToolKit.Overlay.UiOverlay;
using Pictomancy.DXDraw;
using Pictomancy.VfxDraw;

namespace Pictomancy;

public class PctService
{
	[CompilerGenerated]
	private static class <>O
	{
		public static OnUpdateDelegate <0>__Update;
	}

	private static DXRenderer? _dxRenderer;

	private static SceneDepth? _sceneDepth;

	private static SceneInfo? _sceneInfo;

	private static SceneNormal? _sceneNormal;

	private static VfxRenderer? _vfxRenderer;

	private static OverlayController? _overlayController;

	private static PctOverlayNode? _overlayNode;

	private static GaolbreakHeartbeatReader _gbHeartbeat;

	internal static PctDrawList DrawList;

	internal static PctDrawHints Hints;

	private static bool _initialized;

	private static bool _kamiInitialized;

	private static bool _vfxFrameworkSubscribed;

	[PluginService]
	internal static IDalamudPluginInterface PluginInterface { get; private set; }

	[PluginService]
	internal static IGameGui GameGui { get; private set; }

	[PluginService]
	internal static ICondition Condition { get; private set; }

	[PluginService]
	internal static IPluginLog Log { get; private set; }

	[PluginService]
	internal static ISigScanner SigScanner { get; private set; }

	[PluginService]
	internal static IFramework Framework { get; private set; }

	[PluginService]
	internal static IGameInteropProvider HookProvider { get; private set; }

	public static VfxRenderer VfxRenderer => _vfxRenderer;

	public static PctContext Initialize(IDalamudPluginInterface pluginInterface, PctOptions? options = null)
	{
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e4: Expected Obj, but got Unknown
		if (_initialized)
		{
			throw new InvalidOperationException("Pictomancy is already initialized. Dispose the existing PctContext before calling Initialize again.");
		}
		if (options == null)
		{
			options = new PctOptions();
		}
		pluginInterface.Create<PctService>(Array.Empty<object>());
		_initialized = true;
		if (options.EnableDxRenderer)
		{
			if (options.EnableKtkOutput)
			{
				KamiToolKitLibrary.Initialize(pluginInterface, "PctOverlay");
				_kamiInitialized = true;
				Framework.RunOnFrameworkThread((Action)(() =>
				{
					_overlayController = new OverlayController();
					_overlayNode = new PctOverlayNode();
					_overlayController.AddNode(_overlayNode);
				}));
			}
			_dxRenderer = new DXRenderer(options);
			_sceneDepth = new SceneDepth();
			_sceneInfo = new SceneInfo();
			_sceneNormal = new SceneNormal();
			_gbHeartbeat = new GaolbreakHeartbeatReader(pluginInterface);
		}
		if (options.EnableVfxRenderer)
		{
			_vfxRenderer = new VfxRenderer();
			VfxFunctions.Initialize();
			IFramework framework = Framework;
			OnUpdateDelegate val = <>O.<0>__Update;
			if (val == null)
			{
				OnUpdateDelegate val2 = Update;
				<>O.<0>__Update = val2;
				val = val2;
			}
			framework.Update += val;
			_vfxFrameworkSubscribed = true;
		}
		return new PctContext();
	}

	public static void Dispose()
	{
		DisposeInternal();
	}

	internal static void DisposeInternal()
	{
		//IL_00c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Expected Obj, but got Unknown
		if (!_initialized)
		{
			return;
		}
		_initialized = false;
		_overlayController?.Dispose();
		_overlayController = null;
		if (_kamiInitialized)
		{
			KamiToolKitLibrary.Dispose();
			_kamiInitialized = false;
		}
		_dxRenderer?.Dispose();
		_dxRenderer = null;
		_sceneDepth?.Dispose();
		_sceneDepth = null;
		_sceneInfo?.Dispose();
		_sceneInfo = null;
		_sceneNormal?.Dispose();
		_sceneNormal = null;
		_vfxRenderer?.Dispose();
		_vfxRenderer = null;
		if (_vfxFrameworkSubscribed)
		{
			IFramework framework = Framework;
			OnUpdateDelegate val = <>O.<0>__Update;
			if (val == null)
			{
				OnUpdateDelegate val2 = Update;
				<>O.<0>__Update = val2;
				val = val2;
			}
			framework.Update -= val;
			_vfxFrameworkSubscribed = false;
		}
	}

	internal static void Update(IFramework framework)
	{
		_vfxRenderer?.Update();
	}

	public static PctDrawList GetDrawList()
	{
		if (DrawList == null)
		{
			throw new InvalidOperationException("GetDrawList called without Draw");
		}
		return DrawList;
	}

	public static PctDrawList? Draw(Nullable imguidrawlist = null, PctDrawHints? hints = null)
	{
		if (_dxRenderer == null)
		{
			return null;
		}
		Hints = hints ?? new PctDrawHints();
		if (!Hints.DrawInCutscene && IsInCutscene())
		{
			return null;
		}
		if (!Hints.DrawWhenFaded && IsFaded())
		{
			return null;
		}
		bool flag = Hints.AutoDraw == AutoDraw.NativeOverlay;
		UIMask uIMask = Hints.UIMask;
		if (flag)
		{
			uIMask = UIMask.None;
		}
		else if (uIMask == UIMask.Default)
		{
			uIMask = ((_gbHeartbeat.Alive() || IsResolutionScaled()) ? UIMask.None : UIMask.BackbufferAlpha);
		}
		return DrawList = new PctDrawList(imguidrawlist, _dxRenderer, _sceneDepth, _sceneInfo, _sceneNormal, Hints.AutoDraw, uIMask, _overlayNode, Hints.DefaultParams);
	}

	private static bool IsInCutscene()
	{
		if (!Condition[(ConditionFlag)35])
		{
			return Condition[(ConditionFlag)78];
		}
		return true;
	}

	private unsafe static bool IsResolutionScaled()
	{
		Device* ptr = Device.Instance();
		RenderTargetManager* ptr2 = RenderTargetManager.Instance();
		if (ptr == null || ptr2 == null || ((RenderTargetManager)ptr2).DepthStencil == null)
		{
			return false;
		}
		if (((Texture)((RenderTargetManager)ptr2).DepthStencil).ActualWidth == ((Device)ptr).Width)
		{
			return ((Texture)((RenderTargetManager)ptr2).DepthStencil).ActualHeight != ((Device)ptr).Height;
		}
		return true;
	}

	private unsafe static bool IsFaded()
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		AtkUnitBase* address = (AtkUnitBase*)GameGui.GetAddonByName("FadeMiddle", 1).Address;
		AtkUnitBase* address2 = (AtkUnitBase*)GameGui.GetAddonByName("FadeBlack", 1).Address;
		if (address == null || !((AtkUnitBase)address).IsVisible)
		{
			if (address2 != null)
			{
				return ((AtkUnitBase)address2).IsVisible;
			}
			return false;
		}
		return true;
	}
}
