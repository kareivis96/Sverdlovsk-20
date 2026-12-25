// Сетки предметов: отрисовка, перетаскивание, поворот, быстрый перенос, меню, карточки. Ими пользуются инвентарь, схрон и торговля.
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
    /// <summary>Как показать сетку: какие вещи приглушить, отметить, подписать.</summary>
    public sealed class GridLook { public Func<Item, bool> dim, mark; public Func<Item, string> badge; }
    /// <summary>Режим торговли: щелчок по вещи не переносит её, а добавляет в сделку.</summary>
    public sealed class DealMode { public Action<Item, int> buy; public Action<Grids.Ref> pick; public Func<Item, string, string> price; }

    /// <summary>Сетки предметов: отрисовка, перетаскивание, поворот на R, быстрый перенос, меню по правой кнопке.</summary>
    public sealed class Grids
    {
        public const int C = 50; public static readonly Dictionary<string, string> SLOT = new Dictionary<string, string> { ["armor"] = "Костюм", ["w1"] = "Оружие 1", ["w2"] = "Оружие 2", ["knife"] = "Нож", ["pack"] = "Рюкзак" };
        public sealed class Ref { public Item it; public Loc from; public VisualElement e; public ItemDef d => it.d; }
        sealed class Drop { public string kind, c, slot; public int i; public Grid g; public VisualElement e, clip; }
        /// <summary>Строка списка, над которой всплывает карточка предмета.</summary>
        sealed class TipRef { public string id; public Item it; }
        public DealMode mode; public bool Dragging => drag != null;
        readonly Game app; readonly VisualElement root; readonly List<Drop> drops = new List<Drop>(); VisualElement spent; Ref press, drag; Vector2 at, pressAt; int rot; VisualElement ghost, foot, menu, card; Loc to, toGun; int toQuick = -1; bool toGround, toDeal, pressShift; VisualElement tag; object hover; public bool Busy => drag != null || menu != null;

        public Grids(Game app, VisualElement root) { this.app = app; this.root = root; root.RegisterCallback<PointerDownEvent>(Down); root.RegisterCallback<PointerMoveEvent>(Move); root.RegisterCallback<PointerUpEvent>(Up); }
        static string[] SlotsFor(ItemDef d) => d.cat == "weapon" || d.slot == "weapon" ? new[] { "w1", "w2" } : Profile.SLOTS.Contains(d.slot) ? new[] { d.slot } : new string[0];
        /// <summary>Линии сетки. Каждая полоса занимает ровно клетку и рисует свою линию рамкой, поэтому линии и предметы округляются до пикселей одинаково при любом масштабе.</summary>
        static void Lines(VisualElement e, int w, int h)
        {
            for (int x = 1; x < w; x++) { var l = Div("vl"); l.style.left = x * C; l.style.width = C; e.Add(l); } for (int y = 1; y < h; y++) { var l = Div("hl"); l.style.top = y * C; l.style.height = C; e.Add(l); }
        }
        public void Reset() { drops.Clear(); hover = null; spent = null; Hide(); }
        /// <summary>Каждый кадр: полоса на вещи, которую игрок сейчас применяет.</summary>
        public void Tick() { var u = app.Me.use; if (spent != null) spent.Pct(u != null ? u.t / u.total : 1); }
        void Hide() { card?.RemoveFromHierarchy(); card = null; } public void CloseMenu() { menu?.RemoveFromHierarchy(); menu = null; }

        VisualElement Pic(Item it, int r) { var p = Img(Icon(it), "pic"); p.style.width = it.BW * C - 4; p.style.height = it.BH * C - 6; if (r != 0) p.style.rotate = new Rotate(new Angle(90)); return p; }
        VisualElement Item(Item it, string c, string slot = null)
        {
            var d = it.d; var e = new VisualElement().Cls("it"); if (slot != null) { e.AddToClassList("in-slot"); var p = Img(Icon(it), "pic"); p.style.width = p.style.height = Length.Percent(100); e.Add(p); } else { e.Put(it.x * C, it.y * C); e.style.width = it.W * C + 1; e.style.height = it.H * C + 1; if (it.hid) { e.AddToClassList("hid"); e.Add(H("?")); return e; } var t = Tier(d.tier); e.style.borderBottomColor = t; e.style.backgroundColor = Color.Lerp(V3.Hex("#3b4c44"), t, .15f); e.Add(Pic(it, it.r)); }
            if (d.cat == "weapon") e.Add(H($"{it.mag}/{it.gun.mag}", "n sh" + (it.mag > 0 ? "" : " low"))); else if (it.n > 1) e.Add(H(it.n + "", "n sh")); else if (d.cat == "pack" && slot == null && (it.fold || it.grid.items.Count > 0)) e.Add(H(it.fold ? "свёрнут" : "с вещами", "n sh"));
            if (app.Me.use?.it == it) { spent = Div(null); e.Add(Div("spent", spent)); Tick(); }
            e.userData = new Ref { it = it, e = e, from = slot != null ? new Loc { c = "equip", slot = slot } : new Loc { c = c, uid = it.uid } }; return e;
        }
        public VisualElement Tip(VisualElement e, string id) { e.pickingMode = PickingMode.Position; e.userData = new TipRef { id = id }; return e; }
        /// <summary>Сетка только для просмотра: вещи нельзя взять, но карточка всплывает.</summary>
        public VisualElement Still(Grid g) { var e = Div("grid"); e.style.width = g.w * C + 1; e.style.height = g.h * C + 1; Lines(e, g.w, g.h); foreach (var it in g.items) e.Add(Still(it)); return e; }
        public VisualElement Still(Item it, bool slot = false) { var e = Item(it, null, slot ? "" : null); e.userData = new TipRef { it = it }; return e; }
        public VisualElement Deal(VisualElement e) { drops.Add(new Drop { kind = "deal", e = e }); return e; }
        public VisualElement Grid(string c, Grid g, GridLook look = null) { var e = Div("grid"); e.style.width = g.w * C + 1; e.style.height = g.h * C + 1; Lines(e, g.w, g.h); foreach (var it in g.items) { var q = Item(it, c); e.Add(q); if (look == null) continue; if (look.dim?.Invoke(it) == true) q.AddToClassList("dim"); if (look.mark?.Invoke(it) == true) q.Add(Div("mk")); var b = look.badge?.Invoke(it); if (b != null) q.Add(H(b, "bd")); } drops.Add(new Drop { kind = c == "shop" ? "shop" : "grid", c = c, g = g, e = e }); return e; }
        public VisualElement Slot(string s, float w, float h) { var it = app.Me.p.equip[s]; var e = Div("eq" + (app.Me.active == s ? " act" : ""), T(SLOT[s], "cap"), it != null ? Item(it, "equip", s) : null, it != null ? H(it.d.name, "nm") : null); e.style.width = w; e.style.height = h; if (it != null) e.style.borderBottomColor = Tier(it.d.tier); if (it != null && Mods.Any(it.d)) { var b = Div("gmod", T("обвесы")); b.pickingMode = PickingMode.Position; b.AddToClassList("tap"); b.RegisterCallback<PointerUpEvent>(ev => { if (ev.button != 0 || drag != null) return; ev.StopPropagation(); app.screens.Open("gun", new Loc { c = "equip", slot = s }); }); e.Add(b); } drops.Add(new Drop { kind = "slot", slot = s, e = e }); return e; }
        public VisualElement Quick(int i, string id, bool on, int n) { var e = Div("q" + (on ? "" : " off"), id != null && on ? Img(Icon(id), "img") : null, Key(In.Name(Bind.Quick1 + i)), id != null && on ? H(n + "", "n sh") : null); if (id != null && on) e.style.borderBottomColor = Tier(Data.items[id].tier); if (on) drops.Add(new Drop { kind = "quick", i = i, e = e }); return e; }
        public void Ground(VisualElement e) => drops.Add(new Drop { kind = "ground", e = e });

        static object FindAny(IEventHandler t) { for (var e = t as VisualElement; e != null; e = e.parent) if (e.userData is Ref || e.userData is TipRef) return e.userData; return null; }
        static Ref Find(IEventHandler t) => FindAny(t) as Ref;
        /// <summary>Место под курсором. То, что уехало за край прокрутки, не считается.</summary>
        Drop Over(Vector2 p) => drops.Find(d => { if (d.e.panel == null || !d.e.worldBound.Contains(p)) return false; if (d.clip == null) { d.clip = d.e; for (var q = d.e.parent; q != null; q = q.parent) if (q is ScrollView s) { d.clip = s.contentViewport; break; } } return d.clip.worldBound.Contains(p); });
        void Down(PointerDownEvent ev)
        {
            var r = Find(ev.target as IEventHandler); if (menu != null) { bool inside = menu.worldBound.Contains(ev.position); if (inside) return; CloseMenu(); } Hide(); hover = null;
            // Правая кнопка сначала бросает то, что игрок ест или чем лечится
            if (ev.button == 1 && mode == null && app.Me.use != null) { app.Act("cancel"); app.screens.Draw(); return; }
            if (ev.button == 1) { if (r != null && r.from.c == "shop") mode?.buy(r.it, -1); else if (r != null) Context(r, ev.position); else { var q = Over(ev.position); if (q?.kind == "quick") app.Do(new Cmd { t = "bind", i = q.i }); } return; } if (ev.button != 0 || r == null || r.it.hid) return;
            if (mode != null) { press = r; pressAt = at = ev.position; pressShift = ev.shiftKey; return; }
            if (ev.clickCount == 2) { press = null; Main(r); return; } if (ev.ctrlKey || ev.shiftKey) { Fast(r); return; } press = r; pressAt = at = ev.position;
        }
        void Move(PointerMoveEvent ev)
        {
            at = ev.position; if (press != null && (at - pressAt).magnitude > 6) { drag = press; press = null; rot = drag.it.r; drag.e.AddToClassList("lift"); Hide(); ghost = Div("ghost"); foot = Div("foot"); tag = Div("tag", T("Бросить на землю")); root.Add(ghost); root.Add(tag); } if (drag != null) { Hint(); return; }
            var any = menu == null ? FindAny(ev.target as IEventHandler) : null; var r = any as Ref; var tr = any as TipRef; object h = (object)r?.it ?? (object)tr?.it ?? tr?.id; if (!Equals(h, hover)) { Hide(); hover = h; if (h != null && r?.it.hid != true) { var it = h as Item ?? new Item((string)h); var sl = SlotsFor(it.d); card = Card(it, r != null && r.from.c == "equip" || sl.Length == 0 ? null : app.Me.p.equip[sl[0]], null, r != null ? mode?.price(it, r.from.c) : null); card.pickingMode = PickingMode.Ignore; card.style.visibility = Visibility.Hidden; root.Add(card); var c = card; card.RegisterCallback<GeometryChangedEvent>(_ => { if (c == card) { Place(c, at, 20, 14); c.style.visibility = Visibility.Visible; } }); } }
            if (card != null) Place(card, at, 20, 14);
        }
        void Place(VisualElement e, Vector2 p, float dx, float dy) { float W = root.resolvedStyle.width, Hh = root.resolvedStyle.height, w = e.resolvedStyle.width, h = e.resolvedStyle.height; if (float.IsNaN(w)) return; p = root.WorldToLocal(p); e.Put(p.x + dx + w > W ? Mathf.Max(4, p.x - w - 14) : p.x + dx, Mathf.Clamp(p.y + dy, 4, Mathf.Max(4, Hh - h - 6))); }
        /// <summary>Рисует призрак под курсором и рамку на месте, куда предмет ляжет.</summary>
        void Hint()
        {
            var d = drag.d; int iw = rot != 0 ? drag.it.BH : drag.it.BW, ih = rot != 0 ? drag.it.BW : drag.it.BH; float w = iw * C, h = ih * C; var l = root.WorldToLocal(at); ghost.Clear(); ghost.Add(Pic(drag.it, rot)); ghost.style.width = w; ghost.style.height = h; ghost.Put(l.x - w / 2, l.y - h / 2); foreach (var q in drops) { q.e.RemoveFromClassList("ok"); q.e.RemoveFromClassList("no"); } foot.RemoveFromHierarchy(); to = toGun = null; toQuick = -1; toDeal = false; var o = Over(at);
            // За краем окна вещь падает на землю. В баре земли нет, там она вернётся на место
            toGround = mode == null && !app.InBar && (o == null ? root.Q(className: "win")?.worldBound.Contains(at) == false : o.kind == "ground"); tag.Show(toGround); if (toGround) tag.Put(l.x, l.y + h / 2 + 8); if (o == null) return; bool shop = drag.from.c == "shop";
            if (o.kind == "deal" || shop) { if (o.kind != "shop") { toDeal = o.kind == "deal" || o.kind == "grid"; if (o.kind == "deal") o.e.AddToClassList("ok"); } return; } if (o.kind == "shop") return;
            if (d.cat == "mod" && OnGun(o)) return; if (o.kind == "grid")
            {
                var b = o.e.worldBound; int x = Mathf.Clamp(Mathf.RoundToInt((at.x - w / 2 - b.x) / C), 0, Mathf.Max(0, o.g.w - iw)), y = Mathf.Clamp(Mathf.RoundToInt((at.y - h / 2 - b.y) / C), 0, Mathf.Max(0, o.g.h - ih)), cx = (int)((at.x - b.x) / C), cy = (int)((at.y - b.y) / C); var s = o.g.At(cx, cy); bool st = s != null && s != drag.it && s.id == drag.it.id && d.stack > 1 && !s.hid, ok = st || o.g.Fits(drag.it, x, y, rot);
                to = st ? new Loc { c = o.c, x = cx, y = cy, r = rot } : new Loc { c = o.c, x = x, y = y, r = rot }; if (!ok) ok = app.Me.p.CanSwap(drag.from, to, app.Me.open); foot.EnableInClassList("ok", ok); foot.EnableInClassList("no", !ok); foot.Put((st ? s.x : x) * C, (st ? s.y : y) * C); foot.style.width = (st ? s.W * C : w) + 1; foot.style.height = (st ? s.H * C : h) + 1; o.e.Add(foot);
            }
            else if (o.kind == "slot") { bool ok = SlotsFor(d).Contains(o.slot); o.e.AddToClassList(ok ? "ok" : "no"); if (ok) to = new Loc { c = "equip", slot = o.slot }; } else if (o.kind == "quick" && (d.cat == "med" || d.cat == "food")) { o.e.AddToClassList("ok"); toQuick = o.i; }
        }
        /// <summary>Обвес над оружием: если подходит, встанет на него.</summary>
        bool OnGun(Drop o)
        {
            var b = o.e.worldBound; var w = o.kind == "slot" ? app.Me.p.equip[o.slot] : o.kind == "grid" ? o.g.At((int)((at.x - b.x) / C), (int)((at.y - b.y) / C)) : null; if (w == null || w.hid || w.d.cat != "weapon") return false; bool ok = Mods.Why(w.d, drag.d) == null; if (o.kind == "slot") o.e.AddToClassList(ok ? "ok" : "no"); else { foot.EnableInClassList("ok", ok); foot.EnableInClassList("no", !ok); foot.Put(w.x * C, w.y * C); foot.style.width = w.W * C + 1; foot.style.height = w.H * C + 1; o.e.Add(foot); }
            toGun = o.kind == "slot" ? new Loc { c = "equip", slot = o.slot } : new Loc { c = o.c, uid = w.uid }; return true;
        }
        void Up(PointerUpEvent ev)
        {
            var pr = press; press = null; if (ev.button != 0) return; if (drag == null) { if (pr != null && mode != null) { if (pr.from.c == "shop") mode.buy(pr.it, pressShift ? 5 : 1); else mode.pick(pr); } return; }
            at = ev.position; Hint(); var g = drag; var t = to; var w = toGun; int q = toQuick; bool gr = toGround, dl = toDeal; Cancel(); if (w != null) app.Do(new Cmd { t = "mod", from = g.from, to = w }); else if (dl) { if (g.from.c == "shop") mode?.buy(g.it, 1); else mode?.pick(g); } else if (q >= 0) app.Do(new Cmd { t = "bind", i = q, id = g.it.id }); else if (gr) app.Do(new Cmd { t = "drop", from = g.from }); else if (t != null) app.Do(new Cmd { t = "move", from = g.from, to = t });
        }
        public void Cancel() { press = null; if (drag == null) return; drag.e.RemoveFromClassList("lift"); drag = null; ghost?.RemoveFromHierarchy(); foot?.RemoveFromHierarchy(); tag?.RemoveFromHierarchy(); foreach (var q in drops) { q.e.RemoveFromClassList("ok"); q.e.RemoveFromClassList("no"); } }
        public void Rotate() { if (drag == null) return; rot = rot != 0 ? 0 : 1; Hint(); }

        /// <summary>Клавиша быстрого слота над вещью: кладёт её в этот слот, а из ящика или схрона ещё и забирает. false, если под курсором нет вещи.</summary>
        public bool ToQuick(int i)
        {
            if (drag != null || menu != null || root.panel == null) return false; var p = In.fake != null ? at : RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y)); if (!(Find(root.panel.Pick(p)) is { } r) || r.it.hid || r.from.c == "shop") return false;
            var d = r.d; string key = In.Name(Bind.Quick1 + i); int have = Math.Min(Profile.QUICK_MAX, app.Me.st?.quick ?? 1); if (d.cat != "med" && d.cat != "food") { app.Say("В быстрый слот кладут только лекарства и еду"); return true; } if (i >= have) { app.Say($"Слот {key} закрыт: с этим костюмом открыто слотов: {have}"); return true; }
            bool deal = mode != null; if (!deal && (r.from.c == "loot" || r.from.c == "stash")) { var got = app.Do(new Cmd { t = "move", from = r.from, to = new Loc { c = "bags" } }, true); if (!got.ok) { app.Say(got.msg); return true; } }
            if (app.Do(new Cmd { t = "bind", i = i, id = d.id }).ok && deal) app.Say($"{d.name}: быстрый слот {key}", false); return true;
        }

        /// <summary>Куда предмет уходит по Ctrl+клику.</summary>
        public void Fast(Ref r)
        {
            var me = app.Me; bool pk = me.p.equip["pack"] != null, bar = app.InBar, loot = me.open != null || bar; string far = bar ? "stash" : "loot"; var own = new List<string> { "bags" }; string c = r.from.c; var list = c == far ? own : c == "equip" ? r.from.slot == "pack" ? new List<string> { loot ? far : "pockets" } : bar ? new List<string> { "bags", far } : own : loot ? new List<string> { far } : c == "pack" ? new List<string> { "pockets" } : pk ? new List<string> { "pack" } : new List<string>();
            Res last = null; foreach (var t in list) { last = app.Do(new Cmd { t = "move", from = r.from, to = new Loc { c = t } }, true); if (last.ok) return; } if (last != null) app.Say(last.msg);
        }
        /// <summary>Двойной клик: надеть, снять или переложить. Применяют только через меню и быстрые слоты, чтобы не съесть нужное случайно.</summary>
        void Main(Ref r) { var p = app.Me.p; var s = SlotsFor(r.d); if (r.from.c == "equip") Fast(r); else if (s.Length > 0) app.Do(new Cmd { t = "move", from = r.from, to = new Loc { c = "equip", slot = s.FirstOrDefault(k => p.equip[k] == null) ?? s[0] } }); else Fast(r); }
        void Context(Ref r, Vector2 p)
        {
            var d = r.d; var from = r.from; if (r.it.hid) return; menu = new VisualElement().Cls("menu"); menu.Add(H(d.name, "t")); void Add(string t, Action f) { var e = Div("i", T(t)); e.pickingMode = PickingMode.Position; e.RegisterCallback<PointerUpEvent>(ev => { if (ev.button != 0) return; ev.StopPropagation(); CloseMenu(); f(); }); menu.Add(e); }
            if (from.c != "equip") foreach (var s in SlotsFor(d)) Add("Надеть: " + SLOT[s].ToLower(), () => app.Do(new Cmd { t = "move", from = from, to = new Loc { c = "equip", slot = s } })); else Add("Снять", () => Fast(r));
            if (d.cat == "med" || d.cat == "food") { Add("Применить", () => app.Do(new Cmd { t = "use", from = from })); for (int i = 0; i < Math.Min(Profile.QUICK_MAX, app.Me.st?.quick ?? 1); i++) { int k = i; Add($"Быстрый слот {In.Name(Bind.Quick1 + i)}{(app.Me.p.quick[i] == d.id ? ", уже там" : "")}", () => app.Do(new Cmd { t = "bind", i = k, id = d.id })); } }
            if (from.c != "equip" && from.c != "shop" && (r.it.fold || r.it.CanFold)) Add(r.it.fold ? "Развернуть" : "Свернуть в 1 × 2", () => app.Do(new Cmd { t = "fold", from = from }));
            if (mode == null && Mods.Any(d) && from.c != "shop") Add("Обвесы", () => app.screens.Open("gun", from));
            if (d.cat == "weapon" && r.it.mag > 0) Add("Разрядить", () => app.Do(new Cmd { t = "unload", from = from })); if (r.it.n > 1 && from.c != "equip") Add("Разделить пополам", () => app.Do(new Cmd { t = "split", from = from })); if (from.c != "equip") Add(from.c == "loot" ? "Забрать" : "Переложить", () => Fast(r)); if (!app.InBar) Add("Бросить на землю", () => app.Do(new Cmd { t = "drop", from = from }));
            root.Add(menu); var l = root.WorldToLocal(p); menu.Put(l.x, l.y); var m = menu; menu.RegisterCallback<GeometryChangedEvent>(_ => Place(m, p, 0, 0));
        }
    }
}
