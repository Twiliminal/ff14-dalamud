using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AutoDuty.Data;
using ECommons.DalamudServices;
using ECommons.IPC;

namespace AutoDuty.IPC;

internal static class BossMod_IPCSubscriber
{
	public enum DestinationStrategy
	{
		None,
		Pathfind,
		Explicit
	}

	public static readonly Dictionary<string, string> RestoreValues = new Dictionary<string, string>();

	internal static bool IsEnabled
	{
		get
		{
			if (!IPCSubscriber_Common.IsReady("BossMod"))
			{
				return IPCSubscriber_Common.IsReady("BossModReborn");
			}
			return true;
		}
	}

	public static bool HasModuleByDataId(uint id)
	{
		return ECommonsIPC.BossMod.HasModuleByDataId(id);
	}

	public static void DisableModule(string moduleName, bool disable)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			Svc.Log.Debug($"BossMod IPC - Disabling Module: {moduleName}, Disable: {disable}", Array.Empty<object>());
			ECommonsIPC.BossMod.DisableModule(moduleName, disable);
		}
	}

	public static void AddPreset(string name, string preset)
	{
		if (ECommonsIPC.BossMod.Presets_Get(name) == null)
		{
			Svc.Log.Debug($"BossMod Adding Preset: {name} {ECommonsIPC.BossMod.Presets_Create(preset, arg2: true)}", Array.Empty<object>());
		}
	}

	public static void RefreshPreset(string name, string preset)
	{
		if (ECommonsIPC.BossMod.Presets_Get(name) != null)
		{
			ECommonsIPC.BossMod.Presets_Delete(name);
		}
		AddPreset(name, preset);
	}

	public static void SetPreset(string name, string preset)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings && ECommonsIPC.BossMod.Presets_GetActive() != name)
		{
			Svc.Log.Debug("BossMod Setting Preset: " + name, Array.Empty<object>());
			AddPreset(name, preset);
			ECommonsIPC.BossMod.Presets_SetActive(name);
		}
	}

	public static void DisablePresets()
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings && ECommonsIPC.BossMod.Presets_GetActive() != null)
		{
			Svc.Log.Debug("BossMod Disabling Presets", Array.Empty<object>());
			ECommonsIPC.BossMod.Presets_ClearActive();
		}
	}

	public static void SetBasicSettings(bool restore)
	{
		if (IsEnabled && AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			SetBossModConfig(new string[2] { "ActionTweaksConfig", "PreventMovingWhileCasting" }, "true", save: false);
			SetBossModConfig(new string[2] { "ActionTweaksConfig", "GTMode" }, "2", save: false);
			SetBossModConfig(new string[2] { "ActionTweaksConfig", "DashSafety" }, "true", save: false);
			SetBossModConfig(new string[2] { "ActionTweaksConfig", "DashSafetyExtra" }, "true", save: false);
			SetBossModConfig(new string[2] { "BossmoduleConfig", "AllowAutomaticActions" }, "true", save: false);
			SetBossModConfig(new string[2] { "BossmoduleConfig", "AllowAutomaticInteract" }, "true", save: true);
		}
		static string SaveKey(string[] cfg)
		{
			return string.Join(".", cfg);
		}
		void SetBossModConfig(string[] cfg, string value, bool save)
		{
			string key = SaveKey(cfg);
			if (restore)
			{
				if (RestoreValues.TryGetValue(key, out var value2))
				{
					Func<IReadOnlyList<string>, bool, List<string>> configuration = ECommonsIPC.BossMod.Configuration;
					string[] array = cfg;
					int num = 0;
					string[] array2 = new string[1 + array.Length];
					ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array);
					readOnlySpan.CopyTo(new Span<string>(array2).Slice(num, readOnlySpan.Length));
					num += readOnlySpan.Length;
					array2[num] = value2;
					configuration(new <>z__ReadOnlyArray<string>(array2), save);
					RestoreValues.Remove(key);
				}
			}
			else if (!RestoreValues.ContainsKey(key))
			{
				RestoreValues[key] = ECommonsIPC.BossMod.Configuration(cfg, arg2: false)?.FirstOrDefault();
				Func<IReadOnlyList<string>, bool, List<string>> configuration2 = ECommonsIPC.BossMod.Configuration;
				string[] array2 = cfg;
				int num = 0;
				string[] array = new string[1 + array2.Length];
				ReadOnlySpan<string> readOnlySpan = new ReadOnlySpan<string>(array2);
				readOnlySpan.CopyTo(new Span<string>(array).Slice(num, readOnlySpan.Length));
				num += readOnlySpan.Length;
				array[num] = value;
				configuration2(new <>z__ReadOnlyArray<string>(array), save);
			}
		}
	}

	public static void SetRange(float range)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			Svc.Log.Debug($"BossMod Setting Range to: {range}", Array.Empty<object>());
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty", "BossMod.Autorotation.MiscAI.StayCloseToTarget", "range", MathF.Round(range, 1).ToString(CultureInfo.InvariantCulture));
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty Passive", "BossMod.Autorotation.MiscAI.StayCloseToTarget", "range", MathF.Round(range, 1).ToString(CultureInfo.InvariantCulture));
		}
	}

	public static void SetMovement(bool on)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			Svc.Log.Debug($"BossMod Setting Movement: {on}", Array.Empty<object>());
			string value = (on ? DestinationStrategy.Pathfind : DestinationStrategy.None).ToString();
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty", "BossMod.Autorotation.MiscAI.NormalMovement", "Destination", value);
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty Passive", "BossMod.Autorotation.MiscAI.NormalMovement", "Destination", value);
		}
	}

	public static void SetPositional(Enums.Positional positional)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			Svc.Log.Debug($"BossMod Setting Positional: {positional}", Array.Empty<object>());
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty Passive", "BossMod.Autorotation.MiscAI.GoToPositional", "Positional", positional.ToString());
		}
	}

	public static void StayCloseToTank(bool close)
	{
		if (AutoDuty.Configuration.DutyConfig.AutoManageBossModAISettings)
		{
			string value = (close ? "Tank" : "None");
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty", "BossMod.Autorotation.MiscAI.StayCloseToPartyRole", "Role", value);
			ECommonsIPC.BossMod.Presets_AddTransientStrategy("AutoDuty Passive", "BossMod.Autorotation.MiscAI.StayCloseToPartyRole", "Role", value);
		}
	}
}
