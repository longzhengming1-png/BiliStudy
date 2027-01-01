// BiliStudy 页面内守卫（由主程序以 AddScriptToExecuteOnDocumentCreated 注入）
// 四个职责：
//   1. 注入外部 CSS（兜底隐藏）
//   2. 按可见文本隐藏区块（热搜 / 搜索发现 / 相关搜索…，比类名抗改版）
//   3. 结构性隐藏播放器右侧整列推荐，并让播放区撑满
//   4. 阻止「无刷新跳视频」：拦截 history.pushState / replaceState
//   5. 关闭自动连播、隐藏片尾推荐浮层
(function () {
  'use strict';
  if (window.__BILISTUDY__) return;

  var CFG = __BILISTUDY_CFG__;

  var state = {
    config: CFG,
    styleEl: null,
    observer: null,
    timer: null,
    lastHref: location.href,
    hiddenCount: 0
  };
  window.__BILISTUDY__ = state;

  // ---------- 工具 ----------
  function isVideoUrl(url) {
    var m = /bilibili\.com\/video\/(BV[0-9A-Za-z]{10}|av\d+)/i.exec(url || '');
    return m ? m[1].toUpperCase() : null;
  }
  function isBangumiUrl(url) {
    var m = /bilibili\.com\/bangumi\/play\/(ep\d+|ss\d+)/i.exec(url || '');
    return m ? m[1].toUpperCase() : null;
  }
  function videoId(url) { return isVideoUrl(url) || isBangumiUrl(url); }
  function goStart() {
    try { location.replace(state.config.startPage); } catch (e) {}
  }
  function showAboutFallback() {
    try {
      var d = document.createElement('div');
      d.textContent = 'BiliStudy：只保留搜索与播放。规则在 rules.json，按 Alt+Home 回起始页。';
      d.style.cssText = 'position:fixed;left:50%;top:14px;transform:translateX(-50%);z-index:2147483647;' +
        'background:#00a1d6;color:#fff;padding:10px 18px;border-radius:20px;font-size:13px;';
      (document.body || document.documentElement).appendChild(d);
      setTimeout(function () { d.remove(); }, 4000);
    } catch (e) {}
  }

  function hide(el) {
    if (!el || el.nodeType !== 1) return false;
    if (el.getAttribute('data-bilistudy-hidden') === '1') return false;
    el.setAttribute('data-bilistudy-hidden', '1');
    el.style.setProperty('display', 'none', 'important');
    state.hiddenCount++;
    return true;
  }

  // ---------- 1. 全局 CSS ----------
  function applyCss() {
    if (!state.config.css) return;
    if (!state.styleEl || !state.styleEl.isConnected) {
      state.styleEl = document.createElement('style');
      state.styleEl.id = 'bilistudy-style';
      (document.head || document.documentElement).appendChild(state.styleEl);
    }
    if (state.styleEl.textContent !== state.config.css) {
      state.styleEl.textContent = state.config.css;
    }
  }

  // ---------- 2. 按文本隐藏 ----------
  function hideByText() {
    var texts = state.config.hideTexts || [];
    if (!texts.length) return;
    var candidates = document.querySelectorAll(
      'div,section,aside,h2,h3,h4,span,em,strong,a,li,header'
    );
    var norm = function (s) { return (s || '').replace(/\s+/g, ''); };
    var want = texts.map(norm);
    for (var i = 0; i < candidates.length; i++) {
      var el = candidates[i];
      if (el.getAttribute('data-bilistudy-hidden') === '1') continue;
      if (el.children.length > 3) continue;
      var t = norm(el.textContent);
      if (!t || t.length > 24) continue;
      if (want.indexOf(t) < 0) continue;
      // 从命中的标题向上找有实际面积的区块容器
      var node = el;
      for (var up = 0; up < 4 && node && node !== document.body; up++) {
        var r = node.getBoundingClientRect ? node.getBoundingClientRect() : null;
        if (r && r.width > 120 && r.height > 30) break;
        node = node.parentElement;
      }
      if (node && node !== document.body) hide(node);
    }
  }

  // ---------- 3. 隐藏右侧推荐，但保留「视频选集 / 合集」 ----------
  // 课程视频往往拆成几十个分P（视频选集），或者拆成多个视频放进一个合集（ugc_season）。
  // 这两类「换课」入口必须留着，否则没法换下一节课。所以这里不做整列隐藏，只精确移除推荐模块。
  function hideRecommendBlocks() {
    var killSel = [
      '.recommend-list-v1', '.recommend-list', '#reco_list',
      '.video-page-recommend', '.rcmd-list', '[class*="recommend-list"]',
      '.ad-report', '[class*="ad-floor"]', '.right-bottom-banner'
    ];
    for (var i = 0; i < killSel.length; i++) {
      var list = document.querySelectorAll(killSel[i]);
      for (var j = 0; j < list.length; j++) hide(list[j]);
    }

    // 视频选集（多P）/ 合集（多视频）/ 弹幕列表 这些模块不能被误伤。
    // 注意：不能只取第一个匹配——弹幕列表也带 video-pod-above-modules 类名，
    // 先取到它就会把真正的选集/合集当成推荐隐藏掉。
    var pods = document.querySelectorAll('.video-pod, .video-pod-above-modules');
    var rc = document.querySelector('.right-container');
    if (!rc) return;

    function podRelated(el) {
      for (var i = 0; i < pods.length; i++) {
        if (pods[i] === el || pods[i].contains(el) || el.contains(pods[i])) return true;
      }
      return false;
    }

    // 右栏里除 UP 面板 / 弹幕列表 / 视频选集 / 合集 之外的可见大块全部当推荐清掉
    var kids = rc.querySelectorAll('.right-container-inner > *, .right-container-inner > * > *');
    for (var k = 0; k < kids.length; k++) {
      var el = kids[k];
      if (el.getAttribute('data-bilistudy-hidden') === '1') continue;
      if (podRelated(el)) continue;
      if (el.tagName !== 'DIV') continue;
      var r = el.getBoundingClientRect();
      if (r.width < 200 || r.height < 60) continue;
      var txt = (el.innerText || '').replace(/\s+/g, ' ');
      // 有选集/合集/弹幕/UP 信息的留下
      if (/视频选集|弹幕列表|粉丝|投稿|发消息|关注/.test(txt)) continue;
      // 剩下的基本是推荐位
      if (/万|播放|弹幕|点赞/.test(txt) && txt.length > 40) hide(el);
    }
  }

  // ---------- 3.5 合集（B站 ugc_season）----------
  // 视频属于某个合集时，右栏的 .video-pod 列出合集里所有视频，条目的 data-key 就是 BV 号
  //（普通多P视频的 data-key 是 cid）。同一合集内的视频之间允许互跳，其它视频之间仍然禁止。
  function collectionInfo() {
    var set = {};
    var seasonId = null, title = '';
    try {
      var st = window.__INITIAL_STATE__;
      var season = st && st.videoData && st.videoData.ugc_season;
      if (season) {
        seasonId = season.id || null;
        title = season.title || '';
        var secs = season.sections || [];
        for (var i = 0; i < secs.length; i++) {
          var eps = secs[i].episodes || [];
          for (var j = 0; j < eps.length; j++) {
            if (eps[j].bvid) set[String(eps[j].bvid).toUpperCase()] = 1;
          }
        }
      }
    } catch (e) {}
    // DOM 兜底：合集模块里每个条目的 data-key 是 BV 号
    try {
      var items = document.querySelectorAll('.video-pod__item[data-key^="BV"]');
      for (var k = 0; k < items.length; k++) {
        set[String(items[k].getAttribute('data-key')).toUpperCase()] = 1;
      }
    } catch (e) {}
    return { seasonId: seasonId, title: title, set: set };
  }

  function sameCollection(curId, nextId) {
    if (!curId || !nextId || curId === nextId) return true;
    var info = collectionInfo();
    return !!(info.set[curId] && info.set[nextId]);
  }

  // 把当前视频所属合集告诉主程序（C# 的导航白名单据此放行同一合集内的跳转）
  function reportCollection() {
    var vid = videoId(location.href);
    if (!vid) return;
    var info = collectionInfo();
    var bvs = Object.keys(info.set).sort();
    var sig = vid + '|' + (info.seasonId || '') + '|' + bvs.join(',');
    if (sig === state.collectionSig) return;
    state.collectionSig = sig;
    try {
      if (window.chrome && window.chrome.webview && window.chrome.webview.postMessage) {
        window.chrome.webview.postMessage(JSON.stringify({
          type: 'collection', videoId: vid, seasonId: info.seasonId, title: info.title, bvs: bvs
        }));
      }
    } catch (e) {}
  }

  // ---------- 4. 关连播 / 隐藏片尾推荐 ----------
  function killAutoplay() {
    // 片尾推荐浮层、下一集按钮
    var killSel = [
      '.bpx-player-ending-panel', '.bpx-player-ending', '.bilibili-player-ending-panel',
      '.bpx-player-ctrl-next', '.bilibili-player-video-btn-next',
      '.bpx-player-ctrl-autonext', '.bilibili-player-video-btn-auto-play'
    ];
    for (var i = 0; i < killSel.length; i++) {
      var list = document.querySelectorAll(killSel[i]);
      for (var j = 0; j < list.length; j++) hide(list[j]);
    }
    // 播放器设置里「自动连播」三态按钮：若处于开启态则点掉
    var toggles = document.querySelectorAll(
      '.bpx-player-ctrl-autonext,.bilibili-player-video-btn-auto-play,[class*="autonext"]'
    );
    for (var t = 0; t < toggles.length; t++) {
      var el = toggles[t];
      var cls = el.className || '';
      if (/active|on\b|checked/i.test(cls) && !el.getAttribute('data-bilistudy-off')) {
        el.setAttribute('data-bilistudy-off', '1');
        try { el.click(); } catch (e) {}
      }
    }
    // 视频播完就停住，不给「下一集」机会
    var vids = document.querySelectorAll('video');
    for (var v = 0; v < vids.length; v++) {
      var video = vids[v];
      if (video.getAttribute('data-bilistudy-ended')) continue;
      video.setAttribute('data-bilistudy-ended', '1');
      video.addEventListener('playing', function () {
        if (this.getAttribute('data-bilistudy-ended') === '1') {
          this.setAttribute('data-bilistudy-ended', '2');
        }
      }, true);
    }
    // 关键：capture 阶段拦 ended，抢在播放器自己的「下一集」之前
    if (!state.endedHooked) {
      state.endedHooked = true;
      document.addEventListener('ended', function (e) {
        try {
          e.stopImmediatePropagation();
          e.preventDefault();
        } catch (err) {}
        var v = e.target;
        if (v && v.tagName === 'VIDEO') {
          try { v.pause(); } catch (err) {}
        }
      }, true);
    }
  }

  // ---------- 5. 无刷新跳视频拦截 ----------
  function installHistoryGuard() {
    if (!state.config.guardInPageLinks) return;
    ['pushState', 'replaceState'].forEach(function (name) {
      var orig = history[name];
      if (!orig || orig.__bilistudy) return;
      var wrapped = function (st, title, url) {
        try {
          var target = url ? String(url) : '';
          if (target) {
            var cur = location.href;
            var curId = videoId(cur);
            var nextId = videoId(new URL(target, cur).href);
            // 视频与视频之间互跳：同一合集内的放行，其余一律回起始页
            if (curId && nextId && curId !== nextId && !sameCollection(curId, nextId)) { goStart(); return; }
          }
        } catch (e) {}
        return orig.apply(history, arguments);
      };
      wrapped.__bilistudy = true;
      try { history[name] = wrapped; } catch (e) {}
    });

    // SPA 路由：地址变了但没触发导航，也检查一次；同时把合集变化同步给主程序
    state.timer = setInterval(function () {
      if (location.href !== state.lastHref) {
        var from = state.lastHref;
        state.lastHref = location.href;
        var a = videoId(from), b = videoId(location.href);
        if (a && b && a !== b && !sameCollection(a, b)) goStart();
      }
      reportCollection();
    }, 700);
  }

  // ---------- 5.5 顶栏裁剪：只留 logo / 搜索 / 登录 ----------
  function trimHeader() {
    // 一级导航：首页、番剧、直播、游戏中心、会员购、漫画、赛事、下载客户端
    var leftItems = document.querySelectorAll('.bili-header__bar .left-entry__item');
    for (var i = 0; i < leftItems.length; i++) {
      var t = (leftItems[i].innerText || '').trim();
      // 第一个带图标的元素是 B站 logo，保留它（点了会被导航策略捕获，等价于「回主页」）
      if (i === 0 && leftItems[i].querySelector('img,svg')) continue;
      hide(leftItems[i]);
    }
    // 右侧：只留登录 / 头像；消息、动态、收藏、历史、创作中心全部隐藏
    var rightItems = document.querySelectorAll('.bili-header__bar .right-entry__item');
    for (var j = 0; j < rightItems.length; j++) {
      var el = rightItems[j];
      var txt = (el.innerText || '').trim();
      if (/登录|注册/.test(txt) || el.querySelector('img')) continue;
      if (/上传|投稿|创作/.test(txt)) { hide(el); continue; }
      if (!txt) hide(el);
    }
    // 顶栏搜索框一律隐藏：搜索只从起始页发起（搜索页自己有页面内搜索栏）
    var center = document.querySelector('.center-search-container');
    if (center) hide(center);
  }

  // ---------- 5.6 广告 / 推广 ----------
  function hideAds() {
    var sel = [
      '.ad-report', '.strip-ad', '.left-banner', '.ad-feedback-menu-dropdown',
      '.bilibili-ad', '[class*="ad-report"]', '[class*="strip-ad"]'
    ];
    for (var i = 0; i < sel.length; i++) {
      var list = document.querySelectorAll(sel[i]);
      for (var j = 0; j < list.length; j++) hide(list[j]);
    }
    // 卡片角标是「广告」两个字的，整张卡隐藏
    var cards = document.querySelectorAll('.bili-video-card, .video-list-item, li');
    for (var c = 0; c < cards.length; c++) {
      var card = cards[c];
      if (card.children.length > 12) continue;
      var t = (card.innerText || '').replace(/\s+/g, ' ');
      if (t.indexOf('广告') < 0) continue;
      if (t.length > 120) continue;
      hide(card);
    }
  }

  // ---------- 6. 快捷键：Alt+← 返回、Alt+Home 回起始页 ----------
  function installHotkeys() {
    document.addEventListener('keydown', function (e) {
      if (e.altKey && e.key === 'ArrowLeft') {
        e.preventDefault(); try { history.back(); } catch (err) {}
      } else if (e.altKey && (e.key === 'Home' || e.key === 'h')) {
        e.preventDefault(); goStart();
      } else if (e.key === 'F1') {
        e.preventDefault();
        try { window.chrome && window.chrome.webview && window.chrome.webview.postMessage('about'); }
        catch (err) { showAboutFallback(); }
      }
    }, true);
  }

  // ---------- 调度 ----------
  var pending = false;
  function sweep() {
    if (pending) return;
    pending = true;
    var done = false;
    function run() {
      if (done) return;
      done = true;
      pending = false;
      applyCss();
      trimHeader();
      hideAds();
      hideByText();
      hideRecommendBlocks();
      killAutoplay();
      reportCollection();
    }
    // 窗口被最小化 / 被其他窗口完全遮挡时 requestAnimationFrame 不会触发，
    // 只靠 rAF 会让 pending 永远卡住、后续的 DOM 变化全部漏掉，所以加一个定时器兜底。
    var timer = setTimeout(run, 150);
    var raf = window.requestAnimationFrame || function (f) { return setTimeout(f, 16); };
    raf(function () { clearTimeout(timer); run(); });
  }

  function blockNewWindowClicks() {
    document.addEventListener('mousedown', function (e) {
      if (e.button === 1) e.preventDefault();
    }, true);
    document.addEventListener('auxclick', function (e) {
      if (e.button === 1 && e.target && e.target.closest && e.target.closest('a')) e.preventDefault();
    }, true);
  }

  function boot() {
    blockNewWindowClicks();
    applyCss();
    installHistoryGuard();
    installHotkeys();
    sweep();
    // 首屏抖动：多扫几轮
    var tries = 0;
    var iv = setInterval(function () {
      sweep();
      if (++tries > 20) clearInterval(iv);
    }, 400);
    // 持续观察 DOM 变化（节流）
    try {
      state.observer = new MutationObserver(function () { sweep(); });
      state.observer.observe(document.documentElement, { childList: true, subtree: true });
    } catch (e) {}
    window.addEventListener('resize', function () { sweep(); });
  }

  // 供 C# 热更新规则
  state.updateConfig = function (json) {
    try {
      state.config = typeof json === 'string' ? JSON.parse(json) : json;
      applyCss();
      // 清掉旧的隐藏标记，让新规则重新判定
      var marked = document.querySelectorAll('[data-bilistudy-hidden="1"]');
      for (var i = 0; i < marked.length; i++) {
        marked[i].removeAttribute('data-bilistudy-hidden');
        marked[i].style.removeProperty('display');
      }
      sweep();
    } catch (e) {}
  };

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', boot, { once: true });
  } else {
    boot();
  }
})();
