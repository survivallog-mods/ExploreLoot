using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace SurvivalLog.ExploreLoot;

internal static class LootQuestGuard
{
    private const int OpenBagEffectConfigId = 1101;

    internal static bool IsDemolishProtected(LootContext ctx, Config_Furniture cfg)
    {
        var funcs = cfg?.FurnitureFunc;
        var cm = ctx?.Cm;
        var tm = ctx?.World?._TagManager;
        if (funcs == null || cm == null) return false;

        bool hasDemolish = false;
        bool anyUnlocked = false;
        for (int i = 0; i < funcs.Count; i++)
        {
            var ff = GetFf(cm, funcs, i);
            if (ff == null) continue;
            var rs = GetRs(cm, ff.RewardSetId);
            var vis = GetCs(cm, ff.VisibilityConditionSetId);
            if (HasAnyInt(rs?.ActiveEvent))
            {
                if (!HasAnyString(vis?.EventNoTag) || AnyTagMissing(tm, vis.EventNoTag)) return true;
            }
            if (!HasEffect(cm, ff, LootScanner.DemolishEffectConfigId)) continue;
            hasDemolish = true;
            var cond = GetCs(cm, ff.ConditionSetId);
            if (AllTagsPresent(tm, vis?.EventTag) && AllTagsPresent(tm, cond?.EventTag)) anyUnlocked = true;
        }
        return hasDemolish && !anyUnlocked;
    }

    internal static List<Config_FurnitureFunc> CollectOpenFuncs(ConfigManager cm, Il2CppSystem.Collections.Generic.List<int> funcs)
    {
        var result = new List<Config_FurnitureFunc>();
        for (int i = 0; i < funcs.Count; i++)
        {
            var ff = GetFf(cm, funcs, i);
            if (ff == null) continue;
            if (HasEffect(cm, ff, OpenBagEffectConfigId) || IsLockOrPryName(ff.BtnName_Local)) result.Add(ff);
        }
        return result;
    }

    internal static bool AllFuncsRequireEventTag(ConfigManager cm, List<Config_FurnitureFunc> funcs)
    {
        for (int i = 0; i < funcs.Count; i++)
        {
            var vis = GetCs(cm, funcs[i].VisibilityConditionSetId);
            if (!HasAnyString(vis?.EventTag)) return false;
        }
        return funcs.Count > 0;
    }

    internal static BoxEntry ClassifyGated(ConfigManager cm, TagManager tm, Furniture f, List<Config_FurnitureFunc> openFuncs, bool autoStory)
    {
        Config_FurnitureFunc active = null;
        for (int i = 0; i < openFuncs.Count; i++)
        {
            var ff = openFuncs[i];
            var vis = GetCs(cm, ff.VisibilityConditionSetId);
            if (AllTagsPresent(tm, vis?.EventTag) && !AnyTagPresent(tm, vis?.EventNoTag))
            {
                active = ff;
                break;
            }
        }
        if (active == null) return new BoxEntry(f, BoxLockKind.Skip, null);

        List<string> missingQuest = null;
        bool hasAction = false;
        CollectMissingQuest(cm, tm, active, ref missingQuest, ref hasAction);
        if ((missingQuest != null || hasAction) && !autoStory) return new BoxEntry(f, BoxLockKind.Skip, null);
        return new BoxEntry(f, LootLocks.FuncLockKind(cm, active), missingQuest);
    }

    internal static void CollectMissingQuest(ConfigManager cm, TagManager tm, Config_FurnitureFunc ff, ref List<string> dst, ref bool hasAction)
    {
        var rs = GetRs(cm, ff.RewardSetId);
        if (rs == null) return;
        if (HasAnyInt(rs.ActiveEvent) || HasAnyInt(rs.ItemChange)) hasAction = true;
        var tags = rs.AddTag;
        if (tags == null) return;
        for (int i = 0; i < tags.Count; i++)
        {
            string t = null;
            try { t = tags[i]; } catch { }
            if (IsPlainUnlockTag(t)) continue;
            if (tm != null && SafeHasTag(tm, t)) continue;
            dst ??= new List<string>();
            if (!dst.Contains(t)) dst.Add(t);
        }
    }

    internal static Config_ConditionSet GetCs(ConfigManager cm, int id)
    {
        try { return id > 0 ? cm.Get_Config_ConditionSet(id) : null; } catch { return null; }
    }

    internal static Config_RewardSet GetRs(ConfigManager cm, int id)
    {
        try { return id > 0 ? cm.Get_Config_RewardSet(id) : null; } catch { return null; }
    }

    internal static bool HasAnyString(Il2CppSystem.Collections.Generic.List<string> list) => list != null && list.Count > 0;

    internal static bool AllTagsPresent(TagManager tm, Il2CppSystem.Collections.Generic.List<string> tags)
    {
        if (!HasAnyString(tags)) return true;
        if (tm == null) return false;
        for (int i = 0; i < tags.Count; i++)
        {
            string t = null;
            try { t = tags[i]; } catch { }
            if (!string.IsNullOrEmpty(t) && !SafeHasTag(tm, t)) return false;
        }
        return true;
    }

    internal static bool AnyTagMissing(TagManager tm, List<string> tags)
    {
        if (tags == null || tags.Count == 0) return false;
        if (tm == null) return true;
        for (int i = 0; i < tags.Count; i++)
            if (!SafeHasTag(tm, tags[i])) return true;
        return false;
    }

    private static bool AnyTagPresent(TagManager tm, Il2CppSystem.Collections.Generic.List<string> tags)
    {
        if (tm == null || !HasAnyString(tags)) return false;
        for (int i = 0; i < tags.Count; i++)
        {
            string t = null;
            try { t = tags[i]; } catch { }
            if (!string.IsNullOrEmpty(t) && SafeHasTag(tm, t)) return true;
        }
        return false;
    }

    private static bool AnyTagMissing(TagManager tm, Il2CppSystem.Collections.Generic.List<string> tags)
    {
        if (!HasAnyString(tags)) return false;
        if (tm == null) return true;
        for (int i = 0; i < tags.Count; i++)
        {
            string t = null;
            try { t = tags[i]; } catch { }
            if (!string.IsNullOrEmpty(t) && !SafeHasTag(tm, t)) return true;
        }
        return false;
    }

    private static Config_FurnitureFunc GetFf(ConfigManager cm, Il2CppSystem.Collections.Generic.List<int> funcs, int idx)
    {
        try { int id = funcs[idx]; return id > 0 ? cm.Get_Config_FurnitureFunc(id) : null; } catch { return null; }
    }

    private static bool HasEffect(ConfigManager cm, Config_FurnitureFunc ff, int effectId)
    {
        try
        {
            var acts = ff.ActionIds;
            if (acts == null) return false;
            for (int i = 0; i < acts.Count; i++)
            {
                int aid = acts[i];
                if (aid > 0 && cm.Get_Config_Action(aid)?.EffectConfigID == effectId) return true;
            }
        }
        catch { }
        return false;
    }

    private static bool IsPlainUnlockTag(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return true;
        if (tag.StartsWith("T_F") && tag.EndsWith("_Unlock")) return true;
        return tag == "T601" || tag == "T602" || tag == "T603" || tag == "T605" || tag == "T606";
    }

    private static bool IsLockOrPryName(string name) => !string.IsNullOrEmpty(name) && (name.Contains("解锁") || name.Contains("撬"));
    private static bool HasAnyInt(Il2CppSystem.Collections.Generic.List<int> list) => list != null && list.Count > 0;
    private static bool SafeHasTag(TagManager tm, string tag) { try { return tm.HasTag(tag); } catch { return false; } }
}
