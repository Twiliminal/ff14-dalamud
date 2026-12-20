using System;
using System.Collections.Generic;
using System.Numerics;

namespace AutoLevel.LimitedJobs;

internal readonly record struct Target(ulong Id, uint Name, int Level, ushort Fate, Vector3 Position, float Radius,
    float Hp, bool Mine, bool Free, bool AttackingMe, bool Marked, bool Sleeping, int Growth,
    bool AttackingCompanion = false, bool Listed = false) {
    public bool Threat => AttackingMe || AttackingCompanion || Listed;
    public bool Ours => Mine || Threat;
    public float Range(Vector3 from) => Math.Max(0, Vector3.Distance(from, Position) - Radius);
}

internal readonly record struct EventSite(FieldEvent Info, Vector3 Center, float Radius, string Name);

internal sealed record FieldState {
    public required long Now;
    public required ulong Character;
    public required uint Job;
    public required ProgressPoint Progress;
    public required uint Zone;
    public required Vector3 Position;
    public int Level => Progress.Level;
    public int Effective, ItemLevel;
    public Wear Wear = Wear.Unknown;
    public float Hp;
    public float Rotation = float.NaN;
    public bool Combat, Busy, Casting, Bound, Dead, Mounted, Flying, WaitingDuty;
    public float CompanionSeconds;
    public byte CompanionCommand;
    public bool Companion => CompanionSeconds > 0;
    public ushort InsideFate;
    public int FreeBagSlots { get; init; } = -1;
    public bool BlueEquipmentPending, CanFly, Diving, Jumping;
    public uint[] BlueSlots = [];
    public bool HasBlue(uint id) => BlueSlots.AsSpan().Contains(id);
    public bool Water => HasBlue(11385);
    public bool Sardine => HasBlue(11423);
    public bool HasSingleBlue {
        get {
            foreach (var spell in BlueActions.Attacks)
                if (!spell.Area && HasBlue(spell.Id)) return true;
            return false;
        }
    }
    public uint Mp, CastId;
    public bool BlueGcd, ActionBusy;
    public int Pets = -1;
    public ulong Known;
    public ulong Selected;
    public bool CanFirst, CanSecond;
    public IReadOnlyList<Target> Targets = [];
    // 不可选作练级目标的战斗单位仍可能被范围技能波及。
    public List<(Vector3 Position, float Radius)>? Bystanders;
    public IReadOnlyList<EventSite> Events = [];

    public Target? Get(ulong id) {
        foreach (var t in Targets) if (t.Id == id) return t;
        return null;
    }

    public Target? SelectTarget(ushort fate, uint firstName, ulong locked, Func<ulong, bool> excluded, bool capture, bool preferEasy = false) {
        Target? best = null;
        float bestScore = float.MinValue;
        foreach (var mob in Targets) {
            var distance = mob.Range(Position);
            if (mob.Fate != fate || mob.Sleeping || mob.Hp <= 0 || excluded(mob.Id) ||
                distance > (fate == 0 ? 62 : 95)) continue;
            var ours = mob.Ours;
            // 不补刀别人的普通怪，不离开当前临危受命去追其他活动的单位。
            if (!ours && !mob.Free && fate == 0) continue;
            var species = LimitedPlan.Species(Zone, mob.Name);
            var wanted = capture && Pets >= 0 && LimitedPlan.CanMark(species, Known, Effective, mob.Level, fate != 0, mob.Marked);
            if (!ours && !wanted && fate == 0 && (mob.Level > Effective || mob.Level < Effective - 4)) continue;
            // 临危受命的战斗标志跨波次保留。只放行正在参与的同场怪，普通怪仍然检查归属。
            if (!ours && Combat && locked != mob.Id && (fate == 0 || InsideFate != fate)) continue;
            if (fate != 0 && !ours && mob.Level > Effective + 2) continue;
            float score = (ours ? 2000 : 0) + (locked == mob.Id ? 1000 : 0)
                + (wanted ? 130 : 0) + (mob.Name == firstName ? 90 : 0)
                - distance - (wanted ? 0 : Math.Abs(mob.Level - Effective) * 8);
            if (preferEasy && !ours && !wanted && fate == 0)
                score += Math.Clamp(Effective - mob.Level, 0, 3) * 36;
            if (score > bestScore) { bestScore = score; best = mob; }
        }
        return best;
    }
}

internal readonly record struct Options(bool Travel, bool Gear, bool Capture, bool Boards, bool DeepSea, bool Tour = false, bool Trial = false,
    bool Repair = false, int Threshold = 40, bool Buy = false, int Budget = GearPolicy.DefaultBudget, bool Chocobo = false,
    bool ReturnHome = false, bool FateOnly = false, bool ScoutFates = false, bool BlueFates = false);
internal enum EquipResult { Ready, Changed, Pending, Blocked }

internal interface IFieldGame {
    bool Unlocked(uint aetheryte);
    bool Teleport(uint aetheryte);
    bool Sync(ushort fateId);
    bool InActionRange(uint action, ulong target);
    bool Cast(uint action, ulong target);
    uint BlueReach(uint action, ulong target) => InActionRange(action, target) ? 0u : 566u;
    bool FaceBlue(ulong target) => false;
    BlueRequest CastBlue(uint action, ulong target) => new(Cast(action, target));
    bool Select(ulong target);
    ReturnRequest ReturnHome();
    RecallRequest RecallHome();
    ReturnRequest ConfirmRecall();
    bool Ride(bool mount);
    BirdResult OrderBird(BirdAction action);
    bool Land();
    bool Jump();
    void ResetGear();
    EquipResult Upgrade(long now, uint job);
    int NextOwnedLevel => int.MaxValue;
    string? GearNote => null;
    int XpToNext(int level);
    void Note(string message);
}
