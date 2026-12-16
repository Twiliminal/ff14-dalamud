using System.CodeDom.Compiler;
using Lumina.Text.ReadOnly;

namespace Lumina.Excel.Sheets;

[GeneratedCode("Lumina.Excel.Generator", "2.0.0")]
[Sheet("ContentFinderCondition", 2858383433u)]
public readonly struct ContentFinderCondition(ExcelPage page, uint offset, uint row) : IExcelRow<ContentFinderCondition>
{
	public ExcelPage ExcelPage => page;

	public uint RowOffset => offset;

	public uint RowId => row;

	public ReadOnlySeString Name => page.ReadString(offset, offset);

	public ReadOnlySeString NameShort => page.ReadString(offset + 4, offset);

	public bool LevelingRoulette => page.ReadBool(offset + 8);

	public bool HighLevelRoulette => page.ReadBool(offset + 9);

	public bool MSQRoulette => page.ReadBool(offset + 10);

	public bool GuildHestRoulette => page.ReadBool(offset + 11);

	public bool ExpertRoulette => page.ReadBool(offset + 12);

	public bool TrialRoulette => page.ReadBool(offset + 13);

	public bool DailyFrontlineChallenge => page.ReadBool(offset + 14);

	public bool LevelCapRoulette => page.ReadBool(offset + 15);

	public bool MentorRoulette => page.ReadBool(offset + 16);

	public bool Unknown0 => page.ReadBool(offset + 17);

	public bool Unknown1 => page.ReadBool(offset + 18);

	public bool Unknown2 => page.ReadBool(offset + 19);

	public bool Unknown3 => page.ReadBool(offset + 20);

	public bool Unknown4 => page.ReadBool(offset + 21);

	public bool AllianceRoulette => page.ReadBool(offset + 22);

	public bool FeastTeamRoulette => page.ReadBool(offset + 23);

	public bool NormalRaidRoulette => page.ReadBool(offset + 24);

	public bool Unknown5 => page.ReadBool(offset + 25);

	public bool Unknown6 => page.ReadBool(offset + 26);

	public bool Unknown7 => page.ReadBool(offset + 27);

	public bool Unknown8 => page.ReadBool(offset + 28);

	public bool Unknown9 => page.ReadBool(offset + 29);

	public bool Unknown10 => page.ReadBool(offset + 30);

	public bool Unknown11 => page.ReadBool(offset + 31);

	public bool Unknown12 => page.ReadBool(offset + 32);

	public bool Unknown13 => page.ReadBool(offset + 33);

	public bool Unknown14 => page.ReadBool(offset + 34);

	public bool Unknown15 => page.ReadBool(offset + 35);

	public bool Unknown16 => page.ReadBool(offset + 36);

	public bool Unknown17 => page.ReadBool(offset + 37);

	public bool Unknown18 => page.ReadBool(offset + 38);

	public bool Unknown19 => page.ReadBool(offset + 39);

	public bool Unknown20 => page.ReadBool(offset + 40);

	public bool Unknown21 => page.ReadBool(offset + 41);

	public bool Unknown22 => page.ReadBool(offset + 42);

	public bool Unknown23 => page.ReadBool(offset + 43);

	public bool Unknown24 => page.ReadBool(offset + 44);

	public bool Unknown25 => page.ReadBool(offset + 45);

	public bool Unknown26 => page.ReadBool(offset + 46);

	public bool CrystallineConflictCasualRoulette => page.ReadBool(offset + 47);

	public bool CrystallineConflictRankedRoulette => page.ReadBool(offset + 48);

	public ReadOnlySeString ShortCode => page.ReadString(offset + 52, offset);

	public uint Unknown29 => page.ReadUInt32(offset + 56);

	public RowRef<ContentCloseCycle> ContentCloseCycle => new RowRef<ContentCloseCycle>(page.Module, page.ReadUInt32(offset + 60), page.Language);

	public RowRef UnlockCriteria => page.ReadUInt8(offset + 112) switch
	{
		1 => RowRef.Create<Quest>(page.Module, page.ReadUInt32(offset + 64), page.Language), 
		2 => RowRef.Create<InstanceContent>(page.Module, page.ReadUInt32(offset + 64), page.Language), 
		_ => RowRef.CreateUntyped(page.ReadUInt32(offset + 64), page.Language), 
	};

	public RowRef UnlockCriteria2 => page.ReadUInt8(offset + 113) switch
	{
		1 => RowRef.Create<Quest>(page.Module, page.ReadUInt32(offset + 68), page.Language), 
		2 => RowRef.Create<InstanceContent>(page.Module, page.ReadUInt32(offset + 68), page.Language), 
		_ => RowRef.CreateUntyped(page.ReadUInt32(offset + 68), page.Language), 
	};

	public RowRef<JournalGenre> JournalGenre => new RowRef<JournalGenre>(page.Module, page.ReadUInt32(offset + 72), page.Language);

	public RowRef<ContentFinderConditionTransient> Transient => new RowRef<ContentFinderConditionTransient>(page.Module, page.ReadUInt32(offset + 76), page.Language);

	public uint Image => page.ReadUInt32(offset + 80);

	public uint Icon => page.ReadUInt32(offset + 84);

	public int Unknown32 => page.ReadInt32(offset + 88);

	public int Unknown58 => page.ReadInt32(offset + 92);

	public RowRef<TerritoryType> TerritoryType => new RowRef<TerritoryType>(page.Module, page.ReadUInt16(offset + 96), page.Language);

	public RowRef Content => page.ReadUInt8(offset + 106) switch
	{
		1 => RowRef.Create<InstanceContent>(page.Module, page.ReadUInt16(offset + 98), page.Language), 
		2 => RowRef.Create<PartyContent>(page.Module, page.ReadUInt16(offset + 98), page.Language), 
		3 => RowRef.Create<PublicContent>(page.Module, page.ReadUInt16(offset + 98), page.Language), 
		4 => RowRef.Create<GoldSaucerContent>(page.Module, page.ReadUInt16(offset + 98), page.Language), 
		5 => RowRef.Create<QuestBattle>(page.Module, page.ReadUInt16(offset + 98), page.Language), 
		_ => RowRef.CreateUntyped(page.ReadUInt16(offset + 98), page.Language), 
	};

	public ushort ItemLevelRequired => page.ReadUInt16(offset + 100);

	public ushort ItemLevelSync => page.ReadUInt16(offset + 102);

	public ushort SortKey => page.ReadUInt16(offset + 104);

	public byte ContentLinkType => page.ReadUInt8(offset + 106);

	public RowRef<ExVersion> RequiredExVersion => new RowRef<ExVersion>(page.Module, page.ReadUInt8(offset + 107), page.Language);

	public RowRef<ClassJobCategory> AcceptClassJobCategory => new RowRef<ClassJobCategory>(page.Module, page.ReadUInt8(offset + 108), page.Language);

	public RowRef<ContentMemberType> ContentMemberType => new RowRef<ContentMemberType>(page.Module, page.ReadUInt8(offset + 109), page.Language);

	public byte Unknown34 => page.ReadUInt8(offset + 110);

	public byte QueueMaxPlayers => page.ReadUInt8(offset + 111);

	public byte UnlockType => page.ReadUInt8(offset + 112);

	public byte UnlockType2 => page.ReadUInt8(offset + 113);

	public byte ClassJobLevelRequired => page.ReadUInt8(offset + 114);

	public byte ClassJobLevelSync => page.ReadUInt8(offset + 115);

	public RowRef<LootModeType> LootModeType => new RowRef<LootModeType>(page.Module, page.ReadUInt8(offset + 116), page.Language);

	public SubrowRef<RaidFinderParam> RaidFinderParam => new SubrowRef<RaidFinderParam>(page.Module, page.ReadUInt8(offset + 117), page.Language);

	public RowRef<ContentType> ContentType => new RowRef<ContentType>(page.Module, page.ReadUInt8(offset + 118), page.Language);

	public RowRef<ContentUICategory> ContentUICategory => new RowRef<ContentUICategory>(page.Module, page.ReadUInt8(offset + 119), page.Language);

	public byte PenaltyTimestampArrayIndex => page.ReadUInt8(offset + 120);

	public sbyte Unknown41 => page.ReadInt8(offset + 121);

	public bool PvP => page.ReadPackedBool(offset + 122, 0);

	public bool Unknown_70_2 => page.ReadPackedBool(offset + 122, 1);

	public bool FixedItemLevelSync => page.ReadPackedBool(offset + 122, 2);

	public bool AllowUndersized => page.ReadPackedBool(offset + 122, 3);

	public bool NeedsMemberInEveryParty => page.ReadPackedBool(offset + 122, 4);

	public bool Unknown57 => page.ReadPackedBool(offset + 122, 5);

	public bool AllowReplacement => page.ReadPackedBool(offset + 122, 6);

	public bool AllowMinimumIL => page.ReadPackedBool(offset + 122, 7);

	public bool AllowExplorerMode => page.ReadPackedBool(offset + 123, 0);

	public bool RatedMatch => page.ReadPackedBool(offset + 123, 1);

	public bool Rated => page.ReadPackedBool(offset + 123, 2);

	public bool Unknown47 => page.ReadPackedBool(offset + 123, 3);

	public bool IsInDutyFinder => page.ReadPackedBool(offset + 123, 4);

	public bool HighEndDuty => page.ReadPackedBool(offset + 123, 5);

	public bool Unknown49 => page.ReadPackedBool(offset + 123, 6);

	public bool HasOnePlayerPerJobDetails => page.ReadPackedBool(offset + 123, 7);

	public bool Unknown51 => page.ReadPackedBool(offset + 124, 0);

	public bool DutyRecorderAllowed => page.ReadPackedBool(offset + 124, 1);

	public bool Unknown52 => page.ReadPackedBool(offset + 124, 2);

	public bool IsRegistrationHomeWorldLimited => page.ReadPackedBool(offset + 124, 3);

	public bool Unknown54 => page.ReadPackedBool(offset + 124, 4);

	public bool Unknown55 => page.ReadPackedBool(offset + 124, 5);

	public bool Unknown56 => page.ReadPackedBool(offset + 124, 6);

	public bool IsRegistrationAllowedFromAnyDataCenter => page.ReadPackedBool(offset + 124, 7);

	static ContentFinderCondition IExcelRow<ContentFinderCondition>.Create(ExcelPage page, uint offset, uint row)
	{
		return new ContentFinderCondition(page, offset, row);
	}
}
