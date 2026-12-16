using System.Text.Json;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

using var data = new GameData(args[0], new LuminaOptions { DefaultExcelLanguage = Language.ChineseSimplified });
var rows = data.GetExcelSheet<ContentFinderCondition>()
    .Where(x => x.ContentLinkType == 1 && x.ContentType.RowId is 2 or 4 or 5 && !x.Name.IsEmpty)
    .Select(x => new
    {
        id = x.RowId, title = x.Name.ExtractText(), level = x.ClassJobLevelRequired,
        type = x.ContentType.RowId, size = x.ContentMemberType.ValueNullable?.MembersPerParty ?? 0,
        parties = x.ContentMemberType.ValueNullable?.PartyCount ?? 0,
        alliance = x.ContentMemberType.ValueNullable?.AlliancePartyCount ?? 0,
        x.HighEndDuty, x.IsInDutyFinder, x.NormalRaidRoulette, x.TrialRoulette, x.ItemLevelRequired,
        territory = x.TerritoryType.RowId, content = x.Content.RowId,
        gate1 = x.UnlockCriteria.RowId, gate2 = x.UnlockCriteria2.RowId, x.UnlockType, x.UnlockType2,
    });
File.WriteAllText(args[1], JsonSerializer.Serialize(rows));
