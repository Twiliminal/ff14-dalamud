using System;
using System.ComponentModel;
using System.Linq;

namespace AutoDuty.Data;

public static class Enums
{
	extension<T>(T instance) where T : Enum
	{
		public bool HasAnyFlag(params T[] parameter)
		{
			return parameter.Any((T enu) => instance.HasFlag(enu));
		}

		public T[] GetFlags()
		{
			return (from T t in Enum.GetValues(typeof(T))
				where instance.HasFlag(t) && (int)(object)t != 0
				select t).ToArray();
		}
	}

	[Flags]
	public enum ActionTag
	{
		None = 0,
		Synced = 1,
		Unsynced = 2,
		Comment = 4,
		Revival = 8,
		Treasure = 0x10,
		W2W = 0x20
	}

	public enum RotationPlugin
	{
		BossMod,
		RotationSolverReborn,
		WrathCombo,
		AEAssist,
		All
	}

	[Flags]
	public enum JobWithRole
	{
		None = 0,
		Paladin = 1,
		Warrior = 2,
		Dark_Knight = 4,
		Gunbreaker = 8,
		Tanks = Paladin | Warrior | Dark_Knight | Gunbreaker,
		White_Mage = 0x10,
		Scholar = 0x20,
		Astrologian = 0x40,
		Sage = 0x80,
		Healers = White_Mage | Scholar | Astrologian | Sage,
		Monk = 0x100,
		Dragoon = 0x200,
		Ninja = 0x400,
		Samurai = 0x800,
		Reaper = 0x1000,
		Viper = 0x2000,
		Beastmaster = 0x400000,
		Striking = Monk | Samurai | Beastmaster,
		Maiming = Dragoon | Reaper,
		Scouting = Ninja | Viper,
		Melee = Striking | Maiming | Scouting,
		Bard = 0x4000,
		Machinist = 0x8000,
		Dancer = 0x10000,
		Aiming = Bard | Machinist | Dancer,
		Black_Mage = 0x20000,
		Summoner = 0x40000,
		Red_Mage = 0x80000,
		Pictomancer = 0x100000,
		Blue_Mage = 0x200000,
		Casters = Black_Mage | Summoner | Red_Mage | Pictomancer | Blue_Mage,
		DPS = Melee | Casters | Aiming,
		All = DPS | Tanks | Healers
	}

	public enum JobRole
	{
		None,
		Tank,
		Melee,
		Ranged,
		Healer,
		Ranged_Physical,
		Ranged_Magical,
		Disciple_Of_The_Land,
		Disciple_Of_The_Hand
	}

	public enum LootMethod
	{
		AutoDuty = 0,
		Pandora = 2,
		All = 3
	}

	public enum GearsetUpdateSource
	{
		Vanilla,
		Gearsetter,
		Stylist
	}

	public enum Housing
	{
		Apartment = 1,
		Personal_Home,
		FC_Estate
	}

	public enum RetireLocation
	{
		[Description("旅馆")]
		Inn,
		[Description("公寓")]
		Apartment,
		[Description("个人房屋")]
		Personal_Home,
		[Description("部队房屋")]
		FC_Estate,
		[Description("冒险者分队军营")]
		GC_Barracks,
		Lifestream_Auto
	}

	public enum TerminationMode
	{
		[Description("什么都不做")]
		Do_Nothing,
		[Description("返回标题画面")]
		Logout,
		[Description("开启AutoRetainer")]
		Start_AR_Multi_Mode,
		[Description("关闭游戏")]
		Kill_Client,
		[Description("关闭电脑")]
		Kill_PC,
		[Description("开启AR夜间模式")]
		Start_AR_Night_Mode
	}

	public enum Role
	{
		Tank,
		Healer,
		Ranged_DPS,
		Melee_DPS
	}

	public enum Positional
	{
		[Description("任意")]
		Any,
		[Description("侧面")]
		Flank,
		[Description("背面")]
		Rear,
		[Description("正面")]
		Front
	}

	public enum SummoningBellLocations : uint
	{
		Inn = 0u,
		Apartment = 1u,
		Personal_Home = 2u,
		FC_Estate = 3u,
		Limsa_Lominsa_Lower_Decks = 129u,
		Old_Gridania = 133u,
		Uldah_Steps_of_Thal = 131u,
		The_Pillars = 419u,
		Rhalgrs_Reach = 635u,
		Kugane = 628u,
		The_Doman_Enclave = 759u,
		The_Crystarium = 819u,
		Eulmore = 820u,
		Old_Sharlayan = 962u,
		Radz_at_Han = 963u,
		Tuliyollal = 1185u,
		Nexus_Arcade = 1186u
	}

	public enum DutyState
	{
		None,
		DutyStarted,
		DutyWiped,
		DutyRecommenced,
		DutyComplete
	}

	public enum Stage
	{
		Stopped,
		Reading_Path,
		Action,
		Looping,
		Condition,
		Moving,
		Waiting_For_Combat,
		Paused,
		Dead,
		Revived,
		Interactable,
		Idle
	}

	public enum ActionState
	{
		None,
		Running
	}

	public enum AutoDutyMode : byte
	{
		[Description("循环")]
		Looping,
		[Description("自定义队列")]
		Playlist
	}

	[Flags]
	public enum DutyMode
	{
		None = 0,
		Support = 1,
		Trust = 2,
		Squadron = 4,
		Regular = 8,
		Trial = 0x10,
		Raid = 0x20,
		Variant = 0x40,
		NoviceHall = 0x80,
		Crucible = 0x100
	}

	public enum CrucibleTeamMode
	{
		Recommended,
		Leveling,
		Custom
	}

	public enum LevelingMode
	{
		[Description("无")]
		None,
		[Description("剧情辅助器")]
		Support,
		[Description("亲信练级")]
		Trust_Group,
		[Description("玩家练级")]
		Trust_Solo
	}

	[Flags]
	public enum PluginState
	{
		None = 0,
		Looping = 1,
		Navigating = 2,
		Paused = 4,
		Other = 8
	}

	[Flags]
	public enum SettingsActive
	{
		None = 0,
		Vnav_Align_Camera_Off = 1,
		Pandora_Interact_Objects = 2,
		YesAlready = 4,
		PreLoop_Enabled = 8,
		BetweenLoop_Enabled = 0x10,
		TerminationActions_Enabled = 0x20,
		BareMode_Active = 0x40
	}

	public enum Sounds : byte
	{
		None = 0,
		Unknown = 1,
		Sound01 = 37,
		Sound02 = 38,
		Sound03 = 39,
		Sound04 = 40,
		Sound05 = 41,
		Sound06 = 42,
		Sound07 = 43,
		Sound08 = 44,
		Sound09 = 45,
		Sound10 = 46,
		Sound11 = 47,
		Sound12 = 48,
		Sound13 = 49,
		Sound14 = 50,
		Sound15 = 51,
		Sound16 = 52
	}

	public enum TrustMemberName : byte
	{
		Alphinaud = 1,
		Alisaie = 2,
		Thancred = 3,
		Urianger = 5,
		Yshtola = 6,
		Ryne = 7,
		Estinien = 12,
		Graha = 10,
		Zero = 41,
		Krile = 60
	}

	public enum TrustRole : byte
	{
		DPS,
		Healer,
		Tank,
		AllRounder
	}

	public enum PlayerLifeState
	{
		Alive,
		Dead,
		Revived
	}

	public enum FCHousingMarker : uint
	{
		SmallYellow = 60761u,
		MediumYellow,
		LargeYellow,
		SmallBlue,
		MediumBlue,
		LargeBlue
	}

	public enum ApartmentHousingMarker : uint
	{
		PartiallyFilled = 60790u,
		Full = 60792u
	}

	public enum PrivateHousingMarker : uint
	{
		SmallYellow = 60776u,
		MediumYellow,
		LargeYellow,
		SmallBlue,
		MediumBlue,
		LargeBlue
	}

	[Flags]
	public enum PathActionFlags
	{
		None = 0,
		NoPartyCoherency = 1
	}

	[Flags]
	public enum ExternalPlugin
	{
		None = 0,
		vnav = 1,
		BossMod = 2,
		Avarice = 4,
		RotationSolverReborn = 8,
		WrathCombo = 0x10,
		AEAssist = 0x1000,
		AutoRetainer = 0x20,
		Gearsetter = 0x40,
		Stylist = 0x80,
		Lifestream = 0x100,
		AntiAFK = 0x200,
		Pandora = 0x400,
		GlamourLog = 0x800
	}

	public enum ConditionType
	{
		None,
		Distance,
		ItemCount,
		ObjectData,
		Job,
		ActionStatus,
		VariantPath,
		ConditionFlag,
		Collision,
		ToDo,
		Not,
		Or,
		And
	}

	public enum ObjectDataProperty
	{
		EventState,
		IsTargetable
	}

	public enum DistanceLocationTypes
	{
		Player,
		Object,
		Location
	}
}
