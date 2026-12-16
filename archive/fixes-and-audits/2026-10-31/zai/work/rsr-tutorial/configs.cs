using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Dalamud.Configuration;
using Dalamud.Game.Gui.Toast;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using Newtonsoft.Json;
using RotationSolver.Basic.Actions;
using RotationSolver.Basic.Attributes;
using RotationSolver.Basic.Data;

namespace RotationSolver.Basic.Configuration;

internal class Configs : IPluginConfiguration
{
	[JsonIgnore]
	public const string BasicTimer = "BasicTimer";

	[JsonIgnore]
	public const string BasicAutoSwitch = "BasicAutoSwitch";

	[JsonIgnore]
	public const string DutySpecificCrucibleOfTheUnbroken = "DutySpecificCrucibleOfTheUnbroken";

	[JsonIgnore]
	public const string DutySpecificTheMaskedCarnivale = "DutySpecificTheMaskedCarnivale";

	[JsonIgnore]
	public const string DutySpecificPvP = "DutySpecificPvP";

	[JsonIgnore]
	public const string DutySpecificFieldOps = "DutySpecificFieldOps";

	[JsonIgnore]
	public const string DutySpecificAlliance = "DutySpecificAlliance";

	[JsonIgnore]
	public const string DutySpecificDeepDungeon = "DutySpecificDeepDungeon";

	[JsonIgnore]
	public const string DutySpecificVariantDungeon = "DutySpecificVariantDungeon";

	[JsonIgnore]
	public const string DutySpecificTreasureDungeon = "DutySpecificTreasureDungeon";

	[JsonIgnore]
	public const string DutySpecificChaoticAlliance = "DutySpecificChaoticAlliance";

	[JsonIgnore]
	public const string DutySpecificDungeon = "DutySpecificDungeon";

	[JsonIgnore]
	public const string DutySpecificUltimate = "DutySpecificUltimate";

	[JsonIgnore]
	public const string DutySpecificExtreme = "DutySpecificExtreme";

	[JsonIgnore]
	public const string DutySpecificSavage = "DutySpecificSavage";

	[JsonIgnore]
	public const string BasicParams = "BasicParams";

	[JsonIgnore]
	public const string UiInformation = "UiInformation";

	[JsonIgnore]
	public const string UiWindows = "UiWindows";

	[JsonIgnore]
	public const string PvPSpecificControls = "PvPSpecificControls";

	[JsonIgnore]
	public const string AutoActionUsage = "AutoActionUsage";

	[JsonIgnore]
	public const string HealingActionCondition = "HealingActionCondition";

	[JsonIgnore]
	public const string PhantomDutyRotationConfiguration = "PhantomDutyRotationConfiguration";

	[JsonIgnore]
	public const string TargetConfig = "TargetConfig";

	[JsonIgnore]
	public const string Extra = "Extra";

	[JsonIgnore]
	public const string Rotations = "Rotations";

	[JsonIgnore]
	public const string List = "List";

	[JsonIgnore]
	public const string List2 = "List2";

	[JsonIgnore]
	public const string List3 = "List3";

	[JsonIgnore]
	public const string Debug = "Debug";

	public const int CurrentVersion = 12;

	[ConditionBool]
	[UI("Prevent specific Flat Damage/Death actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockflatdamagedeathimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Slow actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockslowimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Petrification actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockpetrificationimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Paralysis actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockparalysisimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Interrupt actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockinterruptimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Blind actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockblindimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Stun actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockstunimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Sleep actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blocksleepimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Bind actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockbindimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific Heavy actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockheavyimmuneBLU = false;

	[ConditionBool]
	[UI("Prevent specific aspected actions from being used against mobs that are immune to that aspect.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blockimmuneBLU = true;

	[ConditionBool]
	[UI("If a mob is weak to a specific aspect, only use actions of that aspect.", Filter = "DutySpecificTheMaskedCarnivale")]
	private static readonly bool _blocknonweakBLU = false;

	[ConditionBool]
	[UI("Still allow unaspected actions.", Filter = "DutySpecificTheMaskedCarnivale", Parent = "BlocknonweakBlu")]
	private static readonly bool _allowunaspectedBLU = true;

	[ConditionBool]
	[UI("O12S - Packet Filter logic.", Description = "Treat OmegaM/OmegaF as immune if you have their corresponding Packet Filter status (also applies to Normal).", Filter = "DutySpecificSavage")]
	private static readonly bool _o12sOmegaMF = true;

	[ConditionBool]
	[UI("M8S - Wolf Pack/Stone Pack logic.", Description = "Treat Wolf of Wind/Wolf of Stone as immune if you don't have the corresponding status for it.", Filter = "DutySpecificSavage")]
	private static readonly bool _m8sWindStone = true;

	[ConditionBool]
	[UI("M9S - Only use cleave logic.", Description = "This should clear up any targeting issues when a nail, the boss, and a flail are near each other at the same time.", Filter = "DutySpecificSavage")]
	private static readonly bool _m9sCleaveOnly = true;

	[ConditionBool]
	[UI("M9S - Cell Targeting logic.", Description = "Treat Cells as immune if you don't have the corresponding status for it.", Filter = "DutySpecificSavage")]
	private static readonly bool _m9sCellTargeting = true;

	[ConditionBool]
	[UI("M9S - Ads Targeting logic.", Description = "Prioritize Doornail or Flail based on role and distance to target.", Filter = "DutySpecificSavage")]
	private static readonly bool _m9sAdsTargeting = true;

	[ConditionBool]
	[UI("M10S - Firesnaking/Watersnaking targeting logic.", Description = "Priotize Red Hot if you have firesnaking buff, and Deep Blue if you have watersnaking buff (also applies to Normal).", Filter = "DutySpecificSavage")]
	private static readonly bool _m10sBroTargeting = true;

	[ConditionBool]
	[UI("Limitless Blue Extreme - Whaleback logic.", Description = "Treat Bismark Shell/Bismark Corona as immune if you don't have the Whaleback status", Filter = "DutySpecificExtreme")]
	private static readonly bool _limitlessBlueTargeting = true;

	[ConditionBool]
	[UI("Cinder Drift Extreme - Pall Targeting logic.", Description = "Treat Pall of Rage/Pall of Grief as immune if you don't have the corresponding status for it.", Filter = "DutySpecificExtreme")]
	private static readonly bool _cinderDriftPallTargeting = true;

	[ConditionBool]
	[UI("The Unmaking Extreme - Shadow logic.", Description = "Treat Shadow as immune if you don't have the corresponding status", Filter = "DutySpecificExtreme")]
	private static readonly bool _theUnmakingShadow = true;

	[ConditionBool]
	[UI("The Epic of Alexander (Ultimate) - Jagd Doll logic.", Description = "Treat Jagd Doll ads as immune when HP is less than 25%.", Filter = "DutySpecificUltimate")]
	private static readonly bool _teaJagdDoll = true;

	[ConditionBool]
	[UI("The Epic of Alexander (Ultimate) - True Heart logic.", Description = "Treat True Heart ad as immune.", Filter = "DutySpecificUltimate")]
	private static readonly bool _teaTrueHeart = true;

	[ConditionBool]
	[UI("The Omega Protocol (Ultimate) - Packet Filter logic.", Description = "Treat OmegaM/OmegaF as immune if you have their corresponding Packet Filter status.", Filter = "DutySpecificUltimate")]
	private static readonly bool _topOmegaMF = true;

	[ConditionBool]
	[UI("Futures Rewritten (Ultimate) - Crystal Of Darkness logic.", Description = "Treat Crystal Of Darkness ad as immune.", Filter = "DutySpecificUltimate")]
	private static readonly bool _fruCrystalOfDarkness = true;

	[ConditionBool]
	[UI("Dancing Mad (Ultimate) - Hero/Villain logic.", Description = "Treat bosses as immune if you don't have the corresponding status for it.", Filter = "DutySpecificUltimate")]
	private static readonly bool _dmuBossImmune = true;

	[ConditionBool]
	[UI("The Ghimlyt Dark - Colossus Rubricatus ad.", Description = "Treat Colossus Rubricatus as immune while its casting scripted action which leads to its death.", Filter = "DutySpecificDungeon")]
	private static readonly bool _colossusRubricatusImmune = true;

	[ConditionBool]
	[UI("Dohn Mheg - Liars Lyre mechancic.", Description = "Treat Liars Lyre as immune if you don't have the Unfooled status.", Filter = "DutySpecificDungeon")]
	private static readonly bool _dohnMhegLyre = true;

	[ConditionBool]
	[UI("The Meso Terminal - Thanatos logic.", Description = "Treat Jailers in second boss fight as immune if you don't have corresponding buff.", Filter = "DutySpecificDungeon")]
	private static readonly bool _jailerImmune = true;

	[ConditionBool]
	[UI("Forked Tower Blood - Dead Star logic.", Description = "Treat Triton/Nereid/Phobos as immune if you don't have the corresponding status for it.", Filter = "DutySpecificFieldOps")]
	private static readonly bool _forkedtowerDeadStar = true;

	[ConditionBool]
	[UI("Forked Tower Magic - First Boss Villian/Hero.", Description = "Treat the first boss of Forked Tower as immune if you don't have the corresponding status for it.", Filter = "DutySpecificFieldOps")]
	private static readonly bool _forkedtowerFirstBossVillianHero = true;

	[ConditionBool]
	[UI("North Horn CE - Tiny Mage targetting logic.", Description = "Treat Tiny Mage CE mobs as immune if you're more than 5 yalms away and they are not the farthest along their cast.", Filter = "DutySpecificFieldOps")]
	private static readonly bool _northHornTinyMage = true;

	[ConditionBool]
	[UI("Elemental Weakness Tracking.", Description = "Enable tracking of elemental weaknesses for debug. This enables you to track weaknesses to report to dev. See Debug > Occult Crescent Weaknesses.", Filter = "DutySpecificFieldOps")]
	private static readonly bool _elementalWeaknessTracking = false;

	[ConditionBool]
	[UI("Pilgrim's Traverse - Eminent Grief logic.", Description = "Treat Eminent Grief as immune if you don't have Light Vengeance buff, and treat Devoured Eater as immune if you don't have Dark Vengeance buff.", Filter = "DutySpecificDeepDungeon")]
	private static readonly bool _eminent = true;

	[ConditionBool]
	[UI("The Labyrinth of the Ancients - Thanatos logic.", Description = "Treat Thanatos as immune if you don't have Astral Realignment buff.", Filter = "DutySpecificAlliance")]
	private static readonly bool _thanatosImmune = true;

	[ConditionBool]
	[UI("The Void Ark - Irminsul and Sawtooth logic.", Description = "Treat Irminsul and Sawtooth as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	private static readonly bool _irminsulSawtoothImmune = true;

	[ConditionBool]
	[UI("The Puppets' Bunker - Superior Flight Unit logic.", Description = "Treat each Superior Flight Unit as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	private static readonly bool _superiorFlightUnitImmune = true;

	[ConditionBool]
	[UI("The Tower at Paradigm's Breach - Hansel and Gretel logic.", Description = "Treat each Hansel/Gretel as immune if you are at an angle that would cause you to take rebound damage from the shield mechanic.", Filter = "DutySpecificAlliance")]
	private static readonly bool _hanselorGretelShieldedImmune = true;

	[ConditionBool]
	[UI("Jeuno: The First Walk - The Ark Angels logic.", Description = "Treat each Ark Angel as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	private static readonly bool _jeunoBossImmune = true;

	[ConditionBool]
	[UI("Windurst: The Third Walk - Alexander Resurrected logic.", Description = "Treat Alexander and/or Gordius Systems as immune if they have Perfect Defense.", Filter = "DutySpecificAlliance")]
	private static readonly bool _alexanderImmune = true;

	[ConditionBool]
	[UI("Cloud of Darkness - Ads phase logic.", Description = "Treat Cloud of Darkness/Stygian as immune if you don't have corresponding buff.", Filter = "DutySpecificChaoticAlliance")]
	private static readonly bool _codImmune = true;

	[ConditionBool]
	[UI("The Sil'dihn Subterrane - Drakefamily ads logic.", Description = "Custom logic to treat certain drakes as immune to kill them in a specific order for the purposes Variant path 12.", Filter = "DutySpecificVariantDungeon")]
	private static readonly bool _drakeImmune = true;

	[ConditionBool]
	[UI("Treasure Dungeons - Timed mob logic.", Description = "Priotizes limited time mobs in treasure dungeons to resolve extra loot mechanic.", Filter = "DutySpecificTreasureDungeon")]
	private static readonly bool _treasuredungeontimed = true;

	[ConditionBool]
	[UI("Treasure Dungeons - Numbered mob logic.", Description = "Sets mobs with number plates as top priority in order from lowest to highest to resolve extra loot mechanic.", Filter = "DutySpecificTreasureDungeon")]
	private static readonly bool _treasuredungeonnumbered = true;

	[ConditionBool]
	[UI("Ignore TTK for PvP purposes.", Filter = "DutySpecificPvP")]
	private static readonly bool _ignorePvPTTK = true;

	[ConditionBool]
	[UI("Prioritize A tier tomeliths in Shatter.", Filter = "DutySpecificPvP")]
	private static readonly bool _prioAtomelith = false;

	[ConditionBool]
	[UI("Prioritize B tier tomeliths in Shatter.", Filter = "DutySpecificPvP")]
	private static readonly bool _prioBtomelith = false;

	[JobConfig]
	[UI("Ignore Invincibility for PvP purposes.", Filter = "DutySpecificPvP")]
	private static readonly bool _ignorePvPInvincibility = false;

	[ConditionBool]
	[UI("Auto turn off when dead in PvP.", Filter = "DutySpecificPvP")]
	private static readonly bool _autoOffWhenDeadPvP = true;

	[ConditionBool]
	[UI("Auto turn off when PvP match ends.", Filter = "DutySpecificPvP")]
	private static readonly bool _autoOffPvPMatchEnd = true;

	[ConditionBool]
	[UI("Auto turn on when PvP match starts.", Filter = "DutySpecificPvP")]
	private static readonly bool _autoOnPvPMatchStart = true;

	[ConditionBool]
	[UI("Set RSR to PvP specific state when enabled in PvP zone.", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpStateControl = false;

	[ConditionBool]
	[UI("Don't use any actions while in Guard.", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpGuardControl = true;

	[ConditionBool]
	[UI("Cancel cast in PvP if the target gains Guard and the action does not ignore Guard.", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpGuardCancel = false;

	[ConditionBool]
	[UI("Use Purify to remove Stun debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifyStun = true;

	[ConditionBool]
	[UI("Use Purify to remove Silence debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifySilence = true;

	[ConditionBool]
	[UI("Use Purify to remove Deep Freeze debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifyDeepFreeze = true;

	[ConditionBool]
	[UI("Use Purify to remove Miracle of Nature debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifyMiracleOfNature = true;

	[ConditionBool]
	[UI("Use Purify to remove Heavy debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifyHeavy = false;

	[ConditionBool]
	[UI("Use Purify to remove Bind debuff", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpPurifyBind = false;

	[ConditionBool]
	[UI("Lock out GCD cycle if you are below 50% HP and have over 2000 MP for heals (Experimental).", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpGCDLockControl = true;

	[ConditionBool]
	[UI("Allow Sprint when no target is set even if youre in range of hostiles (Experimental).", Filter = "DutySpecificPvP")]
	private static readonly bool _pvpAllowSprintWithoutTarget = true;

	[ConditionBool]
	[UI("Use BMR intergration to verify safety of movement actions/actions that cause movement for automatic usage. (Experimental)", Filter = "AutoActionUsage", Section = 5)]
	private static readonly bool _bmrSafetyCheckAuto = false;

	[ConditionBool]
	[UI("Use BMR intergration to verify safety of movement actions/actions that cause movement for intercepted usage. (Experimental)", Filter = "AutoActionUsage", Section = 5)]
	private static readonly bool _bmrSafetyCheckIntercept = false;

	[ConditionBool]
	[UI("Intercept player input and queue it for RSR to execute the action. (PvE only)", Filter = "AutoActionUsage", Section = 5)]
	private static readonly bool _interceptAction3 = true;

	[ConditionBool]
	[UI("Allow intercepting Spells.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptSpell3 = true;

	[ConditionBool]
	[UI("Allow intercepting Weaponskills.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptWeaponskill3 = true;

	[ConditionBool]
	[UI("Allow intercepting Abilities.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptAbility3 = true;

	[ConditionBool]
	[UI("Allow intercepting actions in macros.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptMacro = false;

	[ConditionBool]
	[UI("Allow intercepting actions that are currently on cooldown.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptCooldown = false;

	[ConditionBool]
	[UI("Pass original player input to action manager. (Enabling this will cause clipping).", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _interceptPassing = true;

	[ConditionBool]
	[UI("Use BossModReborn's Cooldown Planner actions with the interception system (Experimental)", Description = "When enabled and BossModReborn is loaded, RSR will allow actions planned in BMR's Cooldown Planner to pass through the intercept system when their window is active.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	private static readonly bool _useBMRPlan = false;

	[ConditionBool]
	[UI("Ignore status application against mobs that are status capped.", Filter = "AutoActionUsage", Section = 3)]
	private static readonly bool _statuscap2 = true;

	[ConditionBool]
	[UI("Don't attack new mobs by AoE.", Description = "Never use any AoE action when this may attack mobs that are not hostile targets.", Filter = "AutoActionUsage", Section = 3)]
	private static readonly bool _noNewHostiles = false;

	[ConditionBool]
	[UI("Disable automatically during area transitions.", Description = "Automatically turn off combat state when moving between different areas.", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffBetweenArea = true;

	[ConditionBool]
	[UI("Disable automatically during cutscenes.", Description = "Automatically turn off combat state during cutscenes.", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffCutScene = true;

	[ConditionBool]
	[UI("Auto turn off when switching jobs", Description = "Automatically turn off combat state when you change your job/class.", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffSwitchClass = true;

	[ConditionBool]
	[UI("Auto turn off when dead in PvE.", Description = "Automatically turn off combat state when your character dies.", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffWhenDead = true;

	[ConditionBool]
	[UI("Auto turn off when duty is completed.", Description = "Automatically turn off combat state when a duty (instance) ends.", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffWhenDutyCompleted = true;

	[ConditionBool]
	[UI("Enable changelog window popup on update", Description = "Show a popup window with the changelog when the plugin updates.", Filter = "UiInformation")]
	private static readonly bool _changelogPopup = true;

	[ConditionBool]
	[UI("Show plugin status in DTR bar.", Description = "Display the plugin's current status in the server information bar.", Filter = "UiInformation")]
	private static readonly bool _showInfoOnDtr = true;

	[ConditionBool]
	[UI("Display plugin status in toast popup", Description = "Show a toast notification with the combat state when changed.", Filter = "UiInformation")]
	private static readonly bool _showInfoOnToast = false;

	[ConditionBool]
	[UI("Lock movement when casting or performing certain actions.", Description = "Prevents your character from moving while casting or using specific actions.", Filter = "Extra")]
	private static readonly bool _poslockCasting = false;

	[ConditionBool]
	[UI("Lock actions when casting Passage Of Arms during AOE mitigations.", Filter = "Extra")]
	private static readonly bool _pldlockCasting = false;

	[ConditionBool]
	[UI("Lock actions when casting Collective Unconscious during AOE mitigations.", Filter = "Extra")]
	private static readonly bool _astlockCasting = false;

	[ConditionBool]
	[UI("Lock actions when casting Phantom Flurry.", Filter = "Extra")]
	private static readonly bool _blulockCasting = true;

	/// <markdown file="Auto" name="Gemdraughts/Tinctures/Pots Usage" section="Action Usage and Control">
	/// Sets whether to use damage-boosting potions and in which duty. You also need to enable the specific
	/// potion in the `Actions` tab, under `Items`.
	/// </markdown>
	[JobConfig]
	[UI("Only used automatically if coded into the rotation", Description = "This setting is only used if the rotation specifically supports automatic tincture usage.", Filter = "AutoActionUsage", PvPFilter = JobFilterType.NoJob)]
	private readonly TinctureUseType _TinctureType = TinctureUseType.InHighEndDuty;

	[ConditionBool]
	[UI("Automatically use Anti-Knockback role actions (Arms Length, Surecast)", Description = "Enable to automatically use anti-knockback abilities when needed based on anti-knockback action list in List menu.", Filter = "AutoActionUsage")]
	private static readonly bool _useKnockback = true;

	[ConditionBool]
	[UI("Automatically use HP Potions", Description = "Enable to allow the plugin to use HP potions automatically.", Filter = "AutoActionUsage")]
	private static readonly bool _useHpPotions = false;

	[ConditionBool]
	[UI("Automatically use MP Potions", Description = "Enable to allow the plugin to use MP potions automatically.", Filter = "AutoActionUsage")]
	private static readonly bool _useMpPotions = false;

	[ConditionBool]
	[UI("Automatically use Phoenix Down", Description = "Enable to allow the plugin to use Phoenix Down item. (Experimental feature)", Filter = "AutoActionUsage")]
	private static readonly bool _usePhoenixDown = false;

	[ConditionBool]
	[UI("Use Phoenix Down only if no Raiser alive in party", Parent = "UsePhoenixDown")]
	private static readonly bool _usePhoenixDownHealerLogic = true;

	[ConditionBool]
	[UI("Allow the use of AOEs against priority-marked targets.", Description = "Enable to allow AoE actions to hit targets with priority markers.", Parent = "ChooseAttackMark")]
	private static readonly bool _canAttackMarkAOE = true;

	[ConditionBool]
	[UI("Teaching mode", Filter = "UiInformation")]
	private static readonly bool _teachingMode = false;

	[ConditionBool]
	[UI("Auto-target in teaching mode while in combat", Description = "When teaching mode is active, automatically switch your target to match the rotation's suggested action target. Useful for tanks and healers where the optimal target may differ from your current selection.", Parent = "TeachingMode")]
	private static readonly bool _teachingModeAutoTarget = false;

	[ConditionBool]
	[UI("Show target hint in Next Action window", Description = "When teaching mode is active, display the rotation's suggested target name below the Next Action icon. Shown in orange if you don't have that target selected, green if you do.", Parent = "TeachingMode")]
	private static readonly bool _teachingModeShowTargetHint = false;

	[ConditionBool]
	[UI("Simulate the effect of pressing abilities", Filter = "UiInformation")]
	private static readonly bool _keyboardNoise = true;

	[ConditionBool]
	[UI("Activate auto mode when countdown starts", Filter = "BasicAutoSwitch", Section = 1)]
	private static readonly bool _startOnCountdown = true;

	[ConditionBool]
	[UI("Start manual mode instead of auto mode when countdown starts", Parent = "StartOnCountdown")]
	private static readonly bool _countdownStartsManualMode = false;

	[ConditionBool]
	[UI("Cancel auto mode if combat starts early during countdown", Filter = "BasicAutoSwitch", Section = 1)]
	private static readonly bool _cancelStateOnCombatBeforeCountdown = false;

	[ConditionBool]
	[UI("I understand that Auto On settings will turn RSRs autorotation on, automatically.", Filter = "BasicAutoSwitch", Section = 1)]
	private static readonly bool _AutoOnYes = false;

	[ConditionBool]
	[UI("Auto turn on manual mode when attacked.", Parent = "AutoOnYes")]
	private static readonly bool _startOnAttackedBySomeone2 = false;

	[ConditionBool]
	[UI("Auto turn on auto mode when party is in combat.", Parent = "AutoOnYes")]
	private static readonly bool _startOnPartyIsInCombat2 = false;

	[ConditionBool]
	[UI("Auto turn on auto mode when alliance is in combat.", Parent = "AutoOnYes")]
	private static readonly bool _startOnAllianceIsInCombat2 = false;

	[ConditionBool]
	[UI("Auto turn on auto mode when in combat in Bozja/Eureka/Occult Fate/CE", Parent = "AutoOnYes")]
	private static readonly bool _startOnFieldOpInCombat2 = false;

	/// <markdown file="Auto" name="Use healing abilities when playing a non-healer role" section="Healing Usage and Control">
	/// Allow usage of healing abilities when not playing as a healer (such as Vercure, Bloodbath, etc.)
	/// </markdown>
	[ConditionBool]
	[UI("Use healing abilities when playing a non-healer role.", Filter = "HealingActionCondition", Section = 1)]
	private static readonly bool _useHealWhenNotAHealer = true;

	[JobConfig]
	[UI("Use interrupt abilities if possible.", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Interrupt, PvPFilter = JobFilterType.NoJob)]
	private static readonly bool _interruptibleMoreCheck = true;

	[ConditionBool]
	[UI("Provoke anything not on the no provoke list.", Filter = "AutoActionUsage", Section = 3)]
	private static readonly bool _provokeAnything = false;

	[ConditionBool]
	[UI("Stop casting if the target dies.", Filter = "Extra")]
	private static readonly bool _useStopCasting = false;

	/// <markdown file="Auto" name="Cleanse all dispellable debuffs" section="Action Usage and Control">
	/// Enabling this setting will force the usage of Esuna on all target that are affected by a
	/// cleansable debuff.
	/// </markdown>
	[ConditionBool]
	[UI("Cleanse all dispellable debuffs regardless of healing.", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Dispel, PvPFilter = JobFilterType.NoJob)]
	private static readonly bool _dispelAll = false;

	[ConditionBool]
	[UI("Debug Mode", Filter = "Debug")]
	private static readonly bool _inDebug = false;

	[ConditionBool]
	[UI("Enable Action Tracer (ONLY toggle this at dev request)", Filter = "Debug")]
	private static readonly bool _enableActionTracer = false;

	[ConditionBool]
	[UI("Mirror tracer output to Dalamud plugin log", Parent = "EnableActionTracer")]
	private static readonly bool _traceMirrorToPluginLog = false;

	[ConditionBool]
	[UI("Make /rotation Manual a toggle command.", Filter = "BasicParams")]
	private static readonly bool _toggleManual = false;

	[ConditionBool]
	[UI("Make /rotation Auto a toggle command. (Normal behavior cycles between targeting settings)", Filter = "BasicParams")]
	private static readonly bool _toggleAuto = false;

	[ConditionBool]
	[UI("Only show these windows if there are enemies or in duty", Filter = "UiWindows")]
	private static readonly bool _onlyShowWithHostileOrInDuty = false;

	[ConditionBool]
	[UI("Show Control Window", Filter = "UiWindows")]
	private static readonly bool _showControlWindow = false;

	[ConditionBool]
	[UI("Lock Control Window", Filter = "UiWindows")]
	private static readonly bool _isControlWindowLock = false;

	[ConditionBool]
	[UI("Show Next Action Window", Filter = "UiWindows")]
	private static readonly bool _showNextActionWindow = false;

	[ConditionBool]
	[UI("Show Intercepted Action Window", Filter = "UiWindows")]
	private static readonly bool _showInterceptedActionWindow = false;

	[ConditionBool]
	[UI("No Inputs", Parent = "ShowNextActionWindow")]
	private static readonly bool _isInfoWindowNoInputs = false;

	[ConditionBool]
	[UI("No Move", Parent = "ShowNextActionWindow")]
	private static readonly bool _isInfoWindowNoMove = false;

	[ConditionBool]
	[UI("Show Items' Cooldown", Parent = "ShowCooldownWindow")]
	private static readonly bool _showItemsCooldown = false;

	[ConditionBool]
	[UI("Show GCD Cooldown", Parent = "ShowCooldownWindow")]
	private static readonly bool _showGCDCooldown = false;

	[ConditionBool]
	[UI("Show Original Cooldown", Filter = "UiInformation")]
	private static readonly bool _useOriginalCooldown = false;

	[ConditionBool]
	[UI("Always Show Cooldowns", Filter = "UiInformation")]
	private static readonly bool _showCooldownsAlways = false;

	[ConditionBool]
	[UI("Show tooltips", Filter = "UiInformation")]
	private static readonly bool _showTooltips = true;

	[ConditionBool]
	[UI("Show Action Context Menu Enable/Disable toggle", Filter = "UiWindows")]
	private static readonly bool _showContext = true;

	[ConditionBool]
	[UI("Show random usage hints at top of configuration window", Description = "Displays rotating tips in the main panel; updates every 7 seconds.", Filter = "UiInformation")]
	private static readonly bool _showHints = true;

	[ConditionBool]
	[UI("Color disabled actions on hotbars", Description = "When enabled, actions you have disabled in RSR will be tinted on in-game hotbars.", Filter = "UiInformation")]
	private static readonly bool _reddenDisabledHotbarActions = false;

	[ConditionBool]
	[UI("Display do action feedback on toast", Filter = "UiInformation")]
	private static readonly bool _showToastsAboutDoAction = false;

	[ConditionBool]
	[UI("Allow rotations that use this config to use abilities defined in the rotation as burst", Filter = "AutoActionUsage", Section = 4)]
	private static readonly bool _autoBurst = true;

	/// <markdown file="Auto" name="Disable hostile actions if something is casting an action on the Gaze/Stop list" section="Action Usage and Control">
	/// This setting is linked with the <see cref="F:RotationSolver.Basic.Configuration.OtherConfiguration.HostileCastingStop">Gaze/Stop list.</see>
	/// </markdown>
	[ConditionBool]
	[UI("Disable hostile actions if something is casting an action on the Gaze/Stop list (EXPERIMENTAL)", Filter = "AutoActionUsage", Section = 4)]
	private static readonly bool _castingStop = false;

	[ConditionBool]
	[UI("Disable for the entire duration (Enabling this will prevent your actions for the entire cast.)", Filter = "AutoActionUsage", Section = 4, Parent = "CastingStop")]
	private static readonly bool _castingStopCalculate = false;

	/// <markdown file="Auto" name="Automatic Healing Thresholds" section="Healing Usage and Control" isSubsection="1">
	/// When enabled, you can customize the healing thresholds for when healing will be cast occur on target(s).
	/// </markdown>
	[ConditionBool]
	[UI("Automatic Healing Thresholds", Filter = "HealingActionCondition", Section = 1, Order = 1)]
	private static readonly bool _autoHeal = true;

	/// <markdown file="Auto" name="Stop Healing Cast After Reaching Threshold" section="Healing Usage and Control" isSubsection="1">
	/// When enabled, you can customize the healing thresholds for when healing will be cast occur on target(s).
	/// </markdown>
	[ConditionBool]
	[UI("Stop single target GCD healing after reaching threshold. (EXTREMELY Experimental)", Filter = "HealingActionCondition", Section = 1, Order = 2, Description = "If you have another healer on the team, their healing might put the target player(s) above the healing threshold and you'll waste MP. This interrupts the cast if it happens.")]
	private static readonly bool _stopHealingAfterThresholdExperimental2 = false;

	/// <markdown file="Auto" name="Auto-use oGCD abilities" section="Action Usage and Control" isSubsection="1">
	/// Whether to use oGCD abilities or not at all.
	/// </markdown>
	[ConditionBool]
	[UI("Auto-use oGCD abilities", Filter = "AutoActionUsage")]
	private static readonly bool _useAbility = true;

	[ConditionBool]
	[UI("Use defensive actions", Filter = "AutoActionUsage", Description = "It is recommended to check this option if you are playing Raids or you can plan the heal and defense ability usage by yourself.")]
	private static readonly bool _useDefenseAbility = true;

	[ConditionBool]
	[UI("Automatically use Single Target defensive actions", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	private static readonly bool _useSTDefense = true;

	[ConditionBool]
	[UI("Automatically use AOE defensive actions", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	private static readonly bool _useAOEDefense = true;

	[ConditionBool]
	[UI("Use BossModReborn timeline for proactive mitigation", Description = "When enabled and BossModReborn is loaded, RSR will use its timeline data to trigger defensive abilities before raidwides and tankbusters hit.", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	private static readonly bool _useBMRTimeline = false;

	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	[UI("HP%% needed to use single/self targetted mitigation on Tanks", Parent = "UseDefenseAbility", PvEFilter = JobFilterType.Tank)]
	private readonly float _healthForAutoDefense = 1f;

	[ConditionBool]
	[UI("Automatically activate tank stance", Parent = "UseAbility", PvEFilter = JobFilterType.Tank)]
	private static readonly bool _autoTankStance = true;

	[ConditionBool]
	[UI("Auto provoke when there is another tank in party", Description = "Automatically use provoke when an enemy is attacking a non-tank member of the party while there is more than one tank in party.", Parent = "UseAbility", PvEFilter = JobFilterType.Tank)]
	private static readonly bool _autoProvokeForTank = true;

	/// <markdown file="Auto" name="Auto True North" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._useAbility">
	/// Whether to cast True North when playing as a melee DPS when you do not have the right
	/// positional on the enemy.
	/// </markdown>
	[ConditionBool]
	[UI("Auto True North (Melee DPS)", Parent = "UseAbility", PvEFilter = JobFilterType.Melee)]
	private static readonly bool _autoUseTrueNorth = true;

	[ConditionBool]
	[UI("Use movement speed increase abilities when out of combat and in duty.", Parent = "UseAbility")]
	private static readonly bool _autoSpeedOutOfCombat = true;

	[ConditionBool]
	[UI("Use movement speed increase abilities when out of combat and out of duty.", Parent = "UseAbility")]
	private static readonly bool _autoSpeedOutOfCombatNoDuty = false;

	[ConditionBool]
	[UI("Use Sprint when a party tank is sprinting (non-tanks only).", Parent = "UseAbility")]
	private static readonly bool _autoSprintWithTank = false;

	[ConditionBool]
	[UI("Use beneficial ground-targeted actions", Description = "1.    Self-Target Fallback:\r\nIf range is zero, always targets the player and returns all affectable targets at the player's position.\r\n2.    Preferred Positions (OnLocations):\r\n•    Tries to get predefined beneficial positions for the current territory.\r\n•    If none are found and the content is a trial or raid, uses fallback points (e.g., 0,0 or 100,100 point as those are the center of arenas most of the time).\r\n•    Picks the closest point to the player, applies a small random offset, and checks if it’s within effect range.\r\n•    If so, returns that as the target area.\r\n3.    Boss Positional Fallback:\r\n•    If the current target is a boss with positional requirements and within range, uses the boss’s position (or a point within range) as the target area.\r\n4.    Party Member Fallback:\r\n•    Gathers party members within range + effect range.\r\n•    Attempts to find a party member who is being attacked (tank or focus target).\r\n•    If found, calculates whether to stay at the player’s position or move closer to the tank, based on distances and effect range.\r\n•    If not found or not needed, defaults to the player’s position.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _useGroundBeneficialAbility = true;

	/// <markdown file="Auto" name="Use beneficial ground-targeted actions when moving" section="Healing Usage and Control">
	/// Enable to allow the usage of ground AoE actions while moving, such as Earthly Star (AST), Sacred Soil (SCH), etc.
	/// </markdown>
	[JobConfig]
	[UI("Use beneficial ground-targeted actions when moving.", Parent = "UseGroundBeneficialAbility")]
	private static readonly bool _useGroundBeneficialAbilityWhenMoving = false;

	[JobConfig]
	[UI("Use beneficial ground-targeted actions only on self, skipping other logic.", Parent = "UseGroundBeneficialAbility")]
	private static readonly bool _useGroundBeneficialAbilityOnlySelf = false;

	[JobConfig]
	[UI("Use beneficial ground-targeted actions on party Tank if present, skipping other logic.", Parent = "UseGroundBeneficialAbility")]
	private static readonly bool _useTargetTankForGroundHeal = false;

	[ConditionBool]
	[UI("Show Cooldown Window", Filter = "UiWindows")]
	private static readonly bool _showCooldownWindow = false;

	[ConditionBool]
	[UI("Show Action Timeline Window", Filter = "UiWindows")]
	private static readonly bool _showActionTimelineWindow = false;

	[ConditionBool]
	[UI("Only show timeline in combat", Parent = "ShowActionTimelineWindow")]
	private static readonly bool _actionTimelineOnlyInCombat = true;

	[ConditionBool]
	[UI("Only show timeline when RSR is active", Parent = "ShowActionTimelineWindow")]
	private static readonly bool _actionTimelineOnlyWhenActive = true;

	[ConditionBool]
	[UI("Show oGCD actions in timeline", Parent = "ShowActionTimelineWindow")]
	private static readonly bool _actionTimelineShowOGCD = true;

	[ConditionBool]
	[UI("Show auto-attacks in timeline", Parent = "ShowActionTimelineWindow")]
	private static readonly bool _actionTimelineShowAutoAttack = false;

	[ConditionBool]
	[UI("Save timeline to JSON file after combat", Parent = "ShowActionTimelineWindow")]
	private static readonly bool _actionTimelineSaveToFile = false;

	[ConditionBool]
	[UI("Record AOE actions", Filter = "List")]
	private static readonly bool _recordCastingArea = true;

	[ConditionBool]
	[UI("Auto turn off RSR when combat is over for more than:", Filter = "BasicAutoSwitch")]
	private static readonly bool _autoOffAfterCombat = true;

	[ConditionBool]
	[UI("Enable RSR click counter in main menu", Filter = "Extra")]
	private static readonly bool _enableClickingCount = true;

	[ConditionBool]
	[UI("Hide all warnings", Filter = "UiInformation")]
	private static readonly bool _hideWarning = false;

	/// <markdown file="Auto" name="Only heal self when not a Healer" section="Healing Usage and Control">
	/// When enabled and not a healer, skills that can target someone and heal will only target you.
	/// </markdown>
	[ConditionBool]
	[UI("Only heal self when not a Healer", Filter = "HealingActionCondition", Section = 1)]
	private static readonly bool _onlyHealSelfWhenNoHealer = false;

	[ConditionBool]
	[UI("Only use healing abilities as a non-healer if there are no living healers in the party.", Description = "When enabled, non-healer jobs (such as DPS or tanks) will only use healing abilities if there are no healers in the party, or if all healers are incapacitated (at 0 HP). \r\nIf at least one healer is alive, non-healers will not use healing abilities.", Filter = "HealingActionCondition", Section = 1)]
	private static readonly bool _onlyHealAsNonHealIfNoHealers = false;

	[ConditionBool]
	[UI("Show toggled setting and new value in chat.", Filter = "UiInformation")]
	private static readonly bool _ShowToggledSettingInChat = false;

	[ConditionBool]
	[UI("Record knockback actions", Filter = "List2")]
	private static readonly bool _recordKnockbackies = false;

	[ConditionBool]
	[UI("Set Blue Mage Actions Automatically", Description = "When using a Blue Mage Rotation, RSR can automatically set your spell book to the spells required by that rotation.", Filter = "Extra")]
	private static readonly bool _setBluActions2 = false;

	[JobConfig]
	[UI("Prioritize raising dead players over Healing/Defense.", Filter = "HealingActionCondition", Section = 2)]
	private static readonly bool _raisePlayerFirst = false;

	[JobConfig]
	[UI("Raise player by using Swiftcast/Dualcast if available", Description = "If this is disabled, you will never use Swiftcast/Dualcast to raise players.", Filter = "HealingActionCondition", Section = 2)]
	private static readonly bool _raisePlayerBySwift = true;

	[JobConfig]
	[UI("Hard cast Raise logic", Filter = "HealingActionCondition", Section = 2)]
	private readonly HardCastRaiseType _HardCastRaiseType = HardCastRaiseType.HardCastNormal;

	[JobConfig]
	[UI("Raise styles", Filter = "HealingActionCondition", Section = 2)]
	private readonly RaiseType _RaiseType;

	[JobConfig]
	[UI("Raise players that have the Brink of Death debuff", Filter = "HealingActionCondition", Section = 2)]
	private static readonly bool _raiseBrinkOfDeath = true;

	[JobConfig]
	[UI("Raise non-Healers from bottom of party list to the top (Light Party 2 Healer Behavior)", Filter = "HealingActionCondition", Section = 2)]
	private static readonly bool _h2 = false;

	[JobConfig]
	[UI("Raise Red Mage and Summoners first if no Tanks or Healers are dead", Filter = "HealingActionCondition", Section = 2)]
	private static readonly bool _offRaiserRaise = false;

	[ConditionBool]
	[UI("Heal party members when not in combat.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _healOutOfCombat = false;

	[ConditionBool]
	[UI("Heal solo instance NPCs (Only enable as needed)", Description = "Experimental.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _friendlyBattleNPCHeal = false;

	[ConditionBool]
	[UI("Heal and raise Party NPCs.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _friendlyPartyNPCHealRaise3 = true;

	[ConditionBool]
	[UI("Treat your chocobo as a party member", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _chocoboPartyMember = false;

	[ConditionBool]
	[UI("Treat focus targeted player as party member in alliance raids", Description = "Experimental, includes Chaotic.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _focusTargetIsParty = false;

	[ConditionBool]
	[UI("Heal party members with GCD if there is nothing to do in combat.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _healWhenNothingTodo = true;

	[ConditionBool]
	[UI("Prioritize Low HP tank for tankbusters.", Filter = "HealingActionCondition", Section = 3)]
	private static readonly bool _priolowtank = false;

	/// <markdown file="Basic" name="Action Ahead">
	/// Percent of your GCD time remaining on a GCD cycle before RSR will try to queue the next GCD.
	///
	/// This setting controls how many oGCDs RSR will try to fit in a single GCD window.
	/// Lower numbers mean more oGCDs, but potentially more GCD clipping.
	/// </markdown>
	[JobConfig]
	[Range(0.05f, 0.4f, ConfigUnitType.Percent, 0.005f)]
	[UI("Action Ahead (Percent of your GCD time remaining on a GCD cycle before RSR will try to queue the next GCD)", Filter = "BasicTimer", Description = "This setting controls how many oGCDs RSR will try to fit in a single GCD window\nLower numbers mean more oGCDs, but potentially more GCD clipping")]
	private readonly float _action6head = 0.25f;

	/// <summary>
	/// Remove extra lag-induced animation lock delay from instant casts (read tooltip!)
	/// Do NOT use with XivAlexander or NoClippy - this should automatically disable itself if they are detected, but double check first!
	/// </summary>
	[ConditionBool]
	[UI("Remove extra lag-induced animation lock delay from instant casts (read tooltip!)", Description = "Do NOT use with XivAlexander, BMR tweaks enabled, or NoClippy - this should automatically disable itself if they are detected, but double check first!", Filter = "Extra")]
	private static readonly bool _removeAnimationLockDelay = false;

	/// <summary>
	/// Remove extra framerate-induced cooldown delay
	/// Dynamically adjusts cooldown and animation locks to ensure queued actions resolve immediately regardless of framerate limitations
	/// </summary>
	[ConditionBool]
	[UI("Remove extra framerate-induced cooldown delay", Description = "Dynamically adjusts cooldown and animation locks to ensure queued actions resolve immediately regardless of framerate limitations", Filter = "Extra")]
	private static readonly bool _removeCooldownDelay = false;

	[ConditionBool]
	[UI("Enable cactbot timeline integration (Extremely experimental)", Description = "Connects to OverlayPlugin's WebSocket server and reacts to cactbot broadcast messages (raidwide, tankbuster, knockback, downtime/untargetable).", Filter = "Extra")]
	private static readonly bool _enableCactbotTimeline = false;

	[ConditionBool]
	[UI("Show cactbot event toasts (debug)", Description = "Show a toast when a cactbot broadcast is received and mapped to a RotationSolver special.", Filter = "Extra")]
	private static readonly bool _showCactbotToasts = false;

	[ConditionBool]
	[UI("Use movement actions towards the object/mob in the center of the screen", Description = "If enabled, movement actions target the object or mob at the center of your screen. If disabled, they target the object or mob your character is facing.", Filter = "TargetConfig", Section = 2)]
	private static readonly bool _moveTowardsScreenCenter = false;

	[ConditionBool]
	[UI("Prioritize mob/object targets with attack markers", Description = "Targets with attack markers will be prioritized for actions.", Filter = "TargetConfig")]
	private static readonly bool _chooseAttackMark = true;

	[ConditionBool]
	[UI("Prioritize enemy parts", Description = "Enemy parts, such as Titan's Heart, will be prioritized as targets.", Filter = "TargetConfig")]
	private static readonly bool _prioEnemyParts = true;

	[ConditionBool]
	[UI("Never attack targets with stop markers.", Description = "Targets with stop markers will not be attacked.", Filter = "TargetConfig")]
	private static readonly bool _filterStopMark2 = false;

	[ConditionBool]
	[UI("Treat 1hp targets as invincible.", Description = "Targets with only 1 HP will be treated as invincible and ignored; for rare cases where target is invincible but is not given a status for it.", Filter = "TargetConfig")]
	private static readonly bool _filterOneHPInvincible = true;

	[ConditionBool]
	[UI("Ignore Non-Fate targets while in a Fate and Fate targets if not in Fate.", Description = "When in a Fate, only Fate targets are considered. When not in a Fate, Fate targets are ignored.", Filter = "TargetConfig")]
	private static readonly bool _ignoreNonFateInFate = true;

	[ConditionBool]
	[UI("Move to the furthest position for targeting area movement actions.", Filter = "TargetConfig", Section = 2)]
	private static readonly bool _moveAreaActionFarthest = false;

	[ConditionBool]
	[UI("Hard Target for all actions", Description = "If this is disabled, RSR will only use the game's built-in soft-targeting for allies for heals, shields, etc.", Filter = "TargetConfig", Section = 3)]
	private static readonly bool _switchTargetFriendly2 = false;

	[ConditionBool]
	[UI("Set target to closest targetable enemy if no valid action target nearby and target not set while in combat (This works in Manual mode as well)", Filter = "TargetConfig", Section = 3)]
	private static readonly bool _targetFreely = false;

	[ConditionBool]
	[UI("Only attack targets in view.", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _onlyAttackInView = false;

	[ConditionBool]
	[UI("Only attack targets in vision cone", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _onlyAttackInVisionCone = false;

	[ConditionBool]
	[UI("Target Hunt/Relic/Leve priority. (Relic behavior bugged)", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _targetHuntingRelicLevePriority = true;

	[ConditionBool]
	[UI("Target quest priority (Overrides engage setting).", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _targetQuestPriority = true;

	[ConditionBool]
	[UI("Block targeting quest mobs belonging to other players.", Filter = "TargetConfig", Section = 1)]
	private static readonly bool targetQuestThings3 = true;

	[ConditionBool]
	[UI("Ignore all other FATE target when Forlorn available.", Filter = "TargetConfig", Section = 1)]
	private static readonly bool forlornPriority = true;

	[ConditionBool]
	[UI("Ignore target dummies", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _disableTargetDummys = false;

	[ConditionBool]
	[UI("Target Fate priority", Filter = "TargetConfig", Section = 1)]
	private static readonly bool _targetFatePriority = true;

	[ConditionBool]
	[UI("Delay autotarget.", Filter = "TargetConfig")]
	private static readonly bool _targetDelayEnable = false;

	[ConditionBool]
	[UI("Treat target dummy as a boss.", Filter = "TargetConfig", Section = 3)]
	private static readonly bool _dummyBoss = true;

	[ConditionBool]
	[UI("Prioritize Low HP targets instead of High HP targets when using Small Target and multiple Small targets present.", Filter = "TargetConfig")]
	private static readonly bool _smallHP = false;

	[ConditionBool]
	[UI("Prioritize Low HP targets instead of High HP targets when using Big Target and multiple Big targets present.", Filter = "TargetConfig")]
	private static readonly bool _bigHP = false;

	[JobConfig]
	[UI("Engage settings", Filter = "TargetConfig", PvPFilter = JobFilterType.NoJob)]
	private readonly TargetHostileType _hostileType = TargetHostileType.AllTargetsWhenSoloInDuty;

	[JobConfig]
	[UI("MP threshold under which to use Lucid Dreaming", Filter = "HealingActionCondition")]
	[Range(0f, 10000f, ConfigUnitType.None, 0.005f)]
	private readonly int _lucidDreamingMpThreshold = 6000;

	/// <markdown file="Auto" name="HP threshold for AoE healing oGCDs (Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **oGCD** AoE healing abilities **when they have a heal-over-time already applied to them, by you or a teammate**.
	///
	/// This is calculated with the <see cref="P:RotationSolver.Basic.Configuration.Configs.HealthDifference">standard AoE healing deviation</see>.
	///
	/// Use the button this setting to calculate your preferred values.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthAreaAbilityHot = 0.55f;

	/// <markdown file="Auto" name="HP threshold for AoE healing GCDs (Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **GCD** AoE healing abilities **when they have a heal-over-time already applied to them, by you or a teammate**.
	///
	/// This is calculated with the <see cref="P:RotationSolver.Basic.Configuration.Configs.HealthDifference">standard AoE healing deviation</see>.
	///
	/// Use the button this setting to calculate your preferred values.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthAreaSpellHot = 0.55f;

	/// <markdown file="Auto" name="HP threshold for AoE healing GCDs (No heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **oGCD** AoE healing abilities.
	///
	/// This is calculated with the <see cref="P:RotationSolver.Basic.Configuration.Configs.HealthDifference">standard AoE healing deviation</see>.
	///
	/// Use the button this setting to calculate your preferred values.
	/// </markdown> 
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthAreaAbility = 0.75f;

	/// <markdown file="Auto" name="HP threshold for AoE healing GCDs (No heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **GCD** AoE healing abilities.
	///
	/// This is calculated with the <see cref="P:RotationSolver.Basic.Configuration.Configs.HealthDifference">standard AoE healing deviation</see>.
	///
	/// Use the button this setting to calculate your preferred values.
	/// </markdown> 
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthAreaSpell = 0.65f;

	/// <markdown file="Auto" name="HP threshold for single-target healing oGCDs (Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **oGCD** single-target healing abilities **when they have a heal-over-time already applied to them, by you or a teammate**.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthSingleAbilityHot = 0.65f;

	/// <markdown file="Auto" name="HP threshold for single-target healing GCDs (Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **GCD** single-target healing abilities **when they have a heal-over-time already applied to them, by you or a teammate**.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthSingleSpellHot = 0.55f;

	/// <markdown file="Auto" name="HP threshold for single-target healing oGCDs (No Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **oGCD** AoE healing abilities.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthSingleAbility = 0.7f;

	/// <markdown file="Auto" name="HP threshold for single-target healing GCDs (No Heal-over-time)" section="Healing Usage and Control" subsection="RotationSolver.Basic.Configuration.Configs._autoHeal">
	/// Relates to **GCD** single-target healing abilities.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	private readonly float _healthSingleSpell = 0.65f;

	/// <markdown file="Auto" name="The HP% for tank to use invulnerability" section="Action Usage and Control">
	/// The threshold to automatically use your tank invulnerability action when falling below the HP percentage set.
	/// </markdown>
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	[UI("The HP%% for tank to use invulnerability", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Tank, PvPFilter = JobFilterType.NoJob)]
	private readonly float _healthForDyingTanks = 0.15f;

	[JobConfig]
	private readonly string _PvPRotationChoice = string.Empty;

	[JobConfig]
	private readonly string _rotationChoice = string.Empty;

	[JobConfig]
	private readonly ConcurrentDictionary<uint, ActionConfig> _rotationActionConfig = new ConcurrentDictionary<uint, ActionConfig>();

	[JobConfig]
	private readonly ConcurrentDictionary<uint, ItemConfig> _rotationItemConfig = new ConcurrentDictionary<uint, ItemConfig>();

	[JobChoiceConfig]
	private readonly ConcurrentDictionary<string, string> _rotationConfigurations = new ConcurrentDictionary<string, string>();

	public ConcurrentDictionary<uint, string> DutyRotationChoice = new ConcurrentDictionary<uint, string>();

	[JsonProperty]
	private Dictionary<Job, Dictionary<string, ConcurrentDictionary<string, string>>> _rotationConfigurationsDict = new Dictionary<Job, Dictionary<string, ConcurrentDictionary<string, string>>>();

	[JsonProperty]
	private Dictionary<Job, bool> _ignorePvPInvincibilityDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, TinctureUseType> _TinctureTypeDict = new Dictionary<Job, TinctureUseType>();

	[JsonProperty]
	private Dictionary<Job, bool> _interruptibleMoreCheckDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, float> _healthForAutoDefenseDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, bool> _useGroundBeneficialAbilityWhenMovingDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _useGroundBeneficialAbilityOnlySelfDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _useTargetTankForGroundHealDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _raisePlayerFirstDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _raisePlayerBySwiftDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, HardCastRaiseType> _HardCastRaiseTypeDict = new Dictionary<Job, HardCastRaiseType>();

	[JsonProperty]
	private Dictionary<Job, RaiseType> _RaiseTypeDict = new Dictionary<Job, RaiseType>();

	[JsonProperty]
	private Dictionary<Job, bool> _raiseBrinkOfDeathDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _h2Dict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, bool> _offRaiserRaiseDict = new Dictionary<Job, bool>();

	[JsonProperty]
	private Dictionary<Job, float> _action6headDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, TargetHostileType> _hostileTypeDict = new Dictionary<Job, TargetHostileType>();

	[JsonProperty]
	private Dictionary<Job, int> _lucidDreamingMpThresholdDict = new Dictionary<Job, int>();

	[JsonProperty]
	private Dictionary<Job, float> _healthAreaAbilityHotDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthAreaSpellHotDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthAreaAbilityDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthAreaSpellDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthSingleAbilityHotDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthSingleSpellHotDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthSingleAbilityDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthSingleSpellDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, float> _healthForDyingTanksDict = new Dictionary<Job, float>();

	[JsonProperty]
	private Dictionary<Job, string> _PvPRotationChoiceDict = new Dictionary<Job, string>();

	[JsonProperty]
	private Dictionary<Job, string> _rotationChoiceDict = new Dictionary<Job, string>();

	[JsonProperty]
	private Dictionary<Job, ConcurrentDictionary<uint, ActionConfig>> _rotationActionConfigDict = new Dictionary<Job, ConcurrentDictionary<uint, ActionConfig>>();

	[JsonProperty]
	private Dictionary<Job, ConcurrentDictionary<uint, ItemConfig>> _rotationItemConfigDict = new Dictionary<Job, ConcurrentDictionary<uint, ItemConfig>>();

	public int Version { get; set; } = 12;

	public string LastSeenChangelog { get; set; } = "0.0.0.0";

	public bool TutorialDone { get; set; }

	public List<ActionEventInfo> Events { get; private set; } = new List<ActionEventInfo>();

	public SortedSet<Job> DisabledJobs { get; private set; } = new SortedSet<Job>();

	public string[] RotationLibs { get; set; } = Array.Empty<string>();

	public List<TargetingType> TargetingTypes { get; set; } = new List<TargetingType>();

	public MacroInfo DutyStart { get; set; } = new MacroInfo();

	public MacroInfo DutyEnd { get; set; } = new MacroInfo();

	[JobConfig]
	[UI("The HP for using Guard.", Filter = "DutySpecificPvP")]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	public float HealthForGuard { get; set; } = 0.15f;

	[UI("Intercepted action execution window (amount of time RSR is allowed to attempt to use an action after it has been intercepted)", Filter = "AutoActionUsage", Section = 5)]
	[Range(1f, 10f, ConfigUnitType.Seconds, 0.005f)]
	public float InterceptActionTime { get; set; } = 5f;

	[UI("How far ahead (in seconds) to look up upcoming Cooldown Planner actions", Parent = "UseBmrPlan", Filter = "AutoActionUsage", Section = 5)]
	[Range(1f, 60f, ConfigUnitType.Seconds, 1f)]
	public float BMRPlanLookAheadSeconds { get; set; } = 5f;

	/// <markdown file="Auto" name="What kind of AoE moves to use" section="Action Usage and Control">
	/// - Full: Use all available AoE actions.
	/// - Cleave: Use only single-target AoE actions.
	/// - Off: Do not use any AoE actions.
	/// </markdown>
	[UI("What kind of AoE moves to use.", Description = "Full: Use all available AoE actions.\nCleave: Use only single-target AoE actions.\nOff: Do not use any AoE actions.", Filter = "AutoActionUsage", Section = 3)]
	public ConfigTypes.AoEType AoEType { get; set; } = ConfigTypes.AoEType.Full;

	[UI("DTR Behaviour", Filter = "UiInformation", Parent = "ShowInfoOnDtr")]
	public DTRType DTRType { get; set; }

	[UI("", Action = ActionID.PassageOfArmsPvE, Parent = "PoslockCasting")]
	public bool PosPassageOfArms { get; set; }

	[UI("", Action = ActionID.FlamethrowerPvE, Parent = "PoslockCasting")]
	public bool PosFlameThrower { get; set; }

	[UI("", Action = ActionID.ImprovisationPvE, Parent = "PoslockCasting")]
	public bool PosImprovisation { get; set; }

	[UI("Unlock movement when pressing both left and right mouse buttons.", Parent = "PoslockCasting")]
	public bool PosLockMouse { get; set; }

	[UI("Use HP Potions when HP% is lower than this", Parent = "UseHpPotions")]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.002f)]
	public float UseHpPotionsPercent { get; set; } = 0.5f;

	[UI("Use MP Potions when MP% is lower than this", Parent = "UseMpPotions")]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.002f)]
	public float UseMpPotionsPercent { get; set; } = 0.5f;

	[UI("Use damaging gap closer abilites if the distance to your target is less than this.", Filter = "AutoActionUsage")]
	[Range(0f, 30f, ConfigUnitType.Yalms, 1f)]
	public float DistanceForMoving2 { get; set; } = 3f;

	[UI("Disabled actions hotbar tint color", Parent = "ReddenDisabledHotbarActions", Filter = "UiInformation")]
	public Vector4 HotbarDisabledTintColor { get; set; } = new Vector4(1f, 0f, 0f, 0.4f);

	[UI("Configurable amount of time before the cast finishes that RSR stops taking actions", Filter = "AutoActionUsage", Section = 4, Parent = "CastingStop")]
	[Range(0f, 15f, ConfigUnitType.Seconds, 0.005f)]
	public float CastingStopTime { get; set; } = 2.5f;

	[UI("Seconds before raidwide to use area mitigation", Parent = "UseBmrTimeline")]
	[Range(1f, 15f, ConfigUnitType.Seconds, 0.5f)]
	public float BMRRaidwideMitWindow { get; set; } = 5f;

	[UI("Seconds before tankbuster to use single mitigation", Parent = "UseBmrTimeline", PvEFilter = JobFilterType.Tank)]
	[Range(1f, 10f, ConfigUnitType.Seconds, 0.5f)]
	public float BMRTankbusterMitWindow { get; set; } = 3f;

	[UI("Seconds before knockback to use anti-knockback", Parent = "UseBmrTimeline")]
	[Range(1f, 10f, ConfigUnitType.Seconds, 0.5f)]
	public float BMRKnockbackWindow { get; set; } = 3f;

	[UI("Number of hostiles", Parent = "UseDefenseAbility", PvEFilter = JobFilterType.Tank)]
	[Range(1f, 8f, ConfigUnitType.None, 0.05f)]
	public int AutoDefenseNumber { get; set; } = 2;

	[UI("Auto turn off RSR when combat is over for more than...", Parent = "AutoOffAfterCombat")]
	[Range(0f, 600f, ConfigUnitType.Seconds, 0.005f)]
	public float AutoOffAfterCombatTime { get; set; } = 30f;

	[UI("The angle of your vision cone", Parent = "OnlyAttackInVisionCone")]
	[Range(0f, 90f, ConfigUnitType.Degree, 0.02f)]
	public float AngleOfVisionCone { get; set; } = 45f;

	/// <markdown file="Auto" name="Melee Range action using offset" section="Action Usage and Control">
	/// Additional buffer in yalms where ranged attacks will be used for melee classes. For example,
	/// if you are playing as Samurai and this setting is set to `1`, Enpi will only be used starting
	/// at 4 yalms.
	///
	/// This is because the default "overflow" for the melee range is 3 yalms, which means you can cast
	/// melee attacks 3 yalms outside the enemy's hitbox. This setting (the offset) takes max melee range and
	/// adds the value you set.
	///
	/// This setting exists to leave you time to approach and enter in melee range of the enemy without wasting
	/// a GCD.
	/// </markdown>
	[UI("Melee Ranged action usage offset", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Melee, PvPFilter = JobFilterType.Melee)]
	[Range(0f, 5f, ConfigUnitType.Yalms, 0.02f)]
	public float MeleeRangedOffset { get; set; } = 1f;

	[UI("When their minimum HP is lower than this.", Parent = "HealWhenNothingTodo")]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.002f)]
	public float HealWhenNothingTodoBelow { get; set; } = 0.8f;

	[UI("Heal tank first if their HP is lower than this.", Filter = "HealingActionCondition", Section = 1)]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	public float HealthTankRatio { get; set; } = 0.45f;

	[UI("Heal healer first if their HP is lower than this.", Filter = "HealingActionCondition", Section = 1)]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	public float HealthHealerRatio { get; set; } = 0.4f;

	[UI("Heal self first if your HP is lower than this.", Filter = "HealingActionCondition", Section = 1)]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	public float HealthSelfRatio { get; set; } = 0.4f;

	/// <markdown file="Auto" name="How early before next GCD should RSR use swiftcast for raise" section="Healing Usage and Control">
	/// If your cast a GCD and your cooldown is of 2.5 seconds, if a teammate dies when your cooldown starts, the Swiftcast action will wait
	/// the specified amount of time before your cooldown ends to cast Swiftcast. This is to prevent using your Swiftcast too early and waste it
	/// if your co-healer manages to raise your target within your global cooldown period.
	/// </markdown>
	[JobConfig]
	[UI("How early before next GCD should RSR use swiftcast for raise", Filter = "HealingActionCondition", Section = 2)]
	[Range(0f, 1f, ConfigUnitType.Seconds, 0.01f)]
	public float SwiftcastBuffer { get; set; } = 0.6f;

	/// <markdown file="Auto" name="Random delay range for resurrecting players" section="Healing Usage and Control">
	/// In order to not make is so obvious that you use RSR, casting a raise action will be delayed by a random amount of seconds
	/// between the two values.
	/// </markdown>
	[UI("Random delay range for resurrecting players.", Filter = "HealingActionCondition", Section = 2)]
	[Range(0f, 10f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 RaiseDelay2 { get; set; } = new Vector2(3f, 3f);

	[UI("Random delay range for dispelling statuses.", Filter = "HealingActionCondition", Section = 2)]
	[Range(0f, 10f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 EsunaDelay { get; set; } = new Vector2(0f, 0f);

	[Range(0f, 10000f, ConfigUnitType.None, 100f)]
	[UI("Never raise player if MP is less than this", Filter = "HealingActionCondition", Section = 2)]
	public int LessMPNoRaise { get; set; } = 2400;

	/// <markdown file="Extra" name="HP standard deviation for using AoE heal">
	/// Controls how much party members' HP must differ before using AoE healing instead
	/// of single-target heals. Lower values require party members to have more similar HP
	/// for AoE healing to trigger (more selective). Higher values allow AoE healing even
	/// when HP differences are larger (less selective). Adjust only if you want to fine-tune
	/// AoE heal behavior.
	/// </markdown>
	[UI("HP standard deviation for using AoE heal.", Description = "Controls how much party members' HP must differ before using AoE healing instead of single-target heals. Lower values require party members to have more similar HP for AoE healing to trigger (more selective). Higher values allow AoE healing even when HP differences are larger (less selective). Adjust only if you want to fine-tune AoE heal behavior.", Filter = "Extra")]
	[Range(0f, 0.5f, ConfigUnitType.Percent, 0.02f)]
	public float HealthDifference { get; set; } = 0.25f;

	/// <markdown file="Basic" name="The duration of special windows opened by /rotation commands by default">
	/// The duration of special windows opened by /rotation commands by default.
	/// (Found in Main =&gt; Macros)
	/// </markdown>
	[UI("The duration of special windows opened by /rotation commands by default.", Filter = "BasicTimer", Section = 1)]
	[Range(1f, 20f, ConfigUnitType.Seconds, 1f)]
	public float SpecialDuration { get; set; } = 3f;

	[UI("Random range of delay for RSR to stop attacking when the target is dead or immune to damage.", Parent = "UseStopCasting")]
	[Range(0f, 3f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 StopCastingDelay { get; set; } = new Vector2(0.5f, 1f);

	[UI("The range of random delay before interrupting hostile targets.", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Interrupt, PvPFilter = JobFilterType.NoJob)]
	[Range(0f, 3f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 InterruptDelay { get; set; } = new Vector2(0.5f, 1f);

	[UI("Provoke random delay range.", Parent = "AutoProvokeForTank")]
	[Range(0f, 10f, ConfigUnitType.Seconds, 0.05f)]
	public Vector2 ProvokeDelay { get; set; } = new Vector2(0.5f, 1f);

	[UI("Not In Combat random delay range.", Filter = "BasicParams")]
	[Range(0f, 10f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 NotInCombatDelay { get; set; } = new Vector2(2f, 3f);

	/// <markdown file="Basic" name="Clicking actions random delay range">
	/// Delay between showing the clicking/pressing effect on the actions
	/// in your hotbars.
	/// </markdown>
	[UI("Clicking actions random delay range.", Filter = "BasicTimer")]
	[Range(0f, 0.25f, ConfigUnitType.Seconds, 0.002f)]
	public Vector2 ClickingDelay { get; set; } = new Vector2(0.1f, 0.2f);

	[UI("Downtime healing delay range.", Parent = "HealWhenNothingTodo")]
	[Range(0f, 5f, ConfigUnitType.Seconds, 0.05f)]
	public Vector2 HealWhenNothingTodoDelay { get; set; } = new Vector2(0.5f, 1f);

	/// <markdown file="Basic" name="How soon before countdown is finished to start casting or attacking">
	/// How soon before countdown is finished to start casting or attacking.
	/// </markdown>
	[UI("How soon before countdown is finished to start casting or attacking.", Filter = "BasicTimer", Section = 1, PvPFilter = JobFilterType.NoJob)]
	[Range(0f, 0.7f, ConfigUnitType.Seconds, 0.002f)]
	public float CountDownAhead { get; set; } = 0.4f;

	[UI("Cooldown window icon size")]
	[Range(0f, 80f, ConfigUnitType.Pixels, 0.2f)]
	public float CooldownWindowIconSize { get; set; } = 30f;

	[UI("Next Action Size Ratio", Parent = "ShowControlWindow")]
	[Range(0f, 10f, ConfigUnitType.Percent, 0.02f)]
	public float ControlWindowNextSizeRatio { get; set; } = 1.5f;

	[UI("GCD icon size", Parent = "ShowControlWindow")]
	[Range(0f, 80f, ConfigUnitType.Pixels, 0.2f)]
	public float ControlWindowGCDSize { get; set; } = 40f;

	[UI("oGCD icon size", Parent = "ShowControlWindow")]
	[Range(0f, 80f, ConfigUnitType.Pixels, 0.2f)]
	public float ControlWindow0GCDSize { get; set; } = 30f;

	[UI("Control Progress Height")]
	[Range(2f, 30f, ConfigUnitType.Yalms, 0.005f)]
	public float ControlProgressHeight { get; set; } = 8f;

	[UI("Stop healing when time to kill is lower than:", Parent = "UseHealWhenNotAHealer")]
	[Range(0f, 30f, ConfigUnitType.Seconds, 0.02f)]
	public float AutoHealTimeToKill { get; set; } = 8f;

	[UI("The minimum time between updating RSR information. (Raising this will help with framerate issues but can cause issues with rotation performance)", Filter = "BasicTimer")]
	[JobConfig]
	[Range(0f, 0.3f, ConfigUnitType.Seconds, 0.002f)]
	public float MinUpdatingTime { get; set; }

	/// <summary>
	/// Animation lock max. simulated delay in milliseconds
	/// Configures the maximum simulated delay in milliseconds when using animation lock removal - this is required and cannot be reduced to zero.
	/// Setting this to 20ms will enable triple-weaving when using autorotation. The minimum setting to remove triple-weaving is 26ms.
	/// The minimum of 20ms has been accepted by FFLogs and should not cause issues with your logs.
	/// </summary>
	[UI("Animation lock max. simulated delay (read tooltip!)", Description = "Configures the maximum simulated delay in milliseconds when using animation lock removal - this is required and cannot be reduced to zero. Setting this to 20ms will enable triple-weaving when using autorotation. The minimum setting to remove triple-weaving is 26ms. The minimum of 20ms has been accepted by FFLogs and should not cause issues with your logs.", Parent = "RemoveAnimationLockDelay", Filter = "Extra")]
	[Range(20f, 50f, ConfigUnitType.None, 1f)]
	public int AnimationLockDelayMax2 { get; set; } = 26;

	[UI("Animation lock delay smoothing factor", Parent = "RemoveAnimationLockDelay", Filter = "Extra")]
	[Range(0.3f, 0.95f, ConfigUnitType.None, 0.01f)]
	public float AnimLockDelaySmoothing { get; set; } = 0.3f;

	[UI("Max cooldown adjustment (ms)", Parent = "RemoveCooldownDelay", Filter = "Extra")]
	[Range(10f, 150f, ConfigUnitType.None, 1f)]
	public int CooldownAdjustMaxMs { get; set; } = 100;

	[UI("Highlight color.", Parent = "TeachingMode")]
	public Vector4 TeachingModeColor { get; set; } = new Vector4(0f, 1f, 0f, 1f);

	[UI("Target color", Parent = "TargetColor")]
	public Vector4 TargetColor { get; set; } = new Vector4(1f, 0.2f, 0f, 0.8f);

	[UI("Locked Control Window's Background", Parent = "ShowControlWindow")]
	public Vector4 ControlWindowLockBg { get; set; } = new Vector4(0f, 0f, 0f, 0.55f);

	[UI("Unlocked Control Window's Background", Parent = "ShowControlWindow")]
	public Vector4 ControlWindowUnlockBg { get; set; } = new Vector4(0f, 0f, 0f, 0.75f);

	[UI("Info Window's Background", Filter = "UiWindows")]
	public Vector4 InfoWindowBg { get; set; } = new Vector4(0f, 0f, 0f, 0.4f);

	[UI("Range of time before locking onto aggro'd or new target to attack", Description = "(Do not set too low, can rip newly aggro'd dungeon mobs off tanks).", Filter = "TargetConfig", Parent = "TargetDelayEnable")]
	[Range(0f, 3f, ConfigUnitType.Seconds, 0.005f)]
	public Vector2 TargetDelay { get; set; } = new Vector2(0f, 0f);

	[UI("The size of the sector angle that can be selected as the moveable target", Description = "If the selection mode is based on character facing, i.e., targets within the character's viewpoint are moveable targets.\nIf the selection mode is screen-centered, i.e., targets within a sector drawn upward from the character's point are movable targets.", Filter = "TargetConfig", Section = 2)]
	[Range(0f, 90f, ConfigUnitType.Degree, 0.02f)]
	public float MoveTargetAngle { get; set; } = 24f;

	[UI("If target's TTK is higher than this, regard it as boss.", Filter = "TargetConfig", Section = 1)]
	[Range(10f, 1800f, ConfigUnitType.Seconds, 0.02f)]
	public float BossTimeToKill { get; set; } = 90f;

	[UI("If target's TTK is lower than this, regard it as dying.", Filter = "TargetConfig", Section = 1)]
	[Range(0f, 60f, ConfigUnitType.Seconds, 0.02f)]
	public float DyingTimeToKill { get; set; } = 10f;

	[UI("If target's HP percentage is lower than this, regard it as dying.", Filter = "TargetConfig", Section = 1)]
	[Range(0f, 0.1f, ConfigUnitType.Percent, 0.01f)]
	public float IsDyingConfig { get; set; } = 0.02f;

	[UI("/rotation Cycle behaviour", Filter = "TargetConfig")]
	public CycleType CycleType { get; set; }

	public int ActionSequencerIndex { get; set; }

	[UI("The modifier key to unlock the movement temporarily", Description = "RB is for gamepad player.", Parent = "PoslockCasting")]
	public ConsoleModifiers PoslockModifier { get; set; }

	[Range(0f, 5f, ConfigUnitType.None, 1f)]
	[UI("Random range of simulated presses per action", Parent = "KeyboardNoise")]
	public Vector2Int KeyboardNoisePresses { get; set; } = new Vector2Int(2, 3);

	[Range(0f, 10f, ConfigUnitType.None, 0.005f)]
	public int TargetingIndex { get; set; }

	[UI("Prevent specific Flat Damage/Death actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockflatdamagedeathimmuneBlu { get; private set; } = new ConditionBoolean(_blockflatdamagedeathimmuneBLU, "BlockflatdamagedeathimmuneBlu");

	[UI("Prevent specific Slow actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockslowimmuneBlu { get; private set; } = new ConditionBoolean(_blockslowimmuneBLU, "BlockslowimmuneBlu");

	[UI("Prevent specific Petrification actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockpetrificationimmuneBlu { get; private set; } = new ConditionBoolean(_blockpetrificationimmuneBLU, "BlockpetrificationimmuneBlu");

	[UI("Prevent specific Paralysis actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockparalysisimmuneBlu { get; private set; } = new ConditionBoolean(_blockparalysisimmuneBLU, "BlockparalysisimmuneBlu");

	[UI("Prevent specific Interrupt actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockinterruptimmuneBlu { get; private set; } = new ConditionBoolean(_blockinterruptimmuneBLU, "BlockinterruptimmuneBlu");

	[UI("Prevent specific Blind actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockblindimmuneBlu { get; private set; } = new ConditionBoolean(_blockblindimmuneBLU, "BlockblindimmuneBlu");

	[UI("Prevent specific Stun actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockstunimmuneBlu { get; private set; } = new ConditionBoolean(_blockstunimmuneBLU, "BlockstunimmuneBlu");

	[UI("Prevent specific Sleep actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlocksleepimmuneBlu { get; private set; } = new ConditionBoolean(_blocksleepimmuneBLU, "BlocksleepimmuneBlu");

	[UI("Prevent specific Bind actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockbindimmuneBlu { get; private set; } = new ConditionBoolean(_blockbindimmuneBLU, "BlockbindimmuneBlu");

	[UI("Prevent specific Heavy actions from being used against mobs that are immune to those effects.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockheavyimmuneBlu { get; private set; } = new ConditionBoolean(_blockheavyimmuneBLU, "BlockheavyimmuneBlu");

	[UI("Prevent specific aspected actions from being used against mobs that are immune to that aspect.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlockimmuneBlu { get; private set; } = new ConditionBoolean(_blockimmuneBLU, "BlockimmuneBlu");

	[UI("If a mob is weak to a specific aspect, only use actions of that aspect.", Filter = "DutySpecificTheMaskedCarnivale")]
	public ConditionBoolean BlocknonweakBlu { get; private set; } = new ConditionBoolean(_blocknonweakBLU, "BlocknonweakBlu");

	[UI("Still allow unaspected actions.", Filter = "DutySpecificTheMaskedCarnivale", Parent = "BlocknonweakBlu")]
	public ConditionBoolean AllowunaspectedBlu { get; private set; } = new ConditionBoolean(_allowunaspectedBLU, "AllowunaspectedBlu");

	[UI("O12S - Packet Filter logic.", Description = "Treat OmegaM/OmegaF as immune if you have their corresponding Packet Filter status (also applies to Normal).", Filter = "DutySpecificSavage")]
	public ConditionBoolean O12SOmegaMf { get; private set; } = new ConditionBoolean(_o12sOmegaMF, "O12SOmegaMf");

	[UI("M8S - Wolf Pack/Stone Pack logic.", Description = "Treat Wolf of Wind/Wolf of Stone as immune if you don't have the corresponding status for it.", Filter = "DutySpecificSavage")]
	public ConditionBoolean M8SWindStone { get; private set; } = new ConditionBoolean(_m8sWindStone, "M8SWindStone");

	[UI("M9S - Only use cleave logic.", Description = "This should clear up any targeting issues when a nail, the boss, and a flail are near each other at the same time.", Filter = "DutySpecificSavage")]
	public ConditionBoolean M9SCleaveOnly { get; private set; } = new ConditionBoolean(_m9sCleaveOnly, "M9SCleaveOnly");

	[UI("M9S - Cell Targeting logic.", Description = "Treat Cells as immune if you don't have the corresponding status for it.", Filter = "DutySpecificSavage")]
	public ConditionBoolean M9SCellTargeting { get; private set; } = new ConditionBoolean(_m9sCellTargeting, "M9SCellTargeting");

	[UI("M9S - Ads Targeting logic.", Description = "Prioritize Doornail or Flail based on role and distance to target.", Filter = "DutySpecificSavage")]
	public ConditionBoolean M9SAdsTargeting { get; private set; } = new ConditionBoolean(_m9sAdsTargeting, "M9SAdsTargeting");

	[UI("M10S - Firesnaking/Watersnaking targeting logic.", Description = "Priotize Red Hot if you have firesnaking buff, and Deep Blue if you have watersnaking buff (also applies to Normal).", Filter = "DutySpecificSavage")]
	public ConditionBoolean M10SBroTargeting { get; private set; } = new ConditionBoolean(_m10sBroTargeting, "M10SBroTargeting");

	[UI("Limitless Blue Extreme - Whaleback logic.", Description = "Treat Bismark Shell/Bismark Corona as immune if you don't have the Whaleback status", Filter = "DutySpecificExtreme")]
	public ConditionBoolean LimitlessBlueTargeting { get; private set; } = new ConditionBoolean(_limitlessBlueTargeting, "LimitlessBlueTargeting");

	[UI("Cinder Drift Extreme - Pall Targeting logic.", Description = "Treat Pall of Rage/Pall of Grief as immune if you don't have the corresponding status for it.", Filter = "DutySpecificExtreme")]
	public ConditionBoolean CinderDriftPallTargeting { get; private set; } = new ConditionBoolean(_cinderDriftPallTargeting, "CinderDriftPallTargeting");

	[UI("The Unmaking Extreme - Shadow logic.", Description = "Treat Shadow as immune if you don't have the corresponding status", Filter = "DutySpecificExtreme")]
	public ConditionBoolean TheUnmakingShadow { get; private set; } = new ConditionBoolean(_theUnmakingShadow, "TheUnmakingShadow");

	[UI("The Epic of Alexander (Ultimate) - Jagd Doll logic.", Description = "Treat Jagd Doll ads as immune when HP is less than 25%.", Filter = "DutySpecificUltimate")]
	public ConditionBoolean TeaJagdDoll { get; private set; } = new ConditionBoolean(_teaJagdDoll, "TeaJagdDoll");

	[UI("The Epic of Alexander (Ultimate) - True Heart logic.", Description = "Treat True Heart ad as immune.", Filter = "DutySpecificUltimate")]
	public ConditionBoolean TeaTrueHeart { get; private set; } = new ConditionBoolean(_teaTrueHeart, "TeaTrueHeart");

	[UI("The Omega Protocol (Ultimate) - Packet Filter logic.", Description = "Treat OmegaM/OmegaF as immune if you have their corresponding Packet Filter status.", Filter = "DutySpecificUltimate")]
	public ConditionBoolean TopOmegaMf { get; private set; } = new ConditionBoolean(_topOmegaMF, "TopOmegaMf");

	[UI("Futures Rewritten (Ultimate) - Crystal Of Darkness logic.", Description = "Treat Crystal Of Darkness ad as immune.", Filter = "DutySpecificUltimate")]
	public ConditionBoolean FruCrystalOfDarkness { get; private set; } = new ConditionBoolean(_fruCrystalOfDarkness, "FruCrystalOfDarkness");

	[UI("Dancing Mad (Ultimate) - Hero/Villain logic.", Description = "Treat bosses as immune if you don't have the corresponding status for it.", Filter = "DutySpecificUltimate")]
	public ConditionBoolean DmuBossImmune { get; private set; } = new ConditionBoolean(_dmuBossImmune, "DmuBossImmune");

	[UI("The Ghimlyt Dark - Colossus Rubricatus ad.", Description = "Treat Colossus Rubricatus as immune while its casting scripted action which leads to its death.", Filter = "DutySpecificDungeon")]
	public ConditionBoolean ColossusRubricatusImmune { get; private set; } = new ConditionBoolean(_colossusRubricatusImmune, "ColossusRubricatusImmune");

	[UI("Dohn Mheg - Liars Lyre mechancic.", Description = "Treat Liars Lyre as immune if you don't have the Unfooled status.", Filter = "DutySpecificDungeon")]
	public ConditionBoolean DohnMhegLyre { get; private set; } = new ConditionBoolean(_dohnMhegLyre, "DohnMhegLyre");

	[UI("The Meso Terminal - Thanatos logic.", Description = "Treat Jailers in second boss fight as immune if you don't have corresponding buff.", Filter = "DutySpecificDungeon")]
	public ConditionBoolean JailerImmune { get; private set; } = new ConditionBoolean(_jailerImmune, "JailerImmune");

	[UI("Forked Tower Blood - Dead Star logic.", Description = "Treat Triton/Nereid/Phobos as immune if you don't have the corresponding status for it.", Filter = "DutySpecificFieldOps")]
	public ConditionBoolean ForkedtowerDeadStar { get; private set; } = new ConditionBoolean(_forkedtowerDeadStar, "ForkedtowerDeadStar");

	[UI("Forked Tower Magic - First Boss Villian/Hero.", Description = "Treat the first boss of Forked Tower as immune if you don't have the corresponding status for it.", Filter = "DutySpecificFieldOps")]
	public ConditionBoolean ForkedtowerFirstBossVillianHero { get; private set; } = new ConditionBoolean(_forkedtowerFirstBossVillianHero, "ForkedtowerFirstBossVillianHero");

	[UI("North Horn CE - Tiny Mage targetting logic.", Description = "Treat Tiny Mage CE mobs as immune if you're more than 5 yalms away and they are not the farthest along their cast.", Filter = "DutySpecificFieldOps")]
	public ConditionBoolean NorthHornTinyMage { get; private set; } = new ConditionBoolean(_northHornTinyMage, "NorthHornTinyMage");

	[UI("Elemental Weakness Tracking.", Description = "Enable tracking of elemental weaknesses for debug. This enables you to track weaknesses to report to dev. See Debug > Occult Crescent Weaknesses.", Filter = "DutySpecificFieldOps")]
	public ConditionBoolean ElementalWeaknessTracking { get; private set; } = new ConditionBoolean(_elementalWeaknessTracking, "ElementalWeaknessTracking");

	[UI("Pilgrim's Traverse - Eminent Grief logic.", Description = "Treat Eminent Grief as immune if you don't have Light Vengeance buff, and treat Devoured Eater as immune if you don't have Dark Vengeance buff.", Filter = "DutySpecificDeepDungeon")]
	public ConditionBoolean Eminent { get; private set; } = new ConditionBoolean(_eminent, "Eminent");

	[UI("The Labyrinth of the Ancients - Thanatos logic.", Description = "Treat Thanatos as immune if you don't have Astral Realignment buff.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean ThanatosImmune { get; private set; } = new ConditionBoolean(_thanatosImmune, "ThanatosImmune");

	[UI("The Void Ark - Irminsul and Sawtooth logic.", Description = "Treat Irminsul and Sawtooth as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean IrminsulSawtoothImmune { get; private set; } = new ConditionBoolean(_irminsulSawtoothImmune, "IrminsulSawtoothImmune");

	[UI("The Puppets' Bunker - Superior Flight Unit logic.", Description = "Treat each Superior Flight Unit as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean SuperiorFlightUnitImmune { get; private set; } = new ConditionBoolean(_superiorFlightUnitImmune, "SuperiorFlightUnitImmune");

	[UI("The Tower at Paradigm's Breach - Hansel and Gretel logic.", Description = "Treat each Hansel/Gretel as immune if you are at an angle that would cause you to take rebound damage from the shield mechanic.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean HanselorGretelShieldedImmune { get; private set; } = new ConditionBoolean(_hanselorGretelShieldedImmune, "HanselorGretelShieldedImmune");

	[UI("Jeuno: The First Walk - The Ark Angels logic.", Description = "Treat each Ark Angel as immune if you don't have corresponding buff.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean JeunoBossImmune { get; private set; } = new ConditionBoolean(_jeunoBossImmune, "JeunoBossImmune");

	[UI("Windurst: The Third Walk - Alexander Resurrected logic.", Description = "Treat Alexander and/or Gordius Systems as immune if they have Perfect Defense.", Filter = "DutySpecificAlliance")]
	public ConditionBoolean AlexanderImmune { get; private set; } = new ConditionBoolean(_alexanderImmune, "AlexanderImmune");

	[UI("Cloud of Darkness - Ads phase logic.", Description = "Treat Cloud of Darkness/Stygian as immune if you don't have corresponding buff.", Filter = "DutySpecificChaoticAlliance")]
	public ConditionBoolean CodImmune { get; private set; } = new ConditionBoolean(_codImmune, "CodImmune");

	[UI("The Sil'dihn Subterrane - Drakefamily ads logic.", Description = "Custom logic to treat certain drakes as immune to kill them in a specific order for the purposes Variant path 12.", Filter = "DutySpecificVariantDungeon")]
	public ConditionBoolean DrakeImmune { get; private set; } = new ConditionBoolean(_drakeImmune, "DrakeImmune");

	[UI("Treasure Dungeons - Timed mob logic.", Description = "Priotizes limited time mobs in treasure dungeons to resolve extra loot mechanic.", Filter = "DutySpecificTreasureDungeon")]
	public ConditionBoolean Treasuredungeontimed { get; private set; } = new ConditionBoolean(_treasuredungeontimed, "Treasuredungeontimed");

	[UI("Treasure Dungeons - Numbered mob logic.", Description = "Sets mobs with number plates as top priority in order from lowest to highest to resolve extra loot mechanic.", Filter = "DutySpecificTreasureDungeon")]
	public ConditionBoolean Treasuredungeonnumbered { get; private set; } = new ConditionBoolean(_treasuredungeonnumbered, "Treasuredungeonnumbered");

	[UI("Ignore TTK for PvP purposes.", Filter = "DutySpecificPvP")]
	public ConditionBoolean IgnorePvPttk { get; private set; } = new ConditionBoolean(_ignorePvPTTK, "IgnorePvPttk");

	[UI("Prioritize A tier tomeliths in Shatter.", Filter = "DutySpecificPvP")]
	public ConditionBoolean PrioAtomelith { get; private set; } = new ConditionBoolean(_prioAtomelith, "PrioAtomelith");

	[UI("Prioritize B tier tomeliths in Shatter.", Filter = "DutySpecificPvP")]
	public ConditionBoolean PrioBtomelith { get; private set; } = new ConditionBoolean(_prioBtomelith, "PrioBtomelith");

	[UI("Auto turn off when dead in PvP.", Filter = "DutySpecificPvP")]
	public ConditionBoolean AutoOffWhenDeadPvP { get; private set; } = new ConditionBoolean(_autoOffWhenDeadPvP, "AutoOffWhenDeadPvP");

	[UI("Auto turn off when PvP match ends.", Filter = "DutySpecificPvP")]
	public ConditionBoolean AutoOffPvPMatchEnd { get; private set; } = new ConditionBoolean(_autoOffPvPMatchEnd, "AutoOffPvPMatchEnd");

	[UI("Auto turn on when PvP match starts.", Filter = "DutySpecificPvP")]
	public ConditionBoolean AutoOnPvPMatchStart { get; private set; } = new ConditionBoolean(_autoOnPvPMatchStart, "AutoOnPvPMatchStart");

	[UI("Set RSR to PvP specific state when enabled in PvP zone.", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpStateControl { get; private set; } = new ConditionBoolean(_pvpStateControl, "PvpStateControl");

	[UI("Don't use any actions while in Guard.", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpGuardControl { get; private set; } = new ConditionBoolean(_pvpGuardControl, "PvpGuardControl");

	[UI("Cancel cast in PvP if the target gains Guard and the action does not ignore Guard.", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpGuardCancel { get; private set; } = new ConditionBoolean(_pvpGuardCancel, "PvpGuardCancel");

	[UI("Use Purify to remove Stun debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifyStun { get; private set; } = new ConditionBoolean(_pvpPurifyStun, "PvpPurifyStun");

	[UI("Use Purify to remove Silence debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifySilence { get; private set; } = new ConditionBoolean(_pvpPurifySilence, "PvpPurifySilence");

	[UI("Use Purify to remove Deep Freeze debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifyDeepFreeze { get; private set; } = new ConditionBoolean(_pvpPurifyDeepFreeze, "PvpPurifyDeepFreeze");

	[UI("Use Purify to remove Miracle of Nature debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifyMiracleOfNature { get; private set; } = new ConditionBoolean(_pvpPurifyMiracleOfNature, "PvpPurifyMiracleOfNature");

	[UI("Use Purify to remove Heavy debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifyHeavy { get; private set; } = new ConditionBoolean(_pvpPurifyHeavy, "PvpPurifyHeavy");

	[UI("Use Purify to remove Bind debuff", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpPurifyBind { get; private set; } = new ConditionBoolean(_pvpPurifyBind, "PvpPurifyBind");

	[UI("Lock out GCD cycle if you are below 50% HP and have over 2000 MP for heals (Experimental).", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpGcdLockControl { get; private set; } = new ConditionBoolean(_pvpGCDLockControl, "PvpGcdLockControl");

	[UI("Allow Sprint when no target is set even if youre in range of hostiles (Experimental).", Filter = "DutySpecificPvP")]
	public ConditionBoolean PvpAllowSprintWithoutTarget { get; private set; } = new ConditionBoolean(_pvpAllowSprintWithoutTarget, "PvpAllowSprintWithoutTarget");

	[UI("Use BMR intergration to verify safety of movement actions/actions that cause movement for automatic usage. (Experimental)", Filter = "AutoActionUsage", Section = 5)]
	public ConditionBoolean BmrSafetyCheckAuto { get; private set; } = new ConditionBoolean(_bmrSafetyCheckAuto, "BmrSafetyCheckAuto");

	[UI("Use BMR intergration to verify safety of movement actions/actions that cause movement for intercepted usage. (Experimental)", Filter = "AutoActionUsage", Section = 5)]
	public ConditionBoolean BmrSafetyCheckIntercept { get; private set; } = new ConditionBoolean(_bmrSafetyCheckIntercept, "BmrSafetyCheckIntercept");

	[UI("Intercept player input and queue it for RSR to execute the action. (PvE only)", Filter = "AutoActionUsage", Section = 5)]
	public ConditionBoolean InterceptAction3 { get; private set; } = new ConditionBoolean(_interceptAction3, "InterceptAction3");

	[UI("Allow intercepting Spells.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptSpell3 { get; private set; } = new ConditionBoolean(_interceptSpell3, "InterceptSpell3");

	[UI("Allow intercepting Weaponskills.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptWeaponskill3 { get; private set; } = new ConditionBoolean(_interceptWeaponskill3, "InterceptWeaponskill3");

	[UI("Allow intercepting Abilities.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptAbility3 { get; private set; } = new ConditionBoolean(_interceptAbility3, "InterceptAbility3");

	[UI("Allow intercepting actions in macros.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptMacro { get; private set; } = new ConditionBoolean(_interceptMacro, "InterceptMacro");

	[UI("Allow intercepting actions that are currently on cooldown.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptCooldown { get; private set; } = new ConditionBoolean(_interceptCooldown, "InterceptCooldown");

	[UI("Pass original player input to action manager. (Enabling this will cause clipping).", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean InterceptPassing { get; private set; } = new ConditionBoolean(_interceptPassing, "InterceptPassing");

	[UI("Use BossModReborn's Cooldown Planner actions with the interception system (Experimental)", Description = "When enabled and BossModReborn is loaded, RSR will allow actions planned in BMR's Cooldown Planner to pass through the intercept system when their window is active.", Filter = "AutoActionUsage", Section = 5, Parent = "InterceptAction3")]
	public ConditionBoolean UseBmrPlan { get; private set; } = new ConditionBoolean(_useBMRPlan, "UseBmrPlan");

	[UI("Ignore status application against mobs that are status capped.", Filter = "AutoActionUsage", Section = 3)]
	public ConditionBoolean Statuscap2 { get; private set; } = new ConditionBoolean(_statuscap2, "Statuscap2");

	[UI("Don't attack new mobs by AoE.", Description = "Never use any AoE action when this may attack mobs that are not hostile targets.", Filter = "AutoActionUsage", Section = 3)]
	public ConditionBoolean NoNewHostiles { get; private set; } = new ConditionBoolean(_noNewHostiles, "NoNewHostiles");

	[UI("Disable automatically during area transitions.", Description = "Automatically turn off combat state when moving between different areas.", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffBetweenArea { get; private set; } = new ConditionBoolean(_autoOffBetweenArea, "AutoOffBetweenArea");

	[UI("Disable automatically during cutscenes.", Description = "Automatically turn off combat state during cutscenes.", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffCutScene { get; private set; } = new ConditionBoolean(_autoOffCutScene, "AutoOffCutScene");

	[UI("Auto turn off when switching jobs", Description = "Automatically turn off combat state when you change your job/class.", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffSwitchClass { get; private set; } = new ConditionBoolean(_autoOffSwitchClass, "AutoOffSwitchClass");

	[UI("Auto turn off when dead in PvE.", Description = "Automatically turn off combat state when your character dies.", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffWhenDead { get; private set; } = new ConditionBoolean(_autoOffWhenDead, "AutoOffWhenDead");

	[UI("Auto turn off when duty is completed.", Description = "Automatically turn off combat state when a duty (instance) ends.", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffWhenDutyCompleted { get; private set; } = new ConditionBoolean(_autoOffWhenDutyCompleted, "AutoOffWhenDutyCompleted");

	[UI("Enable changelog window popup on update", Description = "Show a popup window with the changelog when the plugin updates.", Filter = "UiInformation")]
	public ConditionBoolean ChangelogPopup { get; private set; } = new ConditionBoolean(_changelogPopup, "ChangelogPopup");

	[UI("Show plugin status in DTR bar.", Description = "Display the plugin's current status in the server information bar.", Filter = "UiInformation")]
	public ConditionBoolean ShowInfoOnDtr { get; private set; } = new ConditionBoolean(_showInfoOnDtr, "ShowInfoOnDtr");

	[UI("Display plugin status in toast popup", Description = "Show a toast notification with the combat state when changed.", Filter = "UiInformation")]
	public ConditionBoolean ShowInfoOnToast { get; private set; } = new ConditionBoolean(_showInfoOnToast, "ShowInfoOnToast");

	[UI("Lock movement when casting or performing certain actions.", Description = "Prevents your character from moving while casting or using specific actions.", Filter = "Extra")]
	public ConditionBoolean PoslockCasting { get; private set; } = new ConditionBoolean(_poslockCasting, "PoslockCasting");

	[UI("Lock actions when casting Passage Of Arms during AOE mitigations.", Filter = "Extra")]
	public ConditionBoolean PldlockCasting { get; private set; } = new ConditionBoolean(_pldlockCasting, "PldlockCasting");

	[UI("Lock actions when casting Collective Unconscious during AOE mitigations.", Filter = "Extra")]
	public ConditionBoolean AstlockCasting { get; private set; } = new ConditionBoolean(_astlockCasting, "AstlockCasting");

	[UI("Lock actions when casting Phantom Flurry.", Filter = "Extra")]
	public ConditionBoolean BlulockCasting { get; private set; } = new ConditionBoolean(_blulockCasting, "BlulockCasting");

	[UI("Automatically use Anti-Knockback role actions (Arms Length, Surecast)", Description = "Enable to automatically use anti-knockback abilities when needed based on anti-knockback action list in List menu.", Filter = "AutoActionUsage")]
	public ConditionBoolean UseKnockback { get; private set; } = new ConditionBoolean(_useKnockback, "UseKnockback");

	[UI("Automatically use HP Potions", Description = "Enable to allow the plugin to use HP potions automatically.", Filter = "AutoActionUsage")]
	public ConditionBoolean UseHpPotions { get; private set; } = new ConditionBoolean(_useHpPotions, "UseHpPotions");

	[UI("Automatically use MP Potions", Description = "Enable to allow the plugin to use MP potions automatically.", Filter = "AutoActionUsage")]
	public ConditionBoolean UseMpPotions { get; private set; } = new ConditionBoolean(_useMpPotions, "UseMpPotions");

	[UI("Automatically use Phoenix Down", Description = "Enable to allow the plugin to use Phoenix Down item. (Experimental feature)", Filter = "AutoActionUsage")]
	public ConditionBoolean UsePhoenixDown { get; private set; } = new ConditionBoolean(_usePhoenixDown, "UsePhoenixDown");

	[UI("Use Phoenix Down only if no Raiser alive in party", Parent = "UsePhoenixDown")]
	public ConditionBoolean UsePhoenixDownHealerLogic { get; private set; } = new ConditionBoolean(_usePhoenixDownHealerLogic, "UsePhoenixDownHealerLogic");

	[UI("Allow the use of AOEs against priority-marked targets.", Description = "Enable to allow AoE actions to hit targets with priority markers.", Parent = "ChooseAttackMark")]
	public ConditionBoolean CanAttackMarkAoe { get; private set; } = new ConditionBoolean(_canAttackMarkAOE, "CanAttackMarkAoe");

	[UI("Teaching mode", Filter = "UiInformation")]
	public ConditionBoolean TeachingMode { get; private set; } = new ConditionBoolean(_teachingMode, "TeachingMode");

	[UI("Auto-target in teaching mode while in combat", Description = "When teaching mode is active, automatically switch your target to match the rotation's suggested action target. Useful for tanks and healers where the optimal target may differ from your current selection.", Parent = "TeachingMode")]
	public ConditionBoolean TeachingModeAutoTarget { get; private set; } = new ConditionBoolean(_teachingModeAutoTarget, "TeachingModeAutoTarget");

	[UI("Show target hint in Next Action window", Description = "When teaching mode is active, display the rotation's suggested target name below the Next Action icon. Shown in orange if you don't have that target selected, green if you do.", Parent = "TeachingMode")]
	public ConditionBoolean TeachingModeShowTargetHint { get; private set; } = new ConditionBoolean(_teachingModeShowTargetHint, "TeachingModeShowTargetHint");

	[UI("Simulate the effect of pressing abilities", Filter = "UiInformation")]
	public ConditionBoolean KeyboardNoise { get; private set; } = new ConditionBoolean(_keyboardNoise, "KeyboardNoise");

	[UI("Activate auto mode when countdown starts", Filter = "BasicAutoSwitch", Section = 1)]
	public ConditionBoolean StartOnCountdown { get; private set; } = new ConditionBoolean(_startOnCountdown, "StartOnCountdown");

	[UI("Start manual mode instead of auto mode when countdown starts", Parent = "StartOnCountdown")]
	public ConditionBoolean CountdownStartsManualMode { get; private set; } = new ConditionBoolean(_countdownStartsManualMode, "CountdownStartsManualMode");

	[UI("Cancel auto mode if combat starts early during countdown", Filter = "BasicAutoSwitch", Section = 1)]
	public ConditionBoolean CancelStateOnCombatBeforeCountdown { get; private set; } = new ConditionBoolean(_cancelStateOnCombatBeforeCountdown, "CancelStateOnCombatBeforeCountdown");

	[UI("I understand that Auto On settings will turn RSRs autorotation on, automatically.", Filter = "BasicAutoSwitch", Section = 1)]
	public ConditionBoolean AutoOnYes { get; private set; } = new ConditionBoolean(_AutoOnYes, "AutoOnYes");

	[UI("Auto turn on manual mode when attacked.", Parent = "AutoOnYes")]
	public ConditionBoolean StartOnAttackedBySomeone2 { get; private set; } = new ConditionBoolean(_startOnAttackedBySomeone2, "StartOnAttackedBySomeone2");

	[UI("Auto turn on auto mode when party is in combat.", Parent = "AutoOnYes")]
	public ConditionBoolean StartOnPartyIsInCombat2 { get; private set; } = new ConditionBoolean(_startOnPartyIsInCombat2, "StartOnPartyIsInCombat2");

	[UI("Auto turn on auto mode when alliance is in combat.", Parent = "AutoOnYes")]
	public ConditionBoolean StartOnAllianceIsInCombat2 { get; private set; } = new ConditionBoolean(_startOnAllianceIsInCombat2, "StartOnAllianceIsInCombat2");

	[UI("Auto turn on auto mode when in combat in Bozja/Eureka/Occult Fate/CE", Parent = "AutoOnYes")]
	public ConditionBoolean StartOnFieldOpInCombat2 { get; private set; } = new ConditionBoolean(_startOnFieldOpInCombat2, "StartOnFieldOpInCombat2");

	[UI("Use healing abilities when playing a non-healer role.", Filter = "HealingActionCondition", Section = 1)]
	public ConditionBoolean UseHealWhenNotAHealer { get; private set; } = new ConditionBoolean(_useHealWhenNotAHealer, "UseHealWhenNotAHealer");

	[UI("Provoke anything not on the no provoke list.", Filter = "AutoActionUsage", Section = 3)]
	public ConditionBoolean ProvokeAnything { get; private set; } = new ConditionBoolean(_provokeAnything, "ProvokeAnything");

	[UI("Stop casting if the target dies.", Filter = "Extra")]
	public ConditionBoolean UseStopCasting { get; private set; } = new ConditionBoolean(_useStopCasting, "UseStopCasting");

	[UI("Cleanse all dispellable debuffs regardless of healing.", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Dispel, PvPFilter = JobFilterType.NoJob)]
	public ConditionBoolean DispelAll { get; private set; } = new ConditionBoolean(_dispelAll, "DispelAll");

	[UI("Debug Mode", Filter = "Debug")]
	public ConditionBoolean InDebug { get; private set; } = new ConditionBoolean(_inDebug, "InDebug");

	[UI("Enable Action Tracer (ONLY toggle this at dev request)", Filter = "Debug")]
	public ConditionBoolean EnableActionTracer { get; private set; } = new ConditionBoolean(_enableActionTracer, "EnableActionTracer");

	[UI("Mirror tracer output to Dalamud plugin log", Parent = "EnableActionTracer")]
	public ConditionBoolean TraceMirrorToPluginLog { get; private set; } = new ConditionBoolean(_traceMirrorToPluginLog, "TraceMirrorToPluginLog");

	[UI("Make /rotation Manual a toggle command.", Filter = "BasicParams")]
	public ConditionBoolean ToggleManual { get; private set; } = new ConditionBoolean(_toggleManual, "ToggleManual");

	[UI("Make /rotation Auto a toggle command. (Normal behavior cycles between targeting settings)", Filter = "BasicParams")]
	public ConditionBoolean ToggleAuto { get; private set; } = new ConditionBoolean(_toggleAuto, "ToggleAuto");

	[UI("Only show these windows if there are enemies or in duty", Filter = "UiWindows")]
	public ConditionBoolean OnlyShowWithHostileOrInDuty { get; private set; } = new ConditionBoolean(_onlyShowWithHostileOrInDuty, "OnlyShowWithHostileOrInDuty");

	[UI("Show Control Window", Filter = "UiWindows")]
	public ConditionBoolean ShowControlWindow { get; private set; } = new ConditionBoolean(_showControlWindow, "ShowControlWindow");

	[UI("Lock Control Window", Filter = "UiWindows")]
	public ConditionBoolean IsControlWindowLock { get; private set; } = new ConditionBoolean(_isControlWindowLock, "IsControlWindowLock");

	[UI("Show Next Action Window", Filter = "UiWindows")]
	public ConditionBoolean ShowNextActionWindow { get; private set; } = new ConditionBoolean(_showNextActionWindow, "ShowNextActionWindow");

	[UI("Show Intercepted Action Window", Filter = "UiWindows")]
	public ConditionBoolean ShowInterceptedActionWindow { get; private set; } = new ConditionBoolean(_showInterceptedActionWindow, "ShowInterceptedActionWindow");

	[UI("No Inputs", Parent = "ShowNextActionWindow")]
	public ConditionBoolean IsInfoWindowNoInputs { get; private set; } = new ConditionBoolean(_isInfoWindowNoInputs, "IsInfoWindowNoInputs");

	[UI("No Move", Parent = "ShowNextActionWindow")]
	public ConditionBoolean IsInfoWindowNoMove { get; private set; } = new ConditionBoolean(_isInfoWindowNoMove, "IsInfoWindowNoMove");

	[UI("Show Items' Cooldown", Parent = "ShowCooldownWindow")]
	public ConditionBoolean ShowItemsCooldown { get; private set; } = new ConditionBoolean(_showItemsCooldown, "ShowItemsCooldown");

	[UI("Show GCD Cooldown", Parent = "ShowCooldownWindow")]
	public ConditionBoolean ShowGcdCooldown { get; private set; } = new ConditionBoolean(_showGCDCooldown, "ShowGcdCooldown");

	[UI("Show Original Cooldown", Filter = "UiInformation")]
	public ConditionBoolean UseOriginalCooldown { get; private set; } = new ConditionBoolean(_useOriginalCooldown, "UseOriginalCooldown");

	[UI("Always Show Cooldowns", Filter = "UiInformation")]
	public ConditionBoolean ShowCooldownsAlways { get; private set; } = new ConditionBoolean(_showCooldownsAlways, "ShowCooldownsAlways");

	[UI("Show tooltips", Filter = "UiInformation")]
	public ConditionBoolean ShowTooltips { get; private set; } = new ConditionBoolean(_showTooltips, "ShowTooltips");

	[UI("Show Action Context Menu Enable/Disable toggle", Filter = "UiWindows")]
	public ConditionBoolean ShowContext { get; private set; } = new ConditionBoolean(_showContext, "ShowContext");

	[UI("Show random usage hints at top of configuration window", Description = "Displays rotating tips in the main panel; updates every 7 seconds.", Filter = "UiInformation")]
	public ConditionBoolean ShowHints { get; private set; } = new ConditionBoolean(_showHints, "ShowHints");

	[UI("Color disabled actions on hotbars", Description = "When enabled, actions you have disabled in RSR will be tinted on in-game hotbars.", Filter = "UiInformation")]
	public ConditionBoolean ReddenDisabledHotbarActions { get; private set; } = new ConditionBoolean(_reddenDisabledHotbarActions, "ReddenDisabledHotbarActions");

	[UI("Display do action feedback on toast", Filter = "UiInformation")]
	public ConditionBoolean ShowToastsAboutDoAction { get; private set; } = new ConditionBoolean(_showToastsAboutDoAction, "ShowToastsAboutDoAction");

	[UI("Allow rotations that use this config to use abilities defined in the rotation as burst", Filter = "AutoActionUsage", Section = 4)]
	public ConditionBoolean AutoBurst { get; private set; } = new ConditionBoolean(_autoBurst, "AutoBurst");

	[UI("Disable hostile actions if something is casting an action on the Gaze/Stop list (EXPERIMENTAL)", Filter = "AutoActionUsage", Section = 4)]
	public ConditionBoolean CastingStop { get; private set; } = new ConditionBoolean(_castingStop, "CastingStop");

	[UI("Disable for the entire duration (Enabling this will prevent your actions for the entire cast.)", Filter = "AutoActionUsage", Section = 4, Parent = "CastingStop")]
	public ConditionBoolean CastingStopCalculate { get; private set; } = new ConditionBoolean(_castingStopCalculate, "CastingStopCalculate");

	[UI("Automatic Healing Thresholds", Filter = "HealingActionCondition", Section = 1, Order = 1)]
	public ConditionBoolean AutoHeal { get; private set; } = new ConditionBoolean(_autoHeal, "AutoHeal");

	[UI("Stop single target GCD healing after reaching threshold. (EXTREMELY Experimental)", Filter = "HealingActionCondition", Section = 1, Order = 2, Description = "If you have another healer on the team, their healing might put the target player(s) above the healing threshold and you'll waste MP. This interrupts the cast if it happens.")]
	public ConditionBoolean StopHealingAfterThresholdExperimental2 { get; private set; } = new ConditionBoolean(_stopHealingAfterThresholdExperimental2, "StopHealingAfterThresholdExperimental2");

	[UI("Auto-use oGCD abilities", Filter = "AutoActionUsage")]
	public ConditionBoolean UseAbility { get; private set; } = new ConditionBoolean(_useAbility, "UseAbility");

	[UI("Use defensive actions", Filter = "AutoActionUsage", Description = "It is recommended to check this option if you are playing Raids or you can plan the heal and defense ability usage by yourself.")]
	public ConditionBoolean UseDefenseAbility { get; private set; } = new ConditionBoolean(_useDefenseAbility, "UseDefenseAbility");

	[UI("Automatically use Single Target defensive actions", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	public ConditionBoolean UseStDefense { get; private set; } = new ConditionBoolean(_useSTDefense, "UseStDefense");

	[UI("Automatically use AOE defensive actions", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	public ConditionBoolean UseAoeDefense { get; private set; } = new ConditionBoolean(_useAOEDefense, "UseAoeDefense");

	[UI("Use BossModReborn timeline for proactive mitigation", Description = "When enabled and BossModReborn is loaded, RSR will use its timeline data to trigger defensive abilities before raidwides and tankbusters hit.", Filter = "AutoActionUsage", Parent = "UseDefenseAbility")]
	public ConditionBoolean UseBmrTimeline { get; private set; } = new ConditionBoolean(_useBMRTimeline, "UseBmrTimeline");

	[UI("Automatically activate tank stance", Parent = "UseAbility", PvEFilter = JobFilterType.Tank)]
	public ConditionBoolean AutoTankStance { get; private set; } = new ConditionBoolean(_autoTankStance, "AutoTankStance");

	[UI("Auto provoke when there is another tank in party", Description = "Automatically use provoke when an enemy is attacking a non-tank member of the party while there is more than one tank in party.", Parent = "UseAbility", PvEFilter = JobFilterType.Tank)]
	public ConditionBoolean AutoProvokeForTank { get; private set; } = new ConditionBoolean(_autoProvokeForTank, "AutoProvokeForTank");

	[UI("Auto True North (Melee DPS)", Parent = "UseAbility", PvEFilter = JobFilterType.Melee)]
	public ConditionBoolean AutoUseTrueNorth { get; private set; } = new ConditionBoolean(_autoUseTrueNorth, "AutoUseTrueNorth");

	[UI("Use movement speed increase abilities when out of combat and in duty.", Parent = "UseAbility")]
	public ConditionBoolean AutoSpeedOutOfCombat { get; private set; } = new ConditionBoolean(_autoSpeedOutOfCombat, "AutoSpeedOutOfCombat");

	[UI("Use movement speed increase abilities when out of combat and out of duty.", Parent = "UseAbility")]
	public ConditionBoolean AutoSpeedOutOfCombatNoDuty { get; private set; } = new ConditionBoolean(_autoSpeedOutOfCombatNoDuty, "AutoSpeedOutOfCombatNoDuty");

	[UI("Use Sprint when a party tank is sprinting (non-tanks only).", Parent = "UseAbility")]
	public ConditionBoolean AutoSprintWithTank { get; private set; } = new ConditionBoolean(_autoSprintWithTank, "AutoSprintWithTank");

	[UI("Use beneficial ground-targeted actions", Description = "1.    Self-Target Fallback:\r\nIf range is zero, always targets the player and returns all affectable targets at the player's position.\r\n2.    Preferred Positions (OnLocations):\r\n•    Tries to get predefined beneficial positions for the current territory.\r\n•    If none are found and the content is a trial or raid, uses fallback points (e.g., 0,0 or 100,100 point as those are the center of arenas most of the time).\r\n•    Picks the closest point to the player, applies a small random offset, and checks if it’s within effect range.\r\n•    If so, returns that as the target area.\r\n3.    Boss Positional Fallback:\r\n•    If the current target is a boss with positional requirements and within range, uses the boss’s position (or a point within range) as the target area.\r\n4.    Party Member Fallback:\r\n•    Gathers party members within range + effect range.\r\n•    Attempts to find a party member who is being attacked (tank or focus target).\r\n•    If found, calculates whether to stay at the player’s position or move closer to the tank, based on distances and effect range.\r\n•    If not found or not needed, defaults to the player’s position.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean UseGroundBeneficialAbility { get; private set; } = new ConditionBoolean(_useGroundBeneficialAbility, "UseGroundBeneficialAbility");

	[UI("Show Cooldown Window", Filter = "UiWindows")]
	public ConditionBoolean ShowCooldownWindow { get; private set; } = new ConditionBoolean(_showCooldownWindow, "ShowCooldownWindow");

	[UI("Show Action Timeline Window", Filter = "UiWindows")]
	public ConditionBoolean ShowActionTimelineWindow { get; private set; } = new ConditionBoolean(_showActionTimelineWindow, "ShowActionTimelineWindow");

	[UI("Only show timeline in combat", Parent = "ShowActionTimelineWindow")]
	public ConditionBoolean ActionTimelineOnlyInCombat { get; private set; } = new ConditionBoolean(_actionTimelineOnlyInCombat, "ActionTimelineOnlyInCombat");

	[UI("Only show timeline when RSR is active", Parent = "ShowActionTimelineWindow")]
	public ConditionBoolean ActionTimelineOnlyWhenActive { get; private set; } = new ConditionBoolean(_actionTimelineOnlyWhenActive, "ActionTimelineOnlyWhenActive");

	[UI("Show oGCD actions in timeline", Parent = "ShowActionTimelineWindow")]
	public ConditionBoolean ActionTimelineShowOgcd { get; private set; } = new ConditionBoolean(_actionTimelineShowOGCD, "ActionTimelineShowOgcd");

	[UI("Show auto-attacks in timeline", Parent = "ShowActionTimelineWindow")]
	public ConditionBoolean ActionTimelineShowAutoAttack { get; private set; } = new ConditionBoolean(_actionTimelineShowAutoAttack, "ActionTimelineShowAutoAttack");

	[UI("Save timeline to JSON file after combat", Parent = "ShowActionTimelineWindow")]
	public ConditionBoolean ActionTimelineSaveToFile { get; private set; } = new ConditionBoolean(_actionTimelineSaveToFile, "ActionTimelineSaveToFile");

	[UI("Record AOE actions", Filter = "List")]
	public ConditionBoolean RecordCastingArea { get; private set; } = new ConditionBoolean(_recordCastingArea, "RecordCastingArea");

	[UI("Auto turn off RSR when combat is over for more than:", Filter = "BasicAutoSwitch")]
	public ConditionBoolean AutoOffAfterCombat { get; private set; } = new ConditionBoolean(_autoOffAfterCombat, "AutoOffAfterCombat");

	[UI("Enable RSR click counter in main menu", Filter = "Extra")]
	public ConditionBoolean EnableClickingCount { get; private set; } = new ConditionBoolean(_enableClickingCount, "EnableClickingCount");

	[UI("Hide all warnings", Filter = "UiInformation")]
	public ConditionBoolean HideWarning { get; private set; } = new ConditionBoolean(_hideWarning, "HideWarning");

	[UI("Only heal self when not a Healer", Filter = "HealingActionCondition", Section = 1)]
	public ConditionBoolean OnlyHealSelfWhenNoHealer { get; private set; } = new ConditionBoolean(_onlyHealSelfWhenNoHealer, "OnlyHealSelfWhenNoHealer");

	[UI("Only use healing abilities as a non-healer if there are no living healers in the party.", Description = "When enabled, non-healer jobs (such as DPS or tanks) will only use healing abilities if there are no healers in the party, or if all healers are incapacitated (at 0 HP). \r\nIf at least one healer is alive, non-healers will not use healing abilities.", Filter = "HealingActionCondition", Section = 1)]
	public ConditionBoolean OnlyHealAsNonHealIfNoHealers { get; private set; } = new ConditionBoolean(_onlyHealAsNonHealIfNoHealers, "OnlyHealAsNonHealIfNoHealers");

	[UI("Show toggled setting and new value in chat.", Filter = "UiInformation")]
	public ConditionBoolean ShowToggledSettingInChat { get; private set; } = new ConditionBoolean(_ShowToggledSettingInChat, "ShowToggledSettingInChat");

	[UI("Record knockback actions", Filter = "List2")]
	public ConditionBoolean RecordKnockbackies { get; private set; } = new ConditionBoolean(_recordKnockbackies, "RecordKnockbackies");

	[UI("Set Blue Mage Actions Automatically", Description = "When using a Blue Mage Rotation, RSR can automatically set your spell book to the spells required by that rotation.", Filter = "Extra")]
	public ConditionBoolean SetBluActions2 { get; private set; } = new ConditionBoolean(_setBluActions2, "SetBluActions2");

	[UI("Heal party members when not in combat.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean HealOutOfCombat { get; private set; } = new ConditionBoolean(_healOutOfCombat, "HealOutOfCombat");

	[UI("Heal solo instance NPCs (Only enable as needed)", Description = "Experimental.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean FriendlyBattleNpcHeal { get; private set; } = new ConditionBoolean(_friendlyBattleNPCHeal, "FriendlyBattleNpcHeal");

	[UI("Heal and raise Party NPCs.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean FriendlyPartyNpcHealRaise3 { get; private set; } = new ConditionBoolean(_friendlyPartyNPCHealRaise3, "FriendlyPartyNpcHealRaise3");

	[UI("Treat your chocobo as a party member", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean ChocoboPartyMember { get; private set; } = new ConditionBoolean(_chocoboPartyMember, "ChocoboPartyMember");

	[UI("Treat focus targeted player as party member in alliance raids", Description = "Experimental, includes Chaotic.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean FocusTargetIsParty { get; private set; } = new ConditionBoolean(_focusTargetIsParty, "FocusTargetIsParty");

	[UI("Heal party members with GCD if there is nothing to do in combat.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean HealWhenNothingTodo { get; private set; } = new ConditionBoolean(_healWhenNothingTodo, "HealWhenNothingTodo");

	[UI("Prioritize Low HP tank for tankbusters.", Filter = "HealingActionCondition", Section = 3)]
	public ConditionBoolean Priolowtank { get; private set; } = new ConditionBoolean(_priolowtank, "Priolowtank");

	[UI("Remove extra lag-induced animation lock delay from instant casts (read tooltip!)", Description = "Do NOT use with XivAlexander, BMR tweaks enabled, or NoClippy - this should automatically disable itself if they are detected, but double check first!", Filter = "Extra")]
	public ConditionBoolean RemoveAnimationLockDelay { get; private set; } = new ConditionBoolean(_removeAnimationLockDelay, "RemoveAnimationLockDelay");

	[UI("Remove extra framerate-induced cooldown delay", Description = "Dynamically adjusts cooldown and animation locks to ensure queued actions resolve immediately regardless of framerate limitations", Filter = "Extra")]
	public ConditionBoolean RemoveCooldownDelay { get; private set; } = new ConditionBoolean(_removeCooldownDelay, "RemoveCooldownDelay");

	[UI("Enable cactbot timeline integration (Extremely experimental)", Description = "Connects to OverlayPlugin's WebSocket server and reacts to cactbot broadcast messages (raidwide, tankbuster, knockback, downtime/untargetable).", Filter = "Extra")]
	public ConditionBoolean EnableCactbotTimeline { get; private set; } = new ConditionBoolean(_enableCactbotTimeline, "EnableCactbotTimeline");

	[UI("Show cactbot event toasts (debug)", Description = "Show a toast when a cactbot broadcast is received and mapped to a RotationSolver special.", Filter = "Extra")]
	public ConditionBoolean ShowCactbotToasts { get; private set; } = new ConditionBoolean(_showCactbotToasts, "ShowCactbotToasts");

	[UI("Use movement actions towards the object/mob in the center of the screen", Description = "If enabled, movement actions target the object or mob at the center of your screen. If disabled, they target the object or mob your character is facing.", Filter = "TargetConfig", Section = 2)]
	public ConditionBoolean MoveTowardsScreenCenter { get; private set; } = new ConditionBoolean(_moveTowardsScreenCenter, "MoveTowardsScreenCenter");

	[UI("Prioritize mob/object targets with attack markers", Description = "Targets with attack markers will be prioritized for actions.", Filter = "TargetConfig")]
	public ConditionBoolean ChooseAttackMark { get; private set; } = new ConditionBoolean(_chooseAttackMark, "ChooseAttackMark");

	[UI("Prioritize enemy parts", Description = "Enemy parts, such as Titan's Heart, will be prioritized as targets.", Filter = "TargetConfig")]
	public ConditionBoolean PrioEnemyParts { get; private set; } = new ConditionBoolean(_prioEnemyParts, "PrioEnemyParts");

	[UI("Never attack targets with stop markers.", Description = "Targets with stop markers will not be attacked.", Filter = "TargetConfig")]
	public ConditionBoolean FilterStopMark2 { get; private set; } = new ConditionBoolean(_filterStopMark2, "FilterStopMark2");

	[UI("Treat 1hp targets as invincible.", Description = "Targets with only 1 HP will be treated as invincible and ignored; for rare cases where target is invincible but is not given a status for it.", Filter = "TargetConfig")]
	public ConditionBoolean FilterOneHpInvincible { get; private set; } = new ConditionBoolean(_filterOneHPInvincible, "FilterOneHpInvincible");

	[UI("Ignore Non-Fate targets while in a Fate and Fate targets if not in Fate.", Description = "When in a Fate, only Fate targets are considered. When not in a Fate, Fate targets are ignored.", Filter = "TargetConfig")]
	public ConditionBoolean IgnoreNonFateInFate { get; private set; } = new ConditionBoolean(_ignoreNonFateInFate, "IgnoreNonFateInFate");

	[UI("Move to the furthest position for targeting area movement actions.", Filter = "TargetConfig", Section = 2)]
	public ConditionBoolean MoveAreaActionFarthest { get; private set; } = new ConditionBoolean(_moveAreaActionFarthest, "MoveAreaActionFarthest");

	[UI("Hard Target for all actions", Description = "If this is disabled, RSR will only use the game's built-in soft-targeting for allies for heals, shields, etc.", Filter = "TargetConfig", Section = 3)]
	public ConditionBoolean SwitchTargetFriendly2 { get; private set; } = new ConditionBoolean(_switchTargetFriendly2, "SwitchTargetFriendly2");

	[UI("Set target to closest targetable enemy if no valid action target nearby and target not set while in combat (This works in Manual mode as well)", Filter = "TargetConfig", Section = 3)]
	public ConditionBoolean TargetFreely { get; private set; } = new ConditionBoolean(_targetFreely, "TargetFreely");

	[UI("Only attack targets in view.", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean OnlyAttackInView { get; private set; } = new ConditionBoolean(_onlyAttackInView, "OnlyAttackInView");

	[UI("Only attack targets in vision cone", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean OnlyAttackInVisionCone { get; private set; } = new ConditionBoolean(_onlyAttackInVisionCone, "OnlyAttackInVisionCone");

	[UI("Target Hunt/Relic/Leve priority. (Relic behavior bugged)", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean TargetHuntingRelicLevePriority { get; private set; } = new ConditionBoolean(_targetHuntingRelicLevePriority, "TargetHuntingRelicLevePriority");

	[UI("Target quest priority (Overrides engage setting).", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean TargetQuestPriority { get; private set; } = new ConditionBoolean(_targetQuestPriority, "TargetQuestPriority");

	[UI("Block targeting quest mobs belonging to other players.", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean TargetQuestThings3 { get; private set; } = new ConditionBoolean(targetQuestThings3, "TargetQuestThings3");

	[UI("Ignore all other FATE target when Forlorn available.", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean ForlornPriority { get; private set; } = new ConditionBoolean(forlornPriority, "ForlornPriority");

	[UI("Ignore target dummies", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean DisableTargetDummys { get; private set; } = new ConditionBoolean(_disableTargetDummys, "DisableTargetDummys");

	[UI("Target Fate priority", Filter = "TargetConfig", Section = 1)]
	public ConditionBoolean TargetFatePriority { get; private set; } = new ConditionBoolean(_targetFatePriority, "TargetFatePriority");

	[UI("Delay autotarget.", Filter = "TargetConfig")]
	public ConditionBoolean TargetDelayEnable { get; private set; } = new ConditionBoolean(_targetDelayEnable, "TargetDelayEnable");

	[UI("Treat target dummy as a boss.", Filter = "TargetConfig", Section = 3)]
	public ConditionBoolean DummyBoss { get; private set; } = new ConditionBoolean(_dummyBoss, "DummyBoss");

	[UI("Prioritize Low HP targets instead of High HP targets when using Small Target and multiple Small targets present.", Filter = "TargetConfig")]
	public ConditionBoolean SmallHp { get; private set; } = new ConditionBoolean(_smallHP, "SmallHp");

	[UI("Prioritize Low HP targets instead of High HP targets when using Big Target and multiple Big targets present.", Filter = "TargetConfig")]
	public ConditionBoolean BigHp { get; private set; } = new ConditionBoolean(_bigHP, "BigHp");

	[JsonIgnore]
	[JobChoiceConfig]
	public ConcurrentDictionary<string, string> RotationConfigurations
	{
		get
		{
			if (!_rotationConfigurationsDict.TryGetValue(DataCenter.Job, out var value))
			{
				Dictionary<string, ConcurrentDictionary<string, string>> dictionary = (_rotationConfigurationsDict[DataCenter.Job] = new Dictionary<string, ConcurrentDictionary<string, string>>());
				value = dictionary;
			}
			if (!value.TryGetValue(RotationChoice, out var value2))
			{
				return value[RotationChoice] = _rotationConfigurations;
			}
			return value2;
		}
		set
		{
			_rotationConfigurationsDict[DataCenter.Job][RotationChoice] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Ignore Invincibility for PvP purposes.", Filter = "DutySpecificPvP")]
	public bool IgnorePvPInvincibility
	{
		get
		{
			if (_ignorePvPInvincibilityDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _ignorePvPInvincibilityDict[DataCenter.Job] = _ignorePvPInvincibility;
		}
		set
		{
			_ignorePvPInvincibilityDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Only used automatically if coded into the rotation", Description = "This setting is only used if the rotation specifically supports automatic tincture usage.", Filter = "AutoActionUsage", PvPFilter = JobFilterType.NoJob)]
	public TinctureUseType TinctureType
	{
		get
		{
			if (_TinctureTypeDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _TinctureTypeDict[DataCenter.Job] = _TinctureType;
		}
		set
		{
			_TinctureTypeDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Use interrupt abilities if possible.", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Interrupt, PvPFilter = JobFilterType.NoJob)]
	public bool InterruptibleMoreCheck
	{
		get
		{
			if (_interruptibleMoreCheckDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _interruptibleMoreCheckDict[DataCenter.Job] = _interruptibleMoreCheck;
		}
		set
		{
			_interruptibleMoreCheckDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	[UI("HP%% needed to use single/self targetted mitigation on Tanks", Parent = "UseDefenseAbility", PvEFilter = JobFilterType.Tank)]
	public float HealthForAutoDefense
	{
		get
		{
			if (_healthForAutoDefenseDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthForAutoDefenseDict[DataCenter.Job] = _healthForAutoDefense;
		}
		set
		{
			_healthForAutoDefenseDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Use beneficial ground-targeted actions when moving.", Parent = "UseGroundBeneficialAbility")]
	public bool UseGroundBeneficialAbilityWhenMoving
	{
		get
		{
			if (_useGroundBeneficialAbilityWhenMovingDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _useGroundBeneficialAbilityWhenMovingDict[DataCenter.Job] = _useGroundBeneficialAbilityWhenMoving;
		}
		set
		{
			_useGroundBeneficialAbilityWhenMovingDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Use beneficial ground-targeted actions only on self, skipping other logic.", Parent = "UseGroundBeneficialAbility")]
	public bool UseGroundBeneficialAbilityOnlySelf
	{
		get
		{
			if (_useGroundBeneficialAbilityOnlySelfDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _useGroundBeneficialAbilityOnlySelfDict[DataCenter.Job] = _useGroundBeneficialAbilityOnlySelf;
		}
		set
		{
			_useGroundBeneficialAbilityOnlySelfDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Use beneficial ground-targeted actions on party Tank if present, skipping other logic.", Parent = "UseGroundBeneficialAbility")]
	public bool UseTargetTankForGroundHeal
	{
		get
		{
			if (_useTargetTankForGroundHealDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _useTargetTankForGroundHealDict[DataCenter.Job] = _useTargetTankForGroundHeal;
		}
		set
		{
			_useTargetTankForGroundHealDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Prioritize raising dead players over Healing/Defense.", Filter = "HealingActionCondition", Section = 2)]
	public bool RaisePlayerFirst
	{
		get
		{
			if (_raisePlayerFirstDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _raisePlayerFirstDict[DataCenter.Job] = _raisePlayerFirst;
		}
		set
		{
			_raisePlayerFirstDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Raise player by using Swiftcast/Dualcast if available", Description = "If this is disabled, you will never use Swiftcast/Dualcast to raise players.", Filter = "HealingActionCondition", Section = 2)]
	public bool RaisePlayerBySwift
	{
		get
		{
			if (_raisePlayerBySwiftDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _raisePlayerBySwiftDict[DataCenter.Job] = _raisePlayerBySwift;
		}
		set
		{
			_raisePlayerBySwiftDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Hard cast Raise logic", Filter = "HealingActionCondition", Section = 2)]
	public HardCastRaiseType HardCastRaiseType
	{
		get
		{
			if (_HardCastRaiseTypeDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _HardCastRaiseTypeDict[DataCenter.Job] = _HardCastRaiseType;
		}
		set
		{
			_HardCastRaiseTypeDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Raise styles", Filter = "HealingActionCondition", Section = 2)]
	public RaiseType RaiseType
	{
		get
		{
			if (_RaiseTypeDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _RaiseTypeDict[DataCenter.Job] = _RaiseType;
		}
		set
		{
			_RaiseTypeDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Raise players that have the Brink of Death debuff", Filter = "HealingActionCondition", Section = 2)]
	public bool RaiseBrinkOfDeath
	{
		get
		{
			if (_raiseBrinkOfDeathDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _raiseBrinkOfDeathDict[DataCenter.Job] = _raiseBrinkOfDeath;
		}
		set
		{
			_raiseBrinkOfDeathDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Raise non-Healers from bottom of party list to the top (Light Party 2 Healer Behavior)", Filter = "HealingActionCondition", Section = 2)]
	public bool H2
	{
		get
		{
			if (_h2Dict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _h2Dict[DataCenter.Job] = _h2;
		}
		set
		{
			_h2Dict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Raise Red Mage and Summoners first if no Tanks or Healers are dead", Filter = "HealingActionCondition", Section = 2)]
	public bool OffRaiserRaise
	{
		get
		{
			if (_offRaiserRaiseDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _offRaiserRaiseDict[DataCenter.Job] = _offRaiserRaise;
		}
		set
		{
			_offRaiserRaiseDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0.05f, 0.4f, ConfigUnitType.Percent, 0.005f)]
	[UI("Action Ahead (Percent of your GCD time remaining on a GCD cycle before RSR will try to queue the next GCD)", Filter = "BasicTimer", Description = "This setting controls how many oGCDs RSR will try to fit in a single GCD window\nLower numbers mean more oGCDs, but potentially more GCD clipping")]
	public float Action6Head
	{
		get
		{
			if (_action6headDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _action6headDict[DataCenter.Job] = _action6head;
		}
		set
		{
			_action6headDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("Engage settings", Filter = "TargetConfig", PvPFilter = JobFilterType.NoJob)]
	public TargetHostileType HostileType
	{
		get
		{
			if (_hostileTypeDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _hostileTypeDict[DataCenter.Job] = _hostileType;
		}
		set
		{
			_hostileTypeDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[UI("MP threshold under which to use Lucid Dreaming", Filter = "HealingActionCondition")]
	[Range(0f, 10000f, ConfigUnitType.None, 0.005f)]
	public int LucidDreamingMpThreshold
	{
		get
		{
			if (_lucidDreamingMpThresholdDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _lucidDreamingMpThresholdDict[DataCenter.Job] = _lucidDreamingMpThreshold;
		}
		set
		{
			_lucidDreamingMpThresholdDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthAreaAbilityHot
	{
		get
		{
			if (_healthAreaAbilityHotDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthAreaAbilityHotDict[DataCenter.Job] = _healthAreaAbilityHot;
		}
		set
		{
			_healthAreaAbilityHotDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthAreaSpellHot
	{
		get
		{
			if (_healthAreaSpellHotDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthAreaSpellHotDict[DataCenter.Job] = _healthAreaSpellHot;
		}
		set
		{
			_healthAreaSpellHotDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthAreaAbility
	{
		get
		{
			if (_healthAreaAbilityDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthAreaAbilityDict[DataCenter.Job] = _healthAreaAbility;
		}
		set
		{
			_healthAreaAbilityDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthAreaSpell
	{
		get
		{
			if (_healthAreaSpellDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthAreaSpellDict[DataCenter.Job] = _healthAreaSpell;
		}
		set
		{
			_healthAreaSpellDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthSingleAbilityHot
	{
		get
		{
			if (_healthSingleAbilityHotDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthSingleAbilityHotDict[DataCenter.Job] = _healthSingleAbilityHot;
		}
		set
		{
			_healthSingleAbilityHotDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthSingleSpellHot
	{
		get
		{
			if (_healthSingleSpellHotDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthSingleSpellHotDict[DataCenter.Job] = _healthSingleSpellHot;
		}
		set
		{
			_healthSingleSpellHotDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthSingleAbility
	{
		get
		{
			if (_healthSingleAbilityDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthSingleAbilityDict[DataCenter.Job] = _healthSingleAbility;
		}
		set
		{
			_healthSingleAbilityDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.005f)]
	public float HealthSingleSpell
	{
		get
		{
			if (_healthSingleSpellDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthSingleSpellDict[DataCenter.Job] = _healthSingleSpell;
		}
		set
		{
			_healthSingleSpellDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	[Range(0f, 1f, ConfigUnitType.Percent, 0.02f)]
	[UI("The HP%% for tank to use invulnerability", Filter = "AutoActionUsage", Section = 3, PvEFilter = JobFilterType.Tank, PvPFilter = JobFilterType.NoJob)]
	public float HealthForDyingTanks
	{
		get
		{
			if (_healthForDyingTanksDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _healthForDyingTanksDict[DataCenter.Job] = _healthForDyingTanks;
		}
		set
		{
			_healthForDyingTanksDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	public string PvPRotationChoice
	{
		get
		{
			if (_PvPRotationChoiceDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _PvPRotationChoiceDict[DataCenter.Job] = _PvPRotationChoice;
		}
		set
		{
			_PvPRotationChoiceDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	public string RotationChoice
	{
		get
		{
			if (_rotationChoiceDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _rotationChoiceDict[DataCenter.Job] = _rotationChoice;
		}
		set
		{
			_rotationChoiceDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	public ConcurrentDictionary<uint, ActionConfig> RotationActionConfig
	{
		get
		{
			if (_rotationActionConfigDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _rotationActionConfigDict[DataCenter.Job] = _rotationActionConfig;
		}
		set
		{
			_rotationActionConfigDict[DataCenter.Job] = value;
		}
	}

	[JsonIgnore]
	[JobConfig]
	public ConcurrentDictionary<uint, ItemConfig> RotationItemConfig
	{
		get
		{
			if (_rotationItemConfigDict.TryGetValue(DataCenter.Job, out var value))
			{
				return value;
			}
			return _rotationItemConfigDict[DataCenter.Job] = _rotationItemConfig;
		}
		set
		{
			_rotationItemConfigDict[DataCenter.Job] = value;
		}
	}

	public void Save()
	{
		File.WriteAllText(Svc.PluginInterface.ConfigFile.FullName, JsonConvert.SerializeObject((object)this, (Formatting)1));
	}

	public static Configs Migrate(Configs oldConfigs)
	{
		if (oldConfigs.Version != 12)
		{
			return new Configs();
		}
		return oldConfigs;
	}

	public void Backup()
	{
		Save();
		File.Copy(Svc.PluginInterface.ConfigFile.FullName, Svc.PluginInterface.ConfigFile.Directory?.ToString() + "\\RotationSolver_Backup.json", overwrite: true);
		Svc.Toasts.ShowNormal("Configs backed up.", (ToastOptions)null);
	}

	public void Restore()
	{
		File.Copy(Svc.PluginInterface.ConfigFile.FullName, Svc.PluginInterface.ConfigFile.Directory?.ToString() + "\\RotationSolver_SafetySave.json", overwrite: true);
		File.Copy(Svc.PluginInterface.ConfigFile.Directory?.ToString() + "\\RotationSolver_Backup.json", Svc.PluginInterface.ConfigFile.FullName, overwrite: true);
		Configs configs = JsonConvert.DeserializeObject<Configs>(File.ReadAllText(Svc.PluginInterface.ConfigFile.FullName)) ?? new Configs();
		if (configs.Version != 12)
		{
			Svc.Toasts.ShowNormal("Backed up configs are not compatible with the current version.", (ToastOptions)null);
			return;
		}
		Service.Config = configs;
		Save();
		Svc.Toasts.ShowNormal("Configs restored. Closing to set.", (ToastOptions)null);
		DataCenter.HoldingRestore = true;
	}
}
