using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameFunctions.VirtualTableClassifier;
using ECommons.GameHelpers.LegacyPlayer;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Reloaded.Hooks.Definitions.X64;
using Splatoon.Modules;
using Splatoon.SplatoonScripting;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.Memory;

public static class AttachedInfo
{
	private delegate nint GameObject_ctor(nint obj);

	[Function(/*Could not decode attribute arguments.*/)]
	private unsafe delegate nint ActorVfxCreateDelegate2(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7);

	[CompilerGenerated]
	private static class <>O
	{
		public static GameObject_ctor <0>__GameObject_ctor_detour;

		public static ActorVfxCreateDelegate2 <1>__ActorVfxNewHandler;

		public static OnUpdateDelegate <2>__Tick;
	}

	private static Hook<GameObject_ctor>? GameObject_ctor_hook = null;

	public static Dictionary<nint, CachedCastInfo> CastInfos = new Dictionary<nint, CachedCastInfo>();

	public static Dictionary<nint, List<CachedObjectEffectInfo>> ObjectEffectInfos = new Dictionary<nint, List<CachedObjectEffectInfo>>();

	public static Dictionary<nint, Dictionary<string, VFXInfo>> VFXInfos = new Dictionary<nint, Dictionary<string, VFXInfo>>();

	public static Dictionary<nint, List<CachedTetherInfo>> TetherInfos = new Dictionary<nint, List<CachedTetherInfo>>();

	private static HashSet<nint> Casters = new HashSet<nint>();

	private static Hook<ActorVfxCreateDelegate2>? ActorVfxCreateHook;

	internal unsafe static void Init()
	{
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006a: Expected Obj, but got Unknown
		GenericHelpers.Safe(() =>
		{
			GameObject_ctor_hook = Svc.Hook.HookFromAddress<GameObject_ctor>(Svc.SigScanner.ScanText("48 8D 05 ?? ?? ?? ?? 48 89 01 33 C0 48 89 41 10 48 89 41 18 89 81 ?? ?? ?? ?? 48 89 81"), (GameObject_ctor)GameObject_ctor_detour, (HookBackend)0);
			GameObject_ctor_hook.Enable();
		});
		GenericHelpers.Safe(() =>
		{
			nint num = Svc.SigScanner.ScanText("40 53 55 56 57 48 81 EC ?? ?? ?? ?? 0F 29 B4 24 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 0F B6 AC 24 ?? ?? ?? ?? 0F 28 F3 49 8B F8");
			ActorVfxCreateHook = Svc.Hook.HookFromAddress<ActorVfxCreateDelegate2>(num, (ActorVfxCreateDelegate2)ActorVfxNewHandler, (HookBackend)0);
			ActorVfxCreateHook.Enable();
		});
		IFramework framework = Svc.Framework;
		OnUpdateDelegate val = <>O.<2>__Tick;
		if (val == null)
		{
			OnUpdateDelegate val2 = Tick;
			<>O.<2>__Tick = val2;
			val = val2;
		}
		framework.Update += val;
	}

	internal static void Dispose()
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0020: Expected Obj, but got Unknown
		IFramework framework = Svc.Framework;
		OnUpdateDelegate val = <>O.<2>__Tick;
		if (val == null)
		{
			OnUpdateDelegate val2 = Tick;
			<>O.<2>__Tick = val2;
			val = val2;
		}
		framework.Update -= val;
		if (GameObject_ctor_hook != null)
		{
			GameObject_ctor_hook.Disable();
			GameObject_ctor_hook.Dispose();
			GameObject_ctor_hook = null;
		}
		ActorVfxCreateHook?.Disable();
		ActorVfxCreateHook?.Dispose();
		CastInfos = null;
		VFXInfos = null;
		ObjectEffectInfos = null;
	}

	private unsafe static nint ActorVfxNewHandler(char* a1, nint a2, nint a3, float a4, char a5, ushort a6, char a7)
	{
		try
		{
			string text = MemoryHelper.ReadString(new IntPtr(a1), Encoding.ASCII, 256);
			if (!VFXInfos.ContainsKey(a2))
			{
				VFXInfos[a2] = new Dictionary<string, VFXInfo>();
			}
			VFXInfos[a2][text] = new VFXInfo
			{
				SpawnTime = Environment.TickCount64
			};
			IGameObject val = Svc.Objects.CreateObjectReference(a2);
			ScriptingProcessor.OnVFXSpawn(val.EntityId, text);
			if (!Utils.BlacklistedVFX.Contains(text))
			{
				ICharacter val2 = (ICharacter)(object)((val is ICharacter) ? val : null);
				if (val2 != null)
				{
					object obj;
					if (!((IGameObject)(object)val2).AddressEquals((IGameObject)(object)Splatoon.BasePlayer))
					{
						IPlayerCharacter val3 = (IPlayerCharacter)(object)((val2 is IPlayerCharacter) ? val2 : null);
						obj = ((val3 != null) ? val3.GetJob().ToString() : (((IGameObject)val2).DataId.ToString() ?? "Unknown"));
					}
					else
					{
						obj = "me";
					}
					string value = (string)obj;
					string text2 = $"VFX {text} spawned on {value} npc id={val2.NameId}, model id={((ModelContainer)(&((Character)val2.Struct()).ModelContainer)).ModelCharaId}, name npc id={val2.NameId}, position={((IGameObject)val2).Position}, name={((IGameObject)val2).Name}";
					Splatoon.P.ChatMessageQueue.Enqueue(text2);
					if (Splatoon.P.Config.Logging)
					{
						Logger.Log(text2);
					}
					if (((IGameObject?)(object)val2).IsBattleNpc())
					{
						Splatoon.P.LogWindow.Log(text2);
					}
				}
				else
				{
					string text3 = $"VFX {text} spawned on {val.DataId} npc id={((GameObject)val.Struct()).GetNameId()}, position={val.Position}";
					Splatoon.P.ChatMessageQueue.Enqueue(text3);
					if (Splatoon.P.Config.Logging)
					{
						Logger.Log(text3);
					}
					if (val.IsBattleNpc())
					{
						Splatoon.P.LogWindow.Log(text3);
					}
				}
			}
		}
		catch (Exception e)
		{
			e.Log();
		}
		return ActorVfxCreateHook.Original(a1, a2, a3, a4, a5, a6, a7);
	}

	public static bool TryGetVfx(this IGameObject go, out Dictionary<string, VFXInfo>? fx)
	{
		if (VFXInfos.ContainsKey(go.Address))
		{
			fx = VFXInfos[go.Address];
			return true;
		}
		fx = null;
		return false;
	}

	public static List<CachedTetherInfo> GetOrCreateTetherInfo(nint ptr)
	{
		if (TetherInfos.TryGetValue(ptr, out List<CachedTetherInfo> value))
		{
			return value;
		}
		TetherInfos[ptr] = new List<CachedTetherInfo>();
		return TetherInfos[ptr];
	}

	public unsafe static List<CachedTetherInfo> GetOrCreateTetherInfo(Character* ptr)
	{
		return GetOrCreateTetherInfo((nint)ptr);
	}

	public static bool TryGetSpecificVfxInfo(this IGameObject go, string path, out VFXInfo info)
	{
		if (go.TryGetVfx(out Dictionary<string, VFXInfo> fx) && fx != null && fx.ContainsKey(path))
		{
			info = fx[path];
			return true;
		}
		info = default;
		return false;
	}

	private static nint GameObject_ctor_detour(nint ptr)
	{
		CastInfos.Remove(ptr);
		Casters.Remove(ptr);
		VFXInfos.Remove(ptr);
		ObjectEffectInfos.Remove(ptr);
		TetherInfos.Remove(ptr);
		return GameObject_ctor_hook.Original(ptr);
	}

	private unsafe static void Tick(object _)
	{
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e4: Unknown result type (might be due to invalid IL or missing references)
		foreach (IGameObject item in (IEnumerable<IGameObject>)Svc.Objects)
		{
			if (!item.IsBattleChara(out IBattleChara chr))
			{
				continue;
			}
			bool flag;
			try
			{
				flag = ((BattleChara)chr.Struct()).GetCastInfo() != null && chr.IsCasting;
			}
			catch
			{
				continue;
			}
			if (flag)
			{
				if (Casters.Contains(((IGameObject)chr).Address))
				{
					continue;
				}
				CastInfos[((IGameObject)chr).Address] = new CachedCastInfo(CharacterFunctions.get_CastInfo(chr).ActionId, Environment.TickCount64 - (long)(CharacterFunctions.get_CastInfo(chr).CurrentCastTime * 1000f));
				Casters.Add(((IGameObject)chr).Address);
				string text = ((!Splatoon.P.Config.LogPosition) ? $"{((IGameObject)chr).Name} starts casting {CharacterFunctions.get_CastInfo(chr).ActionId} ({((ICharacter)chr).NameId}>{CharacterFunctions.get_CastInfo(chr).ActionId})" : $"{((IGameObject)chr).Name} ({item.Position}) starts casting {CharacterFunctions.get_CastInfo(chr).ActionId} ({((ICharacter)chr).NameId}>{CharacterFunctions.get_CastInfo(chr).ActionId})");
				ScriptingProcessor.OnStartingCast(((IGameObject)chr).EntityId, CharacterFunctions.get_CastInfo(chr).ActionId);
				Splatoon.P.ChatMessageQueue.Enqueue(text);
				if (Splatoon.P.Config.Logging)
				{
					Logger.Log(text);
					if (((IGameObject?)(object)chr).IsBattleNpc())
					{
						Splatoon.P.LogWindow.Log(text);
					}
				}
			}
			else if (Casters.Contains(((IGameObject)chr).Address))
			{
				Casters.Remove(((IGameObject)chr).Address);
			}
		}
	}

	public static bool TryGetCastTime(nint ptr, IEnumerable<uint> castId, out float castTime)
	{
		if (CastInfos.TryGetValue(ptr, out var value) && castId.Contains(value.ID))
		{
			castTime = (float)(Environment.TickCount64 - value.StartTime) / 1000f;
			return true;
		}
		castTime = 0f;
		return false;
	}

	public static bool TryGetCastTime(nint ptr, uint castId, out float castTime)
	{
		if (CastInfos.TryGetValue(ptr, out var value) && castId == value.ID)
		{
			castTime = (float)(Environment.TickCount64 - value.StartTime) / 1000f;
			return true;
		}
		castTime = 0f;
		return false;
	}
}
