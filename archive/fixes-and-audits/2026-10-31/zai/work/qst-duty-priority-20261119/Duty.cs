using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Shared;
using Questionable.Controller.Utils;
using Questionable.Data;
using Questionable.Domain;
using Questionable.External;
using Questionable.Functions;
using Questionable.Gear;
using Questionable.Model.Common;
using Questionable.Model.Questing;
using Questionable.Utils;

namespace Questionable.Controller.Steps.Interactions;

internal static class Duty
{
	internal sealed class Factory(AutoDutyIpc autoDutyIpc, TerritoryData territoryData, Configuration configuration) : ITaskFactory
	{
		public unsafe IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
		{
			if (step.InteractionType != EInteractionType.Duty)
			{
				yield break;
			}
			ArgumentNullException.ThrowIfNull(step.DutyOptions, "step.DutyOptions");
			bool flag = !((!step.DutyOptions.CanUnsync) ?? false);
			AutoDutyIpc.DutyMode dutyMode = AutoDutyIpc.DutyMode.Support;
			ElementId id;
			if (flag)
			{
				id = quest.Id;
				if (id is QuestId)
				{
					ushort value = id.Value;
					if (value >= 357 && value <= 360)
					{
						dutyMode = AutoDutyIpc.DutyMode.Regular;
						goto IL_01d5;
					}
				}
			}
			id = quest.Id;
			if (id is QuestId)
			{
				ushort value = id.Value;
				if ((uint)value <= 4733u)
				{
					if (value == 4646 || value == 4733)
					{
						goto IL_0112;
					}
				}
				else if (value == 4789 || value == 5441)
				{
					goto IL_0112;
				}
			}
			bool flag2 = false;
			goto IL_011a;
			IL_0112:
			flag2 = true;
			goto IL_011a;
			IL_01d5:
			if (!configuration.Duties.RunInstancedContentWithAutoDuty || !autoDutyIpc.HasPath(step.DutyOptions.ContentFinderConditionId) || (!autoDutyIpc.IsConfiguredToRunContent(step.DutyOptions) && dutyMode == AutoDutyIpc.DutyMode.Support))
			{
				if (!step.DutyOptions.LowPriority)
				{
					yield return new OpenDutyFinderTask(step.DutyOptions.ContentFinderConditionId);
				}
				yield break;
			}
			yield return new StartAutoDutyTask(step.DutyOptions.ContentFinderConditionId, dutyMode, flag);
			yield return new WaitAutoDutyTask(step.DutyOptions.ContentFinderConditionId);
			if (!QuestWorkUtils.HasCompletionFlags(step.CompletionQuestVariablesFlags))
			{
				yield return new WaitAtEnd.WaitNextStepOrSequence();
			}
			yield break;
			IL_011a:
			TerritoryData.ContentFinderConditionData contentFinderConditionData;
			if (flag2)
			{
				if (!autoDutyIpc.IsConfiguredToRunContent(step.DutyOptions))
				{
					yield return new OpenVariantDFTask(step.DutyOptions.ContentFinderConditionId);
					yield break;
				}
				dutyMode = AutoDutyIpc.DutyMode.Variant;
			}
			else if (flag && configuration.Duties.RunUnsynced && territoryData.TryGetContentFinderCondition(step.DutyOptions.ContentFinderConditionId, out contentFinderConditionData) && ((PlayerState)PlayerState.Instance()).CurrentLevel - 20 >= contentFinderConditionData.ClassJobLevelSync && !contentFinderConditionData.ContentType.Equals(EContentType.Trials))
			{
				dutyMode = AutoDutyIpc.DutyMode.Regular;
			}
			goto IL_01d5;
		}
	}

	internal sealed record StartAutoDutyTask(uint ContentFinderConditionId, AutoDutyIpc.DutyMode DutyMode, bool AllowUnsync = true) : ITask
	{
		public override string ToString()
		{
			return $"StartAutoDuty({ContentFinderConditionId}, {DutyMode})";
		}
	}

	internal sealed class StartAutoDutyExecutor(GearStatsCalculator gearStatsCalculator, AutoDutyIpc autoDutyIpc, TerritoryData territoryData, Configuration configuration, IClientState clientState, IChatGui chatGui, SendNotification.Executor sendNotificationExecutor) : TaskExecutor<StartAutoDutyTask>, ITaskExecutor.IStoppableTaskExecutor, ITaskExecutor
	{
		public override ETaskResult Update()
		{
			if (!territoryData.TryGetContentFinderCondition(Task.ContentFinderConditionId, out TerritoryData.ContentFinderConditionData contentFinderConditionData))
			{
				throw new TaskException("Failed to get territory ID for content finder condition");
			}
			if (clientState.TerritoryType != contentFinderConditionData.TerritoryId)
			{
				return ETaskResult.StillRunning;
			}
			return ETaskResult.TaskComplete;
		}

		public void StopNow()
		{
			autoDutyIpc.Stop();
		}

		public override bool ShouldInterruptOnDamage()
		{
			return false;
		}

		protected unsafe override bool Start()
		{
			if (!territoryData.TryGetContentFinderCondition(Task.ContentFinderConditionId, out TerritoryData.ContentFinderConditionData contentFinderConditionData))
			{
				throw new TaskException("Failed to get territory ID for content finder condition");
			}
			AutoDutyIpc.DutyMode dutyMode = Task.DutyMode;
			InventoryManager* ptr = InventoryManager.Instance();
			if (ptr == null)
			{
				throw new TaskException("Inventory unavailable");
			}
			InventoryContainer* inventoryContainer = ((InventoryManager)ptr).GetInventoryContainer((InventoryType)1000);
			if (inventoryContainer == null)
			{
				throw new TaskException("Equipped items unavailable");
			}
			short num = gearStatsCalculator.CalculateAverageItemLevel(inventoryContainer);
			if (contentFinderConditionData.RequiredItemLevel > num)
			{
				string text = LocalizeShortcut._LF("Could not use AutoDuty to queue for {0}, required item level: {1}, current item level: {2}.", contentFinderConditionData.Name, contentFinderConditionData.RequiredItemLevel, num);
				if (!sendNotificationExecutor.Start(new SendNotification.Task(EInteractionType.Duty, text)))
				{
					chatGui.PrintError(text, CommandHandler.MessageTag, (ushort?)(ushort)576);
				}
				return false;
			}
			if (Task.AllowUnsync && configuration.Duties.RunUnsynced && Task.DutyMode == AutoDutyIpc.DutyMode.Support && num - 200 >= contentFinderConditionData.RequiredItemLevel && !contentFinderConditionData.ContentType.Equals(EContentType.Trials))
			{
				dutyMode = AutoDutyIpc.DutyMode.Regular;
			}
			autoDutyIpc.StartInstance(Task.ContentFinderConditionId, dutyMode);
			return true;
		}
	}

	internal sealed record WaitAutoDutyTask(uint ContentFinderConditionId) : ITask
	{
		public override string ToString()
		{
			return $"Wait(AutoDuty, left instance {ContentFinderConditionId})";
		}
	}

	internal sealed class WaitAutoDutyExecutor(BossModIpc bossModIpc, AutoDutyIpc autoDutyIpc, TerritoryData territoryData, IClientState clientState) : TaskExecutor<WaitAutoDutyTask>, ITaskExecutor.IStoppableTaskExecutor, ITaskExecutor
	{
		public override ETaskResult Update()
		{
			if (!territoryData.TryGetContentFinderCondition(Task.ContentFinderConditionId, out TerritoryData.ContentFinderConditionData contentFinderConditionData))
			{
				throw new TaskException("Failed to get territory ID for content finder condition");
			}
			if (clientState.TerritoryType != contentFinderConditionData.TerritoryId && autoDutyIpc.IsStopped())
			{
				bossModIpc.UnsetBasicSettings();
				return ETaskResult.TaskComplete;
			}
			return ETaskResult.StillRunning;
		}

		public void StopNow()
		{
			autoDutyIpc.Stop();
		}

		public override bool ShouldInterruptOnDamage()
		{
			return false;
		}

		protected override bool Start()
		{
			return true;
		}
	}

	internal sealed record OpenDutyFinderTask(uint ContentFinderConditionId) : ITask
	{
		public override string ToString()
		{
			return $"OpenDutyFinder({ContentFinderConditionId})";
		}
	}

	internal sealed class OpenDutyFinderExecutor(GameFunctions gameFunctions, ICondition condition) : TaskExecutor<OpenDutyFinderTask>
	{
		protected override bool Start()
		{
			if (condition[(ConditionFlag)91])
			{
				return false;
			}
			gameFunctions.OpenDutyFinder(Task.ContentFinderConditionId);
			return true;
		}

		public override ETaskResult Update()
		{
			return ETaskResult.TaskComplete;
		}

		public override bool ShouldInterruptOnDamage()
		{
			return false;
		}
	}

	internal sealed record OpenVariantDFTask(uint ContentFinderConditionId) : ITask
	{
		public override string ToString()
		{
			return $"OpenVariantDF({ContentFinderConditionId})";
		}
	}

	internal sealed class OpenVariantDFExecutor(GameFunctions gameFunctions, ICondition condition) : TaskExecutor<OpenVariantDFTask>
	{
		protected override bool Start()
		{
			if (condition[(ConditionFlag)91])
			{
				return false;
			}
			gameFunctions.OpenVariantDF();
			return true;
		}

		public override ETaskResult Update()
		{
			return ETaskResult.TaskComplete;
		}

		public override bool ShouldInterruptOnDamage()
		{
			return false;
		}
	}
}
