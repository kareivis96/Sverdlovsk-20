// Страница выгрузки: снимает готовые модели, поверхности, иконки и знаки с браузерной версии и отправляет их серверу.
import THREE from '/src/client/three.js';
import { propKey, propGeometry, contGeometry, packGeometry, specialProp, hasProp } from '/src/client/models/props3d.js';
import { Kit } from '/src/client/models/props/kit.js';
import { outfit, bareOutfit } from '/src/client/models/outfits.js';
import { Humanoid, Quadruped } from '/src/client/models/actor.js';
import { itemModel } from '/src/client/models/items.js';
import { binocular } from '/unity-models.mjs';
import { weaponModel } from '/src/client/models/weapons.js';
import { surface, groundDetail, sprite } from '/src/client/gfx/textures.js';
import { Icons } from '/src/client/gfx/icons.js';
import { GLYPH } from '/src/client/ui/dom.js';
import { ITEMS, WEAPON_BASES } from '/src/shared/data/items.js';
import { ENEMIES } from '/src/shared/data/world.js';
import { CONTAINERS } from '/src/shared/data/loot.js';
import { generateRaid, generateBar } from '/src/sim/mapgen.js';

const FOLK = ['luba', 'raya', 'zavhoz', 'patron1', 'patron2', 'patron3'];

const log = (t) => { document.querySelector('#log').textContent += t + '\n'; (globalThis.exportLog ||= []).push(t); };
const save = async (name, body) => { const r = await fetch('/save?name=' + encodeURIComponent(name), { method: 'POST', body }); if (!r.ok) throw new Error('Не сохранилось: ' + name); };
const srgb = (v) => { v = Math.min(1, Math.max(0, v)); return Math.round((v <= 0.0031308 ? v * 12.92 : 1.055 * v ** (1 / 2.4) - 0.055) * 255); };
const pause = () => new Promise((r) => setTimeout(r, 0));

/** Сборник сеток. Вершина 28 байт: позиция float3, нормаль snorm8x4, цвет sRGB unorm8x4, свойства unorm8x4 (шероховатость, металл, свечение/2, качание), запас. */
class Pack {
  constructor() { this.meshes = {}; this.meta = {}; this.parts = []; this.size = 0; this.verts = 0; }
  push(buf) { const at = this.size; this.parts.push(buf); this.size += buf.byteLength; const pad = (4 - (this.size % 4)) % 4; if (pad) { this.parts.push(new Uint8Array(pad).buffer); this.size += pad; } return at; }
  add(key, g) {
    if (this.meshes[key]) return; const P = g.attributes.position, N = g.attributes.normal, C = g.attributes.color, A = g.attributes.aPbr, n = P.count, S = 24, buf = new ArrayBuffer(n * S), f = new Float32Array(buf), b = new Uint8Array(buf), i8 = new Int8Array(buf), w = new Uint32Array(buf), seen = new Map(), idx = new Uint32Array(n); let k = 0;
    // Ось Z отражается: у three.js правая система координат, у Unity левая
    for (let i = 0; i < n; i++) {
      const o = k * 6, q = k * S; f[o] = P.getX(i); f[o + 1] = P.getY(i); f[o + 2] = -P.getZ(i); const l = Math.hypot(N.getX(i), N.getY(i), N.getZ(i)) || 1; i8[q + 12] = Math.round((N.getX(i) / l) * 127); i8[q + 13] = Math.round((N.getY(i) / l) * 127); i8[q + 14] = Math.round((-N.getZ(i) / l) * 127); i8[q + 15] = 0;
      b[q + 16] = srgb(C.getX(i)); b[q + 17] = srgb(C.getY(i)); b[q + 18] = srgb(C.getZ(i)); b[q + 19] = 255; const e = A.getZ(i); b[q + 20] = Math.round(A.getX(i) * 255); b[q + 21] = Math.round(A.getY(i) * 255); b[q + 22] = Math.round((Math.max(0, e) / 2) * 255); b[q + 23] = Math.round(Math.max(0, -e) * 255);
      const id = w[o] + '_' + w[o + 1] + '_' + w[o + 2] + '_' + w[o + 3] + '_' + w[o + 4] + '_' + w[o + 5]; const s = seen.get(id); if (s === undefined) { seen.set(id, k); idx[i] = k++; } else idx[i] = s;
    }
    const tri = k < 65536 ? new Uint16Array(n) : new Uint32Array(n); for (let i = 0; i < n; i += 3) { tri[i] = idx[i]; tri[i + 1] = idx[i + 2]; tri[i + 2] = idx[i + 1]; }
    this.meshes[key] = [this.push(buf.slice(0, k * S)), k, this.push(tri.buffer), n, k < 65536 ? 2 : 4]; this.verts += k;
  }
  async save(name) {
    const head = new TextEncoder().encode(JSON.stringify({ meshes: this.meshes, meta: this.meta })), pad = (4 - (head.length % 4)) % 4, H = new Uint32Array([0x4d303253, head.length + pad]); await save(name + '.bytes', new Blob([H.buffer, head, new Uint8Array(pad).fill(32), ...this.parts])); log(`${name}: сеток ${Object.keys(this.meshes).length}, вершин ${this.verts}, ${(this.size / 1048576).toFixed(1)} МБ`);
  }
}
const png = (cv) => new Promise((r) => cv.toBlob(r, 'image/png'));
const canvas = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; return c; };

/** Сливает группу моделей в одну сетку с учётом их места и поворота. */
function merged(root) {
  const list = []; let n = 0; root.updateMatrixWorld(true);
  root.traverse((m) => { if (!m.isMesh || !m.geometry.attributes.aPbr) return; for (let o = m; o; o = o.parent) if (!o.visible) return; let g = m.geometry.clone(); if (g.index) g = g.toNonIndexed(); g.applyMatrix4(m.matrixWorld); list.push(g); n += g.attributes.position.count; });
  const out = new THREE.BufferGeometry(); for (const [k, size] of [['position', 3], ['normal', 3], ['color', 3], ['aPbr', 3]]) { const a = new Float32Array(n * size); let at = 0; for (const g of list) { const s = g.attributes[k]; for (let i = 0; i < s.count; i++) for (let j = 0; j < size; j++) a[at++] = s.getComponent(i, j); } out.setAttribute(k, new THREE.BufferAttribute(a, size)); }
  return out;
}
async function props() {
  const B = new Pack(), special = {}, texts = []; let raids = 0;
  const one = (p) => {
    if (p.t === 'gunwall' || p.t === 'shelfgear' || p.t === 'mannequin') { const m = new THREE.MeshBasicMaterial(); B.add(p.t === 'mannequin' ? `mannequin|${p.outfit}|${p.tier}` : `${p.t}|${p.v ?? 0}`, merged(specialProp(p, { prop: m, tex: () => m }))); return; }
    if (p.t === 'sign' || p.t === 'stele' || p.t === 'poster') { const k = `${p.t}|${p.t === 'poster' ? p.v ?? 0 : p.text}`; if (special[k]) return; const mark = new THREE.MeshBasicMaterial(), panels = []; const g = specialProp(p, { prop: mark, tex: ({ map }) => { let i = texts.indexOf(map.image); if (i < 0) i = texts.push(map.image) - 1; const m = new THREE.MeshBasicMaterial(); m.userData.i = i; return m; } }); g.updateMatrixWorld(true); g.traverse((m) => { if (!m.isMesh) return; if (m.material === mark) B.add(k, m.geometry); else panels.push([m.geometry.parameters.width, m.geometry.parameters.height, m.position.x, m.position.y, -m.position.z, m.rotation.y, m.material.userData.i]); }); special[k] = panels; return; }
    if (hasProp(p.t)) B.add(propKey(p), propGeometry(p));
  };
  for (let s = 1; s <= 40; s++) { for (const p of generateRaid(s * 7919).props) one(p); raids++; if (s % 5 === 0) await pause(); }
  for (const p of generateBar().props) one(p);
  for (let v = 0; v <= 8; v++) one({ t: '_lit', v }); for (const w of [1.1, 1.2, 1.3]) for (const broken of [true, false]) one({ t: 'windowframe', w, th: 0.26, broken }); for (const mat of ['log', 'logblue', 'loggreen', 'plank']) one({ t: 'doorleaf', w: 1.5, mat });
  { const S = new Kit(); S.bar('dark', [0, 0.12, 0], [0, 0.6, 0], 0.012, '#1f2224', 4); S.add('paint', new THREE.ConeGeometry(0.24, 0.14, 14, 1, true), '#4f6f5e', 0, 0.1, 0); S.ball('lampon', 0.06, '#ffe8b8', 0, 0.02, 0, 1, 1.2, 1, 8); B.add('_bulb|0', S.geometry()); }
  for (const t of [...Object.keys(CONTAINERS), 'ground']) for (const o of [0, 1]) B.add(`cont|${t}|${o}`, contGeometry(t, o)); for (let t = 1; t < 6; t++) B.add(`packdrop|${t}`, packGeometry(t));
  B.meta = { signs: special }; await B.save('Models/props'); for (let i = 0; i < texts.length; i++) await save(`Signs/sign${i}.png`, await png(texts[i]));
}
async function actors() {
  const B = new Pack(), put = (k, G) => { for (const n in G) if (Array.isArray(G[n])) G[n].forEach((g, i) => B.add(`${k}|${n}${i}`, g)); else B.add(`${k}|${n}`, G[n]); };
  put('bare|1|0', bareOutfit()); for (let t = 1; t < 6; t++) { put(`combat|${t}|0`, outfit('combat', t, 0)); put(`science|${t}|0`, outfit('science', t, 0)); }
  for (const k in ENEMIES) { const e = ENEMIES[k]; if (!e.outfit || e.outfit === 'double') continue; for (let v = 0; v < 3; v++) put(`${e.outfit}|${e.tier}|${v}`, outfit(e.outfit, e.tier, v)); await pause(); }
  for (let t = 1; t < 6; t++) B.add(`pack|${t}`, packGeometry(t));
  for (const k of FOLK) put(`${k}|1|0`, outfit(k, 1, 0));
  for (const k of ['dog', 'hog']) { const q = new Quadruped(k); B.add(`quad|${k}|body`, q.body.geometry); B.add(`quad|${k}|head`, q.head.geometry); B.add(`quad|${k}|jaw`, q.jaw.geometry); B.add(`quad|${k}|tail`, q.tail.geometry); B.add(`quad|${k}|leg`, q.legs[0][0].geometry); B.add(`quad|${k}|shin`, q.legs[0][1].geometry); }
  for (const id in ITEMS) if (ITEMS[id].cat === 'artifact' || ITEMS[id].cat === 'quest') B.add(`item|${id}`, itemModel(ITEMS[id]).geometry());
  const guns = {}; for (const id in ITEMS) { const d = ITEMS[id]; if (d.cat !== 'weapon' && d.cat !== 'knife') continue; const m = weaponModel(d.base, d.tier); B.add(`gun|${d.base}|${d.tier}`, m.geometry()); guns[`${d.base}|${d.tier}`] = { grip: m.meta.grip, fore: m.meta.fore || null, mag: m.meta.mag || null, muzzle: m.meta.muzzle || null, laser: m.meta.laser || null, pistol: !!m.meta.pistol, knife: !!m.meta.knife }; }
  { const m = binocular(); B.add('gun|binoc|1', m.geometry()); guns['binoc|1'] = { grip: m.meta.grip, fore: m.meta.fore, mag: null, muzzle: null, laser: null, pistol: false, knife: false, optic: true }; }
  B.meta = { guns }; await B.save('Models/actors');
}
async function textures() {
  const metres = {}, put = async (t, name) => { const { data, width: W, height: H } = t.image, c = canvas(W, H), g = c.getContext('2d'), im = g.createImageData(W, H); for (let y = 0; y < H; y++) im.data.set(data.subarray(y * W * 4, (y + 1) * W * 4), (H - 1 - y) * W * 4); g.putImageData(im, 0, 0); await save(name, await png(c)); };
  for (const n of ['brick', 'silicate', 'plank', 'log', 'metal', 'arch', 'concrete', 'lab', 'plaster', 'slate', 'rust', 'shingle', 'tar', 'tin', 'planks', 'shop', 'tilefloor', 'labfloor', 'concfloor', 'barfloor']) { const s = surface(n); metres[n] = s.metres; await put(s.map, `Surfaces/${n}.png`); await put(s.normalMap, `Surfaces/${n}_n.png`); await pause(); }
  await save('Surfaces/metres.json', JSON.stringify(metres)); await save('Surfaces/detail.bytes', groundDetail().image.data); for (const k of ['glow', 'smoke', 'blob', 'flash', 'ring']) await save(`Sprites/${k}.png`, await png(sprite(k).image));
  for (const k in GLYPH) { const c = canvas(64, 64), g = c.getContext('2d'); g.scale(64 / 24, 64 / 24); g.fillStyle = '#fff'; g.fill(new Path2D(GLYPH[k]), 'evenodd'); await save(`Glyphs/${k}.png`, await png(c)); }
  log('Поверхности, спрайты и знаки сохранены');
}
async function icons() {
  const I = new Icons(); let n = 0; for (const id in ITEMS) { const d = ITEMS[id], u = I.shoot(I.model(d), d.w, d.h, d.cat === 'armor' ? 0.97 : 0.88, 96); await save(`Icons/${id}.png`, await (await fetch(u)).blob()); n++; }
  const shot = async (g, name, ...a) => save(name, await (await fetch(I.shoot(g, ...a))).blob());
  { const g = new THREE.Group(); g.add(new THREE.Mesh(binocular().geometry(), I.mat)); g.rotation.set(0.62, -0.62, 0); await shot(g, 'Icons/binoc_1.png', 2, 1, 0.9, 96); n++; }
  for (const k of FOLK) { const f = new Humanoid({ kind: k, mat: I.mat }); f.update(0.016, { x: 0, y: 0, yaw: 0, speed: 0 }); const w = new THREE.Group(); f.root.rotation.y = 0; w.add(f.root); w.rotation.set(0.05, -1.05, 0); await shot(w, `Portraits/${k}.png`, 2, 2, 1, 160, [1.75, 0.44]); }
  log(`Иконок ${n}, портретов ${FOLK.length}`);
}
try { await props(); await actors(); await textures(); await icons(); log('Готово'); } catch (e) { log('Ошибка: ' + (e.stack || e)); }
