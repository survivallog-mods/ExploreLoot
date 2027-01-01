using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;

namespace SurvivalLog.ExploreLoot;

internal static class LootDemolish
{
    internal const string Reason = "exploreloot";
    private static Il2CppSystem.Func<int, int, int, int, bool> _noFail;

    internal static bool Demolish(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture f, out int matCount, out bool toTrunk)
    {
        matCount = 0;
        toTrunk = false;
        try
        {
            GameCore.HotUpdate.Config_Furniture cfg = null;
            LootContextResolver.FurnitureDict()?.TryGetValue(f.AgentConfigId, out cfg);
            if (cfg == null) return false;
            if (!GameCore.HotUpdate.Battle.Logic.AE_DisableFurniture.CanDemolish(f)) return false;

            long target = ctx.BagOwner;
            var before = Snapshot(ctx.Im, target);
            int issued = 0;
            var counts = Count(cfg.RemoveGet);
            if (counts.Count > 0)
            {
                issued = Issue(ctx, target, counts);
                if (issued < 0)
                {
                    Restore(ctx, target, before);
                    if (ctx.Trunk == 0) return false;
                    target = ctx.Trunk;
                    toTrunk = true;
                    before = Snapshot(ctx.Im, target);
                    issued = Issue(ctx, target, counts);
                    if (issued < 0)
                    {
                        Restore(ctx, target, before);
                        toTrunk = false;
                        return false;
                    }
                }
            }

            if (!TryRemove(ctx, f))
            {
                if (AgentAlive(ctx, f))
                {
                    Restore(ctx, target, before);
                    toTrunk = false;
                    return false;
                }
                matCount = issued;
                return true;
            }
            matCount = issued;
            return true;
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("LootDemolish", "LootDemolish 异常 cfg=" + f.AgentConfigId + ": " + e.Message);
            return false;
        }
    }

    private static Dictionary<int, int> Count(Il2CppSystem.Collections.Generic.List<int> mats)
    {
        var counts = new Dictionary<int, int>();
        if (mats == null) return counts;
        for (int i = 0; i < mats.Count; i++)
        {
            int id = 0;
            try { id = mats[i]; } catch { }
            if (id <= 0) continue;
            int n;
            counts.TryGetValue(id, out n);
            counts[id] = n + 1;
        }
        return counts;
    }

    private static int Issue(LootContext ctx, long target, Dictionary<int, int> counts)
    {
        int startTime = 0;
        try { startTime = ctx.World._GameTimeManager.GetTotalSeconds(); } catch { }
        int issued = 0;
        foreach (var kv in counts)
        {
            bool accepts;
            try { accepts = ctx.Im.CanBagAcceptNewItem(target, kv.Key, kv.Value); }
            catch { accepts = false; }
            if (!accepts || !Add(ctx, target, kv.Key, kv.Value, startTime)) return -1;
            issued += kv.Value;
        }
        return issued;
    }

    internal static bool RestoreSingle(LootContext ctx, long target, int cfgId)
    {
        if (ctx?.Im == null || target == 0 || cfgId <= 0) return false;
        int startTime = 0;
        try { startTime = ctx.World._GameTimeManager.GetTotalSeconds(); } catch { }
        return Add(ctx, target, cfgId, 1, startTime);
    }

    private static bool Add(LootContext ctx, long target, int cfgId, int count, int startTime)
    {
        try
        {
            int timeLeft = 0;
            try { timeLeft = ctx.Cm?.Get_Config_Item(cfgId)?.Life ?? 0; } catch { }
            return ctx.Im.TryAddItemToBag(target, cfgId, count, startTime, timeLeft, 0, 1f, NoFail(), 0, null, null, 0, 0, false, false, false, false, 0, 0, false);
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("TryAddItemToBag", "TryAddItemToBag 异常 cfg=" + cfgId + ": " + e.Message);
            return false;
        }
    }

    private static Dictionary<long, int> Snapshot(GameCore.HotUpdate.Battle.Logic.ItemManager im, long owner)
    {
        var snap = new Dictionary<long, int>();
        var list = im?.GetItemDataList(owner);
        if (list == null) return snap;
        for (int i = 0; i < list.Count; i++)
        {
            GameCore.HotUpdate.Battle.Logic.ItemData it = null;
            try { it = list[i]; } catch { }
            if (it == null) continue;
            long id = 0;
            int n = 0;
            try { id = it.InstanceId; n = it.ItemCount; } catch { }
            if (id > 0) snap[id] = n;
        }
        return snap;
    }

    private static void Restore(LootContext ctx, long owner, Dictionary<long, int> before)
    {
        try
        {
            var current = Snapshot(ctx.Im, owner);
            foreach (var kv in current)
            {
                int old;
                if (!before.TryGetValue(kv.Key, out old))
                {
                    ctx.Im.ForceRemoveItem(kv.Key);
                }
                else if (kv.Value > old)
                {
                    ctx.Im.ReduceItemCountByInstance(kv.Key, kv.Value - old);
                }
            }
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("Restore", "材料回滚异常 owner=" + owner + ": " + e.Message);
        }
    }

    private static bool AgentAlive(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture f)
    {
        try { return ctx.Am.GetAgent(f.InstanceId) != null; }
        catch { return true; }
    }

    private static bool TryRemove(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture f)
    {
        try
        {
            GameCore.HotUpdate.Battle.Logic.AE_DisableFurniture.DemolishFurniture(f, Reason, ctx.BagOwner);
            return true;
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("DemolishFurniture", "DemolishFurniture 异常 cfg=" + f.AgentConfigId + ": " + e.Message);
            return false;
        }
    }

    private static Il2CppSystem.Func<int, int, int, int, bool> NoFail()
    {
        if (_noFail == null)
            _noFail = DelegateSupport.ConvertDelegate<Il2CppSystem.Func<int, int, int, int, bool>>(new Func<int, int, int, int, bool>((a, b, c, d) => true));
        return _noFail;
    }
}
