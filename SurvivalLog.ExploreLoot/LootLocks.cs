using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace SurvivalLog.ExploreLoot;

internal enum BoxLockKind { None, Lock, Pry, Skip }

internal readonly struct BoxEntry
{
    public readonly Furniture Furn;
    public readonly BoxLockKind LockKind;
    public readonly List<string> UnlockTags;

    public BoxEntry(Furniture furn, BoxLockKind lockKind, List<string> unlockTags)
    {
        Furn = furn;
        LockKind = lockKind;
        UnlockTags = unlockTags;
    }
}

internal static class LootLocks
{
    internal const int LockpickItemId = 20320;
    internal const int CrowbarItemId = 20330;

    internal static BoxEntry Classify(LootContext ctx, Furniture f, Config_Furniture cfg)
    {
        var funcs = cfg?.FurnitureFunc;
        var cm = ctx?.Cm;
        var tm = ctx?.World?._TagManager;
        if (funcs == null || cm == null) return new BoxEntry(f, BoxLockKind.None, null);

        var openFuncs = LootQuestGuard.CollectOpenFuncs(cm, funcs);
        if (openFuncs.Count == 0) return new BoxEntry(f, BoxLockKind.None, null);

        bool autoStory = ExploreLootPlugin.AutoStory.Value;
        if (LootQuestGuard.AllFuncsRequireEventTag(cm, openFuncs))
            return LootQuestGuard.ClassifyGated(cm, tm, f, openFuncs, autoStory);

        List<string> missingQuest = null;
        bool hasQuestAction = false;
        for (int i = 0; i < openFuncs.Count; i++)
            LootQuestGuard.CollectMissingQuest(cm, tm, openFuncs[i], ref missingQuest, ref hasQuestAction);
        if ((missingQuest != null || hasQuestAction) && !autoStory)
            return new BoxEntry(f, BoxLockKind.Skip, null);

        bool bagLocked = false;
        try { bagLocked = f.IsBagLocked; } catch { }

        BoxLockKind found = BoxLockKind.None;
        List<string> unlockTags = null;
        for (int i = 0; i < openFuncs.Count; i++)
        {
            var ff = openFuncs[i];
            var vis = LootQuestGuard.GetCs(cm, ff.VisibilityConditionSetId);
            if (LootQuestGuard.HasAnyString(vis?.EventTag) && !LootQuestGuard.AllTagsPresent(tm, vis.EventTag)) continue;

            var kind = FuncLockKind(cm, ff);
            if (kind == BoxLockKind.None) continue;

            var tags = CollectUnlockTags(cm, ff);
            if (!bagLocked && !LootQuestGuard.AnyTagMissing(tm, tags)) continue;

            found = kind;
            unlockTags = tags;
            if (kind == BoxLockKind.Lock) break;
        }
        MergeStrings(missingQuest, ref unlockTags);
        return new BoxEntry(f, found, unlockTags);
    }

    internal static bool HasItem(LootContext ctx, int itemConfigId)
    {
        if (ctx?.Im == null) return false;
        if (FindItem(ctx.Im, ctx.BagOwner, itemConfigId, out _, out _)) return true;
        return ctx.Trunk > 0 && FindItem(ctx.Im, ctx.Trunk, itemConfigId, out _, out _);
    }

    internal static bool TryConsumeOne(LootContext ctx, int itemConfigId, out long fromOwner)
    {
        fromOwner = 0;
        if (ctx?.Im == null) return false;
        if (ConsumeFrom(ctx.Im, ctx.BagOwner, itemConfigId)) { fromOwner = ctx.BagOwner; return true; }
        if (ctx.Trunk > 0 && ConsumeFrom(ctx.Im, ctx.Trunk, itemConfigId)) { fromOwner = ctx.Trunk; return true; }
        return false;
    }

    internal static void MarkUnlocked(LootContext ctx, List<string> tags)
    {
        if (tags == null || tags.Count == 0) return;
        try
        {
            var tm = ctx?.World?._TagManager;
            if (tm == null) return;
            var toAdd = new Il2CppSystem.Collections.Generic.List<string>();
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                if (!string.IsNullOrEmpty(tag) && !tm.HasTag(tag)) toAdd.Add(tag);
            }
            if (toAdd.Count > 0) tm.AddTags(toAdd);
        }
        catch { }
    }

    internal static BoxLockKind FuncLockKind(ConfigManager cm, Config_FurnitureFunc ff)
    {
        try
        {
            string name = ff.BtnName_Local;
            if (!string.IsNullOrEmpty(name))
            {
                if (name.Contains("解锁")) return BoxLockKind.Lock;
                if (name.Contains("撬")) return BoxLockKind.Pry;
            }
            var cs = LootQuestGuard.GetCs(cm, ff.ConditionSetId);
            if (cs != null)
            {
                if (HasInt(cs.BagRequire, LockpickItemId) || HasInt(cs.ItemNeed, LockpickItemId)) return BoxLockKind.Lock;
                if (HasInt(cs.BagRequire, CrowbarItemId) || HasInt(cs.ItemNeed, CrowbarItemId)) return BoxLockKind.Pry;
            }
            var rs = LootQuestGuard.GetRs(cm, ff.RewardSetId);
            if (rs != null && HasInt(rs.ItemCost, LockpickItemId)) return BoxLockKind.Lock;
        }
        catch { }
        return BoxLockKind.None;
    }

    private static List<string> CollectUnlockTags(ConfigManager cm, Config_FurnitureFunc ff)
    {
        List<string> result = null;
        AppendStrings(LootQuestGuard.GetCs(cm, ff.VisibilityConditionSetId)?.EventNoTag, ref result);
        if (result == null || result.Count == 0) AppendStrings(LootQuestGuard.GetRs(cm, ff.RewardSetId)?.AddTag, ref result);
        return result;
    }

    private static void AppendStrings(Il2CppSystem.Collections.Generic.List<string> src, ref List<string> dst)
    {
        if (src == null) return;
        for (int i = 0; i < src.Count; i++)
        {
            string s = null;
            try { s = src[i]; } catch { }
            if (string.IsNullOrEmpty(s)) continue;
            dst ??= new List<string>();
            if (!dst.Contains(s)) dst.Add(s);
        }
    }

    private static void MergeStrings(List<string> src, ref List<string> dst)
    {
        if (src == null) return;
        for (int i = 0; i < src.Count; i++)
        {
            dst ??= new List<string>();
            if (!dst.Contains(src[i])) dst.Add(src[i]);
        }
    }

    private static bool HasInt(Il2CppSystem.Collections.Generic.List<int> list, int target)
    {
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
            try { if (list[i] == target) return true; } catch { }
        return false;
    }

    private static bool ConsumeFrom(ItemManager im, long owner, int itemConfigId)
    {
        if (!FindItem(im, owner, itemConfigId, out long instId, out int count)) return false;
        try
        {
            if (count > 1) im.ReduceItemCountByInstance(instId, 1);
            else im.ForceRemoveItem(instId);
            return true;
        }
        catch { return false; }
    }

    private static bool FindItem(ItemManager im, long owner, int itemConfigId, out long instId, out int count)
    {
        instId = 0;
        count = 0;
        if (owner == 0) return false;
        try
        {
            var list = im.GetItemDataList(owner);
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var it = list[i];
                if (it == null || it.ItemConfigId != itemConfigId || it.ItemCount <= 0) continue;
                instId = it.InstanceId;
                count = it.ItemCount;
                return instId > 0;
            }
        }
        catch { }
        return false;
    }
}
