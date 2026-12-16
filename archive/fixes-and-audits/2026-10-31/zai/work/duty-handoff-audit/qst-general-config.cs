using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.ImGuiMethods;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Questionable.Controller;
using Questionable.Data;
using Questionable.External;
using Questionable.Model.Common;
using Questionable.Utils;
using Questionable.Windows.Common.Ui;

namespace Questionable.Windows.ConfigComponents;

internal sealed class GeneralConfigComponent : ConfigComponent
{
	private readonly QuestRegistry _questRegistry;

	private readonly TerritoryData _territoryData;

	private readonly Lazy<List<Job>> _sortedClassJobs;

	private readonly Lazy<(uint[] Ids, string[] Names)> _mounts;

	private readonly Lazy<(Job[] Ids, string[] Names)> _classJobs;

	private readonly Lazy<(Job[] Ids, string[] Names)> _craftJobs;

	private readonly Lazy<(Job[] Ids, string[] Names)> _gatherJobs;

	private string _mountSearchString = string.Empty;

	private string _langSearchString = string.Empty;

	private static string[] GrandCompanyNames => new string[4]
	{
		LocalizeShortcut._L("Auto"),
		LocalizeShortcut._L("Maelstrom"),
		LocalizeShortcut._L("Twin Adder"),
		LocalizeShortcut._L("Immortal Flames")
	};

	public GeneralConfigComponent(IDalamudPluginInterface pluginInterface, Configuration configuration, IDataManager dataManager, ClassJobUtils classJobUtils, QuestRegistry questRegistry, TerritoryData territoryData)
		: base(pluginInterface, configuration)
	{
		GeneralConfigComponent generalConfigComponent = this;
		_questRegistry = questRegistry;
		_territoryData = territoryData;
		_sortedClassJobs = new Lazy<List<Job>>(() => classJobUtils.SortedClassJobs.Select(((Job ClassJob, int Category) x) => x.ClassJob).ToList());
		_mounts = new Lazy<(uint[], string[])>(() => BuildMounts(dataManager));
		_classJobs = new Lazy<(Job[], string[])>(() => generalConfigComponent.BuildJobList(from x in Enum.GetValues<Job>()
			where x != Job.ADV && !x.IsCrafter() && !x.IsGatherer() && !x.IsClass()
			select x, prependDefault: true));
		_craftJobs = new Lazy<(Job[], string[])>(() => generalConfigComponent.BuildJobList(from x in Enum.GetValues<Job>()
			where x != Job.ADV && x.IsCrafter()
			select x, prependDefault: false));
		_gatherJobs = new Lazy<(Job[], string[])>(() => generalConfigComponent.BuildJobList(from x in Enum.GetValues<Job>()
			where x == Job.MIN || x == Job.BTN
			select x, prependDefault: false));
	}

	private static (uint[] Ids, string[] Names) BuildMounts(IDataManager dataManager)
	{
		List<(uint, string)> source = (from x in ((IEnumerable<Mount>)dataManager.GetExcelSheet<Mount>((Nullable)null, (string)null)).Where((Mount x) => x.RowId != 0 && x.Icon > 0).Select((Mount x) =>
			{
				//IL_0009: Unknown result type (might be due to invalid IL or missing references)
				//IL_000e: Unknown result type (might be due to invalid IL or missing references)
				return (MountId: x.RowId, Name: ((object)x.Singular/*cast due to constrained. prefix*/).ToString());
			})
			where !string.IsNullOrEmpty(x.Name)
			select x).OrderBy(((uint MountId, string Name) x) => x.Name, StringComparer.Ordinal).ToList();
		List<uint> list = new List<uint>();
		list.Add(0u);
		list.AddRange(source.Select(((uint MountId, string Name) x) => x.MountId));
		uint[] item = list.ToArray();
		List<string> list2 = new List<string>();
		list2.Add(LocalizeShortcut._L("Mount Roulette"));
		list2.AddRange(source.Select(((uint MountId, string Name) x) => x.Name));
		string[] item2 = list2.ToArray();
		return (Ids: item, Names: item2);
	}

	private (Job[] Ids, string[] Names) BuildJobList(IEnumerable<Job> source, bool prependDefault)
	{
		List<Job> sorted = _sortedClassJobs.Value;
		List<Job> list = source.OrderBy((Job x) => sorted.IndexOf(x)).ToList();
		if (prependDefault)
		{
			Job job = Job.ADV;
			List<Job> list2 = list;
			int num = 0;
			Job[] array = new Job[1 + list2.Count];
			array[num] = job;
			num++;
			Span<Job> span = CollectionsMarshal.AsSpan(list2);
			span.CopyTo(new Span<Job>(array).Slice(num, span.Length));
			num += span.Length;
			List<string> list3 = new List<string>();
			list3.Add(LocalizeShortcut._L("Auto (highest level/item level)"));
			list3.AddRange(list.Select((Job x) => x.ToFriendlyString()));
			string[] item = list3.ToArray();
			return (Ids: array, Names: item);
		}
		return (Ids: list.ToArray(), Names: list.Select((Job x) => x.ToFriendlyString()).ToArray());
	}

	public override void DrawTab()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0782: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ab: Expected I4, but got Unknown
		//IL_02cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a92: Unknown result type (might be due to invalid IL or missing references)
		//IL_07fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_07af: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b3b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0841: Unknown result type (might be due to invalid IL or missing references)
		//IL_07c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b82: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ae6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0888: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bad: Unknown result type (might be due to invalid IL or missing references)
		//IL_08cf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bc4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0916: Unknown result type (might be due to invalid IL or missing references)
		//IL_051e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0597: Unknown result type (might be due to invalid IL or missing references)
		//IL_059e: Unknown result type (might be due to invalid IL or missing references)
		//IL_052f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0534: Unknown result type (might be due to invalid IL or missing references)
		//IL_04fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cce: Unknown result type (might be due to invalid IL or missing references)
		//IL_0be6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0beb: Unknown result type (might be due to invalid IL or missing references)
		//IL_097d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0952: Unknown result type (might be due to invalid IL or missing references)
		//IL_0545: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bfc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c15: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c33: Unknown result type (might be due to invalid IL or missing references)
		//IL_09c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d46: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cfb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d00: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a0b: Unknown result type (might be due to invalid IL or missing references)
		//IL_067e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0609: Unknown result type (might be due to invalid IL or missing references)
		//IL_060e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d11: Unknown result type (might be due to invalid IL or missing references)
		//IL_061f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0638: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c72: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c77: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c87: Unknown result type (might be due to invalid IL or missing references)
		//IL_06ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_06f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_0702: Unknown result type (might be due to invalid IL or missing references)
		//IL_071b: Unknown result type (might be due to invalid IL or missing references)
		TabItemDisposable val = ImRaii.TabItem(ImU8String.op_Implicit(LocalizeShortcut._L("General") + "###General"));
		try
		{
			if (!val)
			{
				return;
			}
			Vector2 windowContentRegionMax = ImGui.GetWindowContentRegionMax();
			TextWrapDisposable val2 = ImRaii.TextWrapPos(windowContentRegionMax.X);
			try
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal)
				{
					{
						"en",
						LocalizeShortcut._L("English")
					},
					{
						"ja-jp",
						LocalizeShortcut._L("Japanese")
					},
					{
						"zh-cn",
						LocalizeShortcut._L("Chinese (Simplified)")
					},
					{
						"zh-tw",
						LocalizeShortcut._L("Chinese (Traditional)")
					},
					{
						"ko",
						LocalizeShortcut._L("Korean") + " (WIP)"
					}
				};
				string selected = Configuration.General.Language;
				if (ImGuiComponentsLocal.DrawSearchableCombo(LocalizeShortcut._L("Language"), dictionary.Keys.ToArray(), dictionary.Values.ToArray(), Configuration.General.Language, ref _langSearchString, ref selected, labelAsPreview: false, "/_/Questionable/Windows/ConfigComponents/GeneralConfigComponent.cs", 97))
				{
					string language = Configuration.General.Language;
					Configuration.General.Language = selected;
					Save();
					if (language != Configuration.General.Language)
					{
						DalamudInitializer.SetupI18N(Configuration.General.Language);
					}
				}
				if (QstWidgets.SectionHeader(LocalizeShortcut._L("Preferences"), "Preferences", null, defaultOpen: false))
				{
					ECombatModule refConfigField = Configuration.General.CombatModule;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					if (ImGuiEx.EnumCombo(LocalizeShortcut._L("Preferred Combat Module"), ref refConfigField))
					{
						Configuration.General.CombatModule = refConfigField;
						Save();
					}
					(uint[] Ids, string[] Names) value = _mounts.Value;
					uint[] item = value.Ids;
					string[] item2 = value.Names;
					uint selected2 = Configuration.General.MountId;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					if (ImGuiComponentsLocal.DrawSearchableCombo(LocalizeShortcut._L("Preferred Mount"), item, item2, Configuration.General.MountId, ref _mountSearchString, ref selected2, labelAsPreview: false, "/_/Questionable/Windows/ConfigComponents/GeneralConfigComponent.cs", 120))
					{
						Configuration.General.MountId = selected2;
						Save();
					}
					int num = (int)Configuration.General.GrandCompany;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					if (ImGui.Combo(ImU8String.op_Implicit(LocalizeShortcut._L("Preferred Grand Company")), ref num, (ReadOnlySpan<string>)GrandCompanyNames, GrandCompanyNames.Length))
					{
						Configuration.General.GrandCompany = (GrandCompany)(byte)num;
						Save();
					}
					var (values, labels) = _classJobs.Value;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					DrawComboOption(LocalizeShortcut._L("Preferred Combat Job"), values, labels, () => Configuration.General.CombatJob, (Job v) =>
					{
						Configuration.General.CombatJob = v;
					});
					var (values2, labels2) = _craftJobs.Value;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					DrawComboOption(LocalizeShortcut._L("Preferred Crafting Job"), values2, labels2, () => Configuration.General.CraftingJob, (Job v) =>
					{
						Configuration.General.CraftingJob = v;
					});
					var (values3, labels3) = _gatherJobs.Value;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					DrawComboOption(LocalizeShortcut._L("Preferred Gathering Job"), values3, labels3, () => Configuration.General.GatheringJob, (Job v) =>
					{
						Configuration.General.GatheringJob = v;
					});
					ImGui.BeginGroup();
					DisabledDisposable val3 = ImRaii.Disabled(!StylistIpc.IsInstalled);
					try
					{
						EGearsetUpdateSource refConfigField2 = Configuration.General.GearsetUpdateSource;
						ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
						if (ImGuiEx.EnumCombo(LocalizeShortcut._L("Preferred Gear Upgrade Source"), ref refConfigField2))
						{
							Configuration.General.GearsetUpdateSource = refConfigField2;
							Save();
						}
						if (!StylistIpc.IsInstalled && refConfigField2 == EGearsetUpdateSource.Stylist)
						{
							Svc.Chat.Print(LocalizeShortcut._L("You've set Stylist to manage equipped gear, but it is not installed. Resetting to Vanilla."), CommandHandler.MessageTag, (ushort?)(ushort)576);
							Configuration.General.GearsetUpdateSource = EGearsetUpdateSource.Vanilla;
							Save();
						}
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
					ImGui.EndGroup();
					if (!StylistIpc.IsInstalled && ImGui.IsItemHovered())
					{
						ImGui.SetTooltip(ImU8String.op_Implicit(LocalizeShortcut._L("Stylist is not installed.")));
					}
					ImGui.Spacing();
					ImGui.Separator();
					ImGui.Spacing();
					ImGui.TextDisabled(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61530)));
					if (ImGui.IsItemHovered())
					{
						TooltipDisposable val4 = ImRaii.Tooltip();
						try
						{
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("These settings take effect after the plugin is reloaded.")));
						}
						finally
						{
							val4.Dispose();
						}
					}
					string chocoboName = Configuration.General.ChocoboName;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					string text = NameGenerator.GenerateFirstName(num == 0);
					if (ImGui.InputTextEx(ImU8String.op_Implicit(LocalizeShortcut._L("Chocobo name")), ImU8String.op_Implicit(text), ref chocoboName, 20, default(Vector2), (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
					{
						Configuration.General.ChocoboName = chocoboName;
					}
					if (ImGui.IsItemDeactivatedAfterEdit())
					{
						if (string.IsNullOrWhiteSpace(Configuration.General.ChocoboName))
						{
							Configuration.General.ChocoboName = text;
						}
						Save();
					}
					if (ImGui.IsItemHovered())
					{
						TooltipDisposable val5 = ImRaii.Tooltip();
						try
						{
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("The name to give your chocobo during the \"My Little Chocobo\" quest.")));
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Generates a random name if invalid or left blank.")));
						}
						finally
						{
							val5.Dispose();
						}
					}
					string displayName = Configuration.General.DisplayName;
					ImGui.SetNextItemWidth(windowContentRegionMax.X / 2f);
					if (ImGui.InputText(ImU8String.op_Implicit(LocalizeShortcut._L("Display name")), ref displayName, 20, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
					{
						Configuration.General.DisplayName = displayName;
					}
					if (ImGui.IsItemDeactivatedAfterEdit())
					{
						if (string.IsNullOrWhiteSpace(Configuration.General.DisplayName))
						{
							Configuration.General.DisplayName = LocalizeShortcut._L("Anonymous");
						}
						Save();
					}
					if (ImGui.IsItemHovered())
					{
						TooltipDisposable val6 = ImRaii.Tooltip();
						try
						{
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("The name associated with submissions to help with QST's development.")));
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Defaults to \"Anonymous\" if left blank.")));
						}
						finally
						{
							val6.Dispose();
						}
					}
				}
				IndentDisposable val7;
				if (QstWidgets.SectionHeader(LocalizeShortcut._L("UI"), "UI", null, defaultOpen: false))
				{
					val7 = ImRaii.PushIndent(1, true);
					try
					{
						bool useQuestionableTheme = Configuration.General.UseQuestionableTheme;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Use Questionable theme")), ref useQuestionableTheme))
						{
							Configuration.General.UseQuestionableTheme = useQuestionableTheme;
							Save();
						}
						if (ImGui.IsItemHovered())
						{
							TooltipDisposable val8 = ImRaii.Tooltip();
							try
							{
								ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("When disabled, Questionable's windows use your Dalamud style/theme instead.")));
							}
							finally
							{
								val8.Dispose();
							}
						}
						bool useEscToCancelQuesting = Configuration.General.UseEscToCancelQuesting;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Use ESC to cancel questing/movement")), ref useEscToCancelQuesting))
						{
							Configuration.General.UseEscToCancelQuesting = useEscToCancelQuesting;
							Save();
						}
						bool showIncompleteSeasonalEvents = Configuration.General.ShowIncompleteSeasonalEvents;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Show details for incomplete seasonal events")), ref showIncompleteSeasonalEvents))
						{
							Configuration.General.ShowIncompleteSeasonalEvents = showIncompleteSeasonalEvents;
							Save();
						}
						bool questIcons = Configuration.General.QuestIcons;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Show quest icons")), ref questIcons))
						{
							Configuration.General.QuestIcons = questIcons;
							Save();
						}
						bool hideInAllInstances = Configuration.General.HideInAllInstances;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide quest window in all instanced duties")), ref hideInAllInstances))
						{
							Configuration.General.HideInAllInstances = hideInAllInstances;
							Save();
						}
						bool hideSponsorButton = Configuration.General.HideSponsorButton;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide Sponsor button")), ref hideSponsorButton))
						{
							Configuration.General.HideSponsorButton = hideSponsorButton;
							Save();
						}
						if (ImGui.IsItemHovered())
						{
							ImGui.SetTooltip(ImU8String.op_Implicit(LocalizeShortcut._L("Takes effect next time the plugin is loaded")));
						}
						bool hideRemainingTasks = Configuration.General.HideRemainingTasks;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide remaining tasks")), ref hideRemainingTasks))
						{
							Configuration.General.HideRemainingTasks = hideRemainingTasks;
							Save();
						}
						bool hidePatch = Configuration.General.HidePatch;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide quest patch badge")), ref hidePatch))
						{
							Configuration.General.HidePatch = hidePatch;
							Save();
						}
						bool hideQuestStartedJob = Configuration.General.HideQuestStartedJob;
						if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide which job a quest was started with")), ref hideQuestStartedJob))
						{
							Configuration.General.HideQuestStartedJob = hideQuestStartedJob;
							Save();
						}
					}
					finally
					{
						((IDisposable)val7)?.Dispose();
					}
				}
				if (!QstWidgets.SectionHeader(LocalizeShortcut._L("Questing"), "Questing", null, defaultOpen: false))
				{
					return;
				}
				val7 = ImRaii.PushIndent(1, true);
				try
				{
					bool configureTextAdvance = Configuration.General.ConfigureTextAdvance;
					if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Automatically configure TextAdvance with the recommended settings")), ref configureTextAdvance))
					{
						Configuration.General.ConfigureTextAdvance = configureTextAdvance;
						Save();
					}
					if (configureTextAdvance)
					{
						bool dontSkipCutscenes = Configuration.General.DontSkipCutscenes;
						IndentDisposable val9 = ImRaii.PushIndent(1, true);
						try
						{
							if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("but don't skip cutscenes or dialogue")), ref dontSkipCutscenes))
							{
								Configuration.General.DontSkipCutscenes = dontSkipCutscenes;
								Save();
							}
						}
						finally
						{
							((IDisposable)val9)?.Dispose();
						}
					}
					bool dontShowAnswerSuggestions = Configuration.General.DontShowAnswerSuggestions;
					if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Hide dialogue answer suggestions/notifications")), ref dontShowAnswerSuggestions))
					{
						Configuration.General.DontShowAnswerSuggestions = dontShowAnswerSuggestions;
						Save();
					}
					bool skipLowPriorityDuties = Configuration.General.SkipLowPriorityDuties;
					if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Unlock certain optional dungeons and raids (instead of waiting for completion)")), ref skipLowPriorityDuties))
					{
						Configuration.General.SkipLowPriorityDuties = skipLowPriorityDuties;
						Save();
					}
					ImGui.SameLine();
					FontDisposable val10 = ImRaii.PushFont(UiBuilder.IconFont, true);
					try
					{
						ImGui.TextDisabled(ImU8String.op_Implicit(FontAwesomeExtensions.ToIconString((FontAwesomeIcon)61530)));
					}
					finally
					{
						((IDisposable)val10)?.Dispose();
					}
					if (ImGui.IsItemHovered())
					{
						TooltipDisposable val11 = ImRaii.Tooltip();
						try
						{
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Questionable automatically picks up some optional quests (e.g. for aether currents, or the ARR alliance raids).")));
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("If this setting is enabled, Questionable will continue with other quests, instead of waiting for manual completion of the duty.")));
							ImGui.Separator();
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("This affects the following dungeons and raids:")));
							foreach (var lowPriorityContentFinderConditionQuest in _questRegistry.LowPriorityContentFinderConditionQuests)
							{
								if (_territoryData.TryGetContentFinderCondition(lowPriorityContentFinderConditionQuest.ContentFinderConditionId, out TerritoryData.ContentFinderConditionData contentFinderConditionData))
								{
									ImU8String val12 = new ImU8String(0, 1);
									val12.AppendFormatted<string>(contentFinderConditionData.Name);
									ImGui.BulletText(val12);
								}
							}
						}
						finally
						{
							val11.Dispose();
						}
					}
					bool useTickets = Configuration.General.UseTickets;
					if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Use aetheryte tickets where available")), ref useTickets))
					{
						Configuration.General.UseTickets = useTickets;
						Save();
					}
					if (ImGui.IsItemHovered())
					{
						TooltipDisposable val13 = ImRaii.Tooltip();
						try
						{
							ImGui.Text(ImU8String.op_Implicit(LocalizeShortcut._L("Ideally this should be set in the in-game Teleport settings, but is provided here for convenience.")));
						}
						finally
						{
							val13.Dispose();
						}
					}
					bool sameJobThroughoutQuest = Configuration.General.SameJobThroughoutQuest;
					if (ImGui.Checkbox(ImU8String.op_Implicit(LocalizeShortcut._L("Before each Interact, switch to the job a quest was accepted with")), ref sameJobThroughoutQuest))
					{
						Configuration.General.SameJobThroughoutQuest = sameJobThroughoutQuest;
						Save();
					}
				}
				finally
				{
					((IDisposable)val7)?.Dispose();
				}
			}
			finally
			{
				((IDisposable)val2)?.Dispose();
			}
		}
		finally
		{
			val.Dispose();
		}
	}
}
