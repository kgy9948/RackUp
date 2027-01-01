// 돌보기: 오늘의 PC · 바로 고침 · 전후 비교 · 고장 예보(LABS). 한눈에 화면의 조각도 여기서 그림
import { t, h, fill, icon, btn, op, busy, tag, input, sec, tabs, empty, problem, size, row, fail } from '../ui.js';
import { ask, dialog, field, can, when, ago, toast, copy, select, toggle, me } from '../core.js';
import { timeChart } from '../charts.js';
import { moment } from './moment.js';

const LV = { good: ['check', 'good'], info: ['dots', ''], warn: ['warn', 'warn'], bad: ['warn', 'bad'] };
const mark = lv => { if (lv === 'info') return h('span.lv', h('i.dot')); const [i, c] = LV[lv] || LV.info; return h('span.lv', { cls: c }, icon(i)); };
const lineOf = x => h('li', mark(x.level), x.page && x.page !== 'home' ? h('a.grow', { href: '#' + x.page }, x.text) : h('span.grow', x.text));

export function care(pg, sub) {
  pg.frame(t('돌보기', 'Care')); tabs(pg, 'care', [['today', t('오늘의 PC', 'Today')], ['fix', t('바로 고침', 'Quick fixes')], ['moment', t('그때 보기', 'Look back')], ['snap', t('전후 비교', 'Before and after')], ['ahead', t('고장 예보', 'Early signs')]].filter(x => x[0] !== 'ahead' || me.v.labs?.forecast), sub.split('/')[0], (k, p) => k === 'moment' ? moment(p, sub.startsWith('moment/') ? sub.slice(7) : '') : ({ today, fix, snap, ahead })[k](p));
}

// ── 오늘의 PC ──
function today(p) {
  let back = 0; const box = h('div'), name = h('b'), prev = h('button.nt-btn.sq', { type: 'button', 'aria-label': t('하루 전', 'Day before'), onclick: () => { back++; get(); } }, icon('left')), next = h('button.nt-btn.sq', { type: 'button', 'aria-label': t('하루 뒤', 'Day after'), onclick: () => { back--; get(); } }, icon('right')); let last = null;
  const cp = btn(t('글로 복사', 'Copy as text'), () => last && copy([`${me.v ? document.title.split(' · ').pop() : ''} · ${last.day}`, last.head, ...last.lines.map(x => '- ' + x.text)].join('\n')), 'quiet', 'copy');
  const get = async () => { prev.disabled = back >= 6; next.disabled = back <= 0; try { const r = last = await op('care.today', { back }); if (p.sig.aborted) return; name.textContent = back === 0 ? t('오늘', 'Today') : back === 1 ? t('어제', 'Yesterday') : new Date(r.day + 'T12:00').toLocaleDateString(document.documentElement.lang, { month: 'long', day: 'numeric', weekday: 'short' }); fill(box, h('div.dayhead', { cls: r.level }, mark(r.level), h('h2', r.head)), h('ul.nt-list.daylines', r.lines.map(lineOf))); } catch (e) { fill(box, problem(e, get)); } };
  p.say(t('이 PC 가 하루를 어떻게 보냈는지 몇 줄로 봅니다. 기록은 이 PC 안에만 있습니다.', 'How this PC spent the day, in a few lines. The records stay on this PC.')); fill(p.body, h('section.nt-sec', h('div.between', h('div.toolbar.daynav', prev, name, next), cp), box)); fill(box, h('div.wait')); get(); p.every(60000, () => back === 0 && get()); p.on('care', () => back === 0 && get());
}
export function todayTile(pg) {
  const l = h('div'), get = async () => { try { const r = await op('care.today'); if (pg.sig.aborted) return; const top = r.lines.filter(x => x.level === 'warn' || x.level === 'bad'), rest = r.lines.filter(x => !top.includes(x)); fill(l, h('div.dayhead', { cls: r.level }, mark(r.level), h('b', r.head)), h('ul.nt-list.daylines', [...top, ...rest].slice(0, Math.max(4, top.length)).map(lineOf))); } catch { } }; get(); pg.every(60000, get); pg.on('care', get); return { el: l };
}

// ── 바로 고침 ──
function fix(p) {
  p.say(t('확실한 것만 보여 줍니다. 누르기 전에는 아무것도 하지 않고, 한 일은 되돌릴 수 있습니다.', 'Only clear cases are shown. Nothing happens until you press, and what was done can be undone.')); let soon; const later = () => { clearTimeout(soon); soon = setTimeout(get, 250); };
  const go = async (x, b) => { if (!await ask(x.title, null, t('고치기', 'Fix it'), { safe: true, body: h('div', h('p', t('이대로 합니다:', 'This is what it does:')), h('ul.nt-list', x.will.map(w => h('li', icon('play'), w))), h('p.nt-sub', t('되돌리기: ', 'Undo: ') + x.undo)) })) return; await busy(b, async () => { const r = await op('fix.do', { id: x.id, seen: x.seen, confirm: true }); toast(t('고쳤습니다', 'Fixed'), false, r.act.undo && { label: t('되돌리기', 'Undo'), f: () => undo(r.act) }); }); get(); };
  const undo = async (a, b) => { await busy(b, async () => { const r = await op('fix.undo', { id: a.id, confirm: true }); toast(r.ok ? t('되돌렸습니다', 'Undone') : t('일부만 되돌렸습니다: ', 'Only partly undone: ') + r.why, !r.ok); }); get(); };
  const hide = (x, on, b) => busy(b, async () => { await op('fix.hide', { id: x.id, on }); get(); });
  const card = (x, off) => h('section.nt-box.fixcard', h('div.fixtop', mark(x.level), h('div.grow', h('h3', x.title), h('p.nt-sub', x.why))), x.will.length > 0 && h('div.fixdo', h('small.nt-sub', t('할 일', 'What it does')), x.will.map(w => h('div', w)), h('small.nt-sub.block', t('되돌리기: ', 'Undo: ') + x.undo)), x.admin && h('small.nt-warn.block', t('관리 권한이 켜져 있어야 됩니다. PC 의 설정 › 인증서 · 백업에서 켭니다.', 'Needs admin rights. Turn them on at the PC in Settings › Certificate & backup.')),
    h('div.nowacts', x.page ? h('a.nt-btn', { href: '#' + x.page }, t('살펴보기', 'Take a look')) : btn(t('고치기', 'Fix it'), e => go(x, e.currentTarget), 'primary'), can('operate') && btn(off ? t('다시 보이기', 'Show again') : t('괜찮음, 숨기기', 'It is fine, hide'), e => hide(x, !off, e.currentTarget), 'quiet')));
  const get = async () => { try { const r = await op('fix.list'); if (p.sig.aborted) return; const cards = l => h('div.nt-grid.fixgrid', l.map(x => { const c = card(x, x.hidden), b = c.querySelector('.primary'); if (b) b.disabled = !x.can; return c; }));
    fill(p.body, r.items.length ? cards(r.items) : empty(r.reading ? t('살펴보는 중입니다.', 'Still looking.') : t('고칠 것이 없습니다.', 'Nothing needs fixing.')), r.hidden.length > 0 && h('details', h('summary', t(`숨긴 것 ${r.hidden.length}개`, `${r.hidden.length} hidden`)), cards(r.hidden)),
      sec(t('한 일', 'What was done'), t(`한 시간에 ${r.perHour}번까지만 합니다.`, `At most ${r.perHour} fixes an hour.`), r.log.length ? h('ul.nt-list', r.log.map(a => h('li', h('div.grow', h('div', a.did.join(' · ') || a.title), h('small.nt-sub', [when(a.t), a.who, a.undone && t('되돌림', 'undone')].filter(Boolean).join(' · '))), a.undo && can('operate') && btn(t('되돌리기', 'Undo'), e => undo(a, e.currentTarget))))) : h('p.nt-sub', t('아직 없습니다.', 'Nothing yet.')))); } catch (e) { if (!p.sig.aborted) fill(p.body, problem(e, get)); } };
  fill(p.body, h('div.wait')); get(); p.on('care', later); p.off(() => clearTimeout(soon));
}

// ── 전후 비교 ──
function snap(p) {
  p.say(t('무엇을 설치하거나 바꾸기 전에 찍어 두면, 나중에 무엇이 달라졌는지 보입니다.', 'Take a snapshot before you install or change something, then see exactly what is different.')); const out = h('div'), list = h('div'), O = can('operate');
  const take = () => { const n = input({ maxlength: 60, placeholder: t('예: 드라이버 바꾸기 전', 'e.g. Before the driver update') }); const d = dialog(t('지금 모습 찍기', 'Take a snapshot'), h('form', { onsubmit: e => { e.preventDefault(); d.querySelector('.nt-acts .primary').click(); } }, field(t('이름', 'Name'), n), h('p.nt-sub', t('설치한 프로그램, 시작 프로그램, 서비스, 예약 작업, 방화벽 규칙, 드라이버, 남은 공간을 적습니다. 파일 내용은 적지 않습니다.', 'Records installed programs, startup apps, services, tasks, firewall rules, drivers and free space. No file contents.'))), c => [btn(t('취소', 'Cancel'), () => c(), 'quiet'), btn(t('찍기', 'Take it'), e => busy(e.currentTarget, async () => { await op('snap.take', { name: n.value }); c(); toast(t('찍었습니다', 'Taken')); get(); }), 'primary')]); n.focus(); };
  let items = [], b = ''; const show = async (a, btn_) => { fill(out, h('div.wait', h('span.nt-dots', h('i'), h('i'), h('i')), t('견주는 중. 몇 초 걸립니다.', 'Comparing. This takes a few seconds.'))); await busy(btn_, async () => { try { const r = await op('snap.diff', { a, b }); if (!p.sig.aborted) { fill(out, result(r)); out.scrollIntoView({ block: 'nearest' }); } } catch (e) { fill(out); throw e; } }); };
  const get = async () => { try { const r = await op('snap.list'); if (p.sig.aborted) return; items = r.items; p.dock(O && [h('span.grow'), btn(t('지금 모습 찍기', 'Take a snapshot'), take, 'primary', 'plus')]);
    fill(list, sec(t('찍어 둔 것', 'Snapshots'), items.length > 1 ? null : null, items.length > 1 && row(t('무엇과 견줄까요', 'Compare with'), select([['', t('지금', 'Now')], ...items.map(x => [x.id, x.name + ' · ' + when(x.t)])], b, v => b = v, t('무엇과 견줄까요', 'Compare with'))), items.length ? h('ul.nt-list', items.map(x => h('li', h('div.grow', h('div', x.name, ' ', x.auto && tag(t('저절로', 'automatic'))), h('small.nt-sub', `${when(x.t, true)} · ${ago(x.t)}`)), O && btn(t('견주기', 'Compare'), e => x.id === b ? toast(t('같은 것끼리는 견줄 수 없습니다', 'Pick two different ones'), true) : show(x.id, e.currentTarget)), O && h('button.nt-btn.quiet.sq', { type: 'button', 'aria-label': t(`${x.name} 지우기`, `Delete ${x.name}`), onclick: async e => { const k = e.currentTarget; if (await ask(t(`‘${x.name}’ 지우기`, `Delete “${x.name}”`), t('이 기록만 지웁니다. PC 는 바뀌지 않습니다.', 'Only this record is deleted. The PC does not change.'), t('지우기', 'Delete'))) busy(k, async () => { await op('snap.del', { id: x.id, confirm: true }); get(); }); } }, icon('close'))))) : empty(t('아직 찍어 둔 것이 없습니다.', 'No snapshots yet.')), row(t('하루에 한 번 저절로 찍기', 'Take one a day automatically'), (() => { const s = toggle(r.daily, async (v, el) => { try { await op('snap.daily', { on: v }); } catch (e) { el.checked = !v; fail(e); } }, t('하루에 한 번 저절로 찍기', 'Take one a day automatically')); s.disabled = !r.canDaily; return s; })(), t('최근 7일치만 남깁니다.', 'Keeps the last 7 days.')))); } catch (e) { if (!p.sig.aborted) fill(list, problem(e, get)); } };
  fill(p.body, out, list); fill(list, h('div.wait')); get(); p.on('care', x => x?.snap && get());
}
function result(r) {
  const names = `${r.a.name} (${when(r.a.t)}) → ${r.b.name}${r.b.who ? ` (${when(r.b.t)})` : ''}`, delta = (a, b) => { const d = b - a; return Math.abs(d) < 1 << 20 ? t('그대로', 'unchanged') : (d > 0 ? '+' : '−') + size(Math.abs(d)); }, part = (l, sign, c, f) => l.map(x => h('li', h('span.sign', { cls: c }, sign), h('span.grow', x.name), h('span.nt-sub', f(x))));
  return sec(r.count ? t(`${r.count}가지가 달라졌습니다`, `${r.count} difference${r.count === 1 ? '' : 's'}`) : t('달라진 것이 없습니다', 'Nothing is different'), names, r.vols.length > 0 && h('div.nt-tools', r.vols.map(v => h('span.tag', `${v.id} ${t('남은 공간', 'free')} ${delta(v.from, v.to)}`)), r.mem && h('span.tag', t('쓰는 메모리 ', 'Memory in use ') + delta(r.mem.from, r.mem.to))),
    r.groups.map(g => h('div', h('h3', h('a', { href: '#' + g.page }, g.name)), h('ul.nt-list.difflist', part(g.added, '+', 'good', x => x.v), part(g.removed, '−', 'bad', x => x.v), part(g.changed, '~', 'warn', x => x.from + ' → ' + x.to)))), r.off > 0 && h('p.nt-sub', t('이 PC 에서 꺼 둔 기능의 내용은 빠져 있습니다.', 'Features turned off on this PC are left out.')));
}

// ── 고장 예보 (LABS) ──
const SURE = { low: () => t('자료가 적음', 'little data'), mid: () => t('참고할 만함', 'fair'), high: () => t('흐름이 고름', 'steady trend') };
function ahead(p) {
  p.say(t('날마다 적은 숫자의 흐름으로 어림한 것입니다. 맞지 않을 수 있습니다.', 'Rough estimates from daily readings. They can be wrong.'));
  p.load(() => op('care.forecast'), r => [r.items.length ? h('div.nt-grid.wide2', r.items.map(x => { const unit = v => (Math.round(v * 10) / 10) + (x.unit ? ' ' + x.unit : ''), c = timeChart({ min: 1, unit, height: 90 }), l = x.points; if (l.length > 1) c.set([{ name: x.title, pts: l }], l[0][0], l.at(-1)[0]); return h('section.nt-box', h('div.between', h('h3', x.title), h('span', tag(t('추정', 'Estimate'), 'warn'), ' ', tag(SURE[x.sure]?.() || x.sure))), h('p', x.text), l.length > 1 && c, h('p.nt-sub', t('근거: ', 'Based on: ') + x.basis)); })) : empty(t(`아직 ${r.have}일치만 있습니다. ${r.need}일이 모이면 보여 드립니다.`, `Only ${r.have} day${r.have === 1 ? '' : 's'} of readings so far. It starts at ${r.need} days.`)), h('p.nt-sub', t('디스크가 스스로 나쁘다고 알리는 것은 예보가 아니라 알림에서 바로 알려 드립니다.', 'If a drive itself reports a failure, that comes as an alert right away, not here.'))]);
}
