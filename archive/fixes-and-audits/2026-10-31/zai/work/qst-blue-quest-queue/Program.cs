using System.Text.Json;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;

GameData data = new(args[0]);
Console.Error.WriteLine(string.Join(",", Enum.GetNames<Language>()));
var quests = data.GetExcelSheet<Quest>(Language.ChineseSimplified);
var rows = quests
    .Where(q => !q.Name.IsEmpty)
    .Select(q => new
    {
        id = q.RowId & 65535,
        name = q.Name.ExtractText(),
        icon = q.EventIconType.RowId,
        mapIcon = q.EventIconType.ValueNullable?.MapIconAvailable ?? 0,
        expansion = q.Expansion.RowId,
        level = q.ClassJobLevel[0],
        unlockJob = q.ClassJobUnlock.RowId,
        previous = q.PreviousQuest.Select(x => x.RowId & 65535).Where(x => x != 0).ToArray(),
        previousJoin = q.PreviousQuestJoin,
        locks = q.QuestLock.Select(x => x.RowId & 65535).Where(x => x != 0).ToArray(),
        festival = q.Festival.RowId,
        repeat = q.IsRepeatable,
        tribe = q.BeastTribe.RowId,
        genre = q.JournalGenre.RowId,
        genreIcon = q.JournalGenre.ValueNullable?.Icon ?? 0,
        sort = q.SortKey
    });
File.WriteAllText(args[1], JsonSerializer.Serialize(rows));
