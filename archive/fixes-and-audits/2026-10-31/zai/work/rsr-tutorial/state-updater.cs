using System;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.GameHelpers;
using RotationSolver.Basic;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Helpers;
using RotationSolver.Basic.Rotations;

namespace RotationSolver.Updaters;

internal static class StateUpdater
{
	private static readonly StatusID[] HellInACellStatuses = new StatusID[8]
	{
		StatusID.HellInACell,
		StatusID.HellInACell_4732,
		StatusID.HellInACell_4733,
		StatusID.HellInACell_4734,
		StatusID.HellInACell_4735,
		StatusID.HellInACell_4736,
		StatusID.HellInACell_4737,
		StatusID.HellInACell_4738
	};

	private static bool CanUseHealAction
	{
		get
		{
			if (!DataCenter.IsPvP)
			{
				if ((DataCenter.Role == JobRole.Healer || (bool)Service.Config.UseHealWhenNotAHealer) && (bool)Service.Config.AutoHeal)
				{
					if (!DataCenter.InCombat || !CustomRotation.IsLongerThan(Service.Config.AutoHealTimeToKill))
					{
						return Service.Config.HealOutOfCombat;
					}
					return true;
				}
				return false;
			}
			return true;
		}
	}

	public static void UpdateState()
	{
		DataCenter.CommandStatus = StatusFromCmdOrCondition();
		DataCenter.AutoStatus = StatusFromAutomatic();
		if (!DataCenter.InCombat && DataCenter.AttackedTargets.Count > 0)
		{
			DataCenter.ResetAllRecords();
		}
	}

	private static AutoStatus StatusFromAutomatic()
	{
		AutoStatus autoStatus = AutoStatus.None;
		if (ShouldAddNoCasting())
		{
			autoStatus |= AutoStatus.NoCasting;
		}
		if (ShouldAddDispel())
		{
			autoStatus |= AutoStatus.Dispel;
		}
		if (ShouldAddInterrupt())
		{
			autoStatus |= AutoStatus.Interrupt;
		}
		if (ShouldAddAntiKnockback())
		{
			autoStatus |= AutoStatus.AntiKnockback;
		}
		if (ShouldAddPositional())
		{
			autoStatus |= AutoStatus.Positional;
		}
		autoStatus |= StatusFromHealing();
		if (ShouldAddDefenseArea())
		{
			autoStatus |= AutoStatus.DefenseArea;
		}
		if (ShouldAddDefenseSingle())
		{
			autoStatus |= AutoStatus.DefenseSingle;
		}
		if (ShouldAddRaise())
		{
			autoStatus |= AutoStatus.Raise;
		}
		if (ShouldAddProvoke())
		{
			autoStatus |= AutoStatus.Provoke;
		}
		if (ShouldAddTankStance())
		{
			autoStatus |= AutoStatus.TankStance;
		}
		if (ShouldAddSpeed())
		{
			autoStatus |= AutoStatus.Speed;
		}
		return autoStatus;
	}

	private static bool ShouldAddNoCasting()
	{
		return DataCenter.IsHostileCastingStop;
	}

	private static bool ShouldAddDispel()
	{
		if (DataCenter.DispelTarget != null)
		{
			return true;
		}
		return false;
	}

	private static bool ShouldAddRaise()
	{
		return DataCenter.DeathTarget != null;
	}

	private static bool ShouldAddPositional()
	{
		if (DataCenter.Role == JobRole.Melee && ActionUpdater.NextGCDAction != null && (bool)Service.Config.AutoUseTrueNorth)
		{
			uint iD = ActionUpdater.NextGCDAction.ID;
			IBattleChara target = ActionUpdater.NextGCDAction.Target.Target;
			if (target == null)
			{
				return false;
			}
			if (((IGameObject)target).IsDead)
			{
				return false;
			}
			if (!((IGameObject)target).IsValid())
			{
				return false;
			}
			if (((IGameObject)target).Address == IntPtr.Zero)
			{
				return false;
			}
			try
			{
				if (ConfigurationHelper.ActionPositional.TryGetValue((ActionID)iD, out var value) && target.HasPositional() && value != target.FindEnemyPositional())
				{
					return true;
				}
			}
			catch
			{
				return false;
			}
		}
		return false;
	}

	private static bool ShouldAddDefenseArea()
	{
		if (DataCenter.InCombat && (bool)Service.Config.UseAoeDefense && DataCenter.IsHostileCastingAOE && !DataCenter.IsTyrantCastingSpecialIndicator())
		{
			return true;
		}
		if (DataCenter.InCombat && (bool)Service.Config.UseBmrTimeline && DataCenter.BMRNextRaidwideIn > 0.6f && DataCenter.BMRNextRaidwideIn <= Service.Config.BMRRaidwideMitWindow)
		{
			return true;
		}
		return false;
	}

	private static bool ShouldAddDefenseSingle()
	{
		if (!DataCenter.InCombat || !Service.Config.UseStDefense || DataCenter.IsTyrantCastingSpecialIndicator())
		{
			return false;
		}
		if (DataCenter.Role == JobRole.Healer)
		{
			if (DataCenter.IsHostileCastingToTank)
			{
				foreach (IBattleChara partyMember in DataCenter.PartyMembers)
				{
					int num = 0;
					foreach (IBattleChara allHostileTarget in DataCenter.AllHostileTargets)
					{
						if (((IGameObject)allHostileTarget).TargetObjectId == ((IGameObject)partyMember).GameObjectId)
						{
							num++;
						}
					}
					if (num == 1)
					{
						return true;
					}
				}
			}
			if ((bool)Service.Config.UseBmrTimeline && DataCenter.BMRNextTankbusterIn > 0.6f && DataCenter.BMRNextTankbusterIn <= Service.Config.BMRTankbusterMitWindow)
			{
				return true;
			}
		}
		if (DataCenter.Role == JobRole.Tank)
		{
			bool flag = false;
			if (DataCenter.NumberOfHostilesInMaxRange != 0)
			{
				flag = (float)DataCenter.NumberOfHostilesInRange / (float)DataCenter.NumberOfHostilesInMaxRange > 0.3f;
			}
			int num2 = 0;
			bool flag2 = false;
			IPlayerCharacter? val = Player.Object;
			ulong num3 = ((val != null) ? ((IGameObject)val).GameObjectId : 0);
			if (num3 != 0L)
			{
				foreach (IBattleChara allHostileTarget2 in DataCenter.AllHostileTargets)
				{
					if (((IGameObject)allHostileTarget2).TargetObjectId == num3 && allHostileTarget2.DistanceToPlayer() <= 3f)
					{
						num2++;
						if (!flag2 && allHostileTarget2.IsAttacked())
						{
							flag2 = true;
						}
					}
				}
			}
			if ((num2 >= Service.Config.AutoDefenseNumber && ObjectHelper.GetPlayerHealthRatio() <= Service.Config.HealthForAutoDefense) & flag & flag2)
			{
				return true;
			}
			if (DataCenter.IsHostileCastingToTank)
			{
				return true;
			}
			if ((bool)Service.Config.UseBmrTimeline && DataCenter.BMRNextTankbusterIn > 0.6f && DataCenter.BMRNextTankbusterIn <= Service.Config.BMRTankbusterMitWindow)
			{
				return true;
			}
		}
		return false;
	}

	private static bool AnyLivingHealerInParty()
	{
		foreach (IBattleChara partyMember in DataCenter.PartyMembers)
		{
			if (partyMember.IsJobCategory(JobRole.Healer) && !((IGameObject)partyMember).IsDead)
			{
				return true;
			}
		}
		return false;
	}

	private static bool NonHealerHealLogic()
	{
		if ((bool)Service.Config.OnlyHealAsNonHealIfNoHealers && DataCenter.Role != JobRole.Healer && AnyLivingHealerInParty())
		{
			return false;
		}
		return true;
	}

	private static AutoStatus StatusFromHealing()
	{
		if (!DataCenter.HPNotFull || !CanUseHealAction || DataCenter.IsTyrantCastingSpecialIndicator())
		{
			return AutoStatus.None;
		}
		if (!NonHealerHealLogic())
		{
			return AutoStatus.None;
		}
		AutoStatus autoStatus = AutoStatus.None;
		int num = 0;
		foreach (IBattleChara partyMember in DataCenter.PartyMembers)
		{
			if (partyMember.DoomNeedHealing())
			{
				num++;
			}
		}
		bool flag = !DataCenter.IsInM9S || !StatusHelper.PlayerHasStatus(isFromSelf: false, HellInACellStatuses);
		int num2 = ShouldHealSingle(StatusHelper.SingleHots, Service.Config.HealthSingleAbility, Service.Config.HealthSingleAbilityHot);
		int num3 = (flag ? ShouldHealSingle(StatusHelper.SingleHots, Service.Config.HealthSingleSpell, Service.Config.HealthSingleSpellHot) : 0);
		int count = DataCenter.PartyMembers.Count;
		float ratio = ((count > 2) ? SelfHealingOfTimeRatio(StatusHelper.AreaHots) : 0f);
		if (num > 1 || num2 > 2 || ShouldHealArea(count, Service.Config.HealthAreaAbility, Service.Config.HealthAreaAbilityHot, ratio))
		{
			autoStatus |= AutoStatus.HealAreaAbility;
		}
		if (flag && (num > 1 || num3 > 2 || ShouldHealArea(count, Service.Config.HealthAreaSpell, Service.Config.HealthAreaSpellHot, ratio)))
		{
			autoStatus |= AutoStatus.HealAreaSpell;
		}
		if ((bool)Service.Config.OnlyHealSelfWhenNoHealer && DataCenter.Role != JobRole.Healer)
		{
			bool flag2 = StatusHelper.PlayerDoomNeedHealing();
			if (flag2 || ShouldHealSelf(StatusHelper.SingleHots, Service.Config.HealthSingleAbility, Service.Config.HealthSingleAbilityHot))
			{
				autoStatus |= AutoStatus.HealSingleAbility;
			}
			if (flag && (flag2 || ShouldHealSelf(StatusHelper.SingleHots, Service.Config.HealthSingleSpell, Service.Config.HealthSingleSpellHot)))
			{
				autoStatus |= AutoStatus.HealSingleSpell;
			}
		}
		else
		{
			if (num > 0 || num2 > 0)
			{
				autoStatus |= AutoStatus.HealSingleAbility;
			}
			if (flag && (num > 0 || num3 > 0))
			{
				autoStatus |= AutoStatus.HealSingleSpell;
			}
		}
		return autoStatus;
	}

	private static bool ShouldHealArea(int partyCount, float healArea, float healAreaHot, float ratio)
	{
		if (partyCount <= 2)
		{
			return false;
		}
		if (partyCount <= 4)
		{
			if (DataCenter.PartyMembersDifferHP < Service.Config.HealthDifference)
			{
				return DataCenter.PartyMembersAverHP < Lerp(healArea, healAreaHot, ratio);
			}
			return false;
		}
		if (DataCenter.LowestPartyMembersDifferHP < Service.Config.HealthDifference)
		{
			return DataCenter.LowestPartyMembersAverHP < Lerp(healArea, healAreaHot, ratio);
		}
		return false;
	}

	private static bool ShouldAddAntiKnockback()
	{
		if (DataCenter.InCombat && DataCenter.IsInWindurst && StatusHelper.PlayerHasStatus(false, StatusID.WesterlyWinds) && StatusHelper.PlayerWillStatusEndGCD(2u, 0f, false, StatusID.WesterlyWinds))
		{
			return true;
		}
		if (DataCenter.InCombat && DataCenter.IsInWindurst && StatusHelper.PlayerHasStatus(false, StatusID.EasterlyWinds) && StatusHelper.PlayerWillStatusEndGCD(2u, 0f, false, StatusID.EasterlyWinds))
		{
			return true;
		}
		if (DataCenter.InCombat && (bool)Service.Config.UseKnockback && DataCenter.AreHostilesCastingKnockback)
		{
			return true;
		}
		if (DataCenter.InCombat && (bool)Service.Config.UseBmrTimeline && DataCenter.BMRNextKnockbackIn > 0.6f && DataCenter.BMRNextKnockbackIn <= Service.Config.BMRKnockbackWindow)
		{
			return true;
		}
		return false;
	}

	private static bool ShouldAddProvoke()
	{
		if (DataCenter.ProvokeTarget != null && (DataCenter.InCombat || (bool)Service.Config.ProvokeAnything) && (DataCenter.Role == JobRole.Tank || StatusHelper.PlayerHasStatus(true, StatusID.VariantUltimatumSet)))
		{
			if (!Service.Config.AutoProvokeForTank)
			{
				return CountAllianceTanks() < 2;
			}
			return true;
		}
		return false;
	}

	private static bool ShouldAddInterrupt()
	{
		if (DataCenter.InCombat && DataCenter.InterruptTarget != null)
		{
			return Service.Config.InterruptibleMoreCheck;
		}
		return false;
	}

	private static bool ShouldAddTankStance()
	{
		if ((bool)Service.Config.AutoTankStance && DataCenter.Role == JobRole.Tank && !CustomRotation.HasTankStance)
		{
			return !AnyAllianceTankWithStance();
		}
		return false;
	}

	private static bool ShouldAddSpeed()
	{
		if (DataCenter.IsMoving && DataCenter.NotInCombatDelay && DataCenter.IsInDuty && (bool)Service.Config.AutoSpeedOutOfCombat)
		{
			return true;
		}
		if (DataCenter.IsMoving && DataCenter.NotInCombatDelay && !DataCenter.IsInDuty && (bool)Service.Config.AutoSpeedOutOfCombatNoDuty)
		{
			return true;
		}
		if ((bool)Service.Config.AutoSprintWithTank && DataCenter.IsMoving && DataCenter.Role != JobRole.Tank && !StatusHelper.PlayerHasStatus(false, StatusID.Sprint) && AnyPartyTankSprinting())
		{
			return true;
		}
		return false;
	}

	private static float SelfHealingOfTimeRatio(params StatusID[] statusIds)
	{
		if (Player.Object == null)
		{
			return 0f;
		}
		float num = StatusHelper.PlayerStatusTime(isFromSelf: false, statusIds);
		return Math.Min(1f, num / 15f);
	}

	private static float GetHealingOfTimeRatio(IBattleChara target, params StatusID[] statusIds)
	{
		float num = target.StatusTime(isFromSelf: false, statusIds);
		return Math.Min(1f, num / 15f);
	}

	private static int ShouldHealSingle(StatusID[] hotStatus, float healSingle, float healSingleHot)
	{
		int num = 0;
		foreach (IBattleChara partyMember in DataCenter.PartyMembers)
		{
			if (ShouldHealSingle(partyMember, hotStatus, healSingle, healSingleHot))
			{
				num++;
			}
		}
		return num;
	}

	private static bool ShouldHealSelf(StatusID[] hotStatus, float healSingle, float healSingleHot)
	{
		if (Player.Object == null)
		{
			return false;
		}
		if (((IBattleChara)Player.Object).StatusList == null)
		{
			return false;
		}
		if (DataCenter.IsPvP && StatusHelper.PlayerHasStatus(false, StatusID.Mounted))
		{
			return false;
		}
		if (DataCenter.IsInWindurst && StatusHelper.PlayerHasStatus(false, StatusID.HpRecoveryDown))
		{
			return false;
		}
		bool flag = StatusHelper.PlayerDoomNeedHealing();
		float ratio = (flag ? 0f : GetHealingOfTimeRatio((IBattleChara)(object)Player.Object, hotStatus));
		float num = (flag ? 0.2f : ObjectHelper.GetPlayerHealthRatio());
		if (num == 0f || !StatusHelper.PlayerNoNeedHealingInvuln())
		{
			return false;
		}
		return num < Lerp(healSingle, healSingleHot, ratio);
	}

	private static bool ShouldHealSingle(IBattleChara target, StatusID[] hotStatus, float healSingle, float healSingleHot)
	{
		if (target == null)
		{
			return false;
		}
		if (target.StatusList == null)
		{
			return false;
		}
		if (DataCenter.IsInWindurst && target.HasStatus(false, StatusID.HpRecoveryDown))
		{
			return false;
		}
		if (DataCenter.IsPvP && target.HasStatus(false, StatusID.Mounted))
		{
			return false;
		}
		float ratio = (target.DoomNeedHealing() ? 0f : GetHealingOfTimeRatio(target, hotStatus));
		float healthRatio = target.GetHealthRatio();
		if (healthRatio == 0f || !target.NoNeedHealingInvuln())
		{
			return false;
		}
		return healthRatio < Lerp(healSingle, healSingleHot, ratio);
	}

	private static float Lerp(float a, float b, float ratio)
	{
		return a + (b - a) * ratio;
	}

	private static AutoStatus StatusFromCmdOrCondition()
	{
		AutoStatus autoStatus = DataCenter.SpecialType switch
		{
			SpecialCommandType.NoCasting => AutoStatus.NoCasting, 
			SpecialCommandType.HealArea => AutoStatus.HealAreaAbility | AutoStatus.HealAreaSpell, 
			SpecialCommandType.HealSingle => AutoStatus.HealSingleAbility | AutoStatus.HealSingleSpell, 
			SpecialCommandType.DefenseArea => AutoStatus.DefenseArea, 
			SpecialCommandType.DefenseSingle => AutoStatus.DefenseSingle, 
			SpecialCommandType.DispelStancePositional => AutoStatus.TankStance | AutoStatus.Dispel | AutoStatus.Positional, 
			SpecialCommandType.RaiseShirk => AutoStatus.Raise | AutoStatus.Shirk, 
			SpecialCommandType.MoveForward => AutoStatus.MoveForward, 
			SpecialCommandType.MoveBack => AutoStatus.MoveBack, 
			SpecialCommandType.AntiKnockback => AutoStatus.AntiKnockback, 
			SpecialCommandType.Burst => AutoStatus.Burst, 
			SpecialCommandType.Speed => AutoStatus.Speed, 
			SpecialCommandType.Intercepting => AutoStatus.Intercepting, 
			_ => AutoStatus.None, 
		};
		if (!autoStatus.HasFlag(AutoStatus.Burst) && (bool)Service.Config.AutoBurst)
		{
			autoStatus |= AutoStatus.Burst;
		}
		return autoStatus;
	}

	private static int CountAllianceTanks()
	{
		int num = 0;
		foreach (IBattleChara allianceMember in DataCenter.AllianceMembers)
		{
			if (allianceMember.IsJobCategory(JobRole.Tank))
			{
				num++;
			}
		}
		return num;
	}

	private static bool AnyAllianceTankWithStance()
	{
		foreach (IBattleChara allianceMember in DataCenter.AllianceMembers)
		{
			if (allianceMember.IsJobCategory(JobRole.Tank) && ((ICharacter)allianceMember).CurrentHp != 0 && allianceMember.HasStatus(isFromSelf: false, StatusHelper.TankStanceStatus))
			{
				return true;
			}
		}
		return false;
	}

	private static bool AnyPartyTankSprinting()
	{
		foreach (IBattleChara partyMember in DataCenter.PartyMembers)
		{
			if (partyMember.IsJobCategory(JobRole.Tank) && partyMember.HasStatus(false, StatusID.Sprint))
			{
				return true;
			}
		}
		return false;
	}
}
