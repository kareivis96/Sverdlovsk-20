// Окно оружия: что на нём стоит, что можно поставить и как от этого меняются показатели.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;
using Grid = S20.Sim.Grid;

namespace S20.Client
{
    public sealed partial class Screens
    {
        string gunSlot = "muzzle";
        static string Socket(string slot) => slot == "mag" ? "magazine" : slot;
        /// <summary>Сетки, из которых можно взять обвес: свои сумки, схрон в баре, открытый ящик в рейде.</summary>
        IEnumerable<(string c, string where, Grid g)> Reach()
        {
            var p = P; yield return ("pockets", "в карманах", p.pockets); if (p.equip["pack"] is { } pk) yield return ("pack", "в рюкзаке", pk.grid); if (app.InBar) yield return ("stash", "в схроне", p.stash); else if (app.Me.open != null) yield return ("loot", "здесь: " + app.Me.open.name.ToLower(), app.Me.open.grid);
        }
        VisualElement Gun()
        {
            var at = arg as Loc; var w = P.Held(at, app.Me.open); if (w == null || w.hid || !Mods.Any(w.d)) { name = "inv"; arg = null; return Inv(); } var d = w.d; if (!Mods.Has(d, gunSlot)) gunSlot = Mods.SLOTS.First(s => Mods.Has(d, s));
            var big = Div("bigpic", Img(Icon(w), "pic")); big.style.borderBottomColor = Tier(d.tier); big.style.backgroundColor = Mix(d.tier, .1f); var tier = H(Data.tiers[d.tier].name, "h3 tr"); tier.style.color = Tier(d.tier); var left = Div("col gunside", Div("row bw", H(d.name, "h2"), tier), big);
            for (int k = 0; k < Mods.SLOTS.Length; k++)
            {
                string s = Mods.SLOTS[k], id = w.mods?[k]; if (!Mods.Has(d, s)) { left.Add(Div("sock off", Div("pic"), Div("who", T(Mods.NAMES[k], "cap"), T("такого крепления нет", "nm2")))); continue; } var m = id != null ? Data.items[id] : null;
                var e = Tap(Div("sock" + (s == gunSlot ? " on" : ""), m != null ? Ico(id, "pic") : Div("pic"), Div("who", T(Mods.NAMES[k], "cap"), H(m?.name ?? "пусто", "nm2"))), () => { gunSlot = s; Draw(); }); e.style.borderLeftColor = m != null ? Tier(m.tier) : Color.clear; if (m != null) { e.Add(Btn("Снять", () => app.Do(new Cmd { t = "unmod", from = at, slot = s }), "sm")); grids.Tip(e, id); } left.Add(e);
            }
            // Подходящие обвесы под рукой, одинаковые одной строкой
            int q = Mods.Slot(gunSlot); var list = new List<VisualElement>(); var near = Reach().SelectMany(r => r.g.items.Where(o => !o.hid && o.d.cat == "mod" && o.d.slot == gunSlot && Mods.Why(d, o.d) == null).Select(o => (o, r.c, r.where))).GroupBy(o => o.o.id).OrderBy(g => g.First().o.d.kind).ThenByDescending(g => g.First().o.d.tier);
            foreach (var g in near)
            {
                var (o, c, where) = g.First(); int n = g.Count(); bool on = w.mods?[q] == o.id; var e = Div("fit", Ico(o.id, "pic"), Div("who", H(o.d.name, "nm2"), Div("fx", Effects(o.d).Select(f => T(f.k + " " + f.v, f.good ? "good" : "worse"))), T((n > 1 ? n + " шт., " : "") + where, "cap")), Btn(on ? "Стоит" : w.mods?[q] != null ? "Заменить" : "Поставить", () => app.Do(new Cmd { t = "mod", from = new Loc { c = c, uid = o.uid }, to = at }), "red sm", !on)); e.style.borderLeftColor = Tier(o.d.tier); list.Add(grids.Tip(e, o.id));
            }
            if (list.Count == 0) list.Add(T(app.InBar ? "Подходящих в рюкзаке и схроне нет. Опытные продаёт Рая, лучшие собирают на верстаке или находят в рейде." : "Подходящих при себе нет. Попадаются в оружейных ящиках и на телах.", "note wide"));
            var mid = Div("col fits", H(Data.classes[Socket(gunSlot)] + " под рукой", "h3"), Scroll("fits", 640, list.ToArray()));
            var now = Stats(w.gun); var was = Stats(d); var stats = Div("sum");
            foreach (var (k, v, n, s) in now) { int i = was.FindIndex(o => o.k == k); double df = i < 0 ? 0 : (n - was[i].n) * s; var r = Row(k, v, df > 1e-9 ? "ok" : df < -1e-9 ? "bad" : null); if (i >= 0 && Math.Abs(df) > 1e-9) r.Insert(1, T(was[i].v, "was")); stats.Add(r); }
            return Frame("Обвесы", Div("cols", left, mid, Div("col last gunstat", H("Показатели", "h3"), stats, T("Серым показано, сколько было бы без обвесов.", "note"))), Btn("К вещам", () => Open("inv"), "sm"), T("Обвес можно и перетащить на оружие прямо в окне вещей"));
        }
    }
}
