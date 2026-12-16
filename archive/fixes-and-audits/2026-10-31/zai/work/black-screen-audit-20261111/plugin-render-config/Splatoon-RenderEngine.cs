using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using ECommons;
using ECommons.ImGuiMethods;
using ECommons.LanguageHelpers;
using ECommons.Logging;
using Splatoon.Serializables;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.RenderEngines;

public abstract class RenderEngine : IDisposable
{
	private List<DisplayObject> TempObjects;

	internal Exception LoadError { get; set; }

	internal abstract RenderEngineKind RenderEngineKind { get; }

	internal List<DisplayObject> DisplayObjects { get; private set; } = new List<DisplayObject>();

	internal virtual bool CanBeDisabled { get; } = true;

	internal bool Enabled => Splatoon.P.Config.EnabledRenderers.Contains(RenderEngineKind);

	internal abstract void AddLine(float ax, float ay, float az, float bx, float by, float bz, float thickness, uint color, LineEnd startStyle = LineEnd.None, LineEnd endStyle = LineEnd.None);

	/// <summary>
	///
	/// </summary>
	/// <param name="e"></param>
	/// <param name="i"></param>
	/// <param name="forceEnable"></param>
	/// <returns>Whether anything was drawn</returns>
	internal abstract bool ProcessElement(Element e, Layout i = null, bool forceEnable = false);

	internal abstract void AddPointerLine(Vector3 start, Vector3 end, PointerLineStyle style);

	internal void AddCapturedObject(Layout l, Element e, Vector3 pos)
	{
		Splatoon.CapturedPositions.GetOrCreate(l.GetName()).GetOrCreate(e.GetName(l)).Add(pos);
	}

	internal void StoreDisplayObjects()
	{
		TempObjects = DisplayObjects;
		DisplayObjects = new List<DisplayObject>();
	}

	internal void RestoreDisplayObjects()
	{
		DisplayObjects = TempObjects;
		TempObjects = null;
	}

	internal void DrawSettings()
	{
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d9: Unknown result type (might be due to invalid IL or missing references)
		ImGui.PushID(ImU8String.op_Implicit(RenderEngineKind.ToString()));
		if (CanBeDisabled)
		{
			if (ImGuiEx.CollectionCheckbox("Enable", RenderEngineKind, Splatoon.P.Config.EnabledRenderers) && !Splatoon.P.Config.EnabledRenderers.Contains(RenderEngineKind) && Splatoon.P.Config.RenderEngineKind == RenderEngineKind)
			{
				DuoLog.Warning("Because you have disabled active render engine, active render engine was set to ImGui Legacy.");
				Splatoon.P.Config.RenderEngineKind = RenderEngineKind.ImGui_Legacy;
			}
		}
		else
		{
			bool flag = true;
			ImGui.BeginDisabled();
			ImGui.Checkbox(ImU8String.op_Implicit("Enable"), ref flag);
			ImGui.EndDisabled();
			ImGuiEx.HelpMarker("This render engine can not be disabled.");
		}
		ImGui.SameLine();
		if (ImGui.RadioButton(ImU8String.op_Implicit("Default"), Splatoon.P.Config.RenderEngineKind == RenderEngineKind))
		{
			Splatoon.P.Config.RenderEngineKind = RenderEngineKind;
		}
		ImGuiEx.HelpMarker("All drawings, unless overriden per element, will be drawn using this render engine.");
		if (LoadError == null)
		{
			ImGuiEx.Text(EColor.GreenBright, "Render engine loaded successfully.".Loc());
			if (!Enabled)
			{
				ImGuiEx.TextWrapped(EColor.OrangeBright, "You have disabled this render engine. However, until you restart Splatoon or game, it will remain loaded but inactive.");
			}
		}
		else
		{
			ImGui.NewLine();
			if (LoadError is RenderEngineDisabledException)
			{
				ImGuiEx.HelpMarker(LoadError.ToString(), EColor.OrangeBright, FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61553));
				ImGui.SameLine();
				ImGuiEx.TextWrapped(EColor.OrangeBright, "Render engine was disabled by user.".Loc());
				ImGuiEx.TextWrapped(EColor.OrangeBright, "In order to use this render engine again, you must enable it and restart Splatoon or game.".Loc());
			}
			else
			{
				ImGuiEx.HelpMarker(LoadError.ToString(), EColor.RedBright, FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61553));
				ImGui.SameLine();
				ImGuiEx.TextWrapped(EColor.RedBright, "An error occurred during loading this render engine.".Loc());
				ImGuiEx.TextWrapped(EColor.RedBright, "Any draw calls directed to this render engine will be redirected to either default render engine or ImGui Legacy engine.".Loc());
			}
		}
		ImGui.PopID();
	}

	public abstract void Dispose();
}
