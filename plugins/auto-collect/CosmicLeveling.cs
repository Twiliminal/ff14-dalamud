using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;

namespace AutoCollect;

// 宇宙探索（Cosmic Exploration）练级：把跑图/接任务整个交给 ICE 插件。
// 我们只负责三件事：
//   1. 把 ICE 切到「练级模式」(ModeSelect.LevelMode)
//   2. 关掉 ICE 的「魔晶石精炼」(SelfSpiritbondGather)，用户要的是直接练级
//   3. 盯着它跑，停了就自动重启（最多 3 次），而不是把整段练级停掉
// 停练级时把改过的 ICE 配置恢复原样。
internal sealed class CosmicLeveling {
    private const int MaxRestarts = 3;
    private const long RestartDelay = 8_000;

    private readonly IPluginLog _log;
    private readonly Dalamud.Plugin.Services.IClientState _client;
    private readonly Dalamud.Plugin.Services.IPlayerState _player;
    private readonly ICondition _cond;
    private readonly Unstuck _unstuck;
    private bool _dumped;
    private readonly ICallGateSubscriber<bool> _running;
    private readonly ICallGateSubscriber<object> _enable;
    private readonly ICallGateSubscriber<object> _disable;
    private readonly ICallGateSubscriber<string> _state;
    private readonly ICallGateSubscriber<uint> _mission;
    private readonly ICallGateSubscriber<HashSet<uint>, object> _onlyMissions;
    private readonly ICallGateSubscriber<object> _clearMissions;
    private readonly ICallGateSubscriber<string, bool, object> _changeSetting;
    private readonly AutoCollectConfig _cfg;
    private HashSet<uint>? _missionBackup;
    private bool _switchedToStandard;

    private object? _config;
    private readonly List<(PropertyInfo Prop, object? Old)> _saved = [];
    private bool _startedHere;
    private bool _paused;              // 我们自己叫停（修装备/买东西），不算崩溃
    private bool _resumePending;       // 下一轮是我们主动恢复，跳过重启计数
    private long _runningSince;        // 本轮 ICE 连续运行的起点
    private bool _gaveUpOnce;          // 诊断日志只导一次，别刷屏
    private int _restarts;
    private long _retryAt;
    private string _lastState = "";
    private string _lastProgress = "";

    // 任务到期检查（不依赖寻路/交互是否完成）
    private uint _expiryMission;
    private int _expiryForces;
    private long _expiryNextForce;
    private long _expiryBusySince;
    // 采集无进展的恢复
    private long _stallAnchorAt;
    private Vector3 _stallAnchorPos;
    private string _stallAnchorState = "";
    private uint _stallAnchorMission;
    private int _stallAnchorNodes = -1;
    private int _stallAnchorRank;
    private int _stallRecoveries;
    private uint _stallMission;
    private long _holdUntil;

    public bool Active { get; private set; }

    // 暂停/恢复：我们处理装备或修理时先把 ICE 停下来，处理完再让它自己接着跑。
    // 暂停期间不计入「连续停了 3 次」。
    public void Pause() {
        if (_paused) return;
        _paused = true;
        try {
            if (_startedHere && _disable.HasAction && _running.HasFunction && _running.InvokeFunc())
                _disable.InvokeAction();
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] pause: {ex.Message}"); }
        Active = false;
    }

    public bool Paused => _paused;

    // ICE 的「要去交宇宙工具」是 Task_HubActivities 里的静态 bool，状态名上看不出来，只能反射读
    private FieldInfo? _relicField;
    public bool RelicTurninPending {
        get {
            try {
                _relicField ??= AppDomain.CurrentDomain.GetAssemblies()
                    .LastOrDefault(a => a.GetName().Name == "ICE")
                    ?.GetType("ICE.Scheduler.Task_HubActivities")
                    ?.GetField("RelicTurnin", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return _relicField?.GetValue(null) is true;
            } catch { return false; }
        }
    }

    // 手上还有任务（出了宇宙探索去 NPC 买东西会把任务放掉，所以要尽量等交完再出门）
    public bool MissionActive {
        get {
            try { return _mission.HasFunction && _mission.InvokeFunc() != 0; }
            catch { return false; }
        }
    }

    // 让 ICE 做完手上这单就停（比我们从外面硬停干净，任务不会白丢）
    private bool _stopAfterAsked;
    public void StopAfterCurrent() {
        if (_stopAfterAsked) return;
        try {
            if (!_changeSetting.HasAction) return;
            _changeSetting.InvokeAction("StopAfterCurrent", true);
            _stopAfterAsked = true;
            _log.Info("[CosmicLeveling] 让 ICE 做完这单就停（要去补装备）");
        } catch (Exception ex) { _log.Debug($"[CosmicLeveling] StopAfterCurrent: {ex.Message}"); }
    }

    private void ClearStopAfter() {
        if (!_stopAfterAsked) return;
        _stopAfterAsked = false;
        try { if (_changeSetting.HasAction) _changeSetting.InvokeAction("StopAfterCurrent", false); } catch { }
    }

    public void Resume() {
        if (!_paused) return;
        _paused = false;
        _resumePending = true;   // 我们自己叫停的，重启不计入崩溃次数
        _retryAt = 0;            // 立刻重启，不用等 8 秒
    }

    public CosmicLeveling(IDalamudPluginInterface pi, IPluginLog log,
        Dalamud.Plugin.Services.IClientState client, Dalamud.Plugin.Services.IPlayerState player,
        ICondition cond, Unstuck unstuck, AutoCollectConfig cfg) {
        _log = log; _client = client; _player = player; _cond = cond; _unstuck = unstuck; _cfg = cfg;
        _running = pi.GetIpcSubscriber<bool>("ICE.IsRunning");
        _enable = pi.GetIpcSubscriber<object>("ICE.Enable");
        _disable = pi.GetIpcSubscriber<object>("ICE.Disable");
        _state = pi.GetIpcSubscriber<string>("ICE.CurrentState");
        _mission = pi.GetIpcSubscriber<uint>("ICE.CurrentMission");
        _onlyMissions = pi.GetIpcSubscriber<HashSet<uint>, object>("ICE.OnlyMissions");
        _clearMissions = pi.GetIpcSubscriber<object>("ICE.ClearAllMissions");
        _changeSetting = pi.GetIpcSubscriber<string, bool, object>("ICE.ChangeSetting");
    }

    private object Config() {
        if (_config != null) return _config;
        var ice = AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");
        var cfg = ice?.GetType("ICE.ICE")?.GetProperty("C", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("ICE 配置尚未就绪，ICE 可能没加载");
        return _config = cfg;
    }

    // 改一个 ICE 配置项，并把原值记下来，Stop 时恢复
    private void Set(object cfg, string name, object? value) {
        var prop = cfg.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (prop == null || !prop.CanWrite) {
            _log.Warning($"[CosmicLeveling] ICE 配置没有 {name}，跳过");
            return;
        }
        if (_saved.Any(s => s.Prop.Name == name)) return;   // 只在第一次记原值
        _saved.Add((prop, prop.GetValue(cfg)));
        prop.SetValue(cfg, value);
    }

    private void Prepare() {
        var cfg = Config();
        var modeProp = cfg.GetType().GetProperty("SelectedMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("此版 ICE 没有 SelectedMode");
        var levelMode = Enum.Parse(modeProp.PropertyType, "LevelMode");
        Set(cfg, "SelectedMode", levelMode);
        Set(cfg, "SelfSpiritbondGather", false);   // 不要精炼魔晶石

        // 修理由 AutoCollect 自己接管（见 CosmicRepair）：ICE 的自修在暗物质不够时会
        // 直接把整个调度停掉（Task_Repair.OpenSelfRepair → State=Idle），形成
        // Repair → Idle → Start → Repair 的死循环。这里把它的三条修理路径全关掉：
        //   SelfRepairGather/Crafter = 暗物质自修     RepairAtVendor = 跑回基地找 NPC
        // 关掉之后 ICE 不会因为耐久而停下来，耐久见底时由我们暂停它、自己找 NPC 修。
        // 研明威的工具升级：勾了就让它自动交研究数据换下一阶段（没勾就保持用户自己的设置不碰）
        if (_cfg.UseCosmicTool) {
            Set(cfg, "TurninRelic", true);
            Set(cfg, "StopAtRelicLv", false);
        }
        Set(cfg, "SelfRepairGather", false);
        Set(cfg, "SelfRepairCrafter", false);
        Set(cfg, "RepairAtVendor", false);
        Set(cfg, "Stop_DarkMatter", false);        // 双保险：别因为暗物质不足而停
        Set(cfg, "Minimum_DarkMatter", 0);

        // 有些角色在 ICE 里配了「角色覆盖」，它的优先级高于全局。这里把覆盖里同样的三项也改成 false，
        // 否则 GM 里改再多遍，这个角色还是走自修、还是会被暗物质卡死。
        DisableOverrideRepair(cfg);
        cfg.GetType().GetMethod("Save", Type.EmptyTypes)?.Invoke(cfg, null);
    }

    private readonly List<(PropertyInfo Prop, object? Old, object Target)> _savedOv = [];

    private void DisableOverrideRepair(object cfg) {
        try {
            var overrides = cfg.GetType().GetProperty("CharacterOverrides", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(cfg) as System.Collections.IDictionary;
            if (overrides == null || overrides.Count == 0) return;
            var cid = _player?.ContentId ?? 0;
            if (cid == 0) return;
            object? ov = null;
            foreach (System.Collections.DictionaryEntry de in overrides)
                if (Convert.ToUInt64(de.Key) == (ulong)cid) { ov = de.Value; break; }
            if (ov == null) return;
            foreach (var name in new[] { "SelfRepairGather", "SelfRepairCrafter", "RepairAtVendor" }) {
                var p = ov.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p == null || !p.CanWrite) continue;
                if (_savedOv.Any(s => s.Prop == p)) continue;
                _savedOv.Add((p, p.GetValue(ov), ov));
                p.SetValue(ov, false);
            }
            _log.Info("[CosmicLeveling] 这个角色的 ICE 修理覆盖已关闭，停止时恢复");
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] override repair: {ex.Message}"); }
    }

    private void Restore() {
        try {
            var cfg = Config();
            foreach (var (prop, old, target) in _savedOv) prop.SetValue(target, old);
            _savedOv.Clear();
            foreach (var (prop, old) in _saved) prop.SetValue(cfg, old);
            cfg.GetType().GetMethod("Save", Type.EmptyTypes)?.Invoke(cfg, null);
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] restore: {ex.Message}"); }
        _saved.Clear();
        _config = null;
    }

    // 每 2.5 秒由 GatherLeveling 调一次。false = 救不回来了，调用方可以报错。
    public bool Update(out string status) {
        try {
            if (!_running.HasFunction || !_enable.HasAction || !_disable.HasAction) {
                status = "ICE 的接口没就绪：确认「依赖插件」里 ICE 已加载";
                return false;
            }
            var now = Environment.TickCount64;
            if (_paused) {
                status = "已暂停，先处理装备或修理，处理完自动继续";
                return true;
            }
            var running = _running.InvokeFunc();
            if (_holdUntil > 0) {
                // 换站位期间 ICE 是我们停的：等人走开再让它重新选点，不算崩溃
                if (now < _holdUntil) {
                    status = $"采集点交互不上，先让开站位，{(_holdUntil - now) / 1000 + 1} 秒后重新靠近";
                    return true;
                }
                _holdUntil = 0;
            }

            if (!running && _stopAfterAsked && _startedHere && !_resumePending) {
                // 是我们让它「做完这单就停」的：不算崩溃，给装备处理留 20 秒，之后照常重启
                ClearStopAfter();
                Active = false;
                _retryAt = now + 20_000;
                _resumePending = true;
                status = "这单交完了，先处理装备";
                return true;
            }
            if (!running && _resumePending && now < _retryAt) {
                status = "这单交完了，先处理装备";
                return true;
            }
            if (!running) {
                // 稳稳跑过 5 分钟就清零计数：不然「跑很久 → 被打断几次」也会误判成连续崩溃
                if (_startedHere && _runningSince > 0 && now - _runningSince > 300_000) {
                    _restarts = 0;
                    _runningSince = 0;
                }
                if (_startedHere && !_resumePending) {
                    // ICE 自己停了：先给个缓冲。连续停 3 次不放弃，改成等一会儿再来，
                    // 免得 ICE 的某个小 bug 把整段练级拖死。
                    Active = false;
                    if (now < _retryAt) {
                        status = $"ICE 停了，{_lastState}，{(_retryAt - now) / 1000 + 1} 秒后重启";
                        return true;
                    }
                    if (_restarts >= MaxRestarts) {
                        if (!_gaveUpOnce) {
                            _gaveUpOnce = true;
                            DumpIceLogs();
                            Diagnose();
                        }
                        // 不休眠式放弃：等 1 分钟再来一轮，同时把原因写在状态行上
                        _restarts = 0;
                        _retryAt = now + 60_000;
                        Active = false;
                        status = $"ICE 连续停了 {MaxRestarts} 次，最后状态 {_lastState}，60 秒后重试"
                               + " · 若是没任务可接，可去 /ice 里勾上本星球的练级任务";
                        return true;
                    }
                    _restarts++;
                    _retryAt = now + RestartDelay;
                    _log.Info($"[CosmicLeveling] ICE stopped at {_lastState}, restart {_restarts}/{MaxRestarts}");
                }
                _resumePending = false;
                ClearStopAfter();
                Prepare();
                if (!_switchedToStandard) FallbackIfNoLevelMission();
                _enable.InvokeAction();
                if (!_running.InvokeFunc()) {
                    status = "ICE 没有进入运行状态，去 /ice 看一下条件";
                    return false;
                }
                _startedHere = true;
                _runningSince = now;
                Active = true;
                _lastState = State();
                if (!_dumped) { _dumped = true; Diagnose(); }
                _log.Info($"[CosmicLeveling] started ICE in LevelMode (restart {_restarts})");
            }

            Active = true;
            var state = State();
            _lastState = state;
            var mission = _mission.HasFunction ? _mission.InvokeFunc() : 0;

            // 两个独立于 ICE 任务队列的检查：
            //   ① 任务到期（时间到 / 采集次数耗尽）→ 按游戏规则汇报或结束，不跟在寻路后面才发现
            //   ② 长时间原地没进展 → 有限次数的「换个站位」和「放弃」恢复
            var extra = CheckMissionExpiry(now, state, mission) ?? CheckStall(now, state, mission);
            var action = state switch {
                "Start" => "检查角色/装备",
                "GrabMission" => "找任务",
                "ExecutingMission" => "做任务",
                "Gather" => "采集",
                "Craft" => "制作",
                "Fish" => "钓鱼",
                "Repair" => "修理装备",
                "HubReturn" => "回基地",
                "Waiting" => "等特殊任务刷新",
                "ForceTurnin" => "交任务",
                "TurninMission" => "交任务",
                "AbandonMission" => "放弃任务",
                "ScoreCheck" => "检查任务进度",
                "Spiritbond" => "精炼魔晶石",
                "Shopping" => "买补给",
                "ManualMode" => "手动模式",
                "ArtifactSearch" => "找宝箱",
                "Gambling" => "转盘",
                "RelicTurnin" => "交工具",
                "" => "运行中",
                _ => state,
            };
            status = (_restarts > 0 ? $"ICE 练级中，第 {_restarts} 次重启后" : "ICE 练级中") + " · " + action
                   + (mission == 0 ? "" : $" · 任务 {mission}")
                   + (extra is { Length: > 0 } ? " ｜ " + extra : "");
            if (status != _lastProgress) {
                _log.Info($"[CosmicLeveling] {state}, mission={mission}");
                _lastProgress = status;
            }
            return true;
        } catch (Exception ex) {
            status = "宇宙探索出错 · " + (ex.InnerException?.Message ?? ex.Message);
            _log.Warning($"[CosmicLeveling] {status}");
            return false;
        }
    }

    // ---------------- ① 任务到期：独立检查，不等寻路/交互完成 ----------------
    // ICE 只在「走到采集点之后」才看评价是不是 Depleted（Task_Gather.PathandCheckNode），
    // 卡在站位/交互上时永远走不到那一步（12/12 19:53 任务 414：26 分钟后才放弃）。
    // 这里每轮自己看：任务时间到了，或者评价已经是 Depleted，就把 ICE 切到 AbandonMission——
    // ICE 在那一步里按游戏规则处理：有评价（铜/银/金）就汇报，没有就放弃，然后照常接下一个。
    private static readonly HashSet<string> WorkingStates =
        ["Gather", "Fish", "Craft", "ExecutingMission", "DualClass", "AnimationLock", "ScoringMission"];
    private const int MaxExpiryForces = 3;
    private long _expiredSince;
    private bool _expiryGaveUpLogged;

    private string? CheckMissionExpiry(long now, string state, uint mission) {
        if (mission == 0) { _expiryMission = 0; _expiredSince = 0; return null; }
        if (mission != _expiryMission) {
            _expiryMission = mission; _expiryForces = 0; _expiryNextForce = 0;
            _expiryBusySince = 0; _expiredSince = 0; _expiryGaveUpLogged = false;
        }
        if (!WorkingStates.Contains(state)) { _expiredSince = 0; return null; }   // ICE 已经在交/放弃/检查了

        var timedOut = IceTimedOut();
        var rank = IceRank();
        if (timedOut != true && rank != 5) { _expiredSince = 0; _expiryBusySince = 0; return null; }

        // 给 ICE 自己一点时间：它正好走到节点前也会发现，先让它处理
        if (_expiredSince == 0) _expiredSince = now;
        if (now - _expiredSince < 5_000) return null;

        // 正在挥镐/读条/制作：等这一下做完，最多等 30 秒
        if (_cond[ConditionFlag.ExecutingGatheringAction] || _cond[ConditionFlag.Casting]
            || _cond[ConditionFlag.ExecutingCraftingAction]) {
            if (_expiryBusySince == 0) _expiryBusySince = now;
            if (now - _expiryBusySince < 30_000) return "任务已到期，等这次动作结束再汇报";
        }

        if (_expiryForces >= MaxExpiryForces) {
            if (!_expiryGaveUpLogged) {
                _expiryGaveUpLogged = true;
                _log.Warning($"[CosmicLeveling] 任务 {mission} 已到期，切了 {MaxExpiryForces} 次汇报/放弃都没结束，交给 ICE 自己处理");
            }
            return "任务已到期，汇报没成功，交给 ICE 自己处理";
        }
        if (now < _expiryNextForce) return "任务已到期，正在汇报/结束";

        var why = timedOut == true ? "时间到了" : "采集次数用完（Depleted）";
        if (!ForceIceState("AbandonMission")) return null;
        _expiryForces++;
        _expiryNextForce = now + 20_000;
        _stallAnchorAt = 0;
        _log.Info($"[CosmicLeveling] 任务 {mission} 已到期（{why}，评价 {RankName(rank)}），" +
                  $"切到汇报/放弃：有评价就汇报，没有就放弃（第 {_expiryForces}/{MaxExpiryForces} 次）");
        return "任务已到期：" + (rank is > 0 and < 5 ? "按当前评价汇报" : "按规则结束") + "，然后接下一个";
    }

    // ---------------- ② 采集长时间没进展：有上限的恢复 ----------------
    // 「进展」= ICE 状态/任务变了、开过新的采集点、交了采集物、评价变了、人挪了 3 米以上、正在挥镐。
    // 都没有、且持续 StallMs：
    //   第 1 次：停 ICE → 清掉它缓存的站位 → 往旁边让开几米 → 6 秒后重启 ICE，让它换个方向重新靠近
    //   第 2 次：按 ① 的方式汇报/放弃这个任务，接下一个
    // 每个任务最多这两次，之后只在状态行提示，不再动手。正常采集（挥镐、换点、走路）都会刷新计时，不会被打断。
    private const long StallMs = 90_000;
    private const long HoldMs = 6_000;

    private string? CheckStall(long now, string state, uint mission) {
        if (mission != _stallMission) { _stallMission = mission; _stallRecoveries = 0; _stallAnchorAt = 0; }
        if (state != "Gather" || mission == 0) { _stallAnchorAt = 0; return null; }

        var pos = Unstuck.PlayerPos();
        var nodes = IceNodeTotal();
        var collected = IceCollected();
        var rank = IceRank() ?? 0;
        var progress = _stallAnchorAt == 0
            || state != _stallAnchorState || mission != _stallAnchorMission
            || nodes != _stallAnchorNodes || collected != _stallAnchorCollected || rank != _stallAnchorRank
            || (pos != Vector3.Zero && Vector3.Distance(pos, _stallAnchorPos) > 3f)
            || _cond[ConditionFlag.ExecutingGatheringAction];
        if (progress) {
            _stallAnchorAt = now; _stallAnchorPos = pos; _stallAnchorState = state; _stallAnchorMission = mission;
            _stallAnchorNodes = nodes; _stallAnchorCollected = collected; _stallAnchorRank = rank;
            return null;
        }

        var idle = now - _stallAnchorAt;
        if (_stallRecoveries >= 2)
            return idle > StallMs ? $"这个任务已经恢复过 2 次，仍 {idle / 1000} 秒没进展，交给 ICE" : null;
        if (idle < StallMs) return null;

        if (_stallRecoveries == 0) {
            _stallRecoveries = 1;
            _stallAnchorAt = now;   // 下一次判定从现在重新计时
            if (Unstuck.BlocksMovement(_cond)) {
                // 采集窗口开着/对话中：人走不开，这一档跳过，下一次直接按 ② 处理
                _log.Warning($"[CosmicLeveling] 任务 {mission} 采集 {idle / 1000} 秒没进展，但角色被占用走不开，先等下一次判定");
                return "采集没进展，角色被占用，稍后再处理";
            }
            try { if (_running.InvokeFunc()) _disable.InvokeAction(); } catch { }
            _resumePending = true;     // 我们主动停的，重启不计入崩溃次数
            _retryAt = 0;
            _holdUntil = now + HoldMs;
            IceStatic("ICE.Scheduler.Tasks.Task_NavmeshMove", "ResetGatherMove");
            var moved = _unstuck.StepAside("采集点交互不上，换个站位");
            _log.Warning($"[CosmicLeveling] 任务 {mission} 采集 {idle / 1000} 秒没进展（站位/交互卡住），" +
                         (moved ? "停 ICE、让开站位，6 秒后重新靠近" : "附近找不到可站的点，只重启 ICE 让它重新选站位"));
            return "采集点交互不上，换个站位重新靠近";
        }

        _stallRecoveries = 2;
        if (!ForceIceState("AbandonMission")) return null;
        _log.Warning($"[CosmicLeveling] 任务 {mission} 换站位后又 {idle / 1000} 秒没进展，" +
                     $"切到汇报/放弃（评价 {RankName(rank)}：有评价就汇报，没有就放弃）");
        return "采集一直没进展：" + (rank is > 0 and < 5 ? "按当前评价汇报" : "放弃这个任务") + "，接下一个";
    }

    private int _stallAnchorCollected = -1;

    private static string RankName(int? r) => r switch {
        1 => "铜", 2 => "银", 3 => "金", 5 => "Depleted", 0 => "无", _ => "未知",
    };

    // ---- 读/切 ICE 运行时状态（只改内存里的调度状态，不改任何配置） ----
    private bool _reflectWarned;
    private void ReflectFail(string what, Exception? ex = null) {
        if (_reflectWarned) return;
        _reflectWarned = true;
        _log.Warning($"[CosmicLeveling] 读 ICE 内部状态失败（{what}）：{ex?.Message ?? "找不到成员"}，到期/卡住检查不可用");
    }

    private bool? IceTimedOut() {
        try {
            var m = IceAsm()?.GetType("ICE.Utilities.CosmicHandler")?.GetMethod("IsMissionTimedOut", AnyFlag, Type.EmptyTypes);
            if (m == null) { ReflectFail("IsMissionTimedOut"); return null; }
            return m.Invoke(null, null) as bool?;
        } catch (Exception ex) { ReflectFail("IsMissionTimedOut", ex); return null; }
    }

    private int? IceRank() {
        try {
            var m = IceAsm()?.GetType("ICE.Scheduler.Tasks.Task_CheckScore")?.GetMethod("CurrentRank", AnyFlag, Type.EmptyTypes);
            if (m == null) { ReflectFail("CurrentRank"); return null; }
            var v = m.Invoke(null, null);
            return v == null ? null : Convert.ToInt32(v);
        } catch (Exception ex) { ReflectFail("CurrentRank", ex); return null; }
    }

    private static int IceNodeTotal() {
        try {
            var f = IceAsm()?.GetType("ICE.Utilities.Mission_Settings")?.GetField("nodeTotal", AnyFlag);
            return f?.GetValue(null) is int n ? n : -1;
        } catch { return -1; }
    }

    private static int IceCollected() {
        try {
            var p = IceAsm()?.GetType("ICE.Utilities.Cosmic_Helper.CosmicHelper")?.GetProperty("CurrentMissionCollectedIndividual", AnyFlag);
            var v = p?.GetValue(null);
            return v == null ? -1 : Convert.ToInt32(v);
        } catch { return -1; }
    }

    private static void IceStatic(string type, string method) {
        try { IceAsm()?.GetType(type)?.GetMethod(method, AnyFlag, Type.EmptyTypes)?.Invoke(null, null); } catch { }
    }

    // 和 ICE 自己发现超时时做的一样（Task_CheckState / Task_Gather）：清掉任务队列，State 切过去，
    // 下一帧 ICE 的 Tick 就会排上对应的任务。
    private bool ForceIceState(string name) {
        try {
            var asm = IceAsm();
            var stateField = asm?.GetType("ICE.Scheduler.SchedulerMain")?.GetField("State", AnyFlag);
            var p = asm?.GetType("ICE.ICE")?.GetField("P", AnyFlag)?.GetValue(null);
            var tm = p?.GetType().GetField("TaskManager", AnyFlag)?.GetValue(p);
            var abort = tm?.GetType().GetMethod("Abort", Type.EmptyTypes);
            if (stateField == null || abort == null) { ReflectFail("SchedulerMain.State / TaskManager.Abort"); return false; }
            abort.Invoke(tm, null);
            stateField.SetValue(null, Enum.Parse(stateField.FieldType, name));
            return true;
        } catch (Exception ex) { ReflectFail("切 ICE 状态", ex); return false; }
    }

    private string State() {
        try { return _state.HasFunction ? _state.InvokeFunc() : ""; } catch { return ""; }
    }

    public void Stop() {
        try {
            if (_startedHere && _disable.HasAction && _running.HasFunction && _running.InvokeFunc())
                _disable.InvokeAction();
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] stop: {ex.Message}"); }
        ClearStopAfter();
        RestoreMissions();
        Restore();
        _paused = false;
        _startedHere = false;
        Active = false;
        _restarts = 0;
        _retryAt = 0;
        _lastProgress = "";
        ResetGuards();
    }

    private void ResetGuards() {
        _expiryMission = 0; _expiryForces = 0; _expiryNextForce = 0; _expiryBusySince = 0;
        _stallAnchorAt = 0; _stallAnchorPos = Vector3.Zero; _stallAnchorState = "";
        _stallAnchorMission = 0; _stallAnchorNodes = -1; _stallAnchorRank = 0; _stallAnchorCollected = -1;
        _expiredSince = 0; _expiryGaveUpLogged = false;
        _stallRecoveries = 0; _stallMission = 0; _holdUntil = 0;
    }

    // ---------------- 诊断：只写日志，不改变行为 ----------------
    private static readonly BindingFlags AnyFlag =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private static Assembly? IceAsm() =>
        AppDomain.CurrentDomain.GetAssemblies().LastOrDefault(a => a.GetName().Name == "ICE");

    // ICE 自己有内存日志（IceLogging.LogSystem.Logs），停下时导出来就知道它为什么退出
    private void DumpIceLogs() {
        try {
            var t = IceAsm()?.GetType("ICE.Utilities.Cosmic_Helper.IceLogging+LogSystem");
            var logs = t?.GetProperty("Logs", AnyFlag)?.GetValue(null) as System.Collections.IEnumerable;
            if (logs == null) { _log.Warning("[CosmicLeveling] 读不到 ICE 日志"); return; }
            var list = logs.Cast<object>().ToList();
            foreach (var e in list.Skip(Math.Max(0, list.Count - 40))) {
                var lv = e.GetType().GetProperty("Level")?.GetValue(e)?.ToString();
                var msg = e.GetType().GetProperty("Message")?.GetValue(e)?.ToString();
                var cat = e.GetType().GetProperty("Category")?.GetValue(e)?.ToString();
                var cnt = e.GetType().GetProperty("Count")?.GetValue(e);
                _log.Info($"[ICE.log] {lv} {(cat is { Length: > 0 } ? cat + " " : "")}{msg}"
                        + (Convert.ToInt32(cnt) > 1 ? $" ×{cnt}" : ""));
            }
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] dump ICE log: {ex.Message}"); }
    }

    // 本星球、本职业：练级模式能挑到几个；标准模式最高档能接哪些（只看等级够、非红警/非限时）
    private (int Quick, List<uint> Standard)? MissionInfo() {
        var asm = IceAsm();
        if (asm == null) return null;
        var dict = asm.GetType("ICE.Utilities.Cosmic_Helper.CosmicHelper")
            ?.GetField("SheetMissionDict", AnyFlag)?.GetValue(null) as System.Collections.IDictionary;
        if (dict == null) return null;
        var lists = asm.GetType("ICE.Utilities.Cosmic_Helper.CosmicMissionLists");
        var quickSet = (lists?.GetProperty("QuickLevelList", AnyFlag)?.GetValue(null) as System.Collections.IEnumerable)
            ?.Cast<object>().Select(Convert.ToUInt32).ToHashSet() ?? [];

        var job = _player.ClassJob.RowId;
        var lv = _player.Level;
        var terr = _client.TerritoryType;
        var bucket = lv >= 90 ? 90u : lv >= 50 ? 50u : 10u;

        var quick = 0;
        var viable = new List<(uint Id, uint Lv)>();
        foreach (System.Collections.DictionaryEntry de in dict) {
            var o = de.Value!;
            if (Convert.ToUInt32(o.GetType().GetProperty("TerritoryId")!.GetValue(o)) != terr) continue;
            var jobs = (o.GetType().GetProperty("Jobs")!.GetValue(o) as System.Collections.IEnumerable)?
                .Cast<object>().Select(Convert.ToUInt32) ?? [];
            if (!jobs.Contains(job)) continue;
            var id = Convert.ToUInt32(de.Key);
            var mlv = Convert.ToUInt32(o.GetType().GetProperty("Level")!.GetValue(o));
            bool Flag(string n) => o.GetType().GetProperty(n)?.GetValue(o) is true;
            if (quickSet.Contains(id) && mlv == bucket) quick++;
            if (mlv <= lv && !Flag("IsCritical") && !Flag("IsProvisional"))
                viable.Add((id, mlv));
        }
        var std = new List<uint>();
        if (viable.Count > 0) {
            var max = viable.Max(x => x.Lv);
            std = viable.Where(x => x.Lv == max).Select(x => x.Id).ToList();
        }
        return (quick, std);
    }

    // 当前星球/职业在 ICE 的练级任务表和标准任务表里各有几个任务
    private void Diagnose() {
        try {
            var asm = IceAsm();
            if (asm == null) { _log.Warning("[CosmicLeveling] ICE 程序集不在"); return; }
            var helper = asm.GetType("ICE.Utilities.Cosmic_Helper.CosmicHelper");
            var dict = helper?.GetField("SheetMissionDict", AnyFlag)?.GetValue(null) as System.Collections.IDictionary;
            var lists = asm.GetType("ICE.Utilities.Cosmic_Helper.CosmicMissionLists");
            var quick = (lists?.GetProperty("QuickLevelList", AnyFlag)?.GetValue(null) as System.Collections.IEnumerable)
                ?.Cast<object>().Select(Convert.ToUInt32).ToHashSet() ?? [];

            var ph = asm.GetType("ICE.Utilities.PlayerHelper");
            var inCosmic = ph?.GetMethod("IsInCosmicZone", AnyFlag)?.Invoke(null, null);
            var job = _player.ClassJob.RowId;
            var lv = _player.Level;
            var terr = _client.TerritoryType;
            var bucket = lv >= 90 ? 90u : lv >= 50 ? 50u : 10u;

            _log.Info($"[CosmicLeveling] 诊断：区域 {terr} · 职业 {job} Lv{lv} · 练级档 {bucket} · ICE 认为在宇宙探索={inCosmic}");
            if (dict == null) { _log.Warning("[CosmicLeveling] 读不到 SheetMissionDict"); return; }
            uint T(object i) => Convert.ToUInt32(i.GetType().GetProperty("TerritoryId")!.GetValue(i));
            uint Mlv(object i) => Convert.ToUInt32(i.GetType().GetProperty("Level")!.GetValue(i));
            List<uint> Jobs(object i) => (i.GetType().GetProperty("Jobs")!.GetValue(i) as System.Collections.IEnumerable)?
                .Cast<object>().Select(Convert.ToUInt32).ToList() ?? [];

            var quickHere = 0; var stdHere = 0; var anyHere = 0;
            var names = new List<string>();
            foreach (System.Collections.DictionaryEntry de in dict) {
                var id = Convert.ToUInt32(de.Key);
                if (T(de.Value) != terr) continue;
                anyHere++;
                if (!Jobs(de.Value).Contains(job)) continue;
                if (quick.Contains(id) && Mlv(de.Value) == bucket) {
                    quickHere++;
                    if (names.Count < 5) names.Add(Convert.ToUInt32(id) + ":" + de.Value.GetType().GetProperty("Name")?.GetValue(de.Value));
                }
                if (Mlv(de.Value) <= lv) stdHere++;
            }
            _log.Info($"[CosmicLeveling] 诊断：本星球任务 {anyHere} 个；本职业练级档任务 {quickHere} 个"
                    + (names.Count > 0 ? "：" + string.Join("、", names) : "")
                    + $"；本职业可接标准任务 {stdHere} 个");
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] diagnose: {ex.Message}"); }
    }

    // -------- 兜底：练级模式挑不到任务时，改用标准模式 + 自动勾上本星球本职业的任务 --------
    // ICE 的练级模式只认它内置的 QuickLevel 任务表，且不看你勾没勾。表里没有当前职业/等级的任务时，
    // 它会直接回 Idle。标准模式则按「勾选 + 等级够」来挑，所以这里替用户把任务勾上。
    private void FallbackIfNoLevelMission() {
        try {
            var info = MissionInfo();
            if (info == null || info.Value.Quick > 0) return;
            if (info.Value.Standard.Count == 0) {
                _log.Warning("[CosmicLeveling] 练级模式和标准模式都没有可接任务");
                return;
            }
            BackupMissions();
            if (_onlyMissions.HasAction) {
                _onlyMissions.InvokeAction(new HashSet<uint>(info.Value.Standard));
                SetMode("Standard");
                _switchedToStandard = true;
                _log.Info($"[CosmicLeveling] 练级模式没任务，改用标准模式，勾选 {info.Value.Standard.Count} 个任务");
            }
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] fallback: {ex.Message}"); }
    }

    private void SetMode(string name) {
        var cfg = Config();
        var modeProp = cfg.GetType().GetProperty("SelectedMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (modeProp == null) return;
        if (_saved.Any(s => s.Prop.Name == "SelectedMode")) {
            // 已经记过原值，这里直接覆盖当前值
            modeProp.SetValue(cfg, Enum.Parse(modeProp.PropertyType, name));
        } else {
            Set(cfg, "SelectedMode", Enum.Parse(modeProp.PropertyType, name));
        }
        cfg.GetType().GetMethod("Save", Type.EmptyTypes)?.Invoke(cfg, null);
    }

    private void BackupMissions() {
        if (_missionBackup != null) return;
        _missionBackup = [];
        try {
            var cfg = Config();
            var mc = cfg.GetType().GetProperty("MissionConfig", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(cfg)
                as System.Collections.IDictionary;
            if (mc == null) return;
            foreach (System.Collections.DictionaryEntry de in mc) {
                var enabled = de.Value?.GetType().GetProperty("Enabled")?.GetValue(de.Value);
                if (enabled is true) _missionBackup.Add(Convert.ToUInt32(de.Key));
            }
            _log.Info($"[CosmicLeveling] 记住你原来勾选的 {_missionBackup.Count} 个任务，停止时恢复");
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] backup missions: {ex.Message}"); }
    }

    private void RestoreMissions() {
        if (!_switchedToStandard || _missionBackup == null) { _switchedToStandard = false; return; }
        try {
            if (_missionBackup.Count > 0) _onlyMissions.InvokeAction(_missionBackup);
            else _clearMissions.InvokeAction();
            _log.Info("[CosmicLeveling] 任务勾选已恢复");
        } catch (Exception ex) { _log.Warning($"[CosmicLeveling] restore missions: {ex.Message}"); }
        _missionBackup = null;
        _switchedToStandard = false;
    }

}
