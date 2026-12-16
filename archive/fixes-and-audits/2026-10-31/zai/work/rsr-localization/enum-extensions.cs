using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using RotationSolver.Basic.Attributes;
using RotationSolver.Basic.Data;
using RotationSolver.Basic.Rotations.Duties;
using RotationSolver.UI;

namespace RotationSolver.Data;

public static class EnumExtensions
{
	private static class DescriptionCache<T> where T : struct, Enum
	{
		private static readonly Dictionary<T, string> _descriptions = new Dictionary<T, string>();

		public static string Get(T value)
		{
			if (!_descriptions.TryGetValue(value, out string value2))
			{
				value2 = ReadDescription(typeof(T), value.ToString());
				_descriptions[value] = value2;
			}
			return value2;
		}
	}

	private static readonly Dictionary<Enum, string> _enumDescriptions = new Dictionary<Enum, string>();

	public static string GetDescription<T>(this T value) where T : struct, Enum
	{
		return DescriptionCache<T>.Get(value);
	}

	private static string ReadDescription(Type enumType, string name)
	{
		FieldInfo? field = enumType.GetField(name);
		return (((object)field == null) ? null : field.GetCustomAttribute<DescriptionAttribute>()?.Description) ?? name;
	}

	public static string GetDescription(this Enum value)
	{
		if (_enumDescriptions.TryGetValue(value, out string value2))
		{
			return value2;
		}
		FieldInfo field = value.GetType().GetField(value.ToString());
		if (field == null)
		{
			_enumDescriptions.Add(value, value.ToString());
			return value.ToString();
		}
		DescriptionAttribute customAttribute = field.GetCustomAttribute<DescriptionAttribute>();
		string text = ((customAttribute == null) ? value.ToString() : customAttribute.Description);
		string text2;
		if (RotationConfigWindow.CNLanguageClient)
		{
			if (value is UiString)
			{
				switch ((UiString)(object)value)
				{
				case UiString.ConfigWindow_ConditionSetDesc:
					break;
				case UiString.ConfigWindow_ConditionSet:
					goto IL_07bb;
				case UiString.ConfigWindow_ActionSet:
					goto IL_07c7;
				case UiString.ConfigWindow_TraitSet:
					goto IL_07d3;
				case UiString.ConfigWindow_TargetSet:
					goto IL_07df;
				case UiString.ConfigWindow_RotationSet:
					goto IL_07eb;
				case UiString.ConfigWindow_NamedSet:
					goto IL_07f7;
				case UiString.ConfigWindow_Territoryset:
					goto IL_0803;
				case UiString.ConfigWindow_NoRotation:
					goto IL_080f;
				case UiString.ConfigWindow_DutyRotationDesc:
					goto IL_081b;
				case UiString.ConfigWindow_List_Remove:
					goto IL_0827;
				case UiString.ActionSequencer_Load:
					goto IL_0833;
				case UiString.ConfigWindow_About_Punchline:
					goto IL_083f;
				case UiString.ConfigWindow_Rotation_InvalidRotation:
					goto IL_084b;
				case UiString.ConfigWindow_Helper_SwitchRotation:
					goto IL_0857;
				case UiString.ConfigWindow_Search_Result:
					goto IL_0863;
				case UiString.ConfigWindow_About_Description:
					goto IL_086f;
				case UiString.ConfigWindow_About_Warning:
					goto IL_087b;
				case UiString.ConfigWindow_About_ClickingCount:
					goto IL_0887;
				case UiString.ConfigWindow_About_Macros:
					goto IL_0893;
				case UiString.ConfigWindow_About_SettingMacros:
					goto IL_089f;
				case UiString.ConfigWindow_About_Compatibility:
					goto IL_08ab;
				case UiString.ConfigWindow_About_Supporters:
					goto IL_08b7;
				case UiString.ConfigWindow_About_Links:
					goto IL_08c3;
				case UiString.ConfigWindow_About_Warnings:
					goto IL_08cf;
				case UiString.ConfigWindow_About_Warnings_Warning:
					goto IL_08db;
				case UiString.ConfigWindow_About_Warnings_Time:
					goto IL_08e7;
				case UiString.ConfigWindow_About_Compatibility_Description:
					goto IL_08f3;
				case UiString.ConfigWindow_About_Compatibility_Mistake:
					goto IL_08ff;
				case UiString.ConfigWindow_About_Compatibility_Mislead:
					goto IL_090b;
				case UiString.ConfigWindow_About_Compatibility_Crash:
					goto IL_0917;
				case UiString.ConfigWindow_About_ThanksToSupporters:
					goto IL_0923;
				case UiString.ConfigWindow_About_OpenConfigFolder:
					goto IL_092f;
				case UiString.ConfigWindow_Rotation_Description:
					goto IL_093b;
				case UiString.ConfigWindow_Rotation_Configuration:
					goto IL_0947;
				case UiString.ConfigWindow_DutyRotation_Configuration:
					goto IL_0953;
				case UiString.ConfigWindow_Rotation_Status:
					goto IL_095f;
				case UiString.ConfigWindow_DutyRotation_Status:
					goto IL_096b;
				case UiString.ConfigWindow_Actions_Description:
					goto IL_0977;
				case UiString.ConfigWindow_Actions_ShowOnCDWindow:
					goto IL_0983;
				case UiString.ConfigWindow_Actions_IsIntercepted:
					goto IL_098f;
				case UiString.ConfigWindow_Actions_IsRestrictedDOT:
					goto IL_099b;
				case UiString.ConfigWindow_Actions_MinHPFeature:
					goto IL_09a7;
				case UiString.ConfigWindow_Actions_MinHPPercent:
					goto IL_09b3;
				case UiString.ConfigWindow_Actions_SkipPositionSafetyCheck:
					goto IL_09bf;
				case UiString.ConfigWindow_Actions_TTK:
					goto IL_09cb;
				case UiString.ConfigWindow_Actions_AoeCount:
					goto IL_09d7;
				case UiString.ConfigWindow_Actions_CheckStatus:
					goto IL_09e3;
				case UiString.ConfigWindow_Actions_CheckTargetStatus:
					goto IL_09ef;
				case UiString.ConfigWindow_Actions_GcdCount:
					goto IL_09fb;
				case UiString.ConfigWindow_Actions_HealRatio:
					goto IL_0a07;
				case UiString.ConfigWindow_Actions_ConditionDescription:
					goto IL_0a13;
				case UiString.ConfigWindow_Actions_ForcedConditionSet:
					goto IL_0a1f;
				case UiString.ConfigWindow_Actions_ForcedConditionSet_Description:
					goto IL_0a2b;
				case UiString.ConfigWindow_Actions_DisabledConditionSet:
					goto IL_0a37;
				case UiString.ConfigWindow_Actions_DisabledConditionSet_Description:
					goto IL_0a43;
				case UiString.ConfigWindow_List_Description:
					goto IL_0a4f;
				case UiString.ConfigWindow_List_Statuses:
					goto IL_0a5b;
				case UiString.ConfigWindow_List_Actions:
					goto IL_0a67;
				case UiString.ConfigWindow_List_Territories:
					goto IL_0a73;
				case UiString.ConfigWindow_List_StatusNameOrId:
					goto IL_0a7f;
				case UiString.ConfigWindow_List_Invincibility:
					goto IL_0a8b;
				case UiString.ConfigWindow_List_Priority:
					goto IL_0a97;
				case UiString.ConfigWindow_List_DangerousStatus:
					goto IL_0aa3;
				case UiString.ConfigWindow_List_NoCastingStatus:
					goto IL_0aaf;
				case UiString.ConfigWindow_List_InvincibilityDesc:
					goto IL_0abb;
				case UiString.ConfigWindow_List_PriorityDesc:
					goto IL_0ac7;
				case UiString.ConfigWindow_List_DangerousStatusDesc:
					goto IL_0ad3;
				case UiString.ConfigWindow_List_NoCastingStatusDesc:
					goto IL_0adf;
				case UiString.ConfigWindow_Actions_Copy:
					goto IL_0aeb;
				case UiString.ActionSequencer_FromClipboard:
					goto IL_0af7;
				case UiString.ConfigWindow_List_AddStatus:
					goto IL_0b03;
				case UiString.ConfigWindow_List_ActionNameOrId:
					goto IL_0b0f;
				case UiString.ConfigWindow_List_HostileCastingTank:
					goto IL_0b1b;
				case UiString.ConfigWindow_List_HostileCastingArea:
					goto IL_0b27;
				case UiString.ConfigWindow_List_HostileCastingKnockback:
					goto IL_0b33;
				case UiString.ConfigWindow_List_HostileCastingStop:
					goto IL_0b3f;
				case UiString.ConfigWindow_List_HostileCastingTankDesc:
					goto IL_0b4b;
				case UiString.ConfigWindow_List_HostileCastingAreaDesc:
					goto IL_0b57;
				case UiString.ConfigWindow_List_HostileCastingKnockbackDesc:
					goto IL_0b63;
				case UiString.ConfigWindow_List_HostileCastingStopDesc:
					goto IL_0b6f;
				case UiString.ConfigWindow_List_AddAction:
					goto IL_0b7b;
				case UiString.ConfigWindow_List_NoHostile:
					goto IL_0b87;
				case UiString.ConfigWindow_List_NoProvoke:
					goto IL_0b93;
				case UiString.ConfigWindow_List_BeneficialPositions:
					goto IL_0b9f;
				case UiString.ConfigWindow_List_NoHostileDesc:
					goto IL_0bab;
				case UiString.ConfigWindow_List_NoHostilesName:
					goto IL_0bb7;
				case UiString.ConfigWindow_List_NoProvokeDesc:
					goto IL_0bc3;
				case UiString.ConfigWindow_List_NoProvokeName:
					goto IL_0bcf;
				case UiString.ConfigWindow_List_AddPosition:
					goto IL_0bdb;
				case UiString.ActionAbility:
					goto IL_0be7;
				case UiString.ActionFriendly:
					goto IL_0bf3;
				case UiString.ActionAttack:
					goto IL_0bff;
				case UiString.NormalTargets:
					goto IL_0c0b;
				case UiString.HotTargets:
					goto IL_0c17;
				case UiString.HpAoe0Gcd:
					goto IL_0c23;
				case UiString.HpAoeGcd:
					goto IL_0c2f;
				case UiString.HpSingle0Gcd:
					goto IL_0c3b;
				case UiString.HpSingleGcd:
					goto IL_0c47;
				case UiString.InfoWindowNoMove:
					goto IL_0c53;
				case UiString.InfoWindowMove:
					goto IL_0c5f;
				case UiString.ConfigWindow_Searching:
					goto IL_0c6b;
				case UiString.ConfigWindow_Basic_Timer:
					goto IL_0c77;
				case UiString.ConfigWindow_Basic_AutoSwitch:
					goto IL_0c83;
				case UiString.ConfigWindow_Basic_NamedConditions:
					goto IL_0c8f;
				case UiString.ConfigWindow_Basic_Others:
					goto IL_0c9b;
				case UiString.ConfigWindow_Basic_AnimationLockTime:
					goto IL_0ca7;
				case UiString.ConfigWindow_Basic_ClickingDuration:
					goto IL_0cb3;
				case UiString.ConfigWindow_Basic_IdealClickingTime:
					goto IL_0cbf;
				case UiString.ConfigWindow_Basic_RealClickingTime:
					goto IL_0ccb;
				case UiString.ConfigWindow_Basic_SwitchCancelConditionSet:
					goto IL_0cd7;
				case UiString.ConfigWindow_Basic_SwitchManualConditionSet:
					goto IL_0ce3;
				case UiString.ConfigWindow_Basic_SwitchAutoConditionSet:
					goto IL_0cef;
				case UiString.ConfigWindow_Condition_ConditionName:
					goto IL_0cfb;
				case UiString.ConfigWindow_UI_Information:
					goto IL_0d07;
				case UiString.ConfigWindow_UI_Overlay:
					goto IL_0d13;
				case UiString.ConfigWindow_UI_Windows:
					goto IL_0d1f;
				case UiString.ConfigWindow_Auto_Description:
					goto IL_0d2b;
				case UiString.ConfigWindow_Auto_ActionUsage:
					goto IL_0d37;
				case UiString.ConfigWindow_Auto_ActionUsage_Description:
					goto IL_0d43;
				case UiString.ConfigWindow_Auto_HealingCondition:
					goto IL_0d4f;
				case UiString.ConfigWindow_Auto_HealingCondition_Description:
					goto IL_0d5b;
				case UiString.ConfigWindow_Auto_StateCondition:
					goto IL_0d67;
				case UiString.ConfigWindow_Auto_HealAreaConditionSet:
					goto IL_0d73;
				case UiString.ConfigWindow_Auto_HealSingleConditionSet:
					goto IL_0d7f;
				case UiString.ConfigWindow_Auto_DefenseAreaConditionSet:
					goto IL_0d8b;
				case UiString.ConfigWindow_Auto_DefenseSingleConditionSet:
					goto IL_0d97;
				case UiString.ConfigWindow_Auto_DispelStancePositionalConditionSet:
					goto IL_0da3;
				case UiString.ConfigWindow_Auto_RaiseShirkConditionSet:
					goto IL_0daf;
				case UiString.ConfigWindow_Auto_MoveForwardConditionSet:
					goto IL_0dbb;
				case UiString.ConfigWindow_Auto_MoveBackConditionSet:
					goto IL_0dc7;
				case UiString.ConfigWindow_Auto_AntiKnockbackConditionSet:
					goto IL_0dd3;
				case UiString.ConfigWindow_Auto_SpeedConditionSet:
					goto IL_0ddf;
				case UiString.ConfigWindow_Auto_NoCastingConditionSet:
					goto IL_0deb;
				case UiString.ConfigWindow_Auto_ActionCondition_Description:
					goto IL_0df7;
				case UiString.ConfigWindow_Target_Config:
					goto IL_0e03;
				case UiString.ConfigWindow_List_Hostile:
					goto IL_0e0f;
				case UiString.ConfigWindow_Param_HostileDesc:
					goto IL_0e1b;
				case UiString.ConfigWindow_Actions_MoveUp:
					goto IL_0e27;
				case UiString.ConfigWindow_Actions_MoveDown:
					goto IL_0e33;
				case UiString.ConfigWindow_Param_HostileCondition:
					goto IL_0e3f;
				case UiString.ConfigWindow_Extra_Description:
					goto IL_0e4b;
				case UiString.ConfigWindow_EventItem:
					goto IL_0e57;
				case UiString.ConfigWindow_Internal:
					goto IL_0e63;
				case UiString.ConfigWindow_Extra_Others:
					goto IL_0e6f;
				case UiString.ConfigWindow_Events_AddEvent:
					goto IL_0e7b;
				case UiString.ConfigWindow_Events_Description:
					goto IL_0e87;
				case UiString.ConfigWindow_Events_DutyStart:
					goto IL_0e93;
				case UiString.ConfigWindow_Events_DutyEnd:
					goto IL_0e9f;
				case UiString.ConfigWindow_Events_RemoveEvent:
					goto IL_0eab;
				case UiString.ActionSequencer_NotDescription:
					goto IL_0eb7;
				case UiString.ConfigWindow_Actions_MemberName:
					goto IL_0ec3;
				case UiString.ConfigWindow_Condition_RotationNullWarning:
					goto IL_0ecf;
				case UiString.ConfigWindow_Duty_Ultimate:
					goto IL_0edb;
				case UiString.ConfigWindow_Duty_Savage:
					goto IL_0ee7;
				case UiString.ConfigWindow_Duty_ChaoticAlliance:
					goto IL_0ef3;
				case UiString.ConfigWindow_Duty_Extreme:
					goto IL_0eff;
				case UiString.ConfigWindow_Duty_Dungeon:
					goto IL_0f0b;
				case UiString.ConfigWindow_Duty_DeepDungeon:
					goto IL_0f17;
				case UiString.ConfigWindow_Duty_VariantDungeon:
					goto IL_0f23;
				case UiString.ConfigWindow_Duty_TreasureDungeon:
					goto IL_0f2f;
				case UiString.ConfigWindow_Duty_Alliance:
					goto IL_0f3b;
				case UiString.ConfigWindow_Duty_FieldOps:
					goto IL_0f47;
				case UiString.ConfigWindow_Duty_PvP:
					goto IL_0f53;
				case UiString.ConfigWindow_Duty_TheMaskedCarnivale:
					goto IL_0f5f;
				case UiString.ConfigWindow_Duty_CrucibleOfTheUnbroken:
					goto IL_0f6b;
				case UiString.ActionSequencer_Delay_Description:
					goto IL_0f77;
				case UiString.ActionSequencer_Offset_Description:
					goto IL_0f83;
				case UiString.ActionConditionType_EnoughLevel:
					goto IL_0f8f;
				case UiString.ActionSequencer_TimeOffset:
					goto IL_0f9b;
				case UiString.ActionSequencer_Charges:
					goto IL_0fa7;
				case UiString.ActionSequencer_Original:
					goto IL_0fb3;
				case UiString.ActionSequencer_Adjusted:
					goto IL_0fbf;
				case UiString.ActionSequencer_ActionTarget:
					goto IL_0fcb;
				case UiString.ActionSequencer_StatusAll:
					goto IL_0fd7;
				case UiString.ActionSequencer_StatusSelf:
					goto IL_0fe3;
				case UiString.ConfigWindow_Condition_TargetWarning:
					goto IL_0fef;
				case UiString.ConfigWindow_Condition_TerritoryName:
					goto IL_0ffb;
				case UiString.ConfigWindow_Condition_DutyName:
					goto IL_1007;
				case UiString.HighEndWarning:
					goto IL_1013;
				case UiString.ConfigWindow_Helper_RunCommand:
					goto IL_101f;
				case UiString.ConfigWindow_Helper_CopyCommand:
					goto IL_102b;
				case UiString.ConfigWindow_Events_MacroIndex:
					goto IL_1037;
				case UiString.ConfigWindow_Events_ShareMacro:
					goto IL_1043;
				case UiString.ConfigWindow_Events_ActionName:
					goto IL_104f;
				case UiString.CommandsChangeSettingsValue:
					goto IL_105b;
				case UiString.CommandsCannotFindConfig:
					goto IL_1067;
				case UiString.CommandsInsertAction:
					goto IL_1073;
				case UiString.CommandsInsertActionFailure:
					goto IL_107f;
				case UiString.CommandsMissingArgument:
					goto IL_108b;
				case UiString.SpecialCommandType_Start:
					goto IL_1097;
				case UiString.SpecialCommandType_Cancel:
					goto IL_10a3;
				case UiString.SpecialCommandType_HealArea:
					goto IL_10af;
				case UiString.SpecialCommandType_HealSingle:
					goto IL_10bb;
				case UiString.SpecialCommandType_DefenseArea:
					goto IL_10c7;
				case UiString.SpecialCommandType_DefenseSingle:
					goto IL_10d3;
				case UiString.SpecialCommandType_TankStance:
					goto IL_10df;
				case UiString.SpecialCommandType_Dispel:
					goto IL_10eb;
				case UiString.SpecialCommandType_Positional:
					goto IL_10f7;
				case UiString.SpecialCommandType_Shirk:
					goto IL_1103;
				case UiString.SpecialCommandType_Raise:
					goto IL_110f;
				case UiString.SpecialCommandType_MoveForward:
					goto IL_111b;
				case UiString.SpecialCommandType_MoveBack:
					goto IL_1127;
				case UiString.SpecialCommandType_AntiKnockback:
					goto IL_1133;
				case UiString.SpecialCommandType_Burst:
					goto IL_113f;
				case UiString.SpecialCommandType_EndSpecial:
					goto IL_114b;
				case UiString.SpecialCommandType_Speed:
					goto IL_1157;
				case UiString.SpecialCommandType_LimitBreak:
					goto IL_1163;
				case UiString.SpecialCommandType_NoCasting:
					goto IL_116f;
				case UiString.SpecialCommandType_Smart:
					goto IL_117b;
				case UiString.SpecialCommandType_Manual:
					goto IL_1187;
				case UiString.SpecialCommandType_Off:
					goto IL_1193;
				case UiString.Commands_Rotation:
					goto IL_119f;
				case UiString.Commands_Start:
					goto IL_11ab;
				case UiString.Commands_Off:
					goto IL_11b7;
				case UiString.ConfigWindowHeader:
					goto IL_11c3;
				case UiString.JobConfigTip:
					goto IL_11cf;
				case UiString.NotInJob:
					goto IL_11db;
				case UiString.WelcomeWindow_Header:
					goto IL_11e7;
				case UiString.WelcomeWindow_WelcomeBack:
					goto IL_11f3;
				case UiString.WelcomeWindow_Welcome:
					goto IL_11ff;
				case UiString.WelcomeWindow_Changelog:
					goto IL_120b;
				default:
					goto IL_17c9;
				}
				text2 = "您选择的条件值。点击修改。";
			}
			else if (value is SpecialCommandType)
			{
				switch ((SpecialCommandType)(object)value)
				{
				case SpecialCommandType.EndSpecial:
					break;
				case SpecialCommandType.HealArea:
					goto IL_1223;
				case SpecialCommandType.HealSingle:
					goto IL_122f;
				case SpecialCommandType.DefenseArea:
					goto IL_123b;
				case SpecialCommandType.DefenseSingle:
					goto IL_1247;
				case SpecialCommandType.DispelStancePositional:
					goto IL_1253;
				case SpecialCommandType.RaiseShirk:
					goto IL_125f;
				case SpecialCommandType.MoveForward:
					goto IL_126b;
				case SpecialCommandType.MoveBack:
					goto IL_1277;
				case SpecialCommandType.AntiKnockback:
					goto IL_1283;
				case SpecialCommandType.Burst:
					goto IL_128f;
				case SpecialCommandType.Speed:
					goto IL_129b;
				case SpecialCommandType.LimitBreak:
					goto IL_12a7;
				case SpecialCommandType.NoCasting:
					goto IL_12b3;
				case SpecialCommandType.Intercepting:
					goto IL_12bf;
				default:
					goto IL_17c9;
				}
				text2 = "停止插件。不使用时请务必记得关闭它！";
			}
			else if (value is StateCommandType)
			{
				switch ((StateCommandType)(object)value)
				{
				case StateCommandType.Off:
					break;
				case StateCommandType.Auto:
					goto IL_12d7;
				case StateCommandType.TargetOnly:
					goto IL_12e3;
				case StateCommandType.Manual:
					goto IL_12ef;
				case StateCommandType.AutoDuty:
					goto IL_12fb;
				case StateCommandType.Henched:
					goto IL_1307;
				case StateCommandType.PvP:
					goto IL_1313;
				default:
					goto IL_17c9;
				}
				text2 = "停止插件。不使用时请务必记得关闭它！";
			}
			else if (value is OtherCommandType)
			{
				switch ((OtherCommandType)(object)value)
				{
				case OtherCommandType.Settings:
					break;
				case OtherCommandType.Rotations:
					goto IL_132b;
				case OtherCommandType.DutyRotations:
					goto IL_1337;
				case OtherCommandType.DoActions:
					goto IL_1343;
				case OtherCommandType.ToggleActions:
					goto IL_134f;
				case OtherCommandType.NextAction:
					goto IL_135b;
				case OtherCommandType.Cycle:
					goto IL_1367;
				default:
					goto IL_17c9;
				}
				text2 = "打开设置。";
			}
			else if (value is ConfigUnitType)
			{
				switch ((ConfigUnitType)(object)value)
				{
				case ConfigUnitType.None:
					break;
				case ConfigUnitType.Seconds:
					goto IL_137f;
				case ConfigUnitType.Degree:
					goto IL_138b;
				case ConfigUnitType.Yalms:
					goto IL_1397;
				case ConfigUnitType.Percent:
					goto IL_13a3;
				case ConfigUnitType.Pixels:
					goto IL_13af;
				default:
					goto IL_17c9;
				}
				text2 = "无单位类型。";
			}
			else if (value is CanUseOption canUseOption)
			{
				switch (canUseOption)
				{
				case CanUseOption.None:
					break;
				case CanUseOption.SkipStatusProvideCheck:
					goto IL_13c7;
				case CanUseOption.SkipComboCheck:
					goto IL_13d3;
				case CanUseOption.SkipCastingCheck:
					goto IL_13df;
				case CanUseOption.UsedUp:
					goto IL_13eb;
				case CanUseOption.OnLastAbility:
					goto IL_13f7;
				case CanUseOption.SkipClippingCheck:
					goto IL_1403;
				case CanUseOption.SkipAoeCheck:
					goto IL_140f;
				case CanUseOption.targetOverride:
					goto IL_141b;
				default:
					goto IL_17c9;
				}
				text2 = "未指定选项。";
			}
			else if (value is CycleType)
			{
				switch ((CycleType)(object)value)
				{
				case CycleType.CycleNormal:
					break;
				case CycleType.CycleAllAuto:
					goto IL_1433;
				case CycleType.CycleAuto:
					goto IL_143f;
				case CycleType.CycleManual:
					goto IL_144b;
				case CycleType.CycleManualAuto:
					goto IL_1457;
				default:
					goto IL_17c9;
				}
				text2 = "在首个自动、手动和关闭之间循环。";
			}
			else if (value is DTRType)
			{
				switch ((DTRType)(object)value)
				{
				case DTRType.DTRNormal:
					break;
				case DTRType.DTRAllAuto:
					goto IL_146f;
				case DTRType.DTRAuto:
					goto IL_147b;
				case DTRType.DTRManual:
					goto IL_1487;
				case DTRType.DTRManualAuto:
					goto IL_1493;
				default:
					goto IL_17c9;
				}
				text2 = "在首个自动、手动和关闭之间循环。";
			}
			else if (value is DescType)
			{
				switch ((DescType)(object)value)
				{
				case DescType.None:
					break;
				case DescType.BurstActions:
					goto IL_14ab;
				case DescType.HealAreaGCD:
					goto IL_14b7;
				case DescType.HealAreaAbility:
					goto IL_14c3;
				case DescType.HealSingleGCD:
					goto IL_14cf;
				case DescType.HealSingleAbility:
					goto IL_14db;
				case DescType.DefenseAreaGCD:
					goto IL_14e7;
				case DescType.DefenseAreaAbility:
					goto IL_14f3;
				case DescType.DefenseSingleGCD:
					goto IL_14ff;
				case DescType.DefenseSingleAbility:
					goto IL_150b;
				case DescType.MoveForwardGCD:
					goto IL_1517;
				case DescType.MoveForwardAbility:
					goto IL_1523;
				case DescType.MoveBackAbility:
					goto IL_152f;
				case DescType.SpeedAbility:
					goto IL_153b;
				default:
					goto IL_17c9;
				}
				text2 = "无描述。";
			}
			else if (value is HardCastRaiseType)
			{
				switch ((HardCastRaiseType)(object)value)
				{
				case HardCastRaiseType.NoHardCast:
					break;
				case HardCastRaiseType.HardCastNormal:
					goto IL_1553;
				case HardCastRaiseType.HardCastOnlyHealer:
					goto IL_155f;
				case HardCastRaiseType.HardCastSwiftCooldown:
					goto IL_156b;
				case HardCastRaiseType.HardCastOnlyHealerSwiftCooldown:
					goto IL_1577;
				default:
					goto IL_17c9;
				}
				text2 = "不硬读复活。";
			}
			else if (value is RaiseType)
			{
				switch ((RaiseType)(object)value)
				{
				case RaiseType.PartyOnly:
					break;
				case RaiseType.PartyAndAllianceSupports:
					goto IL_158f;
				case RaiseType.PartyAndAllianceHealers:
					goto IL_159b;
				case RaiseType.All:
					goto IL_15a7;
				case RaiseType.AllOutOfDuty:
					goto IL_15b3;
				case RaiseType.PartyHealersOnly:
					goto IL_15bf;
				default:
					goto IL_17c9;
				}
				text2 = "仅复活小队成员。";
			}
			else if (value is TargetHostileType)
			{
				switch ((TargetHostileType)(object)value)
				{
				case TargetHostileType.AllTargetsCanAttack:
					break;
				case TargetHostileType.TargetsHaveTarget:
					goto IL_15d7;
				case TargetHostileType.AllTargetsWhenSoloInDuty:
					goto IL_15e3;
				case TargetHostileType.AllTargetsWhenSolo:
					goto IL_15ef;
				case TargetHostileType.SoloDeepDungeonSmart:
					goto IL_15fb;
				default:
					goto IL_17c9;
				}
				text2 = "所有在任意技能范围内可攻击的目标（坦克/自动任务）。";
			}
			else if (value is TargetingType)
			{
				switch ((TargetingType)(object)value)
				{
				case TargetingType.Big:
					break;
				case TargetingType.Small:
					goto IL_1613;
				case TargetingType.HighHP:
					goto IL_161f;
				case TargetingType.LowHP:
					goto IL_162b;
				case TargetingType.HighHPPercent:
					goto IL_1637;
				case TargetingType.LowHPPercent:
					goto IL_1643;
				case TargetingType.HighMaxHP:
					goto IL_164f;
				case TargetingType.LowMaxHP:
					goto IL_165b;
				case TargetingType.Nearest:
					goto IL_1667;
				case TargetingType.Farthest:
					goto IL_1673;
				case TargetingType.PvPHealers:
					goto IL_167f;
				case TargetingType.PvPTanks:
					goto IL_168b;
				case TargetingType.PvPDPS:
					goto IL_1697;
				default:
					goto IL_17c9;
				}
				text2 = "最大。";
			}
			else if (value is TinctureUseType)
			{
				switch ((TinctureUseType)(object)value)
				{
				case TinctureUseType.Nowhere:
					break;
				case TinctureUseType.InHighEndDuty:
					goto IL_16af;
				case TinctureUseType.Anywhere:
					goto IL_16bb;
				default:
					goto IL_17c9;
				}
				text2 = "不使用 Gemdraught/爆发药/药水。";
			}
			else
			{
				if (!(value is DutyRotation.PhantomJob))
				{
					goto IL_17c9;
				}
				switch ((DutyRotation.PhantomJob)(object)value)
				{
				case DutyRotation.PhantomJob.Freelancer:
					break;
				case DutyRotation.PhantomJob.Knight:
					goto IL_16d3;
				case DutyRotation.PhantomJob.Berserker:
					goto IL_16df;
				case DutyRotation.PhantomJob.Monk:
					goto IL_16eb;
				case DutyRotation.PhantomJob.Ranger:
					goto IL_16f7;
				case DutyRotation.PhantomJob.Samurai:
					goto IL_1703;
				case DutyRotation.PhantomJob.Bard:
					goto IL_170f;
				case DutyRotation.PhantomJob.Geomancer:
					goto IL_171b;
				case DutyRotation.PhantomJob.TimeMage:
					goto IL_1727;
				case DutyRotation.PhantomJob.Cannoneer:
					goto IL_1733;
				case DutyRotation.PhantomJob.Chemist:
					goto IL_173f;
				case DutyRotation.PhantomJob.Oracle:
					goto IL_174b;
				case DutyRotation.PhantomJob.Thief:
					goto IL_1754;
				case DutyRotation.PhantomJob.MysticKnight:
					goto IL_175d;
				case DutyRotation.PhantomJob.Gladiator:
					goto IL_1766;
				case DutyRotation.PhantomJob.Dancer:
					goto IL_176f;
				case DutyRotation.PhantomJob.Ninja:
					goto IL_1778;
				case DutyRotation.PhantomJob.WhiteMage:
					goto IL_1781;
				case DutyRotation.PhantomJob.BlackMage:
					goto IL_178a;
				case DutyRotation.PhantomJob.Dragoon:
					goto IL_1793;
				case DutyRotation.PhantomJob.Summoner:
					goto IL_179c;
				case DutyRotation.PhantomJob.BlueMage:
					goto IL_17a5;
				case DutyRotation.PhantomJob.RedMage:
					goto IL_17ae;
				case DutyRotation.PhantomJob.Necromancer:
					goto IL_17b7;
				case DutyRotation.PhantomJob.None:
					goto IL_17c0;
				default:
					goto IL_17c9;
				}
				text2 = "辅助自由人";
			}
			goto IL_17cc;
		}
		goto IL_17cf;
		IL_0fef:
		text2 = "你不应使用此项，因为该目标不是动作的目标。请改为从动作中选择。";
		goto IL_17cc;
		IL_1007:
		text2 = "任务名称";
		goto IL_17cc;
		IL_102b:
		text2 = "右键复制命令";
		goto IL_17cc;
		IL_101f:
		text2 = "点击执行命令";
		goto IL_17cc;
		IL_1013:
		text2 = "请在 {0} 的关键时刻另行绑定减伤/护盾冷却，以防RSR失效！";
		goto IL_17cc;
		IL_1037:
		text2 = "宏编号";
		goto IL_17cc;
		IL_104f:
		text2 = "动作名称";
		goto IL_17cc;
		IL_1073:
		text2 = "将在 {0} 秒内使用";
		goto IL_17cc;
		IL_1097:
		text2 = "开始";
		goto IL_17cc;
		IL_10bb:
		text2 = "单体治疗";
		goto IL_17cc;
		IL_10df:
		text2 = "坦克姿态";
		goto IL_17cc;
		IL_10f7:
		text2 = "身位";
		goto IL_17cc;
		IL_111b:
		text2 = "前进";
		goto IL_17cc;
		IL_113f:
		text2 = "爆发";
		goto IL_17cc;
		IL_1163:
		text2 = "极限技";
		goto IL_17cc;
		IL_1187:
		text2 = "手动目标";
		goto IL_17cc;
		IL_11ab:
		text2 = "启动RSR战斗循环状态";
		goto IL_17cc;
		IL_11cf:
		text2 = "此配置为职业专用";
		goto IL_17cc;
		IL_11f3:
		text2 = "这是你上次离开后错过的内容";
		goto IL_17cc;
		IL_17c9:
		text2 = text;
		goto IL_17cc;
		IL_17cf:
		_enumDescriptions.Add(value, text);
		return text;
		IL_0ffb:
		text2 = "区域名称";
		goto IL_17cc;
		IL_16d3:
		text2 = "辅助骑士";
		goto IL_17cc;
		IL_16df:
		text2 = "辅助狂战士";
		goto IL_17cc;
		IL_16eb:
		text2 = "辅助武僧";
		goto IL_17cc;
		IL_16f7:
		text2 = "辅助猎人";
		goto IL_17cc;
		IL_1703:
		text2 = "辅助武士";
		goto IL_17cc;
		IL_170f:
		text2 = "辅助吟游诗人";
		goto IL_17cc;
		IL_171b:
		text2 = "辅助风水师";
		goto IL_17cc;
		IL_1727:
		text2 = "辅助时魔法师";
		goto IL_17cc;
		IL_1733:
		text2 = "辅助炮击士";
		goto IL_17cc;
		IL_173f:
		text2 = "辅助药师";
		goto IL_17cc;
		IL_174b:
		text2 = "辅助预言家";
		goto IL_17cc;
		IL_1754:
		text2 = "辅助盗贼";
		goto IL_17cc;
		IL_175d:
		text2 = "辅助神秘骑士";
		goto IL_17cc;
		IL_1766:
		text2 = "辅助剑斗士";
		goto IL_17cc;
		IL_176f:
		text2 = "辅助舞者";
		goto IL_17cc;
		IL_1778:
		text2 = "辅助忍者";
		goto IL_17cc;
		IL_1781:
		text2 = "辅助白魔法师";
		goto IL_17cc;
		IL_178a:
		text2 = "辅助黑魔法师";
		goto IL_17cc;
		IL_1793:
		text2 = "辅助龙骑士";
		goto IL_17cc;
		IL_179c:
		text2 = "辅助召唤师";
		goto IL_17cc;
		IL_17a5:
		text2 = "辅助青魔法师";
		goto IL_17cc;
		IL_17ae:
		text2 = "辅助赤魔法师";
		goto IL_17cc;
		IL_17b7:
		text2 = "辅助死灵法师";
		goto IL_17cc;
		IL_17c0:
		text2 = "无";
		goto IL_17cc;
		IL_120b:
		text2 = "最近更改：";
		goto IL_17cc;
		IL_17cc:
		text = text2;
		goto IL_17cf;
		IL_16af:
		text2 = "在高难度任务中使用 Gemdraught/爆发药/药水。";
		goto IL_17cc;
		IL_16bb:
		text2 = "在任何地方使用 Gemdraught/爆发药/药水。";
		goto IL_17cc;
		IL_11e7:
		text2 = "欢迎使用RSR！";
		goto IL_17cc;
		IL_11ff:
		text2 = "看起来你可能是新来的！让我们开始吧！";
		goto IL_17cc;
		IL_1613:
		text2 = "最小。";
		goto IL_17cc;
		IL_161f:
		text2 = "高 HP。";
		goto IL_17cc;
		IL_162b:
		text2 = "低 HP。";
		goto IL_17cc;
		IL_1637:
		text2 = "高 HP%。";
		goto IL_17cc;
		IL_1643:
		text2 = "低 HP%。";
		goto IL_17cc;
		IL_164f:
		text2 = "高最大 HP。";
		goto IL_17cc;
		IL_165b:
		text2 = "低最大 HP。";
		goto IL_17cc;
		IL_1667:
		text2 = "最近。";
		goto IL_17cc;
		IL_1673:
		text2 = "最远。";
		goto IL_17cc;
		IL_167f:
		text2 = "PvP 中优先治疗职业。";
		goto IL_17cc;
		IL_168b:
		text2 = "PvP 中优先坦克。";
		goto IL_17cc;
		IL_1697:
		text2 = "PvP 中优先 DPS。";
		goto IL_17cc;
		IL_11c3:
		text2 = "RSR设置 v";
		goto IL_17cc;
		IL_11db:
		text2 = "此选项在你当前职业下不可用\n\n所需职能或职业：\n{0}";
		goto IL_17cc;
		IL_15d7:
		text2 = "先前已交战的目标（非坦克）。";
		goto IL_17cc;
		IL_15e3:
		text2 = "在任务中单人时所有目标（包括神秘新月），或先前已交战的目标。";
		goto IL_17cc;
		IL_15ef:
		text2 = "单人时所有目标，或先前已交战的目标。";
		goto IL_17cc;
		IL_15fb:
		text2 = "单人深层迷宫：如果单人，脱战时拉最近的单个敌人；战斗中仅攻击先前已交战的目标。";
		goto IL_17cc;
		IL_119f:
		text2 = "打开配置窗口";
		goto IL_17cc;
		IL_11b7:
		text2 = "禁用RSR战斗循环状态";
		goto IL_17cc;
		IL_158f:
		text2 = "复活小队成员和团队支援职业。";
		goto IL_17cc;
		IL_159b:
		text2 = "复活小队成员和团队治疗职业。";
		goto IL_17cc;
		IL_15a7:
		text2 = "在任务中复活所有人。";
		goto IL_17cc;
		IL_15b3:
		text2 = "复活所有人。";
		goto IL_17cc;
		IL_15bf:
		text2 = "仅复活小队治疗职业。";
		goto IL_17cc;
		IL_117b:
		text2 = "自动目标";
		goto IL_17cc;
		IL_1193:
		text2 = "关闭";
		goto IL_17cc;
		IL_1553:
		text2 = "在即刻咏唱冷却时复活。";
		goto IL_17cc;
		IL_155f:
		text2 = "在即刻咏唱冷却且其他治疗死亡时复活。";
		goto IL_17cc;
		IL_156b:
		text2 = "在即刻咏唱冷却且冷却时间高于复活咏唱时间时复活。";
		goto IL_17cc;
		IL_1577:
		text2 = "在即刻咏唱冷却、冷却时间高于复活咏唱时间且其他治疗死亡时复活。";
		goto IL_17cc;
		IL_1157:
		text2 = "加速";
		goto IL_17cc;
		IL_116f:
		text2 = "禁止咏唱";
		goto IL_17cc;
		IL_14ab:
		text2 = "爆发动作。";
		goto IL_17cc;
		IL_14b7:
		text2 = "范围治疗 GCD。";
		goto IL_17cc;
		IL_14c3:
		text2 = "范围治疗能力技。";
		goto IL_17cc;
		IL_14cf:
		text2 = "单体治疗 GCD。";
		goto IL_17cc;
		IL_14db:
		text2 = "单体治疗能力技。";
		goto IL_17cc;
		IL_14e7:
		text2 = "范围防御 GCD。";
		goto IL_17cc;
		IL_14f3:
		text2 = "范围防御能力技。";
		goto IL_17cc;
		IL_14ff:
		text2 = "单体防御 GCD。";
		goto IL_17cc;
		IL_150b:
		text2 = "单体防御能力技。";
		goto IL_17cc;
		IL_1517:
		text2 = "前进 GCD。";
		goto IL_17cc;
		IL_1523:
		text2 = "前进能力技。";
		goto IL_17cc;
		IL_152f:
		text2 = "后退能力技。";
		goto IL_17cc;
		IL_153b:
		text2 = "加速能力技。";
		goto IL_17cc;
		IL_1133:
		text2 = "防击退";
		goto IL_17cc;
		IL_114b:
		text2 = "结束特殊";
		goto IL_17cc;
		IL_146f:
		text2 = "在每个自动、手动和关闭之间循环。";
		goto IL_17cc;
		IL_147b:
		text2 = "在自动和关闭之间循环。";
		goto IL_17cc;
		IL_1487:
		text2 = "在手动和关闭之间循环。";
		goto IL_17cc;
		IL_1493:
		text2 = "在手动和自动之间循环。";
		goto IL_17cc;
		IL_110f:
		text2 = "复活";
		goto IL_17cc;
		IL_1127:
		text2 = "后退";
		goto IL_17cc;
		IL_1433:
		text2 = "在每个自动、手动和关闭之间循环。";
		goto IL_17cc;
		IL_143f:
		text2 = "在自动和关闭之间循环。";
		goto IL_17cc;
		IL_144b:
		text2 = "在手动和关闭之间循环。";
		goto IL_17cc;
		IL_1457:
		text2 = "在手动和自动之间循环。";
		goto IL_17cc;
		IL_1103:
		text2 = "退避";
		goto IL_17cc;
		IL_1403:
		text2 = "跳过截断检查。";
		goto IL_17cc;
		IL_140f:
		text2 = "跳过范围检查。";
		goto IL_17cc;
		IL_141b:
		text2 = "覆盖目标类型。";
		goto IL_17cc;
		IL_0fe3:
		text2 = "来自自身";
		goto IL_17cc;
		IL_13c7:
		text2 = "跳过状态提供检查。";
		goto IL_17cc;
		IL_13d3:
		text2 = "跳过连击检查。";
		goto IL_17cc;
		IL_13df:
		text2 = "跳过咏唱和移动检查。";
		goto IL_17cc;
		IL_13eb:
		text2 = "用完所有层数。";
		goto IL_17cc;
		IL_13f7:
		text2 = "在最后一个能力技时。";
		goto IL_17cc;
		IL_10d3:
		text2 = "单体防御";
		goto IL_17cc;
		IL_10eb:
		text2 = "驱散";
		goto IL_17cc;
		IL_137f:
		text2 = "时间单位，以秒为单位。";
		goto IL_17cc;
		IL_138b:
		text2 = "角度单位，以度为单位。";
		goto IL_17cc;
		IL_1397:
		text2 = "距离单位，以米为单位。";
		goto IL_17cc;
		IL_13a3:
		text2 = "比例单位，以百分比表示。";
		goto IL_17cc;
		IL_13af:
		text2 = "显示单位，以像素为单位。";
		goto IL_17cc;
		IL_10af:
		text2 = "范围治疗";
		goto IL_17cc;
		IL_10c7:
		text2 = "范围防御";
		goto IL_17cc;
		IL_132b:
		text2 = "打开循环。";
		goto IL_17cc;
		IL_1337:
		text2 = "打开任务循环。";
		goto IL_17cc;
		IL_1343:
		text2 = "执行动作。";
		goto IL_17cc;
		IL_134f:
		text2 = "切换动作。";
		goto IL_17cc;
		IL_135b:
		text2 = "执行下一个动作。";
		goto IL_17cc;
		IL_1367:
		text2 = "根据 目标 > 设置 中的设置在各状态之间循环。";
		goto IL_17cc;
		IL_108b:
		text2 = "无法从字符串中同时获取值和配置。请确保同时提供配置选项和值。";
		goto IL_17cc;
		IL_10a3:
		text2 = "取消";
		goto IL_17cc;
		IL_12d7:
		text2 = "以自动模式启动插件。当脱战或进入战斗时，根据设定条件切换目标。\n可选：你可以在希望RSR执行的命令末尾添加目标类型。例如：/rotation Auto Big";
		goto IL_17cc;
		IL_12e3:
		text2 = "以仅选目标模式启动。RSR会按正常逻辑自动选择目标，但不会执行任何动作。";
		goto IL_17cc;
		IL_12ef:
		text2 = "以手动模式启动插件。你需要手动选择目标。这将绕过你设置的所有交战设置，并且一旦选中目标就会立即开始攻击。";
		goto IL_17cc;
		IL_12fb:
		text2 = "此模式由 Autoduty 插件管理。";
		goto IL_17cc;
		IL_1307:
		text2 = "此模式由Henchman插件管理，或由任何其他需要 RSR 只执行循环而不进行目标选择的插件管理。";
		goto IL_17cc;
		IL_1313:
		text2 = "用于PvP特定活动的可选模式。";
		goto IL_17cc;
		IL_1067:
		text2 = "在此循环中找不到该配置。请检查。";
		goto IL_17cc;
		IL_107f:
		text2 = "找不到该动作。请检查动作名称。";
		goto IL_17cc;
		IL_1223:
		text2 = "打开窗口以使用范围治疗。";
		goto IL_17cc;
		IL_122f:
		text2 = "打开窗口以使用单体治疗。";
		goto IL_17cc;
		IL_123b:
		text2 = "打开窗口以使用范围防御。";
		goto IL_17cc;
		IL_1247:
		text2 = "打开窗口以使用单体防御。";
		goto IL_17cc;
		IL_1253:
		text2 = "打开窗口以使用康复、坦克姿态技能或真北。";
		goto IL_17cc;
		IL_125f:
		text2 = "打开窗口以使用复活或退避。";
		goto IL_17cc;
		IL_126b:
		text2 = "打开窗口以前进。";
		goto IL_17cc;
		IL_1277:
		text2 = "打开窗口以后退。";
		goto IL_17cc;
		IL_1283:
		text2 = "打开窗口以使用防击退技能。";
		goto IL_17cc;
		IL_128f:
		text2 = "打开窗口以进行爆发。";
		goto IL_17cc;
		IL_129b:
		text2 = "打开窗口以加速。";
		goto IL_17cc;
		IL_12a7:
		text2 = "打开窗口以使用极限技。";
		goto IL_17cc;
		IL_12b3:
		text2 = "打开窗口以不使用咏唱技能。";
		goto IL_17cc;
		IL_12bf:
		text2 = "RSR 正在拦截动作时的指示器。";
		goto IL_17cc;
		IL_1043:
		text2 = "是否共享";
		goto IL_17cc;
		IL_105b:
		text2 = "将 {0} 修改为 {1}";
		goto IL_17cc;
		IL_07bb:
		text2 = "条件值";
		goto IL_17cc;
		IL_07c7:
		text2 = "动作条件";
		goto IL_17cc;
		IL_07d3:
		text2 = "特性条件";
		goto IL_17cc;
		IL_07df:
		text2 = "目标条件";
		goto IL_17cc;
		IL_07eb:
		text2 = "循环条件";
		goto IL_17cc;
		IL_07f7:
		text2 = "命名条件";
		goto IL_17cc;
		IL_0803:
		text2 = "区域条件";
		goto IL_17cc;
		IL_080f:
		text2 = "未加载任何循环！请检查“循环”标签页！";
		goto IL_17cc;
		IL_081b:
		text2 = "当前任务逻辑。";
		goto IL_17cc;
		IL_0827:
		text2 = "移除";
		goto IL_17cc;
		IL_0833:
		text2 = "从文件夹加载";
		goto IL_17cc;
		IL_083f:
		text2 = "分析每帧的PvE战斗信息并找出最佳动作。";
		goto IL_17cc;
		IL_084b:
		text2 = "无效循环！\n请更新到最新版本或联系 {0}！";
		goto IL_17cc;
		IL_0857:
		text2 = "点击切换循环";
		goto IL_17cc;
		IL_0863:
		text2 = "搜索结果";
		goto IL_17cc;
		IL_086f:
		text2 = "这包括单个战斗帧中几乎所有的可用信息，包括所有队员的状态、敌对目标状态、技能冷却、角色MP和HP、角色位置、敌对目标咏唱状态、连击状态、战斗时长、玩家等级等。\n\n随后它会在热键栏上高亮最佳动作，或帮助你点击它。";
		goto IL_17cc;
		IL_087b:
		text2 = "这是为一般战斗设计的，而不是为零式或绝境战内容设计的。\n\n请谨慎使用！虽然RSR并非专门为零式或绝境战内容设计，但在其中也能正常工作，但它不会替你处理机制。请注意并配合使用宏。";
		goto IL_17cc;
		IL_0887:
		text2 = "RSR 已通过点击动作帮助了你 {0:N0} 次。";
		goto IL_17cc;
		IL_0893:
		text2 = "状态宏";
		goto IL_17cc;
		IL_089f:
		text2 = "动作与设置宏";
		goto IL_17cc;
		IL_08ab:
		text2 = "兼容性";
		goto IL_17cc;
		IL_08b7:
		text2 = "支持者";
		goto IL_17cc;
		IL_08c3:
		text2 = "链接";
		goto IL_17cc;
		IL_08cf:
		text2 = "系统警告";
		goto IL_17cc;
		IL_08db:
		text2 = "警告消息";
		goto IL_17cc;
		IL_08e7:
		text2 = "警告时间";
		goto IL_17cc;
		IL_08f3:
		text2 = "Rotation Solver会帮助你选择目标并点击动作。任何改变这些的插件都会影响它的决策。\n\n以下插件历史上（但并非总是）造成过兼容性问题：";
		goto IL_17cc;
		IL_08ff:
		text2 = "无法正确执行RSR想要执行的行为。";
		goto IL_17cc;
		IL_090b:
		text2 = "与RSR的决策冲突";
		goto IL_17cc;
		IL_0917:
		text2 = "导致游戏崩溃";
		goto IL_17cc;
		IL_0923:
		text2 = "非常感谢Ko-fi赞助者。";
		goto IL_17cc;
		IL_092f:
		text2 = "打开配置文件夹";
		goto IL_17cc;
		IL_093b:
		text2 = "描述";
		goto IL_17cc;
		IL_0947:
		text2 = "配置";
		goto IL_17cc;
		IL_0953:
		text2 = "任务配置";
		goto IL_17cc;
		IL_095f:
		text2 = "状态";
		goto IL_17cc;
		IL_096b:
		text2 = "任务循环状态";
		goto IL_17cc;
		IL_0977:
		text2 = "用于自定义RSR何时自动使用特定动作。在左侧列表中点击动作图标。下方可以设置该特定动作的使用条件。每个动作都可以有不同的条件，以覆盖默认循环行为。";
		goto IL_17cc;
		IL_0983:
		text2 = "在冷却窗口中显示";
		goto IL_17cc;
		IL_098f:
		text2 = "允许该动作被拦截系统拦截";
		goto IL_17cc;
		IL_099b:
		text2 = "防止对精选怪物列表（例如 狩猎人偶）使用此动作";
		goto IL_17cc;
		IL_09a7:
		text2 = "允许该动作受最低HP功能限制";
		goto IL_17cc;
		IL_09b3:
		text2 = "如果目标低于此百分比，则不要使用此动作";
		goto IL_17cc;
		IL_09bf:
		text2 = "对此移动动作跳过 BossModReborn的位置安全检查";
		goto IL_17cc;
		IL_09cb:
		text2 = "使用此动作所需的击杀时间阈值";
		goto IL_17cc;
		IL_09d7:
		text2 = "使用此动作所需的目标数量";
		goto IL_17cc;
		IL_09e3:
		text2 = "此动作是否应检查所需状态效果";
		goto IL_17cc;
		IL_09ef:
		text2 = "此动作是否应检查目标的所需状态效果";
		goto IL_17cc;
		IL_09fb:
		text2 = "重新施加DOT/状态效果前的GCD数量";
		goto IL_17cc;
		IL_0a07:
		text2 = "自动治疗的HP比例（仅适用于治疗动作）";
		goto IL_17cc;
		IL_0a13:
		text2 = "强制条件具有更高优先级。如果满足强制条件，将忽略禁用条件。";
		goto IL_17cc;
		IL_0a1f:
		text2 = "强制条件（不支持）";
		goto IL_17cc;
		IL_0a2b:
		text2 = "强制自动使用动作的条件";
		goto IL_17cc;
		IL_0a37:
		text2 = "禁用条件（不支持）";
		goto IL_17cc;
		IL_0a43:
		text2 = "禁用自动使用动作的条件";
		goto IL_17cc;
		IL_0a4f:
		text2 = "在此窗口中，你可以设置可通过列表自定义的参数。";
		goto IL_17cc;
		IL_0a5b:
		text2 = "状态";
		goto IL_17cc;
		IL_0a67:
		text2 = "动作";
		goto IL_17cc;
		IL_0a73:
		text2 = "地图特定设置";
		goto IL_17cc;
		IL_0a7f:
		text2 = "状态名称或 ID";
		goto IL_17cc;
		IL_0a8b:
		text2 = "无敌";
		goto IL_17cc;
		IL_0a97:
		text2 = "优先级";
		goto IL_17cc;
		IL_0aa3:
		text2 = "可驱散的减益";
		goto IL_17cc;
		IL_0aaf:
		text2 = "禁止咏唱的减益";
		goto IL_17cc;
		IL_0abb:
		text2 = "如果目标拥有这些状态之一，则忽略该目标";
		goto IL_17cc;
		IL_0ac7:
		text2 = "如果目标拥有这些状态之一，则优先攻击该目标";
		goto IL_17cc;
		IL_0ad3:
		text2 = "可驱散减益列表";
		goto IL_17cc;
		IL_0adf:
		text2 = "如果你拥有这些减益之一，则不要采取动作";
		goto IL_17cc;
		IL_0aeb:
		text2 = "复制到剪贴板";
		goto IL_17cc;
		IL_0af7:
		text2 = "从剪贴板";
		goto IL_17cc;
		IL_0b03:
		text2 = "添加状态";
		goto IL_17cc;
		IL_0b0f:
		text2 = "动作名称或 ID";
		goto IL_17cc;
		IL_0b1b:
		text2 = "坦克死刑";
		goto IL_17cc;
		IL_0b27:
		text2 = "范围攻击";
		goto IL_17cc;
		IL_0b33:
		text2 = "击退";
		goto IL_17cc;
		IL_0b3f:
		text2 = "凝视/停止";
		goto IL_17cc;
		IL_0b4b:
		text2 = "如果目标正在咏唱这些动作之一，则使用坦克个人减伤能力";
		goto IL_17cc;
		IL_0b57:
		text2 = "如果目标正在咏唱这些动作之一，则使用范围减伤能力";
		goto IL_17cc;
		IL_0b63:
		text2 = "如果目标正在咏唱这些动作之一，则使用防击退能力";
		goto IL_17cc;
		IL_0b6f:
		text2 = "如果敌人正在咏唱此能力，则停止咏唱或采取动作";
		goto IL_17cc;
		IL_0b7b:
		text2 = "添加动作";
		goto IL_17cc;
		IL_0b87:
		text2 = "不要选中";
		goto IL_17cc;
		IL_0b93:
		text2 = "不要挑衅";
		goto IL_17cc;
		IL_0b9f:
		text2 = "有益范围位置";
		goto IL_17cc;
		IL_0bab:
		text2 = "永远不会被选为目标的敌人";
		goto IL_17cc;
		IL_0bb7:
		text2 = "你不想选为目标的敌人名称";
		goto IL_17cc;
		IL_0bc3:
		text2 = "永远不会被挑衅的敌人";
		goto IL_17cc;
		IL_0bcf:
		text2 = "你不想挑衅的敌人名称";
		goto IL_17cc;
		IL_0bdb:
		text2 = "添加有益范围位置";
		goto IL_17cc;
		IL_0be7:
		text2 = "能力";
		goto IL_17cc;
		IL_0bf3:
		text2 = "友方";
		goto IL_17cc;
		IL_0bff:
		text2 = "攻击";
		goto IL_17cc;
		IL_0c0b:
		text2 = "普通目标";
		goto IL_17cc;
		IL_0c17:
		text2 = "带有持续治疗的目标";
		goto IL_17cc;
		IL_0c23:
		text2 = "范围治疗oGCD的HP阈值";
		goto IL_17cc;
		IL_0c2f:
		text2 = "范围治疗GCD的HP阈值";
		goto IL_17cc;
		IL_0c3b:
		text2 = "单体治疗oGCD的HP阈值";
		goto IL_17cc;
		IL_0c47:
		text2 = "单体治疗GCD的HP阈值";
		goto IL_17cc;
		IL_0c53:
		text2 = "不移动";
		goto IL_17cc;
		IL_0c5f:
		text2 = "移动";
		goto IL_17cc;
		IL_0c6b:
		text2 = "搜索设置";
		goto IL_17cc;
		IL_0c77:
		text2 = "计时器";
		goto IL_17cc;
		IL_0c83:
		text2 = "自动切换";
		goto IL_17cc;
		IL_0c8f:
		text2 = "命名条件";
		goto IL_17cc;
		IL_0c9b:
		text2 = "其他";
		goto IL_17cc;
		IL_0ca7:
		text2 = "单个动作的动画锁定时间。例如 0.6 秒。";
		goto IL_17cc;
		IL_0cb3:
		text2 = "点击持续时间 - RSR将尝试在此刻点击。";
		goto IL_17cc;
		IL_0cbf:
		text2 = "理想点击时间";
		goto IL_17cc;
		IL_0ccb:
		text2 = "实际点击时间";
		goto IL_17cc;
		IL_0cd7:
		text2 = "自动关闭条件";
		goto IL_17cc;
		IL_0ce3:
		text2 = "自动切换至手动模式的条件";
		goto IL_17cc;
		IL_0cef:
		text2 = "自动切换至自动模式的条件";
		goto IL_17cc;
		IL_0cfb:
		text2 = "条件名称";
		goto IL_17cc;
		IL_0d07:
		text2 = "信息";
		goto IL_17cc;
		IL_0d13:
		text2 = "悬浮窗";
		goto IL_17cc;
		IL_0d1f:
		text2 = "窗口";
		goto IL_17cc;
		IL_0d2b:
		text2 = "更改RSR自动使用动作的方式";
		goto IL_17cc;
		IL_0d37:
		text2 = "动作使用与控制";
		goto IL_17cc;
		IL_0d43:
		text2 = "RSR 可以使用哪些动作";
		goto IL_17cc;
		IL_0d4f:
		text2 = "治疗使用与控制";
		goto IL_17cc;
		IL_0d5b:
		text2 = "RSR 应如何使用治疗能力";
		goto IL_17cc;
		IL_0d67:
		text2 = "自定义状态条件（不支持）";
		goto IL_17cc;
		IL_0d73:
		text2 = "范围治疗强制条件";
		goto IL_17cc;
		IL_0d7f:
		text2 = "单体治疗强制条件";
		goto IL_17cc;
		IL_0d8b:
		text2 = "范围防御强制条件";
		goto IL_17cc;
		IL_0d97:
		text2 = "单体防御强制条件";
		goto IL_17cc;
		IL_0da3:
		text2 = "驱散/姿态/身位强制条件";
		goto IL_17cc;
		IL_0daf:
		text2 = "复活/退避强制条件";
		goto IL_17cc;
		IL_0dbb:
		text2 = "前进强制条件";
		goto IL_17cc;
		IL_0dc7:
		text2 = "后退强制条件";
		goto IL_17cc;
		IL_0dd3:
		text2 = "防击退强制条件";
		goto IL_17cc;
		IL_0ddf:
		text2 = "加速强制条件";
		goto IL_17cc;
		IL_0deb:
		text2 = "禁止咏唱条件集";
		goto IL_17cc;
		IL_0df7:
		text2 = "这将更改RSR使用动作的方式";
		goto IL_17cc;
		IL_0e03:
		text2 = "配置";
		goto IL_17cc;
		IL_0e0f:
		text2 = "敌对";
		goto IL_17cc;
		IL_0e1b:
		text2 = "敌人目标选择逻辑。添加更多选项后，使用 /rotation Auto 时会在它们之间循环。\n使用 /rotation Settings TargetingTypes add <option> 添加，\n/rotation Settings TargetingTypes remove <option> 移除，\n以及 /rotation Settings TargetingTypes removeall 移除所有选项。";
		goto IL_17cc;
		IL_0e27:
		text2 = "上移";
		goto IL_17cc;
		IL_0e33:
		text2 = "下移";
		goto IL_17cc;
		IL_0e3f:
		text2 = "敌对目标选择条件";
		goto IL_17cc;
		IL_0e4b:
		text2 = "RSR 专注于循环本身。这些是附加功能，可能随时移除。";
		goto IL_17cc;
		IL_0e57:
		text2 = "事件";
		goto IL_17cc;
		IL_0e63:
		text2 = "内部";
		goto IL_17cc;
		IL_0e6f:
		text2 = "其他";
		goto IL_17cc;
		IL_0e7b:
		text2 = "添加事件";
		goto IL_17cc;
		IL_0e87:
		text2 = "在此窗口中，你可以设置使用动作后触发哪个宏。";
		goto IL_17cc;
		IL_0e93:
		text2 = "任务开始：";
		goto IL_17cc;
		IL_0e9f:
		text2 = "任务结束：";
		goto IL_17cc;
		IL_0eab:
		text2 = "删除事件";
		goto IL_17cc;
		IL_0eb7:
		text2 = "点击以反转。\n已反转：{0}";
		goto IL_17cc;
		IL_0ec3:
		text2 = "成员名称";
		goto IL_17cc;
		IL_0ecf:
		text2 = "循环为空。请登录或切换职业！";
		goto IL_17cc;
		IL_0edb:
		text2 = "绝境战";
		goto IL_17cc;
		IL_0ee7:
		text2 = "零式";
		goto IL_17cc;
		IL_0ef3:
		text2 = "诛灭战";
		goto IL_17cc;
		IL_0eff:
		text2 = "极神";
		goto IL_17cc;
		IL_0f0b:
		text2 = "迷宫";
		goto IL_17cc;
		IL_0f17:
		text2 = "深层迷宫";
		goto IL_17cc;
		IL_0f23:
		text2 = "多变迷宫";
		goto IL_17cc;
		IL_0f2f:
		text2 = "寻宝迷宫";
		goto IL_17cc;
		IL_0f3b:
		text2 = "友好部族任务";
		goto IL_17cc;
		IL_0f47:
		text2 = "特殊场景探索";
		goto IL_17cc;
		IL_0f53:
		text2 = "PvP";
		goto IL_17cc;
		IL_0f5f:
		text2 = "假面狂欢";
		goto IL_17cc;
		IL_0f6b:
		text2 = "斗兽奇弈";
		goto IL_17cc;
		IL_0f77:
		text2 = "延迟其转换为true";
		goto IL_17cc;
		IL_0f83:
		text2 = "延迟其转换";
		goto IL_17cc;
		IL_0f8f:
		text2 = "等级足够";
		goto IL_17cc;
		IL_0f9b:
		text2 = "时间偏移";
		goto IL_17cc;
		IL_0fa7:
		text2 = "充能";
		goto IL_17cc;
		IL_0fb3:
		text2 = "原始";
		goto IL_17cc;
		IL_0fbf:
		text2 = "调整后";
		goto IL_17cc;
		IL_0fcb:
		text2 = "{0} 的目标";
		goto IL_17cc;
		IL_0fd7:
		text2 = "来自所有";
		goto IL_17cc;
	}
}
