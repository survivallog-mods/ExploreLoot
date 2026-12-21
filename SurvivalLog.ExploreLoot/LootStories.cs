using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.ReduxUI;
using UnityEngine;

namespace SurvivalLog.ExploreLoot;

internal static class LootStories
{
    private static readonly Queue<(int StoryId, long FurnId, int FurnCfg)> Stories = new();
    private static readonly HashSet<int> Queued = new();
    private static bool _storyPending;
    private static int _openStoryId;

    internal static void Clear()
    {
        Stories.Clear();
        Queued.Clear();
        _storyPending = false;
        _openStoryId = 0;
    }

    internal static void OnStoryDone(int storyId)
    {
        if (storyId != _openStoryId) return;
        OnStoryClosed();
    }

    internal static void OnBattleResumed()
    {
        if (_openStoryId == 0) return;
        InjectorSupport.Trace("story closed id=" + _openStoryId + " pending=" + Stories.Count);
        OnStoryClosed();
    }

    private static void OnStoryClosed()
    {
        _openStoryId = 0;
        if (Stories.Count == 0) return;
        _storyPending = true;
        ElRunner.Wake();
    }

    internal static void Pump()
    {
        if (!_storyPending) return;
        _storyPending = false;
        OpenNextStory();
    }

    internal static int QueueStories(LootContext ctx, LootSnapshot snap)
    {
        try
        {
            if (ctx?.World == null || snap == null) return 0;
            var ptm = ctx.World._PromptTriggerManager;
            if (ptm == null) return 0;
            _openStoryId = 0;
            int queued = 0;
            foreach (var f in snap.Stories)
            {
                long owner = 0;
                int furnCfg = 0, storyId = 0;
                try { owner = f.InstanceId; furnCfg = f.AgentConfigId; storyId = f.GetStoryId(); } catch { continue; }
                if (storyId <= 0)
                {
                    try { storyId = f.GetValidStoryId(); } catch { continue; }
                }
                if (owner == 0 || storyId <= 0 || Queued.Contains(storyId)) continue;
                try
                {
                    if (!ptm.IsStoryActive(storyId) || ptm.IsStoryCompleted(storyId)) continue;
                    if (!Furniture.IsStoryViewableInCurrentMode(storyId)) continue;
                }
                catch { continue; }
                Stories.Enqueue((storyId, owner, furnCfg));
                Queued.Add(storyId);
                queued++;
            }
            if (queued > 0) InjectorSupport.Trace("story queued=" + queued + " pending=" + Stories.Count + " open=" + _openStoryId);
            if (Stories.Count > 0 && _openStoryId == 0) OpenNextStory();
            return queued;
        }
        catch (Exception e)
        {
            LootEngine.WarnOnce("LootStories", "家具剧情异常: " + e.Message);
            return 0;
        }
    }

    private static void OpenNextStory()
    {
        while (Stories.Count > 0)
        {
            var (storyId, furnId, furnCfg) = Stories.Dequeue();
            Queued.Remove(storyId);
            try
            {
                Ac_TriggerUI_Open.SendAction(storyId, false, furnId, furnCfg, Vector3.zero, Quaternion.identity);
                _openStoryId = storyId;
                InjectorSupport.Trace("story open id=" + storyId + " pending=" + Stories.Count);
                return;
            }
            catch (Exception e)
            {
                LootEngine.WarnOnce("StoryOpen", "打开剧情窗口异常 id=" + storyId + ": " + e.Message);
            }
        }
    }

    internal static bool IsLiveStory(LootContext ctx, GameCore.HotUpdate.Config_Furniture cfg)
    {
        if (ctx?.World == null || cfg == null || cfg.Story <= 0) return false;
        try
        {
            var ptm = ctx.World._PromptTriggerManager;
            if (ptm == null) return false;
            return ptm.IsStoryActive(cfg.Story) && !ptm.IsStoryCompleted(cfg.Story);
        }
        catch { return false; }
    }
}
