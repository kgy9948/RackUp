// 터미널 화면 (따로 떼어 둔 iframe: 이 안에서만 inline style 허용). 바깥 페이지와는 같은 출처의 postMessage 로만 말함
(() => {
  const q = new URLSearchParams(location.search), up = m => parent.postMessage({ term: q.get('id'), ...m }, location.origin);
  const T = new Terminal({ fontFamily: 'Cascadia Mono, Consolas, D2Coding, monospace', fontSize: +(q.get('fs') || 14), cursorBlink: true, scrollback: 5000, allowProposedApi: false, theme: { background: '#0f1013', foreground: '#e8e9ee' } }), F = new FitAddon.FitAddon(); T.loadAddon(F); T.open(document.getElementById('t')); F.fit();
  const ws = new WebSocket(`wss://${location.host}/ws/term?shell=${encodeURIComponent(q.get('shell') || '')}&c=${T.cols}&r=${T.rows}`), enc = new TextEncoder(); ws.binaryType = 'arraybuffer'; let open = false;
  ws.onopen = () => { open = true; T.focus(); up({ ev: 'open' }); }; ws.onmessage = e => T.write(new Uint8Array(e.data)); ws.onclose = () => up({ ev: open ? 'end' : 'fail' });
  T.onData(d => ws.readyState === 1 && ws.send(enc.encode(d))); T.onResize(s => ws.readyState === 1 && ws.send(JSON.stringify({ c: s.cols, r: s.rows }))); T.onTitleChange(x => up({ ev: 'title', title: x.slice(0, 80) })); new ResizeObserver(() => { try { F.fit(); } catch { } }).observe(document.getElementById('t'));
  T.attachCustomKeyEventHandler(e => { if (e.type === 'keydown' && e.ctrlKey && e.shiftKey && e.code === 'KeyC') { navigator.clipboard?.writeText(T.getSelection()); return false; } return true; });
  addEventListener('message', e => { if (e.origin !== location.origin || e.source !== parent) return; if (e.data?.key) { ws.readyState === 1 && ws.send(enc.encode(e.data.key)); T.focus(); } });
})();
