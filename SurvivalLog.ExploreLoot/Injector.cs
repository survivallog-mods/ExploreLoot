using System;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.ReduxUI;
using Il2CppInterop.Runtime;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using Vuplex.WebView;

namespace SurvivalLog.ExploreLoot;

internal static class Injector
{
    private const long EventEntityId = -0x50454C01L;
    private const string PageId = "CoreUI1";
    private const string MsgType = "EL_LOOT";
    private const string UiTraceType = "EL_LOOT_UI";
    private const string CoreUiReadyPrefix = "2\x1E" + PageId + "\x1E";
    private const string CoreUiMsgPrefix = "3\x1E" + PageId + "\x1E" + MsgType + "\x1E";
    private const string CoreUiTracePrefix = "3\x1E" + PageId + "\x1E" + UiTraceType + "\x1E";

    private const string InstallBody =
        "try{" +
        "var f=document.getElementById('" + PageId + "');if(!f||!f.contentWindow)return 'ERR:noframe';" +
        "var w=f.contentWindow;var r=1;" +
        "if(!w.__ElInstalled){w.eval(__EL_PAGEJS__);r=2;}" +
        "if(typeof w.__elState!=='function')return 'ERR:noapi';" +
        "if(__EL_STATE__)w.__elState(__EL_STATE__);" +
        "return r+'|'+(w.document.getElementById('ellLootBtn')?'1':'0')+'|'+w.document.readyState+'|'+(f.style.display||'')+'|'+(f.style.visibility||'');" +
        "}catch(e){return 'ERR:'+(e&&e.message?e.message:String(e));}";

    private static string _pageJsJson;
    private static bool _warnInstall;
    private static bool _warnPush;
    private static bool _warnHook;
    private static bool _installed;
    private static bool _postDisaster;
    private static bool _rootHookReady;
    private static bool _lastOn;
    private static bool _syncPending;
    private static bool _forceInstall;
    private static bool _coreUiCallbackBound;
    private static int _syncGen;
    private static int _pendingGen;
    private static string _pendingSig = "";
    private static bool _pendingOn;
    private static string _stateSig = "";
    private static string _loggedSig = "";
    private static long _activeWorldId;
    private static long _sleepWorldId;
    private static IntPtr _dispatcherPtr;
    private static IntPtr _webViewPtr;
    private static IntPtr _boundVmPtr;
    private static IWebView _webView;

    private static UnityAction<Scene, LoadSceneMode> _sceneLoadedHandler;
    private static Il2CppSystem.Action _loadingEndHandler;
    private static Il2CppSystem.Action _battleLoadReadyHandler;
    private static Il2CppSystem.Action _mapJumpFinishedHandler;
    private static Il2CppSystem.Action<int> _updateMapConfigIdHandler;
    private static Il2CppSystem.Action _disasterTransitionHandler;
    private static Il2CppSystem.Action<int> _storyDoneHandler;
    private static Il2CppSystem.Action _battleResumedHandler;
    private static Il2CppSystem.Action<int, int> _eventChoiceSelectedHandler;
    private static Il2CppSystem.Action<int> _eventEndResultHandler;
    private static Il2CppSystem.Action _eventUiClosedHandler;
    private static Il2CppSystem.EventHandler<EventArgs<string>> _webMessageHandler;
    private static Il2CppSystem.Action<string> _coreUiCallbackHandler;
    private static Il2CppSystem.Action<string> _noopTraceHandler;

    internal static void Install()
    {
        if (_installed || !ExploreLootPlugin.Enabled.Value) return;
        _installed = true;
        try
        {
            _sceneLoadedHandler = DelegateSupport.ConvertDelegate<UnityAction<Scene, LoadSceneMode>>(
                new Action<Scene, LoadSceneMode>(OnSceneLoaded));
            SceneManager.add_sceneLoaded(_sceneLoadedHandler);
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "场景事件订阅失败", e); }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureEventHooks();
        try
        {
            if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated)
            {
                _postDisaster = false;
                _lastOn = false;
                _syncGen++;
                _pendingGen = 0;
                _stateSig = "";
                _loggedSig = "";
                _activeWorldId = 0;
                _sleepWorldId = 0;
                DetachWebView();
                ClearCallbackBind();
            }
        }
        catch { }
    }

    private static void EnsureEventHooks()
    {
        if (!ExploreLootPlugin.Enabled.Value) return;
        try
        {
            var ed = BaseSingleton<EventDispatcher>.Instance;
            if (ed == null || ed.Pointer == _dispatcherPtr) return;

            _loadingEndHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnBattleEnter));
            _battleLoadReadyHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnBattleEnter));
            _mapJumpFinishedHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnMapChanged));
            _updateMapConfigIdHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int>>(new Action<int>(_ => OnMapChanged()));
            _disasterTransitionHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnDisasterTransition));
            _storyDoneHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int>>(new Action<int>(LootStories.OnStoryDone));
            _battleResumedHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(LootStories.OnBattleResumed));
            _eventChoiceSelectedHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int, int>>(new Action<int, int>(LootStories.OnEventChoiceSelected));
            _eventEndResultHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int>>(new Action<int>(LootStories.OnEventEndResult));
            _eventUiClosedHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(LootStories.OnEventUiClosed));

            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Common.LoadingEnd, _loadingEndHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Lifecycle.BattleLoadReady, _battleLoadReadyHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_MapJump.MapJumpFinished, _mapJumpFinishedHandler);
            ed.RegisterNotify_Global<int>(EventEntityId, EnumNotify_MapJump.UpdateMapConfigId, _updateMapConfigIdHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Disaster.DisasterTransitionStart, _disasterTransitionHandler);
            ed.RegisterNotify_Global<int>(EventEntityId, EnumNotify_Guide.PromptTrigger_StoryCompleted, _storyDoneHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_Lifecycle.ResumeBattleLogic, _battleResumedHandler);
            ed.RegisterNotify_Global<int, int>(EventEntityId, EnumNotify_DynamicEvent.DynamicEvent_ChoiceSelected, _eventChoiceSelectedHandler);
            ed.RegisterNotify_Global<int>(EventEntityId, EnumNotify_DynamicEvent.DynamicEvent_EndResult, _eventEndResultHandler);
            ed.RegisterNotify_Global(EventEntityId, EnumNotify_DynamicEvent.DynamicEvent_ChoiceUIClosed, _eventUiClosedHandler);
            _dispatcherPtr = ed.Pointer;
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "游戏事件注册异常", e); }
    }

    private static void OnBattleEnter()
    {
        if (!ExploreLootPlugin.Enabled.Value) return;
        if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated) return;
        long wid = CurrentWorldId();
        if (!IsPostDisasterNow())
        {
            _postDisaster = false;
            _lastOn = false;
            _syncGen++;
            _pendingGen = 0;
            _stateSig = "";
            _loggedSig = "";
            _activeWorldId = 0;
            LootStories.Clear();
            DetachWebView();
            ClearCallbackBind();
            if (wid != _sleepWorldId)
            {
                _sleepWorldId = wid;
                ExploreLootPlugin.Log.LogInfo("[ElLoot] 非灾后档，休眠");
            }
            return;
        }
        _sleepWorldId = 0;
        bool newWorld = !_postDisaster || wid != _activeWorldId;
        if (newWorld)
        {
            _activeWorldId = wid;
            _syncGen++;
            _pendingGen = 0;
            _stateSig = "";
            _loggedSig = "";
            LootStories.Clear();
            ClearCallbackBind();
        }
        _postDisaster = true;
        AttachWebView();
        ScheduleSync(newWorld || string.IsNullOrEmpty(_stateSig));
    }

    private static void OnMapChanged()
    {
        if (!_postDisaster || !ExploreLootPlugin.Enabled.Value) return;
        LootStories.Clear();
        ScheduleSync(false);
    }

    private static void OnDisasterTransition()
    {
        bool wasActive = _postDisaster;
        bool wasOn = _lastOn;
        OnBattleEnter();
        if (!wasActive || _postDisaster) return;
        if (wasOn) Push("__elState", "{\"on\":false,\"diag\":\"NotPostDisaster\"}");
        ExploreLootPlugin.Log.LogInfo("[ElLoot] 世界状态切换，进入休眠");
    }

    private static void ScheduleSync(bool forceInstall)
    {
        _syncPending = true;
        if (forceInstall) _forceInstall = true;
        ElRunner.Wake();
    }

    internal static void FlushSync()
    {
        if (!_syncPending) return;
        bool force = _forceInstall;
        _syncPending = false;
        _forceInstall = false;
        if (!_postDisaster || !ExploreLootPlugin.Enabled.Value) return;

        AttachWebView();
        if (!BindCoreUiCallback()) return;

        LootContext ctx = null;
        LootAvail avail;
        try
        {
            ctx = LootContextResolver.Resolve();
            avail = LootContextResolver.Check(ctx);
        }
        catch
        {
            avail = LootAvail.NotReady;
        }
        if (avail == LootAvail.NotPostDisaster)
        {
            OnDisasterTransition();
            return;
        }

        bool on = avail == LootAvail.Explore;
        var sig = avail + ":" + (ctx?.MapId ?? 0) + ":" + ((ctx?.Trunk ?? 0) > 0);
        if (!force && sig == _stateSig) return;

        var web = GetWebView();
        if (web == null) return;
        if (_pageJsJson == null)
        {
            _pageJsJson = InjectorSupport.LoadPageJs();
            if (_pageJsJson == null) return;
        }
        EnsureRootHook(web);

        var diag = sig + " | " + LootContextResolver.Describe(ctx);
        if (sig != _loggedSig)
        {
            _loggedSig = sig;
            ExploreLootPlugin.Log.LogInfo("[ElLoot] 状态 " + diag);
        }

        int gen = ++_syncGen;
        _pendingGen = gen;
        _pendingSig = sig;
        _pendingOn = on;
        var stateArg = "{\"on\":" + Bool(on) + ",\"demolish\":" + Bool(ExploreLootPlugin.DemolishFurniture.Value) + ",\"diag\":\"" + InjectorSupport.JsEscape(diag) + "\"}";
        var script =
            "(function(){" +
            "var st=" + stateArg + ";window.__ElRootState=st;" +
            "var r=(typeof window.__ElRootInstall==='function')?window.__ElRootInstall():(function(){" +
            InstallBody.Replace("__EL_PAGEJS__", _pageJsJson).Replace("__EL_STATE__", "st") +
            "})();" +
            "try{if(window.vuplex&&window.vuplex.postMessage)window.vuplex.postMessage('3\\x1E" + PageId + "\\x1E" + UiTraceType + "\\x1E'+JSON.stringify({ev:'push',gen:" + gen + ",r:r}));}catch(e){}" +
            "})()";
        try
        {
            web.ExecuteJavaScript(script, null);
        }
        catch (Exception e) { WarnOnce(ref _warnInstall, "注入异常", e); }
    }

    private static void EnsureRootHook(IWebView web)
    {
        if (_rootHookReady) return;
        var js =
            "(function(){var post=function(o){try{if(window.vuplex&&window.vuplex.postMessage)window.vuplex.postMessage('3\\x1E" + PageId + "\\x1E" + UiTraceType + "\\x1E'+JSON.stringify(o));}catch(e){}};" +
            "try{" +
            "if(window.__ElRootHook){post({ev:'roothook',r:'2'});return;}" +
            "window.__ElRootHook=true;window.__ElRootState=null;window.__ElRootPageJs=" + _pageJsJson + ";" +
            "window.__ElRootInstall=function(){" + InstallBody.Replace("__EL_PAGEJS__", "window.__ElRootPageJs").Replace("__EL_STATE__", "window.__ElRootState") + "};" +
            "var report=function(ev){post({ev:ev,r:window.__ElRootInstall()});};" +
            "var orig=window.notifyPageReady;" +
            "window.notifyPageReady=function(id){var ret=orig?orig.apply(this,arguments):undefined;if(id==='" + PageId + "')report('ready');return ret;};" +
            "var hookFrame=function(n){if(n&&n.id==='" + PageId + "')n.addEventListener('load',function(){report('load');});};" +
            "hookFrame(document.getElementById('" + PageId + "'));" +
            "var c=document.getElementById('iframe-container')||document.body;" +
            "if(window.MutationObserver&&c)new MutationObserver(function(ms){for(var i=0;i<ms.length;i++)for(var j=0;j<ms[i].addedNodes.length;j++)hookFrame(ms[i].addedNodes[j]);}).observe(c,{childList:true});" +
            "post({ev:'roothook',r:'1'});" +
            "}catch(e){post({ev:'roothook',r:'ERR:'+(e&&e.message?e.message:String(e))});}})()";
        try
        {
            web.ExecuteJavaScript(js, null);
        }
        catch (Exception e) { WarnOnce(ref _warnInstall, "根页面挂钩异常", e); }
    }

    private static void HandleTracePayload(string payload)
    {
        if (string.IsNullOrEmpty(payload)) return;
        if (payload.IndexOf("\"ev\":\"roothook\"", StringComparison.Ordinal) >= 0)
        {
            var r = ExtractStr(payload, "r");
            if (r == "1" || r == "2") _rootHookReady = true;
            InjectorSupport.Trace("roothook -> " + (r ?? "null"));
            return;
        }
        if (payload.IndexOf("\"ev\":\"push\"", StringComparison.Ordinal) >= 0)
        {
            var r = ExtractStr(payload, "r");
            int gen = ExtractInt(payload, "gen");
            if (gen == _pendingGen && _pendingGen > 0 && !string.IsNullOrEmpty(r) && (r[0] == '1' || r[0] == '2'))
            {
                _stateSig = _pendingSig;
                _lastOn = _pendingOn;
            }
            InjectorSupport.Trace("push on=" + Bool(_pendingOn) + " " + _pendingSig + " -> " + (r ?? "null"));
            return;
        }
        InjectorSupport.Trace("page " + payload);
    }

    private static void AttachWebView()
    {
        var web = GetWebView();
        if (web == null) return;
        if (web.Pointer == _webViewPtr) return;
        DetachWebView();
        try
        {
            _webMessageHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.EventHandler<EventArgs<string>>>(
                new Action<Il2CppSystem.Object, EventArgs<string>>(OnWebMessage));
            web.add_MessageEmitted(_webMessageHandler);
            _webView = web;
            _webViewPtr = web.Pointer;
        }
        catch (Exception e) { WarnOnce(ref _warnHook, "WebView 事件订阅失败", e); }
    }

    private static void DetachWebView()
    {
        _rootHookReady = false;
        _syncGen++;
        _pendingGen = 0;
        if (_webView == null || _webMessageHandler == null)
        {
            _webView = null;
            _webViewPtr = IntPtr.Zero;
            return;
        }
        try { _webView.remove_MessageEmitted(_webMessageHandler); } catch { }
        _webView = null;
        _webViewPtr = IntPtr.Zero;
    }

    private static bool BindCoreUiCallback()
    {
        bool pagePresent = false;
        try
        {
            if (!BaseSingleton<ReduxUISystem>.IsInstanceCreated) return false;
            var map = BaseSingleton<ReduxUISystem>.Instance?.GetWebUILayer()?.PageMap;
            if (map == null || !map.TryGetValue(PageId, out var vm) || vm == null) return false;
            pagePresent = true;
            if (vm.Pointer == _boundVmPtr && _coreUiCallbackBound
                && vm.callbackMap != null && vm.callbackMap.ContainsKey(MsgType)
                && vm.callbackMap.ContainsKey(UiTraceType))
                return true;

            _coreUiCallbackHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(OnLootMessage));
            _noopTraceHandler ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<string>>(
                new Action<string>(_ => { }));
            vm.RegisterCallback(MsgType, _coreUiCallbackHandler);
            vm.RegisterCallback(UiTraceType, _noopTraceHandler);
            _boundVmPtr = vm.Pointer;
            _coreUiCallbackBound = true;
            return true;
        }
        catch (Exception e)
        {
            _coreUiCallbackBound = false;
            WarnOnce(ref _warnHook, PageId + " 回调绑定异常（已切消息兜底）", e);
            return pagePresent;
        }
    }

    private static void ClearCallbackBind()
    {
        _boundVmPtr = IntPtr.Zero;
        _coreUiCallbackBound = false;
    }

    private static void OnWebMessage(Il2CppSystem.Object sender, EventArgs<string> e)
    {
        if (!_postDisaster || !ExploreLootPlugin.Enabled.Value) return;
        var msg = e?.Value;
        if (string.IsNullOrEmpty(msg) || msg.Length < 2 || msg[1] != '\x1E') return;
        char kind = msg[0];
        if (kind == '3' && msg.StartsWith(CoreUiTracePrefix, StringComparison.Ordinal))
        {
            HandleTracePayload(msg.Substring(CoreUiTracePrefix.Length));
            return;
        }
        if (kind == '2' && msg.StartsWith(CoreUiReadyPrefix, StringComparison.Ordinal))
        {
            _syncGen++;
            _pendingGen = 0;
            ClearCallbackBind();
            ScheduleSync(true);
            return;
        }
        if (kind == '1')
        {
            _rootHookReady = false;
            _syncGen++;
            _pendingGen = 0;
            ClearCallbackBind();
            ScheduleSync(true);
            return;
        }
        if (!_coreUiCallbackBound && kind == '3' && msg.StartsWith(CoreUiMsgPrefix, StringComparison.Ordinal))
        {
            OnLootMessage(msg.Substring(CoreUiMsgPrefix.Length));
        }
    }

    private static void OnLootMessage(string json)
    {
        if (!_postDisaster || !ExploreLootPlugin.Enabled.Value || string.IsNullOrEmpty(json)) return;
        if (json.IndexOf("\"run\"", StringComparison.Ordinal) >= 0)
            LootEngine.Enqueue(LootReq.Run);
        else if (json.IndexOf("\"scan\"", StringComparison.Ordinal) >= 0)
            LootEngine.Enqueue(LootReq.Scan);
    }

    private static bool IsPostDisasterNow()
    {
        try
        {
            if (!BaseSingleton<BattleLogicWorld>.IsInstanceCreated) return false;
            var gtm = BaseSingleton<BattleLogicWorld>.Instance?._GameTimeManager;
            return gtm != null && (int)gtm.WorldStateType == 2;
        }
        catch { return false; }
    }

    private static long CurrentWorldId()
    {
        try
        {
            return BaseSingleton<BattleLogicWorld>.IsInstanceCreated
                ? BaseSingleton<BattleLogicWorld>.Instance?.InstanceId ?? 0
                : 0;
        }
        catch { return 0; }
    }

    internal static void PushAsk(LootResult r)
    {
        Push("__elAsk", "{\"ground\":" + r.Ground + ",\"box\":" + r.Box + ",\"demolish\":" + r.Demolish + ",\"trunk\":" + Bool(r.HasTrunk)
            + ",\"demolishOn\":" + Bool(ExploreLootPlugin.DemolishFurniture.Value)
            + ",\"openLock\":" + Bool(ExploreLootPlugin.OpenLocked.Value) + ",\"openPry\":" + Bool(ExploreLootPlugin.OpenPried.Value)
            + ",\"autoStory\":" + Bool(ExploreLootPlugin.AutoStory.Value) + "}");
    }

    internal static void PushResult(LootResult r)
    {
        Push("__elResult", "{\"bag\":" + r.Bag + ",\"trunk\":" + r.TrunkCount + ",\"demolished\":" + r.Demolished
            + ",\"left\":" + r.Left + ",\"kept\":" + r.Kept + ",\"story\":" + r.Story
            + ",\"lpUsed\":" + r.LockpickUsed + ",\"lpMiss\":" + r.LockpickShort + ",\"pryMiss\":" + r.CrowbarShort
            + ",\"ms\":" + r.Ms + "}");
    }

    internal static void PushDiag(string text)
    {
        try
        {
            var web = GetWebView();
            if (web == null) return;
            web.ExecuteJavaScript(
                "(function(){var f=document.getElementById('" + PageId + "');var w=f&&f.contentWindow;" +
                "if(w&&w.__ElInstalled)w.__elDiagText=\"" + InjectorSupport.JsEscape(text ?? "") + "\";})()", null);
        }
        catch { }
    }

    internal static void PushToast(string text)
    {
        Push("__elToast", "{\"text\":\"" + InjectorSupport.JsEscape(text ?? "") + "\"}");
    }

    private static string Bool(bool v)
    {
        return v ? "true" : "false";
    }

    private static void Push(string func, string args)
    {
        try
        {
            var web = GetWebView();
            if (web == null) return;
            var js =
                "(function(){try{var f=document.getElementById('" + PageId + "');if(!f||!f.contentWindow)return;" +
                "var w=f.contentWindow;if(!w.__ElInstalled)return;if(typeof w." + func + "!=='function'){" +
                "if(window.vuplex&&window.vuplex.postMessage)window.vuplex.postMessage('3\\x1E" + PageId + "\\x1E" + UiTraceType + "\\x1E{\"ev\":\"push_err\",\"fn\":\"" + func + "\",\"r\":\"1\"}');return;}" +
                "w." + func + "(" + args + ");}catch(e){try{if(window.vuplex&&window.vuplex.postMessage)window.vuplex.postMessage('3\\x1E" + PageId + "\\x1E" + UiTraceType + "\\x1E'+JSON.stringify({ev:'push_err',fn:'" + func + "',r:e&&e.message?e.message:String(e)}));}catch(_){}}})()";
            web.ExecuteJavaScript(js, null);
        }
        catch (Exception e) { WarnOnce(ref _warnPush, "推送异常: " + func, e); }
    }

    private static string ExtractStr(string json, string field)
    {
        var tag = "\"" + field + "\"";
        int p = json.IndexOf(tag, StringComparison.Ordinal);
        if (p < 0) return null;
        int c = json.IndexOf(':', p + tag.Length);
        if (c < 0) return null;
        int q1 = json.IndexOf('"', c + 1);
        if (q1 < 0) return null;
        int q2 = q1 + 1;
        while (q2 < json.Length)
        {
            if (json[q2] == '\\') { q2 += 2; continue; }
            if (json[q2] == '"') break;
            q2++;
        }
        return q2 < json.Length ? json.Substring(q1 + 1, q2 - q1 - 1) : null;
    }

    private static int ExtractInt(string json, string field)
    {
        var tag = "\"" + field + "\"";
        int p = json.IndexOf(tag, StringComparison.Ordinal);
        if (p < 0) return 0;
        int c = json.IndexOf(':', p + tag.Length);
        if (c < 0) return 0;
        int s = c + 1;
        while (s < json.Length && (char.IsWhiteSpace(json[s]) || json[s] == '"')) s++;
        int v = 0;
        bool any = false;
        while (s < json.Length && char.IsDigit(json[s])) { v = v * 10 + (json[s] - '0'); s++; any = true; }
        return any ? v : 0;
    }

    private static void WarnOnce(ref bool flag, string what, Exception e)
    {
        if (flag) return;
        flag = true;
        ExploreLootPlugin.Log.LogWarning("[ElLoot] " + what + (e != null ? ": " + e.Message : ""));
    }

    internal static IWebView GetWebView()
    {
        try
        {
            if (!BaseSingleton<ReduxUISystem>.IsInstanceCreated) return null;
            var rus = BaseSingleton<ReduxUISystem>.Instance;
            return rus?.GetWebUILayer()?.canvasWebViewPrefab?.WebView;
        }
        catch { return null; }
    }
}
