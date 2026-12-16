using Lumina;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using System.Reflection;
var gd = new GameData(args[0], new LuminaOptions { DefaultExcelLanguage = Language.ChineseSimplified, PanicOnSheetChecksumMismatch = false });
string Fmt(object v) {
    if (v == null) return "null";
    var t = v.GetType();
    if (t.Name.StartsWith("RowRef")) { var id = t.GetProperty("RowId")?.GetValue(v); return $"#{id}"; }
    if (t.Name == "ReadOnlySeString") return "\"" + v.ToString() + "\"";
    if (t.Name.StartsWith("Collection")) { var parts = new List<string>(); foreach (var x in (System.Collections.IEnumerable)v) parts.Add(Fmt(x)); return "[" + string.Join(",", parts) + "]"; }
    if (!t.IsPrimitive && !t.IsEnum && t != typeof(string) && t.IsValueType) {
        var ps = t.GetProperties(BindingFlags.Public|BindingFlags.Instance).Where(p=>p.GetIndexParameters().Length==0 && p.Name!="RowId" && p.Name!="SubrowId" && p.Name!="ExcelPage" && p.Name!="RowOffset");
        return "{" + string.Join(" ", ps.Select(p => { try { return p.Name+"="+Fmt(p.GetValue(v)); } catch { return p.Name+"=?"; } })) + "}";
    }
    return v.ToString();
}
if (args[1] == "mounts") {
    var m = gd.GetExcelSheet<Mount>();
    foreach (var r in m) { var n = r.Singular.ToString(); if (n != "") Console.WriteLine($"{r.RowId}: {n}"); }
    return;
}
if (args[1] == "craftlvl") {
    var shop = new HashSet<uint>();
    foreach (var row in gd.GetSubrowExcelSheet<GilShopItem>()) foreach (var sub in row) if (sub.Item.RowId != 0) shop.Add(sub.Item.RowId);
    var rs = gd.GetExcelSheet<Recipe>();
    var byItem = rs.Where(r => r.ItemResult.RowId != 0 && r.SecretRecipeBook.RowId == 0 && !r.IsExpert).GroupBy(r => r.ItemResult.RowId).ToDictionary(g => g.Key, g => g.ToList());
    bool VendorOnly(Recipe r) { for (int i = 0; i < r.Ingredient.Count; i++) { var it = r.Ingredient[i].RowId; if (it == 0 || r.AmountIngredient[i] == 0 || (it >= 2 && it <= 19)) continue; if (!shop.Contains(it)) return false; } return true; }
    var stats = new Dictionary<(uint,int),(int all,int buy)>();
    foreach (var r in rs) {
        if (r.ItemResult.RowId == 0 || r.SecretRecipeBook.RowId != 0 || r.IsExpert || r.IsSpecializationRequired) continue;
        int lv = r.RecipeLevelTable.Value.ClassJobLevel; uint ct = r.CraftType.RowId;
        bool ok = true; bool any = false;
        for (int i = 0; i < r.Ingredient.Count; i++) {
            var it = r.Ingredient[i].RowId; var amt = r.AmountIngredient[i];
            if (it == 0 || amt == 0) continue;
            if (it >= 2 && it <= 19) continue; // crystals
            any = true;
            if (shop.Contains(it)) continue;
            if (args.Length > 2 && args[2] == "inter" && byItem.TryGetValue(it, out var sub) && sub.Any(sr => VendorOnly(sr) && sr.RecipeLevelTable.Value.ClassJobLevel <= lv)) continue;
            ok = false; break;
        }
        var k = (ct, lv); stats.TryGetValue(k, out var v); stats[k] = (v.all + 1, v.buy + (ok && any ? 1 : 0));
    }
    foreach (var ct in stats.Keys.Select(k=>k.Item1).Distinct().OrderBy(x=>x)) {
        var gaps = new List<string>(); int best = 0;
        for (int L = 1; L <= 100; L++) { if (stats.TryGetValue((ct, L), out var sv) && sv.buy > 0) best = L; if (L - best >= 4) gaps.Add($"{L}(-{L-best})"); }
        Console.WriteLine($"CT{ct} gaps>=4: {string.Join(" ", gaps)}");
        var lvls = stats.Where(kv=>kv.Key.Item1==ct).OrderBy(kv=>kv.Key.Item2).ToList();
        var missing = lvls.Where(kv=>kv.Key.Item2<=100 && kv.Value.buy==0).Select(kv=>kv.Key.Item2).ToList();
        Console.WriteLine($"CraftType {ct}: levels {lvls.Count}, levels without vendor-only recipe: {string.Join(",", missing)}");
    }
    // crystals sold?
    Console.WriteLine("shards sold: " + string.Join(",", Enumerable.Range(2,18).Where(i=>shop.Contains((uint)i))));
    return;
}
if (args[1] == "plan2") {
    var shop = new HashSet<uint>();
    foreach (var row in gd.GetSubrowExcelSheet<GilShopItem>()) foreach (var sub in row) if (sub.Item.RowId != 0) shop.Add(sub.Item.RowId);
    var rs = gd.GetExcelSheet<Recipe>();
    var byRes = rs.Where(r => r.ItemResult.RowId != 0 && r.SecretRecipeBook.RowId == 0 && !r.IsExpert && !r.IsSpecializationRequired).ToLookup(r => r.ItemResult.RowId);
    bool Crystal(uint i) => i >= 2 && i <= 19;
    List<(uint Item,int Amt)> Ing(Recipe r) { var l = new List<(uint Item,int Amt)>(); for (int i=0;i<r.Ingredient.Count;i++){ if(r.Ingredient[i].RowId!=0 && r.AmountIngredient[i]!=0) l.Add((r.Ingredient[i].RowId, r.AmountIngredient[i])); } return l; }
    bool Direct(Recipe r) => Ing(r).All(x => Crystal(x.Item) || shop.Contains(x.Item));
    Recipe? Sub(uint item, uint ct, int lv) => byRes[item].Where(s2 => s2.CraftType.RowId==ct && s2.RecipeLevelTable.Value.ClassJobLevel<=lv && Direct(s2)).Cast<Recipe?>().FirstOrDefault();
    bool Makeable(Recipe r, uint ct, int lv) { bool any=false; foreach (var (it,_) in Ing(r)) { if (Crystal(it)) continue; any=true; if (shop.Contains(it) || Sub(it, ct, lv)!=null) continue; return false; } return any; }
    Recipe? Pick(uint ct, int lv) { Recipe? b=null; int bs=int.MinValue; foreach (var r in rs) { if (r.CraftType.RowId!=ct||r.ItemResult.RowId==0) continue; if (r.SecretRecipeBook.RowId!=0||r.IsExpert||r.IsSpecializationRequired) continue; int L=r.RecipeLevelTable.Value.ClassJobLevel; if (L>lv||!Makeable(r,ct,lv)) continue; int sub=Ing(r).Count(x=>!Crystal(x.Item)&&!shop.Contains(x.Item)); int sc=L*100-sub*10-Ing(r).Count; if (sc>bs){bs=sc;b=r;} } return b; }
    for (uint ct=0; ct<8; ct++) {
        var outl = new List<string>(); int gaps=0;
        for (int lv=1; lv<=99; lv++) { var r = Pick(ct, lv); if (r==null) { outl.Add($"{lv}:NONE"); gaps++; continue; } int L=r.Value.RecipeLevelTable.Value.ClassJobLevel; if (L<=lv-10) { outl.Add($"{lv}:->{L}"); gaps++; } }
        Console.WriteLine($"CT{ct} problem levels: {outl.Count}, detail: {string.Join(" ", outl.Take(30))}");
    }
    return;
}
if (args[1] == "items") {
    var items = gd.GetExcelSheet<Item>();
    for (uint i = uint.Parse(args[2]); i <= uint.Parse(args[3]); i++) if (items.TryGetRow(i, out var it) && it.Name.ToString() != "") Console.WriteLine($"{i}: {it.Name}");
    return;
}
if (args[1] == "npcs") {
    var lv = gd.GetExcelSheet<Level>(); var en = gd.GetExcelSheet<ENpcResident>(); var eo = gd.GetExcelSheet<EObjName>();
    foreach (var l in lv) if (l.Territory.RowId == uint.Parse(args[2])) {
        string n = l.Type == 8 && en.TryGetRow(l.Object.RowId, out var r) ? r.Singular.ToString() : l.Type == 45 && eo.TryGetRow(l.Object.RowId, out var e) ? e.Singular.ToString() : "";
        Console.WriteLine($"L{l.RowId} type={l.Type} obj={l.Object.RowId} {n} pos=({l.X:F1},{l.Y:F1},{l.Z:F1})");
    }
    return;
}
if (args[1] == "eobj") {
    var eo = gd.GetExcelSheet<EObjName>();
    foreach (var id in args.Skip(2)) if (eo.TryGetRow(uint.Parse(id), out var e)) Console.WriteLine($"{id}: {e.Singular}");
    return;
}
foreach (var name in args.Skip(1)) {
    var type = typeof(Item).Assembly.GetType("Lumina.Excel.Sheets." + name);
    if (type == null) { Console.WriteLine($"## {name}: no type"); continue; }
    var mi = typeof(GameData).GetMethods().First(m => m.Name == "GetExcelSheet" && m.IsGenericMethod && m.GetParameters().Length == 2).MakeGenericMethod(type);
    var sheet = mi.Invoke(gd, new object[] { null, null });
    Console.WriteLine($"## {name}");
    if (sheet == null) { Console.WriteLine("null sheet"); continue; }
    foreach (var row in (System.Collections.IEnumerable)sheet) {
        var rid = row.GetType().GetProperty("RowId")?.GetValue(row);
        Console.WriteLine($"{rid}: {Fmt(row)}");
    }
}
