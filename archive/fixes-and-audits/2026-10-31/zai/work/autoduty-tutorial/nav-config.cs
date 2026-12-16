using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Newtonsoft.Json.Linq;

namespace Navmesh;

public class Config
{
	private const int _version = 1;

	public bool AutoLoadNavmesh = true;

	public bool EnableDTR = true;

	public bool ShowQueryStatusInDTR = true;

	public bool AlignCameraToMovement;

	public float AlignCameraHeight = -15f;

	public bool ShowWaypoints;

	public bool ForceShowGameCollision;

	public bool CancelMoveOnUserInput;

	public bool StopOnStuck;

	public float StuckTolerance = 0.05f;

	public int StuckTimeoutMs = 500;

	public bool RetryOnStuck = true;

	public float RandomnessMultiplier = 1f;

	public int BuildMaxCores = 1;

	private static readonly int realMaxCores = Environment.ProcessorCount;

	public event Action? Modified;

	public void NotifyModified()
	{
		Modified?.Invoke();
	}

	public void Draw()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0092: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0161: Unknown result type (might be due to invalid IL or missing references)
		//IL_0167: Unknown result type (might be due to invalid IL or missing references)
		//IL_0258: Unknown result type (might be due to invalid IL or missing references)
		//IL_0272: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_021b: Unknown result type (might be due to invalid IL or missing references)
		//IL_020c: Unknown result type (might be due to invalid IL or missing references)
		//IL_023f: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.Checkbox(ImU8String.op_Implicit("Automatically load/build navigation data when changing zones"), ref AutoLoadNavmesh))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Enable DTR bar"), ref EnableDTR))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Show detailed query status in DTR"), ref ShowQueryStatusInDTR))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Align camera to movement direction"), ref AlignCameraToMovement))
		{
			NotifyModified();
		}
		DisabledDisposable val = ImRaii.Disabled(!AlignCameraToMovement);
		try
		{
			ImGui.SetNextItemWidth(200f);
			if (ImGui.SliderFloat(ImU8String.op_Implicit("Camera height (degrees)"), ref AlignCameraHeight, -75f, 75f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				NotifyModified();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Show active waypoints"), ref ShowWaypoints))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Always visualize game collision"), ref ForceShowGameCollision))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Cancel current path on player movement input"), ref CancelMoveOnUserInput))
		{
			NotifyModified();
		}
		if (ImGui.Checkbox(ImU8String.op_Implicit("Stop pathing when stuck"), ref StopOnStuck))
		{
			NotifyModified();
		}
		ImGui.SetNextItemWidth(200f);
		if (ImGui.SliderInt(ImU8String.op_Implicit("Max cores used during mesh build"), ref BuildMaxCores, -8, realMaxCores, default(ImU8String), (ImGuiSliderFlags)0))
		{
			NotifyModified();
		}
		ImGuiComponents.HelpMarker("0 = use all available; positive number = use that many cores; negative number = leave that many cores idle");
		if (StopOnStuck)
		{
			if (ImGui.SliderFloat(ImU8String.op_Implicit("Stuck tolerance (yalms/second)"), ref StuckTolerance, 0.5f, 3f, default(ImU8String), (ImGuiSliderFlags)0))
			{
				NotifyModified();
			}
			if (ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit("The minimum distance the object must move each frame to avoid being considered stuck."));
			}
			if (ImGui.SliderInt(ImU8String.op_Implicit("Stuck timeout (ms)"), ref StuckTimeoutMs, 100, 10000, default(ImU8String), (ImGuiSliderFlags)0))
			{
				NotifyModified();
			}
			if (ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit("How long you can remain under the stuck threshold before stopping."));
			}
			if (ImGui.Checkbox(ImU8String.op_Implicit("Retry pathing after stop"), ref RetryOnStuck))
			{
				NotifyModified();
			}
			if (ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit("If enabled, the agent will attempt to re-path after being considered stuck."));
			}
		}
		ImGui.SetNextItemWidth(200f);
		if (ImGui.SliderFloat(ImU8String.op_Implicit("Randomness Multiplier"), ref RandomnessMultiplier, 0f, 1f, ImU8String.op_Implicit("%.2f"), (ImGuiSliderFlags)0))
		{
			NotifyModified();
		}
	}

	public void Save(FileInfo file)
	{
		try
		{
			JObject jObject = new JObject
			{
				{ "Version", 1 },
				{
					"Payload",
					JObject.FromObject(this)
				}
			};
			File.WriteAllText(file.FullName, jObject.ToString());
		}
		catch (Exception value)
		{
			Service.Log.Error($"Failed to save config to {file.FullName}: {value}", Array.Empty<object>());
		}
	}

	public void Load(FileInfo file)
	{
		try
		{
			JObject jObject = JObject.Parse(File.ReadAllText(file.FullName));
			int valueOrDefault = ((int?)jObject["Version"]).GetValueOrDefault();
			if (!(jObject["Payload"] is JObject payload))
			{
				return;
			}
			JObject jObject2 = ConvertConfig(payload, valueOrDefault);
			Type type = GetType();
			foreach (var (name, jToken2) in jObject2)
			{
				FieldInfo field = type.GetField(name);
				if (field != null)
				{
					object obj = jToken2?.ToObject(field.FieldType);
					if (obj != null)
					{
						field.SetValue(this, obj);
					}
				}
			}
		}
		catch (Exception value)
		{
			Service.Log.Error($"Failed to load config from {file.FullName}: {value}", Array.Empty<object>());
		}
	}

	private static JObject ConvertConfig(JObject payload, int version)
	{
		return payload;
	}
}
