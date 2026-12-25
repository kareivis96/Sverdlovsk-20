// Окна бара: торговля, верстак, ремесло, радиоточка, журнал, сборы в рейд, разговоры.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using S20.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;
using Grid = S20.Sim.Grid;

namespace S20.Client
{
    public sealed partial class Screens
    {
        static VisualElement Ico(string id, string cls = "ico") => Img(Icon(id), cls);

        /* ---------- Торговля ---------- */
        sealed class Sold { public string c, uid; public int n; }
        readonly List<(string id, int n)> buy = new List<(string, int)>(); readonly List<Sold> sell = new List<Sold>(); string cat = "all", side = "pack", dest = "pack", shelfKey; int lvl; Grid shelf;
        Item Own(Sold q) => P.GridOf(q.c)?.Find(q.uid);
        int Bought(string id) { int i = buy.FindIndex(q => q.id == id); return i < 0 ? 0 : buy[i].n; }
        void AddBuy(TraderDef t, string id, int k) { int lot = t.stock.Find(x => x.id == id).n, n = Math.Max(0, Bought(id) + lot * k), i = buy.FindIndex(q => q.id == id); if (i >= 0) { if (n > 0) buy[i] = (id, n); else buy.RemoveAt(i); } else if (n > 0) buy.Add((id, n)); app.sfx.Ui("move"); Draw(); }
        void ToSell(TraderDef t, Grids.Ref r)
        {
            if (r.from.c == "equip" || r.from.c == "shop") return; if (Profile.SellPrice(t.id, r.it) == 0) { app.Say($"{t.name}: такое не беру"); return; } if (r.it.grid?.items.Count > 0) { app.Say("Сначала разберите рюкзак"); return; }
            int i = sell.FindIndex(q => q.uid == r.it.uid); if (i >= 0) sell.RemoveAt(i); else sell.Add(new Sold { c = r.from.c, uid = r.it.uid, n = r.it.n }); app.sfx.Ui("move"); Draw();
        }
        /// <summary>Товар лежит по клеткам, как вещи в схроне: сначала по видам, внутри вида от крупного к мелкому.</summary>
        Grid Shelf(string key, List<(string id, int n)> list, int w = 0)
        {
            float W = root.resolvedStyle.width; if (float.IsNaN(W) || W < 10) W = 1920; if (w == 0) w = Mathf.Clamp((int)((W - 1090) / Grids.C), 6, 12); key += w; if (shelf != null && key == shelfKey) return shelf;
            var g = new Grid(w, 80); var ord = Data.cats.Keys.ToList(); foreach (var it in list.Select(q => new Item(q.id, q.n)).OrderBy(o => ord.IndexOf(o.d.cat)).ThenByDescending(o => o.d.w * o.d.h).ThenBy(o => o.d.cls ?? o.d.kind).ThenBy(o => o.d.tier)) if (g.FindSpot(it, out int x, out int y, out int r)) g.Place(it, x, y, r);
            var cut = new Grid(w, Math.Max(8, g.items.Count > 0 ? g.items.Max(o => o.y + o.H) : 0)); cut.items = g.items; shelfKey = key; return shelf = cut;
        }
        VisualElement Trade(string id)
        {
            var t = Data.traders[id]; var p = P; sell.RemoveAll(q => Own(q) == null); foreach (var q in sell) q.n = Math.Min(q.n, Own(q).n);
            grids.mode = new DealMode { buy = (it, k) => AddBuy(t, it.id, k), pick = r => ToSell(t, r), price = (it, c) => { if (c == "shop") return Money(it.d.price * it.n) + (it.n > 1 ? $" за {it.n} шт." : ""); double v = Profile.SellPrice(id, it); return v > 0 ? Money(v * it.n) + " при продаже" : "этот торговец не берёт"; } };
            var cats = t.stock.Select(x => Data.items[x.id].cat).Distinct().ToList(); var tiers = t.stock.Select(x => Data.items[x.id].tier).Distinct().OrderBy(x => x).ToList(); var list = t.stock.Where(x => (cat == "all" || Data.items[x.id].cat == cat) && (lvl == 0 || Data.items[x.id].tier == lvl)).ToList();
            VisualElement Chip(bool on, string text, Action f, int tier = 0) { var e = Tap(Div("chip" + (on ? " on" : ""), H(text)), () => { f(); scrolls.Remove("shop"); Draw(); }); if (tier > 0) e.style.borderBottomColor = Tier(tier); return e; }
            var chips = Div("chips", Chip(cat == "all", "Всё", () => cat = "all")); foreach (var c in cats) { var k = c; chips.Add(Chip(cat == c, Data.cats[c], () => cat = k)); } var chips2 = tiers.Count < 2 ? null : Div("chips", Chip(lvl == 0, "Любой уровень", () => lvl = 0)); if (chips2 != null) foreach (int q in tiers) { int k = q; chips2.Add(Chip(lvl == q, Data.tiers[q].name, () => lvl = k, q)); }
            var goods = Shelf(t.id + cat + lvl, list); var left = Div("col shop", Div("seller", Img(Portrait(id), "face"), Div("who", H(t.name, "nm"), T(t.role, "role"), T(t.hello, "say"))), chips, chips2, Scroll("shop", 610, grids.Grid("shop", goods, new GridLook { mark = it => Bought(it.id) > 0, badge = it => { int n = Bought(it.id); return n > 0 ? "+" + n : null; } })), T("Щелчок добавляет в покупки, с Shift сразу пять, правая кнопка убирает. Можно перетащить в середину.", "note wide")); left.style.width = goods.w * Grids.C + 16;

            double b = buy.Sum(q => Data.items[q.id].price * q.n), s = sell.Sum(q => Profile.SellPrice(id, Own(q)) * q.n), net = s - b; bool bad = p.money + net < 0;
            VisualElement Line(ItemDef d, int n, double sum, Action less, Action more, Action rm, Item it = null) { var e = Div("ln", it != null ? Img(Icon(it), "ico") : Ico(d.id), T(d.FullName, "nm"), Div("step", Tap(Div("b", H("−")), less), H(n + "", "c"), more != null ? Tap(Div("b", H("+")), more) : Div("b off", H("+"))), H(Money(sum), "sm"), Tap(Div("b rm", H("×")), rm)); e.style.borderLeftColor = Tier(d.tier); return grids.Tip(e, d.id); }
            var bl = buy.Select(q => Line(Data.items[q.id], q.n, Data.items[q.id].price * q.n, () => AddBuy(t, q.id, -1), () => AddBuy(t, q.id, 1), () => { buy.RemoveAll(x => x.id == q.id); Draw(); })).ToArray(); var sl = sell.Select(q => { var it = Own(q); return Line(it.d, q.n, Profile.SellPrice(id, it) * q.n, () => { if (--q.n <= 0) sell.Remove(q); Draw(); }, q.n < it.n ? () => { q.n++; Draw(); } : (Action)null, () => { sell.Remove(q); Draw(); }, it); }).ToArray();
            VisualElement Box(string key, VisualElement[] rows, string empty) { var e = Scroll(key, 0, rows.Length > 0 ? rows : new VisualElement[] { T(empty, "note") }); e.AddToClassList("list"); return e; }
            VisualElement Dest(string k, string text) => Tap(Div("chip" + (dest == k ? " on" : ""), H(text)), () => { dest = k; Draw(); });
            var mid = grids.Deal(Div("col deal", Div("row bw", H("Покупаете", "h3"), H(Money(b), "h3")), Box("buy", bl, "Выберите товар слева."), Div("row bw", H("Продаёте", "h3"), H(Money(s), "h3")), Box("sell", sl, "Щёлкните по своей вещи справа."),
                Div("sum", Row("У вас", Money(p.money)), Row(net < 0 ? "К оплате" : "Получите", Money(Math.Abs(net))), Row("Останется", Money(p.money + net), bad ? "bad" : null)), Div("dest", T("Покупки сложить"), Dest("pack", "в рюкзак"), Dest("stash", "в схрон")),
                Btn(bad ? "Не хватает денег" : "Оформить", () => Settle(id), "red big fill-w", !bad && (buy.Count > 0 || sell.Count > 0))));
            var look = new GridLook { dim = it => Profile.SellPrice(id, it) == 0, mark = it => sell.Any(q => q.uid == it.uid) };
            var right = Div("col last mine", Tabs(("Рюкзак", side == "pack", () => { side = "pack"; Draw(); }), ("Схрон", side == "stash", () => { side = "stash"; Draw(); })), side == "stash" ? Scroll("stash", 760, grids.Grid("stash", p.stash, look)) : Bags(look));
            return Frame(t.name, Div("cols", left, mid, right), p.NeedsCharity() ? Btn("Попросить списанный комплект", () => app.Do(new Cmd { t = "charity" }), "sm") : null, Div("grow"), Purse());
        }
        void Settle(string id)
        {
            var r = app.Do(new Cmd { t = "trade", trader = id, buy = buy.ToList(), sell = sell.Select(q => (q.c, q.uid, q.n)).ToList(), dest = dest }, true); if (r.ok) { buy.Clear(); sell.Clear(); app.sfx.Ui("cash"); } else app.Say(r.msg); Draw();
        }

        /* ---------- Верстак ---------- */
        string craftKey = "combat"; int craftTier = 1, craftOut;
        VisualElement Craft()
        {
            var p = P; int first = Profile.First(craftKey); if (craftTier < first) craftTier = first; int tier = craftTier; var rc = Data.recipes[craftKey]; var outs = rc.@out[tier]; string b = outs[Math.Min(craftOut, outs.Length - 1)]; var d = Data.items[b + "_" + tier]; var nd = p.Node(craftKey, tier); double en = p.EnergyNow(U.Now()), cost = p.CraftCost(craftKey, tier); var need = rc.inputs.Select(i => (id: i.@base + "_" + tier, i.need, have: p.ResCount(i.@base, tier))).ToList(); var lack = need.Where(i => i.have < i.need).ToList();
            string why = p.bench < tier ? $"Нужен верстак {tier} уровня" : !nd.open ? $"Сначала наполните узел «{Data.tiers[tier - 1].name}»" : lack.Count > 0 ? "Не хватает ресурсов" : en < cost ? "Не хватает энергии" : null;
            var left = Div("col lines", Data.recipes.Keys.Select(k => { var pips = Div("pips"); int t0 = Profile.First(k); for (int q = t0; q <= 5; q++) { var i = Div("pip"); if (p.Node(k, q).open) i.style.backgroundColor = Tier(q); pips.Add(i); } return Tap(Div("line" + (k == craftKey ? " on" : ""), Ico(Data.recipes[k].@out[t0][0] + "_" + t0), Div("who", H(Data.classes[k]), pips)), () => { craftKey = k; craftOut = 0; Draw(); }); }));
            var tabs = Div("tiers"); for (int q = first; q <= 5; q++) { int k = q; bool open = p.Node(craftKey, q).open; var e = Tap(Div("chip" + (q == tier ? " on" : "") + (open ? "" : " shut"), H(Data.tiers[q].name), open ? null : Glyph("lock")), () => { craftTier = k; Draw(); }); e.style.borderBottomColor = Tier(q); tabs.Add(e); }
            var big = Div("bigpic", Ico(d.id, "pic")); big.style.borderBottomColor = Tier(tier); big.style.backgroundColor = Mix(tier, .1f); p.equip.TryGetValue(d.cat == "weapon" ? "w1" : d.slot, out var eq); var card = Card(new Item(d.id), eq); card.AddToClassList("flat");
            VisualElement Pick() { var g = Div("pick"); for (int i = 0; i < outs.Length; i++) { int k = i; string id = outs[i] + "_" + tier; g.Add(grids.Tip(Tap(Div(outs[i] == b ? "on" : null, Ico(id, "pic")), () => { craftOut = k; Draw(); }), id)); } return g; }
            var mid = Div("col make", tabs, d.cat == "mod" ? Pick() : outs.Length > 1 ? Tabs(outs.Select((o, i) => (Data.items[o + "_" + tier].name, o == b, (Action)(() => { craftOut = i; Draw(); }))).ToArray()) : null, big, Scroll("card", d.cat == "mod" ? 400 : 520, card));
            VisualElement Need(string id, string name, int have, int n) { var e = Div("ln", Ico(id), T(name, "nm"), H($"{have} / {n}", have < n ? "sm bad" : "sm ok")); e.style.borderLeftColor = Tier(Data.items[id].tier); return grids.Tip(e, id); }
            VisualElement Bar(double k, int t, double use = 0) { var i = Div(null); i.Pct(k); if (t > 0) i.style.backgroundColor = Tier(t); var e = Div("track wide", i); if (use > 0) { var u = Div("use"); u.style.left = Length.Percent((float)(Math.Max(0, k - use) * 100)); u.style.width = Length.Percent((float)(Math.Min(use, k) * 100)); e.Add(u); } return e; }
            var miss = lack.Select(i => (i.id, n: i.need - i.have)).ToList(); bool sold = miss.Count > 0 && miss.All(q => Data.traders.Values.Any(t => t.stock.Any(x => x.id == q.id))); double price = miss.Sum(q => Data.items[q.id].price * q.n);
            var right = Div("col recipe", Div("row", H("Ресурсы", "h3"), T($"«{Data.tiers[tier].name}» или выше", "small")), Div(null, need.Select(i => Need(i.id, Data.items[i.id].name, i.have, i.need))), sold ? Btn($"Докупить недостающее: {Money(price)}", () => BuyLack(miss), "sm", price <= p.money) : lack.Count > 0 ? T("Ресурсы этого уровня торговцы не продают. Ищите на складах и в корпусе Х-20.", "note") : null,
                Div("row", H("Энергия", "h3"), T($"{Math.Floor(en)} из {Data.energyMax}", "small")), Bar(en / Data.energyMax, 0, cost / Data.energyMax), T($"Уйдёт {Num(cost)}. " + (en < Data.energyMax ? $"Полный запас через {Clock((Data.energyMax - en) * Data.energyRegenS)}." : "Запас полный."), "note"),
                Div("row", H("Узел ремесла", "h3"), T(nd.done ? $"мастерство {nd.mastery} из {Profile.MASTERY_MAX}" : $"{Math.Round(nd.fame)} из {nd.req}", "small")), Bar(nd.fame / nd.req, tier), T($"За изделие +{Profile.CRAFT_FAME[tier]}. Мастерство снижает расход энергии и иногда возвращает ресурсы.", "note"),
                Btn(why ?? "Собрать: " + d.name, () => Make(b), "red big fill-w", why == null));
            var last = Div("col last bench", Div("row", H("Верстак", "h3"), T($"уровень {p.bench} из 5", "small")), T($"Собирает до уровня «{Data.tiers[p.bench].name}».", "note")); if (Data.bench.TryGetValue(p.bench + 1, out var up))
            {
                last.Add(H($"Улучшить до «{Data.tiers[p.bench + 1].name}»", "h3 sp")); foreach (var (id, n) in up.items) last.Add(Need(id, Data.items[id].name, p.JunkCount(id), n)); last.Add(Div("ln", T("Деньги", "nm"), H(Money(up.money), p.money < up.money ? "sm bad" : "sm ok"))); last.Add(T("Детали попадаются в шкафах, ящиках и на телах.", "note"));
                last.Add(Btn("Улучшить верстак", () => { if (app.Do(new Cmd { t = "bench" }).ok) app.sfx.Ui("craft"); }, "red", p.money >= up.money && up.items.All(i => p.JunkCount(i.id) >= i.n)));
            }
            else last.Add(T("Лучше он уже не станет.", "note"));
            return Frame("Верстак", Div("cols", left, mid, right, last), Div("grow"), Purse());
        }
        void Make(string b)
        {
            app.Ask(new Cmd { t = "craft", key = craftKey, tier = craftTier, @base = b }, r => { if (!r.ok) return; app.sfx.Ui("craft"); if (r.up != null) { app.hud.Up(r.up); app.sfx.Ui("up"); } app.Say($"{Data.items[r.id].name}: готово, лежит в схроне" + (r.back > 0 ? $". Ресурсов вернулось: {r.back}" : ""), false); });
        }
        void BuyLack(List<(string id, int n)> miss)
        {
            foreach (var t in Data.traders.Values) { var b = miss.Where(q => t.stock.Any(x => x.id == q.id)).ToList(); if (b.Count == 0) continue; miss = miss.Except(b).ToList(); if (!app.Do(new Cmd { t = "trade", trader = t.id, buy = b, dest = "stash" }).ok) return; } app.sfx.Ui("cash");
        }

        /* ---------- Ремесло: доска узлов ---------- */
        string selKey = "combat"; int selTier = 1;
        VisualElement Skills()
        {
            const float W = 1040, Hh = 900, cx = W / 2, cy = Hh / 2, R0 = 124, DR = 63; var p = P; var keys = Data.recipes.Keys.ToArray();
            (float x, float y, float a) Pos(int i, int t) { float a = -Mathf.PI / 2 + (float)i / keys.Length * Mathf.PI * 2, r = R0 + (t - 1) * DR; return (cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r, a); } float Rad(int t) => 24 + t * 1.5f;
            var info = keys.SelectMany((k, i) => Enumerable.Range(Profile.First(k), 6 - Profile.First(k)).Select(t => (k, i, t, n: p.Node(k, t), at: Pos(i, t)))).ToList(); var board = Div("board"); board.style.width = W; board.style.height = Hh;
            board.generateVisualContent += c =>
            {
                var g = c.painter2D; void Ring(float x, float y, float r, Color col, float w, float f = 1) { g.strokeColor = col; g.lineWidth = w; g.BeginPath(); g.Arc(new Vector2(x, y), r, Angle.Degrees(-90), Angle.Degrees(-90 + 359.99f * f)); g.Stroke(); }
                for (int t = 1; t <= 5; t++) Ring(cx, cy, R0 + (t - 1) * DR, V3.Hex("#566c61"), 1);
                foreach (var q in info) { var f = q.t > Profile.First(q.k) ? Pos(q.i, q.t - 1) : (cx, cy, 0); g.strokeColor = q.n.open ? Tier(q.t) : V3.Hex("#3a4b43"); g.lineWidth = q.n.open ? 4 : 3; g.BeginPath(); g.MoveTo(new Vector2(f.Item1, f.Item2)); g.LineTo(new Vector2(q.at.x, q.at.y)); g.Stroke(); }
                foreach (var q in info) { float r = Rad(q.t); g.fillColor = V3.Hex(q.n.open ? "#3f5249" : "#33423b"); g.BeginPath(); g.Arc(new Vector2(q.at.x, q.at.y), r + 5, Angle.Degrees(0), Angle.Degrees(360)); g.Fill(); Ring(q.at.x, q.at.y, r + 4, V3.Hex("#26312c"), 5); float k = q.n.open ? Mathf.Clamp01((float)(q.n.fame / q.n.req)) : 0; if (k > 0) Ring(q.at.x, q.at.y, r + 4, Tier(q.t), 5, k); if (q.k == selKey && q.t == selTier) Ring(q.at.x, q.at.y, r + 9, V3.Hex("#e7e1cf"), 2.5f); }
                g.fillColor = V3.Hex("#e7e1cf"); g.BeginPath(); g.Arc(new Vector2(cx, cy), 44, Angle.Degrees(0), Angle.Degrees(360)); g.Fill();
            };
            foreach (var q in info) { float r = Rad(q.t); var pic = Ico(Data.recipes[q.k].@out[q.t][0] + "_" + q.t, "pic"); var e = Div("nd" + (q.n.open ? "" : " shut"), pic, q.n.mastery > 0 ? Div("mb", H(q.n.mastery + "")) : null); e.style.width = e.style.height = r * 2; e.Put(q.at.x - r, q.at.y - r); var (k, t) = (q.k, q.t); Tap(e, () => { selKey = k; selTier = t; Draw(); }); board.Add(e); }
            for (int i = 0; i < keys.Length; i++) { float a = Pos(i, 1).a, c = Mathf.Cos(a), r = R0 + 4 * DR + (Mathf.Abs(c) > .3f ? 44 : 48); var l = H(Data.classes[keys[i]], "ln" + (Mathf.Abs(c) > .3f ? c > 0 ? " r" : " l" : "")); l.Put(cx + c * r, Mathf.Clamp(cy + Mathf.Sin(a) * r, 14, Hh - 12)); board.Add(l); } var hub = H("Ремесло", "hub"); hub.Put(cx, cy); board.Add(hub);
            var nd = p.Node(selKey, selTier); int st = selTier; var bar = Div(null); bar.Pct(nd.open ? nd.fame / nd.req : 0); bar.style.backgroundColor = Tier(st); var tier = H(Data.tiers[st].name, "h3 tr"); tier.style.color = Tier(st);
            var side = Div("col last info", Div("row bw", H(Data.classes[selKey], "h3"), tier), Div(null, Data.recipes[selKey].@out[st].Select(b => { var d = Data.items[b + "_" + st]; var e = Div("ln", Ico(d.id), T(d.name, "nm")); e.style.borderLeftColor = Tier(st); return grids.Tip(e, d.id); })), Div("track wide", bar),
                T(!nd.open ? $"Закрыт. Откроется, когда наполнится узел «{Data.tiers[st - 1].name}»." : nd.done ? $"Наполнен. Мастерство {nd.mastery} из {Profile.MASTERY_MAX}" + (nd.mastery < Profile.MASTERY_MAX ? $", до следующего {Math.Max(0, Math.Ceiling(nd.req + (nd.mastery + 1) * nd.req * .4 - nd.fame))}." : ".") : $"{Math.Round(nd.fame)} из {nd.req}", "txt"),
                T($"Растёт с каждым собранным изделием: +{Profile.CRAFT_FAME[st]}. Наполненный узел открывает следующий уровень. Мастерство снижает расход энергии на 2% за ступень и возвращает часть ресурсов.", "note"));
            return Frame("Ремесло", Div("cols", board, side));
        }

        /* ---------- Наряды, архив, учёт ---------- */
        VisualElement Order(string id, QuestState a, bool offer)
        {
            var q = Data.quests[id]; int n = a != null ? P.QuestProgress(a) : 0; bool done = a != null && n >= q.n; string goal = q.type == "kill" ? "Убито" : q.type == "extract" ? "Выходов" : "Собрано";
            var rew = Div("row", H(Money(q.money), "money")); foreach (var (i, k) in q.items) rew.Add(grids.Tip(Div("row rw", Ico(i), H("×" + k)), i)); var foot = Div("row bw", rew, offer ? Btn("Взять наряд", () => app.Do(new Cmd { t = "quest.take", id = id }), "red sm") : app.InBar ? Div("row", Btn("Отказаться", () => app.Do(new Cmd { t = "quest.drop", id = id }), "sm"), T("", "gap"), Btn("Сдать", () => { if (app.Do(new Cmd { t = "quest.done", id = id }).ok) app.sfx.Ui("cash"); }, "red sm", done)) : null);
            return Div("order" + (done ? " done" : ""), Div("row bw", H(q.title, "h3"), H(a != null ? $"{goal}: {n} из {q.n}" : q.area != null ? Data.areas[q.area].@short : "", "h3 cnt")), T(q.text, "txt"), foot);
        }
        VisualElement Radio()
        {
            var p = P; var l = p.offer.Select(i => Order(i, null, true)).ToArray(); var r = p.active.Select(a => Order(a.id, a, false)).ToArray();
            return Frame("Радиоточка", Div("cols", Div("col orders", H("Диктор читает наряды", "h3"), T("Новые появляются после каждого рейда. Одновременно можно держать три.", "note wide"), Scroll("of", 760, l.Length > 0 ? l : new VisualElement[] { T("На сегодня всё. Сходите в рейд.", "note") })), Div("col last orders", Div("row", H("Взятые", "h3"), T($"{p.active.Count} из 3", "small")), Scroll("ac", 790, r.Length > 0 ? r : new VisualElement[] { T("Пусто. Возьмите наряд слева.", "note") }))), Div("grow"), Purse());
        }
        string page = "quests";
        VisualElement Journal()
        {
            var p = P; VisualElement body; if (page == "quests") body = Div("orders one", Scroll("q", 800, p.active.Count > 0 ? p.active.Select(a => Order(a.id, a, false)).ToArray() : new VisualElement[] { T("Нарядов нет. Их раздают по радиоточке в баре.", "note wide") }));
            else if (page == "notes") body = Div("one", T($"Найдено {p.notes.Count} из {Data.notes.Count}. Записки лежат в ящиках и шкафах.", "note wide"), Scroll("n", 780, Data.notes.Select((n, i) => p.notes.Contains(i) ? Div("paper", H(n.t, "h3"), T(n.x, "txt")) : null).ToArray()));
            else body = Div("one", Div("sum", Row("Рейдов", p.raids + ""), Row("Выходов", p.outs + ""), Row("Смертей", p.deaths + ""), Row("Убито", p.kills + ""), Row("Выручка", Money(p.earned)), Row("Нарядов сдано", p.done.Values.Sum() + "")));
            void Go(string n) { page = n; Draw(); } return Frame("Журнал", body, Tabs(("Наряды", page == "quests", () => Go("quests")), ("Архив", page == "notes", () => Go("notes")), ("Учёт", page == "stats", () => Go("stats"))));
        }

        /* ---------- Сборы и разговоры ---------- */
        /// <summary>Сбор в общий рейд: отряд, очередь, рейды, которые ещё можно догнать.</summary>
        VisualElement Crew()
        {
            var net = app.net; var q = net.queue; void Send(string t, int i = 0, int tier = 0) => app.Ask(new Cmd { t = t, i = i, tier = tier }, null); var squads = Div("chips"); for (int i = 1; i <= Lobby.SQUADS; i++) { int k = i; squads.Add(Tap(Div("chip" + (q.squad == k ? " on" : ""), H("Отряд " + k)), () => Send("squad", k))); }
            var list = Div(null, q.list.Select((o, i) => Div("who2" + (o.nick == net.nick ? " own" : ""), H(o.nick, "a"), T((i >= Net.SEATS ? "следующий рейд, " : "") + "отряд " + o.squad, "b")))); if (q.list.Count == 0) list.Add(T("Пока никто не записался.", "note"));
            var e = Div("col crew", H("Сбор в рейд", "h3"), squads, T("Один отряд начинает вместе, своих пули не ранят. Другие отряды начинают далеко от вас и вам враги.", "note wide"));
            // Кнопка стоит над списком: иначе она съезжает из-под курсора, когда записывается кто-то ещё
            e.Add(q.me ? Btn("Выйти из очереди", () => Send("unqueue"), "big fill-w") : Btn("Записаться в рейд", () => Send("queue", q.squad), "red big fill-w")); e.Add(left = H("", "left")); e.Add(H($"Записались, мест {Net.SEATS}", "h3 sp")); e.Add(list); e.Add(T($"Рейд уходит через минуту после первой записи. Если записались все, кто в баре, или набралось {Net.SEATS}, то через несколько секунд. Пока ждёте, ходите по бару.", "note wide"));
            if (q.raids.Count > 0) { e.Add(H("Можно догнать", "h3 sp")); foreach (var (id, t, crew) in q.raids) { int k = id; e.Add(Div("who2", Div("a", T(string.Join(", ", crew)), T($"в рейде {Many((int)(t / 60) + 1, "минуту", "минуты", "минут")}", "b")), Btn("Догнать", () => Send("join", q.squad, k), "sm"))); } } CrewTick(); return e;
        }
        Label left;
        /// <summary>Отсчёт в окне сбора.</summary>
        void CrewTick() { if (name != "exit" || left == null || app.net == null) return; double u = app.net.queue.until; string s = u < 0 ? "" : "Уходит через " + Clock(Math.Max(0, u - Time.realtimeSinceStartupAsDouble)); if (left.text != s) { left.text = s; left.Show(s != ""); } }
        VisualElement Exit()
        {
            var p = P; var st = app.Me.st ?? p.Derive(); var bags = p.Bags(); var list = Div("check"); void Add(bool ok, string a, string b) => list.Add(Div(ok ? "ok" : "bad", Glyph(ok ? "check" : "siren"), T(a, "a"), H(b, "b"))); var w = new[] { "w1", "w2" }.Where(p.Armed).Select(s => p.equip[s]).ToList();
            Add(w.Count > 0, "Оружие", w.Count > 0 ? string.Join(", ", w.Select(o => o.d.name)) : "нет"); foreach (var o in w) { int am = S20.Sim.Inv.Count(bags, q => q.d.cat == "ammo" && q.d.cal == o.d.cal); Add(am + o.mag > o.gun.mag, "Патроны " + Data.calibers[o.d.cal], $"{o.mag} в магазине, {am} в сумках"); } int med = S20.Sim.Inv.Count(bags, o => o.d.cat == "med");
            Add(p.equip["armor"] != null, "Костюм", p.equip["armor"]?.d.name ?? "нет"); Add(st.seal, "Заражённая область", st.seal ? "пройдёте" : "нужен ОЗК или «Заря»"); Add(med > 0, "Аптечки", med + ""); Add(p.equip["pack"] != null, "Рюкзак", p.equip["pack"]?.d.name ?? "нет"); Add(st.over <= 0, "Вес", $"{Num(st.weight)} из {Num(st.cap)} кг");
            var rules = Div("rules"); int k = 0; foreach (var s in new[] { "Город каждый раз собран заново. Старая карта не пригодится.", "В каждой из четырёх областей своё Окно. Два обычных открываются через пять минут.", "Одно Окно пропускает только без рюкзака, ещё одно только без брони. Эти два открыты сразу.", "Одна область заражена. Без научного костюма там не прожить и минуты.", "Через 25 минут Повтор. Кто остался, теряет всё, что было с собой." }) rules.Add(Div("row", H(++k + ".", "no"), T(s, "txt")));
            return Frame("Гермодверь", Div("cols", Div("col", H("Перед выходом", "h3"), list, Btn("Поправить снаряжение", () => Open("inv"), "sm")), app.Online ? Crew() : null, Div("col last", H("Порядок в Периметре", "h3"), rules, app.Online ? null : Btn("Войти в Периметр", app.ToRaid, "red big"))));
        }
        int talk;
        VisualElement Patron(int i)
        {
            var (n, says) = Data.patrons[i]; return Div("win talk", Div("seller", Img(Portrait("patron" + (i + 1)), "face"), Div("who", Plate(n), T(says[talk % says.Length], "say"))), Div("btns", Btn("Ещё", () => { talk++; Draw(); }, "sm"), Btn("Пора", app.CloseUi, "red sm")));
        }
    }
}