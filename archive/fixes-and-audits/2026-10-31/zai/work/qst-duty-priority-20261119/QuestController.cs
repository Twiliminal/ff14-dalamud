using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Gui.Toast;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.Throttlers;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Questionable.Controller.Utils;
using Questionable.Data;
using Questionable.Domain;
using Questionable.External;
using Questionable.Functions;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Utils;
using Questionable.Windows.ConfigComponents;

namespace Questionable.Controller;

internal sealed class QuestController : MiniTaskController<QuestController>
{
	public delegate void AutomationTypeChangedEventHandler(object sender, EAutomationType e);

	public enum EAutomationType
	{
		Manual,
		Automatic,
		GatheringOnly,
		SingleQuestA,
		SingleQuestB
	}

	public enum ECurrentQuestType
	{
		Normal,
		Next,
		Gathering,
		Simulated
	}

	public sealed class QuestProgress
	{
		public Quest Quest { get; }

		public byte Sequence { get; private set; }

		public int Step { get; private set; }

		public StepProgress StepProgress { get; private set; } = new StepProgress(DateTime.Now);

		public QuestProgress(Quest quest, byte sequence = 0, int step = 0)
		{
			Quest = quest;
			SetSequence(sequence, step);
		}

		public override string ToString()
		{
			return $"{Quest.Id}_{Quest.Info.SimplifiedName} / {Sequence} / {Step}";
		}

		public void SetSequence(byte sequence, int step = 0)
		{
			Sequence = sequence;
			SetStep(step);
		}

		public void SetStep(int step)
		{
			Step = step;
			StepProgress = new StepProgress(DateTime.Now);
		}

		public void IncreasePointMenuCounter()
		{
			StepProgress = StepProgress with
			{
				PointMenuCounter = StepProgress.PointMenuCounter + 1
			};
		}
	}

	public sealed record StepProgress(DateTime StartedAt, int PointMenuCounter = 0);

	private const int CompletedStepValue = 255;

	private const float AnimationLockGraceSeconds = 1f;

	private const uint HighQualityItemIdOffset = 1000000u;

	private const uint CollectableItemIdOffset = 500000u;

	private const int QuestAcceptStalledTimeoutSeconds = 15;

	private const int AutoRefreshCooldownSeconds = 5;

	private const float AutoRefreshProgressMoveThreshold = 0.5f;

	private const int MaxConsecutiveDeaths = 5;

	private const int DeathRecoveryGraceSeconds = 3;

	private readonly AlliedSocietyQuestFunctions _alliedSocietyQuestFunctions;

	private readonly IChatGui _chatGui;

	private readonly IClientState _clientState;

	private readonly CombatController _combatController;

	private readonly ICondition _condition;

	private readonly Configuration _configuration;

	private readonly GameFunctions _gameFunctions;

	private readonly IGameGuiAdapter _gameGui;

	private readonly GatheringController _gatheringController;

	private readonly HighlightObject _highlightObject;

	private readonly IKeyState _keyState;

	private readonly ILogger<QuestController> _logger;

	private readonly MovementController _movementController;

	private readonly IObjectTable _objectTable;

	private readonly Lock _progressLock = new Lock();

	private readonly QuestData _questData;

	private readonly QuestFunctions _questFunctions;

	private readonly QuestRegistry _questRegistry;

	private readonly QuestPriorityManager _priorityManager;

	private readonly QuestProgressTracker _tracker;

	private readonly SinglePlayerDutyConfigComponent _singlePlayerDutyConfigComponent;

	private readonly StopConditionComponent _stopConditionComponent;

	private readonly TaskCreator _taskCreator;

	private readonly IToastGui _toastGui;

	private readonly ICommandManager _commandManager;

	private readonly NotificationMasterIpc _notificationMasterIpc;

	private EAutomationType _automationType;

	private DateTime _lastAutoRefresh = DateTime.MinValue;

	private bool _handlingDeath;

	private DateTime _respawnedAt = DateTime.MinValue;

	private DateTime _lastReturnConfirmAt = DateTime.MinValue;

	private (ElementId QuestId, byte Sequence, int Step)? _deathStreakKey;

	private int _deathStreakCount;

	private Vector3 _lastPlayerPosition = Vector3.Zero;

	private DateTime _lastProgressUpdate = DateTime.Now;

	private ElementId? _lastQuestId;

	private byte _lastQuestSequence = byte.MaxValue;

	private int _lastQuestStep = -1;

	private DateTime _lastTaskUpdate = DateTime.Now;

	private DateTime _safeAnimationEnd = DateTime.MinValue;

	public EAutomationType AutomationType
	{
		get
		{
			return _automationType;
		}
		set
		{
			if (value != _automationType)
			{
				_logger.LogInformation("Setting automation type to {NewAutomationType} (previous: {OldAutomationType})", value, _automationType);
				_automationType = value;
				AutomationTypeChanged?.Invoke(this, value);
			}
		}
	}

	public (QuestProgress Progress, ECurrentQuestType Type)? CurrentQuestDetails => _tracker.CurrentQuestDetails;

	public QuestProgress? CurrentQuest => _tracker.CurrentQuest;

	public QuestProgress? StartedQuest
	{
		get
		{
			return _tracker.StartedQuest;
		}
		private set
		{
			_tracker.StartedQuest = value;
		}
	}

	public QuestProgress? SimulatedQuest
	{
		get
		{
			return _tracker.SimulatedQuest;
		}
		private set
		{
			_tracker.SimulatedQuest = value;
		}
	}

	public QuestProgress? NextQuest
	{
		get
		{
			return _tracker.NextQuest;
		}
		private set
		{
			_tracker.NextQuest = value;
		}
	}

	public QuestProgress? GatheringQuest
	{
		get
		{
			return _tracker.GatheringQuest;
		}
		private set
		{
			_tracker.GatheringQuest = value;
		}
	}

	public QuestProgress? PendingQuest
	{
		get
		{
			return _tracker.PendingQuest;
		}
		private set
		{
			_tracker.PendingQuest = value;
		}
	}

	public QuestPriorityManager PriorityManager => _priorityManager;

	public bool StopAfterCurrentQuest { get; set; }

	public bool StopAfterAcceptingNextQuest { get; set; }

	public bool StopBeforeTeleport { get; set; }

	public string? DebugState { get; private set; }

	public bool IsQuestWindowOpen => IsQuestWindowOpenFunction?.Invoke() ?? true;

	public Func<bool>? IsQuestWindowOpenFunction { private get; set; } = () => true;

	public bool IsRunning => !_taskQueue.AllTasksComplete;

	public TaskQueue TaskQueue => _taskQueue;

	public string? CurrentTaskState
	{
		get
		{
			if (_taskQueue.CurrentTaskExecutor is ITaskExecutor.IDebugStateProvider debugStateProvider)
			{
				return debugStateProvider.GetDebugState();
			}
			return null;
		}
	}

	public bool IsQuestingStopped
	{
		get
		{
			if (AutomationType == EAutomationType.Manual && !IsRunning)
			{
				return !IsQuestWindowOpen;
			}
			return false;
		}
	}

	public event AutomationTypeChangedEventHandler? AutomationTypeChanged;

	public QuestController(IClientState clientState, IObjectTable objectTable, GameFunctions gameFunctions, QuestFunctions questFunctions, MovementController movementController, CombatController combatController, GatheringController gatheringController, ILogger<QuestController> logger, HighlightObject highlightObject, QuestRegistry questRegistry, QuestPriorityManager priorityManager, QuestProgressTracker tracker, QuestData questData, IKeyState keyState, IChatGui chatGui, ICondition condition, IToastGui toastGui, Configuration configuration, TaskCreator taskCreator, IServiceProvider serviceProvider, InterruptHandler interruptHandler, IDataManager dataManager, IGameGuiAdapter gameGui, ICommandManager commandManager, SinglePlayerDutyConfigComponent singlePlayerDutyConfigComponent, StopConditionComponent stopConditionComponent, AlliedSocietyQuestFunctions alliedSocietyQuestFunctions)
		: base(chatGui, condition, serviceProvider, interruptHandler, dataManager, logger)
	{
		//IL_0178: Unknown result type (might be due to invalid IL or missing references)
		//IL_0182: Expected Obj, but got Unknown
		//IL_018f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0199: Expected Obj, but got Unknown
		//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01b0: Expected Obj, but got Unknown
		_clientState = clientState;
		_objectTable = objectTable;
		_gameFunctions = gameFunctions;
		_gameGui = gameGui;
		_questFunctions = questFunctions;
		_movementController = movementController;
		_combatController = combatController;
		_gatheringController = gatheringController;
		_questRegistry = questRegistry;
		_priorityManager = priorityManager;
		_tracker = tracker;
		_questData = questData;
		_keyState = keyState;
		_chatGui = chatGui;
		_condition = condition;
		_toastGui = toastGui;
		_configuration = configuration;
		_taskCreator = taskCreator;
		_singlePlayerDutyConfigComponent = singlePlayerDutyConfigComponent;
		_stopConditionComponent = stopConditionComponent;
		_alliedSocietyQuestFunctions = alliedSocietyQuestFunctions;
		_logger = logger;
		_highlightObject = highlightObject;
		_commandManager = commandManager;
		_notificationMasterIpc = serviceProvider.GetRequiredService<NotificationMasterIpc>();
		_condition.ConditionChange += OnConditionChange;
		_toastGui.Toast += OnNormalToast;
		_toastGui.ErrorToast += OnErrorToast;
	}

	public void Reload()
	{
		using (_progressLock.EnterScope())
		{
			_logger.LogInformation("Reload, resetting curent quest progress");
			ResetInternalState();
			ResetAutoRefreshState();
			_questRegistry.Reload();
			_singlePlayerDutyConfigComponent.Reload();
			_alliedSocietyQuestFunctions.Reload();
		}
	}

	private void ResetInternalState()
	{
		_tracker.Reset();
		_safeAnimationEnd = DateTime.MinValue;
		DebugState = null;
	}

	private void ResetAutoRefreshState()
	{
		_lastPlayerPosition = Vector3.Zero;
		_lastQuestStep = -1;
		_lastQuestSequence = byte.MaxValue;
		_lastQuestId = null;
		_lastProgressUpdate = DateTime.Now;
		_lastAutoRefresh = DateTime.Now;
	}

	public unsafe void Update()
	{
		ActionManager* ptr = ActionManager.Instance();
		if (ptr != null)
		{
			float num = Math.Max(((ActionManager)ptr).AnimationLock, (((ActionManager)ptr).CastTimeElapsed > 0f) ? (((ActionManager)ptr).CastTimeTotal - ((ActionManager)ptr).CastTimeElapsed) : 0f);
			if (num > 0f)
			{
				_safeAnimationEnd = DateTime.Now.AddSeconds(1f + num);
			}
		}
		if (IsQuestingStopped)
		{
			return;
		}
		UpdateCurrentQuest();
		if (!_clientState.IsLoggedIn)
		{
			StopAllDueToConditionFailed("Logged out");
		}
		if (_condition[(ConditionFlag)2])
		{
			if ((!_condition[(ConditionFlag)2] || !_condition[(ConditionFlag)63] || _clientState.TerritoryType != 1052) && !(_taskQueue.CurrentTaskExecutor is Duty.WaitAutoDutyExecutor) && !(_taskQueue.CurrentTaskExecutor is SinglePlayerDuty.WaitSinglePlayerDutyExecutor) && (!_taskQueue.AllTasksComplete || _handlingDeath))
			{
				BeginDeathHandling();
				return;
			}
		}
		else
		{
			if (_handlingDeath)
			{
				FinishDeathHandling();
				return;
			}
			if (_configuration.General.UseEscToCancelQuesting && _keyState[(VirtualKey)27] && !_taskQueue.AllTasksComplete)
			{
				StopAllDueToConditionFailed("ESC pressed");
			}
		}
		if (_configuration.Stop.Enabled && _configuration.Stop.LevelToStopAfter)
		{
			short currentLevel = ((PlayerState)PlayerState.Instance()).CurrentLevel;
			if (currentLevel >= _configuration.Stop.TargetLevel && IsRunning)
			{
				_logger.LogInformation("Reached level stop condition (level: {CurrentLevel}, target: {TargetLevel})", currentLevel, _configuration.Stop.TargetLevel);
				string text = LocalizeShortcut._LF("Reached or exceeded target level {0}.", _configuration.Stop.TargetLevel);
				_chatGui.Print(text, CommandHandler.MessageTag, (ushort?)(ushort)576);
				if (_configuration.Notifications.NotifyOnStopCondition)
				{
					_notificationMasterIpc.Notify(text);
				}
				Stop($"Level stop condition reached [{currentLevel}]");
				return;
			}
		}
		bool flag = AutomationType == EAutomationType.Automatic && (_taskQueue.AllTasksComplete || _taskQueue.CurrentTaskExecutor?.CurrentTask is WaitAtEnd.WaitQuestAccepted);
		bool flag2;
		if (flag)
		{
			QuestProgress currentQuest = CurrentQuest;
			if (currentQuest != null && currentQuest.Sequence == 0)
			{
				int step = currentQuest.Step;
				if (step == 0 || step == 255)
				{
					flag2 = true;
					goto IL_02e9;
				}
			}
			flag2 = false;
			goto IL_02e9;
		}
		goto IL_02ed;
		IL_02e9:
		flag = flag2;
		goto IL_02ed;
		IL_02ed:
		if (flag && DateTime.Now >= CurrentQuest.StepProgress.StartedAt.AddSeconds(15.0))
		{
			using (_progressLock.EnterScope())
			{
				_logger.LogWarning("Quest accept apparently didn't work out, resetting progress");
				CurrentQuest.SetStep(0);
			}
			ExecuteNextStep();
			return;
		}
		try
		{
			UpdateCurrentTask();
		}
		catch (Exception ex)
		{
			if (EzThrottler.Throttle(ex.Message))
			{
				throw;
			}
		}
	}

	private void CheckAutoRefreshCondition()
	{
		if (!_configuration.General.AutoStepRefreshEnabled || AutomationType != EAutomationType.Automatic || !IsRunning || CurrentQuest == null || !_clientState.IsLoggedIn || _objectTable[0] == null || DateTime.Now < _lastAutoRefresh.AddSeconds(5.0))
		{
			return;
		}
		IGameObject val = _objectTable[0];
		Vector3? vector = ((val != null) ? new Vector3?(val.Position) : ((Vector3?)null));
		if (!vector.HasValue || _condition[(ConditionFlag)26] || _condition[(ConditionFlag)2] || _condition[(ConditionFlag)34] || _condition[(ConditionFlag)79] || _condition[(ConditionFlag)58] || _condition[(ConditionFlag)78] || _condition[(ConditionFlag)45] || _condition[(ConditionFlag)51] || _gameFunctions.IsOccupied() || _movementController.IsPathfinding || _movementController.IsPathRunning || !_movementController.IsNavmeshReady || _taskQueue.CurrentTaskExecutor?.CurrentTask.GetType().Namespace == typeof(WaitAtEnd).Namespace || DateTime.Now < _safeAnimationEnd)
		{
			_lastProgressUpdate = DateTime.Now;
			return;
		}
		Vector3 value = vector.Value;
		ElementId id = CurrentQuest.Quest.Id;
		byte sequence = CurrentQuest.Sequence;
		int step = CurrentQuest.Step;
		if (Vector3.Distance(value, _lastPlayerPosition) > 0.5f || !id.Equals(_lastQuestId) || sequence != _lastQuestSequence || step != _lastQuestStep)
		{
			_lastPlayerPosition = value;
			_lastQuestId = id;
			_lastQuestSequence = sequence;
			_lastQuestStep = step;
			_lastProgressUpdate = DateTime.Now;
			return;
		}
		TimeSpan timeSpan = DateTime.Now - _lastProgressUpdate;
		TimeSpan timeSpan2 = TimeSpan.FromSeconds(_configuration.General.AutoStepRefreshDelaySeconds);
		if (timeSpan >= timeSpan2)
		{
			_logger.LogInformation("Automatically refreshing quest step as no progress detected for {TimeSinceProgress:F1} seconds (quest: {QuestId}, sequence: {Sequence}, step: {Step})", timeSpan.TotalSeconds, id, sequence, step);
			_chatGui.Print(LocalizeShortcut._LF("Automatically refreshing quest step as no progress detected for {0:F0} seconds.", timeSpan.TotalSeconds), CommandHandler.MessageTag, (ushort?)(ushort)576);
			ClearTasksInternal();
			Reload();
			_lastAutoRefresh = DateTime.Now;
		}
	}

	private unsafe void UpdateCurrentQuest()
	{
		using (_progressLock.EnterScope())
		{
			DebugState = null;
			if (!_clientState.IsLoggedIn)
			{
				ResetInternalState();
				DebugState = LocalizeShortcut._L("Not logged in");
				return;
			}
			if (PendingQuest != null)
			{
				if (!_questFunctions.IsQuestAccepted(PendingQuest.Quest.Id))
				{
					DebugState = LocalizeShortcut._LF("Waiting for Leve {0}", PendingQuest.Quest.Id);
					return;
				}
				StartedQuest = PendingQuest;
				PendingQuest = null;
				TryStopOnQuestAccepted(StartedQuest.Quest.Id);
				if (AutomationType == EAutomationType.Manual)
				{
					return;
				}
				CheckNextTasks("Pending quest accepted");
			}
			if (SimulatedQuest == null && NextQuest != null && !((!NextQuest.Quest.Info.IsRepeatable) ? (!_questFunctions.IsQuestAcceptedOrComplete(NextQuest.Quest.Id)) : (!_questFunctions.IsQuestAccepted(NextQuest.Quest.Id))))
			{
				ElementId id = NextQuest.Quest.Id;
				_logger.LogInformation("Next quest {QuestId} accepted or completed", id);
				if (AutomationType == EAutomationType.SingleQuestA)
				{
					StartedQuest = NextQuest;
					AutomationType = EAutomationType.SingleQuestB;
				}
				_logger.LogDebug("Started: {StartedQuest}", StartedQuest?.Quest.Id);
				NextQuest = null;
				TryStopOnQuestAccepted(id);
				if (AutomationType == EAutomationType.Manual)
				{
					return;
				}
			}
			if (SimulatedQuest == null && NextQuest == null && GatheringQuest == null && (AutomationType == EAutomationType.Automatic || StartedQuest == null))
			{
				TryQueueNextAcceptOnlyQuest();
			}
			if (StartedQuest != null && _questFunctions.IsQuestComplete(StartedQuest.Quest.Id) && !_questFunctions.IsQuestAccepted(StartedQuest.Quest.Id))
			{
				if (_configuration.Stop.Enabled && _configuration.Stop.QuestsToStopAfter.Contains(StartedQuest.Quest.Id))
				{
					ElementId id2 = StartedQuest.Quest.Id;
					_logger.LogInformation("Reached stopping point (quest: {QuestId})", id2);
					string text = LocalizeShortcut._LF("Completed quest '{0}', which is configured as a stopping point.", StartedQuest.Quest.Info.Name);
					_chatGui.Print(text, CommandHandler.MessageTag, (ushort?)(ushort)576);
					_notificationMasterIpc.Notify(text);
					StartedQuest = null;
					Stop($"Stopping point [{id2}] reached");
					if (_configuration.Stop.RemoveWhenCompleteConditionMet)
					{
						_configuration.Stop.QuestsToStopAfter.Remove(id2);
					}
					return;
				}
				if (StopAfterCurrentQuest)
				{
					ElementId id3 = StartedQuest.Quest.Id;
					_logger.LogInformation("Stopping after current quest as requested (quest: {QuestId})", id3);
					string text2 = LocalizeShortcut._LF("Completed quest '{0}', stopping as requested.", StartedQuest.Quest.Info.Name);
					_chatGui.Print(text2, CommandHandler.MessageTag, (ushort?)(ushort)576);
					if (_configuration.Notifications.NotifyOnStopCondition)
					{
						_notificationMasterIpc.Notify(text2);
					}
					StartedQuest = null;
					Stop($"Stop after quest [{id3}]");
					return;
				}
			}
			byte b;
			QuestProgress questProgress;
			Quest quest;
			if (SimulatedQuest != null)
			{
				b = SimulatedQuest.Sequence;
				questProgress = SimulatedQuest;
			}
			else if (NextQuest != null && _questFunctions.IsReadyToAcceptQuest(NextQuest.Quest.Id))
			{
				questProgress = NextQuest;
				b = NextQuest.Sequence;
				if (NextQuest.Step == 0 && _taskQueue.AllTasksComplete && AutomationType == EAutomationType.Automatic)
				{
					ExecuteNextStep();
				}
			}
			else if (GatheringQuest != null)
			{
				questProgress = GatheringQuest;
				b = GatheringQuest.Sequence;
				if (GatheringQuest.Step == 0 && _taskQueue.AllTasksComplete && AutomationType == EAutomationType.Automatic)
				{
					ExecuteNextStep();
				}
			}
			else
			{
				ElementId elementId2;
				MainScenarioQuestState mainScenarioQuestState2;
				(elementId2, b, mainScenarioQuestState2) = _questFunctions.GetCurrentQuest(AutomationType != EAutomationType.SingleQuestB);
				(ElementId, byte)? tuple = (from x in _priorityManager.Quests
					where !_priorityManager.IsAcceptOnly(x.Id)
					where _questFunctions.IsReadyToAcceptQuest(x.Id, ignoreLevel: true) || _questFunctions.IsQuestAccepted(x.Id)
					select (Id: x.Id, QuestFunctions.GetQuestProgressInfo(x.Id)?.Sequence ?? 0)).FirstOrDefault();
				if (tuple.HasValue)
				{
					(ElementId, byte) valueOrDefault = tuple.GetValueOrDefault();
					if ((object)valueOrDefault.Item1 != null)
					{
						(elementId2, b) = valueOrDefault;
					}
				}
				if (elementId2 == null || elementId2.Value == 0)
				{
					if (StartedQuest != null)
					{
						if (mainScenarioQuestState2 == MainScenarioQuestState.Unavailable || mainScenarioQuestState2 == MainScenarioQuestState.LoadingScreen)
						{
							return;
						}
						_logger.LogInformation("No current quest, resetting data [CQI: {CurrrentQuestData}], [CQ: {QuestData}], [MSQ: {MsqData}]", _questFunctions.GetCurrentQuestInternal(allowNewMsq: true), _questFunctions.GetCurrentQuest(), _questFunctions.GetMainScenarioQuest());
						StartedQuest = null;
						Stop("Resetting current quest");
					}
					questProgress = null;
				}
				else
				{
					if (StartedQuest == null || StartedQuest.Quest.Id != elementId2)
					{
						if (_questRegistry.TryGetQuest(elementId2, out quest))
						{
							_highlightObject.SetHighlight(Array.Empty<uint>(), "/_/Questionable/Controller/QuestController.cs", 677);
							_logger.LogInformation("New quest: {QuestName}", quest.Info.Name);
							TryStopOnQuestAccepted(quest.Id);
							StartedQuest = new QuestProgress(quest, b);
							if (_configuration.Advanced.Debug && _configuration.Advanced.OpenEditor)
							{
								if (quest.Root.LastChecked.Date != null)
								{
									TimeSpan? timeSpan = quest.Root.LastChecked.Since(DateTime.Now);
									if (!timeSpan.HasValue || !(timeSpan.GetValueOrDefault().TotalDays > 30.0))
									{
										goto IL_07e6;
									}
								}
								var (flag, text3) = QuestRegistry.OpenEditor(StartedQuest.Quest.Info);
								_logger.LogDebug("OpenEditor {Success}: {Msg}", flag, text3);
							}
							goto IL_07e6;
						}
						if (StartedQuest != null)
						{
							_logger.LogInformation("No active quest anymore? Not sure what happened...");
							StartedQuest = null;
							Stop("No active Quest");
						}
						return;
					}
					questProgress = StartedQuest;
				}
			}
			if (questProgress == null)
			{
				DebugState = LocalizeShortcut._L("No quest active");
				Stop("No quest active");
				return;
			}
			if (_gameFunctions.IsOccupied() && !_gameFunctions.IsOccupiedWithCustomDeliveryNpc(questProgress.Quest))
			{
				DebugState = LocalizeShortcut._L("Occupied");
				return;
			}
			if (_movementController.IsPathfinding)
			{
				DebugState = LocalizeShortcut._L("Pathfinding is running");
				return;
			}
			if (_movementController.IsPathRunning)
			{
				DebugState = LocalizeShortcut._L("Path is running");
				return;
			}
			if (DateTime.Now < _safeAnimationEnd)
			{
				DebugState = LocalizeShortcut._L("Waiting for Animation");
				return;
			}
			if (questProgress.Sequence != b)
			{
				_highlightObject.SetHighlight(Array.Empty<uint>(), "/_/Questionable/Controller/QuestController.cs", 760);
				questProgress.SetSequence(b);
				CheckNextTasks($"New sequence {questProgress == StartedQuest}/{_questFunctions.GetCurrentQuestInternal(allowNewMsq: true)}");
			}
			QuestSequence questSequence = questProgress.Quest.FindSequence(questProgress.Sequence);
			if (questSequence == null)
			{
				DebugState = LocalizeShortcut._LF("Sequence {0} not found", questProgress.Sequence);
				Stop("Unknown sequence");
			}
			else if (questProgress.Step == 255)
			{
				DebugState = LocalizeShortcut._L("Step completed");
				if (!_taskQueue.AllTasksComplete)
				{
					CheckNextTasks("Step complete");
				}
			}
			else if (questSequence.Steps.Count > 0 && questProgress.Step >= questSequence.Steps.Count)
			{
				DebugState = LocalizeShortcut._L("Step not found");
				Stop("Unknown step");
			}
			else
			{
				DebugState = null;
			}
			return;
			IL_07e6:
			if (AutomationType == EAutomationType.Manual)
			{
				return;
			}
			if (((PlayerState)PlayerState.Instance()).CurrentLevel < quest.Info.Level)
			{
				_logger.LogInformation("Stopping automation, player level ({PlayerLevel}) < quest level ({QuestLevel}", ((PlayerState)PlayerState.Instance()).CurrentLevel, quest.Info.Level);
				Stop("Quest level too high");
				return;
			}
			if (AutomationType == EAutomationType.SingleQuestB)
			{
				_logger.LogInformation("Single quest is finished");
				AutomationType = EAutomationType.Manual;
			}
			CheckNextTasks("Different Quest");
		}
	}

	public (QuestSequence? Sequence, QuestStep? Step, bool createTasks) GetNextStep()
	{
		return _tracker.GetNextStep();
	}

	public void IncreaseStepCount(ElementId? questId, int? sequence, bool shouldContinue = false)
	{
		using (_progressLock.EnterScope())
		{
			var (questSequence, questStep, _) = GetNextStep();
			if (CurrentQuest == null || questSequence == null || questStep == null)
			{
				_logger.LogWarning("Unable to retrieve next quest step, not increasing step count");
				return;
			}
			if (questId != null && CurrentQuest.Quest.Id != questId)
			{
				_logger.LogWarning("Ignoring 'increase step count' for different quest (expected {ExpectedQuestId}, but we are at {CurrentQuestId}", questId, CurrentQuest.Quest.Id);
				return;
			}
			if (sequence.HasValue && questSequence.Sequence != sequence.Value)
			{
				_logger.LogWarning("Ignoring 'increase step count' for different sequence (expected {ExpectedSequence}, but we are at {CurrentSequence}", sequence, questSequence.Sequence);
			}
			_logger.LogInformation("Increasing step count from {CurrentValue}", CurrentQuest.Step);
			if (CurrentQuest.Step + 1 < questSequence.Steps.Count)
			{
				CurrentQuest.SetStep(CurrentQuest.Step + 1);
			}
			else
			{
				CurrentQuest.SetStep(255);
			}
			ResetAutoRefreshState();
		}
		using (_logger.BeginScope("IncStepCt"))
		{
			if (shouldContinue && AutomationType != EAutomationType.Manual)
			{
				ExecuteNextStep();
			}
		}
	}

	private void ClearTasksInternal()
	{
		if (_taskQueue.CurrentTaskExecutor is ITaskExecutor.IStoppableTaskExecutor stoppableTaskExecutor)
		{
			stoppableTaskExecutor.StopNow();
		}
		_taskQueue.Reset();
		_combatController.Stop("ClearTasksInternal");
		_gatheringController.Stop("ClearTasksInternal");
	}

	public void TryStopOnQuestAccepted(ElementId questId)
	{
		if (AutomationType == EAutomationType.Manual)
		{
			return;
		}
		bool flag = _configuration.Stop.Enabled && _configuration.Stop.QuestsToStopWhenAccepted.Any((ElementId x) => x == questId);
		bool flag2 = StopAfterAcceptingNextQuest && (StartedQuest == null || StartedQuest.Quest.Id == questId);
		if (!flag && !flag2)
		{
			return;
		}
		if (_questRegistry.TryGetQuest(questId, out Quest quest))
		{
			_logger.LogInformation("Reached accept stopping point (quest: {QuestId})", questId);
			if (flag)
			{
				_chatGui.Print(LocalizeShortcut._LF("Accepted quest '{0}', which is configured as a stopping point.", quest.Info.Name), CommandHandler.MessageTag, (ushort?)(ushort)576);
			}
			else
			{
				_chatGui.Print(LocalizeShortcut._LF("Accepted quest '{0}', stopping as requested.", quest.Info.Name), CommandHandler.MessageTag, (ushort?)(ushort)576);
			}
		}
		StartedQuest = null;
		Stop(flag ? $"Accept stopping point [{questId}] reached" : $"Stop after accept [{questId}]");
	}

	public unsafe override void Stop(string label)
	{
		StopAfterCurrentQuest = false;
		StopAfterAcceptingNextQuest = false;
		StopBeforeTeleport = false;
		_handlingDeath = false;
		_deathStreakKey = null;
		_deathStreakCount = 0;
		_highlightObject.SetHighlight(Array.Empty<uint>(), "/_/Questionable/Controller/QuestController.cs", 894);
		using (_logger.BeginScope("Stop/" + label))
		{
			if (!IsRunning && AutomationType == EAutomationType.Manual)
			{
				return;
			}
			ClearTasksInternal();
			if (AutomationType == EAutomationType.Automatic && !_stopConditionComponent.commandExceptions.Any((string e) => label.Equals(e, StringComparison.OrdinalIgnoreCase)))
			{
				_notificationMasterIpc.NotifyOnFailure(LocalizeShortcut._L("Automatic questing has stopped."));
				Configuration.StopConfiguration stop = _configuration.Stop;
				if (stop != null && stop.RunCommandAfterStop && stop.CommandAfterStop.StartsWith('/'))
				{
					_commandManager.ProcessCommand(stop.CommandAfterStop);
				}
			}
			_logger.LogInformation("Stopping automatic questing");
			AutomationType = EAutomationType.Manual;
			StartedQuest = null;
			NextQuest = null;
			GatheringQuest = null;
			_lastTaskUpdate = DateTime.Now;
			ResetAutoRefreshState();
			IGameObject val = _objectTable[0];
			IPlayerCharacter val2 = (IPlayerCharacter)(object)((val is IPlayerCharacter) ? val : null);
			if (val2 != null && ((StatusManager)((BattleChara)val2.BattleChara()).GetStatusManager()).HasStatus(416u, 3758096384u))
			{
				StatusManager.ExecuteStatusOff(416u, 3758096384u);
			}
		}
	}

	public void StopAllDueToConditionFailed(string label)
	{
		Stop(label);
		_movementController.Stop();
		_combatController.Stop(label);
		_gatheringController.Stop(label);
	}

	private void CheckNextTasks(string label)
	{
		EAutomationType automationType = AutomationType;
		if ((automationType == EAutomationType.Automatic || (uint)(automationType - 3) <= 1u) ? true : false)
		{
			using (_logger.BeginScope(label))
			{
				ClearTasksInternal();
				int? num = CurrentQuest?.Step;
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					if (valueOrDefault >= 0 && valueOrDefault < 255)
					{
						ExecuteNextStep();
						goto IL_008e;
					}
				}
				_logger.LogInformation("Couldn't execute next step during Stop() call");
				goto IL_008e;
				IL_008e:
				_lastTaskUpdate = DateTime.Now;
				ResetAutoRefreshState();
				return;
			}
		}
		Stop(label);
	}

	private void BeginDeathHandling()
	{
		if (!_handlingDeath)
		{
			_handlingDeath = true;
			_respawnedAt = DateTime.MinValue;
			_lastReturnConfirmAt = DateTime.MinValue;
			_logger.LogWarning("Player died while questing — waiting to return and retry the current step");
			ClearTasksInternal();
			_movementController.Stop();
		}
		ConfirmReturnPrompt();
	}

	private unsafe void ConfirmReturnPrompt()
	{
		if (!(DateTime.Now - _lastReturnConfirmAt < TimeSpan.FromMilliseconds(500L)) && _gameGui.TryGetAddonByName("SelectYesno", out var addon) && ((AtkUnitBase)addon).IsVisible)
		{
			_lastReturnConfirmAt = DateTime.Now;
			_logger.LogInformation("Confirming return-to-respawn prompt");
			new AddonMaster.SelectYesno((nint)addon).Yes();
		}
	}

	private void FinishDeathHandling()
	{
		if (!_clientState.IsLoggedIn || _condition[(ConditionFlag)45] || _condition[(ConditionFlag)51] || _objectTable[0] == null)
		{
			_respawnedAt = DateTime.MinValue;
		}
		else if (_respawnedAt == DateTime.MinValue)
		{
			_respawnedAt = DateTime.Now;
		}
		else if (!(DateTime.Now - _respawnedAt < TimeSpan.FromSeconds(3L)))
		{
			_handlingDeath = false;
			int num = RecordDeath();
			if (num >= 5)
			{
				_logger.LogError("Player died {Deaths} times on the same step — stopping", num);
				_chatGui.PrintError(LocalizeShortcut._LF("You died {0} times, manual intervention needed.", 5), CommandHandler.MessageTag, (ushort?)(ushort)576);
				StopAllDueToConditionFailed("Died too many times");
			}
			else
			{
				_logger.LogInformation("Retrying current step after death ({Deaths}/{Max})", num, 5);
				ExecuteNextStep();
			}
		}
	}

	private int RecordDeath()
	{
		QuestProgress currentQuest = CurrentQuest;
		(ElementId, byte, int)? tuple = ((currentQuest != null) ? new (ElementId, byte, int)?((currentQuest.Quest.Id, currentQuest.Sequence, currentQuest.Step)) : (((ElementId, byte, int)?)null));
		(ElementId, byte, int)? deathStreakKey = _deathStreakKey;
		(ElementId, byte, int)? tuple2 = tuple;
		bool hasValue = deathStreakKey.HasValue;
		if (hasValue != tuple2.HasValue)
		{
			goto IL_00ad;
		}
		if (hasValue)
		{
			(ElementId, byte, int) valueOrDefault = deathStreakKey.GetValueOrDefault();
			(ElementId, byte, int) valueOrDefault2 = tuple2.GetValueOrDefault();
			if (valueOrDefault.Item1 != valueOrDefault2.Item1 || valueOrDefault.Item2 != valueOrDefault2.Item2 || valueOrDefault.Item3 != valueOrDefault2.Item3)
			{
				goto IL_00ad;
			}
		}
		goto IL_00bb;
		IL_00bb:
		return ++_deathStreakCount;
		IL_00ad:
		_deathStreakKey = tuple;
		_deathStreakCount = 0;
		goto IL_00bb;
	}

	public void SimulateQuest(IQuestInfo? questInfo, byte sequence, int step)
	{
		_tracker.SimulateQuest(questInfo, sequence, step);
	}

	public void SimulateQuest(Quest? quest, byte sequence, int step)
	{
		_tracker.SimulateQuest(quest, sequence, step);
	}

	public void StopSimulate()
	{
		_tracker.StopSimulate();
	}

	public void SetNextQuest(Quest? quest)
	{
		_tracker.SetNextQuest(quest);
	}

	public void SetGatheringQuest(Quest? quest)
	{
		_tracker.SetGatheringQuest(quest);
	}

	public void SetPendingQuest(QuestProgress? quest)
	{
		_tracker.SetPendingQuest(quest);
	}

	protected override void UpdateCurrentTask()
	{
		if (_gameFunctions.IsOccupied() && !_gameFunctions.IsOccupiedWithCustomDeliveryNpc(CurrentQuest?.Quest))
		{
			return;
		}
		if (StopBeforeTeleport && _taskQueue.CurrentTaskExecutor == null && _taskQueue.TryPeek(out ITask task) && TeleportTaskDetector.IsUpcomingTeleport(task, _clientState.TerritoryType))
		{
			string text = LocalizeShortcut._L("Stopping before teleport as requested.");
			_logger.LogInformation("{Stopping} (upcoming task: {Task})", text, task);
			_chatGui.Print(text, CommandHandler.MessageTag, (ushort?)(ushort)576);
			if (_configuration.Notifications.NotifyOnStopCondition)
			{
				_notificationMasterIpc.Notify(text);
			}
			_movementController.Stop();
			Stop("Stop before teleport");
		}
		else
		{
			base.UpdateCurrentTask();
		}
	}

	protected override void OnTaskComplete(ITask task)
	{
		if (task is WaitAtEnd.WaitQuestCompleted)
		{
			QuestProgress simulatedQuest = (StartedQuest = null);
			SimulatedQuest = simulatedQuest;
		}
	}

	protected override void OnNextStep(ILastTask task)
	{
		IncreaseStepCount(task.ElementId, task.Sequence, shouldContinue: true);
	}

	protected override void OnRetryStep()
	{
		if (CurrentQuest == null)
		{
			_logger.LogWarning("OnRetryStep: no current quest, cannot retry");
			return;
		}
		_logger.LogInformation("Retrying current step [{QuestId}, {Sequence}, {Step}]", CurrentQuest?.Quest.Id, CurrentQuest?.Sequence, CurrentQuest?.Step);
		CheckNextTasks("RetryStep");
	}

	public void Start(string label)
	{
		using (_logger.BeginScope("Q/" + label))
		{
			RedeemRewardItems.ResetAttemptedItems();
			AutomationType = EAutomationType.Automatic;
			ExecuteNextStep();
		}
	}

	public void StartGatheringQuest(string label)
	{
		using (_logger.BeginScope("GQ/" + label))
		{
			RedeemRewardItems.ResetAttemptedItems();
			AutomationType = EAutomationType.GatheringOnly;
			ExecuteNextStep();
		}
	}

	public void StartSingleQuest(string label)
	{
		using (_logger.BeginScope("SQ/" + label))
		{
			RedeemRewardItems.ResetAttemptedItems();
			AutomationType = EAutomationType.SingleQuestA;
			ExecuteNextStep();
		}
	}

	public void StartSingleStep(string label)
	{
		using (_logger.BeginScope("SS/" + label))
		{
			RedeemRewardItems.ResetAttemptedItems();
			AutomationType = EAutomationType.Manual;
			ExecuteNextStep();
		}
	}

	private void ExecuteNextStep()
	{
		ClearTasksInternal();
		if (AutomationType == EAutomationType.Automatic && TryQueueNextAcceptOnlyQuest())
		{
			_logger.LogInformation("Accepting queued accept-only quests before other work");
		}
		if (TryPickPriorityQuest())
		{
			_logger.LogInformation("Using priority quest over current quest");
		}
		var (questSequence, questStep, flag) = GetNextStep();
		if (CurrentQuest == null || questSequence == null)
		{
			if (CurrentQuestDetails?.Progress.Quest.Id is SatisfactionSupplyNpcId && CurrentQuestDetails?.Progress.Sequence == 1)
			{
				(QuestProgress, ECurrentQuestType)? currentQuestDetails = CurrentQuestDetails;
				if (currentQuestDetails.HasValue && currentQuestDetails.GetValueOrDefault().Item1.Step == 255)
				{
					currentQuestDetails = CurrentQuestDetails;
					if (currentQuestDetails.HasValue && currentQuestDetails.GetValueOrDefault().Item2 == ECurrentQuestType.Gathering)
					{
						_logger.LogInformation("Completed delivery quest");
						SetGatheringQuest(null);
						Stop("Gathering quest complete");
						goto IL_0202;
					}
				}
			}
			_logger.LogWarning("Could not retrieve next quest step, not doing anything [{QuestId}, {Sequence}, {Step}]", CurrentQuest?.Quest.Id, CurrentQuest?.Sequence, CurrentQuest?.Step);
			goto IL_0202;
		}
		goto IL_020e;
		IL_020e:
		_movementController.Stop();
		_combatController.Stop("Execute next step");
		_gatheringController.Stop("Execute next step");
		try
		{
			foreach (ITask item in _taskCreator.CreateTasks(CurrentQuest.Quest, CurrentQuest.Sequence, questSequence, questStep))
			{
				if (SimulatedQuest != null)
				{
					string text = item.ToString() ?? "";
					string[] array = new string[5] { "Interact", "Action", "Emote", "Craft", "Unmount" };
					if (text.Contains('(') && array.Contains(text.Substring(0, text.IndexOf('('))) && questStep != null && questStep.TargetTerritoryId.Equals(questStep.TerritoryId))
					{
						_logger.LogInformation("Skipping {Repr} due to simulation", text);
						continue;
					}
				}
				_taskQueue.Enqueue(item);
			}
			ResetAutoRefreshState();
			return;
		}
		catch (Exception exception)
		{
			_logger.LogError(exception, "Failed to create tasks [{QuestId}, {Sequence}, {Step}]", CurrentQuest?.Quest.Id, CurrentQuest?.Sequence, CurrentQuest?.Step);
			_chatGui.PrintError(LocalizeShortcut._L("Failed to start next task sequence, please check /xllog for details."), CommandHandler.MessageTag, (ushort?)(ushort)576);
			_notificationMasterIpc.NotifyOnFailure(LocalizeShortcut._L("Failed to start next task sequence, stopping.") + " " + LocalizeShortcut._L("Please try Reload Data, fixing manually, or reporting an issue with the 'Stuck?' button."));
			Stop("Tasks failed to create");
			return;
		}
		IL_0202:
		if (CurrentQuest == null || !flag)
		{
			return;
		}
		goto IL_020e;
	}

	public string ToStatString()
	{
		ITask task = _taskQueue.CurrentTaskExecutor?.CurrentTask;
		if (task != null)
		{
			return $"{task} (+{_taskQueue.RemainingTasks.Count()})";
		}
		return $"- (+{_taskQueue.RemainingTasks.Count()})";
	}

	public bool HasCurrentTaskExecutorMatching<T>([NotNullWhen(true)] out T? task) where T : class, ITaskExecutor
	{
		if (_taskQueue.CurrentTaskExecutor is T val)
		{
			task = val;
			return true;
		}
		task = null;
		return false;
	}

	public bool HasCurrentTaskMatching<T>([NotNullWhen(true)] out T? task) where T : class, ITask
	{
		if (_taskQueue.CurrentTaskExecutor?.CurrentTask is T val)
		{
			task = val;
			return true;
		}
		task = null;
		return false;
	}

	public void Skip(ElementId elementId, byte currentQuestSequence)
	{
		using (_progressLock.EnterScope())
		{
			if (_taskQueue.CurrentTaskExecutor?.CurrentTask is ISkippableTask)
			{
				_taskQueue.CurrentTaskExecutor = null;
			}
			else if (_taskQueue.CurrentTaskExecutor != null)
			{
				_taskQueue.CurrentTaskExecutor = null;
				ITask task;
				while (_taskQueue.TryPeek(out task))
				{
					_taskQueue.TryDequeue(out ITask _);
					if (task is ISkippableTask)
					{
						return;
					}
				}
				if (_taskQueue.AllTasksComplete)
				{
					Stop("Skip");
					IncreaseStepCount(elementId, currentQuestSequence);
				}
			}
			else
			{
				Stop("SkipNx");
				IncreaseStepCount(elementId, currentQuestSequence);
			}
		}
	}

	public void SkipSimulatedTask()
	{
		_taskQueue.CurrentTaskExecutor = null;
	}

	public bool IsInterruptible()
	{
		EAutomationType automationType = AutomationType;
		if ((uint)(automationType - 3) <= 1u)
		{
			return false;
		}
		(QuestProgress, ECurrentQuestType)? currentQuestDetails = CurrentQuestDetails;
		if (!currentQuestDetails.HasValue)
		{
			return false;
		}
		(QuestProgress, ECurrentQuestType) value = currentQuestDetails.Value;
		var (questProgress, _) = value;
		if (value.Item2 != ECurrentQuestType.Normal || !questProgress.Quest.Root.Interruptible || questProgress.Sequence == 0)
		{
			return false;
		}
		if (_priorityManager.Contains(questProgress.Quest))
		{
			return false;
		}
		if (QuestData.HardModePrimals.Contains(questProgress.Quest.Id))
		{
			return false;
		}
		if (questProgress.Quest.Info.AlliedSociety != EAlliedSociety.None)
		{
			return false;
		}
		QuestSequence questSequence = questProgress.Quest.FindSequence(questProgress.Sequence);
		if (questProgress.Step > 0)
		{
			return false;
		}
		QuestStep questStep = questSequence?.FindStep(questProgress.Step);
		if (questStep != null && questStep.AetheryteShortcut.HasValue && (questStep.SkipConditions?.AetheryteShortcutIf?.QuestsCompleted.Count).GetValueOrDefault() == 0)
		{
			return (questStep.SkipConditions?.AetheryteShortcutIf?.QuestsAccepted.Count).GetValueOrDefault() == 0;
		}
		return false;
	}

	private bool TryQueueNextAcceptOnlyQuest()
	{
		if (!_priorityManager.HasPendingAcceptOnly)
		{
			return false;
		}
		Quest quest = _priorityManager.AcceptOnlyQuests.FirstOrDefault((Quest quest2) => _questFunctions.IsReadyToAcceptQuest(quest2.Id));
		if (quest == null)
		{
			return false;
		}
		if (NextQuest?.Quest.Id == quest.Id)
		{
			return true;
		}
		_logger.LogInformation("Accept-all: queueing {QuestId} to be accepted before other work", quest.Id);
		SetNextQuest(quest);
		return true;
	}

	public IReadOnlyList<Quest> QueueOpenQuests()
	{
		List<Quest> list = new List<Quest>();
		foreach (ElementId openQuest in _questFunctions.OpenQuests)
		{
			if (!_priorityManager.Contains(openQuest) && _questRegistry.TryGetQuest(openQuest, out Quest quest))
			{
				_priorityManager.Add(quest);
				list.Add(quest);
			}
		}
		if (list.Count > 0)
		{
			_logger.LogInformation("Clean up: queued {Count} open quest(s): {QuestIds}", list.Count, string.Join(", ", list.Select((Quest x) => x.Id)));
		}
		return list;
	}

	public bool TryPickPriorityQuest()
	{
		if (!IsInterruptible() || NextQuest != null || GatheringQuest != null || SimulatedQuest != null || StopAfterCurrentQuest || StopAfterAcceptingNextQuest || StopBeforeTeleport)
		{
			return false;
		}
		ElementId elementId = (from x in _questFunctions.NextPriorityQuestsThatCanBeAccepted
			where x.IsAvailable
			select x.QuestId).FirstOrDefault();
		if (elementId == null)
		{
			return false;
		}
		if (StartedQuest != null && elementId == StartedQuest.Quest.Id)
		{
			return false;
		}
		if (_questRegistry.TryGetQuest(elementId, out Quest quest))
		{
			SetNextQuest(quest);
			return true;
		}
		return false;
	}

	public bool WasLastTaskUpdateWithin(TimeSpan timeSpan)
	{
		if (EzThrottler.Throttle("WasLastTaskUpdateWithin"))
		{
			_logger.LogTrace("Last update: {Update}", _lastTaskUpdate);
		}
		if (!IsRunning)
		{
			return DateTime.Now <= _lastTaskUpdate.Add(timeSpan);
		}
		return true;
	}

	private void OnConditionChange(ConditionFlag flag, bool value)
	{
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		if (_taskQueue.CurrentTaskExecutor is IConditionChangeAware conditionChangeAware)
		{
			conditionChangeAware.OnConditionChange(flag, value);
		}
	}

	private void OnNormalToast(ref SeString message, ref ToastOptions options, ref bool isHandled)
	{
		_gatheringController.OnNormalToast(message);
	}

	protected override void HandleInterruption(object? sender, EventArgs e)
	{
		if (IsRunning && AutomationType != EAutomationType.Manual)
		{
			base.HandleInterruption(sender, e);
		}
	}

	public bool StartGathering(uint npcId, uint itemId, Job classJob, int quantity = 1, ushort collectability = 0)
	{
		if (itemId > 1000000)
		{
			itemId -= 1000000;
		}
		if (itemId >= 500000)
		{
			itemId -= 500000;
		}
		SatisfactionSupplyInfo satisfactionSupplyInfo = (SatisfactionSupplyInfo)_questData.GetAllByIssuerDataId(npcId).Single((IQuestInfo x) => x is SatisfactionSupplyInfo);
		if (_questRegistry.TryGetQuest(satisfactionSupplyInfo.QuestId, out Quest quest))
		{
			QuestSequence questSequence = quest.FindSequence(0);
			QuestStep questStep = questSequence.Steps.Single((QuestStep x) => x.InteractionType == EInteractionType.SwitchClass);
			questStep.TargetClass = classJob switch
			{
				Job.MIN => EExtendedClassJob.Miner, 
				Job.BTN => EExtendedClassJob.Botanist, 
				_ => throw new ArgumentOutOfRangeException("classJob", classJob, null), 
			};
			QuestStep questStep2 = questSequence.Steps.Single((QuestStep x) => x.InteractionType == EInteractionType.Gather);
			int num = 1;
			List<GatheredItem> list = new List<GatheredItem>(num);
			CollectionsMarshal.SetCount(list, num);
			CollectionsMarshal.AsSpan(list)[0] = new GatheredItem
			{
				ItemId = itemId,
				ItemCount = quantity,
				Collectability = collectability
			};
			questStep2.ItemsToGather = list;
			SetGatheringQuest(quest);
			StartGatheringQuest("SatisfactionSupply prepare gathering");
			return true;
		}
		_chatGui.PrintError(LocalizeShortcut._LF("No associated quest ({0}).", satisfactionSupplyInfo.QuestId), "Questionable", (ushort?)null);
		return false;
	}

	internal void UnsafeEnqueueManualTask(ITask task)
	{
		_taskQueue.Enqueue(task);
	}

	public override void Dispose()
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Expected Obj, but got Unknown
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Expected Obj, but got Unknown
		//IL_003b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Expected Obj, but got Unknown
		_toastGui.ErrorToast -= OnErrorToast;
		_toastGui.Toast -= OnNormalToast;
		_condition.ConditionChange -= OnConditionChange;
		base.Dispose();
	}
}
