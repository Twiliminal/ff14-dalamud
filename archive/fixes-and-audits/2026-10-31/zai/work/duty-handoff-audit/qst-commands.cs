using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ECommons;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.Logging;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Shared;
using Questionable.Data;
using Questionable.Domain;
using Questionable.Functions;
using Questionable.Model.Questing;
using Questionable.Utils;
using Questionable.Windows;

namespace Questionable.Controller;

internal sealed class CommandHandler : IDisposable
{
	public const ushort TagColor = 576;

	public static readonly string MessageTag = "QST v" + typeof(QuestionablePlugin).Assembly.GetName().Version.ToString(4);

	private readonly IChatGui _chatGui;

	private readonly IClientState _clientState;

	private readonly ICommandManager _commandManager;

	private readonly Configuration _configuration;

	private readonly ConfigWindow _configWindow;

	private readonly IDataManager _dataManager;

	private readonly DebugOverlay _debugOverlay;

	private readonly GameFunctions _gameFunctions;

	private readonly JournalProgressWindow _journalProgressWindow;

	private readonly MovementController _movementController;

	private readonly OneTimeSetupWindow _oneTimeSetupWindow;

	private readonly PriorityWindow _priorityWindow;

	private readonly QuestController _questController;

	private readonly QuestFunctions _questFunctions;

	private readonly QuestRegistry _questRegistry;

	private readonly QuestSelectionWindow _questSelectionWindow;

	private readonly QuestValidationWindow _questValidationWindow;

	private readonly QuestWindow _questWindow;

	private readonly QuestData _questData;

	private readonly TerritoryData _territoryData;

	private readonly ITargetManager _targetManager;

	private readonly ILogger<CommandHandler> _logger;

	private IReadOnlyList<uint> _previouslyUnlockedUnlockLinks = Array.Empty<uint>();

	public CommandHandler(ICommandManager commandManager, IChatGui chatGui, QuestController questController, MovementController movementController, QuestRegistry questRegistry, ConfigWindow configWindow, DebugOverlay debugOverlay, OneTimeSetupWindow oneTimeSetupWindow, QuestWindow questWindow, QuestSelectionWindow questSelectionWindow, JournalProgressWindow journalProgressWindow, PriorityWindow priorityWindow, QuestValidationWindow questValidationWindow, ITargetManager targetManager, QuestFunctions questFunctions, GameFunctions gameFunctions, IDataManager dataManager, IClientState clientState, Configuration configuration, QuestData questData, TerritoryData territoryData, ILogger<CommandHandler> logger)
	{
		//IL_00cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d5: Expected Obj, but got Unknown
		//IL_00e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Expected Obj, but got Unknown
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Expected Obj, but got Unknown
		//IL_01c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cd: Expected Obj, but got Unknown
		//IL_01c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d9: Expected Obj, but got Unknown
		_commandManager = commandManager;
		_chatGui = chatGui;
		_questController = questController;
		_movementController = movementController;
		_questRegistry = questRegistry;
		_configWindow = configWindow;
		_debugOverlay = debugOverlay;
		_oneTimeSetupWindow = oneTimeSetupWindow;
		_questWindow = questWindow;
		_questSelectionWindow = questSelectionWindow;
		_journalProgressWindow = journalProgressWindow;
		_priorityWindow = priorityWindow;
		_questValidationWindow = questValidationWindow;
		_targetManager = targetManager;
		_questFunctions = questFunctions;
		_gameFunctions = gameFunctions;
		_dataManager = dataManager;
		_clientState = clientState;
		_configuration = configuration;
		_questData = questData;
		_territoryData = territoryData;
		_logger = logger;
		_clientState.Logout += OnLogout;
		ICommandManager commandManager2 = _commandManager;
		CommandInfo val = new CommandInfo((HandlerDelegate)ProcessCommand);
		string separator = Environment.NewLine + "\t";
		InlineArray6<string> buffer = default;
		buffer[0] = LocalizeShortcut._L("Opens the Questing window");
		buffer[1] = LocalizeShortcut._L("/qst help - displays simplified commands");
		buffer[2] = LocalizeShortcut._L("/qst help-all - displays all available commands");
		buffer[3] = LocalizeShortcut._L("/qst config - opens the configuration window");
		buffer[4] = LocalizeShortcut._L("/qst start - starts doing quests");
		buffer[5] = LocalizeShortcut._L("/qst stop - stops doing quests");
		val.HelpMessage = string.Join(separator, (ReadOnlySpan<string?>)buffer);
		commandManager2.AddHandler("/qst", val);
		_commandManager.AddHandler("/qst@", new CommandInfo((HandlerDelegate)ProcessDebugCommand)
		{
			ShowInHelp = false
		});
	}

	public void Dispose()
	{
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Expected Obj, but got Unknown
		_commandManager.RemoveHandler("/qst@");
		_commandManager.RemoveHandler("/qst");
		_clientState.Logout -= OnLogout;
	}

	private void ProcessCommand(string command, string arguments)
	{
		//IL_0a71: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ab0: Unknown result type (might be due to invalid IL or missing references)
		if (OpenSetupIfNeeded(arguments))
		{
			return;
		}
		string[] array = arguments.Split(' ');
		switch (array[0])
		{
		case "h":
		case "help":
			_chatGui.Print(LocalizeShortcut._L("Available commands:"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst - toggles the Questing window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst help - displays simplified commands"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst help-all - displays all available commands"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst config - opens the configuration window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst start - starts doing quests"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst stop - stops doing quests"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst reload - reload all quest data"), MessageTag, (ushort?)(ushort)576);
			break;
		case "ha":
		case "help-all":
			_chatGui.Print(LocalizeShortcut._L("Available commands:"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst - toggles the Questing window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst help - displays simplified commands"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst help-all - displays all available commands"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst config - opens the configuration window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst start - starts doing quests"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst stop - stops doing quests"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst reload - reload all quest data"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst do <questId> - highlights the specified quest in the debug overlay (requires debug overlay to be enabled)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst do - clears the highlighted quest in the debug overlay (requires debug overlay to be enabled)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst next <questId> - sets the next quest to do (or clears it if no questId is specified)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst sim <questId> [sequence] [step] - simulates the specified quest (or clears it if no questId is specified)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst which - shows all quests starting with your selected target"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst zone - shows all quests starting in the current zone (only includes quests with a known quest path, and currently visible unaccepted quests)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst journal - toggles the Journal Progress window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst priority - toggles the Priority window"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst cleanup - adds every quest you already have open to the priority list, finished ones first"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst mountid - prints information about your current mount"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst handle-interrupt - makes Questionable handle queued interrupts immediately (useful if you manually start combat)"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst clearlog - clears QuestCompletionLog.json"), MessageTag, (ushort?)(ushort)576);
			_chatGui.Print(LocalizeShortcut._L("/qst redeem - Redeem all reward items in inventory"), MessageTag, (ushort?)(ushort)576);
			break;
		case "c":
		case "config":
			_configWindow.ToggleOrUncollapse();
			break;
		case "start":
			_questWindow.IsOpenAndUncollapsed = true;
			_questController.Start(LocalizeShortcut._L("Start command"));
			break;
		case "stop":
			_movementController.Stop();
			_questController.Stop(LocalizeShortcut._L("Stop command"));
			break;
		case "reload":
			_questWindow.Reload();
			break;
		case "do":
			ConfigureDebugOverlay(array.Skip(1).ToArray());
			break;
		case "next":
			SetNextQuest(array.Skip(1).ToArray());
			break;
		case "sim":
			SetSimulatedQuest(array.Skip(1).ToArray());
			break;
		case "which":
			_questSelectionWindow.OpenForTarget(_targetManager.Target, GameFunctions.GetBaseID(_targetManager.Target));
			break;
		case "z":
		case "zone":
			if (array.Length < 2)
			{
				_questSelectionWindow.OpenForCurrentZone();
			}
			else
			{
				_questSelectionWindow.OpenForZone(uint.Parse(array.Skip(1).First(), CultureInfo.InvariantCulture));
			}
			break;
		case "j":
		case "journal":
			_journalProgressWindow.ToggleOrUncollapse();
			break;
		case "p":
		case "priority":
			_priorityWindow.ToggleOrUncollapse();
			break;
		case "cleanup":
			CleanUpOpenQuests();
			break;
		case "mountid":
			PrintMountId();
			break;
		case "handle-interrupt":
			_questController.InterruptQueueWithCombat();
			break;
		case "validation":
			_questValidationWindow.ToggleOrUncollapse();
			break;
		case "d2qwh":
			if (array.Length >= 2)
			{
				string text2 = D2QW(array.Skip(1).ToArray(), High: true);
				ImGui.SetClipboardText(ImU8String.op_Implicit(text2));
				_chatGui.Print(text2, (string)null, (ushort?)null);
			}
			break;
		case "d2qwl":
			if (array.Length >= 2)
			{
				string text = D2QW(array.Skip(1).ToArray());
				ImGui.SetClipboardText(ImU8String.op_Implicit(text));
				_chatGui.Print(text, (string)null, (ushort?)null);
			}
			break;
		case "gen":
			_questRegistry.OpenEditor();
			break;
		case "clearlog":
			LogQuestCompletion.ClearQuestCompletions();
			_chatGui.PrintError(LocalizeShortcut._L("Completions log has been cleared"), (string)null, (ushort?)null);
			break;
		case "@debugmode":
			_configuration.Advanced.Debug = !_configuration.Advanced.Debug;
			_configuration.Save();
			break;
		case "rewards":
		{
			ushort value = 2772;
			if (array.Length > 1)
			{
				value = ushort.Parse(array[1], CultureInfo.InvariantCulture);
			}
			if (_questData.TryGetQuestInfo(new QuestId(value), out IQuestInfo questInfo) && questInfo is QuestInfo questInfo2)
			{
				IEnumerable<string> enumerable = from x in questInfo2.ItemRewards.Concat(questInfo2.TripleTriadCardRewards)
					select x.ToString();
				if (enumerable.ToArray().Length != 0)
				{
					_chatGui.Print(string.Join(',', enumerable) ?? "", MessageTag, (ushort?)(ushort)576);
					break;
				}
			}
			_chatGui.Print("no results", MessageTag, (ushort?)(ushort)576);
			break;
		}
		case "tname":
			if (array.Length != 1)
			{
				uint territoryId = uint.Parse(array[1], CultureInfo.InvariantCulture);
				_chatGui.Print(TerritoryData.GetNameAndId(territoryId) ?? "", (string)null, (ushort?)null);
			}
			break;
		case "titlebarpill":
			_configuration.General.TitleBarPillCenter = !_configuration.General.TitleBarPillCenter;
			_configuration.Save();
			break;
		case "redeem":
		{
			bool flag = false;
			if (array.Length > 1 && array[1].EqualsIgnoreCaseAny("dry"))
			{
				flag = true;
			}
			if (_questController.IsRunning)
			{
				_chatGui.PrintError("Busy!", MessageTag, (ushort?)(ushort)576);
				break;
			}
			RedeemRewardItems.ResetAttemptedItems();
			List<ITask> list = RedeemRewardItems.CreateRedeemTasks(_questData, _dataManager, overrideConfig: true);
			if (list.Count == 0)
			{
				_chatGui.Print("Nothing to redeem.", MessageTag, (ushort?)(ushort)576);
				break;
			}
			if (!flag)
			{
				foreach (ITask item in list)
				{
					_questController.UnsafeEnqueueManualTask(item);
				}
			}
			_chatGui.Print($"Redeeming {list.Count - 1} item{((list.Count != 2) ? "s" : "")}", MessageTag, (ushort?)(ushort)576);
			if (flag)
			{
				foreach (ITask item2 in list)
				{
					if (item2 is RedeemRewardItems.Task task)
					{
						_chatGui.Print(task.ItemReward.Name, MessageTag, (ushort?)(ushort)576);
					}
				}
			}
			_logger.LogInformation("Tasks created by /qst redeem: {Tasks}", string.Join(", ", list.Select((ITask x) => x.ToString())));
			break;
		}
		case "":
			_questWindow.ToggleOrUncollapse();
			break;
		default:
			_chatGui.PrintError(LocalizeShortcut._LF("Unknown subcommand {0}", array[0]), MessageTag, (ushort?)(ushort)576);
			break;
		}
	}

	private static string D2QW(string[] parts, bool High = false)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < parts.Length; i++)
		{
			QuestWorkValue questWorkValue = new QuestWorkValue(byte.Parse(parts[i].RemoveOtherChars("0123456789"), CultureInfo.InvariantCulture));
			string item = $" {{\"{(High ? "High" : "Low")}\": {(High ? questWorkValue.High : questWorkValue.Low)}}}";
			if (!list.Contains(item))
			{
				list.Add(item);
			}
		}
		return list.Join(",");
	}

	private unsafe void ProcessDebugCommand(string command, string arguments)
	{
		//IL_02b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0187: Unknown result type (might be due to invalid IL or missing references)
		//IL_018c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		//IL_0195: Unknown result type (might be due to invalid IL or missing references)
		//IL_019a: Unknown result type (might be due to invalid IL or missing references)
		//IL_019f: Unknown result type (might be due to invalid IL or missing references)
		//IL_02d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b9: Unknown result type (might be due to invalid IL or missing references)
		if (OpenSetupIfNeeded(arguments))
		{
			return;
		}
		switch (arguments.Split(' ')[0])
		{
		case "unlock-links":
		{
			IReadOnlyList<uint> unlockLinks = _gameFunctions.GetUnlockLinks();
			if (unlockLinks != null)
			{
				_chatGui.Print(LocalizeShortcut._LF("Saved {0} unlock links to log.", unlockLinks.Count), MessageTag, (ushort?)(ushort)576);
				List<uint> list3 = unlockLinks.Except(_previouslyUnlockedUnlockLinks).ToList();
				if (_previouslyUnlockedUnlockLinks.Count > 0 && list3.Count > 0)
				{
					_chatGui.Print(LocalizeShortcut._LF("New unlock links: {0}", string.Join(", ", list3)), MessageTag, (ushort?)(ushort)576);
				}
				_previouslyUnlockedUnlockLinks = unlockLinks;
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._L("Could not query unlock links."), MessageTag, (ushort?)(ushort)576);
			}
			break;
		}
		case "taxi":
		{
			List<string> list2 = new List<string>();
			ExcelSheet<ChocoboTaxiStand> excelSheet = _dataManager.GetExcelSheet<ChocoboTaxiStand>((Nullable)null, (string)null);
			UIState* ptr = UIState.Instance();
			for (byte b2 = 0; b2 < ((UIState)ptr).UnlockedChocoboTaxiStands.Length * 8; b2++)
			{
				if (!((UIState)ptr).IsChocoboTaxiStandUnlocked((uint)b2) && excelSheet.HasRow((uint)(b2 + 1179648)))
				{
					ChocoboTaxiStand row = excelSheet.GetRow((uint)(b2 + 1179648));
					if (row.TargetLocations[0].RowId >= 2)
					{
						list2.Add($"{row.PlaceName} ({b2})");
					}
				}
			}
			_chatGui.Print(LocalizeShortcut._L("Locked taxi stands:"), MessageTag, (ushort?)(ushort)576);
			{
				foreach (string item in list2)
				{
					_chatGui.Print(LocalizeShortcut._LF("- {0}", item), MessageTag, (ushort?)(ushort)576);
				}
				break;
			}
		}
		case "festivals":
		{
			List<string> list = new List<string>();
			for (byte b = 0; b < 4; b++)
			{
				Festival val = ((GameMain)GameMain.Instance()).ActiveFestivals[b];
				if (val.Id != 0)
				{
					list.Add($"{val.Id}({val.Phase})");
				}
			}
			_chatGui.Print(LocalizeShortcut._LF("Active festivals: {0}", string.Join(", ", list)), MessageTag, (ushort?)(ushort)576);
			break;
		}
		case "loc":
			_configuration.Advanced.DebugLocalisation = !_configuration.Advanced.DebugLocalisation;
			_configuration.Save();
			_chatGui.Print(LocalizeShortcut._L("This setting takes effect after the plugin is reloaded."), (string)null, (ushort?)null);
			break;
		}
	}

	private bool OpenSetupIfNeeded(string arguments)
	{
		if (!_configuration.IsPluginSetupComplete())
		{
			if (string.IsNullOrEmpty(arguments))
			{
				_oneTimeSetupWindow.IsOpenAndUncollapsed = true;
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._L("Please complete the one-time setup first."), MessageTag, (ushort?)(ushort)576);
			}
			return true;
		}
		return false;
	}

	private void ConfigureDebugOverlay(string[] arguments)
	{
		ElementId elementId;
		if (!((Window)_debugOverlay).DrawConditions())
		{
			_chatGui.PrintError(LocalizeShortcut._L("You don't have the debug overlay enabled."), MessageTag, (ushort?)(ushort)576);
		}
		else if (arguments.Length >= 1 && ElementId.TryFromString(arguments[0], out elementId) && elementId != null)
		{
			if (_questRegistry.TryGetQuest(elementId, out Quest quest))
			{
				_debugOverlay.HighlightedQuest = quest.Id;
				_chatGui.Print(LocalizeShortcut._LF("Set highlighted quest to {0} ({1}).", elementId, quest.Info.Name), MessageTag, (ushort?)(ushort)576);
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._LF("Unknown quest {0}.", elementId), MessageTag, (ushort?)(ushort)576);
			}
		}
		else
		{
			_debugOverlay.HighlightedQuest = null;
			_chatGui.Print(LocalizeShortcut._L("Cleared highlighted quest."), MessageTag, (ushort?)(ushort)576);
		}
	}

	private void SetNextQuest(string[] arguments)
	{
		if (arguments.Length >= 1 && ElementId.TryFromString(arguments[0], out ElementId elementId) && elementId != null)
		{
			var (flag, array) = _questFunctions.IsQuestLocked(elementId);
			Quest quest;
			if (flag)
			{
				_chatGui.PrintError(LocalizeShortcut._LF("Quest {0} is locked.", elementId) + ((array != null) ? string.Join(',', array) : ""), MessageTag, (ushort?)(ushort)576);
			}
			else if (_questRegistry.TryGetQuest(elementId, out quest))
			{
				_questController.SetNextQuest(quest);
				_chatGui.Print(LocalizeShortcut._LF("Set next quest to {0} ({1}).", elementId, quest.Info.Name) + ((array != null) ? string.Join(',', array) : ""), MessageTag, (ushort?)(ushort)576);
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._LF("Unknown quest {0}.", elementId) + ((array != null) ? string.Join(',', array) : ""), MessageTag, (ushort?)(ushort)576);
			}
		}
		else
		{
			_questController.SetNextQuest(null);
			_chatGui.Print(LocalizeShortcut._L("Cleared next quest."), MessageTag, (ushort?)(ushort)576);
		}
	}

	private void SetSimulatedQuest(string[] arguments)
	{
		if (arguments.Length >= 1 && ElementId.TryFromString(arguments[0], out ElementId elementId) && elementId != null)
		{
			if (_questRegistry.TryGetQuest(elementId, out Quest quest))
			{
				byte sequence = 0;
				int step = 0;
				if (arguments.Length >= 2 && byte.TryParse(arguments[1], out var result))
				{
					QuestSequence questSequence = quest.FindSequence(result);
					if (questSequence != null)
					{
						sequence = questSequence.Sequence;
						if (arguments.Length >= 3 && int.TryParse(arguments[2], out var result2) && questSequence.FindStep(result2) != null)
						{
							step = result2;
						}
					}
				}
				_questController.SimulateQuest(quest, sequence, step);
				_chatGui.Print(LocalizeShortcut._LF("Simulating quest {0} ({1}).", elementId, quest.Info.Name), MessageTag, (ushort?)(ushort)576);
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._LF("Unknown quest {0}.", elementId), MessageTag, (ushort?)(ushort)576);
			}
		}
		else
		{
			_questController.StopSimulate();
			_chatGui.Print(LocalizeShortcut._L("Cleared simulated quest."), MessageTag, (ushort?)(ushort)576);
		}
	}

	private void CleanUpOpenQuests()
	{
		IReadOnlyList<Quest> readOnlyList = _questController.QueueOpenQuests();
		if (readOnlyList.Count == 0)
		{
			_chatGui.Print(LocalizeShortcut._L("No open quests to clean up."), MessageTag, (ushort?)(ushort)576);
			return;
		}
		_chatGui.Print(LocalizeShortcut._LF("Added {0} open quest(s) to the priority list:", readOnlyList.Count) + " " + string.Join(", ", readOnlyList.Select((Quest x) => x.Info.Name)), MessageTag, (ushort?)(ushort)576);
	}

	private void PrintMountId()
	{
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0063: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		ushort? mountId = GameFunctions.GetMountId();
		if (mountId.HasValue)
		{
			Nullable rowOrDefault = _dataManager.GetExcelSheet<Mount>((Nullable)null, (string)null).GetRowOrDefault((uint)mountId.Value);
			IChatGui chatGui = _chatGui;
			object[] array = new object[3] { mountId, null, null };
			object obj;
			Mount valueOrDefault;
			if (!rowOrDefault.HasValue)
			{
				obj = null;
			}
			else
			{
				valueOrDefault = rowOrDefault.GetValueOrDefault();
				obj = ((object)valueOrDefault.Singular/*cast due to constrained. prefix*/).ToString();
			}
			if (obj == null)
			{
				obj = "";
			}
			array[1] = obj;
			short? num;
			if (!rowOrDefault.HasValue)
			{
				num = null;
			}
			else
			{
				valueOrDefault = rowOrDefault.GetValueOrDefault();
				num = valueOrDefault.Order;
			}
			array[2] = ((num == -1) ? "No" : "Yes");
			chatGui.Print(LocalizeShortcut._LF("Mount ID: {0}, Name: {1}, Obtainable: {2}", array), MessageTag, (ushort?)(ushort)576);
		}
		else
		{
			_chatGui.Print(LocalizeShortcut._L("You are not mounted."), MessageTag, (ushort?)(ushort)576);
		}
	}

	private void OnLogout(int type, int code)
	{
		_previouslyUnlockedUnlockLinks = Array.Empty<uint>();
	}
}
