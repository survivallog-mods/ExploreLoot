using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace SurvivalLog.ExploreLoot;

internal enum LootReq { Scan, Run }

internal sealed class LootResult
{
    public bool Ok;
    public string Reason;
    public int Ground;
    public int Box;
    public int Demolish;
    public int Locked;
    public bool HasTrunk;
    public int Bag;
    public int TrunkCount;
    public int Demolished;
    public int MatCount;
    public int Left;
    public int Kept;
    public int Story;
    public int LockpickUsed;
    public int LockpickShort;
    public int CrowbarShort;
    public long Ms;
}

internal static class LootEngine
{
    private static readonly HashSet<string> Warned = new();
    private static readonly Queue<LootReq> Requests = new();
    private static int _scanMapId;

    internal static void Enqueue(LootReq req)
    {
        if (!ExploreLootPlugin.Enabled.Value) return;
        lock (Requests) Requests.Enqueue(req);
        ElRunner.Wake();
    }

    internal static void Pump()
    {
        if (!ExploreLootPlugin.Enabled.Value)
        {
            lock (Requests) Requests.Clear();
            return;
        }
        bool ran = false;
        while (true)
        {
            LootReq req;
            lock (Requests)
            {
                if (Requests.Count == 0) return;
                req = Requests.Dequeue();
            }
            if (req != LootReq.Run)
            {
                var scan = Scan();
                if (scan.Ok) Injector.PushAsk(scan);
                else Injector.PushToast(ReasonText(scan.Reason));
                continue;
            }
            if (ran) continue;
            ran = true;
            var run = Run();
            if (run.Ok) Injector.PushResult(run);
            else Injector.PushToast(ReasonText(run.Reason));
        }
    }

    private static string ReasonText(string reason)
    {
        switch (reason)
        {
            case "empty": return "没有可拾取的物品";
            case "busy": return "正在拾取中";
            default: return "当前不在探索地图，未执行";
        }
    }

    internal static LootResult Scan()
    {
        var reason = Prepare(out var ctx, out var snap);
        if (reason != null) return Fail(reason);
        _scanMapId = ctx.MapId;
        if (ExploreLootPlugin.Verbose.Value) LogScan(ctx, snap);
        return new LootResult
        {
            Ok = true,
            Ground = snap.Drops.Count,
            Box = snap.Boxes.Count,
            Demolish = snap.Demolishable.Count,
            Locked = snap.LockedCount,
            HasTrunk = ctx.Trunk > 0,
        };
    }

    internal static LootResult Run()
    {
        var reason = Prepare(out var ctx, out var snap);
        if (reason != null) return Fail(reason);
        if (ctx.MapId != _scanMapId) return Fail("unavailable");

        var r = new LootResult { Ok = true, HasTrunk = ctx.Trunk > 0 };
        var sw = Stopwatch.StartNew();
        BatchGuard.Enter(ctx.Dim);
        try
        {
            TakeGround(ctx, snap, r);
            TakeBoxes(ctx, snap, r);
            CleanupPickupOnly(ctx, snap);
            TakeDemolish(ctx, snap, r);
            r.Story = LootStories.QueueStories(ctx, snap);
        }
        catch (Exception e)
        {
            WarnOnce("执行异常: " + e.Message);
        }
        finally
        {
            BatchGuard.Exit(ctx.Dim);
            sw.Stop();
        }
        r.Ms = sw.ElapsedMilliseconds;
        if (r.Bag + r.TrunkCount + r.Demolished + r.Story + r.Left + r.Kept + r.LockpickShort + r.CrowbarShort == 0) return Fail("empty");
        ExploreLootPlugin.Log.LogInfo("[ElLoot] 完成 背包=" + r.Bag + " 载具=" + r.TrunkCount + " 拆除=" + r.Demolished + " 材料=" + r.MatCount
            + " 留原处=" + r.Left + " 未拆=" + r.Kept + " 剧情=" + r.Story + " 耗开锁器=" + r.LockpickUsed
            + " 缺开锁器=" + r.LockpickShort + " 缺撬棍=" + r.CrowbarShort + " 耗时=" + r.Ms + "ms");
        return r;
    }

    private static string Prepare(out LootContext ctx, out LootSnapshot snap)
    {
        ctx = LootContextResolver.Resolve();
        snap = null;
        if (LootContextResolver.Check(ctx) != LootAvail.Explore) return "unavailable";
        snap = LootScanner.Scan(ctx);
        if (snap.Drops.Count == 0 && snap.Boxes.Count == 0 && snap.Demolishable.Count == 0 && snap.Stories.Count == 0)
        {
            var detail = "无可拾取 | " + LootScanner.Describe(ctx, snap);
            ExploreLootPlugin.Log.LogInfo("[ElLoot] " + detail);
            Injector.PushDiag(detail);
            return "empty";
        }
        return null;
    }

    private static LootResult Fail(string reason)
    {
        return new LootResult { Ok = false, Reason = reason };
    }

    private static void TakeGround(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        foreach (var d in snap.Drops)
        {
            long id = 0;
            try { id = d.InstanceId; } catch { }
            if (id == 0) continue;
            if (TryPickup(ctx, id, ctx.BagOwner)) { r.Bag++; continue; }
            if (ctx.Trunk > 0 && TryPickup(ctx, id, ctx.Trunk)) { r.TrunkCount++; continue; }
            r.Left++;
        }
    }

    private static void TakeBoxes(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        TakeBoxesByKind(ctx, snap, r, BoxLockKind.None);
        TakeBoxesByKind(ctx, snap, r, BoxLockKind.Pry);
        TakeBoxesByKind(ctx, snap, r, BoxLockKind.Lock);
    }

    private static void TakeBoxesByKind(LootContext ctx, LootSnapshot snap, LootResult r, BoxLockKind kind)
    {
        bool freeLock = ExploreLootPlugin.OpenLocked.Value;
        bool freePry = ExploreLootPlugin.OpenPried.Value;
        foreach (var entry in snap.Boxes)
        {
            if (entry.LockKind != kind) continue;
            var f = entry.Furn;
            long owner = 0;
            try { owner = f.InstanceId; } catch { }
            if (owner == 0) continue;

            if (kind == BoxLockKind.Pry && !freePry && !LootLocks.HasItem(ctx, LootLocks.CrowbarItemId))
            {
                r.CrowbarShort++;
                continue;
            }
            long lockpickOwner = 0;
            if (kind == BoxLockKind.Lock && !freeLock)
            {
                if (!LootLocks.TryConsumeOne(ctx, LootLocks.LockpickItemId, out lockpickOwner))
                {
                    r.LockpickShort++;
                    continue;
                }
            }

            bool locked = false;
            try { locked = f.IsBagLocked; } catch { }
            if (locked)
            {
                try { f.IsBagLocked = false; }
                catch { locked = false; }
            }
            int moved = 0;
            try
            {
                int toBag = Move(ctx, owner, ctx.BagOwner);
                moved = toBag;
                r.Bag += toBag;
                var rest = LootScanner.ItemIds(ctx.Im, owner);
                if (rest.Count > 0 && ctx.Trunk > 0)
                {
                    int toTrunk = Move(ctx, owner, ctx.Trunk);
                    moved += toTrunk;
                    r.TrunkCount += toTrunk;
                    rest = LootScanner.ItemIds(ctx.Im, owner);
                }
                r.Left += rest.Count;
            }
            finally
            {
                try
                {
                    if (moved > 0)
                    {
                        f.HasSearched = true;
                        if (locked) f.IsBagLocked = false;
                        LootLocks.MarkUnlocked(ctx, entry.UnlockTags);
                        if (lockpickOwner != 0) r.LockpickUsed++;
                    }
                    else
                    {
                        if (locked) f.IsBagLocked = true;
                        if (lockpickOwner != 0) LootDemolish.RestoreSingle(ctx, lockpickOwner, LootLocks.LockpickItemId);
                    }
                }
                catch (Exception e) { WarnOnce("容器状态收尾失败 owner=" + owner + ": " + e.Message); }
            }
        }
    }

    private static void CleanupPickupOnly(LootContext ctx, LootSnapshot snap)
    {
        var dict = LootContextResolver.FurnitureDict();
        foreach (var f in snap.PickupOnly)
        {
            try
            {
                if (LootScanner.ItemIds(ctx.Im, f.InstanceId).Count != 0) continue;
                GameCore.HotUpdate.Config_Furniture cfg = null;
                dict?.TryGetValue(f.AgentConfigId, out cfg);
                if (LootStories.IsLiveStory(ctx, cfg)) continue;
                if (!GameCore.HotUpdate.Battle.Logic.AE_DisableFurniture.CanDemolish(f)) continue;
                GameCore.HotUpdate.Battle.Logic.AE_DisableFurniture.DemolishFurniture(f, LootDemolish.Reason, ctx.BagOwner);
            }
            catch (Exception e) { WarnOnce("拾取型收尾异常: " + e.Message); }
        }
    }

    private static void TakeDemolish(LootContext ctx, LootSnapshot snap, LootResult r)
    {
        var dict = LootContextResolver.FurnitureDict();
        foreach (var f in snap.Demolishable)
        {
            try
            {
                GameCore.HotUpdate.Config_Furniture cfg = null;
                dict?.TryGetValue(f.AgentConfigId, out cfg);
                if (cfg != null && cfg.BagId > 0 && LootScanner.ItemIds(ctx.Im, f.InstanceId).Count > 0)
                {
                    r.Kept++;
                    continue;
                }
                if (LootStories.IsLiveStory(ctx, cfg))
                {
                    r.Kept++;
                    continue;
                }
                if (!LootDemolish.Demolish(ctx, f, out var n, out var toTrunk))
                {
                    r.Kept++;
                    continue;
                }
                r.Demolished++;
                r.MatCount += n;
                if (toTrunk) r.TrunkCount += n;
                else r.Bag += n;
            }
            catch (Exception e) { WarnOnce("拆除异常: " + e.Message); }
        }
    }

    private static int Move(LootContext ctx, long from, long to)
    {
        int before = LootScanner.ItemIds(ctx.Im, from).Count;
        if (before == 0) return 0;
        try { ctx.Im.TryMoveBagAll(from, to, false); }
        catch (Exception e)
        {
            WarnOnce("TryMoveBagAll", "TryMoveBagAll 异常 from=" + from + " to=" + to + ": " + e.Message);
        }
        int after = LootScanner.ItemIds(ctx.Im, from).Count;
        if (after < before) return before - after;
        var ids = LootScanner.ItemIds(ctx.Im, from);
        try { return ctx.Im.TryQuickMoveItems(ids, from, to, true, false); }
        catch (Exception e)
        {
            WarnOnce("TryQuickMoveItems", "TryQuickMoveItems 异常 from=" + from + " to=" + to + ": " + e.Message);
            return 0;
        }
    }

    private static bool TryPickup(LootContext ctx, long dropId, long owner)
    {
        try { return ctx.Dim.TryPickupItem(dropId, owner, out _, false); }
        catch (Exception e)
        {
            WarnOnce("TryPickupItem", "TryPickupItem 异常 drop=" + dropId + " owner=" + owner + ": " + e.Message);
            return false;
        }
    }

    private static void LogScan(LootContext ctx, LootSnapshot snap)
    {
        ExploreLootPlugin.Log.LogInfo("[ElLoot] 扫描 map=" + ctx.MapId + " 地上=" + snap.Drops.Count + " 容器=" + snap.Boxes.Count
            + " 容器内件数=" + snap.ItemCount + " 上锁=" + snap.LockedCount + " 可拆=" + snap.Demolishable.Count + " 拾取型=" + snap.PickupOnly.Count
            + " | " + LootScanner.Describe(ctx, snap));
    }

    private static void WarnOnce(string what)
    {
        if (!Warned.Add(what)) return;
        ExploreLootPlugin.Log.LogWarning("[ElLoot] " + what);
    }

    internal static void WarnOnce(string key, string what)
    {
        if (!Warned.Add(key)) return;
        ExploreLootPlugin.Log.LogWarning("[ElLoot] " + what);
    }
}
