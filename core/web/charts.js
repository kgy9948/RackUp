// 그래프: 영역 그래프(마우스를 올리면 값) · 칸 막대 · 사용량 지도. 색은 테마 변수만 씀
import { h, s, t, size, fill } from './core.js';

/** 지난 시간 그래프. series: [{name, color(css 변수), pts:[[초, 값|null]…]}], opt: {max, unit(v), from, to, height, gap: 이만큼(초) 비면 잇지 않음} */
export function timeChart(opt) {
  const W = 600, H = opt.height || 120, box = h('div.chart'), tip = h('div.tip', { hidden: true }), svg = s('svg', { viewBox: `0 0 ${W} ${H}`, preserveAspectRatio: 'none', role: 'img' });
  const top = h('span.ytop'), left = h('small'), right = h('small'), line = s('line', { y1: 0, y2: H, class: 'cross', visibility: 'hidden' }), g = s('g'); let S = [], from = 0, to = 1, max = 1;
  for (const y of [.25, .5, .75]) svg.append(s('line', { x1: 0, x2: W, y1: H * y, y2: H * y, class: 'gridline' })); svg.append(g, line); box.append(svg, top, tip, h('div.xax', left, right));
  const X = x => (x - from) / (to - from) * W, Y = v => H - Math.min(1, Math.max(0, v / max)) * (H - 4) - 1;
  function set(series, a, b, clock) {
    S = series; from = a; to = b; max = opt.max || niceMax(Math.max(opt.min || 1, ...series.flatMap(q => q.pts.map(p => p[1] ?? 0)))); top.textContent = opt.unit(max); left.textContent = (clock || stamp)(a, b - a); right.textContent = (clock || stamp)(b, b - a); g.replaceChildren();
    for (const q of series) {
      let run = []; const runs = []; let prev = null; const gap = Math.max(opt.gap || 12, (b - a) / 40); for (const p of q.pts) { if (p[1] == null || p[0] < a) { if (p[1] == null && run.length) { runs.push(run); run = []; } continue; } if (prev && p[0] - prev > gap && run.length) { runs.push(run); run = []; } run.push(p); prev = p[0]; } if (run.length) runs.push(run);
      for (const r of runs) { const d = r.map((p, i) => (i ? 'L' : 'M') + X(p[0]).toFixed(1) + ' ' + Y(p[1]).toFixed(1)).join(''); if (!q.thin) g.append(s('path', { d: d + `L${X(r[r.length - 1][0]).toFixed(1)} ${H}L${X(r[0][0]).toFixed(1)} ${H}Z`, class: 'area ' + (q.color || 'c1') })); g.append(s('path', { d, class: 'ln ' + (q.color || 'c1'), 'vector-effect': 'non-scaling-stroke' })); }
    }
    svg.setAttribute('aria-label', series.map(q => { const l = q.pts.filter(p => p[1] != null).pop(); return q.name + ' ' + (l ? opt.unit(l[1]) : '–'); }).join(', '));
  }
  const at = e => {
    const r = svg.getBoundingClientRect(), x = Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), tt = from + x * (to - from); let best = null; for (const q of S) for (const p of q.pts) if (p[1] != null && (!best || Math.abs(p[0] - tt) < Math.abs(best - tt))) best = p[0]; if (best == null) return;
    line.setAttribute('x1', X(best)); line.setAttribute('x2', X(best)); line.setAttribute('visibility', 'visible'); fill(tip, h('b', stamp(best, to - from)), S.map(q => { const p = q.pts.reduce((m, k) => k[1] != null && (!m || Math.abs(k[0] - best) < Math.abs(m[0] - best)) ? k : m, null); return p && h('span', h('i.key', { cls: q.color || 'c1' }), q.name + ' ' + opt.unit(p[1])); })); tip.hidden = false; tip.style.left = Math.min(r.width - tip.offsetWidth, Math.max(0, X(best) / W * r.width - tip.offsetWidth / 2)) + 'px';
  };
  svg.addEventListener('pointermove', at); svg.addEventListener('pointerdown', at); svg.addEventListener('pointerleave', () => { tip.hidden = true; line.setAttribute('visibility', 'hidden'); });
  box.set = set; return box;
}
const niceMax = v => { const e = 10 ** Math.floor(Math.log10(v)); for (const m of [1, 1.5, 2, 3, 5, 7.5, 10]) if (v <= m * e) return m * e; return v; };
export function stamp(x, span) { const d = new Date(x * 1000); return span > 2 * 86400 ? d.toLocaleDateString(document.documentElement.lang, { month: 'short', day: 'numeric', hour: span < 8 * 86400 ? 'numeric' : undefined }) : d.toLocaleTimeString(document.documentElement.lang, { hour: '2-digit', minute: '2-digit', second: span <= 600 ? '2-digit' : undefined }); }
export const legend = items => h('div.legend', items.map(([name, color, val]) => h('span', h('i.key', { cls: color }), name, val != null && h('b', val))));

/** 막대 하나. 80 · 90% 를 넘으면 색이 바뀌고 글자로도 알 수 있게 부르는 쪽에서 값을 적음 */
export function bar(p, label) { const i = h('i'), b = h('div.nt-bar', { role: 'progressbar', 'aria-label': label, 'aria-valuemin': 0, 'aria-valuemax': 100 }, i); b.set = v => { v = Math.max(0, Math.min(100, +v || 0)); i.style.width = v + '%'; b.setAttribute('aria-valuenow', Math.round(v)); b.classList.toggle('hot', v >= 90); b.classList.toggle('warm', v >= 80 && v < 90); return b; }; return b.set(p); }
/** 나란한 조각 막대 (메모리 구성 · 파일 종류) */
export const stack = parts => h('div.stack', parts.filter(p => p.v > 0).map(p => h('i', { cls: p.color, title: p.name + ' ' + size(p.v), css: { 'flex-grow': p.v } })));

/** 사용량 지도 (squarified). 폴더를 누르면 안으로 */
export function treemap(root, onPath) {
  const box = h('div.tmap', { role: 'group' }), crumb = h('div.crumbs'), list = h('ul.nt-list.maplist'), out = h('div', crumb, h('div.mapsplit', box, list)); let path = [root];
  const draw = () => {
    const cur = path[path.length - 1], W = box.clientWidth || 600, H = box.clientHeight || 340; onPath?.(path); fill(crumb, path.map((n, i) => [i > 0 && h('span.nt-sub', '›'), h('button.nt-btn.quiet', { type: 'button', disabled: i === path.length - 1, onclick: () => { path = path.slice(0, i + 1); draw(); } }, n.name)]), h('span.nt-sub', size(cur.size)));
    const kids = (cur.kids || []).filter(k => k.size > 0).sort((a, b) => b.size - a.size), sum = kids.reduce((a, k) => a + k.size, 0), rest = cur.size - sum; const open = k => () => { path = [...path, k]; draw(); }; if (rest > cur.size * .01) kids.push({ name: t('그 밖의 작은 것들', 'Smaller items'), size: rest, etc: true }); box.replaceChildren();
    squarify(kids, 0, 0, W, H).forEach(([k, x, y, w, hh], i) => { if (w < 3 || hh < 3) return; const e = h(k.dir ? 'button.cell' : 'div.cell', { cls: (k.etc ? 'etc' : k.dir ? 'dir' : 'file') + ' s' + Math.min(5, i), type: k.dir ? 'button' : null, title: `${k.name} · ${size(k.size)}`, onclick: k.dir && k.kids ? open(k) : null, css: { left: x + 'px', top: y + 'px', width: w - 2 + 'px', height: hh - 2 + 'px' } }, w > 46 && hh > 22 && h('b', k.name), w > 46 && hh > 40 && h('span', size(k.size))); box.append(e); });
    fill(list, kids.slice(0, 40).map(k => h('li', h('span.grow.cut', k.dir && k.kids ? h('button.link', { type: 'button', onclick: open(k) }, k.name) : k.name), h('span.nt-sub', cur.size ? Math.round(k.size / cur.size * 100) + '%' : ''), h('b.r', size(k.size)))));
  };
  let last = 0; new ResizeObserver(() => { if (Math.abs(box.clientWidth - last) > 4) { last = box.clientWidth; draw(); } }).observe(box); return out;
}
function squarify(items, x, y, w, hh) {
  const out = [], total = items.reduce((a, i) => a + i.size, 0); if (!total || w <= 0 || hh <= 0) return out; const k = w * hh / total; let rest = items.map(i => [i, i.size * k]);
  while (rest.length) {
    const side = Math.min(w, hh); let row = [], sum = 0, worst = Infinity; while (rest.length) { const a = rest[0][1], s2 = sum + a, all = [...row, rest[0]], W = Math.max(...all.map(([, v]) => Math.max(side * side * v / (s2 * s2), s2 * s2 / (side * side * v)))); if (row.length && W > worst) break; row.push(rest.shift()); sum = s2; worst = W; }
    const d = sum / side; let o = 0; for (const [i, a] of row) { const l = a / d; out.push(w >= hh ? [i, x, y + o, d, l] : [i, x + o, y, l, d]); o += l; } if (w >= hh) { x += d; w -= d; } else { y += d; hh -= d; }
  }
  return out;
}
