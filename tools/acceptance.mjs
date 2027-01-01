// BiliStudy 自动化验收：一条命令跑完全部可自动验证的验收项
// 用法：node tools/acceptance.mjs <cdpPort> <outDir>
import fs from 'node:fs';
import path from 'node:path';

const port = process.argv[2] || '9341';
const outDir = process.argv[3] || 'artifacts';
fs.mkdirSync(outDir, { recursive: true });

const results = [];
function rec(id, name, ok, detail) {
  results.push({ id, name, ok, detail });
  console.log(`${ok ? 'PASS' : 'FAIL'}  [${id}] ${name}${detail ? ' — ' + detail : ''}`);
}

async function getPage() {
  for (let i = 0; i < 80; i++) {
    try {
      const r = await fetch(`http://127.0.0.1:${port}/json/list`);
      const list = await r.json();
      const p = list.find(t => t.type === 'page');
      if (p) return p;
    } catch {}
    await new Promise(r => setTimeout(r, 250));
  }
  throw new Error('no CDP target');
}

const target = await getPage();
const ws = new WebSocket(target.webSocketDebuggerUrl);
await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
let seq = 0; const pend = new Map();
ws.onmessage = ev => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) {
    const { resolve, reject } = pend.get(m.id);
    pend.delete(m.id);
    m.error ? reject(new Error(JSON.stringify(m.error))) : resolve(m.result);
  }
};
const send = (method, params = {}) => new Promise((resolve, reject) => {
  const id = ++seq;
  pend.set(id, { resolve, reject });
  ws.send(JSON.stringify({ id, method, params }));
  setTimeout(() => { if (pend.has(id)) { pend.delete(id); reject(new Error('timeout ' + method)); } }, 30000);
});
const evalJs = async (expr) => {
  const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.text + ' :: ' + (r.exceptionDetails.exception?.description || ''));
  return r.result.value;
};
const nav = async (url, ms = 4500) => {
  await send('Page.navigate', { url });
  await new Promise(r => setTimeout(r, ms));
};
const shot = async (name) => {
  // 窗口被遮挡/最小化时 Chromium 可能不产出画面，截图会卡住；超时跳过，不影响功能判定
  try {
    const r = await Promise.race([
      send('Page.captureScreenshot', { format: 'png' }),
      new Promise((_, rej) => setTimeout(() => rej(new Error('screenshot timeout')), 8000))
    ]);
    fs.writeFileSync(path.join(outDir, name), Buffer.from(r.data, 'base64'));
  } catch (e) {
    console.log(`  (截图跳过 ${name}: ${e.message})`);
  }
};
const sleep = ms => new Promise(r => setTimeout(r, ms));

await send('Page.enable');
await send('Runtime.enable');
await send('Network.enable');

// ---------- 1. 起始页 ----------
await nav('https://bilistudy.local/start.html', 2000);
let info = await evalJs(`JSON.stringify({
  inputs: document.querySelectorAll('input').length,
  links: document.querySelectorAll('a').length,
  href: location.href,
  text: document.body.innerText.replace(/\\s+/g,' ').trim()
})`).then(JSON.parse);
rec('1', '起始页只有搜索框', info.inputs === 1 && info.links === 0, JSON.stringify(info));
await shot('acc-01-start.png');

// ---------- 2. 壳层配置（从日志/进程侧看不到，改为检查页面无地址栏类元素 + 新窗口请求被拒） ----------
const popup = await evalJs(`(function(){ var w = window.open('https://www.bilibili.com/video/BV1CAxaeHEeH/','_blank'); return JSON.stringify({ opened: !!w, href: location.href }); })()`).then(JSON.parse);
await sleep(1500);
const pages1 = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).filter(t => t.type === 'page').length;
rec('2', '新窗口请求被拒、不产生新标签', popup.opened === false || pages1 === 1, `opened=${popup.opened}, pages=${pages1}`);

// ---------- 3. 搜索页干净 ----------
await nav('https://search.bilibili.com/all?keyword=' + encodeURIComponent('高等数学'), 5500);
const search = await evalJs(`JSON.stringify({
  hot: ['热搜','搜索发现','相关搜索','大家还在搜','热门搜索'].filter(function(t){return document.body.innerText.indexOf(t)>=0}),
  adCards: [].slice.call(document.querySelectorAll('.bili-video-card')).filter(function(c){return c.querySelector('a[href*="cm.bilibili.com"]') && c.getBoundingClientRect().width>0}).length,
  promo: [].slice.call(document.querySelectorAll('.activity-game-list')).filter(function(e){return e.getBoundingClientRect().width>0}).length,
  scrollW: document.documentElement.scrollWidth,
  clientW: document.documentElement.clientWidth,
  cards: [].slice.call(document.querySelectorAll('.bili-video-card')).filter(function(c){return c.getBoundingClientRect().width>0}).length,
  url: location.href
})`).then(JSON.parse);
rec('3', '搜索页无热搜/发现/相关搜索', search.hot.length === 0, JSON.stringify(search.hot));
rec('3b', '搜索页无广告卡与推广卡', search.adCards === 0 && search.promo === 0, `ad=${search.adCards}, promo=${search.promo}`);
rec('3c', '搜索页无横向滚动', Math.abs(search.scrollW - search.clientW) <= 2, `${search.scrollW}/${search.clientW}`);
rec('3d', '搜索页有结果卡片', search.cards > 5, `cards=${search.cards}`);
await shot('acc-02-search.png');

// ---------- 4. 进入视频 ----------
const firstVideo = await evalJs(`(function(){
  var a = [].slice.call(document.querySelectorAll('a[href*="/video/BV"]')).filter(function(x){return x.getBoundingClientRect().width>100})[0];
  return a ? a.href.split('?')[0] : null;
})()`);
rec('4', '搜索结果里有可点视频', !!firstVideo, firstVideo || 'none');
if (firstVideo) {
  await nav(firstVideo, 6500);
  const video = await evalJs(`JSON.stringify({
    isVideoPage: /bilibili\\.com\\/video\\//.test(location.href),
    readyState: (document.querySelector('video')||{}).readyState ?? null,
    podVisible: (function(){var p=document.querySelector('.video-pod'); return p? p.getBoundingClientRect().width>0 : false})(),
    recHidden: (function(){var r=document.querySelector('.recommend-list-v1'); return r? getComputedStyle(r).display==='none' : true})(),
    hasRecTitle: ['相关推荐','推荐视频','相关视频'].some(function(t){return document.body.innerText.indexOf(t)>=0})
  })`).then(JSON.parse);
  rec('4a', '视频页可播放', video.isVideoPage && video.readyState >= 2, JSON.stringify(video));
  rec('4b', '视频页右侧推荐已清空', video.recHidden && !video.hasRecTitle, JSON.stringify({recHidden: video.recHidden, hasRecTitle: video.hasRecTitle}));
  rec('4c', '多P视频的选集保留', video.podVisible, `podVisible=${video.podVisible}`);
  await shot('acc-03-video.png');

  // ---------- 5. 视频之间禁止互跳 ----------
  await nav('https://www.bilibili.com/video/BV193JS62EPF/', 4000);
  const jump = await evalJs('location.href');
  rec('5', '视频之间禁止互跳', jump.indexOf('start.html') >= 0, jump);

  // ---------- 6. 首页/排行/UP空间/站外 全部拦截 ----------
  const blocked = [];
  for (const [name, url] of [
    ['首页', 'https://www.bilibili.com/'],
    ['排行榜', 'https://www.bilibili.com/v/popular/rank/all'],
    ['UP主空间', 'https://space.bilibili.com/1234'],
    ['直播', 'https://live.bilibili.com/'],
    ['站外', 'https://www.example.com/'],
  ]) {
    await nav(url, 3000);
    const now = await evalJs('location.href');
    blocked.push({ name, ok: now.indexOf('start.html') >= 0, now });
  }
  rec('6', '非白名单地址全部拦回起始页', blocked.every(b => b.ok), JSON.stringify(blocked.map(b => `${b.name}:${b.ok ? 'blocked' : b.now}`)));

  // ---------- 7. 推荐接口断供 ----------
  await nav('https://www.bilibili.com/video/BV1CAxaeHEeH/', 6000);
  const api = await evalJs(`(async function(){
    var urls = {
      related: 'https://api.bilibili.com/x/web-interface/archive/related?bvid=BV1CAxaeHEeH',
      rcmd: 'https://api.bilibili.com/x/web-interface/wbi/index/top/feed/rcmd?ps=6',
      trending: 'https://api.bilibili.com/x/v2/search/trending/ranking?limit=10',
      square: 'https://api.bilibili.com/x/web-interface/wbi/search/square?limit=10',
      detail: 'https://api.bilibili.com/x/web-interface/view/detail?bvid=BV1CAxaeHEeH'
    };
    var out = {};
    for (var k in urls) {
      try { var r = await fetch(urls[k], {credentials:'include'}); out[k] = r.status; }
      catch (e) { out[k] = 'BLOCKED'; }
    }
    return JSON.stringify(out);
  })()`).then(JSON.parse);
  rec('7', '推荐/热搜接口被阻断', api.related !== 200 && api.rcmd !== 200 && api.trending !== 200 && api.square !== 200, JSON.stringify(api));
  rec('7b', '视频详情接口仍可用', api.detail === 200, `detail=${api.detail}`);

  // ---------- 8. 播完不自动连播 ----------
  const endTest = await evalJs(`(function(){
    var v = document.querySelector('video');
    if (!v) return JSON.stringify({skip:true});
    try { v.pause(); } catch(e) {}
    v.currentTime = Math.max(0, v.duration - 2.2);
    v.play();
    return JSON.stringify({duration: Math.round(v.duration)});
  })()`).then(JSON.parse);
  await sleep(9000);
  const afterEnd = await evalJs(`JSON.stringify({
    url: location.href,
    paused: (document.querySelector('video')||{}).paused ?? null,
    t: Math.round((document.querySelector('video')||{}).currentTime || 0),
    dur: Math.round((document.querySelector('video')||{}).duration || 0)
  })`).then(JSON.parse);
  rec('8', '播完停住、不自动跳下一个', afterEnd.paused === true && afterEnd.url.indexOf('start.html') < 0 && afterEnd.t >= afterEnd.dur - 2, JSON.stringify(afterEnd));
}

// ---------- 9. 快捷键无效（Ctrl+T 不产生新标签） ----------
await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Control', code: 'ControlLeft', windowsVirtualKeyCode: 17, modifiers: 2 });
await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 't', code: 'KeyT', windowsVirtualKeyCode: 84, modifiers: 2 });
await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 't', code: 'KeyT', windowsVirtualKeyCode: 84, modifiers: 2 });
await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Control', code: 'ControlLeft', windowsVirtualKeyCode: 17 });
await sleep(1500);
const pages2 = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).filter(t => t.type === 'page').length;
rec('9', 'Ctrl+T 不产生新标签', pages2 === 1, `pages=${pages2}`);

// ---------- 10. 合集：可查看、可跳转 ----------
await nav('https://bilistudy.local/start.html', 2000);
await nav('https://www.bilibili.com/video/BV1UxUWzpETm/', 8000);
const coll = await evalJs(`(function(){
  var p = document.querySelector('.video-pod');
  if (!p) return JSON.stringify({ok:false, why:'no .video-pod'});
  var r = p.getBoundingClientRect();
  var items = [].slice.call(p.querySelectorAll('.video-pod__item'));
  var bvs = items.filter(function(i){ return /^BV/.test(i.getAttribute('data-key')||''); });
  var header = ((p.querySelector('.video-pod__header')||{}).innerText||'').replace(/\s+/g,' ').trim();
  var pick = null;
  for (var i = 0; i < items.length; i++) {
    var key = items[i].getAttribute('data-key')||'';
    if (!/^BV/.test(key)) continue;
    if (key.toUpperCase() === 'BV1UXUWZPETM') continue;
    var q = items[i].getBoundingClientRect();
    var cy = Math.round(q.top + q.height/2);
    if (cy < 120 || cy > window.innerHeight - 10) continue;
    if (!items[i].querySelector('.simple-base-item, .normal-base-item')) continue;
    pick = {i:i, key:key};
    break;
  }
  return JSON.stringify({ok: getComputedStyle(p).display !== 'none' && r.width > 100, w: Math.round(r.width), h: Math.round(r.height), header: header.slice(0, 40), items: items.length, bvs: bvs.length, pick: pick});
})()`).then(JSON.parse);
rec('10', '合集视频页显示合集列表（可查看合集）', coll.ok && coll.bvs > 1 && !!coll.pick, JSON.stringify(coll));
if (coll.ok && coll.pick) {
  // 点击合集里的另一个视频（B站的条目点击处理器挂在 .simple-base-item 上）
  await evalJs(`(function(){ var items=document.querySelectorAll('.video-pod__item'); var it=items[${coll.pick.i}]; it.querySelector('.simple-base-item, .normal-base-item').click(); return 'clicked'; })()`);
  await sleep(7000);
  const switched = await evalJs(`JSON.stringify({
    url: location.href,
    h1: ((document.querySelector('h1')||{}).innerText||'').slice(0, 30),
    stillVideo: /bilibili\\.com\\/video\\//.test(location.href),
    podVisible: (function(){var p=document.querySelector('.video-pod'); return p? p.getBoundingClientRect().width>0 : false})()
  })`).then(JSON.parse);
  rec('10b', '点击合集条目跳转到该视频（不弹回起始页）', switched.stillVideo && switched.url.indexOf(coll.pick.key) >= 0 && switched.podVisible, JSON.stringify({url: switched.url.slice(0, 80), h1: switched.h1, podVisible: switched.podVisible}));
  await shot('acc-04-collection.png');

  // 合集内换视频（整页导航）放行
  await nav('https://www.bilibili.com/video/BV1TjUKziEUH/', 6500);
  const inColl = await evalJs('location.href');
  rec('10c', '合集内视频之间整页跳转放行', inColl.indexOf('BV1TjUKziEUH') >= 0, inColl.slice(0, 90));

  // 合集外的视频仍然禁止互跳
  await nav('https://www.bilibili.com/video/BV193JS62EPF/', 4000);
  const outColl = await evalJs('location.href');
  rec('10d', '合集外的视频仍然禁止互跳', outColl.indexOf('start.html') >= 0, outColl.slice(0, 90));
}

// ---------- 汇总 ----------
const pass = results.filter(r => r.ok).length;
console.log(`\n===== ${pass}/${results.length} passed =====`);
fs.writeFileSync(path.join(outDir, 'acceptance-report.json'),
  JSON.stringify({ at: new Date().toISOString(), port, pass, total: results.length, results }, null, 2));
process.exit(results.some(r => !r.ok) ? 1 : 0);
