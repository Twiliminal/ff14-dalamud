using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.MJI;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using visland.Helpers;

namespace visland.Gathering;

// Semi-automatic island sanctuary progression helper ("开拓向导"):
// reads the current sanctuary objective, gathers the missing materials with vnavmesh,
// walks to the NPC that has to be reported to and opens the conversation.
// Crafting tools, placing buildings, sowing/capturing etc. are left to the player.
public unsafe class IslandGuide : IDisposable {
    public static IslandGuide Instance { get; private set; } = null!;

    private const uint IslandNodeBaseId = 2012985;

    private record struct Node(Vector3 Pos, string Type);

    // node display name (CN client) -> pouch items it can yield
    private static readonly Dictionary<string, uint[]> NodeItems = new() {
        ["棕榈树"] = [37551, 37561, 39225],
        ["大甘巴豆树"] = [37553, 37560, 39224],
        ["红木树"] = [37560, 37563, 39227],
        ["海岛苹果树"] = [37552, 37562, 39226],
        ["甘蔗"] = [37567, 37562],
        ["白色光滑岩石"] = [37554, 37565],
        ["河底细砂"] = [37559, 37571],
        ["砂土"] = [37570, 37559],
        ["剑麻"] = [37569, 37558],
        ["熟透的新薯"] = [37583, 37558],
        ["熟透的高山萝卜"] = [37591, 37558],
        ["蓝色岩石"] = [37564, 37554],
        ["棉花"] = [37568],
        ["巨大海贝"] = [37555, 37575],
        ["茂密的海藻"] = [37556, 37576],
        ["珊瑚礁"] = [37557, 37577],
        ["结晶岩石"] = [37566],
        ["深黑色岩石"] = [37572],
        ["水晶块"] = [37573],
        ["斑纹岩石"] = [37574],
        ["啃食过的南瓜"] = [37586],
        ["啃食过的甘蓝"] = [37584],
    };

    private static readonly Dictionary<string, string> EnToCn = new() {
        ["tualong tree"] = "大甘巴豆树", ["palm tree"] = "棕榈树", ["island apple tree"] = "海岛苹果树", ["mahogany tree"] = "红木树",
        ["bluish rock"] = "蓝色岩石", ["smooth white rock"] = "白色光滑岩石", ["crystal-banded rock"] = "结晶岩石", ["mound of dirt"] = "砂土",
        ["wild popoto"] = "熟透的新薯", ["wild parsnip"] = "熟透的高山萝卜", ["submerged sand"] = "河底细砂", ["sugarcane"] = "甘蔗",
        ["cotton plant"] = "棉花", ["agave plant"] = "剑麻", ["large shell"] = "巨大海贝", ["seaweed tangle"] = "茂密的海藻",
        ["coral formation"] = "珊瑚礁", ["rough black rock"] = "深黑色岩石", ["quartz formation"] = "水晶块", ["speckled rock"] = "斑纹岩石",
        ["multicolored isleblooms"] = "色彩缤纷的花", ["glowing fungus"] = "发光的蘑菇", ["composite rock"] = "带有化石的岩石",
        ["stalagmite"] = "钟乳石", ["yellowish rock"] = "黄色岩石", ["island crystal cluster"] = "海岛水晶",
        ["lightly gnawed pumpkin"] = "啃食过的南瓜", ["partially consumed cabbage"] = "啃食过的甘蓝",
    };

    // fallback NPC positions (Level sheet, territory 1055), used when the NPC isn't loaded yet
    private static readonly Dictionary<string, Vector3[]> NpcPositions = new() {
        ["猫耳小员"] = [new(-272.8f, 41.1f, 210.9f), new(-259.9f, 40.0f, 225.2f), new(-321.2f, 33.5f, 255.8f)],
        ["耕种小员"] = [new(-256.2f, 55.2f, 134.9f)],
        ["放牧小员"] = [new(-269.8f, 55.2f, 134.3f)],
        ["开拓小员1号"] = [new(-266.9f, 40.0f, 240.6f)],
        ["贸易小员"] = [new(-264.7f, 41.0f, 207.9f)],
        ["监工小员"] = [new(-276.3f, 40.0f, 229.7f)],
        ["探险小员"] = [new(430.2f, 115.3f, -156.9f), new(320.1f, 91.6f, -254.6f), new(271.1f, 75.5f, -252.5f)],
    };

    // progress steps that need a crafted tool before reporting: progress -> MJIKeyItem row
    private static readonly Dictionary<int, (uint KeyItem, string Name)> CraftSteps = new() {
        [4] = (1, "开拓用石斧"),
        [23] = (2, "开拓用石锤"),
        [34] = (15, "魔法人偶用碎岩设备"),
        [41] = (19, "真厉害级魔法人偶用碎岩设备"),
    };

    // places to walk to and interact with: building management boards, survey points
    private record SiteInfo(uint[] Ids, Vector3[] Pos, string Label, string Hint, bool Repeat);
    private static readonly Dictionary<int, SiteInfo> Sites = new() {
        [5] = new([2013004], [new(-265f, 41f, 225f)], "小岛木屋管理板", "已经帮你打开了小岛木屋管理板：请在菜单里选择建造【小岛木屋】并确认。", false),
        [24] = new([2013005], [new(-281f, 41f, 244f)], "1号据点设施管理板", "已经帮你打开了1号据点设施管理板：请在菜单里选择建造【开拓工房】并确认。", false),
        [31] = new([2013388, 2013389, 2013390], [new(440.8f, 117f, -156.2f), new(385.6f, 106.3f, -140.8f), new(430.9f, 93.1f, -116.5f)], "山脉调查地点", "", true),
        [39] = new([2013520, 2013521, 2013522], [new(272.6f, 76.8f, -245.9f), new(320.1f, 76.8f, -258.1f), new(341.9f, 77.2f, -271.5f)], "山洞调查地点", "", true),
    };

    // manual steps that happen at a specific place: walk the player there first
    private static readonly Dictionary<int, (Vector3 Pos, string Label)> ManualAreas = new() {
        [10] = (new(-256.2f, 55.2f, 134.9f), "耕地"),
        [11] = (new(-256.2f, 55.2f, 134.9f), "耕地"),
        [18] = (new(-269.8f, 55.2f, 134.3f), "牧场"),
    };

    private int _siteOpenedProgress = -1;

    public bool Running;
    public bool LevelWhenFree = true;
    public string Status = "未运行";
    public string Hint = "";

    private readonly List<Node> _nodes = [];
    private readonly Dictionary<Vector3, long> _cooldown = [];
    private Vector3? _target;
    private string _targetLabel = "";
    private long _targetSince;
    private bool _pathRequested;
    private long _interactAt;
    private bool _interacting;
    private int _talkedProgress = -1;
    private long _talkedAt;
    private int _talkAttempts;
    private int _npcFallbackIndex;
    private readonly Throttle _modeThrottle = new();
    private readonly Throttle _sprintThrottle = new();
    private Vector3 _lastPos;
    private long _lastMoveCheck;
    private int _stuckCount;
    private long _lastRebuild;
    private ulong _layoutHash;
    private long _layoutCheckAt;

    public IslandGuide() {
        Instance = this;
        LoadNodes();
        Service.Framework.Update += Update;
        if (Service.RouteExec.RouteDB.IslandGuideRunning)
            Start(); // resume after a plugin reload
    }

    public void Dispose() {
        Service.Framework.Update -= Update;
        Stop(false);
    }

    private void LoadNodes() {
        try {
            using var stream = typeof(IslandGuide).Assembly.GetManifestResourceStream("visland.Gathering.Data.IslandNodes.json");
            if (stream == null) return;
            using var reader = new System.IO.StreamReader(stream);
            var raw = JsonConvert.DeserializeObject<List<Dictionary<string, object>>>(reader.ReadToEnd()) ?? [];
            foreach (var n in raw) {
                var type = n["T"]?.ToString() ?? "";
                _nodes.Add(new(new(Convert.ToSingle(n["X"]), Convert.ToSingle(n["Y"]), Convert.ToSingle(n["Z"])), EnToCn.GetValueOrDefault(type, type)));
            }
        }
        catch (Exception ex) {
            Service.Log.Error($"[IslandGuide] failed to load nodes: {ex}");
        }
    }

    public void Start() {
        Running = true;
        _layoutHash = LayoutHash();
        _stuckCount = 0;
        _talkedProgress = -1;
        _talkAttempts = 0;
        ClearTarget();
        Status = "开始运行";
        SaveRunning(true);
    }

    private static void SaveRunning(bool running) {
        var db = Service.RouteExec.RouteDB;
        if (db.IslandGuideRunning == running) return;
        db.IslandGuideRunning = running;
        db.NotifyModified();
    }

    public void Stop(bool remember = true) {
        if (remember) SaveRunning(false);
        Running = false;
        _interacting = false;
        ClearTarget();
        if (Service.Navmesh.IsRunning() || Service.Navmesh.PathfindInProgress())
            Service.Navmesh.Stop();
        Status = "已停止";
    }

    private void ClearTarget() {
        _target = null;
        _pathTask = null;
        _pathRequested = false;
        _targetLabel = "";
    }

    // ---- data helpers ----
    public static int CurrentProgress => MJIManager.Instance() != null ? MJIManager.Instance()->IslandState.CurrentProgress : 0;
    public static int CurrentRank => MJIManager.Instance() != null ? MJIManager.Instance()->IslandState.CurrentRank : 0;
    public static uint CurrentXP => MJIManager.Instance() != null ? MJIManager.Instance()->IslandState.CurrentXP : 0;

    public static uint ExpToNext(int rank)
        => Service.DataManager.GetExcelSheet<MJIRank>().TryGetRow((uint)rank, out var r) ? r.ExpToNext : 0;

    public static (string Vision, string Objective) ObjectiveText(int progress) {
        if (!Service.DataManager.GetExcelSheet<MJIProgress>().TryGetRow((uint)progress, out var row))
            return ("", "");
        return (row.Vision.ExtractText(), row.Objective.ExtractText());
    }

    public static List<(uint Item, string Name, int Need, int Have)> Requirements(int progress) {
        var res = new List<(uint, string, int, int)>();
        if (!Service.DataManager.GetExcelSheet<MJIProgress>().TryGetRow((uint)progress, out var row))
            return res;
        int[] pouch = [row.Unknown3, row.Unknown4, row.Unknown5, row.Unknown6, row.Unknown7];
        int[] counts = [row.Unknown8, row.Unknown9, row.Unknown10, row.Unknown11, row.Unknown12];
        var pouchSheet = Service.DataManager.GetExcelSheet<MJIItemPouch>();
        for (var i = 0; i < 5; ++i) {
            if (pouch[i] == 255 || counts[i] <= 0) continue;
            if (!pouchSheet.TryGetRow((uint)pouch[i], out var p)) continue;
            var item = p.Item.RowId;
            res.Add((item, p.Item.ValueNullable?.Name.ExtractText() ?? item.ToString(), counts[i], Utils.NumItems(item)));
        }
        return res;
    }

    private static string? NpcFromObjective(string objective) {
        foreach (var pattern in new[] { @"向(.+?)报告", @"听取(.+?)的说明", @"委托(.+?)整地", @"交给(.+?)$" }) {
            var m = Regex.Match(objective, pattern, RegexOptions.Multiline);
            if (m.Success) return m.Groups[1].Value.Trim();
        }
        return null;
    }

    private static string? ManualAction(string objective) {
        if (objective.Contains("播种模式")) return "用播种模式在耕地种下种子（打开无人岛菜单 → 播种模式 → 选种子 → 对着耕地交互）";
        if (objective.Contains("浇水模式")) return "用浇水模式给种下的种子浇水（无人岛菜单 → 浇水模式 → 对着耕地交互）";
        if (objective.Contains("捕兽模式")) return "用捕兽模式捕捉动物（无人岛菜单 → 捕兽模式 → 选捕兽网 → 对着动物使用）";
        if (objective.Contains("喂食模式")) return "用喂食模式给牧场里的动物喂食（无人岛菜单 → 喂食模式）";
        return null;
    }

    private static bool IsFreePlay(string objective)
        => objective.Contains("按照自己的想法") || objective.Contains("开拓到极致");

    // ---- main loop ----
    private void Update(IFramework _) {
        if (!Running) return;

        if (!Player.Available || Player.IsCasting || Player.Mounting || Player.IsJumping)
            return;
        if (!Player.IsOnIsland) {
            Status = "请先传送到无人岛";
            return;
        }
        if (Service.RouteExec.CurrentRoute != null) {
            Status = "有路线正在运行，向导暂停";
            return;
        }
        if (!Service.Navmesh.IsEnabled) {
            Status = "需要 vnavmesh 插件";
            return;
        }
        if (!Service.Navmesh.IsReady()) {
            Status = $"等待 vnavmesh 地图加载 {Service.Navmesh.BuildProgress() * 100:F0}%";
            return;
        }

        CheckLayoutChanged();

        if (_interacting) {
            // wait for the gathering / dialogue to finish
            if (Environment.TickCount64 - _interactAt < 1500 || Player.InGatheringAnimation || AddonUtils.IsOccupied())
                return;
            _interacting = false;
        }
        if (AddonUtils.IsOccupied())
            return;

        var progress = CurrentProgress;
        var (_, objective) = ObjectiveText(progress);
        var reqs = Requirements(progress);
        var missing = reqs.Where(r => r.Have < r.Need).Select(r => r.Item).ToHashSet();
        Hint = "";

        if (missing.Count > 0) {
            Gather(missing, $"采集目标素材（还缺 {string.Join("、", reqs.Where(r => r.Have < r.Need).Select(r => $"{r.Name} {r.Need - r.Have}"))}）");
            return;
        }

        if (Sites.TryGetValue(progress, out var site)) {
            GoToSite(progress, site);
            return;
        }

        if (CraftSteps.TryGetValue(progress, out var craft) && !MJIManager.Instance()->IsKeyItemUnlocked((ushort)craft.KeyItem)) {
            Hint = $"请点屏幕上无人岛菜单里的「开拓制作」（锤子图标）打开制作面板，制作【{craft.Name}】。在哪里都能做，做好后向导会自动去报告。";
            Idle($"等待你制作{craft.Name}");
            return;
        }

        var manual = ManualAction(objective);
        if (manual != null) {
            Hint = "请手动完成：" + manual;
            if (ManualAreas.TryGetValue(progress, out var area) && Player.DistanceTo(area.Pos) > 8) {
                Status = $"带你去{area.Label}";
                SetTarget(area.Pos, area.Label);
                MoveTo(area.Pos, Environment.TickCount64, 10f);
                return;
            }
            Idle("等待你手动完成当前目标");
            return;
        }

        if (IsFreePlay(objective)) {
            var need = ExpToNext(CurrentRank);
            if (need > 0 && CurrentXP >= need) {
                TalkTo("猫耳小员", progress, "开拓经验已满，去找猫耳小员升级");
                return;
            }
            if (LevelWhenFree) {
                Gather(null, "自由开拓阶段：采集所有素材赚开拓经验");
                return;
            }
            Idle("自由开拓阶段（未开启自动刷经验）");
            return;
        }

        var npc = NpcFromObjective(objective);
        if (npc != null) {
            TalkTo(npc, progress, $"去找{npc}");
            return;
        }

        Idle("当前目标无法自动处理，请手动完成");
    }

    private void Idle(string status) {
        Status = status;
        if (_target != null) {
            ClearTarget();
            if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
        }
    }

    private void EnsureGatherMode() {
        if (MJIManager.Instance()->CurrentMode == 1) return;
        _modeThrottle.Exec(() => {
            AtkCallback.Fire("MJIHud", false, 11, 0);
            AtkCallback.Fire("ContextIconMenu", true, 0, 1, 82042, 0, 0);
            AtkCallback.Fire("ContextIconMenu", true, -1);
        }, 2);
    }

    // wanted == null: any node (experience farming)
    private void Gather(HashSet<uint>? wanted, string status) {
        Status = status;
        EnsureGatherMode();

        var now = Environment.TickCount64;
        if (_target == null || (_cooldown.TryGetValue(_target.Value, out var cd) && cd > now)) {
            var candidates = CandidateNodes(wanted).Where(p => !_cooldown.TryGetValue(p, out var c) || c <= now).ToList();
            if (candidates.Count == 0) {
                Status = wanted == null ? "附近没有可采集的点，等待刷新" : "已知采集点都在冷却中，等待刷新";
                ClearTarget();
                return;
            }
            var me = Player.Position;
            _target = candidates.MinBy(p => Vector2.Distance(new(p.X, p.Z), new(me.X, me.Z)) + 3 * Math.Abs(p.Y - me.Y));
            _targetLabel = "采集点";
            _targetSince = now;
            _pathRequested = false;
        }

        var target = _target.Value;
        var dist = Player.DistanceTo(target);
        if (dist > 2.5f && !(NavIdle && _pathRequested && dist < 6f)) {
            MoveTo(target, now);
            return;
        }

        if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
        var obj = Service.ObjectTable.FirstOrDefault(o => o.BaseId == IslandNodeBaseId && Vector3.DistanceSquared(o.Position, target) < 4);
        if (obj != null && obj.IsTargetable) {
            TargetSystem.Instance()->OpenObjectInteraction((GameObject*)obj.Address);
            _interacting = true;
            _interactAt = now;
            Status = $"采集：{obj.Name.TextValue}";
        }
        // node gathered (or gone) - don't come back for a while
        _cooldown[target] = now + (obj != null && obj.IsTargetable ? 4 * 60_000 : 2 * 60_000);
        ClearTarget();
    }

    private IEnumerable<Vector3> CandidateNodes(HashSet<uint>? wanted) {
        bool Useful(string type) => wanted == null || (NodeItems.TryGetValue(type, out var items) && items.Any(wanted.Contains));
        foreach (var n in _nodes)
            if (Useful(n.Type))
                yield return n.Pos;
        // live nodes that aren't in the route database are unverified (often on cliffs):
        // only use them when they're close and at about the same height
        var me = Player.Position;
        foreach (var o in Service.ObjectTable.Where(o => o.BaseId == IslandNodeBaseId && o.IsTargetable))
            if (Useful(o.Name.TextValue) && Math.Abs(o.Position.Y - me.Y) < 5 && Vector3.Distance(o.Position, me) < 40
                && !_nodes.Any(n => Vector3.DistanceSquared(n.Pos, o.Position) < 4))
                yield return o.Position;
    }

    private static bool NavIdle => !Service.Navmesh.IsRunning() && !Service.Navmesh.PathfindInProgress();

    // hash of everything the player can build on the island; when it changes the cached navmesh is outdated
    private static ulong LayoutHash() {
        var mji = MJIManager.Instance();
        if (mji == null) return 0;
        ulong h = 1469598103934665603;
        void Mix(ReadOnlySpan<byte> bytes) { foreach (var b in bytes) h = (h ^ b) * 1099511628211; }
        Mix(System.Runtime.InteropServices.MemoryMarshal.AsBytes(mji->LandmarkPlacements));
        Mix(System.Runtime.InteropServices.MemoryMarshal.AsBytes(mji->BuildingPlacements));
        Mix(System.Runtime.InteropServices.MemoryMarshal.AsBytes(mji->FarmPlacements));
        Mix(System.Runtime.InteropServices.MemoryMarshal.AsBytes(mji->PasturePlacements));
        Mix(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new ReadOnlySpan<MJIBuildingPlacement>(&mji->CabinPlacement, 1)));
        Mix(mji->IslandState.LandmarkIds);
        Mix(mji->IslandState.LandmarkUnderConstruction);
        Mix([mji->IslandState.CabinLevel]);
        return h;
    }

    private void CheckLayoutChanged() {
        var now = Environment.TickCount64;
        if (now < _layoutCheckAt) return;
        _layoutCheckAt = now + 5000;
        var h = LayoutHash();
        if (h == _layoutHash) return;
        _layoutHash = h;
        RebuildNavmesh("岛上的建筑有变化");
    }

    public void RebuildNavmesh(string reason) {
        var now = Environment.TickCount64;
        if (now - _lastRebuild < 60_000) return;
        _lastRebuild = now;
        Service.Log.Info($"[IslandGuide] rebuilding navmesh: {reason}");
        Service.ChatGui.Print($"{reason}，正在重建寻路地图，稍等一会儿……", "visland");
        if (Service.Navmesh.IsRunning() || Service.Navmesh.PathfindInProgress()) Service.Navmesh.Stop();
        _pathRequested = false;
        _pathTask = null;
        _targetSince = now;
        Service.Navmesh.Rebuild();
    }

    // returns true when the stuck handler took over this frame
    private bool HandleStuck(Vector3 target, long now) {
        if (!Service.Navmesh.IsRunning()) { _lastMoveCheck = now; _lastPos = Player.Position; return false; }
        if (now - _lastMoveCheck < 1500) return false;
        var moved = Vector3.Distance(Player.Position, _lastPos);
        _lastPos = Player.Position;
        _lastMoveCheck = now;
        if (moved > 0.5f) { _stuckCount = 0; return false; }

        ++_stuckCount;
        Service.Log.Debug($"[IslandGuide] stuck #{_stuckCount} going to {target}");
        switch (_stuckCount) {
            case 1:
                Player.Jump();
                return true;
            case 2:
                // re-plan the path from the current position
                Service.Navmesh.Stop();
                _pathRequested = false;
                _pathTask = null;
                return true;
            default:
                // still stuck: give up on this spot and everything right around it
                Service.Navmesh.Stop();
                Service.Log.Info($"[IslandGuide] stuck, skipping area around {target}");
                foreach (var n in _nodes.Where(n => Vector3.Distance(n.Pos, target) < 12))
                    _cooldown[n.Pos] = now + 30 * 60_000;
                _cooldown[target] = now + 30 * 60_000;
                _stuckCount = 0;
                ClearTarget();
                return true;
        }
    }

    private System.Threading.Tasks.Task<List<Vector3>>? _pathTask;

    private void MoveTo(Vector3 target, long now, float tolerance = 4f) {
        if (HandleStuck(target, now))
            return;
        if (now - _targetSince > 90_000) {
            // couldn't reach it in time - probably blocked/locked area
            Service.Log.Debug($"[IslandGuide] giving up on {target}");
            _cooldown[target] = now + 10 * 60_000;
            if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
            ClearTarget();
            return;
        }
        _sprintThrottle.Exec(Player.Sprint, 3);
        if (Service.Navmesh.PathfindInProgress() || Service.Navmesh.IsRunning())
            return;
        if (_pathRequested && _pathTask == null && now - _targetSince > 5000) {
            // path finished but we're not there: unreachable
            _cooldown[target] = now + 10 * 60_000;
            ClearTarget();
            return;
        }
        if (_pathTask == null) {
            // plan first and check that the path actually ends at the target
            // (vnavmesh returns a path to the closest reachable point otherwise, e.g. the bottom of a cliff)
            _pathTask = Service.Navmesh.Pathfind(Player.Position, target, false);
            if (_pathTask == null) return;
            _pathRequested = true;
            return;
        }
        if (!_pathTask.IsCompleted) return;
        var path = _pathTask.IsCompletedSuccessfully ? _pathTask.Result : null;
        _pathTask = null;
        if (path == null || path.Count == 0 || Vector3.Distance(path[^1], target) > tolerance) {
            Service.Log.Info($"[IslandGuide] unreachable on foot, skipping {target} (path end {(path is { Count: > 0 } ? path[^1] : default)})");
            _cooldown[target] = now + 30 * 60_000;
            ClearTarget();
            return;
        }
        Service.Navmesh.MoveTo(path, false);
        _lastMoveCheck = now;
        _lastPos = Player.Position;
    }

    private void SetTarget(Vector3 dest, string label) {
        if (_target != null && Vector3.DistanceSquared(_target.Value, dest) <= 4) return;
        if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
        _target = dest;
        _targetLabel = label;
        _targetSince = Environment.TickCount64;
        _pathRequested = false;
    }

    private void GoToSite(int progress, SiteInfo site) {
        var now = Environment.TickCount64;
        if (!site.Repeat && _siteOpenedProgress == progress) {
            Hint = site.Hint;
            Idle("等待你在菜单里完成建造");
            return;
        }
        bool Cooled(Vector3 p) => _cooldown.TryGetValue(p, out var c) && c > now;
        var obj = Service.ObjectTable.Where(o => site.Ids.Contains(o.BaseId) && o.IsTargetable && !(site.Repeat && Cooled(o.Position))).MinBy(o => Player.DistanceTo(o.Position));
        var fallback = site.Pos.Where(p => !Cooled(p)).ToList();
        if (obj == null && fallback.Count == 0) {
            Idle($"附近没找到{site.Label}，请手动完成当前目标");
            return;
        }
        var dest = obj?.Position ?? fallback.MinBy(p => Player.DistanceTo(p));
        Status = $"前往{site.Label}";
        SetTarget(dest, site.Label);

        var dist = Player.DistanceTo(dest);
        if (obj == null || (dist > 4f && !(NavIdle && _pathRequested && dist < 7f))) {
            if (obj == null && dist < 5f) {
                _cooldown[dest] = now + 5 * 60_000; // nothing here (already done?) - try the next spot
                ClearTarget();
                return;
            }
            MoveTo(dest, now, 7f);
            return;
        }

        if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
        ClearTarget();
        TargetSystem.Instance()->OpenObjectInteraction((GameObject*)obj.Address);
        _interacting = true;
        _interactAt = now;
        if (site.Repeat)
            _cooldown[obj.Position] = now + 5 * 60_000;
        else
            _siteOpenedProgress = progress;
    }

    private void TalkTo(string npcName, int progress, string status) {
        Status = status;
        var now = Environment.TickCount64;
        if (_talkedProgress == progress && now - _talkedAt < 15_000)
            return; // give the dialogue / progress update some time
        if (_talkedProgress == progress && _talkAttempts >= 3) {
            Hint = $"已经和{npcName}对话 3 次但目标没有推进，可能需要你手动选择对话选项。";
            Idle($"请手动和{npcName}对话");
            return;
        }

        var npc = Service.ObjectTable.Where(o => o.Name.TextValue == npcName && o.IsTargetable).MinBy(o => Player.DistanceTo(o.Position));
        Vector3 dest;
        if (npc != null) {
            dest = npc.Position;
        }
        else if (NpcPositions.TryGetValue(npcName, out var positions)) {
            dest = positions[_npcFallbackIndex % positions.Length];
            if (Player.DistanceTo(dest) < 5) {
                ++_npcFallbackIndex; // not here - try the next known spot
                ClearTarget();
                return;
            }
        }
        else {
            Hint = $"不知道{npcName}在哪里，请手动去找他对话。";
            Idle($"请手动和{npcName}对话");
            return;
        }

        if (_target == null || Vector3.DistanceSquared(_target.Value, dest) > 4) {
            if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
            _target = dest;
            _targetLabel = npcName;
            _targetSince = now;
            _pathRequested = false;
        }

        if (npc == null || (Player.DistanceTo(dest) > 4f && !(NavIdle && _pathRequested && Player.DistanceTo(dest) < 7f))) {
            MoveTo(dest, now, 7f);
            return;
        }

        if (Service.Navmesh.IsRunning()) Service.Navmesh.Stop();
        ClearTarget();
        TargetSystem.Instance()->OpenObjectInteraction((GameObject*)npc.Address);
        _interacting = true;
        _interactAt = now;
        _talkAttempts = _talkedProgress == progress ? _talkAttempts + 1 : 1;
        _talkedProgress = progress;
        _talkedAt = now;
        _npcFallbackIndex = 0;
    }

    // ---- UI ----
    public void Draw() {
        var onIsland = Player.IsOnIsland;
        using (ImRaii.PushColor(ImGuiCol.Button, Running ? 0xff3030c0 : 0xff30a030)) {
            if (ImGui.Button(Running ? "停止开拓向导" : "一键开始开拓", new Vector2(220, 40))) {
                if (Running) Stop(); else Start();
            }
        }
        ImGui.SameLine();
        ImGui.Checkbox("自由开拓阶段自动刷经验", ref LevelWhenFree);
        if (ImGui.Button("重建寻路地图")) {
            _lastRebuild = 0;
            RebuildNavmesh("手动重建");
        }
        ImGui.SameLine();
        ImGui.TextDisabled("（造好新建筑后会自动重建；被挡住时也可以手动点）");

        ImGui.Separator();
        if (!onIsland) {
            ImGui.TextColored(ImGuiColors.DalamudYellow, "你不在无人岛上。传送到无人岛后点「一键开始开拓」。");
        }
        else {
            var rank = CurrentRank;
            var need = ExpToNext(rank);
            ImGui.TextUnformatted($"开拓等级：{rank}    开拓经验：{CurrentXP}" + (need > 0 ? $" / {need}" : ""));
            var progress = CurrentProgress;
            var (vision, objective) = ObjectiveText(progress);
            ImGui.TextColored(ImGuiColors.ParsedGold, string.IsNullOrEmpty(vision) ? "（当前没有开拓目标）" : vision);
            ImGui.TextWrapped(objective.Replace("\n", " / "));
            foreach (var r in Requirements(progress)) {
                var done = r.Have >= r.Need;
                ImGui.TextColored(done ? ImGuiColors.HealerGreen : ImGuiColors.DalamudWhite, $"  {(done ? "✓" : "·")} {r.Name}：{Math.Min(r.Have, r.Need)}/{r.Need}");
            }
        }

        ImGui.Separator();
        ImGui.TextUnformatted($"状态：{Status}");
        if (!string.IsNullOrEmpty(_targetLabel) && _target != null)
            ImGui.TextUnformatted($"正在前往：{_targetLabel}（{Player.DistanceTo(_target.Value):F0} 米）");
        if (!string.IsNullOrEmpty(Hint)) {
            ImGui.Spacing();
            ImGui.TextColored(ImGuiColors.DalamudOrange, "需要你动手：");
            ImGui.TextWrapped(Hint);
            if (Running && ImGui.Button("我处理好了，继续 / 重新打开")) {
                _talkAttempts = 0;
                _talkedProgress = -1;
                _siteOpenedProgress = -1;
            }
        }
        ImGui.Spacing();
        ImGui.TextDisabled("对话由 /npctalk 自动翻页。制作工具、摆放建筑、播种浇水、捕兽喂食需要你手动完成，完成后向导会自动继续。");
    }
}
