using System;
using System.Collections.Generic;
using System.Text;

namespace SurvivalLog.ExploreLoot;

internal sealed class LootSnapshot
{
    public List<GameCore.HotUpdate.Battle.Logic.DropItem> Drops;
    public List<GameCore.HotUpdate.Battle.Logic.Furniture> Boxes;
    public List<GameCore.HotUpdate.Battle.Logic.Furniture> Demolishable;
    public List<GameCore.HotUpdate.Battle.Logic.Furniture> PickupOnly;
    public List<GameCore.HotUpdate.Battle.Logic.Furniture> Stories;
    public int FurnCount;
    public int ItemCount;
    public int LockedCount;
    public int LockedSkipped;
}

internal static class LootScanner
{
    internal const int PickupFuncId = 1765;
    internal const int DemolishEffectConfigId = 199;

    internal static LootSnapshot Scan(LootContext ctx)
    {
        var snap = new LootSnapshot
        {
            Drops = new List<GameCore.HotUpdate.Battle.Logic.DropItem>(),
            Boxes = new List<GameCore.HotUpdate.Battle.Logic.Furniture>(),
            Demolishable = new List<GameCore.HotUpdate.Battle.Logic.Furniture>(),
            PickupOnly = new List<GameCore.HotUpdate.Battle.Logic.Furniture>(),
            Stories = new List<GameCore.HotUpdate.Battle.Logic.Furniture>(),
        };
        LootCensus.Begin(ctx.MapId);
        try { CollectDrops(ctx, snap.Drops); } catch { }
        try { CollectFurniture(ctx, snap); } catch { }
        LootCensus.Flush(Describe(ctx, snap));
        return snap;
    }

    private static void CollectDrops(LootContext ctx, List<GameCore.HotUpdate.Battle.Logic.DropItem> drops)
    {
        Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.DropItem> all = null;
        try { all = ctx.Dim?._dropItems; } catch { }
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            GameCore.HotUpdate.Battle.Logic.DropItem d = null;
            try { d = all[i]; } catch { continue; }
            if (d == null) continue;
            try
            {
                if (!d.HasItem || !LootContextResolver.InFloorScope(ctx, d.MapConfigId)) continue;
            }
            catch { continue; }
            drops.Add(d);
        }
    }

    private static void CollectFurniture(LootContext ctx, LootSnapshot snap)
    {
        Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.BaseAgent> list = null;
        try { list = ctx.Am?.agentList; } catch { }
        if (list == null) return;
        var dict = LootContextResolver.FurnitureDict();

        for (int i = 0; i < list.Count; i++)
        {
            GameCore.HotUpdate.Battle.Logic.Furniture furn = null;
            try { furn = list[i]?.TryCast<GameCore.HotUpdate.Battle.Logic.Furniture>(); } catch { }
            if (furn == null) continue;

            long ownerId = 0;
            int cfgId = 0, furnMap = 0;
            try { ownerId = furn.InstanceId; cfgId = furn.AgentConfigId; furnMap = furn.MapConfigId; } catch { continue; }
            if (ownerId == 0) continue;
            if (!LootContextResolver.InFloorScope(ctx, furnMap))
            {
                LootCensus.Note("范围外", "map" + furnMap, 0);
                continue;
            }

            GameCore.HotUpdate.Config_Furniture cfg = null;
            try { dict?.TryGetValue(cfgId, out cfg); } catch { }
            if (cfg == null) continue;
            if (IsExcluded(furn, cfg, ctx.Cm))
            {
                int bag = 0;
                try { if (cfg.BagId > 0) bag = ItemIds(ctx.Im, ownerId).Count; } catch { }
                LootCensus.Note("排除", cfg.Name_Local, bag);
                continue;
            }

            snap.FurnCount++;
            try
            {
                if (cfg.BagId > 0)
                {
                    int n = ItemIds(ctx.Im, ownerId).Count;
                    if (n > 0)
                    {
                        if (SkipLockedBox(furn, cfg, ctx.Cm))
                        {
                            snap.LockedSkipped++;
                            LootCensus.Note("跳过", cfg.Name_Local, n);
                        }
                        else
                        {
                            snap.ItemCount += n;
                            snap.Boxes.Add(furn);
                            if (furn.IsBagLocked) snap.LockedCount++;
                            LootCensus.Note("容器", cfg.Name_Local, n);
                        }
                    }
                    else LootCensus.Note("空容器", cfg.Name_Local, 0);
                }
            }
            catch { }
            if (cfg.BagId <= 0) LootCensus.Note("非容器", cfg.Name_Local, 0);
            if (ExploreLootPlugin.DemolishFurniture.Value && HasDemolishOp(cfg, ctx.Cm)) snap.Demolishable.Add(furn);
            if (IsPickupOnly(cfg)) snap.PickupOnly.Add(furn);
            if (cfg.Story > 0 && ExploreLootPlugin.AutoStory.Value) snap.Stories.Add(furn);
        }
    }

    internal static bool SkipLockedBox(GameCore.HotUpdate.Battle.Logic.Furniture f, GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm)
    {
        bool keepLock = !ExploreLootPlugin.OpenLocked.Value, keepPry = !ExploreLootPlugin.OpenPried.Value;
        if (!keepLock && !keepPry) return false;
        try { if (!f.IsBagLocked) return false; } catch { return false; }
        Il2CppSystem.Collections.Generic.List<int> funcs = cfg?.FurnitureFunc;
        if (funcs == null || cm == null) return false;
        for (int k = 0; k < funcs.Count; k++)
        {
            int id = 0;
            try { id = funcs[k]; } catch { }
            if (id <= 0) continue;
            try
            {
                string name = cm.Get_Config_FurnitureFunc(id)?.BtnName_Local;
                if (string.IsNullOrEmpty(name)) continue;
                if (keepPry && name.Contains("撬")) return true;
                if (keepLock && name.Contains("解锁")) return true;
            }
            catch { }
        }
        return false;
    }

    internal static bool IsExcluded(GameCore.HotUpdate.Battle.Logic.Furniture f, GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm)
    {
        try { if (f.InstanceId == GameCore.HotUpdate.VehicleConfig.TrunkOwnerId) return true; } catch { }
        return HasFuncType(cfg, cm, 7) || HasFuncType(cfg, cm, 8) || HasFuncType(cfg, cm, 9);
    }

    private static bool HasFuncType(GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm, int funcType)
    {
        Il2CppSystem.Collections.Generic.List<int> funcs = cfg?.FurnitureFunc;
        if (funcs == null || cm == null) return false;
        for (int k = 0; k < funcs.Count; k++)
        {
            int id = 0;
            try { id = funcs[k]; } catch { }
            if (id <= 0) continue;
            try
            {
                var ff = cm.Get_Config_FurnitureFunc(id);
                if (ff != null && ff.FuncType == funcType) return true;
            }
            catch { }
        }
        return false;
    }

    internal static bool HasDemolishOp(GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm)
    {
        if (cfg == null || cm == null) return false;
        try
        {
            var removeFunc = cfg.RemoveFunc;
            if (removeFunc != null && removeFunc.Count > 0) return true;
        }
        catch { }

        Il2CppSystem.Collections.Generic.List<int> funcs = cfg.FurnitureFunc;
        if (funcs == null) return false;
        for (int k = 0; k < funcs.Count; k++)
        {
            int id = 0;
            try { id = funcs[k]; } catch { }
            if (id <= 0) continue;
            try
            {
                var actions = cm.Get_Config_FurnitureFunc(id)?.ActionIds;
                if (actions == null) continue;
                for (int a = 0; a < actions.Count; a++)
                {
                    int actionId = 0;
                    try { actionId = actions[a]; } catch { }
                    if (actionId <= 0) continue;
                    if (cm.Get_Config_Action(actionId)?.EffectConfigID == DemolishEffectConfigId) return true;
                }
            }
            catch { }
        }
        return false;
    }

    internal static bool IsPickupOnly(GameCore.HotUpdate.Config_Furniture cfg)
    {
        Il2CppSystem.Collections.Generic.List<int> funcs = cfg?.FurnitureFunc;
        if (funcs == null) return false;
        for (int k = 0; k < funcs.Count; k++)
        {
            int id = 0;
            try { id = funcs[k]; } catch { }
            if (id == PickupFuncId) return true;
        }
        return false;
    }

    internal static string Describe(LootContext ctx, LootSnapshot snap)
    {
        var sb = new StringBuilder();
        try
        {
            var all = ctx.Dim?._dropItems;
            int total = 0, withItem = 0, inScope = 0;
            var maps = new StringBuilder();
            if (all != null)
            {
                for (int i = 0; i < all.Count; i++)
                {
                    GameCore.HotUpdate.Battle.Logic.DropItem d = null;
                    try { d = all[i]; } catch { }
                    if (d == null) continue;
                    total++;
                    int dm = 0;
                    bool has = false;
                    try { dm = d.MapConfigId; has = d.HasItem; } catch { }
                    if (has) withItem++;
                    if (LootContextResolver.InFloorScope(ctx, dm)) inScope++;
                    if (maps.Length < 60 && ("|" + maps + "|").IndexOf("|" + dm + "|", StringComparison.Ordinal) < 0) maps.Append(dm).Append('|');
                }
            }
            sb.Append("drops total=").Append(total).Append(" hasItem=").Append(withItem).Append(" inScope=").Append(inScope)
                .Append(" maps=[").Append(maps.ToString().TrimEnd('|')).Append(']');
        }
        catch (Exception e) { sb.Append(" drops-error=").Append(e.Message); }
        if (snap != null)
        {
            sb.Append(" | furn inScope=").Append(snap.FurnCount).Append(" withItems=").Append(snap.Boxes.Count)
                .Append(" demolish=").Append(snap.Demolishable.Count).Append(" pickupOnly=").Append(snap.PickupOnly.Count)
                .Append(" locked=").Append(snap.LockedCount).Append(" lockedSkipped=").Append(snap.LockedSkipped);
        }
        return sb.ToString();
    }

    internal static Il2CppSystem.Collections.Generic.List<long> ItemIds(GameCore.HotUpdate.Battle.Logic.ItemManager im, long owner)
    {
        var result = new Il2CppSystem.Collections.Generic.List<long>();
        try
        {
            var list = im?.GetItemDataList(owner);
            if (list == null) return result;
            for (int i = 0; i < list.Count; i++)
            {
                GameCore.HotUpdate.Battle.Logic.ItemData it = null;
                try { it = list[i]; } catch { }
                if (it == null) continue;
                long id = 0;
                try { id = it.InstanceId; } catch { }
                if (id > 0) result.Add(id);
            }
        }
        catch { }
        return result;
    }
}
