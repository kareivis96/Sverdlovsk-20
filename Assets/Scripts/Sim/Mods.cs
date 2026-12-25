// Обвесы: какие куда ставятся и что меняют. Данные лежат в data.json, их готовит Tools/mods-data.mjs.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    public static class Mods
    {
        public static readonly string[] SLOTS = { "muzzle", "grip", "mag", "sight" }, NAMES = { "Дуло", "Рукоятка", "Магазин", "Прицел" };
        public static int Slot(string s) => Array.IndexOf(SLOTS, s);
        /// <summary>Есть ли у этого оружия такое гнездо. На новичковое оружие не ставится ничего.</summary>
        public static bool Has(ItemDef gun, string slot) => gun.cat == "weapon" && gun.tier > 1 && Data.modSlots.Contains(slot + gun.cls);
        public static bool Any(ItemDef gun) => gun.cat == "weapon" && SLOTS.Any(s => Has(gun, s));
        /// <summary>Почему обвес не встанет на оружие. null, если встанет.</summary>
        public static string Why(ItemDef gun, ItemDef mod)
        {
            if (gun.cat != "weapon") return "Обвесы ставятся только на оружие"; if (mod.cat != "mod") return "Это не обвес"; if (gun.tier < 2) return "На новичковое оружие обвесы не ставятся";
            return Array.IndexOf(mod.fits, gun.cls) >= 0 ? null : !Has(gun, mod.slot) ? $"{NAMES[Slot(mod.slot)]}: у этого оружия такого крепления нет" : "Обвес от другого типа оружия";
        }
        /// <summary>Новый набор: в гнездо k встаёт id или ничего. Прежний массив остаётся как был, его могут держать копии вещи.</summary>
        public static string[] With(string[] was, int k, string id) { var o = was != null ? (string[])was.Clone() : new string[SLOTS.Length]; o[k] = id; return Array.TrueForAll(o, x => x == null) ? null : o; }
        /// <summary>Характеристики оружия вместе с обвесами.</summary>
        public static ItemDef Apply(ItemDef d, string[] mods)
        {
            var o = d.Copy(); if (mods == null) return o; double Mul(ItemDef m, string k) => m.fx.TryGetValue(k, out double v) ? 1 + v : 1;
            foreach (var id in mods)
            {
                if (id == null) continue; var m = Data.items[id]; o.spread *= Mul(m, "spread"); o.recoil *= Mul(m, "recoil"); o.ads *= Mul(m, "ads"); o.draw *= Mul(m, "draw"); o.reload *= Mul(m, "reload"); o.noise *= Mul(m, "noise"); o.aim *= Mul(m, "aim");
                if (m.fx.TryGetValue("cap", out double cap)) o.mag += (int)cap; if (m.fx.TryGetValue("zoom", out double z)) o.zoom = z; o.silent |= m.silent;
            }
            return o;
        }
        public static int Cap(ItemDef d, string[] mods) { int n = d.mag; if (mods != null) foreach (var id in mods) if (id != null && Data.items[id].fx.TryGetValue("cap", out double v)) n += (int)v; return n; }
        /// <summary>Набор из записи: незнакомое и то, что на это оружие не ставится, пропускается.</summary>
        internal static string[] Read(ItemDef gun, J j)
        {
            if (j?.arr == null) return null; string[] o = null;
            foreach (var e in j.arr) if (e.str != null && Data.items.TryGetValue(e.str, out var m) && Why(gun, m) == null) o = With(o, Slot(m.slot), m.id); return o;
        }
    }

    public sealed partial class Profile
    {
        /// <summary>Предмет в сетке или в слоте на игроке.</summary>
        public Item Held(Loc l, Cont loot = null) => l == null ? null : l.c == "equip" ? l.slot != null && equip.TryGetValue(l.slot, out var it) ? it : null : l.uid != null ? GridOf(l.c, loot)?.Find(l.uid) : null;

        /// <summary>Ставит обвес на оружие. Прежний обвес ложится на место нового, лишние патроны возвращаются в сумку.</summary>
        public Res Attach(Loc from, Loc to, Cont loot = null, bool inRaid = false)
        {
            if (from == null || to == null) return Res.Err("Предмета уже нет"); if (inRaid && (from.c == "stash" || to.c == "stash")) return Res.Err("Схрон остался в баре");
            Item m = from.c == "equip" ? null : Held(from, loot), w = Held(to, loot); if (m == null || w == null) return Res.Err("Предмета уже нет"); if (m.hid || w.hid) return Res.Err("Сначала осмотрите");
            string bad = Mods.Why(w.d, m.d); if (bad != null) return Res.Err(bad); int k = Mods.Slot(m.d.slot); if (w.mods?[k] == m.id) return Res.Err("Такой обвес уже стоит");
            return Refit(w, k, m, GridOf(from.c, loot), inRaid);
        }
        /// <summary>Снимает обвес. Он ложится рядом с оружием, а с оружия на игроке в рюкзак или карманы.</summary>
        public Res Detach(Loc at, string slot, Cont loot = null, bool inRaid = false)
        {
            if (at == null) return Res.Err("Предмета уже нет"); if (inRaid && at.c == "stash") return Res.Err("Схрон остался в баре"); var w = Held(at, loot); if (w == null) return Res.Err("Предмета уже нет"); if (w.hid) return Res.Err("Сначала осмотрите");
            int k = Mods.Slot(slot); if (k < 0 || w.mods?[k] == null) return Res.Err("Здесь ничего не стоит"); return Refit(w, k, null, at.c == "stash" ? stash : null, inRaid);
        }
        Res Refit(Item w, int k, Item put, Grid first, bool inRaid)
        {
            string old = w.mods?[k]; var next = Mods.With(w.mods, k, put?.id); int over = Math.Max(0, w.mag - Mods.Cap(w.d, next));
            var to = new List<Grid>(); if (first != null) to.Add(first); foreach (var g in Bags(Data.items[old ?? put.id])) if (!to.Contains(g)) to.Add(g); if (!inRaid && !to.Contains(stash)) to.Add(stash);
            // Сначала на копиях: если снятому или патронам нет места, ничего не меняется
            string Do(List<Grid> gs)
            {
                Item was = null; if (put != null) was = gs[0].Take(put.uid);
                if (old != null) { var b = new Item(old); if (was != null && gs[0].Fits(b, was.x, was.y, was.r)) gs[0].Place(b, was.x, was.y, was.r); else if (!gs.Any(g => g.Add(b))) return "Снятый обвес некуда положить"; }
                return over > 0 && Inv.Give(gs, w.magId, over) > 0 ? "Патроны из прежнего магазина не помещаются" : null;
            }
            string bad = Do(to.Select(g => g.Clone()).ToList()); if (bad != null) return Res.Err(bad); Do(to); w.mag -= over; if (w.mag == 0) w.magId = null; w.mods = next; return new Res { ok = true, id = put?.id ?? old };
        }
    }
}
