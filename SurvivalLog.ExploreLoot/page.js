(function () {
    if (window.__ElInstalled) return;
    window.__ElInstalled = true;

    var TOAST_MS = 3000;
    var TOAST_OUT_MS = 120;
    var BUSY_WATCHDOG_MS = 15000;
    var TEXT_TAIL_TRUNK = '背包装不下的进载具，仍装不下的留在原处。';
    var TEXT_TAIL_BAG = '背包装不下的留在原处。';
    var TEXT_TIP = '拾取本区域所有已加载楼层的地上和容器物品';
    var TEXT_TIP_DEMOLISH = '，并拆除可拆家具';
    var ICON = 'M19 3H4.99c-1.11 0-1.98.9-1.98 2L3 19c0 1.1.88 2 1.99 2H19c1.1 0 2-.9 2-2V5c0-1.1-.9-2-2-2zm0 12h-4c0 1.66-1.35 3-3 3s-3-1.34-3-3H4.99V5H19v10zm-3-5h-2V7h-4v3H8l4 4 4-4z';

    var CSS = ''
        + '#ellAsk{position:fixed;top:0;left:0;right:0;bottom:0;z-index:10000;display:none;align-items:center;justify-content:center;background:rgba(0,0,0,0.4);pointer-events:auto;font-family:"Microsoft YaHei","PingFang SC","Noto Sans SC",sans-serif;}'
        + '#ellAsk .ell-card{width:430px;max-width:90vw;box-sizing:border-box;background:linear-gradient(168deg,rgba(34,34,36,0.94) 0%,rgba(20,20,22,0.96) 100%);border:1px solid rgba(255,255,255,0.15);border-radius:14px;box-shadow:0 12px 40px rgba(0,0,0,0.5);overflow:hidden;color:#fff;pointer-events:auto;animation:ell-slide-up .18s ease-out both;}'
        + '@keyframes ell-slide-up{from{opacity:0;transform:translateY(12px)}to{opacity:1;transform:translateY(0)}}'
        + '#ellAsk .ell-header{min-height:54px;display:flex;align-items:center;justify-content:center;padding:0 26px;border-bottom:1px solid rgba(255,255,255,0.08);font-size:18px;font-weight:600;color:#eee;letter-spacing:.5px;}'
        + '#ellAsk .ell-body{padding:24px 26px;font-size:15px;color:#ddd;line-height:1.7;text-align:center;}'
        + '#ellAsk .ell-buttons{padding:18px 26px;display:flex;justify-content:center;gap:60px;border-top:1px solid rgba(255,255,255,0.05);}'
        + '#ellAsk .ell-btn{font-family:inherit;font-size:15px;font-weight:700;height:44px;min-width:124px;padding:0 28px;border-radius:8px;display:flex;align-items:center;justify-content:center;cursor:pointer;transition:all .16s ease;}'
        + '#ellAsk .ell-btn-cancel{background:linear-gradient(180deg,rgba(58,58,60,0.9) 0%,rgba(38,38,40,0.92) 100%);border:1px solid rgba(255,255,255,0.18);color:#dde2f0;}'
        + '#ellAsk .ell-btn-cancel:hover{filter:brightness(1.12);}'
        + '#ellAsk .ell-btn-ok{background:linear-gradient(180deg,#FFD54F 0%,#FFC107 100%);color:#1a1a1a;border:1px solid rgba(255,213,79,0.55);box-shadow:0 0 16px rgba(255,193,7,0.28),inset 0 1px 0 rgba(255,255,255,0.3);}'
        + '#ellAsk .ell-btn-ok:hover{filter:brightness(1.06);transform:translateY(-1px);}'
        + '#ellAsk .ell-btn:active{transform:translateY(1px);}'
        + '#ellAsk button:focus-visible,#ellLootBtn:focus-visible{outline:2px solid currentColor;outline-offset:2px;}'
        + '#ellLootBtn:disabled{opacity:0.5;filter:none!important;transform:none!important;cursor:default;}'
        + '#ellToast{position:fixed;top:16vh;left:50%;transform:translateX(-50%);z-index:10001;display:none;box-sizing:border-box;max-width:86vw;padding:10px 18px;background:linear-gradient(168deg,rgba(34,34,36,0.95) 0%,rgba(20,20,22,0.97) 100%);border:1px solid rgba(255,255,255,0.15);border-radius:8px;box-shadow:0 4px 16px rgba(0,0,0,0.5);color:#ddd;font-family:"Microsoft YaHei","PingFang SC","Noto Sans SC",sans-serif;font-size:15px;line-height:1.5;text-align:center;pointer-events:none;opacity:1;transition:opacity 180ms ease;}'
        + '#ellToast.ell-toast-out{opacity:0;transition:opacity 120ms ease;}';

    var wrap = null;
    var btn = null;
    var overlay = null;
    var toastTimer = null;
    var toastOutTimer = null;
    var busyTimer = null;
    var lastOn = false;
    var lastDemolish = true;

    function $(id) {
        return overlay ? overlay.querySelector('#' + id) : null;
    }

    function request(kind) {
        window.parent.postMessage({ type: 'EL_LOOT', data: { kind: kind }, sourcePageId: 'CoreUI1' }, '*');
    }

    function setBusy(on) {
        if (busyTimer) { clearTimeout(busyTimer); busyTimer = null; }
        if (btn) btn.disabled = on;
        if (!on) return;
        busyTimer = setTimeout(function () {
            busyTimer = null;
            if (btn) btn.disabled = false;
        }, BUSY_WATCHDOG_MS);
    }

    function closeAsk() {
        var ask = $('ellAsk');
        if (!ask) return;
        ask.style.display = 'none';
    }

    function askText(a) {
        var openLock = !(a && a.openLock === false);
        var openPry = !(a && a.openPry === false);
        var text = '将拾取本区域所有已加载楼层中地上和容器里的物品';
        if (openLock && openPry) text += '（含上锁容器，不消耗开锁器和撬棍）';
        else if (openPry) text += '（上锁容器正常消耗开锁器，需撬开的不用撬棍直接打开）';
        else if (openLock) text += '（上锁容器不用开锁器直接打开，需撬开的需带 1 把撬棍且不消耗）';
        else text += '（上锁容器正常消耗开锁器，需撬开的需带 1 把撬棍且不消耗）';
        if (a && a.demolishOn) text += '，并拆除所有带拆除操作的家具（含障碍物和门），材料直接进背包';
        if (a && a.autoStory) text += '，并逐段自动打开家具剧情（注意：自动触发存在跳过或无法触发部分剧情的风险）';
        return text + '。';
    }

    function tipText() {
        return TEXT_TIP + (lastDemolish ? TEXT_TIP_DEMOLISH : '');
    }

    function openAsk(a) {
        ensureOverlay();
        if (!overlay) return;
        $('ellAskBody').textContent = askText(a) + (a && a.trunk ? TEXT_TAIL_TRUNK : TEXT_TAIL_BAG);
        $('ellAsk').style.display = 'flex';
    }

    function showToast(text, duration) {
        ensureOverlay();
        if (!overlay) return;
        var t = $('ellToast');
        t.textContent = text;
        t.classList.remove('ell-toast-out');
        t.style.display = 'block';
        if (toastTimer) clearTimeout(toastTimer);
        if (toastOutTimer) clearTimeout(toastOutTimer);
        toastTimer = setTimeout(function () {
            t.classList.add('ell-toast-out');
            toastOutTimer = setTimeout(function () { t.style.display = 'none'; }, TOAST_OUT_MS);
        }, duration || TOAST_MS);
    }

    function resultText(r) {
        var trunk = r.trunk | 0;
        var picked = (r.bag | 0) + trunk;
        var demolished = r.demolished | 0;
        var left = r.left | 0;
        var kept = r.kept | 0;
        var story = r.story | 0;
        var lpUsed = r.lpUsed | 0;
        var lpMiss = r.lpMiss | 0;
        var pryMiss = r.pryMiss | 0;
        var parts = [];
        if (picked === 0 && demolished === 0 && story === 0) {
            if (left > 0 || kept > 0 || (lpMiss === 0 && pryMiss === 0)) parts.push('背包已满，物品留在原地');
        } else {
            var main = '拾取 ' + picked + ' 件';
            if (trunk > 0) main += '，其中载具 ' + trunk + ' 件';
            parts.push(main);
            if (lpUsed > 0) parts.push('消耗 ' + lpUsed + ' 个开锁器');
            if (demolished > 0) parts.push('拆除 ' + demolished + ' 件家具');
            if (left > 0) parts.push(left + ' 件留在原处');
            if (kept > 0) parts.push(kept + ' 件家具未拆');
        }
        if (lpMiss > 0) parts.push('开锁器不足，' + lpMiss + ' 个加锁柜子未开');
        if (pryMiss > 0) parts.push('缺少撬棍，' + pryMiss + ' 个需撬开容器未开');
        if (story > 0) parts.push('已打开 ' + story + ' 段剧情');
        return parts.join('，');
    }

    function ensureOverlay() {
        if (overlay || !document.body) return;
        overlay = document.createElement('div');
        overlay.id = 'ellOverlay';
        overlay.innerHTML = ''
            + '<div id="ellAsk" data-interactive>'
            + '<div class="ell-card" role="dialog" aria-modal="true" aria-labelledby="ellAskTitle">'
            + '<div id="ellAskTitle" class="ell-header">一键拾取</div>'
            + '<div id="ellAskBody" class="ell-body"></div>'
            + '<div class="ell-buttons">'
            + '<button id="ellAskCancel" class="ell-btn ell-btn-cancel">取消</button>'
            + '<button id="ellAskOk" class="ell-btn ell-btn-ok">确认拾取</button>'
            + '</div></div></div>'
            + '<div id="ellToast"></div>';
        document.body.appendChild(overlay);
        $('ellAskCancel').addEventListener('click', function () { closeAsk(); setBusy(false); });
        $('ellAskOk').addEventListener('click', function () { closeAsk(); request('run'); });
        $('ellAsk').addEventListener('click', function (ev) {
            if (ev.target !== this) return;
            closeAsk();
            setBusy(false);
        });
    }

    function mount() {
        if (document.getElementById('ellLootBtn')) return true;
        var app = document.getElementById('app');
        var host = (app && app.__vue_app__ && document.querySelector('.vertical-tools')) || document.querySelector('.bottom-left');
        if (!host || !document.body) return false;
        if (!document.getElementById('ellCss')) {
            var css = document.createElement('style');
            css.id = 'ellCss';
            css.textContent = CSS;
            (document.head || document.documentElement).appendChild(css);
        }
        wrap = document.createElement('div');
        wrap.id = 'ellWrap';
        wrap.style.display = lastOn ? '' : 'none';
        wrap.innerHTML = ''
            + '<button id="ellLootBtn" class="ui-btn icon-sq interactive-btn has-entry-tip" data-interactive aria-label="一键拾取">'
            + '<svg class="icon-svg" viewBox="0 0 24 24" aria-hidden="true">'
            + '<path d="' + ICON + '"></path>'
            + '</svg>'
            + '<div class="entry-tip">'
            + '<div class="entry-tip-title">一键拾取</div>'
            + '<div class="entry-tip-body" id="ellTipBody">' + tipText() + '</div>'
            + '</div>'
            + '</button>';
        btn = wrap.getElementsByTagName('button')[0];
        btn.addEventListener('click', function () {
            setBusy(true);
            request('scan');
        });
        host.insertBefore(wrap, host.firstChild);
        return true;
    }

    var mountObserver = null;

    function ensureMount() {
        if (mount()) return true;
        if (mountObserver || !window.MutationObserver) return false;
        mountObserver = new MutationObserver(function () {
            if (!mount()) return;
            mountObserver.disconnect();
            mountObserver = null;
        });
        mountObserver.observe(document, { childList: true, subtree: true });
        return false;
    }

    window.__ellMount = function () { return ensureMount(); };

    window.__elState = function (s) {
        var on = !!(s && s.on);
        lastOn = on;
        lastDemolish = !(s && s.demolish === false);
        var tip = document.getElementById('ellTipBody');
        if (tip) tip.textContent = tipText();
        if (s && typeof s.diag === 'string') window.__elDiagText = s.diag;
        ensureMount();
        if (wrap) wrap.style.display = on ? '' : 'none';
        if (!on) closeAsk();
    };

    window.__elAsk = function (a) {
        setBusy(false);
        openAsk(a);
    };

    window.__elResult = function (r) {
        closeAsk();
        setBusy(false);
        r = r || {};
        showToast(resultText(r), ((r.lpMiss | 0) > 0 || (r.pryMiss | 0) > 0) ? 4500 : TOAST_MS);
    };

    window.__elToast = function (t) {
        closeAsk();
        setBusy(false);
        showToast(t && t.text ? t.text : '');
    };

    ensureMount();
})();
