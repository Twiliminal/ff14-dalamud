using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Application.Network.WorkDefinitions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Arrays;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.STD.Helper;
using Lumina.Excel.Sheets;
using Questionable.Controller;
using Questionable.Data;
using Questionable.Domain;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Utils;
using Questionable.Windows.QuestComponents;

namespace Questionable.Functions;

internal sealed class QuestFunctions(QuestRegistry questRegistry, QuestData questData, AetheryteFunctions aetheryteFunctions, AlliedSocietyQuestFunctions alliedSocietyQuestFunctions, AlliedSocietyData alliedSocietyData, Configuration configuration, IDataManager dataManager, IClientState clientState, IObjectTable objectTable, IGameGuiAdapter gameGui, IChatGui chatGui)
{
	internal static readonly int[] questsThatUseWhiteWolfGate = new int[4] { 439, 1080, 3870, 33 };

	internal Dictionary<ushort, HashSet<IQuestInfo>> prereqCache = new Dictionary<ushort, HashSet<IQuestInfo>>();

	private ushort? _gc;

	private CacheUtils.CachedValue<List<ElementId>> _openQuests = new CacheUtils.CachedValue<List<ElementId>>(2.0);

	private CacheUtils.CachedValue<List<PriorityQuestInfo>> _nextPriorityQuests = new CacheUtils.CachedValue<List<PriorityQuestInfo>>(2.0);

	private string _last = string.Empty;

	private bool _achievementsRequested;

	public List<ElementId> OpenQuests => _openQuests.Get(GetOpenQuests);

	public List<PriorityQuestInfo> NextPriorityQuestsThatCanBeAccepted => _nextPriorityQuests.Get(GetNextPriorityQuestsThatCanBeAccepted);

	internal void PopulatePrereqCache(ushort topLevelId, IQuestInfo questInfo, int depth = 0)
	{
		if (depth >= 20 || (depth != 0 && questInfo.IsMainScenarioQuest))
		{
			return;
		}
		if (!prereqCache.ContainsKey(topLevelId))
		{
			prereqCache[topLevelId] = new HashSet<IQuestInfo>();
		}
		foreach (PreviousQuestInfo previousQuest in questInfo.PreviousQuests)
		{
			if (questData.TryGetQuestInfo(previousQuest.QuestId, out IQuestInfo questInfo2))
			{
				prereqCache[topLevelId].Add(questInfo2);
				if (!prereqCache.ContainsKey(questInfo2.QuestId.Value))
				{
					prereqCache[questInfo2.QuestId.Value] = new HashSet<IQuestInfo>();
					PopulatePrereqCache(questInfo2.QuestId.Value, questInfo2);
				}
				if (questInfo2 is QuestInfo questInfo3)
				{
					PopulatePrereqCache(topLevelId, questInfo3, depth + 1);
				}
			}
		}
	}

	public unsafe QuestReference GetCurrentQuest(bool allowNewMsq = true)
	{
		//IL_01cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ce: Unknown result type (might be due to invalid IL or missing references)
		//IL_01d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e3: Expected I4, but got Unknown
		//IL_00d8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0146: Unknown result type (might be due to invalid IL or missing references)
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		//IL_014d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0150: Unknown result type (might be due to invalid IL or missing references)
		//IL_0162: Expected I4, but got Unknown
		QuestReference currentQuestInternal = GetCurrentQuestInternal(allowNewMsq);
		var (elementId2, sequence, state) = currentQuestInternal;
		PlayerState* ptr = PlayerState.Instance();
		if (elementId2 == null || elementId2.Value == 0)
		{
			if (clientState.TerritoryType == 181)
			{
				return new QuestReference(new QuestId(107), 0, MainScenarioQuestState.Available);
			}
			if (clientState.TerritoryType == 182)
			{
				return new QuestReference(new QuestId(594), 0, MainScenarioQuestState.Available);
			}
			if (clientState.TerritoryType == 183)
			{
				return new QuestReference(new QuestId(39), 0, MainScenarioQuestState.Available);
			}
			return QuestReference.NoQuest(state);
		}
		if (elementId2.Value == 681)
		{
			if (IsQuestAccepted(elementId2) || IsQuestComplete(elementId2))
			{
				return new QuestReference(elementId2, sequence, state);
			}
			if (((object)configuration.General.GrandCompany/*cast due to constrained. prefix*/).Equals((object)(GrandCompany)0))
			{
				if (!_gc.HasValue)
				{
					Random random = new Random();
					_gc = (ushort)(random.Next() % 2 + 680);
				}
				return new QuestReference(new QuestId(_gc.Value), 0, state);
			}
			GrandCompany grandCompany = configuration.General.GrandCompany;
			return (grandCompany - 1) switch
			{
				1 => new QuestReference(new QuestId(680), 0, state), 
				0 => new QuestReference(new QuestId(681), 0, state), 
				2 => new QuestReference(new QuestId(682), 0, state), 
				_ => QuestReference.NoQuest(MainScenarioQuestState.Unavailable), 
			};
		}
		if (elementId2.Value == 3856 && !((PlayerState)ptr).IsMountUnlocked(1u))
		{
			GrandCompany grandCompany = (GrandCompany)((PlayerState)ptr).GrandCompany;
			ushort num = (grandCompany - 1) switch
			{
				1 => (ushort)700, 
				0 => (ushort)701, 
				2 => (ushort)702, 
				_ => (ushort)0, 
			};
			if (num != 0 && !QuestManager.IsQuestComplete(num))
			{
				return new QuestReference(new QuestId(num), QuestManager.GetQuestSequence(num), state);
			}
		}
		else if (questsThatUseWhiteWolfGate.Contains(elementId2.Value) && !aetheryteFunctions.IsAetheryteUnlocked(EAetheryteLocation.GridaniaWhiteWolfGate))
		{
			if (!aetheryteFunctions.IsAetheryteUnlocked(EAetheryteLocation.GridaniaBlueBadgerGate))
			{
				chatGui.PrintError(LocalizeShortcut._L("This quest uses the White Wolf Gate, which requires that you unlock all aethernet shards in Gridania.\n") + LocalizeShortcut._L("This should have happened as part of the quest \"Close To Home\" if starting in Gridania, or \"The Ul'dahn/Lominsan Envoy\" for the other cities.\n") + LocalizeShortcut._L("Please unlock the aethernet shards, or complete the current quest sequence manually before continuing."), CommandHandler.MessageTag, (ushort?)(ushort)576);
				throw new RequiredTeleportLockedException("Required aethernet shard not unlocked");
			}
			QuestId questId = new QuestId(802);
			return new QuestReference(questId, QuestManager.GetQuestSequence(questId.Value), state);
		}
		return currentQuestInternal;
	}

	public unsafe QuestReference GetCurrentQuestInternal(bool allowNewMsq)
	{
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		QuestManager* ptr = QuestManager.Instance();
		if (ptr == null)
		{
			return QuestReference.NoQuest(MainScenarioQuestState.Unavailable);
		}
		QuestReference questReference = GetMainScenarioQuest().Item1;
		if (questReference.CurrentQuest != null && !questRegistry.IsKnownQuest(questReference.CurrentQuest))
		{
			questReference = QuestReference.NoQuest(questReference.State);
		}
		if (questReference.CurrentQuest != null && !IsQuestAccepted(questReference.CurrentQuest))
		{
			if (allowNewMsq)
			{
				return questReference;
			}
			questReference = QuestReference.NoQuest(questReference.State);
		}
		List<(ElementId, byte)> list = new List<(ElementId, byte)>();
		for (int num = ((QuestManager)ptr).TrackedQuests.Length - 1; num >= 0; num--)
		{
			TrackingWork val = ((QuestManager)ptr).TrackedQuests[num];
			switch (val.QuestType)
			{
			case 1:
			{
				ElementId elementId = new QuestId(((QuestManager)ptr).NormalQuests[val.Index].QuestId);
				if (questRegistry.IsKnownQuest(elementId))
				{
					list.Add((elementId, QuestManager.GetQuestSequence(elementId.Value)));
				}
				break;
			}
			}
		}
		if (configuration.General.SkipLowPriorityDuties && list.Count > 0)
		{
			IReadOnlyList<(uint ContentFinderConditionId, ElementId QuestId, int Sequence)> lowPriorityQuests = questRegistry.LowPriorityContentFinderConditionQuests;
			list.RemoveAll(((ElementId Quest, byte Sequence) x) => lowPriorityQuests.Any(((uint ContentFinderConditionId, ElementId QuestId, int Sequence) y) => x.Quest == y.QuestId && x.Sequence == y.Sequence));
		}
		if (list.Count > 0)
		{
			(ElementId, byte) tuple = list[0];
			ElementId item = tuple.Item1;
			byte item2 = tuple.Item2;
			EAlliedSociety firstTrackedAlliedSociety = alliedSocietyData.GetCommonAlliedSocietyTurnIn(item);
			if (firstTrackedAlliedSociety != EAlliedSociety.None)
			{
				List<(ElementId, byte)> list2 = list.Skip(1).Where(((ElementId Quest, byte Sequence) tuple4) => alliedSocietyData.GetCommonAlliedSocietyTurnIn(tuple4.Quest) == firstTrackedAlliedSociety).ToList();
				if (list2.Count > 0)
				{
					if (item2 == byte.MaxValue)
					{
						foreach (var (elementId2, b) in list2)
						{
							if (b != byte.MaxValue || (questRegistry.TryGetQuest(elementId2, out Quest quest) && !IsReadyToCompleteQuest(quest)))
							{
								return new QuestReference(elementId2, b, questReference.State);
							}
						}
					}
					else if (!IsOnAlliedSocietyMount())
					{
						list2.Insert(0, (item, item2));
						alliedSocietyData.GetCommonAlliedSocietyNpcs(firstTrackedAlliedSociety, out uint[] normalNpcs, out uint[] _);
						if (normalNpcs.Length != 0)
						{
							(ElementId, byte)? tuple3 = list2.Where(((ElementId Quest, byte Sequence) x) => x.Sequence < byte.MaxValue && IsInteractSequence(x.Quest, x.Sequence, normalNpcs)).Cast<(ElementId, byte)?>().FirstOrDefault();
							if (tuple3.HasValue)
							{
								return new QuestReference(tuple3.Value.Item1, tuple3.Value.Item2, questReference.State);
							}
						}
					}
				}
			}
			return new QuestReference(item, item2, questReference.State);
		}
		ElementId elementId3 = (from x in NextPriorityQuestsThatCanBeAccepted
			where x.IsAvailable
			select x.QuestId).FirstOrDefault();
		if (elementId3 != null)
		{
			return new QuestReference(elementId3, QuestManager.GetQuestSequence(elementId3.Value), questReference.State);
		}
		if (questReference.CurrentQuest != null)
		{
			return questReference;
		}
		return QuestReference.NoQuest(questReference.State);
	}

	public unsafe (QuestReference, string?) GetMainScenarioQuestId()
	{
		if (configuration.Advanced.StopMSQ)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), "Stop MSQ");
		}
		if (QuestManager.IsQuestComplete((ushort)3759))
		{
			AgentInterface* agentByInternalId = ((AgentModule)AgentModule.Instance()).GetAgentByInternalId((AgentId)352);
			if (agentByInternalId != null && ((AgentInterface)agentByInternalId).IsAgentActive())
			{
				bool flag = gameGui.TryGetAddonByName<AtkUnitBase>("QuestRedoHud", out AtkUnitBase* addon) && ((AtkUnitBase)addon).AtkValuesCount == 4;
				if (flag)
				{
					uint uInt = ((AtkValue)((AtkUnitBase)addon).AtkValues).UInt;
					bool flag2 = ((uInt == 0 || uInt - 2 <= 2) ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					ushort num = MemoryHelper.Read<ushort>((nint)((byte*)agentByInternalId + 46));
					return (new QuestReference(new QuestId(num), QuestManager.GetQuestSequence(num), MainScenarioQuestState.Available), "NG+");
				}
			}
		}
		AgentScenarioTree* ptr = AgentScenarioTree.Instance();
		if (ptr == null)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._L("No Scenario Tree"));
		}
		if (((AgentScenarioTree)ptr).Data == null)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.LoadingScreen), LocalizeShortcut._L("Scenario Tree Data is null"));
		}
		QuestId questId = new QuestId(((AgentScenarioTreeData)((AgentScenarioTree)ptr).Data).MainScenarioQuestIds[0]);
		return (new QuestReference(questId, QuestManager.GetQuestSequence(questId.Value), MainScenarioQuestState.Available), $"sq: {questId}");
	}

	public unsafe (QuestReference, string?) GetMainScenarioQuest()
	{
		if (configuration.Advanced.StopMSQ)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), "Stop MSQ");
		}
		if (QuestManager.IsQuestComplete((ushort)3759))
		{
			AgentInterface* agentByInternalId = ((AgentModule)AgentModule.Instance()).GetAgentByInternalId((AgentId)352);
			if (agentByInternalId != null && ((AgentInterface)agentByInternalId).IsAgentActive())
			{
				bool flag = gameGui.TryGetAddonByName<AtkUnitBase>("QuestRedoHud", out AtkUnitBase* addon) && ((AtkUnitBase)addon).AtkValuesCount == 4;
				if (flag)
				{
					uint uInt = ((AtkValue)((AtkUnitBase)addon).AtkValues).UInt;
					bool flag2 = ((uInt == 0 || uInt - 2 <= 2) ? true : false);
					flag = flag2;
				}
				if (flag)
				{
					ushort num = MemoryHelper.Read<ushort>((nint)((byte*)agentByInternalId + 46));
					return (new QuestReference(new QuestId(num), QuestManager.GetQuestSequence(num), MainScenarioQuestState.Available), "NG+");
				}
			}
		}
		AgentScenarioTree* ptr = AgentScenarioTree.Instance();
		if (ptr == null)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._L("No Scenario Tree"));
		}
		if (((AgentScenarioTree)ptr).Data == null)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.LoadingScreen), LocalizeShortcut._L("Scenario Tree Data is null"));
		}
		QuestId questId = new QuestId(((AgentScenarioTreeData)((AgentScenarioTree)ptr).Data).MainScenarioQuestIds[0]);
		string item = $"sq: {questId}";
		if (questId.Value == 0)
		{
			if (IsMainScenarioQuestComplete())
			{
				return (QuestReference.NoQuest(MainScenarioQuestState.Complete), LocalizeShortcut._L("Main Scenario is complete"));
			}
			List<QuestInfo> list = questData.MainScenarioQuests.Where((QuestInfo x) => (x.StartingCity == 0 || x.StartingCity == ((PlayerState)PlayerState.Instance()).StartTown) && IsReadyToAcceptQuest(x.QuestId, ignoreLevel: true) && (int)x.Expansion <= (int)((PlayerState)PlayerState.Instance()).MaxExpansion).ToList();
			if (list.Count == 0)
			{
				return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._L("No potential quests found"));
			}
			if (list.Count > 1)
			{
				if (list.All((QuestInfo x) =>
				{
					ushort value = x.QuestId.Value;
					return (uint)(value - 680) <= 2u;
				}))
				{
					questId = new QuestId(681);
				}
				else if (list.Any((QuestInfo x) => x.QuestId.Value == 1583))
				{
					questId = new QuestId(1583);
				}
				else if (list.Any((QuestInfo x) => x.QuestId.Value == 2451))
				{
					questId = new QuestId(2451);
				}
				else if (list.Any((QuestInfo x) => x.QuestId.Value == 3282))
				{
					questId = new QuestId(3282);
				}
				else if (list.Any((QuestInfo x) => x.QuestId.Value == 4359))
				{
					questId = new QuestId(4359);
				}
				else if (list.Any((QuestInfo x) => x.QuestId.Value == 4865))
				{
					questId = new QuestId(4865);
				}
				if (list.Count != 1)
				{
					return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._L("Multiple potential quests found:") + " " + string.Join(", ", list.Select((QuestInfo x) => x.QuestId.Value)));
				}
			}
			else
			{
				questId = (QuestId)list.Single().QuestId;
			}
		}
		QuestManager* ptr2 = QuestManager.Instance();
		if (IsQuestAccepted(questId) && ((QuestWork)((QuestManager)ptr2).GetQuestById(questId.Value)).IsHidden)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Available), "Quest accepted but hidden");
		}
		if (IsQuestComplete(questId))
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._LF("Quest {0} complete", questId.Value));
		}
		if (!IsReadyToAcceptQuest(questId))
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._LF("Not ready to accept quest {0}", questId.Value));
		}
		short currentLevel = ((PlayerState)PlayerState.Instance()).CurrentLevel;
		if (objectTable[0] == null)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.LoadingScreen), LocalizeShortcut._L("In loading screen"));
		}
		if (questRegistry.TryGetQuest(questId, out Quest quest) && quest.Info.Level > currentLevel)
		{
			return (QuestReference.NoQuest(MainScenarioQuestState.Unavailable), LocalizeShortcut._L("Low level"));
		}
		return (new QuestReference(questId, QuestManager.GetQuestSequence(questId.Value), MainScenarioQuestState.Available), item);
	}

	private unsafe bool IsOnAlliedSocietyMount()
	{
		IGameObject val = objectTable[0];
		BattleChara* ptr = (BattleChara*)((val != null) ? val.Address : 0);
		if (ptr != null && ((MountContainer)(&((BattleChara)ptr).Mount)).MountId != 0)
		{
			return alliedSocietyData.Mounts.ContainsKey(((MountContainer)(&((BattleChara)ptr).Mount)).MountId);
		}
		return false;
	}

	private unsafe bool IsReadyToCompleteQuest(Quest quest)
	{
		ToDoListStringArray* ptr = ToDoListStringArray.Instance();
		ToDoListNumberArray* ptr2 = ToDoListNumberArray.Instance();
		for (int i = 0; i < ((ToDoListNumberArray)ptr2).QuestTypeIcon.Length; i++)
		{
			if (quest.Info.Name == Encoding.UTF8.GetString(((ToDoListStringArray)ptr).QuestTexts[i].AsSpan()))
			{
				return ((ToDoListNumberArray)ptr2).QuestTypeIcon[i] == 71025;
			}
		}
		return false;
	}

	private unsafe List<ElementId> GetOpenQuests()
	{
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		QuestManager* ptr = QuestManager.Instance();
		if (ptr == null)
		{
			return new List<ElementId>();
		}
		List<(ElementId, byte)> list = new List<(ElementId, byte)>();
		Span<QuestWork> normalQuests = ((QuestManager)ptr).NormalQuests;
		for (int i = 0; i < normalQuests.Length; i++)
		{
			QuestWork val = normalQuests[i];
			if (val.QuestId != 0 && !val.IsHidden)
			{
				QuestId questId = new QuestId(val.QuestId);
				if (alliedSocietyData.GetCommonAlliedSocietyTurnIn(questId) == EAlliedSociety.None && questRegistry.TryGetQuest(questId, out Quest quest) && quest.FindSequence(val.Sequence) != null)
				{
					list.Add((questId, val.Sequence));
				}
			}
		}
		return list.OrderByDescending(((ElementId QuestId, byte Sequence) x) => x.Sequence == byte.MaxValue).Select(((ElementId QuestId, byte Sequence) x) => x.QuestId).ToList();
	}

	private bool IsInteractSequence(ElementId questId, byte sequenceNo, uint[] dataIds)
	{
		if (questRegistry.TryGetQuest(questId, out Quest quest))
		{
			return quest.FindSequence(sequenceNo)?.Steps.All((QuestStep x) =>
			{
				if (x == null || x.InteractionType != EInteractionType.WalkTo)
				{
					if (x != null && x.InteractionType == EInteractionType.Interact)
					{
						uint? dataId = x.DataId;
						if (dataId.HasValue)
						{
							uint valueOrDefault = dataId.GetValueOrDefault();
							return dataIds.Contains(valueOrDefault);
						}
					}
					return false;
				}
				return true;
			}) ?? false;
		}
		return false;
	}

	public unsafe static QuestProgressInfo? GetQuestProgressInfo(ElementId elementId)
	{
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		if (elementId is QuestId questId)
		{
			QuestWork* questById = ((QuestManager)QuestManager.Instance()).GetQuestById(questId.Value);
			if (questById == null)
			{
				return null;
			}
			return new QuestProgressInfo(*questById);
		}
		return null;
	}

	private unsafe List<PriorityQuestInfo> GetNextPriorityQuestsThatCanBeAccepted()
	{
		InventoryManager* ptr = InventoryManager.Instance();
		int gil = ((InventoryManager)ptr).GetItemCountInContainer(1u, (InventoryType)2000, false, (short)0);
		return (from x in GetPriorityQuests()
			where IsReadyToAcceptQuest(x)
			select x).Select((ElementId x) =>
		{
			if (!questRegistry.TryGetQuest(x, out Quest quest))
			{
				return new PriorityQuestInfo(x, LocalizeShortcut._L("Unknown quest"));
			}
			QuestStep questStep = quest.FindSequence(0)?.FindStep(0);
			if (questStep == null)
			{
				return new PriorityQuestInfo(x, LocalizeShortcut._L("No sequence 0 with steps"));
			}
			if (!aetheryteFunctions.IsTeleportUnlocked())
			{
				return new PriorityQuestInfo(x, LocalizeShortcut._L("Teleport not unlocked"));
			}
			if (!questStep.IsTeleportableForPriorityQuests())
			{
				return new PriorityQuestInfo(x, LocalizeShortcut._L("Can't teleport to start"));
			}
			int num = TeleportCosts(quest);
			if (gil < num)
			{
				return new PriorityQuestInfo(x, LocalizeShortcut._LF("Not enough gil, estimated cost: {0:N0}{1}", num, SeIconCharExtensions.ToIconString((SeIconChar)57417)));
			}
			EAetheryteLocation? firstLockedAetheryte = GetFirstLockedAetheryte(quest);
			PriorityQuestInfo result = (firstLockedAetheryte.HasValue ? ((firstLockedAetheryte == EAetheryteLocation.GridaniaWhiteWolfGate && IsReadyToAcceptQuest(new QuestId(802))) ? new PriorityQuestInfo(x) : new PriorityQuestInfo(x, LocalizeShortcut._LF("Aetheryte locked: {0}", firstLockedAetheryte))) : new PriorityQuestInfo(x));
			return result;
		}).ToList();
	}

	internal EAetheryteLocation? GetFirstLockedAetheryte(Quest quest)
	{
		IEnumerable<EAetheryteLocation> unlocks = Array.Empty<EAetheryteLocation>();
		return quest.AllSteps().Select(((QuestSequence Sequence, int StepId, QuestStep Step) y) =>
		{
			EAetheryteLocation? aetheryte;
			if (y.Step.InteractionType == EInteractionType.AttuneAetheryte)
			{
				aetheryte = y.Step.Aetheryte;
				if (aetheryte.HasValue)
				{
					EAetheryteLocation valueOrDefault = aetheryte.GetValueOrDefault();
					unlocks = unlocks.Append(valueOrDefault);
				}
			}
			if (y.Step.InteractionType == EInteractionType.AttuneAethernetShard)
			{
				aetheryte = y.Step.AethernetShard;
				if (aetheryte.HasValue)
				{
					EAetheryteLocation valueOrDefault2 = aetheryte.GetValueOrDefault();
					unlocks = unlocks.Append(valueOrDefault2);
				}
			}
			aetheryte = y.Step.AetheryteShortcut;
			if (aetheryte.HasValue)
			{
				EAetheryteLocation valueOrDefault3 = aetheryte.GetValueOrDefault();
				if (!aetheryteFunctions.IsAetheryteUnlocked(valueOrDefault3) && !unlocks.Contains(valueOrDefault3))
				{
					SkipConditions? skipConditions = y.Step.SkipConditions;
					if (skipConditions == null || skipConditions.AetheryteShortcutIf?.AetheryteLocked != valueOrDefault3)
					{
						return valueOrDefault3;
					}
				}
			}
			AethernetShortcut aethernetShortcut = y.Step.AethernetShortcut;
			if (aethernetShortcut != null)
			{
				if (!aetheryteFunctions.IsAetheryteUnlocked(aethernetShortcut.From) && !unlocks.Contains(aethernetShortcut.From))
				{
					return aethernetShortcut.From;
				}
				if (!aetheryteFunctions.IsAetheryteUnlocked(aethernetShortcut.To) && !unlocks.Contains(aethernetShortcut.To))
				{
					return aethernetShortcut.To;
				}
			}
			return (EAetheryteLocation?)null;
		}).FirstOrDefault((EAetheryteLocation? y) => y.HasValue);
	}

	private unsafe int TeleportCosts(Quest quest)
	{
		//IL_008c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00af: Unknown result type (might be due to invalid IL or missing references)
		List<EAetheryteLocation> teleportTargets = (from x in quest.AllSteps()
			where x.Step.AetheryteShortcut.HasValue
			select x.Step.AetheryteShortcut.Value).ToList();
		if (teleportTargets.Count == 0)
		{
			return 0;
		}
		Telepo* ptr = Telepo.Instance();
		if (ptr == null)
		{
			return 0;
		}
		Dictionary<uint, uint> teleportCosts = new Dictionary<uint, uint>();
		UnmanagedArrayEnumerator<TeleportInfo> enumerator = ((Telepo)ptr).TeleportList.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				TeleportInfo current = enumerator.Current;
				teleportCosts.TryAdd(current.AetheryteId, current.GilCost);
			}
		}
		finally
		{
			((IDisposable)enumerator/*cast due to constrained. prefix*/).Dispose();
		}
		string text = $"TeleportCosts: {string.Join('+', teleportTargets)} ({string.Join(", ", from x in teleportCosts
			where teleportTargets.Contains((EAetheryteLocation)x.Key)
			select $"{(EAetheryteLocation)x.Key}={x.Value}")})";
		if (text != _last)
		{
			Svc.Log.Debug(text, Array.Empty<object>());
		}
		_last = text;
		return teleportTargets.Sum((EAetheryteLocation x) => (int)teleportCosts.GetValueOrDefault((uint)x, 200u));
	}

	public unsafe List<ElementId> GetPriorityQuests(bool onlyClassAndRoleQuests = false)
	{
		List<ElementId> list = new List<ElementId>();
		if (!onlyClassAndRoleQuests)
		{
			if (!configuration.Advanced.SkipARealmRebornHardModePrimals)
			{
				list.AddRange(QuestData.HardModePrimals.Skip(1));
			}
			if (!configuration.Advanced.SkipCrystalTowerRaids)
			{
				list.AddRange(QuestData.CrystalTowerQuests);
			}
			if (!configuration.Advanced.SkipFeistyLittleChocobo)
			{
				list.Add(new QuestId(1162));
			}
		}
		if (!configuration.Advanced.SkipClassJobQuests)
		{
			Job valueOrDefault = new Job?((Job)((PlayerState)PlayerState.Instance()).CurrentClassJobId).GetValueOrDefault();
			uint[] shadowbringersRoleQuestChapters = QuestData.AllRoleQuestChapters.Select((IReadOnlyList<uint> x) => x[0]).ToArray();
			if (valueOrDefault != Job.ADV)
			{
				list.AddRange(from x in questRegistry.GetKnownClassJobQuests(valueOrDefault).Where((QuestInfo x) =>
					{
						if (questRegistry.TryGetQuest(x.QuestId, out Quest quest))
						{
							IQuestInfo info = quest.Info;
							QuestInfo questInfo = info as QuestInfo;
							if (questInfo != null)
							{
								if (shadowbringersRoleQuestChapters.Contains(questInfo.NewGamePlusChapter))
								{
									return !QuestData.FinalShadowbringersRoleQuests.Any(IsQuestComplete);
								}
								if (QuestData.AllRoleQuestChapters.Any((IReadOnlyList<uint> y) => y.Contains(questInfo.NewGamePlusChapter)))
								{
									return false;
								}
								return true;
							}
						}
						return false;
					})
					select x.QuestId);
			}
		}
		return list.Where(questRegistry.IsKnownQuest).ToList();
	}

	public unsafe bool IsReadyToAcceptQuest(ElementId questId, bool ignoreLevel = false)
	{
		questRegistry.TryGetQuest(questId, out Quest quest);
		if (quest != null)
		{
			IQuestInfo info = quest.Info;
			if (info != null && info.IsRepeatable)
			{
				if (IsQuestAccepted(questId))
				{
					return false;
				}
				if (questId is QuestId questId2 && IsDailyAlliedSocietyQuest(questId2))
				{
					if (((QuestManager)QuestManager.Instance()).IsDailyQuestCompleted(questId.Value))
					{
						return false;
					}
					if (!IsDailyAlliedSocietyQuestAndAvailableToday(questId2))
					{
						return false;
					}
				}
				else if (IsQuestComplete(questId))
				{
					return false;
				}
				goto IL_0077;
			}
		}
		if (IsQuestAcceptedOrComplete(questId))
		{
			return false;
		}
		goto IL_0077;
		IL_0077:
		if (!ignoreLevel)
		{
			short currentLevel = ((PlayerState)PlayerState.Instance()).CurrentLevel;
			if (currentLevel != 0 && quest != null && quest.Info.Level > currentLevel)
			{
				return false;
			}
		}
		if (IsQuestUnobtainable(questId))
		{
			return false;
		}
		bool item = IsQuestLocked(questId).isLocked;
		return !item;
	}

	public bool IsQuestAcceptedOrComplete(ElementId elementId)
	{
		if (!IsQuestComplete(elementId))
		{
			return IsQuestAccepted(elementId);
		}
		return true;
	}

	public bool IsQuestAccepted(ElementId elementId)
	{
		if (elementId is QuestId questId)
		{
			return IsQuestAccepted(questId);
		}
		if (elementId is SatisfactionSupplyNpcId)
		{
			return false;
		}
		if (elementId is AlliedSocietyDailyId)
		{
			return false;
		}
		if (elementId is UnlockLinkId)
		{
			return false;
		}
		throw new ArgumentOutOfRangeException("elementId");
	}

	public unsafe static bool IsQuestAccepted(QuestId questId)
	{
		return ((QuestManager)QuestManager.Instance()).IsQuestAccepted(questId.Value);
	}

	public bool IsQuestComplete(ElementId elementId)
	{
		if (elementId is QuestId questId)
		{
			return IsQuestComplete(questId);
		}
		if (elementId is SatisfactionSupplyNpcId)
		{
			return false;
		}
		if (elementId is AlliedSocietyDailyId)
		{
			return false;
		}
		if (elementId is UnlockLinkId unlockLinkId)
		{
			return IsUnlockLinkUnlocked(unlockLinkId);
		}
		throw new ArgumentOutOfRangeException("elementId");
	}

	public bool IsQuestComplete(QuestId questId)
	{
		return QuestManager.IsQuestComplete(questId.Value);
	}

	public unsafe bool IsUnlockLinkUnlocked(UnlockLinkId unlockLinkId)
	{
		return ((UIState)UIState.Instance()).IsUnlockLinkUnlocked((uint)unlockLinkId.Value);
	}

	public unsafe bool IsQuestFinishedForPriorityRemoval(ElementId elementId)
	{
		if (elementId is QuestId questId && IsDailyAlliedSocietyQuest(questId))
		{
			if (IsQuestAccepted(questId))
			{
				return false;
			}
			return ((QuestManager)QuestManager.Instance()).IsDailyQuestCompleted(questId.Value);
		}
		return IsQuestComplete(elementId);
	}

	public (bool isLocked, string[]? reasons) IsQuestLocked(ElementId elementId, ElementId? extraCompletedQuest = null)
	{
		if (elementId is QuestId questId)
		{
			return IsQuestLocked(questId, extraCompletedQuest);
		}
		if (elementId is SatisfactionSupplyNpcId satisfactionSupplyNpcId)
		{
			return (isLocked: IsQuestLocked(satisfactionSupplyNpcId), reasons: null);
		}
		if (elementId is AlliedSocietyDailyId alliedSocietyDailyId)
		{
			return (isLocked: IsQuestLocked(alliedSocietyDailyId), reasons: null);
		}
		if (elementId is UnlockLinkId unlockLinkId)
		{
			return (isLocked: IsQuestLocked(unlockLinkId), reasons: null);
		}
		throw new ArgumentOutOfRangeException("elementId");
	}

	private unsafe (bool isLocked, string[]? reasons) IsQuestLocked(QuestId questId, ElementId? extraCompletedQuest = null)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0113: Unknown result type (might be due to invalid IL or missing references)
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		PlayerState* ptr = PlayerState.Instance();
		List<string> list = new List<string>();
		QuestInfo questInfo = (QuestInfo)questData.GetQuestInfo(questId);
		if ((int)questInfo.GrandCompany != 0)
		{
			if (questInfo.GrandCompany != GetGrandCompany())
			{
				list.Add(LocalizeShortcut._L("GC"));
			}
			if (questInfo.GrandCompanyRank > GetGrandCompanyRank())
			{
				list.Add(LocalizeShortcut._L("Rank"));
			}
		}
		int num;
		if (questInfo.NewGamePlusChapter != 0)
		{
			num = (QuestData.JobToClassQuestChapterIds.Values.Any((ImmutableList<uint> x) => x.Contains(questInfo.NewGamePlusChapter)) ? 1 : 0);
			if (num != 0 && questInfo.ClassJobs.Count >= 1 && questInfo.ClassJobs.Count <= 2)
			{
				Span<short> classJobLevels = ((PlayerState)PlayerState.Instance()).ClassJobLevels;
				ClassJob data = questInfo.ClassJobs[0].GetData();
				sbyte expArrayIndex = data.ExpArrayIndex;
				if (expArrayIndex >= 0 && classJobLevels.Length > expArrayIndex && classJobLevels[expArrayIndex] < questInfo.Level)
				{
					list.Add($"{LocalizeShortcut._L("Low level")} ({questInfo.ClassJobs[0]})");
				}
			}
		}
		else
		{
			num = 0;
		}
		if (num != 0 && questInfo.ClassJobs.Count > 5)
		{
			Span<short> classJobLevels2 = ((PlayerState)PlayerState.Instance()).ClassJobLevels;
			int highest = ((ReadOnlySpan<short>)classJobLevels2).IndexOf(classJobLevels2.ToArray().Max());
			Job? job = questInfo.ClassJobs.Where((Job x) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				//IL_0006: Unknown result type (might be due to invalid IL or missing references)
				ClassJob data2 = x.GetData();
				return data2.ExpArrayIndex == highest;
			}).FirstOrNull();
			if (job.HasValue && classJobLevels2[highest] < questInfo.Level)
			{
				list.Add($"{LocalizeShortcut._L("Low level")} ({ClassJobUtils.ClassToJobStone(job.Value).Item1})");
			}
		}
		if (questInfo.AlliedSociety != EAlliedSociety.None)
		{
			if (questInfo.IsRepeatable)
			{
				if (!IsDailyAlliedSocietyQuestAndAvailableToday(questId))
				{
					list.Add(LocalizeShortcut._L("Daily unavailable"));
				}
			}
			else if (!IsAlliedSocietyStoryQuestAvailable(questId))
			{
				list.Add(LocalizeShortcut._L("Society rep"));
			}
		}
		if (QuestData.DeliveryMoogleQuests.Contains(questInfo.QuestId))
		{
			byte b = ((PlayerState)ptr).DeliveryLevel;
			if (extraCompletedQuest != null && questData.TryGetQuestInfo(extraCompletedQuest, out IQuestInfo questInfo2) && questInfo2 is QuestInfo { IsMoogleDeliveryQuest: not false })
			{
				b++;
			}
			if (questInfo.MoogleDeliveryLevel > b)
			{
				list.Add(LocalizeShortcut._L("Carrier level"));
			}
		}
		if (new ushort[3] { 1432, 1433, 1434 }.Contains(questId.Value) && ((RetainerManager)RetainerManager.Instance()).MaxRetainerEntitlement == 0)
		{
			list.Add(LocalizeShortcut._L("Retainers"));
		}
		if (!HasCompletedPreviousQuests(questInfo, extraCompletedQuest, out var count))
		{
			list.Add(LocalizeShortcut._L("Prev quest") + $" ({count + 1})");
		}
		if (!HasCompletedPreviousInstances(questInfo))
		{
			list.Add(LocalizeShortcut._L("Prev instance"));
		}
		if (questRegistry.TryGetQuest(questId, out Quest quest))
		{
			EAetheryteLocation? firstLockedAetheryte = GetFirstLockedAetheryte(quest);
			if (firstLockedAetheryte.HasValue)
			{
				EAetheryteLocation valueOrDefault = firstLockedAetheryte.GetValueOrDefault();
				if (valueOrDefault.TrySpecialAethernet(out var cityState) && cityState.HasValue)
				{
					EAetheryteLocation valueOrDefault2 = cityState.GetValueOrDefault();
					if (QuestData.AethernetUnlockQuests.TryGetValue(valueOrDefault2, out (char, ushort[]) value) && !value.Item2.FromNumericListOfQuests().Any((ElementId q) => q == questId || IsQuestAcceptedOrComplete(q)))
					{
						list.Add(LocalizeShortcut._LF("Aethernet locked ({0}): {{1}}", value.Item1, valueOrDefault));
					}
				}
				else
				{
					list.Add(LocalizeShortcut._LF("Aetheryte locked: {0}", valueOrDefault));
				}
			}
		}
		if (!(questId.Value switch
		{
			432 => AllMountsUnlocked(28, 29, 30, 31, 40, 43), 
			1550 => AllMountsUnlocked(75, 76, 77, 78, 90, 98, 104), 
			3200 => AllMountsUnlocked(115, 116, 133, 144, 158, 172, 182), 
			4057 => AllMountsUnlocked(189, 192, 205, 217, 226, 238, 249), 
			4795 => AllMountsUnlocked(261, 262, 293, 306, 315, 325, 332), 
			5469 => AllMountsUnlocked(345, 346, 363, 389, 407, 422, 444), 
			576 => RaceChocoboRank40(), 
			4081 => IsAchievementComplete(2819), 
			3195 => IsUnlockLinkUnlocked(new UnlockLinkId(113)), 
			2387 => IsAchievementComplete(1580), 
			1557 => IsAchievementComplete(1580), 
			3131 => IsAchievementComplete(1580), 
			5459 => IsAchievementComplete(3892, 3893, 3894), 
			3006 => IsAchievementComplete(1972), 
			3140 => IsAchievementComplete(2070), 
			3178 => IsAchievementComplete(2186), 
			3730 => IsAchievementComplete(2428), 
			3731 => IsAchievementComplete(2429), 
			3890 => IsAchievementComplete(2627), 
			4080 => IsAchievementComplete(2837), 
			4524 => IsAchievementComplete(3062), 
			4525 => IsAchievementComplete(3063), 
			4716 => IsAchievementComplete(3167), 
			4816 => IsAchievementComplete(3355), 
			5240 => IsAchievementComplete(3596), 
			5461 => IsAchievementComplete(3990), 
			3153 => DomanEnclaveStoryProgress(75), 
			_ => true, 
		}))
		{
			list.Add(LocalizeShortcut._L("Prerequisites not met"));
		}
		if (questInfo.IsSeasonalEvent && !EventInfoComponent.EventQuests.Any((EventInfoComponent.EventQuest eq) => eq.QuestIds.Contains(questId) && (!eq.StartsAtUtc.HasValue || eq.StartsAtUtc < DateTime.UtcNow) && eq.EndsAtUtc >= DateTime.UtcNow))
		{
			list.Add(LocalizeShortcut._L("Limited time event"));
		}
		return (isLocked: list.Count > 0, reasons: list.ToArray());
	}

	private unsafe bool DomanEnclaveStoryProgress(byte milestone)
	{
		DomanEnclaveManager* ptr = DomanEnclaveManager.Instance();
		if (((DomanEnclaveManager)ptr).IsLoaded)
		{
			return ((DomanEnclaveState)(&((DomanEnclaveManager)ptr).State)).CurrentMilestone >= milestone;
		}
		return false;
	}

	private unsafe bool AllMountsUnlocked(params ushort[] mounts)
	{
		return mounts.All((ushort x) => ((PlayerState)PlayerState.Instance()).IsMountUnlocked((uint)x));
	}

	private unsafe bool RaceChocoboRank40()
	{
		return ((RaceChocoboManager)RaceChocoboManager.Instance()).Rank >= 40;
	}

	private unsafe bool IsAchievementComplete(params int[] achievementIds)
	{
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		if (!((Achievement)Achievement.Instance()).IsLoaded())
		{
			if (!_achievementsRequested)
			{
				((AgentAchievement)AgentAchievement.Instance()).Show();
			}
			_achievementsRequested = true;
			return false;
		}
		if (_achievementsRequested)
		{
			((AgentAchievement)AgentAchievement.Instance()).Hide();
			_achievementsRequested = false;
		}
		return ((IEnumerable<int>)achievementIds).All((Func<int, bool>)((Achievement)(object)(*Achievement.Instance())).IsComplete);
	}

	private bool IsQuestLocked(SatisfactionSupplyNpcId satisfactionSupplyNpcId)
	{
		SatisfactionSupplyInfo questInfo = (SatisfactionSupplyInfo)questData.GetQuestInfo(satisfactionSupplyNpcId);
		int count;
		return !HasCompletedPreviousQuests(questInfo, null, out count);
	}

	private unsafe bool IsQuestLocked(AlliedSocietyDailyId alliedSocietyDailyId)
	{
		byte beastTribeRank = ((PlayerState)PlayerState.Instance()).GetBeastTribeRank(alliedSocietyDailyId.AlliedSociety);
		if (beastTribeRank != 0)
		{
			return beastTribeRank < alliedSocietyDailyId.Rank;
		}
		return true;
	}

	private static bool IsQuestLocked(UnlockLinkId unlockLinkId)
	{
		return IsQuestUnobtainable(unlockLinkId);
	}

	public bool IsDailyAlliedSocietyQuest(QuestId questId)
	{
		QuestInfo questInfo = (QuestInfo)questData.GetQuestInfo(questId);
		if (questInfo.AlliedSociety != EAlliedSociety.None)
		{
			return questInfo.IsRepeatable;
		}
		return false;
	}

	public bool IsDailyAlliedSocietyQuestAndAvailableToday(QuestId questId)
	{
		if (!IsDailyAlliedSocietyQuest(questId))
		{
			return false;
		}
		QuestInfo questInfo = (QuestInfo)questData.GetQuestInfo(questId);
		return alliedSocietyQuestFunctions.GetAvailableAlliedSocietyQuests(questInfo.AlliedSociety).Contains(questId);
	}

	public bool IsAlliedSocietyStoryQuestAvailable(QuestId questId)
	{
		QuestInfo questInfo = (QuestInfo)questData.GetQuestInfo(questId);
		var (eAlliedSocietyRank, num, num2) = GetAlliedSocietyRankAndRep(questInfo.AlliedSociety);
		if ((int)eAlliedSocietyRank <= (int)questInfo.AlliedSocietyRank)
		{
			return num >= num2;
		}
		return true;
	}

	public unsafe (EAlliedSocietyRank, ushort, ushort) GetAlliedSocietyRankAndRep(EAlliedSociety alliedSociety)
	{
		return ((EAlliedSocietyRank)((PlayerState)PlayerState.Instance()).GetBeastTribeRank((byte)alliedSociety), ((PlayerState)PlayerState.Instance()).GetBeastTribeCurrentReputation((byte)alliedSociety), ((PlayerState)PlayerState.Instance()).GetBeastTribeNeededReputation((byte)alliedSociety));
	}

	public bool IsQuestUnobtainable(ElementId elementId, ElementId? extraCompletedQuest = null)
	{
		if (elementId is QuestId questId)
		{
			return IsQuestUnobtainable(questId, extraCompletedQuest);
		}
		if (elementId is UnlockLinkId unlockLinkId)
		{
			return IsQuestUnobtainable(unlockLinkId);
		}
		return false;
	}

	public unsafe bool IsQuestUnobtainable(QuestId questId, ElementId? extraCompletedQuest = null)
	{
		PlayerState* ptr = PlayerState.Instance();
		QuestInfo questInfo = (QuestInfo)questData.GetQuestInfo(questId);
		if ((int)questInfo.Expansion > (int)((PlayerState)ptr).MaxExpansion)
		{
			return true;
		}
		if (((PlayerState)ptr).MaxLevel == 80 && ((PlayerState)ptr).MaxExpansion == 3 && new ushort[3] { 1432, 1433, 1434 }.Contains(questId.Value))
		{
			return true;
		}
		if (questInfo.QuestLocks.Count > 0)
		{
			int num = Enumerable.Count(questInfo.QuestLocks, (QuestId x) => IsQuestComplete(x) || x.Equals(extraCompletedQuest));
			if (questInfo.QuestLockJoin == EQuestJoin.All && questInfo.QuestLocks.Count == num)
			{
				return true;
			}
			if (questInfo.QuestLockJoin == EQuestJoin.AtLeastOne && num > 0)
			{
				return true;
			}
		}
		if (questData.GetLockedClassQuests().Contains(questId))
		{
			return true;
		}
		byte startTown = ((PlayerState)ptr).StartTown;
		if (questInfo.StartingCity > 0 && questInfo.StartingCity != startTown)
		{
			return true;
		}
		if (questId.Value == 674 && startTown == 3)
		{
			return true;
		}
		if (questId.Value == 673 && startTown != 3)
		{
			return true;
		}
		Dictionary<ushort, Job> dictionary = new Dictionary<ushort, Job>
		{
			{
				108,
				Job.MRD
			},
			{
				109,
				Job.ACN
			},
			{
				85,
				Job.LNC
			},
			{
				123,
				Job.ARC
			},
			{
				124,
				Job.CNJ
			},
			{
				568,
				Job.GLA
			},
			{
				569,
				Job.PGL
			},
			{
				570,
				Job.THM
			}
		};
		if (dictionary.TryGetValue(questId.Value, out var value) && dictionary.Any((KeyValuePair<ushort, Job> x) => IsQuestAcceptedOrComplete(new QuestId(x.Key))) && (uint)((PlayerState)ptr).FirstClass != (uint)value)
		{
			return true;
		}
		if (IsQuestRemoved(questId))
		{
			return true;
		}
		return false;
	}

	private static bool IsQuestUnobtainable(UnlockLinkId unlockLinkId)
	{
		if (unlockLinkId.Value == 506)
		{
			return !IsFestivalActive(160, (ushort)2);
		}
		if (unlockLinkId.Value == 568)
		{
			return !IsFestivalActive(160, (ushort)3);
		}
		return true;
	}

	private unsafe static bool IsFestivalActive(ushort id, ushort? phase = null)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		for (int i = 0; i < ((GameMain)GameMain.Instance()).ActiveFestivals.Length; i++)
		{
			Festival val = ((GameMain)GameMain.Instance()).ActiveFestivals[i];
			if (val.Id == id)
			{
				if (phase.HasValue)
				{
					return val.Phase == phase;
				}
				return true;
			}
		}
		return false;
	}

	public static bool IsQuestRemoved(ElementId elementId)
	{
		if (elementId is QuestId questId)
		{
			return IsQuestRemoved(questId);
		}
		return false;
	}

	private static bool IsQuestRemoved(QuestId questId)
	{
		ushort value = questId.Value;
		if (value == 487 || (uint)(value - 1428) <= 1u)
		{
			return true;
		}
		return false;
	}

	private bool HasCompletedPreviousQuests(IQuestInfo questInfo, ElementId? extraCompletedQuest, out int count)
	{
		count = questInfo.PreviousQuests.Count;
		if (count == 0)
		{
			return true;
		}
		count = Enumerable.Count(questInfo.PreviousQuests, (PreviousQuestInfo x) => HasEnoughProgressOnPreviousQuest(x) || x.QuestId.Equals(extraCompletedQuest));
		if (questInfo.PreviousQuestJoin == EQuestJoin.All && questInfo.PreviousQuests.Count == count)
		{
			return true;
		}
		if (questInfo.PreviousQuestJoin == EQuestJoin.AtLeastOne && count > 0)
		{
			return true;
		}
		return false;
	}

	private bool HasEnoughProgressOnPreviousQuest(PreviousQuestInfo previousQuestInfo)
	{
		if (IsQuestComplete(previousQuestInfo.QuestId))
		{
			return true;
		}
		if (previousQuestInfo.Sequence != 0 && IsQuestAccepted(previousQuestInfo.QuestId))
		{
			QuestProgressInfo questProgressInfo = GetQuestProgressInfo(previousQuestInfo.QuestId);
			if (questProgressInfo != null)
			{
				return questProgressInfo.Sequence >= previousQuestInfo.Sequence;
			}
			return false;
		}
		return false;
	}

	private static bool HasCompletedPreviousInstances(QuestInfo questInfo)
	{
		if (questInfo.PreviousInstanceContent.Count == 0)
		{
			return true;
		}
		int num = Enumerable.Count(questInfo.PreviousInstanceContent, (ushort x) => UIState.IsInstanceContentCompleted((uint)x));
		if (questInfo.PreviousInstanceContentJoin == EQuestJoin.All && questInfo.PreviousInstanceContent.Count == num)
		{
			return true;
		}
		if (questInfo.PreviousInstanceContentJoin == EQuestJoin.AtLeastOne && num > 0)
		{
			return true;
		}
		return false;
	}

	public unsafe bool IsClassJobUnlocked(Job classJob)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		ClassJob row = dataManager.GetExcelSheet<ClassJob>((Nullable)null, (string)null).GetRow((uint)classJob);
		ushort num = (ushort)row.UnlockQuest.RowId;
		if (num != 0)
		{
			return IsQuestComplete(new QuestId(num));
		}
		PlayerState* ptr = PlayerState.Instance();
		if (ptr != null)
		{
			return ((PlayerState)ptr).ClassJobLevels[row.ExpArrayIndex] > 0;
		}
		return false;
	}

	public bool IsJobUnlocked(Job classJob)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		ClassJob row = dataManager.GetExcelSheet<ClassJob>((Nullable)null, (string)null).GetRow((uint)classJob);
		return IsClassJobUnlocked((Job)row.ClassJobParent.RowId);
	}

	public unsafe GrandCompany GetGrandCompany()
	{
		return (GrandCompany)((PlayerState)PlayerState.Instance()).GrandCompany;
	}

	public unsafe QuestInfo.EGrandCompanyRank GetGrandCompanyRank()
	{
		return (QuestInfo.EGrandCompanyRank)((PlayerState)PlayerState.Instance()).GetGrandCompanyRank();
	}

	public bool IsMainScenarioQuestComplete()
	{
		return IsQuestComplete(questData.LastMainScenarioQuestId);
	}
}
