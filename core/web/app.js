// 시작: 테마 → 인사(hello) → 들어오기 → 뼈대와 페이지 바꾸기
import { h, fill, t, icon, btn, input, field, call, me, state, connect, disconnect, onGone, listen, live, Err, LS, lang, toast, fail, busy, op, can, dur, when, select, inApp, tellApp, netName, setLang, ask, near } from './core.js';
import { Page, empty, spin, problem } from './ui.js';
import home from './pages/home.js';
import proc from './pages/proc.js';
import * as sys from './pages/sys.js';
import * as disk from './pages/disk.js';
import * as net from './pages/net.js';
import * as set from './pages/set.js';
import term from './pages/term.js';
import { peers } from './pages/peers.js';
import { now } from './pages/now.js';
import { auto } from './pages/auto.js';
import { memory } from './pages/mem.js';
import { care } from './pages/care.js';

const root = document.getElementById('app'), NT = window.NowTheme; const saveBoot = () => { try { localStorage.setItem('mn.web', JSON.stringify({ boot: LS.get('boot', '1') === '1', theme: /dark/.test(NT.current()) ? 'dark' : 'light' })); } catch { } };
NT.init({ brand: '#2C7A2E', brandDark: '#3EAB40', lang }); NT.onChange(saveBoot); saveBoot(); addEventListener('pagehide', saveBoot);

// [주소, 기능 이름, 그림, 그리기, 폰 아래 막대에 나옴, 필요한 역할]
const PAGES = [
  ['home', 'system', 'overview', home, 1], ['care', 'care', 'care', care], ['now', 'now', 'now', now], ['auto', 'auto', 'auto', auto], ['process', 'process', 'process', proc, 1], ['service', 'service', 'service', sys.services], ['memory', 'memory', 'memory', memory], [t('저장소와 파일', 'Storage')],
  ['storage', 'storage', 'storage', disk.storage, 1], ['file', 'file', 'file', disk.files], [t('네트워크', 'Network')], ['network', 'network', 'network', net.network], ['firewall', 'firewall', 'firewall', net.firewall], ['share', 'share', 'share', net.shares], [t('시스템', 'System')],
  ['startup', 'startup', 'startup', sys.startup], ['task', 'task', 'task', sys.tasks], ['update', 'update', 'update', sys.updates], ['app', 'app', 'app', sys.programs], ['event', 'event', 'event', sys.events, 0, 'operate'], ['hardware', 'hardware', 'hardware', sys.hardware], ['user', 'user', 'user', net.users, 0, 'operate'], ['power', 'power', 'power', sys.power], ['terminal', 'terminal', 'terminal', term, 0, 'admin'], ['RackUp'],
  ['peers', 'peer', 'peers', peers], ['alert', 'alert', 'alert', set.alerts, 1], ['log', 'log', 'log', set.logs, 0, 'admin'], ['devices', null, 'devices', set.devices, 0, 'admin'], ['settings', null, 'settings', set.settings],
];
const name = p => p[0] === 'devices' ? t('기기와 접속', 'Devices') : p[0] === 'settings' ? t('설정', 'Settings') : (m => m ? t(m.ko, m.en) : p[0])(me.v.modules.find(m => m.id === p[1]));
const open = () => PAGES.filter(p => p.length === 1 || (!p[1] || me.v.modules.find(m => m.id === p[1])?.on) && (!p[5] || can(p[5])));
export const go = p => { location.hash = '#' + p; };
let page = null, nav, content, strip, power = null, linkOk = true, going = null;

function shell() {
  nav = h('nav.nt-nav', { 'aria-label': t('메뉴', 'Menu') }); content = h('div.content'); strip = h('div.strip', { role: 'status' }); fill(root, h('a.skip', { href: '#main', onclick: e => { e.preventDefault(); document.getElementById('main')?.focus(); } }, t('본문으로', 'Skip to content')), h('div.nt-app', nav, h('div.col', strip, content))); drawNav(); drawStrip();
}
function drawNav() {
  const cur = here()[0]; const l = open().filter((p, i, a) => p.length > 1 || a[i + 1]?.length > 1); fill(nav, h('div.host', h('img', { src: 'icon.svg', alt: '', width: 28, height: 28 }), h('b.cut', state.hello.name)), l.map(p => p.length === 1 ? h('small', p[0]) : h('a', { href: '#' + p[0], cls: p[4] ? '' : 'xs', 'aria-current': p[0] === cur ? 'page' : null }, icon(p[2]), h('span', name(p)))), inApp && h('button.appset', { type: 'button', onclick: () => tellApp({ t: 'app' }) }, icon('app'), h('span', t('앱 설정', 'App settings'))), h('a.only-xs', { href: '#more', 'aria-current': cur === 'more' || !l.some(p => p[4] && p[0] === cur) ? 'page' : null }, icon('more'), h('span', t('더 보기', 'More')))); nav.querySelector('[aria-current]')?.scrollIntoView({ block: 'nearest' });
}
function drawStrip() { const s = me.v; if (!s) return; fill(strip, state.hello.demo && h('span.badge', t('예시 화면: 진짜 PC 가 아닙니다', 'Demo: not a real PC')), s.via === 'open' && h('span.badge.warn', icon('warn'), t('인증 없이 들어왔습니다', 'You are in without signing in')), s.openNow && s.via !== 'open' && h('a.badge.warn', { href: '#settings/auth' }, icon('warn'), t('인증 없는 접속이 켜져 있습니다', 'Open access is on')), s.err && h('a.badge.bad', { href: '#settings/conn' }, icon('warn'), t('포트를 쓸 수 없어 이 PC 에서만 열립니다', 'Port not available: open on this PC only')), s.wan && h('a.badge.warn', { href: '#settings/conn' }, icon('warn'), t('인터넷에 열려 있습니다', 'Open to the internet')), power?.act && h('a.badge.bad', { href: '#power' }, icon('power'), t(`${dur(power.at - Date.now() / 1000)} 뒤 전원 작업`, `Power action in ${dur(power.at - Date.now() / 1000)}`)), (going || !linkOk) && h('span.badge.bad', icon(going ? 'power' : 'warn'), GO[going]?.(linkOk) || t('연결이 끊겼습니다. PC 가 꺼졌는지 네트워크가 끊겼는지는 아직 알 수 없습니다. 다시 잇는 중', 'Disconnected. The PC may be off or the network down. Reconnecting'))); }
// 끊기기 전에 PC 가 알려 준 것
const GO = { shutdown: on => on ? t('PC 를 끄는 중입니다', 'The PC is shutting down') : t('PC 가 꺼졌습니다', 'The PC is off'), off: on => on ? t('PC 를 끄거나 다시 시작하는 중입니다', 'The PC is shutting down or restarting') : t('PC 가 꺼졌거나 다시 시작하는 중입니다', 'The PC is off or restarting'), restart: () => t('PC 를 다시 시작하는 중입니다. 켜지면 저절로 이어집니다', 'The PC is restarting. This page reconnects by itself'), sleep: () => t('PC 가 절전에 들어갔습니다', 'The PC went to sleep'), app: () => t('PC 에서 RackUp 을 껐습니다. 다시 켜면 이어집니다', 'RackUp was closed on the PC. This page reconnects when it opens again') };
function here() { let x = location.hash.slice(1); try { x = decodeURIComponent(x); } catch { } const [a, ...b] = x.split('/'); return [a || 'home', b.join('/')]; }
function show() {
  if (!me.v) return; const [id, sub] = here(); if (id.startsWith('t=')) return go('home'); page?.gone(); page = new Page(content); content.replaceChildren(); document.querySelectorAll('dialog.sheet').forEach(d => d.close()); const p = open().find(x => x[0] === id && x.length > 1); if (id === 'more') more(page); else if (!p) { page.frame(t('열 수 없습니다', 'Not available')); page.put(empty(t('꺼 둔 기능이거나 이 접속의 권한으로는 볼 수 없습니다.', 'This is turned off, or this connection may not see it.'), h('a.nt-btn', { href: '#home' }, t('한눈에', 'Overview')))); } else p[3](page, sub);
  drawNav(); document.title = (p ? name(p) + ' · ' : '') + state.hello.name; scrollTo(0, 0);
}
function more(pg) { pg.frame(t('더 보기', 'More')); pg.put(h('div.nt-grid.moregrid', open().filter(p => p.length > 1 && !p[4]).map(p => h('a.nt-box', { href: '#' + p[0] }, icon(p[2]), h('b', name(p)))))); }
let was = ''; addEventListener('hashchange', () => { const k = here().join('/'); if (k !== was && dirty()) { history.replaceState(null, '', '#' + was); toast(t('쓰던 글이 있습니다. 먼저 저장하거나 닫으세요.', 'You have unsaved text. Save or close it first.'), true); return; } if (k !== was || !page) { was = k; show(); } });
export async function reloadMe() { try { const r = await call('/api/hello'); state.hello = r; if (!r.me) return onGone.f(); me.v = r.me; drawNav(); drawStrip(); } catch { } }
export async function leave(forget) { try { await call('/api/auth/logout', { forget }); } catch { } me.v = null; disconnect(); if (page) { page.gone(); page = null; } LS.set('out', '1'); start(); }
const dirty = () => [...document.querySelectorAll('dialog')].find(d => d.dirty?.()); addEventListener('beforeunload', e => { if (dirty()) e.preventDefault(); }); let going2 = false;
onGone.f = async () => { if (!me.v || going2) return; const w = dirty(); if (w) { going2 = true; try { const r = await tryAuth('device'); me.v = r.me; connect(); return; } catch { } finally { going2 = false; } toast(t('접속이 끝났습니다. 쓰던 글을 복사해 둔 뒤 창을 닫으면 다시 들어올 수 있습니다.', 'Your session ended. Copy your text, then close this window to sign in again.'), true); disconnect(); w.addEventListener('close', () => onGone.f(), { once: true }); return; } if (inApp) { me.v = null; disconnect(); tellApp({ t: 'gone' }); return; } me.v = null; disconnect(); page?.gone(); page = null; document.querySelectorAll('dialog').forEach(d => d.close()); toast(t('접속이 끝났습니다. 다시 들어오세요.', 'Your session ended. Sign in again.'), true); start(); };
listen('going', x => { going = x?.act || null; drawStrip(); }); listen('link', on => { linkOk = on; if (on) { going = null; reloadMe(); } drawStrip(); }); listen('power', p => { power = p; drawStrip(); }); setInterval(() => power?.act && drawStrip(), 1000); listen('host', () => setTimeout(reloadMe, 1200));
// 포트가 바뀜: 이 쪽은 옛 포트의 것이라 그대로 두면 '끊겼습니다'에서 멈춤 → 새 포트로 옮겨 감 (앱은 새 표를 받아 다시 엶)
listen('moving', x => { if (!x?.port) return; if (inApp) { setTimeout(() => { me.v = null; disconnect(); tellApp({ t: 'gone' }); }, 1500); return; } if (window.__rackup || String(x.port) === (location.port || '443')) return; toast(t(`포트가 ${x.port} 로 바뀌어 옮겨 갑니다`, `Moving to port ${x.port}`)); const to = `https://${location.hostname}:${x.port}/${location.hash}`; setTimeout(() => location.replace(to), 2200); }); listen('alert', a => { if (a?.title && !a.quiet) toast(a.title + (a.body ? ' · ' + a.body : ''), a.level !== 'info'); }); listen('pair', r => { if (can('admin') && r?.state === 'wait') set.allow(r); });
addEventListener('keydown', e => { if (e.key === '/' && !/INPUT|TEXTAREA|SELECT/.test(document.activeElement?.tagName) && !document.querySelector('dialog[open]')) { const f = document.querySelector('.find input'); if (f) { e.preventDefault(); f.focus(); } } });

function enter(r) { me.v = r.me; LS.set('out', null); shell(); connect(); op('power.state').then(p => { power = p; drawStrip(); }).catch(() => { }); if (/^#[tp]=/.test(location.hash)) history.replaceState(null, '', '#home'); was = here().join('/'); show(); sinceLast(r.boot); if (can('admin')) op('pair.list').then(l => l[0] && set.allow(l[0])).catch(() => { }); }
// 지난번에 본 뒤로 PC 가 다시 켜졌으면 알려 줌
function sinceLast(b) { if (!b) return; const o = +LS.get('up', 0); LS.set('up', b); if (o && b - o > 60) toast(t(`PC 가 ${when(b)} 에 다시 켜졌습니다`, `The PC started again at ${when(b)}`)); }
if (inApp) window.chrome?.webview?.addEventListener('message', e => { if (typeof e.data?.go === 'string' && me.v) go(e.data.go); });
const myName = () => { const u = navigator.userAgent; return (/Edg\//.test(u) ? 'Edge' : /Firefox\//.test(u) ? 'Firefox' : /SamsungBrowser/.test(u) ? 'Samsung Internet' : /Chrome\//.test(u) ? 'Chrome' : /Safari\//.test(u) ? 'Safari' : t('브라우저', 'Browser')) + ' · ' + (/Android/.test(u) ? 'Android' : /iPhone/.test(u) ? 'iPhone' : /iPad/.test(u) ? 'iPad' : /Mac/.test(u) ? 'Mac' : /Windows/.test(u) ? 'Windows' : 'Linux'); };
const tryAuth = (act, b = {}) => call('/api/auth/' + act, { name: LS.get('name') || myName(), ...b });

let tries = 0; async function start() {
  const mine = ++tries; fill(root, spin(' ')); let hi; try { hi = state.hello = await call('/api/hello'); } catch (e) { if (mine !== tries) return; fill(root, h('div.door', problem(e, start), h('p.nt-sub', t('잠시 뒤에 저절로 다시 해 봅니다.', 'It tries again by itself.')))); setTimeout(() => { if (mine === tries) start(); }, 5000); return; }
  if (hi.me) return enter(hi); const tk = /^#t=([\w-]+)(?:\/([a-z/]*))?/.exec(location.hash); if (tk) { history.replaceState(null, '', '#' + (tk[2] || 'home')); try { const r = await tryAuth('ticket', { ticket: tk[1] }); try { sessionStorage.removeItem('mn.tk'); } catch { } return enter(r); } catch {
      // 바쁜 PC 에서 창이 늦게 뜨면 표(30초)가 이미 지났음: PIN 을 묻지 않고 앱에서 새 표를 받음
      if (inApp) try { const n = +(sessionStorage.getItem('mn.tk') || 0); if (n < 5) { sessionStorage.setItem('mn.tk', n + 1); tellApp({ t: 'gone' }); return; } } catch { }
    } }
  if (!LS.get('out')) try { return enter(await tryAuth('device')); } catch { } const pre = /^#p=(\d{4,12})$/.exec(location.hash); if (pre) history.replaceState(null, '', '#home'); login(hi, pre?.[1]);
}
function login(hi, pre) {
  let mode = 'pin', stop = null; const box = h('div.nt-box.doorbox'), msg = h('p.nt-danger', { role: 'alert' }), said = e => { msg.textContent = e.message; const w = e.extra?.wait; if (w) { const until = Date.now() + w * 1000; clearInterval(stop); stop = setInterval(() => { const l = Math.ceil((until - Date.now()) / 1000); msg.textContent = l > 0 ? t(`여러 번 틀렸습니다. ${dur(l)} 뒤에 다시 하세요.`, `Too many tries. Wait ${dur(l)}.`) : ''; if (l <= 0) clearInterval(stop); }, 500); } };
  const nm = input({ value: LS.get('name') || myName(), maxlength: 40, onchange: () => LS.set('name', nm.value.trim() || null) }); const go = (b, act, a) => busy(b, async () => { msg.textContent = ''; try { LS.set('name', nm.value.trim() || null); enter(await tryAuth(act, a())); } catch (e) { said(e); } });
  const pinIn = () => input({ inputmode: 'numeric', autocomplete: 'one-time-code', maxlength: 12, cls: 'pinin', placeholder: '••••••', 'aria-label': 'PIN' });
  function draw() {
    clearInterval(stop); msg.textContent = ''; const top = [h('img', { src: 'icon.svg', alt: '', width: 56, height: 56 }), h('h1', hi.name), h('p.nt-sub', netName(hi.net) + (hi.demo ? ' · ' + t('예시 화면', 'demo') : ''))]; let f, b;
    if (mode === 'pin') { const p = pinIn(); if (pre) p.value = pre; b = h('button.nt-btn.primary', { type: 'submit' }, t('들어가기', 'Enter')); f = h('form', { onsubmit: e => { e.preventDefault(); go(b, 'pin', () => ({ pin: p.value.replace(/\D/g, '') })); } }, field(t('PC 에 보이는 PIN', 'PIN shown on the PC'), p, t('PC 의 RackUp 앱에서 ‘새 기기 연결’을 누르면 나옵니다.', 'Press “Add a device” in the RackUp app on the PC.')), field(t('이 기기의 이름', 'Name of this device'), nm), b); setTimeout(() => p.focus()); }
    else if (mode === 'ask') { b = btn(t('연결 요청하기', 'Ask to connect'), () => busy(b, async () => { msg.textContent = ''; try { const r = await tryAuth('ask', { name: nm.value }); waiting(r); } catch (e) { said(e); } }), 'primary'); f = h('div', h('p', t('PC 화면에 확인 창이 뜹니다. PC 에서 허용하면 PIN 을 넣을 수 있습니다.', 'The PC shows a request. Once allowed there, you can enter the PIN.')), field(t('이 기기의 이름', 'Name of this device'), nm), b); }
    else { const a = input({ value: LS.get('acc', ''), autocomplete: 'username' }), p = input({ type: 'password', autocomplete: 'current-password' }), c = input({ inputmode: 'numeric', maxlength: 6, autocomplete: 'one-time-code' }), cf = field(t('일회용 코드', 'One-time code'), c); cf.hidden = true; b = h('button.nt-btn.primary', { type: 'submit' }, t('들어가기', 'Enter')); f = h('form', { onsubmit: e => { e.preventDefault(); busy(b, async () => { msg.textContent = ''; try { LS.set('acc', a.value); enter(await tryAuth('password', { account: a.value, password: p.value, code: c.value })); } catch (x) { if (x.code === 'need_totp') { cf.hidden = false; c.focus(); } said(x); } }); } }, field(t('계정', 'Account'), a), field(t('암호', 'Password'), p), cf, b); setTimeout(() => (a.value ? p : a).focus()); }
    const alt = (m, x) => mode !== m && btn(x, () => { mode = m; draw(); }, 'quiet'); fill(box, top, f, msg, h('div.alts', alt('pin', t('PIN 으로', 'Use a PIN')), hi.ask && alt('ask', t('PC 에 연결 요청', 'Ask the PC')), hi.password && alt('password', t('암호로', 'Use a password')), hi.open !== 'none' && btn(t('인증 없이 들어가기', 'Enter without signing in'), e => go(e.target, 'open', () => ({})), 'quiet')), h('details.nt-sub', h('summary', t('인증서 지문', 'Certificate fingerprint')), h('code.fp', hi.fp), h('p', t('PC 의 앱에 보이는 것과 같아야 합니다.', 'It must match the one shown in the app on the PC.'))), select([['auto', 'Language'], ['ko', '한국어'], ['en', 'English']], LS.get('lang', 'auto'), setLang, 'Language'));
  }
  function waiting(r) {
    const p = pinIn(), st = h('p', h('span.nt-dots', h('i'), h('i'), h('i')), ' ', t('PC 에서 허용하기를 기다리는 중', 'Waiting for the PC to allow it')), b = h('button.nt-btn.primary', { type: 'submit' }, t('들어가기', 'Enter')), f = h('form', { hidden: true, onsubmit: e => { e.preventDefault(); go(b, 'pin', () => ({ pin: p.value.replace(/\D/g, ''), id: r.id, secret: r.secret })); } }, field('PIN', p), b); fill(box, h('h1', hi.name), h('p.nt-sub', t('PC 화면의 확인 번호와 같은지 보세요', 'Check that the PC shows the same number')), h('div.pin', r.match), st, f, msg, btn(t('그만두기', 'Cancel'), () => { clearInterval(i); draw(); }, 'quiet'));
    const i = setInterval(async () => { if (!box.isConnected) return clearInterval(i); try { const s = (await call('/api/auth/state', { id: r.id, secret: r.secret })).state; if (s === 'wait') return; clearInterval(i); if (s === 'denied' || s === 'gone') { draw(); msg.textContent = s === 'denied' ? t('PC 에서 거절했습니다.', 'The PC refused.') : t('시간이 지났습니다. 다시 요청하세요.', 'It timed out. Ask again.'); } else { st.textContent = t('허용되었습니다. PC 에 보이는 PIN 을 넣으세요.', 'Allowed. Enter the PIN shown on the PC.'); f.hidden = false; p.focus(); } } catch { } }, 1500);
  }
  draw(); fill(root, h('main.door', box));
}
start();
