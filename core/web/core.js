// 공통: 화면 조각 만들기 · 언어 · 서버와 말하기 · 확인 창 · 실시간 연결. 받은 글은 언제나 textContent 로만 넣는다 (HTML 로 넣지 않음)
const LS = { get: (k, d) => { try { return localStorage.getItem('mn.' + k) ?? d; } catch { return d; } }, set: (k, v) => { try { v == null ? localStorage.removeItem('mn.' + k) : localStorage.setItem('mn.' + k, v); } catch { } } };
export { LS };
export let lang = LS.get('lang', 'auto'); if (lang !== 'ko' && lang !== 'en') lang = (navigator.language || 'ko').startsWith('ko') ? 'ko' : 'en';
/** RackUp 앱의 창 안에서 열린 것인지 (pc = 이 PC, peer = 다른 PC 의 창) */
export const inApp = window.__rackup?.kind === 'pc'; export const tellApp = o => window.chrome?.webview?.postMessage(o);
export const setLang = v => { LS.set('lang', v === 'auto' ? null : v); location.reload(); };
export const t = (ko, en) => lang === 'ko' ? ko : en;
document.documentElement.lang = lang;

const SVG = 'http://www.w3.org/2000/svg';
export function h(tag, attrs, ...kids) {
  const [name, ...cls] = tag.split('.'), e = document.createElement(name || 'div'); if (cls.length) e.className = cls.join(' ');
  if (attrs != null && attrs.constructor !== Object) { kids.unshift(attrs); attrs = null; }
  for (const k in attrs || {}) { const v = attrs[k]; if (v == null || v === false) continue; if (k.startsWith('on')) e.addEventListener(k.slice(2), v); else if (k === 'cls') e.className += ' ' + v; else if (k === 'css') for (const p in v) e.style.setProperty(p, v[p]); else if (k in e && typeof v !== 'string' && k !== 'list') e[k] = v; else if (k === 'value') e.value = v; else e.setAttribute(k, v === true ? '' : v); }
  add(e, kids); return e;
}
export function add(e, kids) { for (const k of kids.flat(9)) if (k != null && k !== false) e.append(k instanceof Node ? k : document.createTextNode(String(k))); return e; }
export const fill = (e, ...kids) => { e.replaceChildren(); return add(e, kids); };
export const s = (n, a, ...kids) => { const e = document.createElementNS(SVG, n); for (const k in a) if (a[k] != null) e.setAttribute(k, a[k]); for (const k of kids.flat(9)) if (k) e.append(k); return e; };
// 24칸 선 아이콘
const I = {
  overview: 'M4 5h7v6H4zM13 5h7v4h-7zM13 11h7v8h-7zM4 13h7v6H4z', process: 'M4 7h16M4 12h10M4 17h13M18 10.5v5M15.5 13h5', service: 'M5 5h14v5H5zM5 14h14v5H5zM8 7.5h.01M8 16.5h.01M12 7.5h4M12 16.5h4', startup: 'M12 4v8M7.5 6.5a7.5 7.5 0 1 0 9 0', task: 'M5 6h14v14H5zM5 10h14M9 4v4M15 4v4M9 14l2 2 4-4',
  storage: 'M5 7c0-1.7 3-3 7-3s7 1.3 7 3-3 3-7 3-7-1.3-7-3zM5 7v10c0 1.7 3 3 7 3s7-1.3 7-3V7M5 12c0 1.7 3 3 7 3s7-1.3 7-3', clean: 'M14 4l-3 8M7 12h9l2 8H5zM10 16v4M14 16v4', file: 'M4 6h6l2 2h8v11H4z', share: 'M4 8h6l2 2h8v9H4zM9 5h11v3', network: 'M12 4a8 8 0 1 0 0 16 8 8 0 0 0 0-16zM4 12h16M12 4c3 3 3 13 0 16M12 4c-3 3-3 13 0 16', firewall: 'M12 3l7 3v6c0 4.500-3 7.500-7 9-4-1.500-7-4.500-7-9V6zM9 12l2 2 4-4',
  update: 'M19 12a7 7 0 1 1-2-5M19 4v4h-4', app: 'M5 5h5v5H5zM14 5h5v5h-5zM5 14h5v5H5zM16.500 14v5M14 16.500h5', event: 'M6 4h12v16H6zM9 8h6M9 12h6M9 16h3', hardware: 'M7 7h10v10H7zM10 4v3M14 4v3M10 17v3M14 17v3M4 10h3M4 14h3M17 10h3M17 14h3', memory: 'M3 8h18v7H3zM7 8v4M11 8v4M15 8v4M6 15v3M12 15v3M18 15v3', user: 'M9 11a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM3.500 19c0-3 2.500-5 5.500-5s5.500 2 5.500 5M15 5.500a3 3 0 0 1 0 5M17 14.500c2 .700 3.500 2.300 3.500 4.500', power: 'M12 4v8M7.500 6.500a7.500 7.500 0 1 0 9 0', terminal: 'M4 5h16v14H4zM7 9l3 3-3 3M12 15h5', alert: 'M6 17c1.500-1.500 1.500-3 1.500-6a4.500 4.500 0 0 1 9 0c0 3 0 4.500 1.500 6zM10 20h4', log: 'M5 4h14v16H5zM8 8h8M8 12h8M8 16h5', devices: 'M4 6h12v9H4zM8 19h4M10 15v4M17 10h4v9h-4z', settings: 'M4 7h9M17 7h3M4 17h3M11 17h9M13 4.500h4v5h-4zM7 14.500h4v5H7z', more: 'M5 7h14M5 12h14M5 17h14',
  care: 'M12 19c-4.500-3-8-5.800-8-9.500A4.200 4.200 0 0 1 12 7a4.200 4.200 0 0 1 8 2.500c0 3.700-3.500 6.500-8 9.500zM6.500 12.500h3l1.500-3 2 5 1.500-2h3',
  auto: 'M5 7h9M5 12h6M5 17h9M17 4l-3 8h5l-3 8', now: 'M12 3l3 5.500 6 .900-4.300 4.300 1 6.300-5.700-2.900L6.300 20l1-6.300L3 9.400l6-.900z', pin: 'M9 4h6l-1 6 3 3H7l3-3zM12 13v7', peers: 'M3 5h11v8H3zM6 17h5M8.500 13v4M16 8h5v9h-5zM18.500 14h.01', close: 'M6 6l12 12M18 6L6 18', up: 'M12 19V5M6 11l6-6 6 6', down: 'M12 5v14M6 13l6 6 6-6', left: 'M15 5l-7 7 7 7', right: 'M9 5l7 7-7 7', search: 'M10.500 17a6.500 6.500 0 1 0 0-13 6.500 6.500 0 0 0 0 13zM20 20l-5-5', plus: 'M12 5v14M5 12h14', edit: 'M5 19l1-4L16 5l3 3L9 18z', dots: 'M6 12h.01M12 12h.01M18 12h.01', grip: 'M9 6h.01M9 12h.01M9 18h.01M15 6h.01M15 12h.01M15 18h.01', lock: 'M6 11h12v9H6zM8.500 11V8a3.500 3.500 0 0 1 7 0v3', check: 'M5 12l5 5 9-10', warn: 'M12 4l9 16H3zM12 10v4M12 17h.01', stop: 'M6 6h12v12H6z', play: 'M8 5l11 7-11 7z', copy: 'M8 8h11v12H8zM5 16V4h11', eye: 'M3 12c2-4 5.500-6 9-6s7 2 9 6c-2 4-5.500 6-9 6s-7-2-9-6zM12 14.500a2.500 2.500 0 1 0 0-5 2.500 2.500 0 0 0 0 5z',
};
export const icon = n => s('svg', { viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8, 'stroke-linecap': 'round', 'stroke-linejoin': 'round', 'aria-hidden': 'true', class: 'ic' }, s('path', { d: I[n] || I.dots }));

// ── 글자로 바꾸기 ──
export const size = b => { b = +b || 0; const u = ['B', 'KB', 'MB', 'GB', 'TB', 'PB']; let i = 0; while (Math.abs(b) >= 1024 && i < 5) { b /= 1024; i++; } return (i === 0 ? Math.round(b) : b < 10 ? b.toFixed(1) : Math.round(b)) + ' ' + u[i]; };
export const rate = b => size(b) + '/s';
export const pct = v => Math.round(+v || 0) + '%';
export const num = v => (+v || 0).toLocaleString(lang);
export const dur = x => { x = Math.max(0, Math.round(x)); const d = Math.floor(x / 86400), H = Math.floor(x % 86400 / 3600), m = Math.floor(x % 3600 / 60); return d ? t(`${d}일 ${H}시간`, `${d}d ${H}h`) : H ? t(`${H}시간 ${m}분`, `${H}h ${m}m`) : m ? t(`${m}분 ${x % 60}초`, `${m}m ${x % 60}s`) : t(`${x}초`, `${x}s`); };
export const when = (x, full) => { if (!x) return '–'; const d = new Date(x * 1000), n = new Date(), day = d.toDateString() === n.toDateString(); return d.toLocaleString(lang, day && !full ? { hour: '2-digit', minute: '2-digit' } : { year: d.getFullYear() === n.getFullYear() ? undefined : 'numeric', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit' }); };
export const ago = x => { if (!x) return '–'; const d = Date.now() / 1000 - x; return d < 60 ? t('방금', 'just now') : d < 3600 ? t(`${Math.floor(d / 60)}분 전`, `${Math.floor(d / 60)} min ago`) : d < 86400 ? t(`${Math.floor(d / 3600)}시간 전`, `${Math.floor(d / 3600)} h ago`) : t(`${Math.floor(d / 86400)}일 전`, `${Math.floor(d / 86400)} d ago`); };
export const roleName = r => ({ view: t('보기', 'View'), operate: t('운영', 'Operate'), admin: t('관리자', 'Admin') })[r] || '–';
export const netName = n => ({ loop: t('이 PC', 'This PC'), lan: t('같은 네트워크', 'Local network'), vpn: 'Tailscale · VPN', p2p: t('연결 코드', 'Connection code'), wan: t('인터넷', 'Internet') })[n] || n || '–';

// ── 서버 ──
export const me = { v: null }; export const state = { hello: null };
export class Err extends Error { constructor(o, status) { super(o?.error || t('연결하지 못했습니다.', 'Could not connect.')); this.code = o?.code || 'net'; this.extra = o?.extra; this.status = status; } }
/** 다른 탭에서 새로 들어왔으면 쿠키는 그쪽 것이라 이 탭의 CSRF 값이 낡음: 다시 물어 맞춤 */
export async function again() { const r = await call('/api/hello', undefined, { fresh: true }); if (r.me) me.v = r.me; return !!r.me; }
// 연결은 되는데 답이 없는 PC(멈춤 · 절전 직전)를 끝없이 기다리지 않게. 오래 걸리는 일(op)에는 두지 않음
const SHORT = p => p.startsWith('/api/op/') ? (/\/(job\.get|power\.state|pair\.list|sys\.stats)$/.test(p) ? 30000 : 0) : 15000;
export async function call(path, body, opt = {}) {
  const ms = opt.raw ? 0 : SHORT(path), ac = ms ? new AbortController() : null, tm = ac && setTimeout(() => ac.abort(), ms); if (ac && opt.signal) opt.signal.addEventListener('abort', () => ac.abort(), { once: true });
  let r; try { r = await fetch(path, { method: opt.method || (body === undefined ? 'GET' : 'POST'), headers: { 'X-Lang': lang, ...(me.v ? { 'X-CSRF': me.v.csrf } : {}), ...(body === undefined || opt.raw ? {} : { 'Content-Type': 'application/json' }), ...opt.headers }, body: opt.raw ? body : body === undefined ? undefined : JSON.stringify(body), credentials: 'same-origin', signal: ac ? ac.signal : opt.signal }); }
  catch (e) { clearTimeout(tm); if (e.name === 'AbortError' && opt.signal?.aborted) throw e; throw new Err(e.name === 'AbortError' ? { error: t('PC 가 답하지 않습니다. 멈췄거나 절전에 들어가는 중일 수 있습니다.', 'The PC does not answer. It may be stuck or going to sleep.') } : null, 0); }
  let j = null; try { j = await r.json(); } catch { } clearTimeout(tm); if (j?.code === 'csrf' && !opt.fresh && me.v && await again().catch(() => false)) return call(path, body, { ...opt, fresh: true }); if (r.ok && j?.ok !== false) return j;
  if (r.status === 401 && me.v && !path.startsWith('/api/auth/')) { onGone.f?.(); } throw new Err(j, r.status);
}
export const onGone = { f: null };
/** 할 일 하나. 암호를 다시 물어야 하면 물은 뒤 이어서 함 */
export async function op(name, args = {}, opt) { try { return (await call('/api/op/' + name, args, opt)).data; } catch (e) { if (e.code === 'need_proof' && await askProof()) return (await call('/api/op/' + name, args, opt)).data; throw e; } }

// ── 알림줄 · 창 ──
export function toast(text, bad, act) { const e = h('div.toast', { cls: bad ? 'bad' : '' }, icon(bad ? 'warn' : 'check'), h('span.grow', text), act && h('button.link', { type: 'button', onclick: () => { e.remove(); act.f(); } }, act.label)); document.getElementById('toasts').append(e); const ms = act ? 9000 : bad ? 6500 : 3200; setTimeout(() => e.classList.add('out'), ms); setTimeout(() => e.remove(), ms + 500); }
export const fail = e => { if (e?.name === 'AbortError' || e?.code === 'cancel') return; let m = e.message; if (e.code === 'need_admin') m += ' ' + (me.v?.service ? '' : t('PC 의 RackUp 앱에서 ‘관리 권한’을 켜면 됩니다.', 'Turn on “Admin rights” in the RackUp app on the PC.')); toast(m, true); };
/** 단추 하나를 누르는 동안 기다림 표시 */
export async function busy(btn, f) { if (btn) { btn.disabled = true; btn.classList.add('busy'); } try { return await f(); } catch (e) { fail(e); return undefined; } finally { if (btn) { btn.disabled = false; btn.classList.remove('busy'); } } }
export function dialog(title, body, acts, opt = {}) {
  const d = h('dialog.nt-dialog', { cls: opt.cls || '', onclose: () => { d.remove(); opt.onclose?.(); } }, title && h('h2', title), body); const close = v => { d.value = v; d.close(); }; if (acts) d.append(h('div.nt-acts', acts(close))); d.addEventListener('click', e => { if (e.target === d && !opt.stay) d.close(); }); document.body.append(d); d.showModal(); return d;
}
export const btn = (text, on, kind = '', ic) => h('button.nt-btn', { type: 'button', cls: kind, onclick: on }, ic && icon(ic), text);
/** 물어보고 하기. 되돌리기 어려운 일은 모두 여기를 지남 */
export function ask(title, text, yes, opt = {}) {
  return new Promise(res => { let ok = false; const extra = opt.body; dialog(title, h('div', text && h('p', text), extra), close => [h('button.nt-btn.quiet', { type: 'button', autofocus: true, onclick: () => close() }, t('취소', 'Cancel')), h('button.nt-btn.primary', { type: 'button', cls: opt.safe ? '' : 'stop', onclick: () => { ok = true; close(); } }, yes)], { onclose: () => res(ok) }); });
}
export async function danger(title, text, yes, name, args, opt = {}) {
  if (!await ask(title, text, yes, opt)) return null; const a = { ...(typeof args === 'function' ? args() : args), confirm: true };
  try { const r = await op(name, a); if (opt.done) toast(typeof opt.done === 'function' ? opt.done(r) : opt.done); return r ?? true; }
  catch (e) { if (e.code === 'deps' && await ask(t('다른 서비스도 함께 멈춥니다', 'Other services will stop too'), e.message, t('함께 멈추기', 'Stop them too'))) { try { const r = await op(name, { ...a, deps: true }); if (opt.done) toast(opt.done); return r ?? true; } catch (e2) { fail(e2); return null; } } fail(e); return null; }
}
export const field = (label, input, hint) => h('label.field', h('span', label), input, hint && h('small', hint));
export const input = a => h('input.nt-input', { autocomplete: 'off', spellcheck: 'false', ...a });
export const select = (opts, val, on, label) => h('select.nt-select', { 'aria-label': label, onchange: e => on?.(e.target.value) }, opts.map(([v, x]) => { const o = h('option', { value: v }, x); o.selected = v === val; return o; }));
export const toggle = (on, f, label) => { const c = h('input.nt-switch', { type: 'checkbox', role: 'switch', 'aria-label': label, onchange: () => f(c.checked, c) }); c.checked = !!on; return c; };
export const seg = (opts, val, on, label) => { const e = h('div.nt-seg', { role: 'group', 'aria-label': label }); const draw = v => fill(e, opts.map(([k, x]) => h('button', { type: 'button', 'aria-pressed': String(k === v), onclick: () => { draw(k); on(k); } }, x))); draw(val); return e; };
let proving = null;
function askProof() {
  return proving ||= new Promise(res => {
    let ok = false; const pw = input({ type: 'password', autocomplete: 'current-password', name: 'password' }), acc = input({ value: me.v?.account || LS.get('acc', ''), autocomplete: 'username' }), code = input({ inputmode: 'numeric', maxlength: 6, placeholder: '000000' }), msg = h('p.nt-danger', { role: 'alert' });
    const go = async close => { try { await call('/api/auth/confirm', { account: acc.value, password: pw.value, code: code.value }); ok = true; close(); } catch (e) { msg.textContent = e.message; pw.select(); } };
    const d = dialog(t('한 번 더 확인', 'Confirm it is you'), h('form', { onsubmit: e => { e.preventDefault(); go(() => d.close()); } }, h('p.nt-sub', t('멀리서 접속했거나 확인을 켜 두어 암호가 필요합니다. 5분 동안 다시 묻지 않습니다.', 'You are connected from afar, or confirmation is on. You will not be asked again for 5 minutes.')), !me.v?.account && field(t('계정', 'Account'), acc), field(t('암호', 'Password'), pw), field(t('일회용 코드 (켜 두었다면)', 'One-time code (if enabled)'), code), msg, h('button', { type: 'submit', hidden: true })), close => [btn(t('취소', 'Cancel'), () => close(), 'quiet'), btn(t('확인', 'Confirm'), () => go(close), 'primary')], { onclose: () => { proving = null; res(ok); } }); (me.v?.account ? pw : acc).focus();
  });
}
export const copy = async x => { try { await navigator.clipboard.writeText(x); toast(t('복사했습니다', 'Copied')); } catch { const a = h('textarea.nt-area', { readonly: true }); a.value = x; dialog(t('복사하세요', 'Copy this'), a, c => [btn(t('닫기', 'Close'), () => c())]); a.select(); } };
export const can = r => ({ view: 1, operate: 2, admin: 3 })[me.v?.role || 'view'] >= ({ view: 1, operate: 2, admin: 3 })[r];
export const near = () => me.v?.via === 'ticket';

// ── 실시간 ──
const subs = new Map(); let ws = null, retry = 0, wsTimer = 0; export const live = { stats: null, procs: new Map(), on: false };
export function listen(ev, f) { if (!subs.has(ev)) subs.set(ev, new Set()); subs.get(ev).add(f); tell(); return () => { subs.get(ev)?.delete(f); tell(); }; }
const want = () => ['stats', 'procs'].filter(k => subs.get(k)?.size); let told = '';
function tell(force) { const w = JSON.stringify(want()); if (ws?.readyState === 1 && (force || w !== told)) { told = w; if (!w.includes('procs')) live.procs.clear(); ws.send(JSON.stringify({ sub: want() })); } }
const fire = (ev, d) => subs.get(ev)?.forEach(f => { try { f(d); } catch (e) { console.error(e); } });
export function connect() {
  clearTimeout(wsTimer); if (!me.v || document.hidden && ws) return; try { ws?.close(); } catch { } const w = ws = new WebSocket(`wss://${location.host}/ws/live`); told = '';
  w.onopen = () => { retry = 0; live.on = true; live.procs.clear(); fire('link', true); tell(true); };
  w.onmessage = e => { const m = JSON.parse(e.data); if (m.ev === 'stats') live.stats = m.data; else if (m.ev === 'procs') { for (const g of m.gone) live.procs.delete(g); for (const p of m.add) live.procs.set(p.pid, p); for (const [pid, cpu, mem, io, threads, handles, gpu, vram, time, paused] of m.dyn) { const p = live.procs.get(pid); if (p) Object.assign(p, { cpu, mem, io, threads, handles, gpu, vram, time, paused }); } } fire(m.ev, m.data); };
  w.onclose = e => { if (ws !== w) return; live.on = false; fire('link', false); if (!me.v) return; if (e.code === 4401) return onGone.f?.(); wsTimer = setTimeout(async () => { try { const r = await call('/api/hello'); if (!r.me) return onGone.f?.(); } catch { } connect(); }, Math.min(15000, 800 * 2 ** retry++)); };
}
export function disconnect() { const w = ws; ws = null; clearTimeout(wsTimer); try { w?.close(); } catch { } live.on = false; }
document.addEventListener('visibilitychange', () => { if (!document.hidden && me.v && !live.on) { retry = 0; connect(); } });
/** 작업이 끝날 때까지 지켜보기. 잠깐 끊긴 것은 2분까지 기다림 (PC 에서는 일이 계속 돌고 있음) */
export async function watch(job, on, sig) { let miss = 0; while (true) { let j; try { j = await op('job.get', { id: job.id }); miss = 0; } catch (e) { if (sig?.aborted) return job; if (e.code !== 'net' && e.code !== 'busy' || ++miss > 40) throw e; await new Promise(r => setTimeout(r, 3000)); continue; } on(j); if (j.done || sig?.aborted) return j; await new Promise(r => setTimeout(r, 350)); } }
