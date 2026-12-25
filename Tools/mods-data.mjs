// Обвесы на оружие: предметы, рецепты, цены и шансы найти. Есть только в Unity-версии, в браузерной обвесы были частью моделей.
// Числа по уровням идут от опытного до мастера. Новичковое оружие обвесов не принимает, поэтому первого уровня у них нет.
const PRICE = [0, 1, 2.7, 6.8, 17, 42];
const CLASSES = {
  assault: { of: 'автоматный', to: 'для автомата', k: 1, extra: [10, 15, 20, 30] },
  smg: { of: 'для ПП', to: 'для ПП', k: 0.85, extra: [10, 15, 20, 30] },
  sniper: { of: 'снайперский', to: 'для снайперской винтовки', k: 1.4, extra: [2, 5, 8, 10] },
  shotgun: { of: 'для дробовика', to: 'для дробовика', k: 0.95, extra: [2, 3, 5, 7] },
  pistol: { of: 'пистолетный', to: 'для пистолета', k: 0.75, extra: [3, 7, 11, 16] },
};
const ALL = Object.keys(CLASSES), LONG = ['assault', 'smg', 'shotgun'];
const cap = (s) => s[0].toUpperCase() + s.slice(1);
const named = (noun, c) => (c.of === c.to ? `${noun} ${c.to}` : cap(`${c.of} ${noun.toLowerCase()}`));

// kind: вид обвеса. fx: доля, на которую меняется показатель; cap добавляет патроны, zoom задаёт кратность.
const KINDS = [
  { kind: 'supp', slot: 'muzzle', price: 2000, weight: 0.45, w: 2, h: 1, name: (c) => named('Глушитель', c), silent: true, desc: 'Глушит звук выстрела. Ствол с ним длиннее и тяжелее, вскидывать дольше.',
    fx: { noise: [-0.5, -0.57, -0.64, -0.7], spread: [-0.05, -0.08, -0.11, -0.15], ads: [0.16, 0.14, 0.12, 0.1], draw: [0.18, 0.16, 0.14, 0.12] } },
  { kind: 'comp', slot: 'muzzle', price: 1500, weight: 0.15, w: 1, h: 1, name: (c) => named('Компенсатор', c), desc: 'Отводит пороховые газы вверх и прижимает ствол. Точат в мастерской на второй линии.',
    fx: { recoil: [-0.1, -0.15, -0.2, -0.26] } },
  { kind: 'angled', slot: 'grip', fits: LONG, price: 1300, weight: 0.12, w: 1, h: 1, name: () => 'Угловая рукоятка Magpul', desc: 'Кисть лежит на ней под углом, и оружие быстрее идёт к плечу.',
    fx: { recoil: [-0.04, -0.06, -0.08, -0.1], ads: [-0.06, -0.09, -0.12, -0.15], draw: [-0.06, -0.09, -0.12, -0.15], reload: [-0.04, -0.06, -0.08, -0.1] } },
  { kind: 'rk', slot: 'grip', fits: LONG, price: 1700, weight: 0.22, w: 1, h: 1, name: (c, t) => 'Рукоятка РК-' + (t < 4 ? 1 : 2), desc: 'Вертикальная рукоятка на нижнюю планку. Держит очередь, но за всё цепляется.',
    fx: { recoil: [-0.14, -0.19, -0.24, -0.3], spread: [-0.08, -0.12, -0.16, -0.2], ads: [0.14, 0.12, 0.1, 0.08], draw: [0.14, 0.12, 0.1, 0.08] } },
  { kind: 'emag', slot: 'mag', price: 1100, weight: 0.12, w: 1, h: 2, name: (c) => named('Эргономичный магазин', c).replace(/^(\S+) эргономичный/, (m, a) => `Эргономичный ${a.toLowerCase()}`), desc: 'Пятка с петлёй и гладкие губки. Входит в шахту с первого раза.',
    fx: { reload: [-0.14, -0.21, -0.28, -0.35] } },
  { kind: 'xmag', slot: 'mag', price: 1400, weight: 0.2, w: 1, h: 2, name: (c) => named('Увеличенный магазин', c).replace(/^(\S+) увеличенный/, (m, a) => `Увеличенный ${a.toLowerCase()}`), desc: 'Патронов больше, менять чуть дольше.',
    fx: { reload: [0.1, 0.09, 0.08, 0.07] } },
  { kind: 'dot', slot: 'sight', fits: ALL, price: 1600, weight: 0.2, w: 1, h: 1, name: () => 'Коллиматорный прицел', desc: 'Красная точка в трубке. Оружие быстрее ложится на цель.',
    fx: { ads: [-0.05, -0.08, -0.11, -0.14] } },
  { kind: 'holo', slot: 'sight', fits: ALL, price: 1900, weight: 0.25, w: 1, h: 1, name: () => 'Голографический прицел', desc: 'Широкое окно с сеткой. Целиться точнее, обзор почти не закрыт.',
    fx: { aim: [-0.08, -0.13, -0.18, -0.24] } },
  { kind: 'optic', slot: 'sight', fits: ['assault', 'sniper'], price: 2400, weight: 0.5, w: 2, h: 1, name: (c, t) => `Оптический прицел ${(t - 1) * 2}×`, desc: 'Увеличивает картинку в линзе, по бокам остаётся обычный вид.',
    fx: { aim: [-0.12, -0.2, -0.28, -0.36] } },
];
const money = (v) => Math.round(v / 50) * 50;

export function mods(d) {
  // Чистое оружие: магазин и звук такие же, как у младшего ранга того же ствола
  const NAMES = {
    ak74_4: 'АК-74М «Заводской»', m4_4: 'М-4А1 «Патруль»', vityaz_4: '«Витязь-СН» гарнизона', mp5_4: 'MP-5A5', mp5_5: 'MP-5 «Комендант»', saiga_4: 'Сайга-12С', saiga_5: 'Сайга-12 «Северная»',
    glock_4: 'Glock 17 Gen5', sv98_4: 'СВ-98М «Точная»',
  };
  for (const id in d.ITEMS) {
    const it = d.ITEMS[id]; if (it.cat !== 'weapon' || it.tier < 3) continue;
    const first = d.ITEMS[it.base + '_2']; const c = (d.ITEMS[id] = { ...it, mag: first.mag, noise: first.noise, name: NAMES[id] || it.name }); delete c.silent;
  }
  const out = {};
  for (const k of KINDS) for (const cls of k.fits ? [null] : ALL) for (let t = 2; t < 6; t++) {
    const c = CLASSES[cls] || { k: 1 }, base = cls ? `${k.kind}_${cls}` : k.kind, fx = Object.fromEntries(Object.entries(k.fx).map(([n, v]) => [n, v[t - 2]]));
    if (k.kind === 'xmag') fx.cap = c.extra[t - 2]; if (k.kind === 'optic') fx.zoom = (t - 1) * 2;
    const small = cls === 'pistol';
    out[`${base}_${t}`] = { id: `${base}_${t}`, base, cat: 'mod', slot: k.slot, kind: k.kind, fits: cls ? [cls] : k.fits, name: k.name(c, t), desc: k.desc, tier: t, w: small ? 1 : k.w, h: small && k.kind === 'emag' ? 1 : k.h, stack: 1, weight: Math.round(k.weight * (small ? 0.5 : cls === 'sniper' ? 1.4 : 1) * 100) / 100, price: money(k.price * c.k * PRICE[t]), ...(k.silent ? { silent: true } : {}), fx };
  }
  d.ITEMS = { ...d.ITEMS, ...out };
  d.CATS = Object.fromEntries(Object.entries(d.CATS).flatMap(([k, v]) => (k === 'weapon' ? [[k, v], ['mod', 'Обвесы']] : [[k, v]])));
  d.CLASSES = { ...d.CLASSES, muzzle: 'Надульники', grip: 'Рукоятки', magazine: 'Магазины', sight: 'Прицелы' };
  const made = (slot) => { const bases = [...new Set(Object.values(out).filter((o) => o.slot === slot).map((o) => o.base))]; return { 1: [], 2: bases, 3: bases, 4: bases, 5: bases }; };
  d.RECIPES = { ...d.RECIPES,
    muzzle: { inputs: [['weapon_comp', 1], ['oil', 2]], out: made('muzzle') }, grip: { inputs: [['weapon_comp', 1], ['armor_comp', 1]], out: made('grip') },
    magazine: { inputs: [['weapon_comp', 1], ['oil', 1]], out: made('mag') }, sight: { inputs: [['weapon_comp', 2], ['oil', 1]], out: made('sight') },
  };
  const raya = d.TRADERS.raya, at = raya.stock.findIndex(([id]) => id === 'knife_1');
  d.TRADERS = { ...d.TRADERS, raya: { ...raya, buys: raya.buys.flatMap((c) => (c === 'weapon' ? ['weapon', 'mod'] : [c])), stock: [...raya.stock.slice(0, at), ...Object.keys(out).filter((id) => out[id].tier === 2).map((id) => [id, 1]), ...raya.stock.slice(at)] } };
  // Шанс, что в ящике или на теле лежит обвес. Второй попадается вдвое реже
  d.MOD_LOOT = { weapon: 0.55, drop: 0.9, gear: 0.22, safe: 0.35, chest: 0.12, locker: 0.12, toolbox: 0.14, ammo: 0.16, body1: 0.05, body2: 0.1, body3: 0.16, body4: 0.22, body5: 0.28, boss: 0.9, double: 0.6 };
  return d;
}
