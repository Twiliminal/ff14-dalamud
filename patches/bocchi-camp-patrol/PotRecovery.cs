using System.Numerics;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Services.Paths;
using Dalamud.Game.ClientState.Conditions;

public static partial class EventGuide
{
    static object search;
    static Vector3 searchTarget, searchStart;
    static long sinceMove, lastSearch, waitUntil;
    static int recoveryStep;

    public static void ResetSearch()
    {
        search=null;
        waitUntil=lastSearch=sinceMove=0;
        recoveryStep=0;
    }

    // Vertical motion is not travel. Persist across individual jump attempts and
    // replacement MTR tasks, but not across a pause, zone change or new chest.
    static int SearchStep(object id, Vector3 here, Vector3 goal, long now, bool canProbe)
    {
        if (!ReferenceEquals(id,search) || Ground(searchTarget,goal)>1.5f ||
            MathF.Abs(searchTarget.Y-goal.Y)>2 || now-lastSearch>5000 || Ground(searchStart,here)>2.5f)
        {
            ResetSearch();
            search=id; searchStart=here; searchTarget=goal; sinceMove=now;
        }
        lastSearch=now;
        if (now<waitUntil) return 1;
        bool close=Ground(here,goal)<=9 && MathF.Abs(here.Y-goal.Y)<=6;
        if (now-sinceMove<(close?9000:25000)) return 0;
        sinceMove=now;
        if (recoveryStep++==0 && canProbe) {
            waitUntil=now+4200;
            return 2;
        }
        if (recoveryStep<=2) return 3;
        ResetSearch();
        return 4;
    }

    // Called only while still walking to an inferred location. The original
    // handler keeps priority for a live coffer, a new clue or an actual arrival.
    public static int SearchProgress(PotChestFarmMemory farm, MappingTheRealmTrip trip)
    {
        try {
            var me=game?.ObjectTable.LocalPlayer;
            if (me==null || me.IsDead || me.IsCasting || game.ClientState.TerritoryType!=1346 ||
                farm.Phase!=PotChestFarmPhase.SearchingCandidates || farm.Candidates.Count==0 ||
                game.Condition[ConditionFlag.InCombat] || game.Condition[ConditionFlag.BetweenAreas] ||
                game.Condition[ConditionFlag.BetweenAreas51] || game.Condition[ConditionFlag.OccupiedInQuestEvent] ||
                game.Condition[ConditionFlag.WatchingCutscene] || !maps.IsMeshReady() ||
                (maps.IsPathing() && !maps.IsPathingForCaller())) {
                ResetSearch();
                return 0;
            }
            Vector3 goal=farm.Candidates.Peek().Position;
            if (!Valid(goal) || !Valid(me.Position)) return 0;
            int result=SearchStep(farm,me.Position,goal,Environment.TickCount64,
                farm.ElixirAttempts<3 && farm.HintsApplied<10 && !game.Condition[ConditionFlag.Mounted]);
            if (result<=1) return result;
            // Cancel only the pot walk. Do not call IPathfinder.Stop or abort
            // another plugin's travel when we need to refresh an elixir hint.
            trip.Cancel();
            if (result==2) {
                game.PluginLog.Information("[寻宝] 原地未前进，在当前位置重新询问魔法罐");
                return 2;
            }
            if (result==3) {
                game.PluginLog.Information("[寻宝] 改走候选点中心");
                if (Ground(me.Position,goal)<60) trip.Go(goal,0f,null,null,false);
                return Ground(me.Position,goal)<60 ? 1 : 0;
            }
            game.PluginLog.Information("[寻宝] 本次多次无法接近，继续搜索其他候选点");
            return 4;
        } catch(Exception ex) { ResetSearch(); Warn(ex); return 0; }
    }
}
