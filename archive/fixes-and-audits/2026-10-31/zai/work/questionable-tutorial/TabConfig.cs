using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using ECommons.DalamudServices;
using ECommons.ImGuiMethods;
using ECommons.SplatoonAPI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using NightmareUI.PrimaryUI;
using TextAdvance.Services;

namespace TextAdvance.Gui;

internal static class TabConfig
{
	public static string Filter = "";

	internal static void Draw()
	{
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		if (TextAdvance.P.BlockList.Count > 0)
		{
			ImGuiEx.TextWrapped(EColor.RedBright, "TextAdvance is stopped by these plugins: " + string.Join(",", TextAdvance.P.BlockList));
			if (ImGui.SmallButton(ImU8String.op_Implicit("Remove all locks")))
			{
				TextAdvance.P.BlockList.Clear();
			}
		}
		if (ServiceManager.IPCProvider.IsInExternalControl())
		{
			ImGuiEx.TextWrapped(EColor.RedBright, "TextAdvance is externally controlled by " + ServiceManager.IPCProvider.Requester + ". All your settings are being ignored.");
			if (ImGui.SmallButton(ImU8String.op_Implicit("Cancel external control")))
			{
				ServiceManager.IPCProvider.Requester = null;
				ServiceManager.IPCProvider.ExternalConfig = null;
			}
		}
		new NuiBuilder().Section("Plugin operation").Widget(() =>
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_001f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Unknown result type (might be due to invalid IL or missing references)
			//IL_0046: Unknown result type (might be due to invalid IL or missing references)
			//IL_0057: Unknown result type (might be due to invalid IL or missing references)
			//IL_0072: Unknown result type (might be due to invalid IL or missing references)
			//IL_008c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00dc: Unknown result type (might be due to invalid IL or missing references)
			//IL_00f7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00fd: Unknown result type (might be due to invalid IL or missing references)
			ImGui.Checkbox(ImU8String.op_Implicit("Enable plugin (non-persistent)"), ref TextAdvance.P.Enabled);
			ImU8String val = new ImU8String(35, 0);
			val.AppendLiteral("Don't auto-disable plugin on logout");
			ImGui.Checkbox(val, ref TextAdvance.C.DontAutoDisable);
			ImU8String val2 = new ImU8String(51, 0);
			val2.AppendLiteral("Enable quest target indicators (global, persistent)");
			ImGui.Checkbox(val2, ref TextAdvance.C.QTIEnabled);
			ImGui.Indent();
			ImGui.Checkbox(ImU8String.op_Implicit("Enable indicators when plugin is disabled"), ref TextAdvance.C.QTAEnabledWhenTADisable);
			ImGui.Checkbox(ImU8String.op_Implicit("Enable finder when plugin is disabled"), ref TextAdvance.C.QTAFinderEnabledWhenTADisable);
			if (TextAdvance.C.QTIEnabled && !Splatoon.IsConnected())
			{
				ImGuiEx.TextWrapped(EColor.PurpleBright, "You need to have Splatoon plugin installed and enabled for quest target indicators to work");
			}
			ImGui.Unindent();
			ImGui.SetNextItemWidth(150f);
			ImGui.SliderFloat(ImU8String.op_Implicit("Auto-interact max radius"), ref TextAdvance.C.AutoInteractMaxRadius, 3f, 10f, default(ImU8String), (ImGuiSliderFlags)0);
			ImGuiEx.HelpMarker("Lowering this radius may cause issues", ImGuiColors.DalamudOrange, FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61553));
		}).Section("Keybinds")
			.Widget(() =>
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_0035: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Text(ImU8String.op_Implicit("Button to hold to temporarily disable plugin when active:"));
				ImGui.SetNextItemWidth(200f);
				ImGuiEx.EnumCombo("##HoldDisable", ref TextAdvance.C.TempDisableButton);
				ImGui.Text(ImU8String.op_Implicit("Button to hold to temporarily enable plugin when inactive:"));
				ImGui.SetNextItemWidth(200f);
				ImGuiEx.EnumCombo("##HoldEnable", ref TextAdvance.C.TempEnableButton);
			})
			.Section("Functions")
			.Widget(() =>
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0057: Unknown result type (might be due to invalid IL or missing references)
				//IL_0080: Unknown result type (might be due to invalid IL or missing references)
				//IL_00a9: Unknown result type (might be due to invalid IL or missing references)
				//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
				//IL_00fb: Unknown result type (might be due to invalid IL or missing references)
				//IL_0124: Unknown result type (might be due to invalid IL or missing references)
				//IL_014d: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic quest accept (QA)"), ref TextAdvance.C.MainConfig.EnableQuestAccept);
				ImGuiComponents.HelpMarker("Automatically accepts new quests when talking to quest initiating NPC");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic quest complete (QC)"), ref TextAdvance.C.MainConfig.EnableQuestComplete);
				ImGuiComponents.HelpMarker("Automatically completes quests when talking to NPC that completes quest");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic reward pick (RP)"), ref TextAdvance.C.MainConfig.EnableRewardPick);
				ImGuiComponents.HelpMarker("Automatically picks quest completion reward based on simple rules that are configured below");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic talk skip (TS)"), ref TextAdvance.C.MainConfig.EnableTalkSkip);
				ImGuiComponents.HelpMarker("Automatically advances most of the subtitles. Some subtitles may only be advanced manually still.");
				ImGui.Checkbox(ImU8String.op_Implicit("Auto-confirm request handins (RH)"), ref TextAdvance.C.MainConfig.EnableRequestHandin);
				ImGuiComponents.HelpMarker("Automatically confirms most of item requests once filled. Some requests may not be automatically confirmed.");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic request fill (RF)"), ref TextAdvance.C.MainConfig.EnableRequestFill);
				ImGuiComponents.HelpMarker("Automatically fills item request window. Some requests may not be automatically filled.");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic ESC press during cutscene (CS)"), ref TextAdvance.C.MainConfig.EnableCutsceneEsc);
				ImGuiComponents.HelpMarker("Automatically presses ESC key during cutscene when cutscene is skippable. Does not skips normally unskippable cutscenes.");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic cutscene skip confirmation (CC)"), ref TextAdvance.C.MainConfig.EnableCutsceneSkipConfirm);
				ImGuiComponents.HelpMarker("Automatically confirms cutscene skips upon pressing ESC.");
				ImGui.Checkbox(ImU8String.op_Implicit("Automatic interaction with quest-related object (IN)"), ref TextAdvance.C.MainConfig.EnableAutoInteract);
				ImGuiComponents.HelpMarker("Automatically interacts with nearby quest-related NPCs and objects.");
			})
			.Section("Overlay")
			.Widget(() =>
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_0035: Unknown result type (might be due to invalid IL or missing references)
				//IL_0055: Unknown result type (might be due to invalid IL or missing references)
				//IL_005b: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Checkbox(ImU8String.op_Implicit("Enable overlay when plugin is enabled"), ref TextAdvance.C.EnableOverlay);
				if (TextAdvance.C.EnableOverlay)
				{
					ImGui.SetNextItemWidth(100f);
					ImGui.DragFloat2(ImU8String.op_Implicit("Overlay offset"), ref TextAdvance.C.OverlayOffset, 1f, 0f, 0f, default(ImU8String), (ImGuiSliderFlags)0);
				}
			})
			.Section("Notifications")
			.Widget(() =>
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_0016: Unknown result type (might be due to invalid IL or missing references)
				//IL_002c: Unknown result type (might be due to invalid IL or missing references)
				//IL_003d: Unknown result type (might be due to invalid IL or missing references)
				//IL_0053: Unknown result type (might be due to invalid IL or missing references)
				//IL_0064: Unknown result type (might be due to invalid IL or missing references)
				ImU8String val = new ImU8String(47, 0);
				val.AppendLiteral("Disable manual plugin state change notification");
				ImGui.Checkbox(val, ref TextAdvance.C.NotifyDisableManualState);
				ImU8String val2 = new ImU8String(63, 0);
				val2.AppendLiteral("Disable notification upon login if character has auto-enable on");
				ImGui.Checkbox(val2, ref TextAdvance.C.NotifyDisableOnLogin);
				ImU8String val3 = new ImU8String(37, 0);
				val3.AppendLiteral("Disable reward pick chat notification");
				ImGui.Checkbox(val3, ref TextAdvance.C.PickRewardSilent);
			})
			.Section("Reward picking order")
			.Widget(() =>
			{
				ImGuiEx.TextWrapped("Please note: precision is not guaranteed. ");
				ImGuiEx.EnumOrderer("", TextAdvance.C.PickRewardOrder);
			})
			.Section("Navigation")
			.Widget(() =>
			{
				//IL_0005: Unknown result type (might be due to invalid IL or missing references)
				//IL_0035: Unknown result type (might be due to invalid IL or missing references)
				//IL_0046: Unknown result type (might be due to invalid IL or missing references)
				//IL_00a5: Unknown result type (might be due to invalid IL or missing references)
				//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
				//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
				//IL_027c: Unknown result type (might be due to invalid IL or missing references)
				//IL_0296: Unknown result type (might be due to invalid IL or missing references)
				//IL_02a7: Unknown result type (might be due to invalid IL or missing references)
				//IL_02be: Unknown result type (might be due to invalid IL or missing references)
				//IL_00cc: Unknown result type (might be due to invalid IL or missing references)
				//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
				//IL_00e3: Unknown result type (might be due to invalid IL or missing references)
				//IL_00fc: Unknown result type (might be due to invalid IL or missing references)
				//IL_0130: Unknown result type (might be due to invalid IL or missing references)
				//IL_0174: Unknown result type (might be due to invalid IL or missing references)
				//IL_0179: Unknown result type (might be due to invalid IL or missing references)
				//IL_0182: Unknown result type (might be due to invalid IL or missing references)
				//IL_0187: Unknown result type (might be due to invalid IL or missing references)
				//IL_018b: Unknown result type (might be due to invalid IL or missing references)
				//IL_0190: Unknown result type (might be due to invalid IL or missing references)
				//IL_01f2: Unknown result type (might be due to invalid IL or missing references)
				//IL_01f7: Unknown result type (might be due to invalid IL or missing references)
				//IL_021c: Unknown result type (might be due to invalid IL or missing references)
				ImGui.Checkbox(ImU8String.op_Implicit("Enabled##autointeract"), ref TextAdvance.C.Navmesh);
				ImGuiEx.PluginAvailabilityIndicator(new <>z__ReadOnlySingleElementList<ImGuiEx.RequiredPluginInfo>(new ImGuiEx.RequiredPluginInfo("vnavmesh")));
				ImU8String val = new ImU8String(26, 0);
				val.AppendLiteral("Auto-interact upon arrival");
				ImGui.Checkbox(val, ref TextAdvance.C.NavmeshAutoInteract);
				ImGui.SetNextItemWidth(200f);
				string text = ((TextAdvance.C.Mount == -1) ? "Use no mount" : ((TextAdvance.C.Mount == 0) ? "Mount roulette" : (Utils.GetMountName(TextAdvance.C.Mount) ?? "")));
				ImU8String val2 = new ImU8String(7, 0);
				val2.AppendLiteral("##mount");
				if (ImGui.BeginCombo(val2, ImU8String.op_Implicit(text), (ImGuiComboFlags)0))
				{
					ImU8String val3 = new ImU8String(6, 0);
					val3.AppendLiteral("##fltr");
					ImGui.InputTextWithHint(val3, ImU8String.op_Implicit("Search"), ref Filter, 50, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
					if (ImGui.Selectable(ImU8String.op_Implicit("Use no mount"), TextAdvance.C.Mount == -1, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						TextAdvance.C.Mount = -1;
					}
					if (ImGui.Selectable(ImU8String.op_Implicit("Mount roulette"), TextAdvance.C.Mount == 0, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						TextAdvance.C.Mount = 0;
					}
					Enumerator<Mount> enumerator = Svc.Data.GetExcelSheet<Mount>((Nullable)null, (string)null).GetEnumerator();
					try
					{
						while (enumerator.MoveNext())
						{
							Mount current = enumerator.Current;
							ReadOnlySeString singular = current.Singular;
							string text2 = singular.ExtractText();
							if (!(text2 == "") && (!(Filter != "") || text2.Contains(Filter, StringComparison.OrdinalIgnoreCase)))
							{
								if (TextAdvance.C.Mount == current.RowId && ImGui.IsWindowAppearing())
								{
									ImGui.SetScrollHereY();
								}
								ImU8String val4 = new ImU8String(2, 2);
								val4.AppendFormatted<string>(text2);
								val4.AppendLiteral("##");
								val4.AppendFormatted<uint>(current.RowId);
								if (ImGui.Selectable(val4, TextAdvance.C.Mount == current.RowId, (ImGuiSelectableFlags)0, default(Vector2)))
								{
									TextAdvance.C.Mount = (int)current.RowId;
								}
							}
						}
					}
					finally
					{
						((IDisposable)enumerator/*cast due to constrained. prefix*/).Dispose();
					}
					ImGui.EndCombo();
				}
				ImGui.Checkbox(ImU8String.op_Implicit("Use sprint and peloton if possible"), ref TextAdvance.C.UseSprintPeloton);
				ImU8String val5 = new ImU8String(33, 0);
				val5.AppendLiteral("Print navigation status into chat");
				ImGui.Checkbox(val5, ref TextAdvance.C.NavStatusChat);
				ImGui.Checkbox(ImU8String.op_Implicit("(very experimental) Allow flight"), ref TextAdvance.C.EnableFlight);
			})
			.Draw();
	}
}
