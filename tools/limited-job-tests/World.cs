using AutoLevel.LimitedJobs;
using System.Numerics;

internal sealed class World : IFieldGame, IFieldPath, IBoardService, IFieldSupply, IFieldAssist {
    public BattleMode ActiveMode;
    public bool BlueControlled { get; set; }
    public FieldRotation? Rotation;
    public bool CbtActive => Rotation?.CbtActive == true;
    public Func<Vector3,IFateTrip?>? Travel { get; set; }
    public IFateTrip? FlyToFate(Vector3 point) => Travel?.Invoke(point);
    public ulong Selected;
    public int Releases;
    public bool Select(ulong target) { Selected = target; return true; }
    public string? Control(BattleMode mode) {
        if (Rotation?.Set(mode) is { } error) return error;
        if (ActiveMode != mode && mode is not (BattleMode.Idle or BattleMode.Capture))
            Actions.Add(mode == BattleMode.Fate ? "Fate" : $"{mode}@{Selected}");
        ActiveMode=mode;
        return null;
    }
    public void EndControl() { Rotation?.Release(); Releases++; ActiveMode=BattleMode.Idle; }
    public ReturnRequest Response=ReturnRequest.Sent;
    public RecallRequest RecallResult = RecallRequest.Sent;
    public ReturnRequest ConfirmResult = ReturnRequest.Sent;
    public RecallRequest RecallHome() { Actions.Add("recall"); return RecallResult; }
    public ReturnRequest ConfirmRecall() { Actions.Add("confirmRecall"); return ConfirmResult; }
    public ReturnRequest ReturnHome() { Actions.Add("return");return Response; }
    public List<string> Actions { get; } = [];
    public List<string> Notes { get; } = [];
    public bool Ready { get; set; } = true;
    public bool Busy { get; set; }
    public bool Walking { get; set; }
    public Vector3? End { get; set; }
    public Func<Vector3, Vector3, CancellationToken, Task<List<Vector3>>> FindPath =
        (from, to, _) => Task.FromResult(new List<Vector3> { from, to });
    public Vector3? LowerFloor;
    public Func<Vector3,Vector3?>? GroundAt;
    public Vector3? FloorBelow(Vector3 point, float halfExtent) => GroundAt == null ? LowerFloor : GroundAt(point);
    public Vector3? NearestGround(Vector3 point, float xz, float y) => point;
    public Task<List<Vector3>> Find(Vector3 from, Vector3 to, bool fly, CancellationToken token) => FindPath(from, to, token);
    public void Walk(List<Vector3> route, bool fly) { Actions.Add(fly ? "fly" : "walk"); Walking = true; End = route[^1]; }
    public Vector3? LastPoint() => End;
    public void Stop() { Actions.Add("stop"); Walking = false; }
    public bool CanTravel { get; set; } = true;
    public uint LockedCrystal { get; set; }
    public bool Unlocked(uint aetheryte) => CanTravel && aetheryte!=LockedCrystal;
    public bool TeleportOK { get; set; } = true;
    public bool Teleport(uint aetheryte) { Actions.Add($"tp{aetheryte}"); return TeleportOK; }
    public bool Sync(ushort fateId) { Actions.Add($"sync{fateId}"); return true; }
    public bool CastOK { get; set; } = true;
    public uint? ReachCode;
    public List<ulong> Turns { get; } = [];
    public bool FaceBlue(ulong target) { Turns.Add(target); return true; }
    public uint BlueReach(uint action,ulong target) => ReachCode ?? (InRange ? 0u : 566u);
    public BlueRequest CastBlue(uint action,ulong target) {
        uint reach = target == 0 ? 0 : BlueReach(action, target);
        return new(BlueAim.CanRequest(reach) && Cast(action,target),reach);
    }
    public bool InRange = true;
    public bool InActionRange(uint action, ulong target) => InRange;
    public HashSet<uint> Unavailable = [];
    public bool Cast(uint action, ulong target) { if (Unavailable.Contains(action)) return false; Actions.Add($"{action}@{target}"); return CastOK; }
    public BirdResult BirdResponse = BirdResult.Sent;
    public BirdResult OrderBird(BirdAction action) { Actions.Add("bird"+action); return BirdResponse; }
    public bool DismountOK = true;
    public bool Ride(bool mount) { Actions.Add(mount ? "up" : "down"); return mount || DismountOK; }
    public bool Jump() { Actions.Add("jump"); return true; }
    public bool LandOK = true;
    public bool Land() { Actions.Add("land"); return LandOK; }
    public int NextOwnedLevel { get; set; } = int.MaxValue;
    public string? GearNote { get; set; }
    public EquipResult GearResult = EquipResult.Ready;
    public int GearResets;
    public void ResetGear() => ++GearResets;
    public EquipResult Upgrade(long now, uint job) { Actions.Add($"gear{job}"); return GearResult; }
    public Basket Plan = new([],12);
    public bool OwnsSupplyRoute { get; set; }
    public string? Issue;
    public bool Worn = true;
    public ServiceResult Next = new(ServiceState.Waiting, "running");
    public List<bool> QuoteCauses { get; } = [];
    public Basket Quote(uint job,int level,bool afterDeaths) {
        Actions.Add($"quote{job}-{level}");
        QuoteCauses.Add(afterDeaths);
        return Plan with { AfterDeaths = afterDeaths };
    }
    public string? Repair(FieldState f, bool travel) { Actions.Add(travel ? "repair" : "local"); return Issue; }
    public string? Buy(Basket plan) { Actions.Add($"buy{plan.Price}"); return Issue; }
    public ServiceResult Poll(FieldState f) { Actions.Add("check"); return Next; }
    public ServicePause SuspendResult = ServicePause.Restart;
    public ServicePause Suspend(FieldState f) { Actions.Add("suspendService"); return SuspendResult; }
    public void Cancel() { Actions.Add("cancelService"); }
    public bool Equipped(Armor item) { Actions.Add($"wear{item.Id}"); return Worn; }
    public bool Bought;
    public bool Owns(Armor item) { Actions.Add($"own{item.Id}"); return Bought; }
    public bool Cleaning { get; set; }
    public int XpToNext(int level) => level * 100;
    public void Note(string message) => Notes.Add(message);

    public bool AdActive { get; set; }
    public bool AdAvailable { get; set; } = true;
    public bool CanPush { get; set; } = true;
    public bool ThrowRun { get; set; }
    public bool BoardMode { get; set; }
    public bool HasBoard(uint zone) => AdAvailable && zone is 1339 or 1340;
    public bool Push(Dictionary<string, string> settings) {
        if (!settings.SequenceEqual(new Dictionary<string, string> {
            ["Meta.AutoDutyModeEnum"]="Looping", ["Meta.DutyModeEnum"]="Crucible", ["Meta.LoopTimes"]="1"
        })) throw new InvalidDataException("unexpected override");
        Actions.Add("push");
        BoardMode = CanPush;
        return CanPush;
    }
    public void Pop() { Actions.Add("pop"); BoardMode = false; }
    public void Run(uint zone) {
        if (ThrowRun) throw new InvalidOperationException();
        Actions.Add($"run{zone}"); AdActive = true;
    }
    public void StopBoard() { Actions.Add("stopAD"); AdActive = false; }
    public LimitedSession Begin(FieldState f, Options options = default) => new(this, this, this, f, options);
}
