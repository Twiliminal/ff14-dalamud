using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Gui.Toast;
using Dalamud.Plugin.Services;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.Logging;
using Questionable.Data;
using Questionable.Domain;
using Questionable.External;
using Questionable.Functions;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Utils;

namespace Questionable.Controller.GameUi;

internal sealed class YesNoChoiceHandler : IDisposable
{
	private readonly IAddonLifecycle _addonLifecycle;

	private readonly IGameGuiAdapter _gameGui;

	private readonly QuestController _questController;

	private readonly AetheryteFunctions _aetheryteFunctions;

	private readonly BossModIpc _bossModIpc;

	private readonly TerritoryData _territoryData;

	private readonly IClientState _clientState;

	private readonly ITargetManager _targetManager;

	private readonly ShopController _shopController;

	private readonly GrandCompanyExchangeController _grandCompanyExchangeController;

	private readonly ChocoboNamingController _chocoboNamingController;

	private readonly Configuration _configuration;

	private readonly IChatGui _chatGui;

	private readonly IToastGui _toastGui;

	private readonly DialogueReferenceResolver _dialogueReferenceResolver;

	private readonly TravelDestinationResolver _travelDestinationResolver;

	private readonly IFramework _framework;

	private readonly ICondition _condition;

	private readonly ILogger<YesNoChoiceHandler> _logger;

	private readonly Regex _returnRegex;

	private readonly Regex _purchaseItemRegex;

	private readonly Regex _ticketRegex;

	private readonly Regex _hqTradeRegex;

	private readonly Regex _fcInviteRegex;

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

	public YesNoChoiceHandler(IAddonLifecycle addonLifecycle, IGameGuiAdapter gameGui, QuestController questController, AetheryteFunctions aetheryteFunctions, BossModIpc bossModIpc, TerritoryData territoryData, IClientState clientState, ITargetManager targetManager, ShopController shopController, GrandCompanyExchangeController grandCompanyExchangeController, ChocoboNamingController chocoboNamingController, Configuration configuration, IChatGui chatGui, IToastGui toastGui, IDataManager dataManager, IPluginLog pluginLog, DialogueReferenceResolver dialogueReferenceResolver, TravelDestinationResolver travelDestinationResolver, IFramework framework, ICondition condition, ILogger<YesNoChoiceHandler> logger)
	{
		//IL_01ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b7: Expected Obj, but got Unknown
		//IL_01ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d4: Expected Obj, but got Unknown
		_addonLifecycle = addonLifecycle;
		_gameGui = gameGui;
		_questController = questController;
		_aetheryteFunctions = aetheryteFunctions;
		_bossModIpc = bossModIpc;
		_territoryData = territoryData;
		_clientState = clientState;
		_targetManager = targetManager;
		_shopController = shopController;
		_grandCompanyExchangeController = grandCompanyExchangeController;
		_chocoboNamingController = chocoboNamingController;
		_configuration = configuration;
		_chatGui = chatGui;
		_toastGui = toastGui;
		_dialogueReferenceResolver = dialogueReferenceResolver;
		_travelDestinationResolver = travelDestinationResolver;
		_framework = framework;
		_condition = condition;
		_logger = logger;
		_returnRegex = DataManagerAdapter.GetRegex<Addon>(dataManager, 196u, (Func<Addon, Nullable>)((Addon addon) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			return addon.Text;
		}), pluginLog);
		_purchaseItemRegex = DataManagerAdapter.GetRegex<Addon>(dataManager, 3406u, (Func<Addon, Nullable>)((Addon addon) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			return addon.Text;
		}), pluginLog);
		_ticketRegex = DataManagerAdapter.GetRegex<Addon>(dataManager, 102686u, (Func<Addon, Nullable>)((Addon addon) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			return addon.Text;
		}), pluginLog);
		_hqTradeRegex = DataManagerAdapter.GetRegex<Addon>(dataManager, 102434u, (Func<Addon, Nullable>)((Addon addon) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			return addon.Text;
		}), pluginLog);
		_fcInviteRegex = DataManagerAdapter.GetRegex<Addon>(dataManager, 2873u, (Func<Addon, Nullable>)((Addon addon) =>
		{
			//IL_0002: Unknown result type (might be due to invalid IL or missing references)
			return addon.Text;
		}), pluginLog);
		_addonLifecycle.RegisterListener((AddonEvent)1, "SelectYesno", (AddonEventDelegate)SelectYesnoPostSetup);
		_addonLifecycle.RegisterListener((AddonEvent)1, "DifficultySelectYesNo", (AddonEventDelegate)DifficultySelectYesNoPostSetup);
	}

	public void Dispose()
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Expected Obj, but got Unknown
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Expected Obj, but got Unknown
		_addonLifecycle.UnregisterListener((AddonEvent)1, "DifficultySelectYesNo", (AddonEventDelegate)DifficultySelectYesNoPostSetup);
		_addonLifecycle.UnregisterListener((AddonEvent)1, "SelectYesno", (AddonEventDelegate)SelectYesnoPostSetup);
	}

	private unsafe void SelectYesnoPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		if (ShouldHandleUiInteractions)
		{
			HandleSelectYesno((AddonSelectYesno*)args.Addon.Address, checkAllSteps: false);
		}
	}

	private unsafe void DifficultySelectYesNoPostSetup(AddonEvent type, AddonArgs args)
	{
		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
		HandleDifficultySelectYesNo((AtkUnitBase*)args.Addon.Address, checkAllSteps: false);
	}

	public unsafe void CheckExisting()
	{
		if (_gameGui.TryGetAddonByName<AddonSelectYesno>("SelectYesno", out AddonSelectYesno* addon))
		{
			_logger.LogInformation("SelectYesno window is open");
			HandleSelectYesno(addon, checkAllSteps: true);
		}
		if (_gameGui.TryGetAddonByName("DifficultySelectYesNo", out var addon2))
		{
			_logger.LogInformation("DifficultySelectYesNo window is open");
			HandleDifficultySelectYesNo(addon2, checkAllSteps: true);
		}
	}

	private unsafe void HandleSelectYesno(AddonSelectYesno* addonSelectYesno, bool checkAllSteps)
	{
		//IL_000b: Unknown result type (might be due to invalid IL or missing references)
		string text = AtkValueAdapter.ReadString(*((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).AtkValues);
		if (text == null)
		{
			return;
		}
		_logger.LogTrace("Prompt: '{Prompt}'", text);
		if (_shopController.IsAwaitingYesNo && _purchaseItemRegex.IsMatch(text))
		{
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
			_shopController.IsAwaitingYesNo = false;
			return;
		}
		if (_grandCompanyExchangeController.IsAwaitingYesNo)
		{
			_logger.LogInformation("Confirming Grand Company exchange purchase");
			new AddonMaster.SelectYesno(addonSelectYesno).Yes();
			_grandCompanyExchangeController.IsAwaitingYesNo = false;
			return;
		}
		if (_chocoboNamingController.IsAwaitingYesNo)
		{
			_logger.LogInformation("Confirming chocobo name");
			new AddonMaster.SelectYesno(addonSelectYesno).Yes();
			_chocoboNamingController.IsAwaitingYesNo = false;
			return;
		}
		QuestController.QuestProgress startedQuest = _questController.StartedQuest;
		if (startedQuest != null && CheckQuestYesNo(addonSelectYesno, startedQuest, text, checkAllSteps))
		{
			return;
		}
		QuestController.QuestProgress simulatedQuest = _questController.SimulatedQuest;
		if (simulatedQuest == null || !HandleTravelYesNo(addonSelectYesno, simulatedQuest, text))
		{
			QuestController.QuestProgress nextQuest = _questController.NextQuest;
			if (nextQuest != null)
			{
				CheckQuestYesNo(addonSelectYesno, nextQuest, text, checkAllSteps);
			}
		}
	}

	private unsafe bool CheckQuestYesNo(AddonSelectYesno* addonSelectYesno, QuestController.QuestProgress currentQuest, string actualPrompt, bool checkAllSteps)
	{
		Quest quest = currentQuest.Quest;
		if (checkAllSteps)
		{
			QuestSequence questSequence = quest.FindSequence(currentQuest.Sequence);
			if (questSequence != null && questSequence.Steps.Any((QuestStep step) => HandleDefaultYesNo(addonSelectYesno, quest, step, step.DialogueChoices, actualPrompt)))
			{
				return true;
			}
		}
		else
		{
			QuestStep questStep = quest.FindSequence(currentQuest.Sequence)?.FindStep(currentQuest.Step);
			if (questStep != null && HandleDefaultYesNo(addonSelectYesno, quest, questStep, questStep.DialogueChoices, actualPrompt))
			{
				return true;
			}
		}
		if (HandleTravelYesNo(addonSelectYesno, currentQuest, actualPrompt))
		{
			return true;
		}
		return false;
	}

	private unsafe bool HandleDefaultYesNo(AddonSelectYesno* addonSelectYesno, Quest quest, QuestStep? step, List<DialogueChoice> dialogueChoices, string actualPrompt)
	{
		if (step != null && step.InteractionType == EInteractionType.RegisterFreeOrFavoredAetheryte)
		{
			EAetheryteLocation? aetheryte = step.Aetheryte;
			if (aetheryte.HasValue)
			{
				EAetheryteLocation valueOrDefault = aetheryte.GetValueOrDefault();
				switch (_aetheryteFunctions.CanRegisterFreeOrFavoriteAetheryte(valueOrDefault))
				{
				case AetheryteRegistrationResult.SecurityTokenFreeDestinationAvailable:
				{
					List<DialogueChoice> list = dialogueChoices;
					int num2 = 1 + list.Count;
					List<DialogueChoice> list3 = new List<DialogueChoice>(num2);
					CollectionsMarshal.SetCount(list3, num2);
					Span<DialogueChoice> span3 = CollectionsMarshal.AsSpan(list3);
					int num = 0;
					Span<DialogueChoice> span = CollectionsMarshal.AsSpan(list);
					span.CopyTo(span3.Slice(num, span.Length));
					num += span.Length;
					span3[num] = new DialogueChoice
					{
						Type = EDialogChoiceType.YesNo,
						ExcelSheet = "Addon",
						Prompt = ExcelRef.FromRowId(102334u),
						Yes = true
					};
					dialogueChoices = list3;
					break;
				}
				case AetheryteRegistrationResult.FavoredDestinationAvailable:
				{
					List<DialogueChoice> list = dialogueChoices;
					int num = 1 + list.Count;
					List<DialogueChoice> list2 = new List<DialogueChoice>(num);
					CollectionsMarshal.SetCount(list2, num);
					Span<DialogueChoice> span = CollectionsMarshal.AsSpan(list2);
					int num2 = 0;
					Span<DialogueChoice> span2 = CollectionsMarshal.AsSpan(list);
					span2.CopyTo(span.Slice(num2, span2.Length));
					num2 += span2.Length;
					span[num2] = new DialogueChoice
					{
						Type = EDialogChoiceType.YesNo,
						ExcelSheet = "Addon",
						Prompt = ExcelRef.FromRowId(102306u),
						Yes = true
					};
					dialogueChoices = list2;
					break;
				}
				}
			}
		}
		_logger.LogTrace("DefaultYesNo: Choice count: {Count}", dialogueChoices.Count);
		foreach (DialogueChoice dialogueChoice in dialogueChoices)
		{
			if (dialogueChoice.Type != EDialogChoiceType.YesNo)
			{
				continue;
			}
			if (dialogueChoice.Prompt == null && dialogueChoice.Yes)
			{
				_logger.LogInformation("Forcing Yes because no key for this prompt is currently available.");
				((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
				return true;
			}
			if (dialogueChoice.DataId.HasValue && dialogueChoice.DataId != GameFunctions.GetBaseID(_targetManager.Target))
			{
				_logger.LogDebug("Skipping entry in DialogueChoice expecting target dataId {ExpectedDataId}, actual target is {ActualTargetId}", dialogueChoice.DataId, GameFunctions.GetBaseID(_targetManager.Target));
				continue;
			}
			StringOrRegex stringOrRegex = _dialogueReferenceResolver.Resolve(quest, dialogueChoice.ExcelSheet, dialogueChoice.Prompt, dialogueChoice.PromptIsRegularExpression);
			if (stringOrRegex == null || !DialogueReferenceResolver.IsMatch(actualPrompt, stringOrRegex))
			{
				_logger.LogInformation("Unexpected excelPrompt: {ExcelPrompt}, actualPrompt: {ActualPrompt}", stringOrRegex, actualPrompt);
				continue;
			}
			string text = $"Question: '{actualPrompt}', {(_configuration.General.DontSkipCutscenes ? "scripted:" : "answering")} {(dialogueChoice.Yes ? "Yes" : "No")}";
			if (_configuration.General.DontSkipCutscenes && !_configuration.General.DontShowAnswerSuggestions)
			{
				_toastGui.ShowQuest(text, (QuestToastOptions)null);
			}
			_chatGui.Print(text, CommandHandler.MessageTag, (ushort?)(ushort)576);
			_logger.LogInformation("Returning {YesNo} for '{Prompt}'", dialogueChoice.Yes ? "Yes" : "No", actualPrompt);
			if (!_configuration.General.DontSkipCutscenes)
			{
				((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt((!dialogueChoice.Yes) ? 1 : 0);
			}
			return true;
		}
		if (CheckSinglePlayerDutyYesNo(quest.Id, step))
		{
			ConfirmSinglePlayerDutyStart(addonSelectYesno);
			return true;
		}
		return false;
	}

	private bool CheckSinglePlayerDutyYesNo(ElementId questId, QuestStep? step)
	{
		if (step != null && step.InteractionType == EInteractionType.SinglePlayerDuty && _bossModIpc.IsConfiguredToRunSoloInstance(questId, step.SinglePlayerDutyOptions))
		{
			_logger.LogInformation("SinglePlayerDutyYesNo: probably Single Player Duty");
			return true;
		}
		return false;
	}

	private unsafe void ConfirmSinglePlayerDutyStart(AddonSelectYesno* addonSelectYesno)
	{
		byte retryDifficulty = _configuration.SinglePlayerDuties.RetryDifficulty;
		_logger.LogInformation("Requesting solo quest battle at difficulty {Difficulty}", retryDifficulty);
		if (!GameMain.ExecuteCommand(823, (int)retryDifficulty, 0, 0, 0))
		{
			_logger.LogInformation("StartSoloQuestBattle was rejected; confirming Yes (Normal)");
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
		}
		else
		{
			_framework.RunOnTick((Action)ConfirmNormalIfDutyDidNotStart, TimeSpan.FromSeconds(2L), 0, default(CancellationToken));
		}
	}

	private unsafe void ConfirmNormalIfDutyDidNotStart()
	{
		if (_questController.IsRunning && !_condition[(ConditionFlag)34] && !_condition[(ConditionFlag)45] && !_condition[(ConditionFlag)35] && _gameGui.TryGetAddonByName<AddonSelectYesno>("SelectYesno", out AddonSelectYesno* addon) && ((AtkUnitBase)(&((AddonSelectYesno)addon).AtkUnitBase)).IsVisible)
		{
			_logger.LogInformation("StartSoloQuestBattle did not enter the duty; confirming Yes (Normal)");
			((AtkUnitBase)(&((AddonSelectYesno)addon).AtkUnitBase)).FireCallbackInt(0);
		}
	}

	private unsafe bool HandleTravelYesNo(AddonSelectYesno* addonSelectYesno, QuestController.QuestProgress currentQuest, string actualPrompt)
	{
		_logger.LogInformation("TravelYesNo");
		if (_aetheryteFunctions.ReturnRequestedAt >= DateTime.Now.AddSeconds(-2.0) && _returnRegex.IsMatch(actualPrompt))
		{
			_logger.LogInformation("Automatically confirming return...");
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
			return true;
		}
		if (_ticketRegex.IsMatch(actualPrompt))
		{
			_logger.LogInformation("Check UseTickets: {UseTickets}", _configuration.General.UseTickets);
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt((!_configuration.General.UseTickets) ? 1 : 0);
			return true;
		}
		if (_questController.IsRunning && _hqTradeRegex != null && _hqTradeRegex.IsMatch(actualPrompt))
		{
			_logger.LogInformation("Automatically confirming HQ item trade");
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
			return true;
		}
		if (_questController.IsRunning && _gameGui.TryGetAddonByName("HousingSelectBlock", out var _))
		{
			_logger.LogInformation("Automatically confirming ward selection");
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
			return true;
		}
		ushort? num = _travelDestinationResolver.FindTargetTerritoryFromQuestStep(currentQuest);
		if (num.HasValue && _travelDestinationResolver.TryFindWarp(num.Value, actualPrompt, out uint? warpId, out string warpText))
		{
			_logger.LogInformation("Using warp {Id}, {Prompt}", warpId, warpText);
			((AtkUnitBase)(&((AddonSelectYesno)addonSelectYesno).AtkUnitBase)).FireCallbackInt(0);
			return true;
		}
		return false;
	}

	private unsafe void HandleDifficultySelectYesNo(AtkUnitBase* addonDifficultySelectYesNo, bool checkAllSteps)
	{
		//IL_00ee: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0103: Unknown result type (might be due to invalid IL or missing references)
		//IL_0105: Unknown result type (might be due to invalid IL or missing references)
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0138: Unknown result type (might be due to invalid IL or missing references)
		//IL_013a: Unknown result type (might be due to invalid IL or missing references)
		if (!_questController.IsRunning)
		{
			return;
		}
		QuestController.QuestProgress startedQuest = _questController.StartedQuest;
		if (startedQuest == null)
		{
			return;
		}
		Quest quest = startedQuest.Quest;
		bool flag;
		if (checkAllSteps)
		{
			flag = quest.FindSequence(startedQuest.Sequence)?.Steps.Any((QuestStep step) => CheckSinglePlayerDutyYesNo(quest.Id, step)) ?? false;
		}
		else
		{
			QuestStep questStep = quest.FindSequence(startedQuest.Sequence)?.FindStep(startedQuest.Step);
			flag = questStep != null && CheckSinglePlayerDutyYesNo(quest.Id, questStep);
		}
		if (flag)
		{
			_logger.LogInformation("Confirming difficulty ({Difficulty}) for quest battle", _configuration.SinglePlayerDuties.RetryDifficulty);
			AtkValue* ptr = stackalloc AtkValue[2]
			{
				new AtkValue
				{
					Type = (AtkValueType)3,
					Int = 0
				},
				new AtkValue
				{
					Type = (AtkValueType)3,
					Int = _configuration.SinglePlayerDuties.RetryDifficulty
				}
			};
			((AtkUnitBase)addonDifficultySelectYesNo).FireCallback(2u, ptr, false);
		}
	}
}
