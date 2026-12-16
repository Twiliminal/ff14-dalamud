using System.Runtime.CompilerServices;
using ComplexTweaks.Attributes;
using ComplexTweaks.TweakSystem;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Common.Lua;
using clib.Services;

namespace ComplexTweaks.Tweaks;

[Tweak(false, false, false, null)]
public class AutoSnipeQuests : Tweak
{
	private unsafe delegate ulong EnqueueSnipeTaskDelegate(EventSceneModuleImplBase* scene, lua_State* state);

	public override string Name => "Sniper no sniping";

	public override string Description => "Automatically completes snipe quests.";

	private Hook<EnqueueSnipeTaskDelegate> EnqueueSnipeTaskHook { get; set; }

	[SigHook("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 50 48 8B F9 48 8D 4C 24 ??")]
	private unsafe ulong EnqueueSnipeTask(EventSceneModuleImplBase* scene, lua_State* state)
	{
		try
		{
			TValue* top = ((lua_State)state).top;
			((TValue)top).tt = 3;
			((Value)(&((TValue)top).value)).n = 1.0;
			TValue** top2 = &((lua_State)state).top;
			*top2 = (TValue*)((byte*)(*top2) + Unsafe.SizeOf<TValue>());
			return 1uL;
		}
		catch
		{
			return EnqueueSnipeTaskHook.Original(scene, state);
		}
	}

	public unsafe override void SetupHooks()
	{
		EnqueueSnipeTaskHook = Svc.Hook.HookFromAddress<EnqueueSnipeTaskDelegate>(Svc.SigScanner.ScanText("48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 48 83 EC 50 48 8B F9 48 8D 4C 24 ??"), (EnqueueSnipeTaskDelegate)EnqueueSnipeTask, (HookBackend)0);
	}
}
