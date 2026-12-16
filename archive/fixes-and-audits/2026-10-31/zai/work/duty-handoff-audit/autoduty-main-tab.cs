using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AutoDuty.Configurations;
using AutoDuty.Data;
using AutoDuty.External;
using AutoDuty.Helpers;
using AutoDuty.IPC;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using ECommons.ImGuiMethods;
using ECommons.PartyFunctions;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace AutoDuty.Windows;

internal static class MainTab
{
	internal static ContentPathsManager.ContentPathContainer? DutySelected;

	internal static readonly (string Normal, string GameFont) Digits = (Normal: "0123456789", GameFont: "\ue060\ue061\ue062\ue063\ue064\ue065\ue066\ue067\ue068\ue069");

	private static int currentStepIndex = -1;

	private static readonly string pathsURL = "https://github.com/erdelf/AutoDuty/tree/master/AutoDuty/Paths";

	private static string searchText = string.Empty;

	public static string playlistName = string.Empty;

	private static readonly Vector4 CruciblePickedRow = new Vector4(0.25f, 0.55f, 0.95f, 0.18f);

	private static readonly Vector4 CrucibleFaded = new Vector4(1f, 1f, 1f, 0.45f);

	internal unsafe static void Draw()
	{
		//IL_07ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_0815: Unknown result type (might be due to invalid IL or missing references)
		//IL_0852: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_09a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_08b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0920: Unknown result type (might be due to invalid IL or missing references)
		//IL_0129: Unknown result type (might be due to invalid IL or missing references)
		//IL_0150: Unknown result type (might be due to invalid IL or missing references)
		//IL_0156: Unknown result type (might be due to invalid IL or missing references)
		//IL_0184: Unknown result type (might be due to invalid IL or missing references)
		//IL_018a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c5a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cc8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cf0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d2d: Unknown result type (might be due to invalid IL or missing references)
		//IL_1a99: Unknown result type (might be due to invalid IL or missing references)
		//IL_16e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_16e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_1732: Unknown result type (might be due to invalid IL or missing references)
		//IL_179b: Unknown result type (might be due to invalid IL or missing references)
		//IL_17af: Unknown result type (might be due to invalid IL or missing references)
		//IL_17b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_17b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_17bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d8f: Unknown result type (might be due to invalid IL or missing references)
		//IL_18b7: Unknown result type (might be due to invalid IL or missing references)
		//IL_18bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0272: Unknown result type (might be due to invalid IL or missing references)
		//IL_17ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_17f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_1831: Unknown result type (might be due to invalid IL or missing references)
		//IL_1873: Unknown result type (might be due to invalid IL or missing references)
		//IL_0318: Unknown result type (might be due to invalid IL or missing references)
		//IL_10ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_10a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e62: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_1155: Unknown result type (might be due to invalid IL or missing references)
		//IL_0371: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ecf: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_15f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_1973: Unknown result type (might be due to invalid IL or missing references)
		//IL_198f: Unknown result type (might be due to invalid IL or missing references)
		//IL_1994: Unknown result type (might be due to invalid IL or missing references)
		//IL_1964: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f1a: Unknown result type (might be due to invalid IL or missing references)
		//IL_21fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_2200: Unknown result type (might be due to invalid IL or missing references)
		//IL_222e: Unknown result type (might be due to invalid IL or missing references)
		//IL_14b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0f34: Unknown result type (might be due to invalid IL or missing references)
		//IL_22ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_22b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_22d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_22eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_06c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_2332: Unknown result type (might be due to invalid IL or missing references)
		//IL_2337: Unknown result type (might be due to invalid IL or missing references)
		//IL_235a: Unknown result type (might be due to invalid IL or missing references)
		//IL_070f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0fa6: Unknown result type (might be due to invalid IL or missing references)
		//IL_2398: Unknown result type (might be due to invalid IL or missing references)
		//IL_24cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_24d0: Unknown result type (might be due to invalid IL or missing references)
		//IL_24f3: Unknown result type (might be due to invalid IL or missing references)
		//IL_252a: Unknown result type (might be due to invalid IL or missing references)
		//IL_23b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_1a75: Unknown result type (might be due to invalid IL or missing references)
		//IL_0766: Unknown result type (might be due to invalid IL or missing references)
		//IL_101d: Unknown result type (might be due to invalid IL or missing references)
		//IL_263c: Unknown result type (might be due to invalid IL or missing references)
		//IL_2641: Unknown result type (might be due to invalid IL or missing references)
		//IL_2664: Unknown result type (might be due to invalid IL or missing references)
		//IL_2668: Unknown result type (might be due to invalid IL or missing references)
		//IL_266d: Unknown result type (might be due to invalid IL or missing references)
		//IL_26a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_12e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_12ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_206b: Unknown result type (might be due to invalid IL or missing references)
		//IL_2070: Unknown result type (might be due to invalid IL or missing references)
		//IL_20c0: Unknown result type (might be due to invalid IL or missing references)
		//IL_28c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_28ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_28ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_290d: Unknown result type (might be due to invalid IL or missing references)
		//IL_241a: Unknown result type (might be due to invalid IL or missing references)
		//IL_25ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_1377: Unknown result type (might be due to invalid IL or missing references)
		//IL_0678: Unknown result type (might be due to invalid IL or missing references)
		//IL_1499: Unknown result type (might be due to invalid IL or missing references)
		//IL_149f: Unknown result type (might be due to invalid IL or missing references)
		//IL_293d: Unknown result type (might be due to invalid IL or missing references)
		//IL_2acc: Unknown result type (might be due to invalid IL or missing references)
		//IL_2ad1: Unknown result type (might be due to invalid IL or missing references)
		//IL_2af4: Unknown result type (might be due to invalid IL or missing references)
		//IL_2b06: Unknown result type (might be due to invalid IL or missing references)
		//IL_2b0c: Unknown result type (might be due to invalid IL or missing references)
		//IL_280a: Unknown result type (might be due to invalid IL or missing references)
		//IL_280f: Unknown result type (might be due to invalid IL or missing references)
		//IL_2840: Unknown result type (might be due to invalid IL or missing references)
		MainWindow.CurrentTabName = "Main";
		Enums.DutyMode dutyModeEnum = AutoDuty.Configuration.Meta.DutyModeEnum;
		Enums.LevelingMode levelingModeEnum = AutoDuty.Plugin.LevelingModeEnum;
		ImU8String val7;
		DisabledDisposable val2;
		if (AutoDuty.InDungeon)
		{
			if (AutoDuty.Plugin.CurrentTerritoryContent == null || AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType != Svc.ClientState.TerritoryType)
			{
				AutoDuty.Plugin.LoadPath();
				return;
			}
			ImGui.AlignTextToFramePadding();
			float num = (VNavmesh_IPCSubscriber.IsEnabled ? VNavmesh_IPCSubscriber.Nav_BuildProgress : 0f);
			ImU8String val;
			if (num >= 0f)
			{
				ImGui.Text(ImU8String.op_Implicit(Loc.Get("MainTab.MeshLoading", AutoDuty.Plugin.CurrentTerritoryContent.Name)));
				ImGui.SameLine();
				Vector2 vector = new Vector2(200f, 0f);
				val = default;
				ImGui.ProgressBar(num, vector, val);
			}
			else
			{
				ImGui.Text(ImU8String.op_Implicit(Loc.Get("MainTab.MeshLoadedPath", AutoDuty.Plugin.CurrentTerritoryContent.Name, ContentPathsManager.DictionaryPaths.ContainsKey(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType) ? Loc.Get("MainTab.Loaded") : Loc.Get("MainTab.None"))));
			}
			ImGui.Separator();
			ImGui.Spacing();
			if (dutyModeEnum == Enums.DutyMode.Trust && AutoDuty.Plugin.CurrentTerritoryContent != null)
			{
				val = default;
				ImGui.Columns(3, val, true);
				val2 = ImRaii.Disabled();
				try
				{
					DrawTrustMembers(AutoDuty.Plugin.CurrentTerritoryContent);
				}
				finally
				{
					((IDisposable)val2)?.Dispose();
				}
				val = default;
				ImGui.Columns(1, val, true);
				ImGui.Spacing();
			}
			Classes.Content? currentTerritoryContent = AutoDuty.Plugin.CurrentTerritoryContent;
			if (currentTerritoryContent != null && currentTerritoryContent.DutyModes.HasFlag(Enums.DutyMode.Crucible))
			{
				DrawCrucibleMenuToggles();
				ImGui.Separator();
				ImGui.Spacing();
			}
			DrawPathSelection();
			if (!AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping) && !((Window)AutoDuty.Plugin.Overlay).IsOpen)
			{
				MainWindow.GotoAndActions();
			}
			val2 = ImRaii.Disabled(!VNavmesh_IPCSubscriber.IsEnabled || !AutoDuty.InDungeon || !VNavmesh_IPCSubscriber.Nav_IsReady || !BossMod_IPCSubscriber.IsEnabled);
			try
			{
				DisabledDisposable val3 = ImRaii.Disabled(!AutoDuty.InDungeon || !ContentPathsManager.DictionaryPaths.ContainsKey(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType));
				try
				{
					if (AutoDuty.Plugin.Stage == Enums.Stage.Stopped)
					{
						if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("MainTab.Start")), default(Vector2)))
						{
							AutoDuty.Plugin.LoadPath();
							currentStepIndex = -1;
							if (AutoDuty.Plugin.mainListClicked)
							{
								AutoDuty.Plugin.Run(Svc.ClientState.TerritoryType, 0, !AutoDuty.Plugin.mainListClicked);
							}
							else
							{
								AutoDuty.Plugin.Run(Svc.ClientState.TerritoryType);
							}
						}
					}
					else
					{
						MainWindow.StopResumePause();
					}
					ImGui.SameLine(0f, 15f);
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
				ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(ImU8String.op_Implicit(Loc.Get("MainTab.Times")), false, -1f).X * 1.1f.Scale());
				MainWindow.LoopsConfig();
				ImGui.PopItemWidth();
				if (dutyModeEnum == Enums.DutyMode.Variant)
				{
					ItemWidthDisposable val4 = ImRaii.ItemWidth(150f * ImGuiHelpers.GlobalScale);
					try
					{
						ImGui.AlignTextToFramePadding();
						ImGui.Text(ImU8String.op_Implicit(Loc.Get("MainTab.CurrentVariantPath")));
						DisabledDisposable val5 = ImRaii.Disabled(AutoDuty.Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist);
						try
						{
							ImGui.SameLine();
							byte variantPath = AutoDuty.Plugin.VariantPath;
							val = new ImU8String(7, 0);
							val.AppendLiteral("###Path");
							ImU8String val6 = val;
							val7 = default;
							ImGui.InputByte(val6, ref variantPath, (byte)1, (byte)0, val7, (ImGuiInputTextFlags)0);
							AutoDuty.Plugin.VariantPath = variantPath;
						}
						finally
						{
							((IDisposable)val5)?.Dispose();
						}
					}
					finally
					{
						((IDisposable)val4)?.Dispose();
					}
				}
				DrawTerminationNotice();
				if (!ImGui.BeginListBox(ImU8String.op_Implicit("##MainList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y)))
				{
					return;
				}
				if ((VNavmesh_IPCSubscriber.IsEnabled || AutoDuty.Configuration.DutyConfig.UsingAlternativeMovementPlugin) && (BossMod_IPCSubscriber.IsEnabled || AutoDuty.Configuration.DutyConfig.UsingAlternativeBossPlugin) && (RSR_IPCSubscriber.IsEnabled || BossMod_IPCSubscriber.IsEnabled || AutoDuty.Configuration.DutyConfig.UsingAlternativeRotationPlugin))
				{
					foreach (var item in AutoDuty.Plugin.Actions.Select((Classes.PathAction Value, int Index) => (Value: Value, Index: Index)))
					{
						item.Value.DrawCustomText(item.Index, () =>
						{
							ItemClicked(item);
						});
					}
					if (currentStepIndex != AutoDuty.Plugin.indexer && currentStepIndex > -1 && AutoDuty.Plugin.Stage > Enums.Stage.Stopped)
					{
						float textLineHeightWithSpacing = ImGui.GetTextLineHeightWithSpacing();
						currentStepIndex = AutoDuty.Plugin.indexer;
						if (currentStepIndex > 1)
						{
							ImGui.SetScrollY((float)(currentStepIndex - 1) * textLineHeightWithSpacing);
						}
					}
					else if (currentStepIndex == -1 && AutoDuty.Plugin.Stage > Enums.Stage.Stopped)
					{
						currentStepIndex = 0;
						ImGui.SetScrollY((float)currentStepIndex);
					}
					if (AutoDuty.InDungeon)
					{
						AutoDuty plugin = AutoDuty.Plugin;
						if (plugin != null)
						{
							List<Classes.PathAction> actions = plugin.Actions;
							if (actions != null && actions.Count < 1 && !ContentPathsManager.DictionaryPaths.ContainsKey(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType))
							{
								Vector4 vector2 = new Vector4(0f, 255f, 0f, 1f);
								ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.NoPathFound", TerritoryName.GetTerritoryName(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType).Split('|')[1].Trim(), AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType.ToString(), AutoDuty.Plugin.pathsDirectory.FullName.Replace('\\', '/'), pathsURL)));
							}
						}
					}
				}
				else
				{
					if (!VNavmesh_IPCSubscriber.IsEnabled && !AutoDuty.Configuration.DutyConfig.UsingAlternativeMovementPlugin)
					{
						Vector4 vector2 = new Vector4(255f, 0f, 0f, 1f);
						ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.RequiresVNavmesh")));
					}
					if (!BossMod_IPCSubscriber.IsEnabled && !AutoDuty.Configuration.DutyConfig.UsingAlternativeBossPlugin)
					{
						Vector4 vector2 = new Vector4(255f, 0f, 0f, 1f);
						ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.RequiresBossMod")));
					}
					if (!Wrath_IPCSubscriber.IsEnabled && !RSR_IPCSubscriber.IsEnabled && !BossMod_IPCSubscriber.IsEnabled && !AutoDuty.Configuration.DutyConfig.UsingAlternativeRotationPlugin)
					{
						Vector4 vector2 = new Vector4(255f, 0f, 0f, 1f);
						ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.RequiresRotation")));
					}
				}
				ImGui.EndListBox();
				return;
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		if (!AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping) && !((Window)AutoDuty.Plugin.Overlay).IsOpen)
		{
			MainWindow.GotoAndActions();
		}
		val2 = ImRaii.Disabled(AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping));
		try
		{
			ImGui.AlignTextToFramePadding();
			ImGui.TextColored(ref ImGuiHelper.StateGoodColor, ImU8String.op_Implicit(Loc.Get("MainTab.SelectMode")));
			ImGui.SameLine(0f);
			ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
			if (ImGui.BeginCombo(ImU8String.op_Implicit("##AutoDutyModeEnum"), ImU8String.op_Implicit(Loc.Get($"MainTab.Modes.{AutoDuty.Configuration.Meta.AutoDutyModeEnum}")), (ImGuiComboFlags)0))
			{
				foreach (Enums.AutoDutyMode value3 in Enum.GetValues(typeof(Enums.AutoDutyMode)))
				{
					if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get($"MainTab.Modes.{value3}")), AutoDuty.Configuration.Meta.AutoDutyModeEnum == value3, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						AutoDuty.Configuration.Meta.AutoDutyModeEnum = value3;
						ConfigurationProfileV2.Save();
					}
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get("MainTab.Modes.NoviceHall")), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					AutoDuty.Configuration.Meta.AutoDutyModeEnum = Enums.AutoDutyMode.Playlist;
					LoadPlaylist(NoviceHelper.CreatePlaylist());
				}
				ImGui.EndCombo();
			}
			ImGui.PopItemWidth();
		}
		finally
		{
			((IDisposable)val2)?.Dispose();
		}
		val2 = ImRaii.Disabled(AutoDuty.Plugin.CurrentTerritoryContent == null);
		uint key;
		try
		{
			bool flag;
			int num2;
			if (!AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping))
			{
				if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("MainTab.Run")), default(Vector2)))
				{
					flag = !QueueHelper.ShouldBeUnSynced();
					if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.None)
					{
						MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorSelectVersion"));
					}
					else
					{
						bool flag2 = Svc.Party.PartyId > 0;
						if (flag2)
						{
							Enums.DutyMode dutyModeEnum2 = AutoDuty.Configuration.Meta.DutyModeEnum;
							bool flag3 = (((uint)(dutyModeEnum2 - 1) <= 1u || dutyModeEnum2 == Enums.DutyMode.Squadron) ? true : false);
							flag2 = flag3;
						}
						if (!flag2)
						{
							ConfigurationProfileV2 configuration = AutoDuty.Configuration;
							if (configuration != null)
							{
								ConfigurationProfileV2.MetaConfig meta = configuration.Meta;
								if (meta != null && meta.DutyModeEnum == Enums.DutyMode.Regular)
								{
									ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
									if (dutyConfig != null)
									{
										num2 = ((!dutyConfig.OverridePartyValidation) ? 1 : 0);
										goto IL_0a96;
									}
								}
							}
							num2 = 0;
							goto IL_0a96;
						}
						MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorNotInParty"));
					}
				}
			}
			else
			{
				MainWindow.StopResumePause();
			}
			goto end_IL_097e;
			IL_0a96:
			int num3;
			if (((uint)num2 & (flag ? 1u : 0u)) == 0 || UniversalParty.Length >= 4)
			{
				ConfigurationProfileV2 configuration = AutoDuty.Configuration;
				if (configuration != null)
				{
					ConfigurationProfileV2.MetaConfig meta = configuration.Meta;
					if (meta != null && meta.DutyModeEnum == Enums.DutyMode.Regular)
					{
						ConfigurationProfileV2.DutyConfigConfig dutyConfig = configuration.DutyConfig;
						if (dutyConfig != null)
						{
							num3 = ((!dutyConfig.OverridePartyValidation) ? 1 : 0);
							goto IL_0afe;
						}
					}
				}
				num3 = 0;
				goto IL_0afe;
			}
			MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorGroupOf4"));
			goto end_IL_097e;
			IL_0afe:
			if (((uint)num3 & (flag ? 1u : 0u)) != 0 && !ObjectHelper.PartyValidation())
			{
				MainWindow.ShowPopup(Loc.Get("MainTab.Error"), Loc.Get("MainTab.ErrorPartyMakeup"));
			}
			else if (ContentPathsManager.DictionaryPaths.ContainsKey(AutoDuty.Plugin.CurrentTerritoryContent?.TerritoryType ?? 0))
			{
				AutoDuty.Plugin.Run();
			}
			else
			{
				string popupTitle = Loc.Get("MainTab.Error");
				object[] array = new object[2];
				Classes.Content? currentTerritoryContent2 = AutoDuty.Plugin.CurrentTerritoryContent;
				object obj;
				if (currentTerritoryContent2 == null)
				{
					obj = null;
				}
				else
				{
					key = currentTerritoryContent2.TerritoryType;
					obj = key.ToString();
				}
				if (obj == null)
				{
					obj = "";
				}
				array[0] = obj;
				array[1] = AutoDuty.Plugin.CurrentTerritoryContent?.Name ?? "";
				MainWindow.ShowPopup(popupTitle, Loc.Get("MainTab.ErrorNoPath", array));
			}
			end_IL_097e:;
		}
		finally
		{
			((IDisposable)val2)?.Dispose();
		}
		val2 = ImRaii.Disabled(AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping));
		try
		{
			Classes.Content value;
			bool hideUnavailableDuties;
			Enums.DutyMode dutyModeEnum2;
			switch (AutoDuty.Configuration.Meta.AutoDutyModeEnum)
			{
			case Enums.AutoDutyMode.Looping:
			{
				DisabledDisposable val3 = ImRaii.Disabled(AutoDuty.Plugin.CurrentTerritoryContent == null);
				try
				{
					ImGui.SameLine(0f, 15f);
					ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(ImU8String.op_Implicit(Loc.Get("MainTab.Times")), false, -1f).X * 1.1f.Scale());
					MainWindow.LoopsConfig();
					ImGui.PopItemWidth();
				}
				finally
				{
					((IDisposable)val3)?.Dispose();
				}
				ImGui.AlignTextToFramePadding();
				Vector4 vector2 = ((AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.None) ? ImGuiHelper.StateBadColor : ImGuiHelper.StateGoodColor);
				ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.SelectDutyMode")));
				ImGui.SameLine(0f);
				ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
				if (ImGui.BeginCombo(ImU8String.op_Implicit("##DutyModeEnum"), ImU8String.op_Implicit(Loc.Get($"MainTab.DutyModes.{AutoDuty.Configuration.Meta.DutyModeEnum}")), (ImGuiComboFlags)16))
				{
					foreach (Enums.DutyMode value4 in Enum.GetValues(typeof(Enums.DutyMode)))
					{
						if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get($"MainTab.DutyModes.{value4}")), AutoDuty.Configuration.Meta.DutyModeEnum == value4, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							AutoDuty.Configuration.Meta.DutyModeEnum = value4;
							ConfigurationProfileV2.Save();
						}
					}
					ImGui.EndCombo();
				}
				ImGui.PopItemWidth();
				if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.None)
				{
					break;
				}
				dutyModeEnum2 = AutoDuty.Configuration.Meta.DutyModeEnum;
				if ((uint)(dutyModeEnum2 - 1) <= 1u)
				{
					ImGui.AlignTextToFramePadding();
					vector2 = ((AutoDuty.Plugin.LevelingModeEnum == Enums.LevelingMode.None) ? ImGuiHelper.StateBadColor : ImGuiHelper.StateGoodColor);
					ImGui.TextColored(ref vector2, ImU8String.op_Implicit(Loc.Get("MainTab.SelectLevelingMode")));
					ImGui.SameLine(0f);
					ImGuiComponents.HelpMarker(Loc.Get("MainTab.LevelingModeHelp", (AutoDuty.Configuration.Meta.DutyModeEnum != Enums.DutyMode.Trust) ? string.Empty : Loc.Get("MainTab.LevelingModeHelpTrust")));
					ImGui.SameLine(0f);
					ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
					ImU8String val8 = ImU8String.op_Implicit("##LevelingModeEnum");
					string text = ((AutoDuty.Plugin.LevelingModeEnum != Enums.LevelingMode.None) ? Loc.Get("MainTab.LevelingModes." + AutoDuty.Plugin.LevelingModeEnum) : Loc.Get("MainTab.LevelingModes.None"));
					if (ImGui.BeginCombo(val8, ImU8String.op_Implicit(text), (ImGuiComboFlags)0))
					{
						if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get("MainTab.LevelingModes.None")), AutoDuty.Plugin.LevelingModeEnum == Enums.LevelingMode.None, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
							ConfigurationProfileV2.Save();
						}
						Enums.LevelingMode levelingMode = ((AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support) ? Enums.LevelingMode.Support : Enums.LevelingMode.Trust_Group);
						if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get("MainTab.LevelingModes." + levelingMode) + "##LevelingModeComboAuto"), AutoDuty.Plugin.LevelingModeEnum == levelingMode, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							AutoDuty.Plugin.LevelingModeEnum = levelingMode;
							ConfigurationProfileV2.Save();
							AutoDuty.Configuration.Loop.Pre.Actions.RunConfig<AutoEquipLoopActionConfig>();
						}
						if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Trust && ImGui.Selectable(ImU8String.op_Implicit(Loc.Get("MainTab.LevelingModes.Trust_Solo") + "##LevelingModeComboTrustGroup"), AutoDuty.Plugin.LevelingModeEnum == Enums.LevelingMode.Trust_Solo, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.Trust_Solo;
							ConfigurationProfileV2.Save();
							AutoDuty.Configuration.Loop.Pre.Actions.RunConfig<AutoEquipLoopActionConfig>();
						}
						ImGui.EndCombo();
					}
					ImGui.PopItemWidth();
				}
				if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Support && levelingModeEnum == Enums.LevelingMode.Support)
				{
					bool preferTrustOverSupportLeveling = AutoDuty.Configuration.Meta.PreferTrustOverSupportLeveling;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("MainTab.PreferTrust")), ref preferTrustOverSupportLeveling))
					{
						AutoDuty.Configuration.Meta.PreferTrustOverSupportLeveling = preferTrustOverSupportLeveling;
						ConfigurationProfileV2.Save();
					}
				}
				if (AutoDuty.Plugin.LevelingEnabled)
				{
					bool levelingListExperimentalEntries = AutoDuty.Configuration.DutyConfig.LevelingListExperimentalEntries;
					if (ImGui.Checkbox(ImU8String.op_Implicit("Include Testing/Unstable Dungeons"), ref levelingListExperimentalEntries))
					{
						AutoDuty.Configuration.DutyConfig.LevelingListExperimentalEntries = levelingListExperimentalEntries;
						ConfigurationProfileV2.Save();
					}
					ImGuiEx.HelpMarker("Adds more dungeons into the leveling list\nThese dungeons are currently in testing for reliability\nPlease report if you have issues with them");
				}
				if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Squadron)
				{
					bool squadronAssignLowestMembers = AutoDuty.Configuration.Meta.SquadronAssignLowestMembers;
					if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("MainTab.UseLowestMembers")), ref squadronAssignLowestMembers))
					{
						AutoDuty.Configuration.Meta.SquadronAssignLowestMembers = squadronAssignLowestMembers;
						ConfigurationProfileV2.Save();
					}
				}
				if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Crucible && Player.Available)
				{
					DrawCrucible();
				}
				if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Trust && Player.Available)
				{
					ImGui.Separator();
					ContentPathsManager.ContentPathContainer dutySelected = DutySelected;
					if (dutySelected != null)
					{
						value = dutySelected.Content;
						if (value != null)
						{
							List<Classes.TrustMember> trustMembers = value.TrustMembers;
							if (trustMembers != null && trustMembers.Count > 0)
							{
								ImGuiEx.LineCentered(() =>
								{
									ImGuiEx.TextUnderlined(Loc.Get("MainTab.SelectTrustParty"));
								});
								TrustHelper.ResetTrustIfInvalid();
								for (int num4 = 0; num4 < AutoDuty.Configuration.SelectedTrustMembers.Length; num4++)
								{
									Enums.TrustMemberName? member = AutoDuty.Configuration.SelectedTrustMembers[num4];
									if (member.HasValue && DutySelected.Content.TrustMembers.All((Classes.TrustMember x) => x.MemberName != member))
									{
										Svc.Log.Debug($"Killing {member}", Array.Empty<object>());
										AutoDuty.Configuration.SelectedTrustMembers[num4] = null;
									}
								}
								val7 = default;
								ImGui.Columns(3, val7, true);
								val3 = ImRaii.Disabled(AutoDuty.Plugin.TrustLevelingEnabled && TrustHelper.Members.Any((KeyValuePair<Enums.TrustMemberName, Classes.TrustMember> tm) => tm.Value.Level < tm.Value.LevelCap));
								try
								{
									DrawTrustMembers(DutySelected.Content);
								}
								finally
								{
									((IDisposable)val3)?.Dispose();
								}
								if (DutySelected.Content.TrustMembers.Count == 7)
								{
									ImGui.NextColumn();
								}
								if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("MainTab.Refresh")), new Vector2(ImGui.GetContentRegionAvail().X, 0f)))
								{
									if (InventoryHelper.CurrentItemLevel < 370)
									{
										AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
									}
									TrustHelper.ClearCachedLevels();
									SchedulerHelper.ScheduleAction("Refresh Levels - ShB", () =>
									{
										TrustHelper.GetLevels(ContentHelper.DictionaryContent[837u]);
									}, () => TrustHelper.State == Enums.ActionState.None);
									SchedulerHelper.ScheduleAction("Refresh Levels - EW", () =>
									{
										TrustHelper.GetLevels(ContentHelper.DictionaryContent[952u]);
									}, () => TrustHelper.State == Enums.ActionState.None);
									SchedulerHelper.ScheduleAction("Refresh Levels - DT", () =>
									{
										TrustHelper.GetLevels(ContentHelper.DictionaryContent[1167u]);
									}, () => TrustHelper.State == Enums.ActionState.None);
								}
								ImGui.NextColumn();
								val7 = default;
								ImGui.Columns(1, val7, true);
								goto IL_15c6;
							}
						}
					}
					if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("MainTab.RefreshTrustLevels")), default(Vector2)))
					{
						if (InventoryHelper.CurrentItemLevel < 370)
						{
							AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
						}
						TrustHelper.ClearCachedLevels();
						SchedulerHelper.ScheduleAction("Refresh Levels - ShB", () =>
						{
							TrustHelper.GetLevels(ContentHelper.DictionaryContent[837u]);
						}, () => TrustHelper.State == Enums.ActionState.None);
						SchedulerHelper.ScheduleAction("Refresh Levels - EW", () =>
						{
							TrustHelper.GetLevels(ContentHelper.DictionaryContent[952u]);
						}, () => TrustHelper.State == Enums.ActionState.None);
						SchedulerHelper.ScheduleAction("Refresh Levels - DT", () =>
						{
							TrustHelper.GetLevels(ContentHelper.DictionaryContent[1167u]);
						}, () => TrustHelper.State == Enums.ActionState.None);
					}
				}
				goto IL_15c6;
			}
			case Enums.AutoDutyMode.Playlist:
				ImGui.Separator();
				break;
			default:
				{
					AutoDuty.Configuration.Meta.AutoDutyModeEnum = Enums.AutoDutyMode.Looping;
					break;
				}
				IL_15c6:
				DrawPathSelection();
				ImGui.Separator();
				DrawSearchBar();
				ImGui.SameLine();
				hideUnavailableDuties = AutoDuty.Configuration.Meta.HideUnavailableDuties;
				if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("MainTab.HideUnavailable")), ref hideUnavailableDuties))
				{
					AutoDuty.Configuration.Meta.HideUnavailableDuties = hideUnavailableDuties;
					ConfigurationProfileV2.Save();
				}
				dutyModeEnum2 = AutoDuty.Configuration.Meta.DutyModeEnum;
				if ((dutyModeEnum2 == Enums.DutyMode.Regular || dutyModeEnum2 == Enums.DutyMode.Trial || dutyModeEnum2 == Enums.DutyMode.Raid) ? true : false)
				{
					bool v = AutoDuty.Configuration.Meta.Unsynced;
					if (ImGuiEx.CheckboxWrapped(Loc.Get("MainTab.Unsynced"), ref v))
					{
						AutoDuty.Configuration.Meta.Unsynced = v;
						ConfigurationProfileV2.Save();
					}
				}
				break;
			}
			if (Player.Available)
			{
				if (EzThrottler.Throttle("MainTabRemainingDungeonThrottle", 2000) && ConfigurationMain.Instance.dutyCountResetDate <= DateTime.UtcNow)
				{
					ConfigurationMain.Instance.dutyCountSinceReset.Clear();
				}
				ImGui.SameLine();
				val7 = new ImU8String(1, 1);
				val7.AppendLiteral("|");
				val7.AppendFormatted<string>(Loc.Get("MainTab.DungeonsRemaining", Math.Max(0, 100 - ConfigurationMain.Instance.dutyCountSinceReset.GetValueOrDefault(Player.CID, 0))));
				ImGui.Text(val7);
				ImGuiComponents.HelpMarker(Loc.Get("MainTab.DungeonsRemainingExplanation"));
			}
			DrawTerminationNotice();
			if (AutoDuty.Configuration.Meta.AutoDutyModeEnum == Enums.AutoDutyMode.Playlist)
			{
				DisabledDisposable val9 = ImRaii.Disabled(AutoDuty.Plugin.States != Enums.PluginState.None);
				try
				{
					ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X - 180f * ImGuiHelpers.GlobalScale);
					ImGui.SetItemAllowOverlap();
					ComboDisposable val10 = ImRaii.Combo(ImU8String.op_Implicit("##PlaylistCombo"), ImU8String.op_Implicit(AutoDuty.Plugin.PlaylistCurrent.Name));
					try
					{
						if (ComboDisposable.op_Implicit(val10))
						{
							for (int num5 = 0; num5 < ConfigurationMain.Instance.Playlists.Count; num5++)
							{
								Classes.Playlist playlist = ConfigurationMain.Instance.Playlists[num5];
								float cursorPosX = ImGui.GetCursorPosX();
								ImGui.SetItemAllowOverlap();
								ImU8String val11 = new ImU8String(22, 2);
								val11.AppendLiteral("###");
								val11.AppendFormatted<string>(playlist.Name);
								val11.AppendLiteral("_");
								val11.AppendFormatted<int>(num5);
								val11.AppendLiteral("PlaylistSelectable");
								if (ImGui.Selectable(val11, playlist.Name == AutoDuty.Plugin.PlaylistCurrent.Name, (ImGuiSelectableFlags)0, default(Vector2)))
								{
									LoadPlaylist(playlist);
								}
								ImGui.SameLine(cursorPosX);
								ImGui.Text(ImU8String.op_Implicit(playlist.Name));
							}
						}
					}
					finally
					{
						val10.Dispose();
					}
					ImGui.PopItemWidth();
					ImGui.SameLine(0f, 15f);
					ImGuiIOPtr iO = ImGui.GetIO();
					DisabledDisposable val3 = ImRaii.Disabled(!iO.KeyCtrl || AutoDuty.Plugin.PlaylistCurrent.Name == "Ephemeral");
					try
					{
						if (ImGuiComponents.IconButton((FontAwesomeIcon)62189))
						{
							ConfigurationMain.Instance.Playlists.RemoveAll((Classes.Playlist p) => p.Name == AutoDuty.Plugin.PlaylistCurrent.Name);
							LoadPlaylist(ConfigurationMain.Instance.Playlists[0]);
							ConfigurationProfileV2.Save();
						}
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
					if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
					{
						ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get("MainTab.Playlist.DeleteHelp")));
					}
					ImGui.InputText(ImU8String.op_Implicit("##PlaylistNameInput"), ref playlistName, 512, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
					ImGui.SameLine();
					iO = ImGui.GetIO();
					val3 = ImRaii.Disabled(!iO.KeyCtrl || playlistName == "Ephemeral");
					try
					{
						if (ImGuiComponents.IconButton((FontAwesomeIcon)61639))
						{
							Classes.Playlist playlist2 = AutoDuty.Plugin.PlaylistCurrent.JSONClone(ConfigurationMain.JsonSerializerSettings);
							int num6 = ConfigurationMain.Instance.Playlists.IndexOf((Classes.Playlist playlist3) => playlist3.Name == playlistName);
							if (num6 == -1)
							{
								playlist2.Name = playlistName;
								ConfigurationMain.Instance.Playlists.Add(playlist2);
								LoadPlaylist(playlist2);
							}
							else
							{
								ConfigurationMain.Instance.Playlists[num6] = playlist2;
							}
							ConfigurationProfileV2.Save();
						}
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
					if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
					{
						ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get("MainTab.Playlist.SaveHelp")));
					}
				}
				finally
				{
					((IDisposable)val9)?.Dispose();
				}
			}
			ushort currentItemLevel = InventoryHelper.CurrentItemLevel;
			if (!ImGui.BeginListBox(ImU8String.op_Implicit("##DutyList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y)))
			{
				return;
			}
			if (Player.Job.GetCombatRole() == CombatRole.NonCombat)
			{
				ImGuiEx.TextWrapped(new Vector4(255f, 1f, 0f, 1f), Loc.Get("MainTab.SwitchCombatJob"));
			}
			else
			{
				bool flag2 = Player.Job == Job.BLU;
				if (flag2)
				{
					dutyModeEnum2 = AutoDuty.Configuration.Meta.DutyModeEnum;
					bool flag3 = ((dutyModeEnum2 == Enums.DutyMode.Regular || dutyModeEnum2 == Enums.DutyMode.Trial || dutyModeEnum2 == Enums.DutyMode.Raid) ? true : false);
					flag2 = !flag3;
				}
				if (flag2)
				{
					ImGuiEx.TextWrapped(new Vector4(0f, 1f, 1f, 1f), Loc.Get("MainTab.BlueMageRestriction"));
				}
				else if (VNavmesh_IPCSubscriber.IsEnabled && BossMod_IPCSubscriber.IsEnabled)
				{
					if (PlayerHelper.IsReady)
					{
						switch (AutoDuty.Configuration.Meta.AutoDutyModeEnum)
						{
						case Enums.AutoDutyMode.Looping:
						{
							if (AutoDuty.Plugin.LevelingModeEnum != Enums.LevelingMode.None)
							{
								if (Player.Job.GetCombatRole() == CombatRole.NonCombat || (AutoDuty.Plugin.LevelingModeEnum.IsTrustLeveling() && (currentItemLevel < 370 || (AutoDuty.Plugin.currentPlayerItemLevelAndClassJob.Value.HasValue && AutoDuty.Plugin.currentPlayerItemLevelAndClassJob.Value != Player.Job))))
								{
									Svc.Log.Debug($"You are on a non-compatible job: {Player.Job.GetCombatRole()}, or your doing trust and your iLvl({currentItemLevel}) is below 370, or your iLvl has changed, Disabling Leveling Mode", Array.Empty<object>());
									AutoDuty.Plugin.LevelingModeEnum = Enums.LevelingMode.None;
									break;
								}
								if (currentItemLevel > 0 && currentItemLevel != AutoDuty.Plugin.currentPlayerItemLevelAndClassJob.Key)
								{
									Svc.Log.Debug("Your iLvl has changed, Selecting new Duty.", Array.Empty<object>());
									AutoDuty.Plugin.CurrentTerritoryContent = LevelingHelper.SelectHighestLevelingRelevantDuty(AutoDuty.Plugin.LevelingModeEnum);
									break;
								}
								ImGuiEx.TextWrapped(new Vector4(0f, 1f, 0f, 1f), Loc.Get("MainTab.LevelingModeStatus", Player.Level.ToString(), currentItemLevel.ToString()));
								foreach (var item2 in LevelingHelper.LevelingDuties.Select((Classes.Content item2, int index) => (Value: item2, Index: index)))
								{
									if (AutoDuty.Configuration.Meta.DutyModeEnum == Enums.DutyMode.Trust && !item2.Value.DutyModes.HasFlag(Enums.DutyMode.Trust))
									{
										continue;
									}
									bool flag4 = !item2.Value.CanRun(-1);
									if (AutoDuty.Configuration.Meta.HideUnavailableDuties && flag4)
									{
										continue;
									}
									DisabledDisposable val3 = ImRaii.Disabled(flag4);
									try
									{
										ImGuiEx.TextWrapped((item2.Value == AutoDuty.Plugin.CurrentTerritoryContent) ? new Vector4(0f, 1f, 1f, 1f) : new Vector4(1f, 1f, 1f, 1f), $"L{item2.Value.ClassJobLevelRequired} (i{item2.Value.ItemLevelRequired}): {item2.Value.EnglishName}");
										EnabledDisposable val23 = ImRaii.Enabled();
										try
										{
											if (LevelingHelper.levelingListExperimental.Contains(item2.Value.TerritoryType))
											{
												ImGuiEx.HelpMarker("This dungeon is currently in testing for reliability.\nDo report any issues with it", symbolOverride: FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61553), color: EzColor.Yellow);
											}
											if (item2.Value.TerritoryType == 1048)
											{
												ImGuiEx.HelpMarker(DailyRoutinesIpc.PortaDecumanaHelpText, symbolOverride: FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61553), color: EzColor.Blue);
											}
										}
										finally
										{
											((IDisposable)val23)?.Dispose();
										}
									}
									finally
									{
										((IDisposable)val3)?.Dispose();
									}
								}
								break;
							}
							Dictionary<uint, Classes.Content> dictionary = ContentHelper.DictionaryContent.Where((KeyValuePair<uint, Classes.Content> x) => x.Value.DutyModes.HasFlag(AutoDuty.Configuration.Meta.DutyModeEnum)).ToDictionary();
							if (dictionary.Count > 0 && PlayerHelper.IsReady)
							{
								short currentLevelFromSheet2 = PlayerHelper.GetCurrentLevelFromSheet();
								foreach (KeyValuePair<uint, Classes.Content> item3 in dictionary)
								{
									item3.Deconstruct(out key, out value);
									Classes.Content content3 = value;
									if (!string.IsNullOrWhiteSpace(searchText))
									{
										string? name2 = content3.Name;
										if (name2 == null || !name2.Contains(searchText, StringComparison.OrdinalIgnoreCase))
										{
											continue;
										}
									}
									bool flag5 = content3.CanRun(currentLevelFromSheet2);
									DisabledDisposable val3 = ImRaii.Disabled(!flag5);
									try
									{
										if (!AutoDuty.Configuration.Meta.HideUnavailableDuties || flag5)
										{
											ImU8String val24 = new ImU8String(5, 3);
											val24.AppendLiteral("L");
											val24.AppendFormatted<byte>(content3.ClassJobLevelRequired);
											val24.AppendLiteral(" (");
											val24.AppendFormatted<uint>(content3.TerritoryType);
											val24.AppendLiteral(") ");
											val24.AppendFormatted<string>(content3.Name);
											ImU8String val25 = val24;
											uint? ilvl = DutySelected?.ID;
											key = content3.TerritoryType;
											if (ImGui.Selectable(val25, ilvl == key, (ImGuiSelectableFlags)0, default(Vector2)))
											{
												DutySelected = ContentPathsManager.DictionaryPaths[content3.TerritoryType];
												AutoDuty.Plugin.CurrentTerritoryContent = content3;
												DutySelected.SelectPath(out AutoDuty.Plugin.currentPath);
											}
										}
									}
									finally
									{
										((IDisposable)val3)?.Dispose();
									}
								}
							}
							else if (PlayerHelper.IsReady)
							{
								ImGuiEx.TextWrapped(new Vector4(0f, 1f, 0f, 1f), Loc.Get("MainTab.SelectSupportTrust"));
							}
							break;
						}
						case Enums.AutoDutyMode.Playlist:
						{
							RaptureGearsetModule* ptr = RaptureGearsetModule.Instance();
							for (int num7 = 0; num7 < AutoDuty.Plugin.PlaylistCurrent.Entries.Count; num7++)
							{
								Classes.PlaylistEntry entry = AutoDuty.Plugin.PlaylistCurrent.Entries[num7];
								ImGui.AlignTextToFramePadding();
								ImGui.SetItemAllowOverlap();
								ImU8String val12 = new ImU8String(16, 2);
								val12.AppendFormatted<int>(num7);
								val12.AppendLiteral(":##Playlist");
								val12.AppendFormatted<int>(num7 + 1);
								val12.AppendLiteral("Entry");
								if (ImGui.Selectable(val12, AutoDuty.Plugin.playlistIndex == num7, (ImGuiSelectableFlags)16, default(Vector2)))
								{
									AutoDuty.Plugin.playlistIndex = num7;
								}
								ImGui.SameLine(0f, 10f);
								ContentPathsManager.ContentPathContainer contentPathContainer = ContentPathsManager.DictionaryPaths[entry.Id];
								Classes.Content content = ContentHelper.DictionaryContent[entry.Id];
								ImGui.PushItemWidth(80f.Scale());
								ImU8String val13 = new ImU8String(15, 1);
								val13.AppendLiteral("##Playlist");
								val13.AppendFormatted<int>(num7);
								val13.AppendLiteral("Count");
								if (ImGui.InputInt(val13, ref entry.count, 1, 2, ImU8String.op_Implicit("%dx"), (ImGuiInputTextFlags)0))
								{
									entry.count = Math.Max(1, entry.count);
								}
								ImGui.PopItemWidth();
								ImGui.SameLine();
								ImGui.PushItemWidth(115f.Scale());
								ImU8String val14 = new ImU8String(26, 1);
								val14.AppendLiteral("##Playlist");
								val14.AppendFormatted<int>(num7);
								val14.AppendLiteral("GearsetSelection");
								if (ImGui.BeginCombo(val14, ImU8String.op_Implicit(entry.gearset.HasValue ? ((GearsetEntry)((RaptureGearsetModule)ptr).GetGearset((int)entry.gearset.Value)).NameString : Loc.Get("MainTab.CurrentGearset")), (ImGuiComboFlags)0))
								{
									if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get("MainTab.CurrentGearset")), !entry.gearset.HasValue, (ImGuiSelectableFlags)0, default(Vector2)))
									{
										entry.gearset = null;
									}
									for (int num8 = 0; num8 < ((RaptureGearsetModule)ptr).NumGearsets; num8++)
									{
										GearsetEntry* gearset = ((RaptureGearsetModule)ptr).GetGearset(num8);
										if (((Job)((GearsetEntry)gearset).ClassJob).GetCombatRole() != CombatRole.NonCombat && ImGui.Selectable(ImU8String.op_Implicit(((GearsetEntry)gearset).NameString), entry.gearset == ((GearsetEntry)gearset).Id, (ImGuiSelectableFlags)0, default(Vector2)))
										{
											entry.gearset = ((GearsetEntry)gearset).Id;
										}
									}
									ImGui.EndCombo();
								}
								ImGui.PopItemWidth();
								ImGui.SameLine();
								ImGui.PushItemWidth(80f.Scale());
								ImU8String val15 = new ImU8String(22, 1);
								val15.AppendLiteral("##Playlist");
								val15.AppendFormatted<int>(num7);
								val15.AppendLiteral("DutyModeEnum");
								if (ImGui.BeginCombo(val15, ImU8String.op_Implicit(Loc.Get($"MainTab.DutyModes.{entry.DutyMode}")), (ImGuiComboFlags)0))
								{
									foreach (Enums.DutyMode value5 in Enum.GetValues(typeof(Enums.DutyMode)))
									{
										if (value5 == Enums.DutyMode.None)
										{
											continue;
										}
										ColorDisposable val16 = ImRaii.PushColor((ImGuiCol)0, ImGuiHelper.StateGoodColor, content.DutyModes.HasFlag(value5));
										try
										{
											if (ImGui.Selectable(ImU8String.op_Implicit(Loc.Get($"MainTab.DutyModes.{value5}")), entry.DutyMode == value5, (ImGuiSelectableFlags)0, default(Vector2)))
											{
												entry.DutyMode = value5;
											}
										}
										finally
										{
											((IDisposable)val16)?.Dispose();
										}
									}
									ImGui.EndCombo();
								}
								ImGui.PopItemWidth();
								ImGui.SameLine();
								ImGui.PushItemWidth(150f);
								ImU8String val17 = new ImU8String(23, 1);
								val17.AppendLiteral("##Playlist");
								val17.AppendFormatted<int>(num7);
								val17.AppendLiteral("DutySelection");
								ImU8String val18 = val17;
								ImU8String val19 = new ImU8String(3, 2);
								val19.AppendLiteral("(");
								val19.AppendFormatted<uint>(entry.Id);
								val19.AppendLiteral(") ");
								val19.AppendFormatted<string>(content.Name);
								if (ImGui.BeginCombo(val18, val19, (ImGuiComboFlags)0))
								{
									Job? job = null;
									ushort? num9 = null;
									if (entry.gearset.HasValue)
									{
										GearsetEntry* gearset2 = ((RaptureGearsetModule)ptr).GetGearset((int)entry.gearset.Value);
										job = (Job)((GearsetEntry)gearset2).ClassJob;
										num9 = (ushort)((GearsetEntry)gearset2).ItemLevel;
									}
									short currentLevelFromSheet = PlayerHelper.GetCurrentLevelFromSheet(job);
									ushort valueOrDefault = num9.GetValueOrDefault();
									if (!num9.HasValue)
									{
										valueOrDefault = InventoryHelper.CurrentItemLevel;
										num9 = valueOrDefault;
									}
									DrawSearchBar();
									foreach (uint key2 in ContentPathsManager.DictionaryPaths.Keys)
									{
										Classes.Content content2 = ContentHelper.DictionaryContent[key2];
										if (!string.IsNullOrWhiteSpace(searchText))
										{
											string? name = content2.Name;
											if (name == null || !name.Contains(searchText, StringComparison.InvariantCultureIgnoreCase))
											{
												continue;
											}
										}
										if (!content2.DutyModes.HasFlag(entry.DutyMode))
										{
											continue;
										}
										short level = currentLevelFromSheet;
										Enums.DutyMode dutyMode3 = entry.DutyMode;
										uint? ilvl = num9;
										if (content2.CanRun(level, dutyMode3, trustCheckLevels: true, null, ilvl))
										{
											ImU8String val20 = new ImU8String(3, 2);
											val20.AppendLiteral("(");
											val20.AppendFormatted<uint>(key2);
											val20.AppendLiteral(") ");
											val20.AppendFormatted<string>(content2.Name);
											if (ImGui.Selectable(val20, entry.Id == key2, (ImGuiSelectableFlags)0, default(Vector2)))
											{
												entry.Id = key2;
											}
										}
									}
									ImGui.EndCombo();
								}
								if (entry.Id != content.TerritoryType)
								{
									continue;
								}
								if (contentPathContainer.Paths.Count > 1)
								{
									ImGui.SameLine();
									ImU8String val21 = new ImU8String(23, 1);
									val21.AppendLiteral("##Playlist");
									val21.AppendFormatted<int>(num7);
									val21.AppendLiteral("PathSelection");
									if (ImGui.BeginCombo(val21, ImU8String.op_Implicit(contentPathContainer.Paths.First((ContentPathsManager.DutyPath dp) => dp.FileName == entry.Path).Name), (ImGuiComboFlags)0))
									{
										foreach (ContentPathsManager.DutyPath path in contentPathContainer.Paths)
										{
											if (ImGui.Selectable(ImU8String.op_Implicit(path.Name), path.FileName == entry.Path, (ImGuiSelectableFlags)0, default(Vector2)))
											{
												entry.Path = path.FileName;
											}
										}
										ImGui.EndCombo();
									}
								}
								ImGui.PopItemWidth();
								ImGui.SameLine();
								dutyModeEnum2 = entry.DutyMode;
								if ((dutyModeEnum2 == Enums.DutyMode.Regular || dutyModeEnum2 == Enums.DutyMode.Trial || dutyModeEnum2 == Enums.DutyMode.Raid) ? true : false)
								{
									ImGuiEx.CheckboxWrapped($"Unsynced###Unsync{num7}", ref entry.unsynced);
								}
								ImGui.SameLine();
								DisabledDisposable val3 = ImRaii.Disabled(num7 <= 0);
								try
								{
									if (ImGuiComponents.IconButton($"Playlist{num7}Up", (FontAwesomeIcon)61538))
									{
										AutoDuty.Plugin.PlaylistCurrent.Entries.Remove(entry);
										AutoDuty.Plugin.PlaylistCurrent.Entries.Insert(num7 - 1, entry);
									}
								}
								finally
								{
									((IDisposable)val3)?.Dispose();
								}
								if (entry.DutyMode == Enums.DutyMode.Variant)
								{
									ImGui.PushItemWidth(80f.Scale());
									ImGui.SameLine();
									ImU8String val22 = new ImU8String(20, 1);
									val22.AppendLiteral("###Playlist");
									val22.AppendFormatted<int>(num7);
									val22.AppendLiteral("PathIndex");
									ImGui.InputByte(val22, ref entry.variantPathIndex, (byte)1, (byte)0, default(ImU8String), (ImGuiInputTextFlags)0);
									ImGui.PopItemWidth();
								}
								ImGui.SameLine();
								val3 = ImRaii.Disabled(AutoDuty.Plugin.PlaylistCurrent.Entries.Count <= num7 + 1);
								try
								{
									if (ImGuiComponents.IconButton($"Playlist{num7}Down", (FontAwesomeIcon)61539))
									{
										AutoDuty.Plugin.PlaylistCurrent.Entries.Remove(entry);
										AutoDuty.Plugin.PlaylistCurrent.Entries.Insert(num7 + 1, entry);
									}
								}
								finally
								{
									((IDisposable)val3)?.Dispose();
								}
								ImGui.SameLine();
								if (ImGuiComponents.IconButton($"Playlist{num7}Trash", (FontAwesomeIcon)62189))
								{
									AutoDuty.Plugin.PlaylistCurrent.Entries.RemoveAt(num7);
								}
							}
							if (ImGuiComponents.IconButton("PlaylistAdd", (FontAwesomeIcon)61543))
							{
								AutoDuty.Plugin.PlaylistCurrent.Entries.Add(new Classes.PlaylistEntry
								{
									DutyMode = ((AutoDuty.Plugin.PlaylistCurrent.Entries.Count == 0) ? Enums.DutyMode.Support : AutoDuty.Plugin.PlaylistCurrent.Entries.Last().DutyMode)
								});
							}
							break;
						}
						}
					}
					else
					{
						ImGuiEx.TextWrapped(new Vector4(0f, 1f, 0f, 1f), Loc.Get("MainTab.Busy"));
					}
				}
				else
				{
					if (!VNavmesh_IPCSubscriber.IsEnabled)
					{
						ImGuiEx.TextWrapped(new Vector4(255f, 0f, 0f, 1f), Loc.Get("MainTab.RequiresVNavmeshAlt"));
					}
					if (!BossMod_IPCSubscriber.IsEnabled)
					{
						ImGuiEx.TextWrapped(new Vector4(255f, 0f, 0f, 1f), Loc.Get("MainTab.RequiresBossModAlt"));
					}
				}
			}
			ImGui.EndListBox();
		}
		finally
		{
			((IDisposable)val2)?.Dispose();
		}
		static void DrawPathSelection()
		{
			//IL_0120: Unknown result type (might be due to invalid IL or missing references)
			//IL_01eb: Unknown result type (might be due to invalid IL or missing references)
			//IL_01fd: Unknown result type (might be due to invalid IL or missing references)
			//IL_045d: Unknown result type (might be due to invalid IL or missing references)
			//IL_0253: Unknown result type (might be due to invalid IL or missing references)
			//IL_03ca: Unknown result type (might be due to invalid IL or missing references)
			if (AutoDuty.Plugin.CurrentTerritoryContent == null || !PlayerHelper.IsReady)
			{
				return;
			}
			int num10;
			if (AutoDuty.InDungeon)
			{
				AutoDuty plugin2 = AutoDuty.Plugin;
				num10 = ((plugin2 != null && plugin2.Stage > Enums.Stage.Stopped) ? 1 : 0);
			}
			else
			{
				num10 = 0;
			}
			DisabledDisposable val26 = ImRaii.Disabled((byte)num10 != 0);
			try
			{
				if (ContentPathsManager.DictionaryPaths.TryGetValue(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType, out ContentPathsManager.ContentPathContainer value2))
				{
					List<ContentPathsManager.DutyPath> paths = value2.Paths;
					if (paths.Count > 1)
					{
						int num11 = Math.Clamp(AutoDuty.Plugin.currentPath, 0, paths.Count - 1);
						Dictionary<string, Enums.JobWithRole> dictionary2 = null;
						Enums.JobWithRole jobWithRole = Player.Job.JobToJobWithRole();
						DisabledDisposable val27 = ImRaii.Disabled(num11 <= 0 || !AutoDuty.Configuration.Meta.PathSelectionsByPath.ContainsKey(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType) || !(dictionary2 = AutoDuty.Configuration.Meta.PathSelectionsByPath[AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType]).Any((KeyValuePair<string, Enums.JobWithRole> kvp) => kvp.Value.HasJob(Player.Job)));
						try
						{
							if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("MainTab.ClearSavedPath")), default(Vector2)))
							{
								foreach (KeyValuePair<string, Enums.JobWithRole> item4 in dictionary2)
								{
									dictionary2[item4.Key] &= ~jobWithRole;
								}
								PathSelectionHelper.RebuildDefaultPaths(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType);
								ConfigurationProfileV2.Save();
								if (!AutoDuty.InDungeon)
								{
									value2.SelectPath(out AutoDuty.Plugin.currentPath);
								}
							}
						}
						finally
						{
							((IDisposable)val27)?.Dispose();
						}
						ImGui.SameLine();
						ImGui.PushItemWidth(ImGui.GetContentRegionAvail().X);
						if (ImGui.BeginCombo(ImU8String.op_Implicit("##SelectedPath"), ImU8String.op_Implicit(paths[num11].Name), (ImGuiComboFlags)0))
						{
							foreach (var item5 in paths.Select((ContentPathsManager.DutyPath item2, int index) => (Value: item2, Index: index)))
							{
								if (ImGui.Selectable(ImU8String.op_Implicit(item5.Value.Name), false, (ImGuiSelectableFlags)0, default(Vector2)))
								{
									num11 = item5.Index;
									PathSelectionHelper.AddPathSelectionEntry(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType);
									Dictionary<string, Enums.JobWithRole> dictionary3 = AutoDuty.Configuration.Meta.PathSelectionsByPath[AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType];
									dictionary3.TryAdd(item5.Value.FileName, Enums.JobWithRole.None);
									foreach (string key3 in dictionary3.Keys)
									{
										dictionary3[key3] &= ~jobWithRole;
									}
									dictionary3[item5.Value.FileName] |= jobWithRole;
									PathSelectionHelper.RebuildDefaultPaths(AutoDuty.Plugin.CurrentTerritoryContent.TerritoryType);
									ConfigurationProfileV2.Save();
									AutoDuty.Plugin.currentPath = num11;
									AutoDuty.Plugin.LoadPath();
								}
								if (ImGui.IsItemHovered() && !item5.Value.PathFile.Meta.Notes.All((string x) => x.IsNullOrEmpty()))
								{
									ImGui.SetTooltip(ImU8String.op_Implicit(string.Join("\n", item5.Value.PathFile.Meta.Notes)));
								}
							}
							ImGui.EndCombo();
						}
						ImGui.PopItemWidth();
						if (ImGui.IsItemHovered() && !paths[num11].PathFile.Meta.Notes.All((string x) => x.IsNullOrEmpty()))
						{
							ImGui.SetTooltip(ImU8String.op_Implicit(string.Join("\n", paths[num11].PathFile.Meta.Notes)));
						}
					}
				}
			}
			finally
			{
				((IDisposable)val26)?.Dispose();
			}
		}
		static void DrawSearchBar()
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0039: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetNextItemWidth(ImGui.CalcTextSize(ImU8String.op_Implicit("W"), false, -1f).X * 10f);
			ImGui.InputTextWithHint(ImU8String.op_Implicit("##search"), ImU8String.op_Implicit(Loc.Get("MainTab.SearchDuties")), ref searchText, 10, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			if (searchText.Length > 0)
			{
				searchText = searchText.Trim().ToLower();
			}
		}
		static void DrawTerminationNotice()
		{
			//IL_0082: Unknown result type (might be due to invalid IL or missing references)
			if (AutoDuty.Configuration.Loop.Termination.Enabled && (AutoDuty.Configuration.Loop.Termination.StopLevel || AutoDuty.Configuration.Loop.Termination.StopNoRestedXP || AutoDuty.Configuration.Loop.Termination.StopItemQty || AutoDuty.Configuration.Loop.Termination.TerminationBLUSpellsEnabled))
			{
				ImGui.TextColoredWrapped((uint)EzColor.Cyan, ImU8String.op_Implicit(Loc.Get("MainTab.TerminationNotice")));
			}
		}
		static void LoadPlaylist(Classes.Playlist playlist3)
		{
			playlist3.AdjustToCurrentChar();
			AutoDuty.Plugin.PlaylistCurrent = playlist3;
			playlistName = playlist3.Name;
		}
	}

	private static void DrawCrucible()
	{
		//IL_011f: Unknown result type (might be due to invalid IL or missing references)
		//IL_016c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_020d: Unknown result type (might be due to invalid IL or missing references)
		//IL_022f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0179: Unknown result type (might be due to invalid IL or missing references)
		//IL_017e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e2: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Unknown result type (might be due to invalid IL or missing references)
		ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible = AutoDuty.Configuration.Meta.Crucible;
		ImGui.Separator();
		ImGuiEx.LineCentered(() =>
		{
			ImGuiEx.TextUnderlined(Loc.Get("MainTab.Crucible.Team"));
		});
		Enums.CrucibleTeamMode[] values = Enum.GetValues<Enums.CrucibleTeamMode>();
		foreach (Enums.CrucibleTeamMode crucibleTeamMode in values)
		{
			if (crucibleTeamMode != Enums.CrucibleTeamMode.Recommended)
			{
				ImGui.SameLine();
			}
			if (ImGui.RadioButton(ImU8String.op_Implicit(Loc.Get($"MainTab.Crucible.Modes.{crucibleTeamMode}")), crucible.TeamMode == crucibleTeamMode) && crucible.TeamMode != crucibleTeamMode)
			{
				crucible.TeamMode = crucibleTeamMode;
				ConfigurationProfileV2.Save();
			}
			if (ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get($"MainTab.Crucible.ModesHelp.{crucibleTeamMode}")));
			}
		}
		List<uint> list = CrucibleTeam.For(crucible.TeamMode);
		IReadOnlyDictionary<uint, CrucibleFamiliar> familiars = CrucibleTeam.Familiars;
		List<uint> list2 = CrucibleTeam.Owned().ToList();
		ImU8String val = new ImU8String(20, 1);
		val.AppendFormatted<string>(Loc.Get("MainTab.Crucible.Familiars", list.Count, CrucibleTeam.TeamSize()));
		val.AppendLiteral("###CrucibleFamiliars");
		if (ImGui.CollapsingHeader(val, (ImGuiTreeNodeFlags)0))
		{
			ImGuiIOPtr iO = ImGui.GetIO();
			DisabledDisposable val2 = ImRaii.Disabled(!iO.KeyCtrl || familiars.Count == 0);
			try
			{
				if (ImGui.SmallButton(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.ClearRanks"))))
				{
					CrucibleTeam.ClearSaved();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
			if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.ClearRanksHelp")));
			}
			if (list2.Count == 0)
			{
				ImGuiEx.TextWrapped(Loc.Get("MainTab.Crucible.NoFamiliars"));
			}
			else
			{
				DrawCrucibleFamiliarTable(crucible, list, familiars, list2);
			}
		}
		ImU8String val3 = new ImU8String(16, 1);
		val3.AppendFormatted<string>(Loc.Get("MainTab.Crucible.Menus"));
		val3.AppendLiteral("###CrucibleMenus");
		if (ImGui.CollapsingHeader(val3, (ImGuiTreeNodeFlags)0))
		{
			DrawCrucibleMenuToggles();
		}
	}

	private static void DrawCrucibleFamiliarTable(ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible, List<uint> team, IReadOnlyDictionary<uint, CrucibleFamiliar> cached, List<uint> owned)
	{
		//IL_00f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0128: Unknown result type (might be due to invalid IL or missing references)
		//IL_013e: Unknown result type (might be due to invalid IL or missing references)
		//IL_015b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0176: Unknown result type (might be due to invalid IL or missing references)
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0469: Unknown result type (might be due to invalid IL or missing references)
		//IL_024a: Unknown result type (might be due to invalid IL or missing references)
		//IL_024f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0266: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_02c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_03be: Unknown result type (might be due to invalid IL or missing references)
		bool flag = crucible.TeamMode == Enums.CrucibleTeamMode.Custom;
		IEnumerable<uint> enumerable = crucible.TeamMode switch
		{
			Enums.CrucibleTeamMode.Leveling => (IEnumerable<uint>)(from x in owned
				orderby CrucibleTeam.LevelingKey(x), x
				select x), 
			Enums.CrucibleTeamMode.Recommended => from x in owned
				orderby (!cached.TryGetValue(x, out CrucibleFamiliar value2)) ? (-1) : value2.Rank descending, (!cached.TryGetValue(x, out CrucibleFamiliar value2)) ? (-1) : value2.Score() descending, x
				select x, 
			_ => owned, 
		};
		float globalScale = ImGuiHelpers.GlobalScale;
		float frameHeightWithSpacing = ImGui.GetFrameHeightWithSpacing();
		float y = (float)Math.Min(owned.Count + 1, 12) * frameHeightWithSpacing + 4f * globalScale;
		if (!ImGui.BeginTable(ImU8String.op_Implicit("##CrucibleTable"), 6, (ImGuiTableFlags)35661632, new Vector2(0f, y), 0f))
		{
			return;
		}
		ImGui.TableSetupScrollFreeze(0, 1);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("##pick"), (ImGuiTableColumnFlags)8, ImGui.GetFrameHeight(), 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("No."), (ImGuiTableColumnFlags)8, 28f * globalScale, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.Familiar")), (ImGuiTableColumnFlags)4, 0f, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.Rank")), (ImGuiTableColumnFlags)8, 36f * globalScale, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("EXP"), (ImGuiTableColumnFlags)8, 90f * globalScale, 0u);
		ImGui.TableSetupColumn(ImU8String.op_Implicit("HP"), (ImGuiTableColumnFlags)8, 44f * globalScale, 0u);
		ImGui.TableHeadersRow();
		foreach (uint item in enumerable)
		{
			cached.TryGetValue(item, out CrucibleFamiliar value);
			bool flag2 = team.Contains(item);
			ImGui.TableNextRow((ImGuiTableRowFlags)0, ImGui.GetFrameHeight());
			if (flag2 && !flag)
			{
				ImGui.TableSetBgColor((ImGuiTableBgTarget)2, ImGui.ColorConvertFloat4ToU32(CruciblePickedRow));
			}
			ImGui.TableNextColumn();
			bool flag3 = !flag2 && team.Count >= CrucibleTeam.TeamSize();
			DisabledDisposable val = ImRaii.Disabled(!flag | flag3);
			try
			{
				ImU8String val2 = new ImU8String(14, 1);
				val2.AppendLiteral("##CruciblePick");
				val2.AppendFormatted<uint>(item);
				if (ImGui.Checkbox(val2, ref flag2))
				{
					CrucibleTeam.SetCustomPick(item, flag2);
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			if ((flag & flag3) && ImGui.IsItemHovered((ImGuiHoveredFlags)128))
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.CustomFull", CrucibleTeam.TeamSize())));
			}
			ImGui.TableNextColumn();
			ImGui.AlignTextToFramePadding();
			RightAligned(item.ToString(), CrucibleFaded);
			ImGui.TableNextColumn();
			ImGui.AlignTextToFramePadding();
			ImGui.TextUnformatted(ImU8String.op_Implicit(CrucibleTeam.NameOf(item)));
			if (ImGui.IsItemHovered())
			{
				DrawCrucibleFamiliarTooltip(item, value);
			}
			ImGui.TableNextColumn();
			ImGui.AlignTextToFramePadding();
			if ((object)value != null && value.Rank > 0)
			{
				Centered(value.Rank.ToString(), null);
			}
			else
			{
				Centered("—", CrucibleFaded);
			}
			ImGui.TableNextColumn();
			float num = CrucibleUi.ExpShare(value?.Exp ?? "");
			if ((object)value != null)
			{
				string exp = value.Exp;
				if (exp != null && exp.Length > 0)
				{
					ImGui.ProgressBar(num, new Vector2(-1f, ImGui.GetFrameHeight()), ImU8String.op_Implicit(value.Exp));
					goto IL_03e3;
				}
			}
			ImGui.AlignTextToFramePadding();
			Centered("—", CrucibleFaded);
			goto IL_03e3;
			IL_03e3:
			ImGui.TableNextColumn();
			ImGui.AlignTextToFramePadding();
			if ((object)value != null && value.Hp > 0)
			{
				RightAligned(value.Hp.ToString(), null);
			}
			else
			{
				RightAligned("—", CrucibleFaded);
			}
		}
		ImGui.EndTable();
		ImGui.TextColored(ref CrucibleFaded, ImU8String.op_Implicit(Loc.Get(flag ? "MainTab.Crucible.TableLegendCustom" : "MainTab.Crucible.TableLegend")));
		static void Centered(string text, Vector4? color)
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0f, (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X) / 2f));
			Text(text, color);
		}
		static void RightAligned(string text, Vector4? color)
		{
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0f, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(ImU8String.op_Implicit(text), false, -1f).X));
			Text(text, color);
		}
		static void Text(string text, Vector4? color)
		{
			//IL_0020: Unknown result type (might be due to invalid IL or missing references)
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			if (color.HasValue)
			{
				Vector4 valueOrDefault = color.GetValueOrDefault();
				ImGui.TextColored(ref valueOrDefault, ImU8String.op_Implicit(text));
			}
			else
			{
				ImGui.TextUnformatted(ImU8String.op_Implicit(text));
			}
		}
	}

	private static void DrawCrucibleFamiliarTooltip(uint number, CrucibleFamiliar? familiar)
	{
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		ImGui.BeginTooltip();
		ImU8String val = new ImU8String(6, 2);
		val.AppendLiteral("No. ");
		val.AppendFormatted<uint>(number);
		val.AppendLiteral("  ");
		val.AppendFormatted<string>(CrucibleTeam.NameOf(number));
		ImGui.TextUnformatted(val);
		if ((object)familiar == null || familiar.Rank <= 0)
		{
			ImGui.TextColored(ref CrucibleFaded, ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.NotSeen")));
		}
		else
		{
			if (familiar.Classification.Length > 0)
			{
				ImGui.TextColored(ref CrucibleFaded, ImU8String.op_Implicit(familiar.Classification));
			}
			ImGui.Separator();
			if (ImGui.BeginTable(ImU8String.op_Implicit("##CrucibleStats"), 2, (ImGuiTableFlags)8192, default(Vector2), 0f))
			{
				Stat("Rank", familiar.Rank.ToString());
				Stat("EXP", (familiar.Exp.Length > 0) ? familiar.Exp : "—");
				Stat("HP", familiar.Hp.ToString());
				Stat("Strength", familiar.Strength.ToString());
				Stat("Intelligence", familiar.Intelligence.ToString());
				Stat("Constitution", familiar.Constitution.ToString());
				Stat("Phys. Resistance", familiar.PhysicalResistance.ToString());
				Stat("Mag. Resistance", familiar.MagicResistance.ToString());
				ImGui.EndTable();
			}
		}
		ImGui.EndTooltip();
		static void Stat(string label, string value)
		{
			//IL_0011: Unknown result type (might be due to invalid IL or missing references)
			//IL_0022: Unknown result type (might be due to invalid IL or missing references)
			ImGui.TableNextRow();
			ImGui.TableNextColumn();
			ImGui.TextColored(ref CrucibleFaded, ImU8String.op_Implicit(label));
			ImGui.TableNextColumn();
			ImGui.TextUnformatted(ImU8String.op_Implicit(value));
		}
	}

	private static void DrawCrucibleMenuToggles()
	{
		ConfigurationProfileV2.MetaConfig.CrucibleConfig crucible = AutoDuty.Configuration.Meta.Crucible;
		Toggle("FightPicks", crucible.FightPicks, (bool v) =>
		{
			crucible.FightPicks = v;
		});
		ImGui.SameLine();
		Toggle("Loot", crucible.Loot, (bool v) =>
		{
			crucible.Loot = v;
		});
		ImGui.SameLine();
		Toggle("Treasure", crucible.Treasure, (bool v) =>
		{
			crucible.Treasure = v;
		});
		Toggle("Shop", crucible.Shop, (bool v) =>
		{
			crucible.Shop = v;
		});
		ImGui.SameLine();
		Toggle("Rest", crucible.Rest, (bool v) =>
		{
			crucible.Rest = v;
		});
		ImGui.SameLine();
		Toggle("Items", crucible.Items, (bool v) =>
		{
			crucible.Items = v;
		});
		static void Toggle(string key, bool value, Action<bool> set)
		{
			//IL_0010: Unknown result type (might be due to invalid IL or missing references)
			//IL_0041: Unknown result type (might be due to invalid IL or missing references)
			if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.Toggles." + key)), ref value))
			{
				set(value);
				ConfigurationProfileV2.Save();
			}
			if (ImGui.IsItemHovered())
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(Loc.Get("MainTab.Crucible.TogglesHelp." + key)));
			}
		}
	}

	private static void DrawTrustMembers(Classes.Content content)
	{
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0149: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a8: Unknown result type (might be due to invalid IL or missing references)
		foreach (Classes.TrustMember member in content.TrustMembers)
		{
			bool flag = AutoDuty.Configuration.SelectedTrustMembers.Where((Enums.TrustMemberName? x) => x.HasValue).Any((Enums.TrustMemberName? x) => x == member.MemberName);
			CombatRole combatRole = Player.Job.GetCombatRole();
			int num = AutoDuty.Configuration.SelectedTrustMembers.Count((Enums.TrustMemberName? x) => x.HasValue);
			bool flag2 = AutoDuty.Configuration.SelectedTrustMembers.Select((Enums.TrustMemberName? tmn) => (!tmn.HasValue) ? null : TrustHelper.Members[tmn.Value]).ToArray().CanSelectMember(member, combatRole) && member.Level >= content.ClassJobLevelRequired;
			DisabledDisposable val = ImRaii.Disabled(!flag && (num == 3 || !flag2));
			try
			{
				ImU8String val2 = new ImU8String(3, 2);
				val2.AppendLiteral("###");
				val2.AppendFormatted<byte>(member.Index);
				val2.AppendFormatted<uint>(content.Id);
				if (ImGui.Checkbox(val2, ref flag))
				{
					if (flag)
					{
						for (int num2 = 0; num2 < 3; num2++)
						{
							Enums.TrustMemberName? trustMemberName = AutoDuty.Configuration.SelectedTrustMembers[num2];
							if (!trustMemberName.HasValue)
							{
								AutoDuty.Configuration.SelectedTrustMembers[num2] = member.MemberName;
								break;
							}
						}
					}
					else if (AutoDuty.Configuration.SelectedTrustMembers.Where((Enums.TrustMemberName? x) => x.HasValue).Any((Enums.TrustMemberName? x) => x == member.MemberName))
					{
						int num3 = AutoDuty.Configuration.SelectedTrustMembers.IndexOf((Enums.TrustMemberName? x) => x.HasValue && x == member.MemberName);
						AutoDuty.Configuration.SelectedTrustMembers[num3] = null;
					}
					ConfigurationProfileV2.Save();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			ImGui.SameLine(0f, 2f);
			ImGui.SetItemAllowOverlap();
			Vector4 vector = member.Role switch
			{
				Enums.TrustRole.DPS => ImGuiHelper.RoleDPSColor, 
				Enums.TrustRole.Healer => ImGuiHelper.RoleHealerColor, 
				Enums.TrustRole.Tank => ImGuiHelper.RoleTankColor, 
				Enums.TrustRole.AllRounder => ImGuiHelper.RoleAllRounderColor, 
				_ => Vector4.One, 
			};
			ImGui.TextColored(ref vector, ImU8String.op_Implicit(member.Name));
			if (member.Level != 0)
			{
				ImGui.SameLine(0f, 2f);
				ImGuiEx.TextV((member.Level < member.LevelCap) ? ImGuiHelper.White : ImGuiHelper.MaxLevelColor, "\ue06a" + member.Level.ToString().ReplaceByChar(Digits.Normal, Digits.GameFont));
			}
			ImGui.NextColumn();
		}
	}

	private static void ItemClicked((Classes.PathAction, int) item)
	{
		if (item.Item2 == AutoDuty.Plugin.indexer || item.Item1.Name.StartsWith("<--", StringComparison.InvariantCultureIgnoreCase))
		{
			AutoDuty.Plugin.indexer = -1;
			AutoDuty.Plugin.mainListClicked = false;
		}
		else
		{
			AutoDuty.Plugin.indexer = item.Item2;
			AutoDuty.Plugin.mainListClicked = true;
		}
	}

	internal static void PathsUpdated()
	{
		DutySelected = null;
	}
}
