import fs from 'node:fs';

const [target, mode = 'close'] = process.argv.slice(2);
const base = `http://127.0.0.1:${process.env.CDP_PORT || 9223}`;
const tabs = await (await fetch(base + '/json/list')).json();
const tab = tabs.find(t => t.id === target && t.type === 'page');
if (!tab) throw new Error('Exact target no longer exists');
const expression = mode === 'close' ? fs.readFileSync(0, 'utf8') : '';
const ws = new WebSocket(tab.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let seq = 0, evaluating = false, dialogHandled = false;
const pending = new Map();
function send(method, params = {}) {
  const id = ++seq;
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => { pending.delete(id); reject(new Error('Close transport timed out; inspect exact tab')); }, 8000);
    pending.set(id, { resolve, reject, timeout });
    ws.send(JSON.stringify({ id, method, params }));
  });
}
ws.onmessage = event => {
  const data = JSON.parse(event.data);
  if (data.method === 'Page.javascriptDialogOpening' && evaluating) {
    if (data.params.type === 'beforeunload') {
      dialogHandled = true;
      // A modal beforeunload blocks further page edits after the synchronous guard.
      send('Page.handleJavaScriptDialog', { accept: true }).catch(() => {});
    }
  }
  if (!pending.has(data.id)) return;
  const item = pending.get(data.id); pending.delete(data.id); clearTimeout(item.timeout);
  data.error ? item.reject(new Error(data.error.message)) : item.resolve(data.result);
};
try {
  await send('Page.enable');
  if (mode === 'dismiss') {
    await send('Page.handleJavaScriptDialog', { accept: false });
    console.log(JSON.stringify({ dismissed: true }));
  } else {
    evaluating = true;
    let result;
    try {
      const response = await send('Runtime.evaluate', { expression, returnByValue: true, userGesture: true });
      if (response.exceptionDetails) throw new Error(response.exceptionDetails.text);
      result = response.result?.value;
    } catch (error) {
      const current = await (await fetch(base + '/json/list')).json();
      if (current.some(t => t.id === target)) throw error;
      result = { ok: true, closedObserved: true };
    }
    console.log(JSON.stringify({ ...result, dialogHandled }));
  }
} finally {
  for (const item of pending.values()) clearTimeout(item.timeout);
  ws.close();
}
