using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Gui.Toast;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using Microsoft.Extensions.Logging;
using Questionable.Data;
using Questionable.Domain;
using Questionable.Functions;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Utils;

namespace Questionable.Controller.GameUi;

internal sealed class DialogueChoiceHandler : IDisposable
{
	private sealed record DialogueChoiceInfo(Quest? Quest, DialogueChoice DialogueChoice);

	private readonly IAddonLifecycle _addonLifecycle;

	private readonly IGameGuiAdapter _gameGui;

	private readonly QuestController _questController;

	private readonly QuestFunctions _questFunctions;

	private readonly QuestRegistry _questRegistry;

	private readonly QuestData _questData;

	private readonly AetheryteFunctions _aetheryteFunctions;

	private readonly TerritoryData _territoryData;

	private readonly IClientState _clientState;

	private readonly ITargetManager _targetManager;

	private readonly ExcelFunctions _excelFunctions;

	private readonly DialogueReferenceResolver _dialogueReferenceResolver;

	private readonly TravelDestinationResolver _travelDestinationResolver;

	private readonly Configuration _configuration;

	private readonly IChatGui _chatGui;

	private readonly IToastGui _toastGui;

	private readonly ILogger<DialogueChoiceHandler> _logger;

	private readonly IDataManager _dataManager;

	internal static readonly string[] yesNoArray = new string[2] { "yes", "no" };

	private bool ShouldHandleUiInteractions
	{
		get
		{
			if (!_questController.IsRunning)
			{
				return _territoryData.IsQuestBattleInstance(_clientState.TerritoryType);
			}
			return true;
		}
	}

	[GeneratedRegex("^TEXT_.*?_\\d{5}_Q\\d")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.42308")]
	private static Regex PromptRegex => <RegexGenerator_g>FF909AF37F4C319C8940E7DA0E71D9E470824ECE485FE299B23B08984F5D534F6__PromptRegex_0.Instance;

	[GeneratedRegex("^TEXT_.*?_\\d{5}_A\\d")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.42308")]
	private static Regex AnswerRegex => <RegexGenerator_g>FF909AF37F4C319C8940E7DA0E71D9E470824ECE485FE299B23B08984F5D534F6__AnswerRegex_1.Instance;

	public DialogueChoiceHandler(IAddonLifecycle addonLifecycle, IGameGuiAdapter gameGui, QuestController questController, QuestFunctions questFunctions, QuestRegistry questRegistry, QuestData questData, AetheryteFunctions aetheryteFunctions, TerritoryData territoryData, IClientState clientState, ITargetManager targetManager, ExcelFunctions excelFunctions, Configuration configuration, IChatGui chatGui, IToastGui toastGui, DialogueReferenceResolver dialogueReferenceResolver, TravelDestinationResolver travelDestinationResolver, IDataManager dataManager, ILogger<DialogueChoiceHandler> logger)
	{
		//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b0: Expected Obj, but got Unknown
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Expected Obj, but got Unknown
		//IL_00e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ea: Expected Obj, but got Unknown
		_addonLifecycle = addonLifecycle;
		_gameGui = gameGui;
		_questController = questController;
		_questFunctions = questFunctions;
		_questRegistry = questRegistry;
		_questData = questData;
		_aetheryteFunctions = aetheryteFunctions;
		_territoryData = territoryData;
		_clientState = clientState;
		_targetManager = targetManager;
		_excelFunctions = excelFunctions;
		_configuration = configuration;
		_chatGui = chatGui;
		_toastGui = toastGui;
		_dialogueReferenceResolver = dialogueReferenceResolver;
		_travelDestinationResolver = travelDestinationResolver;
		_logger = logger;
		_dataManager = dataManager;
		_addonLifecycle.RegisterListener((AddonEvent)1, "SelectString", (AddonEventDelegate)SelectStringPostSetup);
		_addonLifecycle.RegisterListener((AddonEvent)1, "CutSceneSelectString", (AddonEventDelegate)CutsceneSelectStringPostSetup);
		_addonLifecycle.RegisterListener((AddonEvent)1, "SelectIconString", (AddonEventDelegate)SelectIconStringPostSetup);
	}

	public void Dispose()
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Expected Obj, but got Unknown
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Expected Obj, but got Unknown
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected Obj, but got Unknown
		_addonLifecycle.UnregisterListener((AddonEvent)1, "SelectIconString", (AddonEventDelegate)SelectIconStringPostSetup);
		_addonLifecycle.UnregisterListener((AddonEvent)1, "CutSceneSelectString", (AddonEventDelegate)CutsceneSelectStringPostSetup);
		_addonLifecycle.UnregisterListener((AddonEvent)1, "SelectString", (AddonEventDelegate)SelectStringPostSetup);
	}

	private unsafe void SelectStringPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		if (ShouldHandleUiInteractions)
		{
			HandleSelectString((AddonSelectString*)args.Addon.Address, checkAllSteps: false);
		}
	}

	private unsafe void CutsceneSelectStringPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		if (ShouldHandleUiInteractions)
		{
			HandleCutsceneSelectString((AddonCutSceneSelectString*)args.Addon.Address, checkAllSteps: false);
		}
	}

	private unsafe void SelectIconStringPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		if (ShouldHandleUiInteractions)
		{
			HandleSelectIconString((AddonSelectIconString*)args.Addon.Address, checkAllSteps: false);
		}
	}

	public unsafe void CheckExisting()
	{
		if (_gameGui.TryGetAddonByName<AddonSelectString>("SelectString", out AddonSelectString* addon))
		{
			_logger.LogInformation("SelectString window is open");
			HandleSelectString(addon, checkAllSteps: true);
		}
		if (_gameGui.TryGetAddonByName<AddonCutSceneSelectString>("CutSceneSelectString", out AddonCutSceneSelectString* addon2))
		{
			_logger.LogInformation("CutSceneSelectString window is open");
			HandleCutsceneSelectString(addon2, checkAllSteps: true);
		}
		if (_gameGui.TryGetAddonByName<AddonSelectIconString>("SelectIconString", out AddonSelectIconString* addon3))
		{
			_logger.LogInformation("SelectIconString window is open");
			HandleSelectIconString(addon3, checkAllSteps: true);
		}
	}

	private unsafe void HandleSelectString(AddonSelectString* addonSelectString, bool checkAllSteps)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		string text = AtkValueAdapter.ReadString(((AtkUnitBase)(&((AddonSelectString)addonSelectString).AtkUnitBase)).AtkValues[2]);
		if (text == null)
		{
			return;
		}
		List<string> answers = new AddonMaster.SelectString(addonSelectString).Entries.Select((AddonMaster.SelectString.Entry x) => x.Text).ToList();
		int? num = HandleListChoice(text, answers, checkAllSteps) ?? HandleInstanceListChoice(text);
		if (num.HasValue)
		{
			_logger.LogInformation("Using choice {Choice} for list prompt '{Prompt}'", num, text);
			if (!_configuration.General.DontSkipCutscenes)
			{
				((AtkUnitBase)(&((AddonSelectString)addonSelectString).AtkUnitBase)).FireCallbackInt(num.Value);
			}
		}
	}

	private unsafe void HandleCutsceneSelectString(AddonCutSceneSelectString* addonCutSceneSelectString, bool checkAllSteps)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		string text = AtkValueAdapter.ReadString(((AtkUnitBase)(&((AddonCutSceneSelectString)addonCutSceneSelectString).AtkUnitBase)).AtkValues[2]);
		if (text != null)
		{
			List<string> list = new List<string>();
			for (int i = 5; i < ((AtkUnitBase)(&((AddonCutSceneSelectString)addonCutSceneSelectString).AtkUnitBase)).AtkValuesCount; i++)
			{
				list.Add(AtkValueAdapter.ReadString(((AtkUnitBase)(&((AddonCutSceneSelectString)addonCutSceneSelectString).AtkUnitBase)).AtkValues[i]));
			}
			int? num = HandleListChoice(text, list, checkAllSteps);
			if (num.HasValue && !_configuration.General.DontSkipCutscenes)
			{
				((AtkUnitBase)(&((AddonCutSceneSelectString)addonCutSceneSelectString).AtkUnitBase)).FireCallbackInt(num.Value);
			}
		}
	}

	private unsafe void HandleSelectIconString(AddonSelectIconString* addonSelectIconString, bool checkAllSteps)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		string text = AtkValueAdapter.ReadString(((AtkUnitBase)(&((AddonSelectIconString)addonSelectIconString).AtkUnitBase)).AtkValues[3]);
		if (string.IsNullOrEmpty(text))
		{
			text = null;
		}
		List<string> choices = GetChoices(addonSelectIconString);
		int? num = HandleListChoice(text, choices, checkAllSteps);
		if (num.HasValue)
		{
			_logger.LogInformation("Using choice {Choice} for list prompt '{Prompt}'", num, text);
			if (!_configuration.General.DontSkipCutscenes)
			{
				((AtkUnitBase)(&((AddonSelectIconString)addonSelectIconString).AtkUnitBase)).FireCallbackInt(num.Value);
			}
			return;
		}
		string text2 = AtkValueAdapter.ReadString(*((AddonSelectIconString)addonSelectIconString).AtkValues);
		QuestController.QuestProgress startedQuest = _questController.StartedQuest;
		if (startedQuest != null && (text == null || text2 != null))
		{
			_logger.LogInformation("Checking if current quest {Name} is on the list", startedQuest.Quest.Info.Name);
			if (CheckQuestSelection(addonSelectIconString, startedQuest.Quest, choices))
			{
				return;
			}
			QuestStep questStep = startedQuest.Quest.FindSequence(startedQuest.Sequence)?.FindStep(startedQuest.Step);
			if (questStep != null && questStep.InteractionType == EInteractionType.AcceptQuest && (object)questStep.PickUpQuestId != null && _questRegistry.TryGetQuest(questStep.PickUpQuestId, out Quest quest))
			{
				_logger.LogInformation("Checking if current picked-up {Name} is on the list", quest.Info.Name);
				if (CheckQuestSelection(addonSelectIconString, quest, choices))
				{
					return;
				}
			}
		}
		QuestController.QuestProgress nextQuest = _questController.NextQuest;
		if (nextQuest != null && (text == null || text2 != null))
		{
			_logger.LogInformation("Checking if next quest {Name} is on the list", nextQuest.Quest.Info.Name);
			CheckQuestSelection(addonSelectIconString, nextQuest.Quest, choices);
		}
	}

	private unsafe bool CheckQuestSelection(AddonSelectIconString* addonSelectIconString, Quest quest, List<string?> answers)
	{
		string questName = quest.Info.Name;
		int num = answers.FindIndex((string? x) => GameFunctions.GameStringEquals(questName, x));
		if (num >= 0)
		{
			_logger.LogInformation("Selecting quest {QuestName}", questName);
			((AtkUnitBase)(&((AddonSelectIconString)addonSelectIconString).AtkUnitBase)).FireCallbackInt(num);
			return true;
		}
		return false;
	}

	public unsafe static List<string?> GetChoices(AddonSelectIconString* addonSelectIconString)
	{
		return new AddonMaster.SelectIconString(addonSelectIconString).Entries.Select((AddonMaster.SelectIconString.Entry x) => x.Text).ToList();
	}

	private unsafe int? HandleListChoice(string? actualPrompt, List<string?> answers, bool checkAllSteps)
	{
		List<DialogueChoiceInfo> list = new List<DialogueChoiceInfo>();
		QuestController.QuestProgress questProgress = _questController.SimulatedQuest ?? _questController.GatheringQuest ?? _questController.StartedQuest;
		if (questProgress != null)
		{
			Quest quest = questProgress.Quest;
			bool flag = false;
			List<EAetheryteLocation> source = new List<EAetheryteLocation>();
			if (checkAllSteps)
			{
				QuestSequence? questSequence = quest.FindSequence(questProgress.Sequence);
				IEnumerable<DialogueChoice> enumerable = questSequence?.Steps.SelectMany((QuestStep x) => x.DialogueChoices);
				if (enumerable != null)
				{
					list.AddRange(enumerable.Select((DialogueChoice x) => new DialogueChoiceInfo(quest, x)));
				}
				flag = questSequence?.Steps.Any((QuestStep x) => x.InteractionType == EInteractionType.UnlockTaxiStand) ?? false;
				source = questSequence?.Steps.Where((QuestStep x) => x != null && x.InteractionType == EInteractionType.RegisterFreeOrFavoredAetheryte && x.Aetheryte.HasValue).Select((QuestStep x) => x.Aetheryte.Value).ToList() ?? new List<EAetheryteLocation>();
			}
			else
			{
				QuestStep questStep = null;
				if (_territoryData.IsQuestBattleInstance(_clientState.TerritoryType))
				{
					questStep = quest.FindSequence(questProgress.Sequence)?.Steps.FirstOrDefault((QuestStep x) => x.InteractionType == EInteractionType.SinglePlayerDuty);
				}
				if (questStep == null)
				{
					questStep = quest.FindSequence(questProgress.Sequence)?.FindStep(questProgress.Step);
				}
				if (questStep == null)
				{
					_logger.LogDebug("Ignoring current quest dialogue choices, no active step");
				}
				else
				{
					list.AddRange(questStep.DialogueChoices.Select((DialogueChoice x) => new DialogueChoiceInfo(quest, x)));
					if (questStep.PurchaseMenu != null)
					{
						list.Add(new DialogueChoiceInfo(quest, new DialogueChoice
						{
							Type = EDialogChoiceType.List,
							ExcelSheet = questStep.PurchaseMenu.ExcelSheet,
							Prompt = null,
							Answer = questStep.PurchaseMenu.Key
						}));
					}
					if (questStep != null && questStep.InteractionType == EInteractionType.RegisterFreeOrFavoredAetheryte)
					{
						EAetheryteLocation? aetheryte = questStep.Aetheryte;
						if (aetheryte.HasValue)
						{
							EAetheryteLocation valueOrDefault = aetheryte.GetValueOrDefault();
							int num = 1;
							List<EAetheryteLocation> list2 = new List<EAetheryteLocation>(num);
							CollectionsMarshal.SetCount(list2, num);
							CollectionsMarshal.AsSpan(list2)[0] = valueOrDefault;
							source = list2;
						}
					}
					flag = questStep.InteractionType == EInteractionType.UnlockTaxiStand;
				}
			}
			if (flag)
			{
				_logger.LogInformation("Adding chocobo taxi stand unlock dialogue choices");
				list.Add(new DialogueChoiceInfo(quest, new DialogueChoice
				{
					Type = EDialogChoiceType.List,
					ExcelSheet = "transport/ChocoboTaxiStand",
					Prompt = ExcelRef.FromKey("TEXT_CHOCOBOTAXISTAND_00000_Q1_000_1"),
					Answer = ExcelRef.FromKey("TEXT_CHOCOBOTAXISTAND_00000_A1_000_3")
				}));
			}
			if (source.Any((EAetheryteLocation x) => _aetheryteFunctions.CanRegisterFreeOrFavoriteAetheryte(x) == AetheryteRegistrationResult.SecurityTokenFreeDestinationAvailable))
			{
				_logger.LogInformation("Adding security token aetheryte unlock dialogue choice");
				list.Add(new DialogueChoiceInfo(quest, new DialogueChoice
				{
					Type = EDialogChoiceType.List,
					ExcelSheet = "transport/Aetheryte",
					Prompt = ExcelRef.FromKey("TEXT_AETHERYTE_MAINMENU_TITLE"),
					PromptIsRegularExpression = true,
					Answer = ExcelRef.FromKey("TEXT_AETHERYTE_REGISTER_TOKEN_FAVORITE"),
					AnswerIsRegularExpression = true
				}));
			}
			else if (source.Any((EAetheryteLocation x) => _aetheryteFunctions.CanRegisterFreeOrFavoriteAetheryte(x) == AetheryteRegistrationResult.FavoredDestinationAvailable))
			{
				_logger.LogInformation("Adding favored aetheryte unlock dialogue choice");
				list.Add(new DialogueChoiceInfo(quest, new DialogueChoice
				{
					Type = EDialogChoiceType.List,
					ExcelSheet = "transport/Aetheryte",
					Prompt = ExcelRef.FromKey("TEXT_AETHERYTE_MAINMENU_TITLE"),
					PromptIsRegularExpression = true,
					Answer = ExcelRef.FromKey("TEXT_AETHERYTE_REGISTER_FAVORITE"),
					AnswerIsRegularExpression = true
				}));
			}
			ushort? num2 = _travelDestinationResolver.FindTargetTerritoryFromQuestStep(questProgress);
			if (num2.HasValue)
			{
				foreach (string answer in answers)
				{
					if (answer != null && _travelDestinationResolver.TryFindWarp(num2.Value, answer, out uint? warpId, out string warpText))
					{
						_logger.LogInformation("Adding warp {Id}, {Prompt}", warpId, warpText);
						list.Add(new DialogueChoiceInfo(quest, new DialogueChoice
						{
							Type = EDialogChoiceType.List,
							ExcelSheet = null,
							Prompt = null,
							Answer = ExcelRef.FromSheetValue(warpText)
						}));
					}
				}
			}
		}
		else
		{
			_logger.LogDebug("Ignoring current quest dialogue choices, no active quest");
		}
		IGameObject target = _targetManager.Target;
		if (target != null)
		{
			foreach (IQuestInfo item in from x in _questData.GetAllByIssuerDataId(GameFunctions.GetBaseID(target))
				where x.QuestId is QuestId
				select x)
			{
				if (!_questFunctions.IsReadyToAcceptQuest(item.QuestId) || !_questRegistry.TryGetQuest(item.QuestId, out Quest knownQuest))
				{
					continue;
				}
				List<DialogueChoice> list3 = knownQuest.FindSequence(0)?.Steps.SelectMany((QuestStep x) => x.DialogueChoices).ToList();
				if (list3 != null && list3.Count > 0)
				{
					_logger.LogInformation("Adding {Count} dialogue choices from not accepted quest {QuestName}", list3.Count, item.Name);
					ReportPrompts(knownQuest);
					list.AddRange(list3.Select((DialogueChoice x) => new DialogueChoiceInfo(knownQuest, x)));
				}
			}
		}
		if (list.Count == 0)
		{
			_logger.LogDebug("No dialogue choices to check");
			ReportPrompts(questProgress?.Quest);
			return null;
		}
		foreach (var (quest3, dialogueChoice2) in list)
		{
			if (dialogueChoice2.Type != EDialogChoiceType.List)
			{
				continue;
			}
			if (dialogueChoice2.SpecialCondition == "NoDutyActions")
			{
				try
				{
					if (((RaptureHotbarModule)RaptureHotbarModule.Instance()).DutyActionsPresent)
					{
						_logger.LogInformation("NoDutyActions: actions present, skipping dialogue choice");
						continue;
					}
				}
				catch (Exception exception)
				{
					_logger.LogError(exception, "Failed to check for duty actions");
					continue;
				}
			}
			if (dialogueChoice2.Answer == null)
			{
				_logger.LogDebug("Ignoring entry in DialogueChoices, no answer");
				continue;
			}
			if (dialogueChoice2.DataId.HasValue && dialogueChoice2.DataId != GameFunctions.GetBaseID(_targetManager.Target))
			{
				_logger.LogDebug("Skipping entry in DialogueChoice expecting target dataId {ExpectedDataId}, actual target is {ActualTargetId}", dialogueChoice2.DataId, GameFunctions.GetBaseID(_targetManager.Target));
				continue;
			}
			StringOrRegex stringOrRegex = _dialogueReferenceResolver.Resolve(quest3, dialogueChoice2.ExcelSheet, dialogueChoice2.Prompt, dialogueChoice2.PromptIsRegularExpression);
			StringOrRegex stringOrRegex2 = _dialogueReferenceResolver.Resolve(quest3, dialogueChoice2.ExcelSheet, dialogueChoice2.Answer, dialogueChoice2.AnswerIsRegularExpression);
			if (actualPrompt == null && stringOrRegex != null)
			{
				_logger.LogInformation("Unexpected excelPrompt: {ExcelPrompt}", stringOrRegex);
				continue;
			}
			if (actualPrompt != null && (stringOrRegex == null || !DialogueReferenceResolver.IsMatch(actualPrompt, stringOrRegex)))
			{
				_logger.LogInformation("Unexpected excelPrompt: {ExcelPrompt}, actualPrompt: {ActualPrompt}", stringOrRegex, actualPrompt);
				continue;
			}
			string text = stringOrRegex2?.GetString();
			if (text != null && text.Contains("\\<click>"))
			{
				stringOrRegex2 = new StringOrRegex(text.Replace("\\<click>", "<click>"));
			}
			for (int num3 = 0; num3 < answers.Count; num3++)
			{
				_logger.LogDebug("Checking if {ActualAnswer} == {ExpectedAnswer}", answers[num3], stringOrRegex2);
				if (!DialogueReferenceResolver.IsMatch(answers[num3], stringOrRegex2))
				{
					continue;
				}
				string text2 = $"Question: '{actualPrompt}', {(_configuration.General.DontSkipCutscenes ? "scripted:" : "answering")} '{answers[num3]}'";
				if (_configuration.General.DontSkipCutscenes && !_configuration.General.DontShowAnswerSuggestions)
				{
					_toastGui.ShowQuest(text2, (QuestToastOptions)null);
				}
				_chatGui.Print(text2, CommandHandler.MessageTag, (ushort?)(ushort)576);
				_logger.LogInformation("Returning {Index}: '{Answer}' for '{Prompt}'", num3, answers[num3], actualPrompt);
				if (quest3?.Id is SatisfactionSupplyNpcId)
				{
					if (_questController.GatheringQuest == null || _questController.GatheringQuest.Sequence == byte.MaxValue)
					{
						return null;
					}
					_questController.GatheringQuest.SetSequence(1);
					_questController.StartGatheringQuest("SatisfactionSupply turn in");
				}
				return num3;
			}
		}
		_logger.LogInformation("No matching answer found for {Prompt}.", actualPrompt);
		return null;
	}

	private void ReportPrompts(Quest? currentQuest)
	{
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0093: Unknown result type (might be due to invalid IL or missing references)
		//IL_0097: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_012c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0131: Unknown result type (might be due to invalid IL or missing references)
		//IL_0111: Unknown result type (might be due to invalid IL or missing references)
		//IL_0116: Unknown result type (might be due to invalid IL or missing references)
		//IL_019b: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dc: Unknown result type (might be due to invalid IL or missing references)
		if (_questController.AutomationType != QuestController.EAutomationType.Automatic || currentQuest == null)
		{
			return;
		}
		Nullable rowOrDefault = _dataManager.GetExcelSheet<Quest>((Nullable)null, (string)null).GetRowOrDefault((uint)(currentQuest.Id.Value + 65536));
		if (!rowOrDefault.HasValue)
		{
			return;
		}
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(7, 2);
		defaultInterpolatedStringHandler.AppendLiteral("quest/");
		defaultInterpolatedStringHandler.AppendFormatted(currentQuest.Id.Value / 100, "000");
		defaultInterpolatedStringHandler.AppendLiteral("/");
		Quest value = rowOrDefault.Value;
		defaultInterpolatedStringHandler.AppendFormatted<ReadOnlySeString>(value.Id);
		string text = defaultInterpolatedStringHandler.ToStringAndClear();
		IDataManager dataManager = _dataManager;
		string text2 = text;
		ExcelSheet<QuestDialogueText> excelSheet = dataManager.GetExcelSheet<QuestDialogueText>((Nullable)null, text2);
		string text3 = string.Empty;
		Enumerator<QuestDialogueText> enumerator = excelSheet.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				QuestDialogueText text4 = enumerator.Current;
				Regex promptRegex = PromptRegex;
				ReadOnlySeString val = text4.Key;
				if (promptRegex.IsMatch(val.ToMacroString()))
				{
					val = text4.Key;
					text3 = val.ToMacroString();
				}
				Regex answerRegex = AnswerRegex;
				val = text4.Key;
				if (answerRegex.IsMatch(val.ToMacroString()))
				{
					if (yesNoArray.Any((string s) =>
					{
						//IL_0007: Unknown result type (might be due to invalid IL or missing references)
						//IL_000c: Unknown result type (might be due to invalid IL or missing references)
						ReadOnlySeString value2 = text4.Value;
						return s.EqualsIgnoreCase(value2.ToMacroString());
					}))
					{
						_logger.LogDebug("{\"Prompt\":\"" + text3 + "\",\"Yes\":true,\"Type\":\"YesNo\"}");
						continue;
					}
					ILogger<DialogueChoiceHandler> logger = _logger;
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler2 = new DefaultInterpolatedStringHandler(40, 3);
					val = text4.Value;
					defaultInterpolatedStringHandler2.AppendFormatted(val.ToMacroString());
					defaultInterpolatedStringHandler2.AppendLiteral(" {\"Prompt\":\"");
					defaultInterpolatedStringHandler2.AppendFormatted(text3);
					defaultInterpolatedStringHandler2.AppendLiteral("\",\"Answer\":\"");
					val = text4.Key;
					defaultInterpolatedStringHandler2.AppendFormatted(val.ToMacroString());
					defaultInterpolatedStringHandler2.AppendLiteral("\",\"Type\":\"List\"}");
					logger.LogDebug(defaultInterpolatedStringHandler2.ToStringAndClear());
				}
			}
		}
		finally
		{
			((IDisposable)enumerator/*cast due to constrained. prefix*/).Dispose();
		}
	}

	private int? HandleInstanceListChoice(string? actualPrompt)
	{
		string b = _excelFunctions.GetDialogueTextByRowId("Addon", 2090u, isRegex: false).GetString();
		if (GameFunctions.GameStringEquals(actualPrompt, b))
		{
			_logger.LogInformation("Selecting no prefered instance as answer for '{Prompt}'", actualPrompt);
			return 0;
		}
		return null;
	}
}
