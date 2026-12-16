global using System.Reflection;
namespace RotationSolver.Basic.Rotations.Duties { public static class DutyRotation { } }
namespace RotationSolver.UI { public static class RotationConfigWindow { public static bool CNLanguageClient = true; } }
namespace RotationSolver.Data {
 public enum SpecialCommandType { EndSpecial, HealArea, HealSingle, DefenseArea, DefenseSingle, DispelStancePositional, RaiseShirk, MoveForward, MoveBack, AntiKnockback, Burst, Speed, LimitBreak, NoCasting, Intercepting }
 public enum StateCommandType { Off, Auto, TargetOnly, Manual, AutoDuty, Henched, PvP }
 public enum OtherCommandType { Settings, Rotations, DutyRotations, DoActions, ToggleActions, NextAction, Cycle }
 public enum ConfigUnitType { None, Seconds, Degree, Yalms, Percent, Pixels }
 public enum CanUseOption { None, SkipStatusProvideCheck, SkipComboCheck, SkipCastingCheck, UsedUp, OnLastAbility, SkipClippingCheck, SkipAoeCheck, targetOverride }
 public enum CycleType { CycleNormal, CycleAllAuto, CycleAuto, CycleManual, CycleManualAuto }
 public enum DTRType { DTRNormal, DTRAllAuto, DTRAuto, DTRManual, DTRManualAuto }
 public enum DescType { None, BurstActions, HealAreaGCD, HealAreaAbility, HealSingleGCD, HealSingleAbility, DefenseAreaGCD, DefenseAreaAbility, DefenseSingleGCD, DefenseSingleAbility, MoveForwardGCD, MoveForwardAbility, MoveBackAbility, SpeedAbility }
 public enum HardCastRaiseType { NoHardCast, HardCastNormal, HardCastOnlyHealer, HardCastSwiftCooldown, HardCastOnlyHealerSwiftCooldown }
 public enum RaiseType { PartyOnly, PartyAndAllianceSupports, PartyAndAllianceHealers, All, AllOutOfDuty, PartyHealersOnly }
 public enum TargetHostileType { AllTargetsCanAttack, TargetsHaveTarget, AllTargetsWhenSoloInDuty, AllTargetsWhenSolo, SoloDeepDungeonSmart }
 public enum TargetingType { Big, Small, HighHP, LowHP, HighHPPercent, LowHPPercent, HighMaxHP, LowMaxHP, Nearest, Farthest, PvPHealers, PvPTanks, PvPDPS }
 public enum TinctureUseType { Nowhere, InHighEndDuty, Anywhere }
 public enum PhantomJob { Freelancer, Knight, Berserker, Monk, Ranger, Samurai, Bard, Geomancer, TimeMage, Cannoneer, Chemist, Oracle, Thief, MysticKnight, Gladiator, Dancer, Ninja, WhiteMage, BlackMage, Dragoon, Summoner, BlueMage, RedMage, Necromancer, None }
}
