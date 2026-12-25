// Модели оружия, разобранные на детали, и обвесы. Единица измерения сантиметр, ось X идёт к дулу, начало координат на задней части ствольной коробки.
// Ствол состоит из корпуса (body), заводского надульника (dev), магазина (mag) и съёмного целика (iron). Обвес ставится на место детали,
// у прицела и рукоятки начало координат лежит на планке, у надульника на срезе ствола, у магазина там же, где у оружия.
import { Shape } from '/src/client/gfx/shape.js';
import { TIERS } from '/src/shared/data/items.js';

const K = '#3d4145', K2 = '#292b2e', KW = '#666b70', POLY = '#2f3134', PLUM = '#3b2322', WOOD = '#6a3a1d', WOOD2 = '#532c17', FDE = '#8f7c58', OLIVE = '#4d5338', BRASS = '#b08a3c', HOLE = '#0b0b0c', LENS = '#3a100d';

class Part extends Shape {
  T(m, x0, x1, y, r, c, o = {}) { return this.cyl(m, r, o.r2 ?? r, Math.abs(x1 - x0), c, (x0 + x1) / 2, y, o.z || 0, 'x', o.seg || 14); }
  B(m, x0, y0, x1, y1, w, c, o = {}) { return this.box(m, x1 - x0, y1 - y0, w, c, (x0 + x1) / 2, (y0 + y1) / 2, o.z || 0, 0, 0, o.rz || 0); }
  rail(x0, x1, y, w = 2.1, c = K2) { this.B('dark', x0, y, x1, y + 0.5, w * 0.8, c); for (let x = x0 + 0.4; x < x1 - 0.4; x += 1.05) this.B('dark', x, y + 0.4, x + 0.55, y + 0.95, w, c); return this; }
  /** Планка под цевьём: y её верх. */
  under(x0, x1, y, w = 2.1, c = K2) { this.B('dark', x0, y - 0.5, x1, y, w * 0.8, c); for (let x = x0 + 0.4; x < x1 - 0.4; x += 1.05) this.B('dark', x, y - 0.95, x + 0.55, y - 0.4, w, c); return this; }
  /** Лазерный целеуказатель. Стоит на любом стволе, линза без света: луч включает игрок. */
  lcu(x, y, z = 0) { this.B('dark', x - 2.2, y - 2.2, x + 2.2, y, 2, K2, { z }); this.T('glass', x + 2.2, x + 2.5, y - 1.1, 0.55, LENS, { z }); this.meta.laser = [x + 2.5, y - 1.1, z]; return this; }
  drum(x, y, r, w, c, t) {
    this.cyl('dark', r, r, w, c, x, y, 0, 'z', 28); this.cyl('dark', r * 0.8, r * 0.8, w + 0.4, K2, x, y, 0, 'z', 28); for (let i = 0; i < 8; i++) { const a = (i / 8) * 6.283; this.box('dark', r * 0.5, 0.5, w + 0.7, KW, x + Math.cos(a) * r * 0.55, y + Math.sin(a) * r * 0.55, 0, 0, 0, a); }
    this.cyl('paint', r * 0.34, r * 0.34, w + 0.9, TIERS[t].color, x, y, 0, 'z', 20); return this.cyl('steel', r * 0.24, r * 0.24, w + 1.2, K, x, y, 0, 'z');
  }
  /** Изогнутый магазин: x0 начало горловины, w ширина, len длина, bend увод вперёд. loop: петля на пятке. */
  mag(x0, y0, w, len, bend, th, c, o = {}) {
    const n = 7, a = [], b = [];
    for (let i = 0; i <= n; i++) { const t = i / n, x = x0 + bend * t * t, y = y0 - len * t, s = (2 * bend * t) / len, L = Math.hypot(1, s), nx = 1 / L, ny = s / L; a.push([x, y]); b.push([x + w * nx, y + w * ny * 0.98]); }
    this.ext(o.mat || 'poly', [...a, ...b.reverse()], th, c, { b: 0.3 }); b.reverse(); const at = (i) => [(a[i][0] + b[i][0]) / 2, (a[i][1] + b[i][1]) / 2, Math.atan2(b[i][1] - a[i][1], b[i][0] - a[i][0])];
    for (let i = 2; i <= n - 1; i++) if (o.ribs !== false) { const [x, y, r] = at(i); this.box(o.mat || 'poly', w * 0.92, 0.45, th + 0.3, o.rib || c, x, y, 0, 0, 0, r); }
    const [x, y, r] = at(n); this.box('dark', w + 0.7, 0.8, th + 0.5, K2, x, y, 0, 0, 0, r);
    if (o.band) { const [x, y, r] = at(5); this.box('paint', w * 0.96, 1.1, th + 0.42, o.band, x, y, 0, 0, 0, r); }
    if (o.loop) { const s = Math.sin(r), k = Math.cos(r), P = (u, v) => [x + u * k - v * s, y + u * s + v * k]; this.ext('rubber', [P(-w * 0.52, -0.3), P(w * 0.52, -0.3), P(w * 0.5, -1.6), P(w * 0.3, -2.9), P(-w * 0.3, -2.9), P(-w * 0.5, -1.6)], th * 0.72, '#17181a', { b: 0.25, holes: [[P(-w * 0.3, -0.9), P(w * 0.3, -0.9), P(w * 0.22, -2.1), P(-w * 0.22, -2.1)]] }); }
    return this;
  }
  pistolGrip(x, y, c = POLY, mat = 'poly') { this.ext(mat, [[x, y], [x + 4.6, y], [x + 4.2, y - 2], [x + 2.4, y - 9.4], [x + 1.6, y - 10], [x - 2, y - 9.2], [x - 0.2, y - 3]], 2.7, c, { b: 0.55, bs: 2 }); for (let i = 0; i < 5; i++) this.box(mat, 3.4, 0.22, 2.86, K2, x + 1.6 - i * 0.42, y - 3.4 - i * 1.15, 0, 0, 0, 0.08); return this; }
  guard(x, y) { this.B('steel', x, y - 3.1, x + 6.4, y - 2.7, 1.1, K); this.B('steel', x + 6, y - 3, x + 6.5, y, 1.1, K); return this.ext('steel', [[x + 2.4, y], [x + 3.2, y], [x + 3.5, y - 1.6], [x + 3.1, y - 2.5], [x + 2.6, y - 1.5]], 0.6, KW, { b: 0.1 }); }
  teleStock(x, y, c = POLY) { this.T('dark', x - 17, x, y, 1.45, K); this.ext('poly', [[x - 9, y + 2], [x - 20, y + 2], [x - 21, y - 11], [x - 18.6, y - 11.4], [x - 12.6, y - 3.4], [x - 8.4, y - 2]], 3.4, c, { b: 0.6, bs: 2, holes: [[[x - 14, y - 2.2], [x - 18.6, y - 2.2], [x - 18.8, y - 7.6]]] }); return this.ext('rubber', [[x - 20, y + 2.2], [x - 21.6, y + 2], [x - 22.4, y - 11.4], [x - 20.8, y - 11.4]], 3.6, '#121212', { b: 0.4 }); }
}
const part = (f) => { const p = new Part(); f(p); return p; };

/* ---------- Семейство АК ---------- */
function akReceiver(g, len = 27) {
  g.ext('steel', [[-1, -4.4], [-1, 0.8], [len, 0.8], [len + 0.8, -0.2], [len + 0.8, -3.8], [len - 5, -4.4]], 3.3, K, { b: 0.35 });
  g.ext('steel', [[-0.4, 0.8], [0.2, 2.5], [1.8, 3.1], [len - 7, 3.3], [len - 5.6, 2.6], [len - 5.6, 0.8]], 3, KW, { b: 0.8, bs: 2 });
  for (let i = 0; i < 4; i++) g.B('steel', 3 + i * 3.4, 2.2, 3.5 + i * 3.4, 3.55, 2.5, K);
  g.B('dark', 9.5, 0.5, 19, 2, 0.3, '#0d0d0e', { z: 1.62 }); g.B('worn', 10, 0.7, 17.6, 1.7, 0.3, '#8d9297', { z: 1.66 }); g.cyl('worn', 0.45, 0.55, 2.4, KW, 16.8, 1.3, 2.7, 'z');
  g.ext('steel', [[4, -1.6], [5.6, -0.6], [15.5, -0.2], [15.8, -1], [6.4, -2], [5, -2.8]], 0.4, KW, { z: 1.9, b: 0.1 }); g.cyl('steel', 0.7, 0.7, 0.5, KW, 5, -1.8, 1.9, 'z');
  for (const [x, y] of [[2, -1], [2, -3.4], [22, -3], [24, -1]]) g.cyl('worn', 0.32, 0.32, 0.3, '#6a6d70', x, y, 1.68, 'z', 8);
  g.guard(6.6, -4.4); g.ext('steel', [[12.6, -4.4], [14, -4.4], [13.8, -6.6], [13, -6.8]], 1.6, K, { b: 0.15 }); g.B('steel', 6, -1.6, 14, -0.4, 0.5, K, { z: -1.8 }); // боковая планка под прицел
}
function akFront(g, o) { // цевьё, газоотвод, мушка
  const hg = 28, end = hg + o.hg;
  g.B('steel', 22.5, 0.8, 28.4, 3.7, 2.6, K); g.B('steel', 23.4, 3.6, 28, 4.2, 1.5, KW); g.B('steel', 22.6, 3.6, 23.4, 4.9, 1.8, K);
  if (o.modern) {
    g.ext('dark', [[hg, -3.4], [hg, 2.4], [hg + 1, 3.2], [end - 0.8, 3.2], [end, 2.4], [end, -2.6], [end - 1, -3.4]], 3.9, o.col || K2, { b: 0.7 });
    for (let i = 0; i < Math.floor((o.hg - 1) / 3.4); i++) for (const z of [1.98, -1.98]) { g.B('dark', hg + 1.8 + i * 3.4, 0.6, hg + 4.2 + i * 3.4, 1.8, 0.14, HOLE, { z }); g.B('dark', hg + 1.8 + i * 3.4, -1.6, hg + 4.2 + i * 3.4, -0.4, 0.14, HOLE, { z }); }
    g.under(hg + 1, end - 1, -3.3);
  } else {
    g.ext(o.mat || 'wood', [[hg, -3], [hg, 0.9], [end - 0.4, 0.9], [end, -0.4], [end - 1.6, -2.6], [hg + 5, -3.6]], 4, o.col || WOOD, { b: 0.75, bs: 2 }); g.ext(o.mat || 'wood', [[hg, 1.3], [hg, 3.4], [end - 0.6, 3.2], [end - 0.6, 1.3]], 3.2, o.col || WOOD, { b: 0.7, bs: 2 });
    for (let i = 0; i < 3; i++) g.B(o.mat || 'wood', hg + 3 + i * 3.6, -2, hg + 5.4 + i * 3.6, -1.5, 4.1, '#1a1009');
  }
  g.T('steel', 27, o.barrel, 0, 0.75, K); g.T('steel', end - 0.6, end + 3.4, 2.2, 0.95, K); g.B('steel', end + 2.6, -0.9, end + 5.8, 3.1, 1.9, K); if (o.rod !== false) g.T('worn', end, o.barrel - 1, -1.35, 0.24, KW);
  if (o.fs) { g.B('steel', o.fs, -1.1, o.fs + 3, 1.6, 2, K); g.B('steel', o.fs + 0.9, 1.4, o.fs + 1.5, 4, 0.5, KW); for (const z of [-0.9, 0.9]) g.ext('steel', [[o.fs + 0.2, 1.4], [o.fs + 2.4, 1.4], [o.fs + 1.9, 4.9], [o.fs + 0.9, 4.9]], 0.35, K, { z, b: 0.08 }); }
}
const akStock = (g, c, mat = 'wood') => { g.ext(mat, [[-0.6, 0.4], [-12, -0.4], [-26, -1.4], [-27, -12.6], [-24.6, -13], [-8, -5], [-0.6, -4.2]], 3.3, c, { b: 0.8, bs: 2 }); g.ext('dark', [[-26, -1.2], [-27.2, -1.6], [-28.1, -12.6], [-26.9, -13]], 3.5, K2, { b: 0.3 }); };
const skelStock = (g) => { g.box('steel', 23, 1, 1.4, K, -12, 0.2, 0, 0, 0, 0.03); g.box('steel', 24.5, 1, 1.4, K, -12.4, -5.6, 0, 0, 0, 0.36); g.B('dark', -25.6, -10.4, -24, 0.6, 2.6, K2); g.B('steel', -1.8, -4.2, -0.4, 1, 2.8, K); };
/** Кронштейн на боковой планке: стойка слева и рельс над крышкой. */
const sidePlate = (x) => part((g) => { g.B('dark', 6.4, -1.8, 13.6, -0.2, 0.7, K2, { z: -2.3 }); g.ext('dark', [[6.8, -0.4], [13.2, -0.4], [12.4, 3.9], [7.6, 3.9]], 0.6, K, { z: -2.2, b: 0.12 }); g.box('dark', 5, 0.5, 2.4, K, 10, 3.75, -1.2); g.rail(x - 6, x + 6, 3.5); g.cyl('steel', 0.7, 0.7, 0.5, KW, 8.4, -1, -2.8, 'z'); });

function ak74(t) {
  const c = TIERS[t].color, mod = t > 3, g = new Part(), poly = t === 5 ? '#34373b' : POLY; akReceiver(g); akFront(g, { hg: mod ? 19 : 15, barrel: 60, fs: 55, modern: mod, rod: !mod, ...(t === 2 ? {} : { col: mod ? (t === 5 ? '#34373b' : K2) : POLY, mat: 'poly' }) });
  if (t === 2) akStock(g, WOOD); else if (t === 3) akStock(g, POLY, 'poly'); else g.teleStock(-1, -0.6, poly); g.pistolGrip(1.6, -4.4, t === 2 ? PLUM : poly); g.lcu(51.5, -1);
  if (t === 2) g.B('paint', 28.2, -2.8, 28.9, 0.8, 4.04, c); else if (t === 3) g.B('paint', 29, -3.7, 31, -3.1, 3.6, c); else { g.B('paint', 28.6, -1.6, 30, 2.4, 4, c); g.B('paint', -14, 1.4, -10, 2, 3.5, c); } if (t === 5) { g.B('paint', 45, -2.4, 46.2, 2.4, 4, c); g.B('paint', 1.5, -0.3, 5, 0.4, 3.36, c); }
  return { body: g, dev: brake(7.5), plate: sidePlate(10), meta: { ...g.meta, grip: [3, -8], fore: [36, -3], mag: [18, -16], muz: [60, 0], dev: 7.5, under: mod ? [38, -4.3] : [37, -3.1], rail: [10, 4.4] } };
}
const brake = (len) => part((g) => { g.T('steel', 0, len, 0, 1.2, K); for (let i = 0; i < 3; i++) for (const z of [-1, 1]) g.B('dark', 1.6 + i * 1.7, -0.25, 2.6 + i * 1.7, 0.6, 0.5, '#0b0b0b', { z }); });
function aks74u() {
  const g = new Part(); akReceiver(g); akFront(g, { hg: 10, barrel: 44, fs: 0, rod: false }); g.B('steel', 39.6, -1.2, 43.4, 3.4, 2.2, K); for (const z of [-0.8, 0.8]) g.B('steel', 41, 3.2, 42.6, 5.4, 0.35, K, { z });
  g.T('steel', 43, 52, 0, 1.5, K, { r2: 1.9 }); g.T('dark', 52, 52.1, 0, 1.2, '#080808'); skelStock(g); g.pistolGrip(1.6, -4.4, PLUM); g.lcu(46, -1.4); return { body: g, meta: { ...g.meta, muzzle: [52, 0], grip: [3, -8], fore: [33, -3], mag: [18, -16] } };
}
function vityaz(t) {
  const c = TIERS[t].color, mod = t > 3, g = new Part(), poly = t === 5 ? '#34373b' : POLY; akReceiver(g, 25); akFront(g, { hg: 12, barrel: 46, fs: 42, rod: false, col: poly, mat: 'poly', modern: mod });
  if (t === 2) skelStock(g); else g.teleStock(-1, -0.6, poly); g.pistolGrip(1.6, -4.4, poly); g.B('dark', 14.6, -8, 19.8, -3.8, 2.9, K); g.lcu(38.6, mod ? -4.2 : -2.8);
  if (t === 2) g.B('paint', 28.2, -2.4, 28.9, 0.6, 4.05, c); else g.B('paint', 28.4, -2.6, 29.8, 2.2, 4.05, c); if (t > 3) g.B('paint', -14, 1.4, -10, 2, 3.5, c); if (t === 5) { g.B('paint', 38.4, -2.4, 39.6, 2.2, 4, c); g.B('paint', 1.5, -0.3, 5, 0.4, 3.36, c); }
  return { body: g, dev: part((d) => d.T('steel', -1, 4, 0, 1.25, K, { r2: 1.5 })), plate: sidePlate(10), meta: { ...g.meta, grip: [3, -8], fore: [34, -3], mag: [17, -16], muz: [46, 0], dev: 4, under: [33, mod ? -4.3 : -3], rail: [10, 4.4] } };
}
function saiga(t) {
  const c = TIERS[t].color, mod = t > 3, g = new Part(), poly = t === 5 ? '#34373b' : POLY; akReceiver(g); akFront(g, { hg: mod ? 18 : 14, barrel: 62, fs: 57, col: t === 2 ? WOOD2 : poly, mat: t === 2 ? 'wood' : 'poly', modern: mod, rod: false }); g.T('steel', 27, 62, 0, 1.25, K);
  if (t === 2) akStock(g, WOOD2); else if (t === 3) akStock(g, POLY, 'poly'); else g.teleStock(-1, -0.6, poly); g.pistolGrip(1.6, -4.4, t === 2 ? WOOD2 : poly); g.lcu(mod ? 53.6 : 51, -1.3);
  if (t === 2) g.B('paint', 28.2, -2.8, 28.9, 0.8, 4.04, c); else g.B('paint', 28.4, -2.9, 30, 2.4, 4.08, c); if (t > 3) g.B('paint', -14, 1.4, -10, 2, 3.5, c); if (t === 5) { g.B('paint', 44, -2.4, 45.2, 2.4, 4, c); g.B('paint', 1.5, -0.3, 5, 0.4, 3.36, c); }
  return { body: g, dev: part((d) => { d.T('steel', -1, 4, 0, 1.6, K); d.T('dark', 4, 4.1, 0, 1, '#070707'); }), plate: sidePlate(10), meta: { ...g.meta, grip: [3, -8], fore: [36, -3], mag: [19, -14], muz: [62, 0], dev: 4, under: [37, mod ? -4.3 : -3], rail: [10, 4.4] } };
}
/* ---------- Остальное ---------- */
function m4(t) {
  const g = new Part(), c = TIERS[t].color, tan = t === 5 ? '#34363a' : t === 4 ? FDE : POLY, mod = t > 3, end = 47;
  g.ext('dark', [[0, -0.4], [0, 3], [2, 3.6], [23, 3.6], [24, 2.8], [24, -1.6], [2, -1.6]], 2.9, K, { b: 0.45 }); g.ext('dark', [[-1.6, -4.6], [-1.6, 0.4], [1.4, -1.4], [22.6, -1.4], [22.6, -8.6], [15.2, -8.6], [14.6, -4.8], [6, -4.6]], 2.5, K, { b: 0.35 });
  g.B('dark', 10.4, 0, 17.4, 2.2, 0.3, '#0c0c0d', { z: 1.44 }); g.B('worn', 10.8, 0.3, 17, 1.7, 0.3, '#8d9297', { z: 1.46 }); g.ext('dark', [[5.6, 1], [8.4, 1.8], [8.4, 0]], 0.9, K2, { z: 1.7, b: 0.15 }); g.cyl('dark', 0.55, 0.55, 1.1, K2, 6.4, 0.2, 1.8, 'z'); g.B('dark', -2, 2.4, 1.4, 3.3, 3, KW); g.cyl('steel', 0.5, 0.5, 0.4, KW, 3, -2.6, 1.4, 'z');
  g.B('steel', 6.4, -7.6, 13.6, -7.2, 1.1, K); g.ext('steel', [[9, -4.6], [9.8, -4.6], [10, -6.2], [9.4, -7]], 0.6, KW, { b: 0.1 }); g.pistolGrip(1.6, -4.4, tan); g.rail(1, 24, 3.4); g.T('steel', 42, 56, 0.6, 0.85, K);
  if (mod) { g.ext('dark', [[24, -2.2], [24, 3.6], [end, 3.6], [end, -1.6], [end - 1, -2.2]], 3.8, tan === FDE ? FDE : '#2f3134', { b: 0.7 }); g.rail(24, end, 3.4); g.under(26, end - 1, -2.1); for (let i = 0; i < 5; i++) for (const z of [1.93, -1.93]) g.B('dark', 26.8 + i * 4, -0.3, 29.4 + i * 4, 1.3, 0.12, HOLE, { z }); g.B('dark', 42.6, 4.2, 46.4, 5, 1.9, K); g.B('steel', 44.2, 4.8, 44.8, 6.2, 0.36, KW); for (const z of [-0.85, 0.85]) g.ext('dark', [[43, 4.8], [46, 4.8], [45.2, 7], [43.8, 7]], 0.3, K, { z, b: 0.08 }); }
  else { g.T('dark', 23.6, 25.6, 0.8, 2.6, K); g.loft('poly', [{ y: 0, rx: 2.4, rz: 2.4 }, { y: 16, rx: 2.1, rz: 2.1 }], t === 3 ? '#26282b' : POLY, { seg: 12, px: 25.6, py: 0.7, rz: -Math.PI / 2 }); for (let i = 0; i < 7; i++) g.T('poly', 27.4 + i * 2, 28 + i * 2, 0.7, 2.5 - i * 0.03, K2); g.T('dark', 41.4, 42.4, 0.7, 2.5, K); g.ext('steel', [[43.4, -0.6], [48, -0.6], [46.8, 6.2], [45.8, 6.2]], 1.3, K, { b: 0.2, holes: [[[44.8, 1.7], [47, 1.7], [46.4, 4.6]]] }); }
  g.teleStock(-1.4, 0.8, tan); g.lcu(51, -0.2); if (t === 2) g.T('paint', 25.7, 26.3, 0.7, 2.52, c); else g.B('paint', mod ? 24.4 : 26, -1.7, mod ? 25.8 : 27.2, mod ? 3.3 : 3, mod ? 3.9 : 5, c); if (t === 5) { g.B('paint', 45.2, -1.5, 46.2, 3.3, 3.9, c); g.B('paint', 16, -4, 21, -3, 2.62, c); }
  const iron = t === 2 ? part((p) => p.ext('dark', [[3, 4.2], [4, 8.6], [10, 8.6], [12, 4.2]], 1.4, K, { b: 0.25, holes: [[[5, 4.9], [5.4, 7.4], [9, 7.4], [10, 4.9]]] })) : part((p) => { p.B('dark', 2.6, 4.2, 6.4, 5, 2.2, K2); p.ext('dark', [[3.2, 4.8], [3.4, 7.3], [4.8, 7.3], [5.2, 4.8]], 1.7, K, { b: 0.2 }); p.cyl('dark', 0.45, 0.45, 0.5, KW, 4.2, 5.6, 1, 'z'); });
  return { body: g, iron, dev: part((d) => { d.T('steel', 0, 4.4, 0, 1.1, K); for (const a of [-1, 1]) d.B('dark', 1, -0.4, 3.8, 0.4, 0.3, '#0a0a0a', { z: a }); }), meta: { ...g.meta, grip: [3, -8], fore: [36, -2], mag: [18, -16], muz: [56, 0.6], dev: 4.4, under: mod ? [36, -3.1] : [34, -1.6], rail: [10, 4.4] } };
}
function mp5(t) {
  const g = new Part(), c = TIERS[t].color, poly = t === 5 ? '#34373b' : POLY;
  g.T('dark', 0, 27, 1, 1.9, K, { seg: 16 }); g.ext('dark', [[0, -2.6], [0, 1.2], [27, 1.2], [27, -1.8], [20, -2.6]], 3.1, K, { b: 0.5 }); g.B('dark', 11, 0.6, 17, 2, 0.3, '#0c0c0d', { z: 1.75 }); g.B('worn', 11.4, 0.8, 16.6, 1.7, 0.3, '#8a8f94', { z: 1.8 }); g.ext('poly', [[1, -2.4], [1, -5], [13, -5], [14, -2.4]], 2.8, poly, { b: 0.35 }); g.guard(6, -5); g.pistolGrip(1.4, -4.8, poly);
  g.T('dark', 25, 41, 3.4, 1.05, K); g.cyl('steel', 0.4, 0.4, 2.4, KW, 37, 3.4, -1.7, 'z'); g.T('steel', 40, 48.4, 0, 0.8, K);
  if (t > 3) { g.ext('dark', [[26, -2.6], [26, 1.8], [40, 1.8], [40, -2], [39.4, -2.6]], 4, poly, { b: 0.7, bs: 2 }); g.under(27, 39.4, -2.5); for (let i = 0; i < 4; i++) for (const z of [2.03, -2.03]) g.B('dark', 28.4 + i * 2.8, -1.2, 30.2 + i * 2.8, 0.6, 0.12, HOLE, { z }); }
  else { g.ext('poly', [[26, -2.8], [26, 1.8], [40, 1.8], [40, -1.8], [36, -3.2]], 4.2, poly, { b: 1, bs: 2 }); for (let i = 0; i < 4; i++) g.B('poly', 28.6 + i * 2.6, -1.8, 29.6 + i * 2.6, 0.8, 4.32, K2); }
  g.torus('dark', 1.7, 0.35, K, 41.6, 5.2, 0, 'x'); g.B('dark', 41, 2.6, 42.4, 4.2, 1.4, K); g.B('steel', 41.4, 4, 41.8, 5.6, 0.35, KW); g.cyl('dark', 1.3, 1.3, 2.6, K, 3, 3.4, 0, 'z');
  if (t < 4) { g.ext('poly', [[0, 1.6], [-22, 0.6], [-24, -9.4], [-21.4, -9.8], [-7, -4.2], [0, -3.4]], 3, POLY, { b: 0.7, bs: 2 }); g.B('rubber', -24.6, -9.6, -23.4, 0.8, 3.2, '#101010', { rz: 0.08 }); } else { for (const z of [-1.2, 1.2]) g.B('steel', -19, 0.4, 0, 1.2, 0.5, K, { z }); g.ext('rubber', [[-19, 2.4], [-21, 2.2], [-22.4, -9.6], [-20.4, -9.6]], 3.2, poly, { b: 0.4 }); }
  g.B('dark', 17, -5.6, 21.6, -2, 2.6, K); g.lcu(43.4, -1); if (t === 2) g.B('paint', 26.1, -2.2, 26.7, 1.3, 4.26, c); else g.B('paint', 26.2, -2.3, 27.6, 1.4, 4.3, c); if (t === 5) { g.B('paint', 38.2, -1.7, 39.4, 1.4, 4.1, c); g.B('paint', 2.4, -4.6, 6, -3.9, 2.86, c); }
  return { body: g, dev: part((d) => d.T('steel', -0.6, 2.2, 0, 1.15, K)), plate: part((p) => { for (const x of [8, 17]) { p.box('dark', 1.6, 2.6, 0.5, K, x, 2.6, -1.7, 0.25); p.box('dark', 1.6, 2.6, 0.5, K, x, 2.6, 1.7, -0.25); } p.B('dark', 6.4, 3.4, 18.6, 4.3, 2.6, K); p.rail(6, 19, 4.2); }), meta: { ...g.meta, grip: [3, -9], fore: [33, -3], mag: [20, -14], muz: [48.2, 0], dev: 2.2, under: [33, t > 3 ? -3.5 : -2.8], rail: [12.5, 5.1] } };
}
function sv98(t) {
  const g = new Part(), c = TIERS[t].color, body = { 2: WOOD2, 3: OLIVE, 4: '#2e3032', 5: '#3a3c40' }[t], mat = t === 2 ? 'wood' : 'poly';
  g.ext(mat, [[44, -0.4], [44, -3.6], [22, -5.4], [7, -5], [4, -6.4], [1.6, -14.6], [-3.4, -14], [-3, -7.4], [-10, -6.6], [-29, -9.6], [-32, -9], [-31, 1.4], [-12, 1.6], [-8, -1], [0, -0.8]], 4.6, body, { b: 1, bs: 2, holes: t > 2 ? [[[-13, -2], [-25, -2], [-25, -5.6], [-14, -4.4]]] : [] });
  g.ext('rubber', [[-31, 1.6], [-33.4, 1.4], [-34, -9.4], [-31.6, -9.6]], 4.6, '#121212', { b: 0.4 }); g.ext(mat, [[-12, 1.8], [-25, 1.8], [-24, 3.4], [-13, 3.4]], 3, t > 2 ? POLY : body, { b: 0.6 });
  g.T('steel', -1, 25, 1, 1.75, K); g.B('dark', 9, 0.8, 17, 2.4, 0.4, '#0b0b0b', { z: 1.6 }); g.T('worn', -5, 0, 1, 1, '#7d8186'); g.box('worn', 0.9, 4.4, 0.9, KW, 2, -0.6, 3, -0.9); g.ball('dark', 1.1, K2, 2, -2, 4.6);
  g.T('steel', 24, 88, 1, 1.35, K, { r2: 1.05 }); if (t > 2) for (let i = 0; i < 6; i++) g.T('dark', 50 + i * 5, 52.4 + i * 5, 1, 1.32, K2); g.rail(0, 24, 2.7); g.B('steel', 80.6, 1.8, 83.4, 2.8, 1.5, K); g.B('steel', 81.7, 2.6, 82.3, 4.55, 0.4, KW); for (const z of [-0.95, 0.95]) g.ext('steel', [[80.8, 2.4], [83.2, 2.4], [82.6, 5.4], [81.4, 5.4]], 0.3, K, { z, b: 0.08 });
  g.guard(5, -5); g.cyl('dark', 1, 1, 3, K, 41, -4, 0, 'z'); for (const z of [-1, 1]) { const out = t > 2 ? 5.5 : 3; g.hose('steel', [[41, -4, z], [43, -11, z * out * 0.7], [44, -18, z * out]], 0.55, K); g.ball('rubber', 0.95, '#101010', 44, -18, z * out); }
  g.lcu(49, -0.5); g.B('paint', t === 2 ? 41.6 : 38, -3.3, t === 2 ? 42.3 : 39.6, -0.8, 4.7, c); if (t === 5) { g.B('paint', -28, -8.4, -26, 1, 4.68, c); g.B('paint', 24, -4.8, 26, -1, 4.7, c); }
  return { body: g, iron: part((p) => { p.B('dark', 19.6, 3.6, 23.4, 4.2, 2.2, K2); p.B('steel', 21.6, 4, 22.6, 5.2, 1.9, K); }), dev: part((d) => { d.T('steel', -1, 6, 0, 1.6, K); for (let i = 0; i < 2; i++) d.B('dark', 1 + i * 2.4, -0.6, 2.4 + i * 2.4, 0.6, 3.4, '#0b0b0b'); }), meta: { ...g.meta, grip: [1, -10], fore: [32, -5], mag: [17, -9], muz: [87, 1], dev: 6, rail: [11, 3.7] } };
}
function glock(t) {
  const g = new Part(), c = TIERS[t].color, fr = t === 5 ? '#3a3d41' : t === 4 ? '#50483a' : POLY, sl = t === 3 ? '#33373b' : t === 5 ? '#4a4e53' : K, L = 17.4;
  g.B('dark', -1, 0, L, 3.4, 2.6, sl); for (let i = 0; i < 6; i++) g.B('dark', -0.4 + i * 0.75, 0.4, i * 0.75, 3, 2.7, K2); if (t > 3) for (let i = 0; i < 4; i++) g.B('dark', 12.6 + i * 0.75, 0.4, 13 + i * 0.75, 3, 2.7, K2); g.B('dark', 6.6, 1.4, 11, 3.5, 1.6, '#0c0c0c', { z: 0.6 }); g.B('worn', 7, 1.8, 10.6, 3.35, 1.7, '#7f848a', { z: 0.5 }); g.T('dark', L, L + 0.4, 1.9, 0.75, KW); g.T('dark', L + 0.38, L + 0.44, 1.9, 0.45, '#050505');
  g.ext('poly', [[-2, 0], [L - 0.6, 0], [L - 1.2, -1.9], [6.4, -2], [4.6, -3], [3.4, -10.4], [-3.4, -9.8], [-1.6, -3]], 2.7, fr, { b: 0.45, bs: 2 }); for (let i = 0; i < 4; i++) g.box('poly', 5, 0.25, 2.8, K2, 0.7 - i * 0.35, -4.4 - i * 1.3, 0, 0, 0, 0.08); g.ext('poly', [[4.4, -2], [11, -2], [11, -5.2], [10, -6], [4.2, -5.8]], 1.3, fr, { b: 0.2, holes: [[[5.2, -2.6], [10.2, -2.6], [10.2, -4.8], [9.6, -5.2], [5, -5]]] }); g.B('steel', 7, -4.4, 7.5, -2, 0.6, KW);
  g.B('dark', -0.6, 3.4, 0.6, 4.1, 1.8, K2); g.B('glow', L - 1.8, 3.4, L - 1, 4, 0.4, '#e8e4d8'); g.lcu(13.4, -1.8); if (t === 2) g.B('paint', 1.8, -1, 4.4, -0.7, 2.74, c); else g.B('paint', -0.7, 1.2, 1.6, 1.8, 2.76, c); if (t === 5) g.B('paint', 11.4, 0.2, 16.6, 0.5, 2.66, c);
  return { body: g, plate: part((p) => { p.B('dark', 1.2, 3.35, 6, 3.8, 2.1, K2); for (const x of [1.8, 5.4]) p.cyl('steel', 0.22, 0.22, 0.1, KW, x, 3.82, 0.7, 'y', 8); }), meta: { ...g.meta, muzzle: [L + 0.4, 1.9], grip: [1, -5], fore: [3, -8], mag: [0.4, -11], muz: [L + 0.3, 1.9], dev: 0.1, rail: [3.6, 3.75], pistol: true } };
}
function ppsh() {
  const g = new Part();
  g.ext('wood', [[18, -0.6], [-4, -1], [-10, -3], [-28, -2.6], [-29, -14], [-26, -14.6], [-12, -8.6], [-6, -9.4], [-3.4, -5.4], [18, -5]], 4, WOOD, { b: 1.1, bs: 2 }); g.ext('dark', [[-28, -2.4], [-29.4, -2.6], [-30.2, -14], [-28.6, -14.4]], 4.1, KW, { b: 0.3 });
  g.T('dark', -4, 24, 1, 2, KW); g.B('dark', -4, -1.6, 24, 1.2, 3.7, KW); g.ext('dark', [[24, -2], [24, 3], [52, 3], [55, -0.4], [52, -2]], 3.5, KW, { b: 0.9, bs: 2 }); for (let i = 0; i < 5; i++) for (const z of [1.78, -1.78]) g.ext('dark', [[27 + i * 4.8, 0], [28 + i * 4.8, 1.4], [30 + i * 4.8, 1.4], [30.6 + i * 4.8, 0], [30 + i * 4.8, -0.9], [28 + i * 4.8, -0.9]], 0.2, '#0c0c0d', { z, b: 0 });
  g.T('steel', 50, 57, 0.4, 0.9, K); g.B('dark', 6, 0, 13, 1.6, 0.4, '#101010', { z: 1.9 }); g.cyl('worn', 0.5, 0.6, 2.4, KW, 11, 0.8, 3, 'z'); g.B('dark', 50, 2.8, 51.4, 5, 0.5, K); g.B('dark', 14, 2.6, 17, 4.4, 1.6, K); g.guard(2, -5); g.B('dark', 16.4, -6.4, 22, -2, 3.6, K); g.lcu(44, -2); return { body: g, meta: { ...g.meta, muzzle: [57, 0.4], grip: [-4, -7], fore: [19, -8], mag: [19, -14] } };
}
function sks() {
  const g = new Part();
  g.ext('wood', [[48, 0.2], [48, -3], [20, -5], [6, -5.2], [0, -6.4], [-6, -9], [-9, -8.4], [-14, -6], [-32, -13], [-35, -12.4], [-34, -1.6], [-12, -1], [-4, 0.4]], 4, WOOD, { b: 1.1, bs: 2 }); g.ext('dark', [[-34, -1.4], [-35.4, -1.8], [-36.2, -12.4], [-34.6, -12.8]], 4.1, KW, { b: 0.3 });
  g.ext('steel', [[-3, 0], [-2, 3], [22, 3.2], [24, 0]], 3, K, { b: 0.7, bs: 2 }); g.B('dark', 9, 1, 16, 2.8, 0.3, '#0d0d0d', { z: 1.55 }); g.cyl('worn', 0.5, 0.55, 2.4, KW, 15, 2, 2.6, 'z'); g.ext('wood', [[27, 0.4], [27, 3.4], [44, 3], [44, 0.4]], 3.2, WOOD, { b: 0.7, bs: 2 }); g.T('steel', 22, 77, 0.2, 0.85, K); g.B('steel', 44, -0.8, 48, 3.2, 2, K); g.B('steel', 24, 2.8, 28, 4.2, 1.8, K); g.B('steel', 71, -1, 74, 1.6, 2, K); g.torus('steel', 1.2, 0.25, K, 72.5, 2.8, 0, 'x');
  g.ext('worn', [[48, -2.4], [71, -1.8], [73, -1.5], [71, -1.2], [48, -1.3]], 0.6, '#8f959b', { b: 0.12 }); g.ext('dark', [[7, -5], [19, -5], [18, -8.4], [9, -9]], 2.8, K, { b: 0.4 }); g.guard(0, -5.6); g.lcu(54, -2.4); return { body: g, meta: { ...g.meta, muzzle: [77, 0.2], grip: [-7, -7], fore: [34, -4], mag: [13, -9] } };
}
function mr133() {
  const g = new Part();
  g.ext('dark', [[-1, -4], [-1, 1], [2, 3], [21, 3], [21, -4], [8, -4.4]], 3.4, K, { b: 0.6, bs: 2 }); g.B('dark', 8, -0.4, 17, 1.8, 0.3, '#0c0c0c', { z: 1.7 }); g.T('steel', 20, 76, 1.4, 1.3, K); g.T('dark', 20, 56, -1.8, 1.45, K); g.T('steel', 56, 58, -1.8, 1.6, KW); g.B('dark', 55, -2, 57, 2, 1.4, K);
  g.loft('wood', [{ y: 0, rx: 2.4, rz: 2.5 }, { y: 2, rx: 2.8, rz: 2.8 }, { y: 15, rx: 2.8, rz: 2.8 }, { y: 17, rx: 2.3, rz: 2.4 }], WOOD, { px: 30, py: -1.7, rz: -Math.PI / 2, seg: 12 }); for (let i = 0; i < 8; i++) g.T('wood', 32.6 + i * 1.6, 33.2 + i * 1.6, -1.7, 2.92, WOOD2);
  g.ext('wood', [[-0.6, 0.6], [-8, -1.6], [-32, -3.4], [-33, -14.6], [-30, -15], [-12, -8.8], [-7, -10], [-4.6, -5.6], [-0.6, -4]], 3.7, WOOD, { b: 1.05, bs: 2 }); g.ext('rubber', [[-32, -3.2], [-34, -3.4], [-35, -14.6], [-33, -15]], 3.8, '#151515', { b: 0.3 }); g.guard(1, -4); g.ball('brass', 0.45, BRASS, 75, 3, 0); g.lcu(62, 0); return { body: g, meta: { ...g.meta, muzzle: [76, 1.4], grip: [-5, -7], fore: [38, -3], mag: [14, -4] } };
}
const BUILD = { ak74, aks74u, vityaz, saiga, m4, mp5, sv98, glock, ppsh, sks, mr133 };
const cache = new Map(), once = (k, f) => { let v = cache.get(k); if (!v) cache.set(k, (v = f())); return v; };
export const gun = (base, tier) => (BUILD[base] ? once(`gun|${base}|${tier}`, () => BUILD[base](tier)) : null);

/* ---------- Магазины ---------- */
const SKIN = { 2: '#2b2e2a', 3: '#2a2e33', 4: '#6d6148', 5: '#3a3d42' };
/** Параметры магазинов: заводской, затем увеличенные по уровням. Число вместо формы означает барабан. */
const MAGS = {
  ak74: { x: 14, y: -4, w: 6.6, th: 2.5, len: 19, bend: 6.4, col: (t) => (t === 2 ? PLUM : POLY), big: { 2: [24, 9.5], 3: [26, 11], 4: [28, 12.5], 5: [24, 9.5, 4.8] } },
  aks74u: { x: 14, y: -4, w: 6.6, th: 2.5, len: 19, bend: 6.4, col: () => '#7a3b1c' },
  m4: { x: 15.4, y: -8, w: 6, th: 2.3, len: 13, bend: 2.2, mat: 'dark', col: () => KW, big: { 2: [17, 4], 3: [19, 5], 4: [21.5, 6.2], 5: [18, 4.4, 4.6] } },
  vityaz: { x: 15, y: -7, w: 4, th: 2, len: 18, bend: 1.4, col: () => POLY, big: { 2: [22, 1.8], 3: [25, 2.3], 4: [28, 2.8], 5: { drum: [17, -17, 7, 5.4], neck: [15, -12, 19.4, -6.6, 2.4] } } },
  mp5: { x: 17.2, y: -4.6, w: 3.8, th: 2, len: 17, bend: 4, mat: 'dark', col: () => KW, big: { 2: [21, 5], 3: [24, 6.4], 4: [27, 8], 5: { drum: [20, -15.4, 7, 5.4], neck: [17.2, -10, 21.4, -4.4, 2.3] } } },
  ppsh: { x: 17, y: -4, w: 4.4, th: 2.7, len: 20, bend: 5, mat: 'dark', col: () => KW },
  saiga: { x: 14, y: -4, w: 8.6, th: 3.1, len: 13, bend: 3, col: () => POLY, big: { 2: [16, 3], 3: [18.5, 3.4], 4: [22.5, 4], 5: { drum: [19, -13, 8.6, 6.4], neck: [14, -7, 23, -3.8, 3.2] } } },
};
/** kind: stock, emag, xmag. */
export const magazine = (base, kind, t) => once(`${kind}|${base}|${t}`, () => {
  const c = TIERS[t].color, m = MAGS[base];
  if (base === 'sv98') { const y = kind === 'xmag' ? { 2: -10.8, 3: -12.4, 4: -14, 5: -15.6 }[t] : -9.4; return part((g) => { g.ext('dark', [[13, -4.8], [21, -4.8], [20.6, y], [13.6, y]], 2.6, kind === 'stock' ? K : SKIN[t], { b: 0.35 }); if (kind !== 'stock') g.B('paint', 13.8, y + 1, 20.4, y + 1.9, 2.75, c); if (kind === 'emag') g.ext('rubber', [[13.4, y + 0.3], [20.8, y + 0.3], [20.4, y - 2.2], [13.8, y - 2.2]], 2, '#17181a', { b: 0.25, holes: [[[15, y - 0.4], [19.2, y - 0.4], [18.8, y - 1.5], [15.4, y - 1.5]]] }); if (kind === 'xmag') for (let i = 0; i < 3; i++) g.B('dark', 14.6 + i * 1.9, y + 2.6, 15.1 + i * 1.9, -5.4, 2.74, K2); }); }
  if (base === 'glock') { const l = kind === 'xmag' ? { 2: 2, 3: 4, 4: 6.4, 5: 9.4 }[t] : 0, dx = -l * 0.24; return part((g) => {
    g.ext('dark', [[-2.4, -3.4], [3, -3.4], [3.2 + dx, -10.3 - l], [-3.1 + dx, -9.7 - l]], 1.9, KW, { b: 0.2 }); if (l > 0) g.ext('poly', [[-3.3, -9.7], [3.5, -10.3], [3.5 + dx, -10.3 - l], [-3.3 + dx, -9.7 - l]], 2.3, SKIN[t], { b: 0.25 });
    if (kind === 'emag') { g.ext('poly', [[-3.7, -9.7], [3.7, -10.4], [4.9, -11], [4.6, -12.2], [-4.1, -11.5]], 2.9, SKIN[t], { b: 0.4, bs: 2 }); g.box('paint', 6.4, 0.4, 2.98, c, 0.1, -11.2, 0, 0, 0, -0.09); } else { g.ext('poly', [[-3.6 + dx, -9.7 - l], [3.6 + dx, -10.3 - l], [3.8 + dx, -11.1 - l], [-3.7 + dx, -10.5 - l]], 2.55, K2, { b: 0.2 }); if (l > 0) g.box('paint', 6.7, 0.6, 2.42, c, 0.1 + dx * 0.9, -10 - l * 0.9, 0, 0, 0, -0.09); } }); }
  if (!m || (kind !== 'stock' && !m.big)) return null;
  if (kind === 'stock') return part((g) => g.mag(m.x, m.y, m.w, m.len, m.bend, m.th, m.col(t), { mat: m.mat }));
  if (kind === 'emag') return part((g) => g.mag(m.x, m.y, m.w, m.len + 0.6, m.bend, m.th + 0.1, SKIN[t], { band: c, loop: true, rib: t === 4 ? '#5c523c' : K2 }));
  const b = m.big[t]; if (b.drum) return part((g) => { g.drum(...b.drum, SKIN[t], t); const [x0, y0, x1, y1, w] = b.neck; g.B('dark', x0, y0, x1, y1, w, K); }); return part((g) => g.mag(m.x, m.y, m.w, b[0], b[1], b[2] || m.th, SKIN[t], { band: c, mat: t === 2 ? 'dark' : 'poly' }));
});

/* ---------- Надульники: начало координат на срезе ствола ---------- */
const SUPP = { assault: [[15, 1.9], [17, 1.95], [19, 2], [22, 2.1]], smg: [[13, 1.85], [14.5, 1.9], [16, 1.95], [18.5, 2.05]], sniper: [[20, 2.1], [22, 2.15], [24.5, 2.2], [27, 2.3]], shotgun: [[17, 2.2], [19, 2.25], [21.5, 2.35], [24, 2.5]], pistol: [[12, 1.55], [13.5, 1.6], [15, 1.65], [17, 1.7]] };
function supp(cls, t) {
  const [len, r] = SUPP[cls][t - 2], c = TIERS[t].color, s = SKIN[t], g = new Part();
  if (cls === 'shotgun') { g.ext('dark', [[0.6, -2.4], [0.6, 2], [1.4, 2.6], [len - 1, 2.6], [len, 1.8], [len, -4], [len - 1, -4.8], [1.8, -4.8]], r * 1.7, s, { b: 0.7, bs: 2 }); g.T('dark', -1.4, 0.8, 0, 1.7, K); for (let i = 0; i < t; i++) g.B('dark', len * 0.3 + i * 2.6, -4, len * 0.3 + 1.2 + i * 2.6, 1.8, r * 1.7 + 0.1, K2); g.B('paint', 2, -4.4, 3, 2.2, r * 1.7 + 0.08, c); }
  else {
    g.T('dark', -1.2, 1, 0, r * 0.86, K); g.T('dark', 0.8, len, 0, r, s, { seg: 18 }); g.T('paint', 2, 2.8, 0, r + 0.05, c, { seg: 18 }); g.T('dark', len - 1.4, len - 0.8, 0, r + 0.12, K, { seg: 18 }); g.T('dark', 3.4, 3.9, 0, r + 0.12, K, { seg: 18 });
    if (t === 2) for (let i = 0; i < 4; i++) g.T('dark', 4.8 + i * 0.7, 5.1 + i * 0.7, 0, r + 0.08, K2, { seg: 18 });
    if (t === 3) for (let i = 0; i < 3; i++) g.T('dark', len * (0.4 + i * 0.16), len * (0.4 + i * 0.16) + 0.6, 0, r + 0.1, K2, { seg: 18 });
    if (t > 3) for (let i = 0; i < 8; i++) { const a = (i / 8) * 6.283; g.box('dark', len * 0.62, 0.36, 0.5, t === 5 ? K2 : '#4d4432', len * 0.54, Math.cos(a) * r, Math.sin(a) * r, a); } if (t === 5) g.T('dark', len * 0.5, len * 0.5 + 0.9, 0, r + 0.22, K, { seg: 18 });
  }
  g.T('dark', len - 0.02, len + 0.06, 0, cls === 'shotgun' ? 1.1 : 0.62, '#050505'); g.meta.len = len; return g;
}
function comp(cls, t) {
  const c = TIERS[t].color, s = SKIN[t] === '#6d6148' ? '#4a4d50' : K, g = new Part(), n = t; let len;
  if (cls === 'pistol') { len = 2.8 + t * 0.6; g.B('dark', 0, -1.9, len, 1.5, 2.6, s); for (let i = 0; i < t - 1; i++) g.B('dark', 0.7 + i * 0.95, 0.9, 1.2 + i * 0.95, 1.56, 1.9, HOLE); for (const z of [1.31, -1.31]) for (let i = 0; i < t - 1; i++) g.B('dark', 0.7 + i * 0.95, 0.2, 1.2 + i * 0.95, 1, 0.06, HOLE, { z }); g.B('paint', 0.4, -1.3, len - 0.4, -0.95, 2.66, c); g.T('dark', len - 0.02, len + 0.05, 0, 0.5, '#050505'); }
  else {
    const R = { assault: 1.3, smg: 1.2, sniper: 1.7, shotgun: 1.75 }[cls], step = { assault: 1.75, smg: 1.5, sniper: 2.3, shotgun: 2 }[cls]; len = 2 + n * step; g.T('steel', -1, 1.2, 0, R * 0.92, K, { seg: 16 }); g.T('paint', 1.1, 1.7, 0, R + 0.03, c, { seg: 16 });
    if (cls === 'sniper' || t > 3) { g.ext('steel', [[1.6, -R], [1.6, R], [len, R * 0.9], [len, -R * 0.9]], R * 2.1, s, { b: 0.3 }); for (let i = 0; i < n - 1; i++) g.B('dark', 2.3 + i * step, -R * 0.62, 2.3 + i * step + step * 0.55, R * 0.62, R * 2.16, HOLE); }
    else { g.T('steel', 1.6, len, 0, R, s, { seg: 16 }); for (let i = 0; i < n; i++) for (const z of [-1, 1]) g.B('dark', 2.1 + i * step * 0.86, -0.35, 2.1 + i * step * 0.86 + step * 0.5, 0.55, 0.5, HOLE, { z: z * R * 0.84 }); }
    for (let i = 0; i < t - 1; i++) g.B('dark', 2.3 + i * step, R * 0.8, 2.3 + i * step + 0.5, R + 0.06, 0.9, HOLE); if (t === 5) for (let i = 0; i < 6; i++) { const a = (i / 6) * 6.283; g.box('steel', 1.2, 0.5, 0.5, K, len + 0.4, Math.cos(a) * R * 0.75, Math.sin(a) * R * 0.75, a); } if (cls === 'shotgun') for (let i = 0; i < 8; i++) { const a = (i / 8) * 6.283; g.box('steel', 0.9, 0.55, 0.55, K, len + 0.3, Math.cos(a) * R * 0.82, Math.sin(a) * R * 0.82, a); }
    g.T('dark', len - 0.02, len + 0.05, 0, R * 0.55, '#050505');
  }
  g.meta.len = len; return g;
}
/* ---------- Рукоятки: начало координат на нижней планке ---------- */
function angled(t) {
  const c = TIERS[t].color, s = t === 2 ? POLY : SKIN[t], g = new Part(); g.B('dark', -7.6, -0.7, 6.4, 0.7, 2.5, K2); g.ext('poly', [[-8, -0.4], [6.8, -0.4], [7, -1.6], [6, -4.6], [4.6, -5.4], [2.6, -5], [-6.4, -1.9], [-8, -1.4]], 2.9, s, { b: 0.6, bs: 2, holes: t > 3 ? [[[0.6, -1.5], [4.6, -1.5], [4, -3.6]]] : [] });
  for (let i = 0; i < 5; i++) g.box('poly', 0.5, 0.35, 2.96, t === 4 ? '#574d39' : K2, -4.6 + i * 1.7, -2.45 - i * 0.6, 0, 0, 0, -0.34); g.B('paint', 5, -1.3, 6.6, -0.8, 2.96, c); if (t === 5) g.box('paint', 7.4, 0.3, 2.94, c, -2, -1.6, 0, 0, 0, -0.1); g.meta.hold = [-0.6, -2.6]; return g;
}
function rk(t) {
  const c = TIERS[t].color, two = t > 3, s = two ? (t === 5 ? '#33363a' : '#3c3f43') : t === 2 ? POLY : '#2a2e33', g = new Part(); g.B('dark', -2.6, -1, 2.6, 0.7, 2.7, K); g.cyl('steel', 0.42, 0.42, 3.3, KW, -1.2, -0.3, 0, 'z', 10); g.cyl('steel', 0.42, 0.42, 3.3, KW, 1.2, -0.3, 0, 'z', 10);
  if (two) { g.ext('poly', [[-2.2, -0.9], [2.4, -0.9], [2.7, -2.2], [1.9, -3.4], [2.3, -5], [1.7, -6.4], [2.2, -8], [-1.6, -8.4], [-2, -5]], 2.6, s, { b: 0.65, bs: 2 }); for (let i = 0; i < 3; i++) g.box('rubber', 0.5, 1.1, 2.7, '#141517', -1.7 + i * 0.05, -2.8 - i * 1.7, 0); g.ext('dark', [[-1.8, -8.1], [2.4, -7.8], [2.5, -8.7], [-1.8, -9]], 2.7, K2, { b: 0.2 }); g.B('paint', -1.4, -1.8, 1.9, -1.2, 2.66, c); if (t === 5) g.box('paint', 0.5, 5, 2.66, c, 0.2, -4.8, 0); }
  else { g.ext('poly', [[-1.8, -0.9], [2, -0.9], [2.4, -4], [3.2, -8.6], [2.9, -10], [-0.5, -10.1], [-1, -8.4], [-1.6, -4]], 2.5, s, { b: 0.6, bs: 2 }); for (let i = 0; i < 6; i++) g.box('poly', 3, 0.28, 2.6, K2, 0.35 + i * 0.16, -2.8 - i * 1.05, 0, 0, 0, 0.1); g.ext('dark', [[-0.7, -9.7], [3.1, -9.6], [3.2, -10.5], [-0.7, -10.6]], 2.7, K2, { b: 0.2 }); g.B('paint', -1.5, -1.9, 1.9, -1.3, 2.56, c); }
  g.meta.hold = [0.4, -5]; return g;
}
/* ---------- Прицелы: начало координат на верхней планке ---------- */
function dot(t, p) {
  const c = TIERS[t].color, s = t === 4 ? '#5f5540' : t === 5 ? '#33363a' : K, g = new Part();
  if (p) { g.B('dark', -2.3, 0, 2, 0.75, 2.2, K2); g.ext('dark', [[-0.8, 0.7], [-0.2, 3.6], [1.4, 3.6], [1.9, 0.7]], 2.5, s, { b: 0.25 }); g.B('paint', -2, 0.3, -1.1, 0.6, 2.24, c); if (t > 3) for (const z of [1, -1]) g.B('dark', -0.3, 3.4, 1.4, 4, 0.4, s, { z }); return g; }
  g.B('dark', -2.6, 0, 2.6, 0.9, 2.4, K2); g.T('dark', -3.4, 3.4, 2.6, 1.85, s, { seg: 20 }); g.T('steel', 3, 3.7, 2.6, 2, K2, { seg: 20 }); g.T('steel', -3.7, -3, 2.6, 2, K2, { seg: 20 }); g.T('glass', 3.65, 3.75, 2.6, 1.55, '#7a2a20', { seg: 20 }); g.T('glass', -3.75, -3.65, 2.6, 1.55, '#2d5d6a', { seg: 20 }); g.cyl('dark', 0.7, 0.7, 1, K2, 0, 4.6, 0, 'y'); g.T('paint', -2.6, -2, 2.6, 1.9, c, { seg: 20 });
  if (t > 2) { g.cyl('dark', 0.85, 0.85, 1.2, K2, 0.4, 2.6, 2.1, 'z'); g.cyl('steel', 0.5, 0.5, 0.2, KW, 0.4, 2.6, 2.75, 'z'); } if (t > 3) for (let i = 0; i < 6; i++) { const a = (i / 6) * 6.283; g.box('dark', 1.5, 0.3, 1, s, 4.4, 2.6 + Math.cos(a) * 1.85, Math.sin(a) * 1.85, a); } if (t === 5) { g.B('steel', -1.6, 0, 1.6, 0.6, 0.5, KW, { z: 1.5 }); g.T('paint', 1.8, 2.4, 2.6, 1.9, c, { seg: 20 }); } return g;
}
function holo(t, p) {
  const c = TIERS[t].color, s = t === 4 ? '#5f5540' : t === 5 ? '#33363a' : K, g = new Part();
  if (p) { g.B('dark', -2.8, 0, 2.6, 1, 2.4, K2); g.ext('dark', [[-0.4, 1], [-0.4, 4.4], [2.2, 4.4], [2.5, 3.9], [2.5, 1]], 2.9, s, { b: 0.25 }); g.B('paint', -2.5, 0.4, -1.2, 0.7, 2.44, c); return g; }
  g.B('dark', -4, 0, 4, 1.8, 2.8, K2); g.ext('dark', [[-0.6, 1.8], [-0.6, 6], [3.6, 6], [4, 5.2], [4, 1.8]], 3.2, s, { b: 0.3, holes: [[[0.2, 2.4], [3, 2.4], [3, 5.2], [0.2, 5.2]]] }); g.B('glass', 1.5, 2.4, 1.7, 5.3, 2.4, '#70343a'); g.B('paint', -3.4, 0.6, -1.4, 1.1, 2.86, c); for (const z of [0.7, -0.7]) g.cyl('rubber', 0.36, 0.36, 0.3, '#17181a', -2.6, 1.85, z, 'y', 10);
  if (t > 2) g.B('dark', -3.8, 1.7, -0.8, 2.3, 1, K); if (t > 3) for (const z of [1.75, -1.75]) g.ext('dark', [[-1, 1.8], [-0.6, 6.5], [4, 6.5], [4.4, 1.8]], 0.3, K, { z, b: 0.08, holes: [[[0.4, 2.6], [0.7, 5.4], [3, 5.4], [3.2, 2.6]]] }); if (t === 5) g.B('paint', 0.2, 6, 3.4, 6.35, 3.24, c); return g;
}
const OPTIC = { 2: [13, 1.45, 2.05, 3.7], 3: [18, 1.5, 2.35, 3.8], 4: [24, 1.55, 2.7, 4.1], 5: [30, 1.7, 3.1, 4.5] };
function optic(t) {
  const [len, r, bell, y] = OPTIC[t], c = TIERS[t].color, s = t === 5 ? '#33363a' : t === 4 ? '#5f5540' : K, g = new Part(), a = -len / 2, b = len / 2;
  g.T('dark', a + 3, b - 4, y, r, s, { seg: 18 }); g.T('dark', b - 5, b - 3, y, r, s, { r2: bell, seg: 20 }); g.T('dark', b - 3, b + 1, y, bell, s, { seg: 20 }); g.T('glass', b + 0.98, b + 1.06, y, bell * 0.86, '#7a4a88', { seg: 20 }); g.T('dark', a, a + 3.6, y, bell * 0.86, s, { seg: 20 }); g.T('dark', a + 3.4, a + 4.2, y, bell * 0.86, s, { r2: r, seg: 20 }); g.T('glass', a - 0.05, a, y, bell * 0.7, '#28465c', { seg: 20 });
  g.cyl('dark', 1.05, 1.05, 2, K2, 0, y + r + 0.9, 0, 'y'); g.cyl('dark', 1.05, 1.05, 1.8, K2, 0, y, r + 0.9, 'z'); if (t > 3) g.cyl('dark', 1.05, 1.05, 1.8, K2, 0, y, -r - 0.9, 'z'); g.T('paint', b - 2.4, b - 1.7, y, bell + 0.04, c, { seg: 20 }); if (t === 5) g.T('paint', a + 2.2, a + 2.8, y, bell * 0.86 + 0.04, c, { seg: 20 });
  const d = Math.min(4.6, len * 0.22); for (const x of t === 2 ? [0] : [-d, d]) { g.B('steel', x - (t === 2 ? 2.2 : 0.9), 0, x + (t === 2 ? 2.2 : 0.9), y - r + 0.4, 2.2, K2); g.T('steel', x - 0.9, x + 0.9, y, r + 0.35, K2, { seg: 18 }); g.cyl('steel', 0.5, 0.5, 0.6, KW, x, 0.6, 1.3, 'z'); } g.meta = { len, bell, y }; return g;
}
const CLS = ['assault', 'smg', 'sniper', 'shotgun', 'pistol'], BASE = { assault: 'ak74', smg: 'vityaz', sniper: 'sv98', shotgun: 'saiga', pistol: 'glock' };
/** Все обвесы: ключ сетки и построитель. */
export function* attachments() {
  for (let t = 2; t < 6; t++) {
    for (const c of CLS) { yield [`supp|${c}|${t}`, once(`supp|${c}|${t}`, () => supp(c, t))]; yield [`comp|${c}|${t}`, once(`comp|${c}|${t}`, () => comp(c, t))]; }
    yield [`angled|${t}`, once(`angled|${t}`, () => angled(t))]; yield [`rk|${t}`, once(`rk|${t}`, () => rk(t))]; yield [`optic|${t}`, once(`optic|${t}`, () => optic(t))]; for (const [k, f] of [['dot', dot], ['holo', holo]]) for (const p of ['', '|p']) yield [`${k}|${t}${p}`, once(`${k}|${t}${p}`, () => f(t, !!p))];
    for (const b of ['ak74', 'm4', 'vityaz', 'mp5', 'saiga', 'sv98', 'glock']) for (const k of ['emag', 'xmag']) yield [`${k}|${b}|${t}`, magazine(b, k, t)];
  }
}
/** Модель предмета-обвеса для иконки: сама деталь и поворот. */
export function modIcon(d) {
  const t = d.tier, cls = d.base.split('_')[1], k = d.kind, m = k === 'supp' ? supp(cls, t) : k === 'comp' ? comp(cls, t) : k === 'angled' ? angled(t) : k === 'rk' ? rk(t) : k === 'optic' ? optic(t) : k === 'dot' ? dot(t) : k === 'holo' ? holo(t) : magazine(BASE[cls], k, t);
  return [m, k === 'supp' ? [0.18, -0.3, 0] : k === 'optic' ? [0.24, -0.42, 0] : k === 'emag' || k === 'xmag' ? [0.1, -0.5, 0] : [0.3, -0.62, 0]];
}
/** Ствол в сборе: список деталей со сдвигами. */
export function whole(base, tier) { const g = gun(base, tier), l = [[g.body, 0, 0]]; if (g.iron) l.push([g.iron, 0, 0]); if (g.dev) l.push([g.dev, ...g.meta.muz]); const m = base === 'pm' ? null : magazine(base, 'stock', tier); if (m) l.push([m, 0, 0]); return l; }
