using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System;
using System.Numerics;
using System.Linq;

namespace AutoLevel.LimitedJobs;

internal sealed class LimitedController(IDalamudPluginInterface pi, IDataManager data, IClientState client,
    IPlayerState player, ICondition condition, IObjectTable objects, IFateTable fates, IGameGui gui,
    AutoLevelConfig config, IPluginLog log, IChatGui chat, ITargetManager targets, ICommandManager commands) {
    // 只在检查设限特职或打开其面板时创建订阅，生产采集不查询战斗插件。
    private readonly Lazy<LimitedIpc> _services = new(() => new LimitedIpc(pi) {
        Commands = commands, WriteLog = msg => log.Info("[Limited] " + msg)
    });
    private LimitedIpc _ipc => _services.Value;
    private readonly LimitedGame _game = new(data, client, player, condition, objects, fates, gui, log, targets);
    private LimitedSession? _run;
    private PurchaseBudget? _budget;
    private JobContinuation? _nextJob;
    private FieldState? _preview;
    private long _tickAt, _previewAt, _savedAt;
    private readonly LevelFeedback _feedback = new();
    private (ulong Player, uint Job, bool Trial)? _request;
    private long _enableAt;
    public bool Running => _run?.Running == true || _request != null || _nextJob != null;

    private Options Settings(bool trial) => new(config.LimitedTravel, config.LimitedGear, config.BeastCapture,
        config.BeastBoards, config.UseDeepSea, config.BeastTour && config.LimitedTravel && config.BeastCapture, trial,
        config.LimitedRepair, config.LimitedThreshold,
        config.BuyEnabled(player.ClassJob.RowId == LimitedPlan.Bst) && config.LimitedGear && config.LimitedTravel,
        config.LimitedBudget, config.LimitedChocobo, config.LimitedReturn, config.BeastFateOnly, config.BeastScoutFates, config.BlueFates);

    private void SaveProgress(long now) {
        if (_run is not { } s || s.Character == 0 || s.Last.Level < 1) return;
        _savedAt = now;
        config.LimitedJobs ??= [];
        var key = $"{s.Character}-{s.Job}";
        if (s.Trial && config.LimitedJobs.TryGetValue(key, out var old) && old.ReviewAfterDeaths) return;
        if (s.SeaDisabled && !s.Trial) {
            config.BlueDeepSea = false;
            config.BlueFates = true;
        }
        config.LimitedJobs[key] = new() {
            Level = s.Last.Level, Xp = s.Last.Xp, Gained = s.TotalXp, Rounds = s.Rounds,
            ReviewAfterDeaths = s.DeathGearPending
        };
        config.Save();
    }

    private bool ReviewDue(FieldState f) =>
        config.LimitedJobs?.TryGetValue($"{f.Character}-{f.Job}", out var previous) == true &&
        previous.ReviewAfterDeaths && previous.Level == f.Level;

    private void Report(string message, bool error) {
        if (!_feedback.Set(message, error, Environment.TickCount64)) return;
        log.Info($"[Limited] {message}");
        try { chat.PrintError($"[AutoLevel] {message}"); }
        catch (Exception ex) { log.Warning($"[Limited] 无法发送聊天提示。{ex.Message}"); }
    }

    private static void DrawError(string message) {
        using (ImRaii.PushColor(ImGuiCol.Text, ImGuiColors.DalamudRed))
            ImGui.TextWrapped(message);
    }

    private void DrawResult() {
        if (_feedback.Error) DrawError(_feedback.Text);
        else if (_feedback.Text.Length > 0) ImGui.TextWrapped(_feedback.Text);
    }

    internal bool PreviewGearPending { get; private set; }

    // 重载后只读检查一次。复用正式开始的检查路径，不启动任务、移动或使用物品。
    public void CheckStart(bool busy) {
        try {
            if (Running || busy || !client.IsLoggedIn || client.IsPvP || _game.Loading ||
                condition[ConditionFlag.LoggingOut] || !LimitedPlan.Supports(player.ClassJob.RowId)) return;
            var job = player.ClassJob.RowId;
            var f = _game.Read(Environment.TickCount64, false, true);
            var settings = Settings(false);
            var issue = Blocker(job) ?? LimitedSession.StartIssue(f, settings, _game, _ipc);
            if (job == LimitedPlan.Bst)
                log.Info($"[Limited] 驯兽师 Lv{f.Level} · 背包空 {f.FreeBagSlots} 格 · FATE 空档打怪 {!config.BeastFateOnly} · 图鉴 {f.Pets} · CBT {_ipc.CbtState()} · 耐久 {f.Wear.Percent}%");
            else
                log.Info($"[Limited] 青魔 Lv{f.Level} · 装等 {f.ItemLevel} · 背包空 {f.FreeBagSlots} 格 · FATE {settings.BlueFates} · 黑风海 {settings.DeepSea} · 已装攻击 {BlueActions.Ranged(f).Name ?? "未装备"} · 公共冷却中 {f.BlueGcd} · 动作占用 {f.ActionBusy} · 主手水晶就绪 {!f.BlueEquipmentPending}");
            if (job == LimitedPlan.Blu) _game.Note(_game.BlueLoadout());
            var budget = settings.Budget == GearPolicy.Unlimited ? "不限" : settings.Budget.ToString();
            log.Info($"[Limited] 库存换装 {settings.Gear} · 应急补装 {settings.Buy} · 预算 {budget} · 待复查 {ReviewDue(f)}");
            log.Info($"[Limited] 职业 {job} · 启动检查 {issue ?? "通过"} · Wrath {_ipc.WrathInfo} · 导航就绪 {_ipc.Available && _ipc.Ready}");
            PreviewGearPending = issue == null && !f.Dead && settings.Buy && ReviewDue(f);
        } catch (Exception ex) { log.Info($"[Limited] 暂无法预检。{ex.Message}"); }
    }

    // 首次解析商店候选与插件启动检查分帧执行，预检不启动 GBR，不下单。
    internal void PreviewDeathGear(bool busy) {
        PreviewGearPending = false;
        try {
            if (Running || busy || !client.IsLoggedIn || client.IsPvP || _game.Loading ||
                condition[ConditionFlag.LoggingOut] || !LimitedPlan.Supports(player.ClassJob.RowId)) return;
            var f = _game.Read(Environment.TickCount64, false, true);
            var settings = Settings(false);
            if (!settings.Buy || !ReviewDue(f) || f.Dead || f.Combat || f.Busy || f.Bound) return;
            var plan = _game.Quote(f.Job, f.Level, afterDeaths:true);
            var preview = plan.Check(f.Wear.Gil, new PurchaseBudget(settings.Budget).Left) ??
                (plan.Lines.Length == 0 ? "暂无采购候选" : $"候选 {plan.Lines[0].Offer.Name} · {plan.Price} 金币");
            log.Info($"[Limited] 装备只读预检 · {preview} · 未下单，开始后先换库存再核对");
        } catch (Exception ex) { log.Info($"[Limited] 暂无法预检装备。{ex.Message}"); }
    }

    public void RequestStart(bool trial = false) {
        if (Running) return;
        if (!client.IsLoggedIn || _game.Loading || !LimitedPlan.Supports(player.ClassJob.RowId)) {
            Report("请先切换到驯兽师或青魔法师", true);
            return;
        }
        _enableAt = 0;
        _budget = new(config.LimitedBudget);
        _request = (player.ContentId, player.ClassJob.RowId, trial);
    }

    // 仅响应玩家明确开始。按需临时加载本机已登记的 BossMod，不改卫月配置或插件集合。
    private bool AwaitBossMod(long now) {
        if (_request is not { } request || _ipc.Linked || _run != null) return false;
        if (_enableAt == 0) {
            if (request.Player != player.ContentId || request.Job != player.ClassJob.RowId ||
                !pi.InstalledPlugins.Any(p => p.InternalName == "BossMod" && !p.IsLoaded) ||
                !commands.Commands.ContainsKey("/xlenableplugintemp")) return false;
            if (LimitedSession.StartIssue(_game.Read(now,false,true),Settings(request.Trial),_game,_ipc) != null)
                return false;
            _enableAt = now;
            if (!commands.ProcessCommand("/xlenableplugintemp \"BossMod\"")) return false;
            log.Info("[Limited] 已请求本次临时加载 BossMod");
            _feedback.Set("正在临时加载 BossMod",false,now);
        }
        if (now - _enableAt < 20000) return true;
        Stop("BossMod 加载超时，请检查卫月插件状态");
        return true;
    }

    private string? Blocker(uint job) {
        if (!_ipc.Available) return "请启用支持可取消寻路的 vnavmesh";
        if (_ipc.Conflict(job, _run?.OnBoard == true, _run?.Servicing == true) is { } reason) return reason;
        if (_run == null && _nextJob == null && _ipc.Rotation.CbtOccupied())
            return "CBT 正在执行其他任务，未接管";
        if (_run == null && _nextJob == null && !_game.Compatible(job)) return "客户端职业或技能数据不匹配，未启动";
        return null;
    }

    public void Stop(string why, bool error = true) {
        _request = null;
        _nextJob = null;
        _run?.Stop(why);
        Report(_run?.Status ?? why, error);
        SaveProgress(Environment.TickCount64);
        _run = null;
        _preview = null;
        _previewAt = 0;
        _game.ResetGear();
    }

    public bool AwaitingSet => _nextJob?.Requested == true;

    public bool ContinueAfterWeaponWarning(string why) {
        // 只处理本次已经发出换装的交接。旧主手位置不明时不再挪物品，按实际职业和装备继续核对。
        if (_nextJob is not { Requested:true }) return false;
        Report($"{why}。已停止移动旧武器，继续核对青魔套装", true);
        return true;
    }

    public bool Cleaning => _game.Cleaning;
    public void Update(bool busy) {
        if (Cleaning) _game.ClearFinished(Environment.TickCount64);
        if (!Running) return;
        var now = Environment.TickCount64;
        try {
            // 离场、换职业、死亡或过图时先撤下本场 CBT，不能等它自行去找下一场。
            if (_run is { CbtEvent: > 0 } session &&
                (busy || !client.IsLoggedIn || condition[ConditionFlag.LoggingOut] ||
                    player.ClassJob.RowId != session.Job || !_game.StillInFate(session.CbtEvent)))
                session.LeaveCbtEvent();
            if (now < _tickAt) return;
            _tickAt = now + 220;
            if (!client.IsLoggedIn || condition[ConditionFlag.LoggingOut]) { Stop("已登出", error: false); return; }
            if (busy) { Stop("请先停止当前的生产或采集"); return; }
            if (_game.Loading) {
                if (_run is { } loading) {
                    loading.Loading(now);
                    if (!loading.Running) Stop(loading.Status);
                } else if (_nextJob == null) Stop("切换地图后再开始");
                return;
            }
            if (client.IsPvP) { Stop("对战区域不可用"); return; }
            var job = player.ClassJob.RowId;
            if (!LimitedPlan.Supports(job) || _run != null && (_run.Character != player.ContentId || _run.Job != job)) {
                Stop("已切换角色或职业"); return;
            }
            if (_nextJob != null) {
                var frame = _game.Read(now, false, true);
                if (!frame.Dead && frame.Hp > 0) {
                    if (_ipc.Walking || _ipc.Busy) return;
                    if (Blocker(job) is { } blocked) { Stop(blocked); return; }
                }
                var result = _nextJob.Advance(frame, _game.EquipBlue);
                if (result == NextJob.End) { Stop(_nextJob.Message, error: !_nextJob.Completed); return; }
                if (result != NextJob.StartBlue) return;
                _game.Note("已确认青魔职业、主手和职业水晶，继续练级");
                _nextJob = null;
                _request = (player.ContentId, LimitedPlan.Blu, false);
                // 同一帧接回倒地保护，避免下一帧切图、受击被当作手动启动失败。
            }
            if (_ipc.Available && AwaitBossMod(now)) return;
            // 倒地期间 BossMod 可能已经撤下预设。已有会话先走国服返回点检查，
            // 复活后重新检查其他插件的控制权，再恢复导航和战斗。
            if (!(_run != null && condition[ConditionFlag.Unconscious]) && Blocker(job) is { } reason) {
                Stop(reason);
                return;
            }
            if (_request is { } pending) {
                _request = null;
                if (job != pending.Job || player.ContentId != pending.Player) { Stop("角色或职业已切换"); return; }
                _game.ResetGear();
                var start = _game.Read(now, false);
                if (job == LimitedPlan.Blu && !start.Dead) _game.Note(_game.BlueLoadout());
                _run = new(_game, _ipc, _ipc, start, Settings(pending.Trial), _budget);
                if (ReviewDue(start)) _run.QueueDeathReview(start);
                _feedback.Clear();
                _savedAt = now;
            } else if (_run != null) {
                bool waiting = _run.NeedsAttention, review = _run.DeathGearPending, seaOff = _run.SeaDisabled;
                _run.Tick(_game.Read(now, _run.OnBoard));
                if (review != _run.DeathGearPending || seaOff != _run.SeaDisabled) SaveProgress(now);
                if (!waiting && _run.NeedsAttention) Report(_run.Status, true);
                else if (waiting && !_run.NeedsAttention) _feedback.Clear();
            }
            if (_run is { Running:false } ended) {
                Stop(ended.Status, error: !ended.Completed);
                if (JobContinuation.ShouldSwitch(ended.Job, ended.Capped, ended.Trial, config.BeastThenBlue))
                    _nextJob = new(ended.Character, now, _game, config.LimitedReturn, config.LimitedChocobo);
            }
            else if (now - _savedAt > 60000) SaveProgress(now);
        } catch (Exception ex) {
            log.Warning($"[Limited] 已停止。{ex}");
            Stop("读取游戏状态或插件接口失败，请查看卫月日志");
        }
    }

    private static bool Toggle(string label, bool value, Action<bool> save) {
        if (!ImGui.Checkbox(label, ref value)) return false;
        save(value);
        return true;
    }

    public void Draw(uint job, bool busy) {
        var now = Environment.TickCount64;
        try {
            if (_game.Loading || !LimitedPlan.Supports(job)) {
                ImGui.TextDisabled("等待读取角色信息");
                if (Running && ImGui.Button("停止练级##limitedWait")) Stop("已手动停止", error: false);
                return;
            }
            if (_preview == null || _preview.Character != player.ContentId || _preview.Job != job || now >= _previewAt) {
                if (_preview != null && (_preview.Job != job || _preview.Character != player.ContentId)) _feedback.Clear();
                _previewAt = now + 1500;
                _preview = _game.Read(now, _run?.OnBoard == true, true);
            }
            var f = _preview;
            bool bst = job == LimitedPlan.Bst;
            var cap = LimitedPlan.Cap(job);
            var xpNext = _game.XpToNext(f.Level);
            var name = bst ? "驯兽师" : "青魔法师";
            ImGui.TextColored(ImGuiColors.ParsedGold, $"{name}   Lv{f.Level} / {cap}   ·   装等 {f.ItemLevel}");
            if (f.Level < cap && xpNext > 0)
                ImGui.ProgressBar(Math.Clamp(f.Progress.Xp / (float)xpNext, 0, 1), new Vector2(-1,20),
                    $"{f.Progress.Xp:N0} / {xpNext:N0}");
            if (!Running && f.Level >= cap) {
                ImGui.TextColored(ImGuiColors.HealerGreen, $"已到 {cap} 级");
                DrawResult();
                return;
            }

            bool deep = !bst && (_run?.DeepRoute(f) ?? LimitedPlan.DeepSea(f.Level, config.UseDeepSea, !ReviewDue(f)));
            var camp = bst
                ? _run?.BeastDestination(f) ?? LimitedPlan.FateCamp(f.Level)
                : deep ? LimitedPlan.Tempest : _run?.BlueDestination(f) ??
                    (config.BlueFates ? ReviewDue(f) && f.Level >= 52 ? LimitedPlan.BlueOtherCamp(f.Level) :
                        LimitedPlan.BlueFateCamp(f.Level) : LimitedPlan.BlueCamp(f.Level));
            string mode = bst ? (_ipc.CbtActive ? "CBT 正在打临危受命" : config.BeastFateOnly ? "临危受命 · 不刷野怪" : "优先 FATE · 空档打怪")
                : deep ? "催眠水蛭，牵引冰海天使" : config.BlueFates || _run?.SeaDisabled == true ?
                    "优先适级 FATE · 空档打怪" : "自动战斗 · 普通怪";
            ImGui.TextWrapped($"{mode} · {camp.Label}");
            if (f.Wear.Raw >= 0) {
                var repair = $"{f.Wear.Slot}耐久最低 {f.Wear.Percent}%   ·   NPC 修理约 {f.Wear.Estimated:N0} 金币";
                if (f.Wear.Low(config.LimitedThreshold)) ImGui.TextColored(ImGuiColors.DalamudOrange, repair);
                else ImGui.TextDisabled(repair);
                if (_run?.BeforeRepair is { } left && !f.Wear.Low(config.LimitedThreshold))
                    ImGui.TextDisabled($"按本次损耗估算，约 {left} 轮到修理阈值");
                if (bst && GearPolicy.WeaponHint(f.Level, f.Wear.WeaponLevel) is { } hint)
                    ImGui.TextWrapped(hint);
            }
            ImGui.Separator();
            var running = Running;
            using (ImRaii.PushColor(ImGuiCol.Button, running ? new Vector4(.72f,.16f,.12f,1) : new Vector4(.12f,.52f,.31f,1))) {
                using (ImRaii.Disabled(!running && (busy || f.Level < 1 || f.Level >= cap)))
                    if (ImGui.Button(running ? "停止练级##limited" : $"一键练到 {cap}##limited",
                        new Vector2(running ? -1 : Math.Max(100,ImGui.GetContentRegionAvail().X-115),40))) {
                        if (running) Stop("已手动停止", error: false);
                        else RequestStart();
                    }
            }
            if (!running) {
                ImGui.SameLine();
                using (ImRaii.Disabled(busy || f.Level < 1 || f.Level >= cap))
                    if (ImGui.Button("只试一轮##limitedTrial",new Vector2(-1,40))) RequestStart(trial:true);
            }

            if (_nextJob != null) ImGui.TextWrapped(_nextJob.Message);
            else if (_run is { } active) {
                if (active.NeedsAttention) DrawError(active.Status);
                else ImGui.TextWrapped(active.Status);
                if (active.Detail.Length != 0) ImGui.TextWrapped(active.Detail);
                ImGui.TextDisabled($"{active.Rounds} 轮   +{active.TotalXp:N0} 经验   ·   {active.XpPerMinute(now):N0}/分钟");
            } else {
                if (_feedback.Error) DrawResult();
                else if (busy) DrawError("请先停止原来的生产或采集");
                else if (_feedback.Text.Length > 0) DrawResult();
                else if (!_ipc.Available) DrawError("需要 vnavmesh");
                else if (!config.LimitedTravel && f.Zone != camp.Territory) DrawError($"请先到{camp.Name}，或开启跨图传送");
                if (ReviewDue(f) && config.LimitedGear) ImGui.TextDisabled("上次连续倒地，正式开始时先检查装备");
                if (config.LimitedJobs != null && config.LimitedJobs.TryGetValue($"{f.Character}-{job}",out var old))
                    ImGui.TextDisabled($"上次 Lv{old.Level} · {old.Rounds} 轮 · +{old.Gained:N0} 经验");
            }

            ImGui.Separator();
            using (ImRaii.Disabled(Running)) {
                var changed = Toggle("跨图使用传送（消耗金币）", config.LimitedTravel, v => {
                    config.LimitedTravel = v;
                    if (!v) config.BeastBuy = config.LimitedBuy = false;
                });
                changed |= Toggle("卡住或倒地后返回并继续练级", config.LimitedReturn, v => config.LimitedReturn = v);
                changed |= Toggle("自动陆行鸟（自由战术、自动续时）", config.LimitedChocobo, v => config.LimitedChocobo = v);
                if (config.LimitedChocobo) {
                    if (f.Companion && float.IsFinite(f.CompanionSeconds)) {
                        int left = (int)MathF.Ceiling(f.CompanionSeconds);
                        ImGui.TextDisabled($"搭档剩余 {left/60:00}:{left%60:00}");
                    }
                    else ImGui.TextDisabled("使用背包里的基萨尔野菜，切青魔和去黑风海前收回");
                }
                changed |= Toggle("优先穿已有装备", config.LimitedGear, v => {
                    config.LimitedGear = v;
                    if (!v) config.BeastBuy = config.LimitedBuy = false;
                });
                changed |= Toggle("自动修理（优先暗物质）", config.LimitedRepair, v => config.LimitedRepair = v);
                int threshold = Math.Clamp(config.LimitedThreshold,10,80);
                ImGui.SetNextItemWidth(145);
                if (ImGui.SliderInt("最低耐久##limitedWear", ref threshold, 10, 80, "%d%%")) {
                    changed = true;
                    config.LimitedThreshold = Math.Clamp(threshold,10,80);
                }
                if (!config.LimitedRepair) ImGui.TextDisabled("达到阈值时暂停练级");
                using (ImRaii.Disabled(!config.LimitedTravel))
                    changed |= Toggle("两次倒地或连续两战低血量时补装", config.BuyEnabled(bst), v => {
                        if (bst) config.BeastBuy = v;
                        else config.LimitedBuy = v;
                        if (v) config.LimitedGear = true;
                    });
                if (config.BuyEnabled(bst) && config.LimitedTravel && config.LimitedGear) {
                    int budget = config.LimitedBudget;
                    ImGui.SetNextItemWidth(166);
                    if (ImGui.InputInt("买装预算（-1 不限）##limitedBudget",ref budget,50,100)) {
                        changed = true;
                        config.LimitedBudget = Math.Max(GearPolicy.Unlimited, budget);
                    }
                    ImGui.TextDisabled("优先用库存，每职业最多买一件，预留 3,000 金币");
                }
                if (bst) {
                    using (ImRaii.Disabled(!config.LimitedTravel))
                        changed |= Toggle("自动换图找适级 FATE", config.BeastScoutFates, v => config.BeastScoutFates = v);
                    changed |= Toggle("没有适级 FATE 时打怪", !config.BeastFateOnly, v => config.BeastFateOnly = !v);
                    using (ImRaii.Disabled(config.BeastFateOnly)) {
                        changed |= Toggle("顺路捕获未收录的魔兽", config.BeastCapture, v => config.BeastCapture = v);
                        using (ImRaii.Disabled(!config.LimitedTravel || !config.BeastCapture))
                            changed |= Toggle("跨图补图鉴至 20 种", config.BeastTour, v => config.BeastTour = v);
                    }
                    changed |= Toggle("允许 AD 试打已解锁的奇盘", config.BeastBoards, v => config.BeastBoards = v);
                    changed |= Toggle("满 50 级后切青魔练到 80（需套装）", config.BeastThenBlue, v => config.BeastThenBlue = v);
                }
                if (!bst || config.BeastThenBlue) {
                    changed |= Toggle("青魔优先适级 FATE，空档打怪", config.BlueFates, v => {
                        config.BlueFates = v;
                        config.BlueDeepSea = false;
                    });
                    changed |= Toggle("青魔试走黑风海（倒地后换线路）", config.UseDeepSea, v => {
                        config.BlueDeepSea = v;
                        config.BlueFates = !v;
                    });
                    if (config.UseDeepSea)
                        ImGui.TextColored(ImGuiColors.DalamudOrange, "10 级起引 79 级怪，有倒地风险");
                }
                if (changed) config.Save();
            }
            if (_run is { } current && config.BuyEnabled(bst) && !current.Trial)
                ImGui.TextDisabled(config.LimitedBudget == GearPolicy.Unlimited ? "买装预算不限，传送和修理另计" :
                    $"本次剩余买装额度 {current.Remaining:N0} 金币");
            if (config.BuyEnabled(bst) || config.LimitedRepair) ImGui.TextDisabled("试跑不购买、不修理");
            ImGui.Separator();
            if (bst && _run?.OnBoard != true) {
                if (f.Pets >= 0) ImGui.TextDisabled($"魔兽图鉴 {f.Pets}/50");
                if (config.BeastBoards) {
                    void Row(Board b, bool unlocked) {
                        var why = b.Missing(f.Level, f.ItemLevel, f.Pets, unlocked);
                        if (why == null && !_ipc.HasBoard(b.Territory)) why = "请启用 AD 和对应路径";
                        if (why == null && f.Zone != 148 && (!config.LimitedTravel || !_game.Unlocked(3))) why = "请先到中央林区";
                        ImGui.TextDisabled($"{b.Name} · {why ?? "可用"}");
                    }
                    Row(Board.First,f.CanFirst);
                    Row(Board.Second,f.CanSecond);
                }
            } else if (!bst) {
                if (!f.Dead && (deep ? !f.Water && !f.Sardine : BlueActions.Ranged(f).Id == 0))
                    DrawError(deep ? "请设置水炮或投掷沙丁鱼" : "请装备一种可持续攻击的青魔法，例如水炮");
                if (deep) {
                    ImGui.TextColored(ImGuiColors.DalamudOrange, config.LimitedChocobo
                        ? "黑风海会自动收回陆行鸟，请关闭自动输出" : "黑风海请先收回陆行鸟并关闭自动输出");
                    ImGui.TextDisabled(f.Sardine ? "引怪技能 · 投掷沙丁鱼" : "引怪技能 · 水炮");
                    if (f.Zone != LimitedPlan.Tempest.Territory && !_game.Unlocked(LimitedPlan.Tempest.Aetheryte))
                        ImGui.TextDisabled("鳍人潮池未解锁，改走适级 FATE 和普通怪");
                }
            }
        } catch (Exception ex) {
            if (Running) Stop("界面状态异常，已停止");
            DrawError($"暂时无法读取状态 · {ex.Message}");
        }
    }
}
