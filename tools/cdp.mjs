// BiliStudy CDP 验收驱动
// 用法：node cdp.mjs <port> <command> [...args]
// 命令：
//   targets                       列出页面
//   eval <js>                     在当前页执行 JS，打印结果
//   nav <url>                     导航
//   wait <ms>                     等待
//   shot <path>                   截图
//   info                          打印当前 URL / 标题
const port = process.argv[2];
const cmd = process.argv[3];
const arg = process.argv[4];

async function getTarget() {
  for (let i = 0; i < 100; i++) {
    try {
      const r = await fetch(`http://127.0.0.1:${port}/json/list`);
      const list = await r.json();
      const page = list.find(t => t.type === 'page');
      if (page) return page;
    } catch (e) {}
    await new Promise(r => setTimeout(r, 200));
  }
  throw new Error('no CDP target on port ' + port);
}

class CDP {
  constructor(ws) { this.ws = ws; this.id = 0; this.pending = new Map(); }
  static async connect(url) {
    const ws = new WebSocket(url);
    await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
    const cdp = new CDP(ws);
    ws.onmessage = (ev) => {
      const msg = JSON.parse(ev.data);
      if (msg.id && cdp.pending.has(msg.id)) {
        const { resolve, reject } = cdp.pending.get(msg.id);
        cdp.pending.delete(msg.id);
        msg.error ? reject(new Error(JSON.stringify(msg.error))) : resolve(msg.result);
      }
    };
    return cdp;
  }
  send(method, params = {}) {
    const id = ++this.id;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify({ id, method, params }));
      setTimeout(() => {
        if (this.pending.has(id)) { this.pending.delete(id); reject(new Error('timeout ' + method)); }
      }, 60000);
    });
  }
}

const target = await getTarget();
const cdp = await CDP.connect(target.webSocketDebuggerUrl);
await cdp.send('Page.enable');
await cdp.send('Runtime.enable');

function out(x) { process.stdout.write(typeof x === 'string' ? x : JSON.stringify(x, null, 2)); }

if (cmd === 'targets') {
  const r = await fetch(`http://127.0.0.1:${port}/json/list`);
  out(await r.json());
} else if (cmd === 'eval') {
  const r = await cdp.send('Runtime.evaluate', {
    expression: arg, returnByValue: true, awaitPromise: true
  });
  if (r.exceptionDetails) { out({ error: r.exceptionDetails.text, detail: r.exceptionDetails.exception?.description }); process.exitCode = 1; }
  else out(r.result.value);
} else if (cmd === 'nav') {
  await cdp.send('Page.navigate', { url: arg });
  await new Promise(r => setTimeout(r, 3500));
  out({ navigated: arg });
} else if (cmd === 'wait') {
  await new Promise(r => setTimeout(r, parseInt(arg, 10)));
  out({ waited: arg });
} else if (cmd === 'shot') {
  const r = await cdp.send('Page.captureScreenshot', { format: 'png' });
  const fs = await import('node:fs');
  fs.writeFileSync(arg, Buffer.from(r.data, 'base64'));
  out({ saved: arg });
} else if (cmd === 'info') {
  const r = await cdp.send('Runtime.evaluate', {
    expression: 'JSON.stringify({url: location.href, title: document.title})',
    returnByValue: true
  });
  out(r.result.value);
} else {
  console.error('unknown command', cmd);
  process.exit(2);
}
process.exit(0);
