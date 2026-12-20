using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace SurvivalLog.ExploreLoot;

internal static class LootStories
{
    private const int ReadActionType = 3;
    private static readonly HashSet<long> Before = new();

    internal static void Snapshot(LootContext ctx)
    {
        Before.Clear();
        if (ctx == null) return;
        var ids = LootScanner.ItemIds(ctx.Im, ctx.BagOwner);
        for (int i = 0; i < ids.Count; i++) Before.Add(ids[i]);
    }

    internal static int Enqueue(LootContext ctx)
    {
        try
        {
            if (ctx == null || ctx.Cm == null) return 0;
            var role = ctx.Am.GetLeadingRole();
            if (role == null) return 0;
            var items = ctx.Im.GetItemDataList(ctx.BagOwner);
            if (items == null) return 0;

            var queue = new List<(long Id, int Cfg, int Action, string Name)>();
            for (int i = 0; i < items.Count; i++)
            {
                GameCore.HotUpdate.Battle.Logic.ItemData it = null;
                try { it = items[i]; } catch { }
                if (it == null) continue;
                long id = 0;
                int cfgId = 0;
                try { id = it.InstanceId; cfgId = it.ItemConfigId; } catch { continue; }
                if (id == 0 || Before.Contains(id)) continue;
                if (!IsReadStory(ctx.Cm, cfgId, out int action)) continue;
                queue.Add((id, cfgId, action, ItemName(ctx.Cm, cfgId)));
            }
            if (queue.Count == 0) return 0;

            int floor = 0;
            try { floor = ctx.Am.GetAgentFloor(role.InstanceId); } catch { }
            Vector3 pos = Vector3.zero;
            Quaternion rot = Quaternion.identity;
            try
            {
                var tr = AgentTools.GetAgentComponent<TransformComponent>(role)?.transform;
                if (tr != null)
                {
                    pos = tr.position;
                    rot = tr.rotation;
                }
            }
            catch { }

            int sent = 0;
            foreach (var q in queue)
            {
                string fail;
                bool ok;
                try { ok = ctx.Im.VerifyItemUse(q.Id, q.Cfg, out fail); }
                catch (Exception e) { ok = false; fail = e.Message; }
                if (!ok)
                {
                    Injector.Trace("view skip " + q.Name + " cfg=" + q.Cfg + ": " + fail);
                    continue;
                }
                var arr = new Il2CppStructArray<int>(1);
                arr[0] = q.Action;
                EventDispatcherTools.NotifyGlobal(EnumNotify_MapJump.CrossFloorMainActionsRequest, floor, arr, 0, pos, rot);
                sent++;
            }

            long parent = 0;
            int length = 0;
            try
            {
                parent = ctx.World?._ActionManager?.GetCurrentParentListIdForGm(role.InstanceId) ?? 0;
                length = ctx.World?._ActionManager?.GetQueueLengthForGm(role.InstanceId) ?? 0;
            }
            catch { }
            Injector.Trace("view sent=" + sent + "/" + queue.Count + " floor=" + floor + " parent=" + parent + " queue=" + length);
            return sent;
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("LootStories", "自动查看异常: " + e.Message);
            return 0;
        }
    }

    private static bool IsReadStory(GameCore.HotUpdate.ConfigManager cm, int cfgId, out int action)
    {
        action = 0;
        try
        {
            var cfg = cm.Get_Config_Item(cfgId);
            if (cfg == null || cfg.Story <= 0) return false;
            int useAction = cfg.UseAction;
            if (useAction <= 0) return false;
            var act = cm.Get_Config_Action(useAction);
            if (act == null || act.ActionType != ReadActionType) return false;
            if (string.IsNullOrEmpty(act.Name_Local)) return false;
            action = useAction;
            return true;
        }
        catch { return false; }
    }

    private static string ItemName(GameCore.HotUpdate.ConfigManager cm, int cfgId)
    {
        try { return cm.Get_Config_Item(cfgId)?.ItemName_Local ?? "?"; }
        catch { return "?"; }
    }
}
