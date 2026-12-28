using System;
using System.Collections.Generic;
using System.Text;

namespace SurvivalLog.ExploreLoot;

internal enum LootAvail { Explore, NotReady, NotPostDisaster, Home, NotExplore }

internal sealed class LootContext
{
    public GameCore.HotUpdate.Battle.Logic.BattleLogicWorld World;
    public GameCore.HotUpdate.Battle.Logic.AgentManager Am;
    public GameCore.HotUpdate.Battle.Logic.ItemManager Im;
    public GameCore.HotUpdate.Battle.Logic.DropItemManager Dim;
    public GameCore.HotUpdate.ConfigManager Cm;
    public int MapId;
    public int MapPlayer;
    public int MapShow;
    public int MapRedux;
    public long BagOwner;
    public long Trunk;
}

internal static class LootContextResolver
{
    private const int PostDisaster = 2;
    private const int ExplorePointCategory = 2;
    private static readonly Dictionary<int, bool> ExploreMapCache = new();

    internal static LootContext Resolve()
    {
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Logic.BattleLogicWorld>.IsInstanceCreated) return null;
            var world = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Logic.BattleLogicWorld>.Instance;
            var am = world?._AgentManager;
            var im = world?._ItemManager;
            var dim = world?._DropItemManager;
            if (world == null || am == null || im == null || dim == null) return null;

            var ctx = new LootContext { World = world, Am = am, Im = im, Dim = dim };
            try
            {
                if (GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.IsInstanceCreated) ctx.Cm = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance;
            }
            catch { }
            try
            {
                if (GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Show.BattleShowWorld>.IsInstanceCreated)
                    ctx.MapShow = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.Battle.Show.BattleShowWorld>.Instance?._mapConfigId ?? 0;
            }
            catch { }
            try
            {
                var role = am.GetLeadingRole();
                ctx.BagOwner = role?.InstanceId ?? 0;
                var user = role == null ? null : GameCore.HotUpdate.Battle.Logic.AgentTools.GetAgentComponent<GameCore.HotUpdate.Battle.Logic.UserComponent>(role);
                ctx.MapPlayer = user?.MapConfigId ?? 0;
            }
            catch { }
            try
            {
                long pid;
                int mapRedux;
                ReadPlayerRedux(out pid, out mapRedux);
                ctx.MapRedux = mapRedux;
            }
            catch { }
            ctx.MapId = ctx.MapPlayer > 0 ? ctx.MapPlayer : (ctx.MapShow > 0 ? ctx.MapShow : ctx.MapRedux);
            try
            {
                if (GameCore.HotUpdate.VehicleConfig.HasVehicle()) ctx.Trunk = GameCore.HotUpdate.VehicleConfig.TrunkOwnerId;
            }
            catch { }
            return ctx;
        }
        catch { return null; }
    }

    internal static LootAvail Check(LootContext ctx)
    {
        if (ctx == null) return LootAvail.NotReady;
        try
        {
            if (ctx.BagOwner == 0 || ctx.MapId == 0) return LootAvail.NotReady;
            var gtm = ctx.World?._GameTimeManager;
            if (gtm == null) return LootAvail.NotReady;
            if ((int)gtm.WorldStateType != PostDisaster) return LootAvail.NotPostDisaster;
            if (ctx.Am.IsHomeMap(ctx.MapId)) return LootAvail.Home;
            if (!IsExploreMap(ctx.MapId)) return LootAvail.NotExplore;
            return LootAvail.Explore;
        }
        catch { return LootAvail.NotReady; }
    }

    internal static bool IsExploreMap(int mapId)
    {
        if (mapId <= 0) return false;
        lock (ExploreMapCache)
        {
            if (ExploreMapCache.TryGetValue(mapId, out bool cached)) return cached;
        }
        bool result;
        try
        {
            GameCore.HotUpdate.ConfigManager cm = null;
            if (GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.IsInstanceCreated)
                cm = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance;
            int hub = cm?.GetFloorGroupHub(mapId) ?? 0;
            if (IsVisitMap(mapId) || (hub > 0 && IsVisitMap(hub)))
            {
                result = false;
            }
            else
            {
                result = cm?.Get_Config_MapPoint(hub > 0 ? hub : mapId)?.PointCategory == ExplorePointCategory;
            }
        }
        catch { return false; }
        lock (ExploreMapCache) ExploreMapCache[mapId] = result;
        return result;
    }

    private static bool IsVisitMap(int mapId)
    {
        try { return GameCore.HotUpdate.LineEnding.CatExploreEntryRule.IsVisitMap(mapId); }
        catch { return false; }
    }

    internal static bool InFloorScope(LootContext ctx, int mapId)
    {
        if (ctx == null || mapId <= 0 || ctx.MapId <= 0) return false;
        if (ctx.Cm == null) return mapId == ctx.MapId;
        try { return ctx.Cm.IsSameFloorScope(ctx.MapId, mapId); }
        catch { return mapId == ctx.MapId; }
    }

    internal static string Describe(LootContext ctx)
    {
        if (ctx == null) return "ctx=null";
        var sb = new StringBuilder();
        try
        {
            int ws = -1;
            try { ws = (int)ctx.World._GameTimeManager.WorldStateType; } catch { }
            sb.Append("map=").Append(ctx.MapId).Append("(player=").Append(ctx.MapPlayer).Append(",show=").Append(ctx.MapShow).Append(",redux=").Append(ctx.MapRedux).Append(')');
            sb.Append(" ws=").Append(ws);
            try { sb.Append(" home=").Append(ctx.Am.IsHomeMap(ctx.MapId)).Append(" homeId=").Append(ctx.Am.GetHomeMapId()); } catch { }
            sb.Append(" bag=").Append(ctx.BagOwner).Append(" trunk=").Append(ctx.Trunk).Append(" explore=").Append(IsExploreMap(ctx.MapId));
        }
        catch (Exception e)
        {
            sb.Append(" describe-error=").Append(e.Message);
        }
        return sb.ToString();
    }

    internal static void ReadPlayerRedux(out long playerId, out int mapId)
    {
        playerId = 0;
        mapId = 0;
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.IsInstanceCreated) return;
            var rus = GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ReduxUI.ReduxUISystem>.Instance;
            var dataTree = rus?.reduxStoreLayer?.dataTree;
            GameCore.HotUpdate.ReduxUI.BaseReduxState raw = null;
            dataTree?.TryGetValue(Il2CppInterop.Runtime.Il2CppType.From(typeof(GameCore.HotUpdate.ReduxUI.State_Data_Player)), out raw);
            var st = raw?.TryCast<GameCore.HotUpdate.ReduxUI.State_Data_Player>();
            playerId = st?.PlayerId ?? 0;
            mapId = st?.MapConfigId ?? 0;
        }
        catch { }
    }

    internal static Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_Furniture> FurnitureDict()
    {
        try
        {
            if (!GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.IsInstanceCreated) return null;
            return GameCore.HotUpdate.BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance?._Config_Furniture_Dict;
        }
        catch { return null; }
    }
}
