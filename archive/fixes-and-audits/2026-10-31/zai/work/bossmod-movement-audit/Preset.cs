using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Dalamud.Bindings.ImGui;

namespace BossMod.Autorotation;

[JsonConverter(typeof(JsonPresetConverter))]
public sealed record Preset(string Name)
{
	[Flags]
	public enum Modifier
	{
		None = 0,
		Shift = 1,
		Ctrl = 2,
		Alt = 4
	}

	public record struct ModuleSetting(Modifier Mod, int Track, StrategyValue Value)
	{
		public Modifier Mod = Mod;

		public StrategyValue Value = Value;

		[CompilerGenerated]
		public readonly void Deconstruct(out Modifier Mod, out int Track, out StrategyValue Value)
		{
			Mod = this.Mod;
			Track = this.Track;
			Value = this.Value;
		}
	}

	public record ModuleSettings(Type Type, RotationModuleDefinition Definition, Func<RotationModuleManager, Actor, RotationModule> Builder) : IRotationModuleData
	{
		public readonly List<ModuleSetting> SerializedSettings = new List<ModuleSetting>();

		public readonly List<ModuleSetting> TransientSettings = new List<ModuleSetting>();
	}

	public bool HiddenByDefault;

	public string Name = Name;

	public List<ModuleSettings> Modules = new List<ModuleSettings>();

	public Preset MakeClone(bool includeTransient)
	{
		Preset preset = new Preset(Name);
		foreach (ModuleSettings module in Modules)
		{
			ModuleSettings moduleSettings = new ModuleSettings(module.Type, module.Definition, module.Builder);
			moduleSettings.SerializedSettings.AddRange(module.SerializedSettings);
			if (includeTransient)
			{
				moduleSettings.TransientSettings.AddRange(module.TransientSettings);
			}
			preset.Modules.Add(moduleSettings);
		}
		return preset;
	}

	public int AddModule(Type t, RotationModuleDefinition def, Func<RotationModuleManager, Actor, RotationModule> builder)
	{
		int num = Modules.Count;
		while (num > 0 && Modules[num - 1].Definition.Order > def.Order)
		{
			num--;
		}
		Modules.Insert(num, new ModuleSettings(t, def, builder));
		return num;
	}

	public StrategyValues ActiveStrategyOverrides(int moduleIndex, Modifier mods)
	{
		ModuleSettings moduleSettings = Modules[moduleIndex];
		StrategyValues result = new StrategyValues(moduleSettings.Definition.Configs);
		Span<ModuleSetting> span = moduleSettings.SerializedSettings.AsSpan();
		for (int i = 0; i < span.Length; i++)
		{
			ref ModuleSetting reference = ref span[i];
			if ((reference.Mod & mods) == reference.Mod)
			{
				result.Values[reference.Track] = reference.Value;
			}
		}
		Span<ModuleSetting> span2 = moduleSettings.TransientSettings.AsSpan();
		for (int i = 0; i < span2.Length; i++)
		{
			ref ModuleSetting reference2 = ref span2[i];
			if ((reference2.Mod & mods) == reference2.Mod)
			{
				result.Values[reference2.Track] = reference2.Value;
			}
		}
		return result;
	}

	public StrategyValues ActiveStrategyOverrides(int moduleIndex)
	{
		return ActiveStrategyOverrides(moduleIndex, CurrentModifiers());
	}

	public static Modifier CurrentModifiers()
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		Modifier modifier = Modifier.None;
		ImGuiIOPtr iO = ImGui.GetIO();
		if (iO.KeyShift)
		{
			modifier |= Modifier.Shift;
		}
		iO = ImGui.GetIO();
		if (iO.KeyCtrl)
		{
			modifier |= Modifier.Ctrl;
		}
		iO = ImGui.GetIO();
		if (iO.KeyAlt)
		{
			modifier |= Modifier.Alt;
		}
		return modifier;
	}

	public bool ShallowCompare(Preset other)
	{
		if (Name != other.Name)
		{
			return false;
		}
		if (Modules.Count != other.Modules.Count)
		{
			return false;
		}
		for (int i = 0; i < Modules.Count; i++)
		{
			ModuleSettings moduleSettings = Modules[i];
			ModuleSettings moduleSettings2 = other.Modules[i];
			if (moduleSettings.Type != moduleSettings2.Type)
			{
				return false;
			}
			if (!((ReadOnlySpan<ModuleSetting>)moduleSettings.SerializedSettings.AsSpan()).SequenceEqual((ReadOnlySpan<ModuleSetting>)moduleSettings2.SerializedSettings.AsSpan()))
			{
				return false;
			}
			if (!((ReadOnlySpan<ModuleSetting>)moduleSettings.TransientSettings.AsSpan()).SequenceEqual((ReadOnlySpan<ModuleSetting>)moduleSettings2.TransientSettings.AsSpan()))
			{
				return false;
			}
		}
		return true;
	}

	public static bool ShallowCompare(List<Preset> a, List<Preset> b)
	{
		if (a.Count != b.Count)
		{
			return false;
		}
		for (int i = 0; i < a.Count; i++)
		{
			if (!a[i].ShallowCompare(b[i]))
			{
				return false;
			}
		}
		return true;
	}

	[CompilerGenerated]
	public void Deconstruct(out string Name)
	{
		Name = this.Name;
	}
}
