extern alias BocchiUpstream;
using BOCCHI.Automator.Services;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.MobFarmer.Services;
using BOCCHI.Services.Shopping;
using Ocelot;
using Ocelot.Lifecycle;
using ITreasureHunter = BocchiUpstream::BOCCHI.Treasure.Services.ITreasureHunter;
using ICarrotHunter = BocchiUpstream::BOCCHI.Treasure.Services.ICarrotHunter;

// Registered on the plugin itself, before the yield (-10), activity (5) and
// farmer (10) ticks. The island clock belongs to the run, not to its workers.
public sealed class IslandSession(IAutomator auto, IMobFarmer farmer, IPotsTreasureMode pots,
    ITreasureHunter hunt, ICarrotHunter carrot, IShoppingService shop,
    AutomatorConfig settings, DalamudServices services, IPotCycleTracker potCycle) : IOnPreUpdate, IOrderedHook, IOnStop
{
    public int Order => int.MaxValue;
    AutomationMode owner;
    bool borrowedCe, withCarrots, paused, announced;

    ushort potIsland;
    ulong potPlayer;

    // The base tracker keys cycles by territory, which is reused by every
    // instance. Run before the mode checks, even on a manual or idle trip.
    void UpdatePotIsland()
    {
        var client=services.ClientState;
        var current=client.TerritoryType;
        var loggedIn=client.IsLoggedIn;
        if (current==0 && loggedIn) return; // transient island loading
        ushort island=loggedIn && current is (1252 or 1346) ? (ushort)current : (ushort)0;
        if (island==0 && potIsland==0) return;
        ulong player=island!=0 && services.PlayerState.IsLoaded ? services.PlayerState.ContentId : 0;
        if (island==potIsland && (player==0 || potPlayer==0 || player==potPlayer))
        {
            if (player!=0) potPlayer=player;
            return;
        }

        if (potIsland!=0) potCycle.Invalidate(potIsland,"left island instance");
        if (island!=0 && island!=potIsland)
            potCycle.Invalidate(island,"entering island instance");
        potIsland=island;
        potPlayer=player;
        if (island!=0)
            services.PluginLog.Information($"[IslandSession] 进入岛区 {island}，等待本轮魔法罐数据");
    }

    // Bound by the patcher to the existing, persisted global option.
    static bool Enabled(AutomatorConfig value) => false;

    AutomationMode Current()
    {
        // The underlying farmer may be suspended for a buff, a chest or a pot.
        if (farmer.Running) return AutomationMode.MobFarmer;
        if (auto.IsIllegalMode) return AutomationMode.IllegalMode;
        if (auto.IsCompletionist) return AutomationMode.Completionist;
        if (pots.Running) return AutomationMode.PotsAndTreasure;
        if (hunt.Running && !hunt.ManagedByIllegalModeFiller &&
            !hunt.ManagedByMobFarmer && !hunt.ManagedByPotsTreasure) return AutomationMode.TreasureHunt;
        if (carrot.Running) return AutomationMode.CarrotHunt;
        return AutomationMode.None;
    }

    bool UserPaused(AutomationMode mode) => mode switch
    {
        AutomationMode.PotsAndTreasure => pots.Paused,
        AutomationMode.TreasureHunt => hunt.Paused && !shop.IsActive,
        AutomationMode.CarrotHunt => carrot.Paused && !shop.IsActive,
        _ => false
    };

    void Hold(AutomationMode mode)
    {
        owner=mode;
        borrowedCe=mode==AutomationMode.IllegalMode && CampPatrol.CeOnly();
        withCarrots=mode==AutomationMode.PotsAndTreasure && pots.HuntsCarrots;
        CampPatrol.IslandHeld=true;
        services.PluginLog.Information($"[IslandSession] 到期挂起 {mode}，回刷怪={borrowedCe}");
    }

    // Run only once after arrival in the village. Retain the user's visible
    // running switch so Stop and Emergency Stop still work throughout the trip.
    void Pause()
    {
        if (paused) return;
        paused=true;
        if (shop.IsActive) shop.ForceStop();
        if (pots.ManagedByMobFarmer) pots.StopManagedFromFarmer();
        if (hunt.Running && owner!=AutomationMode.TreasureHunt) hunt.Toggle();
        if (carrot.Running && owner!=AutomationMode.CarrotHunt) carrot.Toggle();
        if (farmer.Running) farmer.SetSuspended(true);
        if (auto.IsActive) auto.SetSuspendedForTreasure(true);
        if (owner==AutomationMode.TreasureHunt) hunt.Pause();
        if (owner==AutomationMode.CarrotHunt) carrot.Pause();
    }

    void Toggle(AutomationMode mode)
    {
        switch(mode)
        {
            case AutomationMode.MobFarmer: farmer.Toggle(); break;
            case AutomationMode.IllegalMode: auto.Toggle(); break;
            case AutomationMode.Completionist: auto.ToggleCompletionist(); break;
            case AutomationMode.PotsAndTreasure: pots.Toggle(withCarrots); break;
            case AutomationMode.TreasureHunt: hunt.Toggle(); break;
            case AutomationMode.CarrotHunt: carrot.Toggle(); break;
            default: throw new InvalidOperationException("Unknown island mode");
        }
    }

    void Release()
    {
        CampPatrol.IslandHeld=false;
        owner=AutomationMode.None;
        paused=false;
        EventGuide.CancelEntry();
    }

    void Finish(bool restart)
    {
        var previous=owner;
        var next=borrowedCe ? AutomationMode.MobFarmer : previous;
        Release();
        if (previous==AutomationMode.None || Current()!=previous) return;
        // Native stop/start discards paths, targets and chest state tied to the
        // old instance, and re-reads saved settings (including gold/fixed spot).
        Toggle(previous);
        if (!restart || Current()!=AutomationMode.None) return;
        Toggle(next);
        if (Current()==next) services.PluginLog.Information($"[IslandSession] 已恢复 {next}");
        else services.ChatGui.PrintError($"[BOCCHI] 已进岛，原模式 {next} 启动失败");
    }

    void Handle(AutomationMode mode,int result)
    {
        if (result==0)
        {
            if (paused) Finish(false);
            else if (owner!=AutomationMode.None) Release();
            return;
        }
        if (result==4) { Finish(false); return; }
        if (result==3) { Finish(true); return; }
        if (owner==AutomationMode.None) Hold(mode);
        if (result==2) Pause();
    }

    public void PreUpdate()
    {
        try
        {
            if (!announced)
            {
                announced=true;
                services.PluginLog.Information($"[IslandSession] {EventGuide.Version} · 全局自动重进={Enabled(settings)}");
            }
            UpdatePotIsland();
            var mode=Current();
            if (owner!=AutomationMode.None && mode!=owner)
            {
                // A stop or a new user-selected mode invalidates the old ticket.
                Release();
                return;
            }
            bool on=mode!=AutomationMode.None && (paused || !UserPaused(mode));
            int result=EventGuide.Session(on,Enabled(settings));
            Handle(mode,result);
        }
        catch(Exception e)
        {
            Release();
            services.PluginLog.Warning("[IslandSession] 已取消本次重排 · "+e.GetBaseException().Message);
        }
    }

    public void OnStop()
    {
        EventGuide.CleanTravel();
        Release();
    }
}
