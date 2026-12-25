// 화면 뼈대: 페이지 · 절 · 표(정렬 · 찾기 · 줄 다시 쓰기) · 옆 창 · 불러오는 중
import { h, fill, add, t, icon, btn, input, listen, fail, busy, op, watch, size, num, live, me, ask } from './core.js';

export const spin = text => h('div.wait', h('span.nt-dots', h('i'), h('i'), h('i')), text || t('불러오는 중', 'Loading'));
export const empty = (text, act) => h('div.empty', h('p', text), act);
export const sec = (title, sub, ...kids) => h('section.nt-sec', title && h('h2', title), sub && h('p.nt-sub', sub), h('div.nt-body', kids));
export const row = (label, ctl, hint) => h('div.nt-row', h('div.grow', h('div', label), hint && h('small.nt-sub', hint)), ctl);
export const kv = pairs => h('dl.kv', pairs.filter(p => p && p[1] != null && p[1] !== '').map(([k, v]) => [h('dt', k), h('dd', v)]));
export const tag = (text, kind = '') => h('span.tag', { cls: kind }, text);
export const problem = (e, again) => h('div.empty', icon('warn'), h('p', e.message), again && btn(t('다시 시도', 'Try again'), again));

/** 페이지 하나가 사는 동안의 것들: 떠나면 모두 정리 */
export class Page {
  constructor(root) { this.root = root; this.offs = []; this.ac = new AbortController(); this.sig = this.ac.signal; }
  on(ev, f) { this.offs.push(listen(ev, f)); }
  every(ms, f) { const i = setInterval(() => { if (!document.hidden) f(); }, ms); this.offs.push(() => clearInterval(i)); }
  off(f) { this.offs.push(f); }
  gone() { this.ac.abort(); this.offs.forEach(f => f()); }
  frame(title, opt = {}) { this.state = h('p', opt.state || ''); this.main = h('main.nt-page', { cls: opt.wide ? 'wide' : '', id: 'main', tabindex: '-1' }, h('header.nt-head', h('div.headrow', h('h1', title), opt.side), this.state), this.body = h('div.pagebody')); this.dockEl = h('div.nt-dock', { hidden: true }); fill(this.root, this.main, this.dockEl); return this; }
  say(...x) { fill(this.state, ...x); }
  put(...x) { fill(this.body, ...x); }
  dock(...x) { fill(this.dockEl, ...x); this.dockEl.hidden = !x.flat(9).some(Boolean); }
  /** 불러와서 그림. 잘못되면 까닭과 다시 시도 */
  async load(f, draw, into = this.body) { fill(into, spin()); try { const d = await f(); if (this.sig.aborted) return; fill(into, draw(d)); return d; } catch (e) { if (!this.sig.aborted) fill(into, problem(e, () => this.load(f, draw, into))); } }
}

/** 탭: 주소 #페이지/탭 을 따라감 */
export function tabs(page, id, items, cur, draw) {
  const bar = h('div.tabs', { role: 'tablist' }), body = h('div.tabbody'); let sub = null; const go = k => { history.replaceState(null, '', '#' + id + '/' + k); show(k); };
  const show = k => { sub?.gone(); page.dock(); sub = new Page(body); sub.say = (...x) => page.say(...x); sub.dock = (...x) => page.dock(...x); sub.body = body; fill(bar, items.map(([n, x]) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(n === k), tabindex: n === k ? 0 : -1, onclick: () => go(n) }, x))); body.replaceChildren(); draw(k, sub); };
  bar.addEventListener('keydown', e => { const d = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0; if (!d) return; const l = [...bar.children], i = l.indexOf(document.activeElement); const n = items[(i + d + items.length) % items.length][0]; go(n); [...bar.children].find(b => b.getAttribute('aria-selected') === 'true').focus(); });
  page.off(() => sub?.gone()); page.put(bar, body); show(items.some(i => i[0] === cur) ? cur : items[0][0]);
}

/** 표. cols: [{id, name, get(r) 정렬용, show(r) 보임(기본 get), cls, num, w, hide: 2(<840) · 3(<1100)}] opt: {key, click(r), sort, desc, find(r), empty, depth(r)} */
export function table(cols, opt) {
  let rows = [], order = opt.sort ?? cols[0].id, desc = !!opt.desc, q = '', shown = []; const trs = new Map(), head = h('tr'), tb = h('tbody'), note = h('div.empty', { hidden: true }), el = h('div.tblwrap', h('table.tbl', h('thead', head), tb), note);
  const drawHead = () => fill(head, cols.map(c => h('th', { cls: cl(c), scope: 'col', 'aria-sort': c.id === order ? (desc ? 'descending' : 'ascending') : null }, c.name ? h('button', { type: 'button', onclick: () => { if (order === c.id) desc = !desc; else { order = c.id; desc = !!c.num; } drawHead(); render(); opt.onsort?.(order, desc); } }, c.name, h('span.arr', c.id === order ? (desc ? '↓' : '↑') : '')) : ''))), cl = c => (c.cls || '') + (c.num ? ' num' : '') + (c.hide ? ' h' + c.hide : '');
  function line(r) { const e = h('tr', { tabindex: opt.click ? 0 : null }, cols.map(c => h('td', { cls: cl(c) }))); e.vals = []; if (opt.click) { e.addEventListener('click', ev => { if (!ev.target.closest('button,input,a,select')) opt.click(e.row); }); e.addEventListener('keydown', ev => { if ((ev.key === 'Enter' || ev.key === ' ') && ev.target === e) { ev.preventDefault(); opt.click(e.row); } }); e.addEventListener('contextmenu', ev => { if (opt.menu) { ev.preventDefault(); opt.click(e.row); } }); } return e; }
  function render() {
    const c = cols.find(x => x.id === order) || cols[0], g = c.get; let l = q ? rows.filter(r => (opt.find ? opt.find(r) : Object.values(r).join(' ')).toLowerCase().includes(q)) : rows.slice(); if (opt.filter) l = l.filter(opt.filter);
    const cmp = (a, b) => { const x = g(a), y = g(b), v = typeof x === 'number' || typeof y === 'number' ? (x || 0) - (y || 0) : String(x ?? '').localeCompare(String(y ?? ''), undefined, { numeric: true }); return (desc ? -v : v) || (opt.key(a) < opt.key(b) ? -1 : 1); };
    l.sort(cmp); if (opt.arrange && !q) l = opt.arrange(l, cmp); shown = l; const cap = opt.cap || 3000, over = l.length - cap; if (over > 0) l = l.slice(0, cap); const keep = new Set(); let at = tb.firstChild;
    for (const r of l) { const k = opt.key(r); keep.add(k); let e = trs.get(k); if (!e) trs.set(k, e = line(r)); e.row = r; const cs = opt.rowcls?.(r) || ''; if (e.className !== cs) e.className = cs; cols.forEach((c2, i) => { const v = (c2.show || c2.get)(r); if (v instanceof Node || Array.isArray(v)) { const sg = c2.sig ? c2.sig(r) : NaN; if (e.vals[i] !== sg) { fill(e.children[i], v); e.vals[i] = sg; } } else if (e.vals[i] !== v) { e.children[i].textContent = v ?? ''; e.vals[i] = v; } }); if (at === e) at = at.nextSibling; else tb.insertBefore(e, at); }
    for (const [k, e] of trs) if (!keep.has(k)) { e.remove(); trs.delete(k); }
    note.hidden = l.length > 0 && over <= 0; if (!l.length) fill(note, q ? t(`‘${q}’ 와 맞는 것이 없습니다.`, `Nothing matches “${q}”.`) : opt.empty || t('비어 있습니다.', 'Nothing here.')); else if (over > 0) fill(note, t(`${num(over)}개가 더 있습니다. 찾기로 좁혀 보세요.`, `${num(over)} more. Search to narrow it down.`));
  }
  drawHead(); el.set = r => { rows = r; render(); return el; }; el.search = v => { q = v.trim().toLowerCase(); render(); }; el.again = render; el.clear = () => { trs.clear(); tb.replaceChildren(); render(); }; Object.defineProperty(el, 'count', { get: () => shown.length }); return el;
}
export const search = (tbl, hint) => { const i = input({ type: 'search', placeholder: hint || t('찾기', 'Search'), 'aria-label': hint || t('찾기', 'Search'), oninput: () => tbl.search(i.value) }); return h('div.find', icon('search'), i); };
export const bar2 = (...x) => h('div.toolbar', x);

/** 옆 창(넓을 때) · 아래에서 올라오는 창(폰) */
/** dirty() 가 참이면 닫기 전에 물어봄 (쓰던 글이 창 옆을 잘못 눌러 사라지지 않게) */
export function sheet(title, sub, body, acts, onclose, dirty) {
  let asked = false, sure = false; const shut = async () => { if (asked) return; asked = true; const no = dirty?.() && !await ask(t('저장하지 않고 닫을까요?', 'Close without saving?'), t('쓰던 글이 사라집니다.', 'What you typed will be lost.'), t('닫기', 'Close')); asked = false; if (no) return; sure = true; d.close(); };
  const d = h('dialog.nt-dialog.sheet', { onclose: () => { if (dirty?.() && !sure && d.isConnected) { d.showModal(); shut(); return; } d.remove(); onclose?.(); } }, h('header', h('div.grow', h('h2', title), sub && h('p.nt-sub', sub)), h('button.nt-btn.quiet.sq', { type: 'button', 'aria-label': t('닫기', 'Close'), onclick: shut }, icon('close'))), h('div.sheetbody', body), acts && h('div.nt-acts', acts)); d.dirty = dirty; d.addEventListener('keydown', e => { if (e.key === 'Escape' && dirty?.()) { e.preventDefault(); shut(); } }); d.addEventListener('cancel', e => { if (dirty?.()) { e.preventDefault(); shut(); } }); d.addEventListener('click', e => { if (e.target === d) shut(); }); document.body.append(d); d.showModal(); return d;
}
/** 오래 걸리는 일: 진행 · 멈추기 */
export function jobView(page, start, done) {
  const box = h('div.job'); (async () => {
    let j; try { j = await start(); } catch (e) { fail(e); fill(box, problem(e)); return; } const stop = btn(t('멈추기', 'Stop'), () => op('job.stop', { id: j.id }).catch(fail)), i = h('i'), txt = h('div'), now = h('div.nt-sub.cut'); fill(box, txt, h('div.nt-bar', i), now, stop); page.off(() => { if (!j.done) op('job.stop', { id: j.id }).catch(() => { }); });
    try { j = await watch(j, x => { j = x; i.style.width = (x.pct || 0) + '%'; txt.textContent = t(`${num(x.files)}개 · ${size(x.bytes)} 살펴봄`, `${num(x.files)} files, ${size(x.bytes)} checked`); now.textContent = x.now || ''; }, page.sig); } catch (e) { fill(box, problem(e)); return; }
    if (page.sig.aborted) return; if (j.error) fill(box, problem({ message: j.error })); else fill(box, done(j.result, j));
  })(); return box;
}
export { h, fill, add, t, icon, btn, input, fail, busy, op, size, num, live, me };
