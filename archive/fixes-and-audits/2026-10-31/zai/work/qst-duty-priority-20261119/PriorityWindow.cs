using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Humanizer;
using Lumina.Excel.Sheets;
using Questionable.Controller;
using Questionable.Data;
using Questionable.Domain;
using Questionable.Functions;
using Questionable.Model.Questing;
using Questionable.Utils;
using Questionable.Windows.Common;
using Questionable.Windows.Common.Ui;
using Questionable.Windows.JournalComponents;
using Questionable.Windows.QuestComponents;
using Questionable.Windows.Utils;

namespace Questionable.Windows;

internal sealed class PriorityWindow : LWindow
{
	private const string ClipboardPrefix = "qst:priority:";

	private const string LegacyClipboardPrefix = "qst:v1:";

	private const char ClipboardSeparator = ';';

	private const string JobQuestsPresetName = "Job Quests";

	private readonly IChatGui _chatGui;

	private readonly Configuration _configuration;

	private readonly IDalamudPluginInterface _pluginInterface;

	private readonly QuestController _questController;

	private readonly QuestData _questData;

	private readonly QuestFunctions _questFunctions;

	private readonly QuestRegistry _questRegistry;

	private readonly QuestSelector _questSelector;

	private readonly QuestTooltipComponent _questTooltipComponent;

	private readonly UiUtils _uiUtils;

	private readonly QuestJournalUtils _questJournalUtils;

	private Dictionary<string, List<ElementId>>? _builtInPresets;

	private ElementId? _draggedItem;

	private Job? _lastKnownJob;

	private string _presetName = string.Empty;

	private string? _selectedPresetName;

	public PriorityWindow(QuestController questController, QuestFunctions questFunctions, QuestSelector questSelector, QuestTooltipComponent questTooltipComponent, UiUtils uiUtils, IChatGui chatGui, QuestRegistry questRegistry, IDalamudPluginInterface pluginInterface, Configuration configuration, QuestData questData, QuestJournalUtils questJournalUtils)
		: base(LocalizeShortcut._L("Priority Quests") + "###QuestionableQuestPriority", (ImGuiWindowFlags)0)
	{
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_013a: Unknown result type (might be due to invalid IL or missing references)
		PriorityWindow priorityWindow = this;
		_questController = questController;
		_questFunctions = questFunctions;
		_questSelector = questSelector;
		_questTooltipComponent = questTooltipComponent;
		_uiUtils = uiUtils;
		_chatGui = chatGui;
		_questRegistry = questRegistry;
		_pluginInterface = pluginInterface;
		_configuration = configuration;
		_questData = questData;
		_questJournalUtils = questJournalUtils;
		_questSelector.SuggestionPredicate = (Quest quest) => !quest.Info.IsMainScenarioQuest && !questFunctions.IsQuestUnobtainable(quest.Id) && questController.PriorityManager.Quests.All((Quest x) => x.Id != quest.Id);
		_questSelector.DefaultPredicate = (Quest quest) => questFunctions.IsQuestAccepted(quest.Id);
		_questSelector.QuestSelected = (Quest quest) =>
		{
			priorityWindow._questController.PriorityManager.Add(quest);
		};
		((Window)this).Size = new Vector2(400f, 400f);
		((Window)this).SizeCondition = (ImGuiCond)2;
		WindowSizeConstraints value = new WindowSizeConstraints();
		value.MinimumSize = new Vector2(400f, 30f);
		value.MaximumSize = default;
		((Window)this).SizeConstraints = value;
	}

	public unsafe override void DrawContent()
	{
		//IL_0125: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0343: Unknown result type (might be due to invalid IL or missing references)
		Job currentClassJobId = (Job)((PlayerState)PlayerState.Instance()).CurrentClassJobId;
		if (_lastKnownJob.HasValue && currentClassJobId != _lastKnownJob && _selectedPresetName == "Job Quests")
		{
			LoadPreset("Job Quests");
		}
		_lastKnownJob = currentClassJobId;
		if (QstWidgets.SectionHeader(LocalizeShortcut._L("Explanation"), "PriorityExplanation", null, defaultOpen: false))
		{
			ImGui.TextWrapped(ImU8String.op_Implicit(LocalizeShortcut._L("Questionable will generally try to do:")));
			QstWidgets.BulletTextWrapped(LocalizeShortcut._L("Priority quests added below, in order"));
			QstWidgets.BulletTextWrapped(LocalizeShortcut._L("'Priority' quests: class quests, ARR primals, ARR raids"));
			QstWidgets.BulletTextWrapped(LocalizeShortcut._L("Supported quests in your 'To-Do list' (quests from your Quest Journal that are always on-screen)"));
			QstWidgets.BulletTextWrapped(LocalizeShortcut._L("MSQ quest (if available, unless it is marked as 'ignored' in your Journal)"));
			ImGui.TextWrapped(ImU8String.op_Implicit(LocalizeShortcut._L("If you don't have any active MSQ quest and there is no Priority Quest added here, it will always try to pick up the next quest in the MSQ first.")));
		}
		DrawPresets();
		ImGui.Separator();
		ImGui.Spacing();
		ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Quests to do first:")));
		_questSelector.DrawSelection();
		DrawQuestList();
		DrawCleanUpButton();
		List<ElementId> list = ParseClipboardItems();
		DisabledDisposable val = ImRaii.Disabled(list.Count == 0);
		try
		{
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61465, LocalizeShortcut._L("Import from Clipboard"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 113))
			{
				ImportFromClipboard(list);
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		ImGui.SameLine();
		val = ImRaii.Disabled(_questController.PriorityManager.IsEmpty);
		try
		{
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61587, LocalizeShortcut._L("Export to Clipboard"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 119))
			{
				ExportToClipboard();
			}
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61452, LocalizeShortcut._L("Remove finished Quests"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 121))
			{
				_questController.PriorityManager.RemoveCompleted(_questFunctions.IsQuestFinishedForPriorityRemoval, _questFunctions.IsQuestAccepted);
			}
			ImGui.SameLine();
			DisabledDisposable val2 = ImRaii.Disabled(!ImGui.IsKeyDown((ImGuiKey)641));
			try
			{
				if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61944, LocalizeShortcut._L("Clear All"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 127))
				{
					_questController.PriorityManager.Clear();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
			if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(LocalizeShortcut._L("Hold CTRL to enable this button.")));
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private void DrawQuestList()
	{
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0556: Unknown result type (might be due to invalid IL or missing references)
		//IL_055b: Unknown result type (might be due to invalid IL or missing references)
		//IL_011b: Unknown result type (might be due to invalid IL or missing references)
		//IL_038c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0226: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ab: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_0240: Unknown result type (might be due to invalid IL or missing references)
		//IL_0245: Unknown result type (might be due to invalid IL or missing references)
		//IL_025e: Unknown result type (might be due to invalid IL or missing references)
		//IL_027e: Unknown result type (might be due to invalid IL or missing references)
		//IL_029e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_04b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_04be: Unknown result type (might be due to invalid IL or missing references)
		//IL_0210: Unknown result type (might be due to invalid IL or missing references)
		List<Quest> list = _questController.PriorityManager.Quests.ToList();
		Quest quest = null;
		Quest quest2 = null;
		int newIndex = 0;
		float x = ImGui.GetContentRegionAvail().X;
		List<(Vector2, Vector2)> list2 = new List<(Vector2, Vector2)>();
		for (int i = 0; i < list.Count; i++)
		{
			Vector2 cursorScreenPos = ImGui.GetCursorScreenPos();
			ImGuiStylePtr style = ImGui.GetStyle();
			Vector2 item = cursorScreenPos + new Vector2(0f, (0f - style.ItemSpacing.Y) / 2f);
			Quest quest3 = list[i];
			ImU8String val = new ImU8String(5, 1);
			val.AppendLiteral("Quest");
			val.AppendFormatted<ElementId>(quest3.Id);
			IdDisposable val2 = ImRaii.PushId(val, true);
			try
			{
				var (vector, val3, _) = _uiUtils.GetQuestStyle(quest3.Id);
				bool flag;
				using (_pluginInterface.UiBuilder.IconFontFixedWidthHandle.Push())
				{
					ImGui.AlignTextToFramePadding();
					ImGui.TextColored(ref vector, ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString(val3)));
					flag = ImGui.IsItemHovered();
				}
				ImGui.SameLine();
				ImGui.AlignTextToFramePadding();
				ImGui.Text(ImU8String.op_Implicit(quest3.Info.Name));
				flag |= ImGui.IsItemHovered();
				if (flag)
				{
					_questTooltipComponent.Draw(quest3.Info);
				}
				_questJournalUtils.ShowContextMenu(quest3.Info, quest3, "PriorityWindow");
				if (_questController.PriorityManager.IsAcceptOnly(quest3.Id))
				{
					bool flag2 = _questFunctions.IsQuestAccepted(quest3.Id);
					ImGui.SameLine();
					ImGui.AlignTextToFramePadding();
					using (_pluginInterface.UiBuilder.IconFontFixedWidthHandle.Push())
					{
						Vector4 vector2 = (flag2 ? QstTheme.Success : QstTheme.Accent);
						ImGui.TextColored(ref vector2, ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61468)));
					}
					if (ImGui.IsItemHovered())
					{
						ImGui.SetTooltip(ImU8String.op_Implicit(flag2 ? LocalizeShortcut._L("Accepted — completion follows the normal quest order.") : LocalizeShortcut._L("Accept only — picked up before any queued quest is completed.")));
					}
				}
				if (list.Count > 1)
				{
					FontDisposable val4 = ImRaii.PushFont(UiBuilder.IconFont, true);
					try
					{
						int num = 8;
						float x2 = ImGui.GetContentRegionAvail().X;
						style = ImGui.GetStyle();
						float num2 = x2 + style.WindowPadding.X - ImGui.CalcTextSize(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61565)), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61453)), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61508)), false, -1f).X;
						style = ImGui.GetStyle();
						float num3 = num2 - style.FramePadding.X * (float)num;
						style = ImGui.GetStyle();
						ImGui.SameLine(num3 - style.ItemSpacing.X);
					}
					finally
					{
						((IDisposable)val4)?.Dispose();
					}
					if (_draggedItem == quest3.Id)
					{
						ImGuiComponentsLocal.IconButton("##Move", (FontAwesomeIcon)61565, ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32((ImGuiCol)23)), "/_/Questionable/Windows/PriorityWindow.cs", 203);
					}
					else
					{
						ImGuiComponentsLocal.IconButton("##Move", (FontAwesomeIcon)61565, null, "/_/Questionable/Windows/PriorityWindow.cs", 207);
					}
					if (_draggedItem == null && ImGui.IsItemActive() && ImGui.IsMouseDragging((ImGuiMouseButton)0))
					{
						_draggedItem = quest3.Id;
					}
					ImGui.SameLine();
				}
				else
				{
					FontDisposable val4 = ImRaii.PushFont(UiBuilder.IconFont, true);
					try
					{
						int num4 = 6;
						float x3 = ImGui.GetContentRegionAvail().X;
						style = ImGui.GetStyle();
						float num5 = x3 + style.WindowPadding.X - ImGui.CalcTextSize(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61453)), false, -1f).X - ImGui.CalcTextSize(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61508)), false, -1f).X;
						style = ImGui.GetStyle();
						ImGui.SameLine(num5 - style.FramePadding.X * (float)num4);
					}
					finally
					{
						((IDisposable)val4)?.Dispose();
					}
				}
				if (ImGuiComponentsLocal.IconButton((FontAwesomeIcon)61508, "/_/Questionable/Windows/PriorityWindow.cs", 228))
				{
					QuestRegistry.OpenEditor(quest3.Info);
				}
				ImGui.SameLine();
				if (ImGuiComponentsLocal.IconButton($"##Remove{i}", (FontAwesomeIcon)61453, null, "/_/Questionable/Windows/PriorityWindow.cs", 232))
				{
					quest = quest3;
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
			float x4 = item.X + x;
			float y = ImGui.GetCursorScreenPos().Y;
			style = ImGui.GetStyle();
			Vector2 item2 = new Vector2(x4, y - style.ItemSpacing.Y + 2f);
			list2.Add((item, item2));
		}
		if (!ImGui.IsMouseDragging((ImGuiMouseButton)0))
		{
			_draggedItem = null;
		}
		else if (_draggedItem != null)
		{
			Quest item3 = list.Single((Quest quest4) => quest4.Id == _draggedItem);
			int num6 = list.IndexOf(item3);
			(Vector2, Vector2) tuple2 = list2[num6];
			Vector2 item4 = tuple2.Item1;
			Vector2 item5 = tuple2.Item2;
			ImDrawListPtr windowDrawList = ImGui.GetWindowDrawList();
			windowDrawList.AddRect(item4, item5, ImGui.GetColorU32(QstTheme.TextMuted), 3f, (ImDrawFlags)240);
			int num7 = list2.FindIndex(((Vector2 TopLeft, Vector2 BottomRight) tuple3) => ImGui.IsMouseHoveringRect(tuple3.TopLeft, tuple3.BottomRight, true));
			if (num7 >= 0 && num6 != num7)
			{
				quest2 = list.Single((Quest quest4) => quest4.Id == _draggedItem);
				newIndex = num7;
			}
		}
		if (quest != null)
		{
			_questController.PriorityManager.Remove(quest);
		}
		if (quest2 != null)
		{
			_questController.PriorityManager.Move(list.IndexOf(quest2), newIndex);
		}
	}

	private void DrawCleanUpButton()
	{
		//IL_00bc: Unknown result type (might be due to invalid IL or missing references)
		int num = Enumerable.Count(_questFunctions.OpenQuests, (ElementId x) => !_questController.PriorityManager.Contains(x));
		DisabledDisposable val = ImRaii.Disabled(num == 0);
		try
		{
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)62746, LocalizeShortcut._L("Clean Up"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 272))
			{
				AddOpenQuests();
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
		{
			ImGui.SetTooltip(ImU8String.op_Implicit((num == 0) ? LocalizeShortcut._L("Every open quest Questionable can continue is already in this list.") : LocalizeShortcut._LF("Add the {0} quest(s) you already have open to this list, finished ones first.", num)));
		}
	}

	private void AddOpenQuests()
	{
		IReadOnlyList<Quest> readOnlyList = _questController.QueueOpenQuests();
		_chatGui.Print((readOnlyList.Count == 0) ? LocalizeShortcut._L("No open quests to clean up.") : LocalizeShortcut._LF("Added {0} open quest(s) to the priority list.", readOnlyList.Count), CommandHandler.MessageTag, (ushort?)(ushort)576);
	}

	private static List<ElementId> ParseClipboardItems()
	{
		return DecodeQuestPriority(ImGui.GetClipboardText().Trim());
	}

	public static List<ElementId> DecodeQuestPriority(string clipboardText)
	{
		List<ElementId> list = new List<ElementId>();
		try
		{
			if (!string.IsNullOrEmpty(clipboardText))
			{
				string text = null;
				if (clipboardText.StartsWith("qst:priority:", StringComparison.InvariantCulture))
				{
					text = "qst:priority:";
				}
				else if (clipboardText.StartsWith("qst:v1:", StringComparison.InvariantCulture))
				{
					text = "qst:v1:";
				}
				if (text != null)
				{
					clipboardText = clipboardText.Substring(text.Length);
					string[] array = Encoding.UTF8.GetString(Convert.FromBase64String(clipboardText)).Split(';');
					for (int i = 0; i < array.Length; i++)
					{
						ElementId item = ElementId.FromString(array[i]);
						list.Add(item);
					}
				}
			}
		}
		catch (Exception)
		{
			list.Clear();
		}
		return list;
	}

	public string EncodeQuestPriority()
	{
		return "qst:priority:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join(';', _questController.PriorityManager.Quests.Select((Quest x) => x.Id.ToString()))));
	}

	private void ExportToClipboard()
	{
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		ImGui.SetClipboardText(ImU8String.op_Implicit(EncodeQuestPriority()));
		_chatGui.Print(LocalizeShortcut._L("Copied quests to clipboard."), CommandHandler.MessageTag, (ushort?)(ushort)576);
	}

	private void ImportFromClipboard(List<ElementId> questElements)
	{
		_questController.PriorityManager.Import(questElements);
	}

	private void DrawPresets()
	{
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f4: Unknown result type (might be due to invalid IL or missing references)
		//IL_012e: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_0157: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0400: Unknown result type (might be due to invalid IL or missing references)
		//IL_0423: Unknown result type (might be due to invalid IL or missing references)
		//IL_03df: Unknown result type (might be due to invalid IL or missing references)
		if (!QstWidgets.SectionHeader(LocalizeShortcut._L("Presets"), "Presets", null, defaultOpen: false))
		{
			return;
		}
		Dictionary<string, List<ElementId>> orCreateBuiltInPresets = GetOrCreateBuiltInPresets();
		Dictionary<string, List<string>> presets = _configuration.Priority.Presets;
		string text = ((_selectedPresetName != null) ? LocalizePresetName(_selectedPresetName) : LocalizeShortcut._L("Select a preset..."));
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
		if (ImGui.BeginCombo(ImU8String.op_Implicit("##PresetSelection"), ImU8String.op_Implicit(text), (ImGuiComboFlags)8))
		{
			if (presets.Count > 0)
			{
				ImGui.Separator();
				ImGui.TextDisabled(ImU8String.op_Implicit(LocalizeShortcut._L("Custom")));
				foreach (string key in presets.Keys)
				{
					if (ImGui.Selectable(ImU8String.op_Implicit(key), _selectedPresetName == key, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						_selectedPresetName = key;
						LoadPreset(key);
					}
				}
			}
			ImGui.TextDisabled(ImU8String.op_Implicit(LocalizeShortcut._L("Built-in")));
			foreach (string key2 in orCreateBuiltInPresets.Keys)
			{
				if (ImGui.Selectable(ImU8String.op_Implicit(LocalizePresetName(key2)), _selectedPresetName == key2, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					_selectedPresetName = key2;
					LoadPreset(key2);
				}
			}
			ImGui.EndCombo();
		}
		ImGui.TextColoredWrapped(ref QstTheme.Danger, ImU8String.op_Implicit(LocalizeShortcut._L("Selecting a preset will override your current priority list and activate the preset. You can save your current list as a preset by entering a name below and selecting Save.")));
		ImGui.Spacing();
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
		ImGui.InputTextWithHint(ImU8String.op_Implicit("##PresetName"), ImU8String.op_Implicit(LocalizeShortcut._L("Preset name...")), ref _presetName, 128, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
		bool flag = string.IsNullOrWhiteSpace(_presetName);
		bool flag2 = !flag && orCreateBuiltInPresets.ContainsKey(_presetName.Trim());
		bool flag3 = !flag && presets.ContainsKey(_presetName.Trim());
		bool isEmpty = _questController.PriorityManager.IsEmpty;
		DisabledDisposable val = ImRaii.Disabled((flag | flag2 | isEmpty) || (flag3 && !ImGui.IsKeyDown((ImGuiKey)641)));
		try
		{
			if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61639, LocalizeShortcut._L("Save Preset"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 404))
			{
				SavePreset(_presetName.Trim());
				_presetName = string.Empty;
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
		ImGui.SameLine();
		if (ImGuiComponentsLocal.IconButton((FontAwesomeIcon)61470, "/_/Questionable/Windows/PriorityWindow.cs", 411))
		{
			_builtInPresets = null;
		}
		if (_selectedPresetName != null && presets.ContainsKey(_selectedPresetName))
		{
			ImGui.SameLine();
			val = ImRaii.Disabled(!ImGui.IsKeyDown((ImGuiKey)641));
			try
			{
				if (ImGuiComponentsLocal.IconButtonWithText((FontAwesomeIcon)61944, LocalizeShortcut._L("Delete Preset"), null, null, null, null, "/_/Questionable/Windows/PriorityWindow.cs", 420))
				{
					presets.Remove(_selectedPresetName);
					_selectedPresetName = null;
					SaveConfig();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			if (ImGui.IsItemHovered((ImGuiHoveredFlags)128))
			{
				ImGui.SetTooltip(ImU8String.op_Implicit(LocalizeShortcut._L("Hold CTRL to enable this button.")));
			}
		}
		if (flag2)
		{
			ImGui.TextColored(ref QstTheme.Danger, ImU8String.op_Implicit(LocalizeShortcut._L("Cannot overwrite a built-in preset.")));
		}
		else if (flag3)
		{
			ImGui.TextColored(ref QstTheme.Amber, ImU8String.op_Implicit(LocalizeShortcut._L("Hold CTRL to overwrite existing preset.")));
		}
	}

	private Dictionary<string, List<ElementId>> GetOrCreateBuiltInPresets()
	{
		if (_builtInPresets != null)
		{
			return _builtInPresets;
		}
		List<ElementId> value = new ushort[32]
		{
			835, 903, 916, 918, 919, 920, 929, 928, 930, 931,
			932, 945, 1010, 1011, 1015, 1017, 1019, 1553, 1021, 1023,
			1024, 1025, 1026, 1027, 1028, 1029, 1030, 1031, 1032, 1033,
			1034, 1035
		}.FromNumericListOfQuests();
		List<ElementId> value2 = new ushort[9] { 152, 639, 3018, 1422, 2095, 2096, 2097, 2098, 1551 }.FromNumericListOfQuests();
		List<ElementId> value3 = new ushort[76]
		{
			434, 435, 488, 3081, 3201, 437, 489, 436, 1212, 565,
			1213, 1214, 160, 1463, 699, 3017, 1558, 1210, 1211, 1431,
			1432, 1433, 1434, 1563, 1564, 1565, 1004, 1005, 1006, 4644,
			3759, 5187, 94, 697, 1410, 764, 96, 870, 431, 921,
			1128, 1129, 1130, 1131, 1132, 1133, 1135, 430, 1208, 1209,
			1215, 1216, 1389, 1411, 1524, 1525, 1526, 1556, 1308, 705,
			1048, 1157, 1158, 1194, 1195, 1196, 1197, 1198, 1412, 1413,
			1530, 90, 1008, 1009, 1012, 433
		}.FromNumericListOfQuests();
		List<ElementId> value4 = new ushort[12]
		{
			2248, 2201, 2282, 2203, 2119, 2113, 2112, 2202, 2118, 2392,
			2386, 2402
		}.FromNumericListOfQuests();
		List<ElementId> value5 = new ushort[89]
		{
			181, 131, 219, 180, 132, 218, 182, 133, 211, 184,
			138, 205, 188, 105, 209, 193, 3, 208, 3261, 3262,
			4854, 4855, 5490, 5491, 179, 310, 312, 451, 452, 454,
			101, 102, 104, 1134, 1107, 1108, 185, 291, 292, 186,
			273, 274, 191, 271, 254, 3249, 3250, 3192, 3193, 4067,
			4068, 177, 285, 286, 183, 344, 346, 178, 532, 553,
			187, 608, 610, 189, 534, 535, 190, 575, 577, 192,
			597, 599, 2559, 2560, 2576, 2577, 4073, 4074, 4848, 4849,
			2109, 1696, 1697, 2110, 2053, 2054, 2123, 2012, 2013
		}.FromNumericListOfQuests();
		List<ElementId> value6 = new ushort[40]
		{
			2095, 2097, 2098, 1551, 2941, 3005, 2632, 2704, 2705, 2706,
			2707, 3139, 2758, 3177, 3603, 3729, 3672, 3725, 3726, 3727,
			3728, 3837, 3889, 3955, 3956, 3957, 3958, 3960, 3999, 4000,
			4001, 4002, 4079, 4175, 4523, 4715, 4815, 5008, 5239, 5460
		}.FromNumericListOfQuests();
		List<ElementId> value7 = new ushort[19]
		{
			693, 220, 687, 58, 59, 60, 694, 695, 696, 14,
			221, 443, 444, 688, 692, 15, 16, 17, 18
		}.FromNumericListOfQuests();
		string text = LocalizeShortcut._T<Addon>(2445u);
		string text2 = LocalizeShortcut._T<JournalCategory>(95u);
		List<ElementId> questsWithItemReward = _questData.GetQuestsWithItemReward(true, 5825u, 5826u, 27994u);
		List<ElementId> questsMatching = _questData.GetQuestsMatching((QuestInfo q) => _questRegistry.TryGetQuest(q.QuestId, out Quest quest) && quest.AllSteps().Any(((QuestSequence Sequence, int StepId, QuestStep Step) a) =>
		{
			ECombatItemUseCondition? eCombatItemUseCondition = a.Step.CombatItemUse?.Condition;
			return eCombatItemUseCondition.HasValue && eCombatItemUseCondition == ECombatItemUseCondition.HealthPercent;
		}), onlyAvailable: false);
		_builtInPresets = new Dictionary<string, List<ElementId>>(StringComparer.Ordinal)
		{
			["Job Quests"] = new List<ElementId>(),
			[LocalizeShortcut._T<ContentRoulette>(8u)] = new ushort[3] { 4959, 5013, 5014 }.FromNumericListOfQuests(),
			[LocalizeShortcut._L("Gil (set TextAdvance to prefer Gil sacks)")] = value,
			[LocalizeShortcut._L("Unlock all jobs")] = value5,
			[LocalizeShortcut._L("DoH/DoL unlocks")] = value2,
			[LocalizeShortcut._L("Post-ARR unlocks")] = value3,
			[LocalizeShortcut._L("Post-HW unlocks")] = value4,
			[LocalizeShortcut._T<Addon>(455u)] = value7,
			[LocalizeShortcut._T<JournalGenre>(94u)] = QuestData.DeliveryMoogleQuests.ToList(),
			[LocalizeShortcut._T<JournalCategory>(16u)] = QuestData.HardModePrimals.Cast<ElementId>().ToList(),
			[LocalizeShortcut._T<JournalCategory>(18u)] = QuestData.CrystalTowerQuests.Cast<ElementId>().ToList(),
			[LocalizeShortcut._T<Addon>(5700u)] = value6,
			[LocalizeShortcut._T<AchievementCategory>(37u) + ": " + LocalizeShortcut._T<BeastTribe>(8u).Titleize()] = QuestData.UnlockMoogleSocietyQuests.ToList(),
			[text + ": " + LocalizeShortcut._T<ExVersion>(1u)] = GetAetherCurrentQuests(397u, 398u, 399u, 400u, 401u),
			[text + ": " + LocalizeShortcut._T<ExVersion>(2u)] = GetAetherCurrentQuests(612u, 613u, 614u, 620u, 621u, 622u),
			[text + ": " + LocalizeShortcut._T<ExVersion>(3u)] = GetAetherCurrentQuests(813u, 814u, 815u, 816u, 817u, 818u),
			[text + ": " + LocalizeShortcut._T<ExVersion>(4u)] = GetAetherCurrentQuests(956u, 957u, 958u, 959u, 960u, 961u),
			[text + ": " + LocalizeShortcut._T<ExVersion>(5u)] = GetAetherCurrentQuests(1187u, 1188u, 1189u, 1190u, 1191u, 1192u),
			[text2 + ": " + LocalizeShortcut._T<Addon>(1082u)] = (from x in _questData.GetRoleQuests(Job.PLD)
				select x.QuestId).ToList(),
			[text2 + ": " + LocalizeShortcut._T<Addon>(1083u)] = (from x in _questData.GetRoleQuests(Job.WHM)
				select x.QuestId).ToList(),
			[text2 + ": " + LocalizeShortcut._T<Addon>(1084u)] = (from x in _questData.GetRoleQuests(Job.MNK)
				select x.QuestId).ToList(),
			[text2 + ": " + LocalizeShortcut._T<Addon>(1085u)] = (from x in _questData.GetRoleQuests(Job.BRD)
				select x.QuestId).ToList(),
			[text2 + ": " + LocalizeShortcut._T<Addon>(1086u)] = (from x in _questData.GetRoleQuests(Job.BLM)
				select x.QuestId).ToList(),
			[LocalizeShortcut._L("Experimental: Available quests rewarding silver/gold gil sacks")] = questsWithItemReward,
			[LocalizeShortcut._L("Experimental: Quests that require a mob to be damaged to a certain health%")] = questsMatching
		};
		return _builtInPresets;
	}

	private static string LocalizePresetName(string name)
	{
		if (name == "Job Quests")
		{
			return LocalizeShortcut._L("Job Quests");
		}
		return name;
	}

	private static List<ElementId> GetAetherCurrentQuests(params uint[] territories)
	{
		return territories.Where(QuestData.AetherCurrentQuestsByTerritory.ContainsKey).SelectMany((uint t) => QuestData.AetherCurrentQuestsByTerritory[t]).Cast<ElementId>()
			.ToList();
	}

	private void LoadPreset(string name)
	{
		_questController.PriorityManager.Clear();
		List<ElementId> value;
		if (name == "Job Quests")
		{
			_questController.PriorityManager.Import(GetCurrentJobQuests());
		}
		else if (GetOrCreateBuiltInPresets().TryGetValue(name, out value))
		{
			_questController.PriorityManager.Import(value.Where((ElementId q) => !_questFunctions.IsQuestUnobtainable(q) && !_questFunctions.IsQuestComplete(q)));
		}
		else
		{
			if (!_configuration.Priority.Presets.TryGetValue(name, out List<string> value2))
			{
				return;
			}
			List<ElementId> list = new List<ElementId>();
			foreach (string item in value2)
			{
				if (ElementId.TryFromString(item, out ElementId elementId) && elementId != null)
				{
					list.Add(elementId);
				}
			}
			_questController.PriorityManager.Import(list);
		}
	}

	private void SavePreset(string name)
	{
		List<string> value = _questController.PriorityManager.Quests.Select((Quest q) => q.Id.ToString()).ToList();
		_configuration.Priority.Presets[name] = value;
		_selectedPresetName = name;
		SaveConfig();
	}

	private unsafe List<ElementId> GetCurrentJobQuests()
	{
		Job currentClassJobId = (Job)((PlayerState)PlayerState.Instance()).CurrentClassJobId;
		if (currentClassJobId == Job.ADV)
		{
			return new List<ElementId>();
		}
		return (from x in _questRegistry.GetKnownClassJobQuests(currentClassJobId, includeRoleQuests: false)
			select x.QuestId).ToList();
	}

	private void SaveConfig()
	{
		_pluginInterface.SavePluginConfig((IPluginConfiguration)(object)_configuration);
	}
}
