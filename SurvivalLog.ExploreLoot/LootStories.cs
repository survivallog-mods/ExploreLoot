using System;
using System.Collections.Generic;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace SurvivalLog.ExploreLoot;

internal static class LootStories
{
    private enum BusyKind { None, EventPopup, AsyncDelay, Transition }

    private const int NormalSettleFrames = 2;
    private const int ChoiceChildSettleFrames = 6;
    private const float AsyncWaitToastDelay = 0.3f;
    private const string AsyncWaitToastText = "正在等待后续剧情事件，请稍候…";

    private static readonly Queue<(int StoryId, long FurnId, int FurnCfg)> Stories = new();
    private static readonly HashSet<int> Queued = new();
    private static int _openStoryId;
    private static bool _waitingNext;
    private static int _settleFrames;
    private static float _asyncWaitStart;
    private static bool _asyncTipShown;

    internal static void Clear()
    {
        Stories.Clear(); Queued.Clear();
        _openStoryId = 0; _waitingNext = false; _settleFrames = 0;
        _asyncWaitStart = 0f; _asyncTipShown = false;
    }

    internal static void OnStoryDone(int storyId)
    {
        if (storyId != _openStoryId) return;
        InjectorSupport.Trace("story done id=" + _openStoryId + " pending=" + Stories.Count);
        ScheduleAfterClose(NormalSettleFrames);
    }

    internal static void OnBattleResumed()
    {
        if (_openStoryId != 0)
        {
            InjectorSupport.Trace("story closed id=" + _openStoryId + " pending=" + Stories.Count);
            ScheduleAfterClose(NormalSettleFrames);
            return;
        }
        if (_waitingNext) ElRunner.Wake();
    }

    internal static void OnEventChoiceSelected(int eventId, int choiceId)
    {
        if (!_waitingNext && Stories.Count == 0) return;
        InjectorSupport.Trace("story wait choice event=" + eventId + " choice=" + choiceId + " pending=" + Stories.Count);
        if (_settleFrames < ChoiceChildSettleFrames) _settleFrames = ChoiceChildSettleFrames;
        ElRunner.Wake();
    }

    internal static void OnEventEndResult(int eventId)
    {
        if (!_waitingNext && Stories.Count == 0) return;
        InjectorSupport.Trace("story wait endResult event=" + eventId + " pending=" + Stories.Count);
        if (_settleFrames < NormalSettleFrames) _settleFrames = NormalSettleFrames;
        ElRunner.Wake();
    }

    internal static void OnEventUiClosed()
    {
        if (!_waitingNext && Stories.Count == 0) return;
        InjectorSupport.Trace("story wait eventClosed pending=" + Stories.Count);
        if (_settleFrames < NormalSettleFrames) _settleFrames = NormalSettleFrames;
        ElRunner.Wake();
    }

    private static void ScheduleAfterClose(int settle)
    {
        _openStoryId = 0;
        _asyncWaitStart = 0f;
        _asyncTipShown = false;
        if (Stories.Count == 0 && !HasAsyncEventPending())
        {
            _waitingNext = false; _settleFrames = 0;
            return;
        }
        _waitingNext = true;
        if (_settleFrames < settle) _settleFrames = settle;
        ElRunner.Wake();
    }

    internal static void Pump()
    {
        if (!_waitingNext) return;
        var busy = CheckBusy();
        if (busy == BusyKind.AsyncDelay)
        {
            if (_asyncWaitStart <= 0f) _asyncWaitStart = Time.realtimeSinceStartup;
            else if (!_asyncTipShown && Time.realtimeSinceStartup - _asyncWaitStart >= AsyncWaitToastDelay)
            {
                _asyncTipShown = true;
                Injector.PushToast(AsyncWaitToastText);
                InjectorSupport.Trace("story wait toast shown pending=" + Stories.Count);
            }
            ElRunner.Wake();
            return;
        }
        _asyncWaitStart = 0f; _asyncTipShown = false;
        if (Stories.Count == 0) { _waitingNext = false; _settleFrames = 0; return; }
        if (busy == BusyKind.EventPopup) return;
        if (busy == BusyKind.Transition) { ElRunner.Wake(); return; }
        if (_settleFrames > 0) { _settleFrames--; ElRunner.Wake(); return; }
        _waitingNext = false;
        OpenNextStory();
    }

    internal static int QueueStories(LootContext ctx, LootSnapshot snap)
    {
        try
        {
            if (ctx?.World == null || snap == null) return 0;
            var ptm = ctx.World._PromptTriggerManager;
            if (ptm == null) return 0;
            if (_openStoryId != 0 && !IsUiActive<WebUI_TriggerUI>()) _openStoryId = 0;

            var buckets = new List<(int StoryId, long FurnId, int FurnCfg)>[] { new(), new(), new() };
            var seen = new HashSet<int>();
            foreach (var f in snap.Stories)
            {
                long owner = 0;
                int furnCfg = 0, storyId = 0;
                try { owner = f.InstanceId; furnCfg = f.AgentConfigId; storyId = f.GetStoryId(); } catch { continue; }
                if (storyId <= 0) { try { storyId = f.GetValidStoryId(); } catch { continue; } }
                if (owner == 0 || storyId <= 0 || storyId == _openStoryId || Queued.Contains(storyId) || !seen.Add(storyId)) continue;
                try
                {
                    if (!ptm.IsStoryActive(storyId) || ptm.IsStoryCompleted(storyId)) continue;
                    if (!Furniture.IsStoryViewableInCurrentMode(storyId)) continue;
                }
                catch { continue; }
                buckets[StoryPriority(ctx.Cm, storyId)].Add((storyId, owner, furnCfg));
            }

            int queued = 0;
            for (int b = 0; b < buckets.Length; b++)
                foreach (var item in buckets[b]) { Stories.Enqueue(item); Queued.Add(item.StoryId); queued++; }

            if (queued > 0)
                InjectorSupport.Trace("story queued=" + queued + " imm=" + buckets[1].Count + " delay=" + buckets[2].Count + " pending=" + Stories.Count + " open=" + _openStoryId);

            if (Stories.Count > 0 && _openStoryId == 0)
            {
                if (CheckBusy() == BusyKind.None) OpenNextStory();
                else
                {
                    _waitingNext = true;
                    if (_settleFrames < NormalSettleFrames) _settleFrames = NormalSettleFrames;
                    ElRunner.Wake();
                }
            }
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
        PromptTriggerManager ptm = null;
        try
        {
            if (BaseSingleton<BattleLogicWorld>.IsInstanceCreated)
                ptm = BaseSingleton<BattleLogicWorld>.Instance?._PromptTriggerManager;
        }
        catch { }

        while (Stories.Count > 0)
        {
            var (storyId, furnId, furnCfg) = Stories.Dequeue();
            Queued.Remove(storyId);
            if (ptm != null)
            {
                try
                {
                    if (!ptm.IsStoryActive(storyId) || ptm.IsStoryCompleted(storyId)) continue;
                }
                catch { }
            }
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

    private static BusyKind CheckBusy()
    {
        try
        {
            if (BaseSingleton<BattleLogicWorld>.IsInstanceCreated)
            {
                var dem = BaseSingleton<BattleLogicWorld>.Instance?._DynamicEventManager;
                if (dem != null && (dem._explorePopupEventId != 0 || dem._choicePanelOpen || dem.IsChoiceUIShowing))
                    return BusyKind.EventPopup;
            }
        }
        catch { }
        if (IsUiActive<WebUI_EventChoice>()) return BusyKind.EventPopup;
        if (HasAsyncEventPending()) return BusyKind.AsyncDelay;
        if (IsUiActive<WebUI_TriggerUI>()) return BusyKind.Transition;
        return BusyKind.None;
    }

    private static bool HasAsyncEventPending()
    {
        try { return VetPlanProgress._strikeEventPending > 0; }
        catch { return false; }
    }

    private static bool IsUiActive<T>()
    {
        try
        {
            if (!BaseSingleton<ReduxUISystem>.IsInstanceCreated) return false;
            var rus = BaseSingleton<ReduxUISystem>.Instance;
            return rus != null && rus.IsUIActive(Il2CppType.From(typeof(T)));
        }
        catch { return false; }
    }

    private static int StoryPriority(ConfigManager cm, int storyId)
    {
        if (cm == null || storyId <= 0) return 0;
        try
        {
            var st = cm.Get_Config_Story(storyId);
            if (st == null || st.RewardSetId <= 0) return 0;
            var rs = cm.Get_Config_RewardSet(st.RewardSetId);
            if (rs == null) return 0;
            if ((rs.ActiveEvent != null && rs.ActiveEvent.Count > 0)
                || (rs.ActiveStory != null && rs.ActiveStory.Count > 0)
                || (rs.UnlockSystem != null && rs.UnlockSystem.Count > 0))
                return 1;
            if (rs.AddTag != null && rs.AddTag.Count > 0 && (rs.UnlockProductionCraft == null || rs.UnlockProductionCraft.Count == 0))
                return 2;
        }
        catch { }
        return 0;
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
