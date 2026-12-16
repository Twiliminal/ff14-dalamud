using System;
using System.Collections.Generic;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Splatoon.Modules;
using Splatoon.SplatoonScripting;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.Memory;

internal class ObjectEffectProcessor : IDisposable
{
	internal Hook<PlayAnimation> ProcessObjectEffectHook;

	internal unsafe void ProcessObjectEffectDetour(EventObject* thisPtr, uint entityId, uint actionId, ulong a4)
	{
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b4: Invalid comparison between Unknown and I4
		try
		{
			if (Splatoon.P.Config.Logging)
			{
				string text = $"ObjectEffect: on {((EventObject)thisPtr).Name.Read()} {((EventObject)thisPtr).EntityId.Format()}/{((EventObject)thisPtr).BaseId.Format()} data {entityId}, {actionId}";
				Logger.Log(text);
				if ((int)((EventObject)thisPtr).ObjectKind != 1)
				{
					Splatoon.P.LogWindow.Log(text);
				}
			}
			if (!AttachedInfo.ObjectEffectInfos.ContainsKey((nint)thisPtr))
			{
				AttachedInfo.ObjectEffectInfos[(nint)thisPtr] = new List<CachedObjectEffectInfo>();
			}
			AttachedInfo.ObjectEffectInfos[(nint)thisPtr].Add(new CachedObjectEffectInfo
			{
				StartTime = Environment.TickCount64,
				data1 = entityId,
				data2 = actionId
			});
			ScriptingProcessor.OnObjectEffect(((EventObject)thisPtr).EntityId, entityId, actionId);
		}
		catch (Exception e)
		{
			e.Log();
		}
		ProcessObjectEffectHook.Original.Invoke(thisPtr, entityId, actionId, a4);
	}

	public void Dispose()
	{
		ProcessObjectEffectHook?.Disable();
		ProcessObjectEffectHook?.Dispose();
	}

	private unsafe ObjectEffectProcessor()
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected Obj, but got Unknown
		try
		{
			ProcessObjectEffectHook = Svc.Hook.HookFromAddress<PlayAnimation>(Addresses.PlayAnimation.Value, (PlayAnimation)ProcessObjectEffectDetour, (HookBackend)0);
			ProcessObjectEffectHook.Enable();
		}
		catch (Exception e)
		{
			e.LogWarning();
		}
	}
}
