using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Windowing;
using ECommons.Funding;
using ECommons.ImGuiMethods;
using ECommons.Logging;
using ECommons.SimpleGui;

namespace TextAdvance.Gui;

public class ConfigGui : ConfigWindow
{
	private Overlay Overlay = new Overlay();

	private WaitOverlay WaitOverlay = new WaitOverlay();

	private ProgressOverlay ProgressOverlay = new ProgressOverlay();

	private ConfigGui()
	{
		EzConfigGui.Init(this);
		EzConfigGui.WindowSystem.AddWindow((IWindow)(object)Overlay);
		EzConfigGui.WindowSystem.AddWindow((IWindow)(object)WaitOverlay);
		EzConfigGui.WindowSystem.AddWindow((IWindow)(object)ProgressOverlay);
	}

	public override void Draw()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.BeginChild(ImU8String.op_Implicit("Child"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y - ImGui.GetFrameHeightWithSpacing()), false, (ImGuiWindowFlags)0))
		{
			PatreonBanner.DrawRight();
			string text = PatreonBanner.Text;
			(string, Action, Vector4?, bool)[] array = new (string, Action, Vector4?, bool)[6]
			{
				("General config", TabConfig.Draw, null, true),
				("Target indicators", TabSplatoon.Draw, null, true),
				("Auto-enable", TabChars.Draw, null, true),
				("Per area config", TabTerritory.Draw, null, true),
				default,
				default
			};
			(string, Action, Vector4, bool) tuple = InternalLog.ImGuiTab();
			array[4] = (tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4);
			array[5] = ("Debug", TabDebug.Draw, ImGuiColors.DalamudGrey3, true);
			ImGuiEx.EzTabBar("TextAdvanceTab", text, array);
		}
		ImGui.EndChild();
	}

	public override void PreDraw()
	{
		((Window)this).PreDraw();
	}
}
