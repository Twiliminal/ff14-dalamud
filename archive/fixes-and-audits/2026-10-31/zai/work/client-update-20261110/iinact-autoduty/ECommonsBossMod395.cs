using System;
using System.Collections.Generic;
using ECommons.EzIpcManager;

namespace ECommons.IPC.Subscribers.BossMod;

public sealed class BossModIPC : IPCBase
{
	public static class Delegates
	{
		public delegate bool AddTransientStrategyDelegate(string presetName, string moduleTypeName, string trackName, string value);
	}

	public override string InternalName { get; } = "BossMod";

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public Func<IReadOnlyList<string>, bool, List<string>> Configuration { get; private set; }

	[EzIPC("Configuration.LastModified", true, null, SafeWrapper.Inherit)]
	public Func<DateTime> Configuration_LastModified { get; private set; }

	[EzIPC("Configuration.DisableModule", true, null, SafeWrapper.Inherit)]
	public Func<string, bool, bool> DisableModule { get; private set; }

	[EzIPC(null, true, null, SafeWrapper.Inherit)]
	public Func<uint, bool> HasModuleByDataId { get; private set; }

	[EzIPC("Presets.Get", true, null, SafeWrapper.Inherit)]
	public Func<string, string?> Presets_Get { get; private set; }

	[EzIPC("Presets.Create", true, null, SafeWrapper.Inherit)]
	public Func<string, bool, bool> Presets_Create { get; private set; }

	[EzIPC("Presets.Delete", true, null, SafeWrapper.Inherit)]
	public Func<string, bool> Presets_Delete { get; private set; }

	[EzIPC("Presets.Activate", true, null, SafeWrapper.Inherit)]
	public Func<string, bool> Presets_Activate { get; private set; }

	[EzIPC("Presets.Deactivate", true, null, SafeWrapper.Inherit)]
	public Func<string, bool> Presets_Deactivate { get; private set; }

	[EzIPC("Presets.GetActive", true, null, SafeWrapper.Inherit)]
	public Func<string> Presets_GetActive { get; private set; }

	[EzIPC("Presets.GetActiveList", true, null, SafeWrapper.Inherit)]
	public Func<List<string>> Presets_GetActiveList { get; private set; }

	[EzIPC("Presets.SetActive", true, null, SafeWrapper.Inherit)]
	public Func<string, bool> Presets_SetActive { get; private set; }

	[EzIPC("Presets.SetActiveList", true, null, SafeWrapper.Inherit)]
	public Func<List<string>, bool> Presets_SetActiveList { get; private set; }

	[EzIPC("Presets.ClearActive", true, null, SafeWrapper.Inherit)]
	public Func<bool> Presets_ClearActive { get; private set; }

	[EzIPC("Presets.GetForceDisabled", true, null, SafeWrapper.Inherit)]
	public Func<bool> Presets_GetForceDisabled { get; private set; }

	[EzIPC("Presets.SetForceDisabled", true, null, SafeWrapper.Inherit)]
	public Func<bool> Presets_SetForceDisabled { get; private set; }

	[EzIPC("Presets.AddTransientStrategy", true, null, SafeWrapper.Inherit)]
	public Delegates.AddTransientStrategyDelegate Presets_AddTransientStrategy { get; private set; }

	public BossModIPC()
	{
	}

	public BossModIPC(SafeWrapper wrapper)
		: base(wrapper)
	{
	}
}
