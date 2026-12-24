// Переносит таблицы и контрольные числа из браузерной версии.
// Запуск: node Tools/export-data.mjs <папка браузерной версии>
import { writeFileSync, mkdirSync } from 'node:fs';
import { pathToFileURL, fileURLToPath } from 'node:url';
import { join, dirname } from 'node:path';

const src = process.argv[2], root = dirname(dirname(fileURLToPath(import.meta.url)));
if (!src) { console.error('Укажите папку браузерной версии'); process.exit(1); }
const load = (p) => import(pathToFileURL(join(src, 'src', p)).href);
const { extend } = await import('./unity-data.mjs');
const I = await load('shared/data/items.js'), W = await load('shared/data/world.js'), L = await load('shared/data/loot.js'), P = await load('shared/props.js');

const data = {
  TIERS: I.TIERS, CLASSES: I.CLASSES, CALIBERS: I.CALIBERS, CATS: I.CATS, ITEMS: I.ITEMS, WEAPON_TIERS: Object.fromEntries(Object.entries(I.WEAPON_BASES).map(([k, b]) => [k, Object.keys(b.names).map(Number)])),
  RECIPES: I.RECIPES, CRAFT_ENERGY: I.CRAFT_ENERGY, ENERGY_MAX: I.ENERGY_MAX, ENERGY_REGEN_S: I.ENERGY_REGEN_S, BENCH_UPGRADES: I.BENCH_UPGRADES,
  ENEMIES: W.ENEMIES, AREAS: W.AREAS, GARRISONS: W.GARRISONS, TRADERS: W.TRADERS, QUESTS: W.QUESTS, NOTES: W.NOTES, TIPS: W.TIPS, PATRONS: W.PATRONS,
  CONTAINERS: L.CONTAINERS, BODY_LOOT: L.BODY_LOOT, NOTE_CHANCE: L.NOTE_CHANCE, PROPS: P.PROPS, CONT_SIZE: P.CONT_SIZE,
};
mkdirSync(join(root, 'Assets/Resources'), { recursive: true });
writeFileSync(join(root, 'Assets/Resources/data.json'), JSON.stringify(extend(data)));

// Контрольные числа: карта, добыча, враги и движение для сверки с версией на C#
const { generateRaid } = await load('sim/mapgen.js'), { RaidRoom } = await load('sim/raid.js'), { createProfile } = await load('sim/profile.js'), U = await load('shared/util.js');
const sum = (list, f) => list.reduce((s, o, i) => s + f(o) * ((i % 97) + 1), 0);
const maps = [1, 2, 77, 101, 202, 303, 1717, 4242, 909, 123456, 987654321, 2147483000].map((seed) => {
  const m = generateRaid(seed), room = new RaidRoom(seed), pl = room.addPlayer('a', createProfile(0));
  const xy = (l) => [l.length, sum(l, (o) => o.x), sum(l, (o) => o.y)];
  const nums = [...xy(m.props), sum(m.props, (o) => o.rot), sum(m.props, (o) => o.s), sum(m.props, (o) => o.v || 0), ...xy(m.walls), sum(m.walls, (o) => o.len + o.y0 + o.h), ...xy(m.conts), sum(m.conts, (o) => o.rot + o.tier), ...xy(m.spawns), sum(m.spawns, (o) => o.roam), ...xy(m.lights), sum(m.lights, (o) => o.flick + o.i), ...xy(m.anoms), ...xy(m.arts), sum(m.arts, (o) => o.tier), ...xy(m.exits), m.start.x, m.start.y, m.hub.x, m.hub.y, m.space.nav.reduce((s, v) => s + v, 0), m.space.cols.length, room.probeT, room.hootT];
  const loot = room.conts.slice(0, 40).map((c) => c.type + ':' + c.grid.items.map((i) => i.id + '*' + i.n).join(',')).join('|'), foes = room.npcs.map((n) => n.type + (n.gunId || '')).join('|');
  // Путь игрока: шаг, спринт, кувырок, стрейф. Без врагов, чтобы проверить движение отдельно от поведения
  room.npcs = []; room.anoms = []; const path = [], act = (t) => { const i = pl.in; i.yaw = Math.atan2(240 - pl.y, 240 - pl.x) + Math.sin(t / 40) * 0.6; i.mx = t > 200 && t < 280 ? 1 : 0; i.my = 1; i.sprint = t > 60 && t < 190; if (t === 120 || t === 300) room.action(pl, { a: 'roll' }); };
  for (let t = 0; t < 420; t++) { act(t); room.step(1 / 60); if (t % 20 === 19) path.push(pl.x, pl.y, pl.stam, pl.face); }
  return { seed, weather: m.weather, infected: m.infected, areas: m.areas.map((a) => a.key + a.garrison).join('|'), rules: m.exits.map((e) => e.area + ':' + e.rule).join('|'), kinds: m.props.slice(0, 400).map((p) => p.t).join(','), nums, loot, foes, path };
});
const rng = new U.Rng(12345), noise = U.makeNoise(777);
const fixture = { rng: Array.from({ length: 20 }, () => rng.f()), noise: Array.from({ length: 20 }, (_, i) => noise(i * 1.37 - 9, i * 0.71 - 4)), maps };
mkdirSync(join(root, 'Assets/Tests/Editor'), { recursive: true });
writeFileSync(join(root, 'Assets/Tests/Editor/js-fixture.json'), JSON.stringify(fixture));
console.log('Предметов', Object.keys(I.ITEMS).length, 'карт', maps.length);
