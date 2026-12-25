// Гардероб: сохранённые комплекты снаряжения и быстрый сбор. Недостающее берётся из схрона, потом собирается на верстаке, потом покупается.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    /// <summary>Комплект: то же, что надето на игроке, вместе с расходниками, патронами в магазинах и быстрыми слотами.</summary>
    public sealed class Preset
    {
        public string name; public Dictionary<string, Item> equip; public Grid pockets; public string[] quick;
        /// <summary>Приводит имя к виду, в котором оно хранится. null, если от него ничего не осталось.</summary>
        public static string Clean(string s) { if (s == null) return null; s = string.Join(" ", new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)); if (s.Length > 24) s = s.Substring(0, 24).TrimEnd(); return s.Length == 0 ? null : s; }
        /// <summary>В комплект входят снаряжение и расходники. Находки, ресурсы и вещи для нарядов не запоминаются.</summary>
        public static bool Keeps(ItemDef d) => d.cat == "weapon" || d.cat == "armor" || d.cat == "knife" || d.cat == "pack" || d.cat == "ammo" || d.cat == "med" || d.cat == "food" || d.cat == "mod";
        static Item Take(Item it) { if (it == null) return null; var o = it.Clone(); o.hid = false; if (o.grid != null) o.grid.items.RemoveAll(x => !Keeps(x.d)); return o; }
        public static Preset Of(Profile p, string name) { var g = p.pockets.Clone(); g.items.RemoveAll(x => !Keeps(x.d)); return new Preset { name = name, equip = p.equip.ToDictionary(e => e.Key, e => Take(e.Value)), pockets = g, quick = (string[])p.quick.Clone() }; }
        public bool Empty => equip.Values.All(x => x == null) && pockets.items.Count == 0;
    }
    /// <summary>Строка сбора: сколько нужно, откуда взялось и почему не хватило.</summary>
    public sealed class Need { public string id, why; public int need, have, made, bought; public double cost; public int Got => have + made + bought; }
    /// <summary>Чем кончится сбор комплекта. error: комплект не наденется, ничего не изменится.</summary>
    public sealed class Outfit
    {
        public List<Need> rows = new List<Need>(); public double cost, energy; public string error; public Up up; public bool Full => rows.All(r => r.Got >= r.need);
        public string Text()
        {
            string List(IEnumerable<Need> l, Func<Need, int> n) => string.Join(", ", l.Select(r => Data.items[r.id].name + (n(r) > 1 ? " × " + n(r) : ""))); var made = rows.Where(r => r.made > 0).ToList(); var got = rows.Where(r => r.bought > 0).ToList(); var no = rows.Where(r => r.Got < r.need).ToList(); string s = "Комплект надет.";
            if (made.Count > 0) s += $" Собрано на верстаке: {List(made, r => r.made)}."; if (got.Count > 0) s += $" Куплено: {List(got, r => r.bought)}."; if (no.Count > 0) s += $" Не хватает: {List(no, r => r.need - r.Got)}."; return s;
        }
    }

    public sealed partial class Profile
    {
        public const int SETS_MAX = 8;
        /// <summary>Запоминает то, что сейчас на игроке. i меньше нуля: новый комплект, иначе перезаписывает старый.</summary>
        public Res SaveSet(int i, string name)
        {
            if (i >= sets.Count) return Res.Err("Такого комплекта нет"); if (i < 0 && sets.Count >= SETS_MAX) return Res.Err($"В гардеробе помещается {SETS_MAX} комплектов"); var s = Preset.Of(this, Preset.Clean(name) ?? (i >= 0 ? sets[i].name : NewName())); if (s.Empty) return Res.Err("На вас ничего нет");
            if (i < 0) sets.Add(s); else sets[i] = s; return Res.Ok();
        }
        string NewName() { int n = sets.Count + 1; while (sets.Any(s => s.name == "Комплект " + n)) n++; return "Комплект " + n; }
        public Res NameSet(int i, string name) { name = Preset.Clean(name); if (i < 0 || i >= sets.Count) return Res.Err("Такого комплекта нет"); if (name == null) return Res.Err("Имя не может быть пустым"); var s = sets[i]; sets[i] = new Preset { name = name, equip = s.equip, pockets = s.pockets, quick = s.quick }; return Res.Ok(); }
        public Res DropSet(int i) { if (i < 0 || i >= sets.Count) return Res.Err("Такого комплекта нет"); sets.RemoveAt(i); return Res.Ok(); }
        public Res WearSet(int i, double now = -1, Func<double> rnd = null)
        {
            if (i < 0 || i >= sets.Count) return Res.Err("Такого комплекта нет"); var c = Clone(); var o = c.Dress(sets[i], now < 0 ? U.Now() : now, rnd); if (o.error != null) return Res.Err(o.error); Assign(c); return new Res { ok = true, msg = o.Text(), sum = -o.cost, up = o.up };
        }
        /// <summary>Что понадобится для комплекта, если надеть его сейчас. Ничего не меняет.</summary>
        public Outfit PlanSet(int i, double now = -1) => Clone().Dress(sets[i], now < 0 ? U.Now() : now, () => 1);

        /// <summary>Собирает комплект на этом профиле. Вызывается только на копии: при ошибке профиль остаётся наполовину разобранным.</summary>
        Outfit Dress(Preset set, double now, Func<double> rnd)
        {
            // К схрону на время добавляются клетки, туда складывается всё с игрока. В конце лишнее должно поместиться в настоящий схрон
            var plan = new Outfit(); int H = stash.h, W = stash.w; stash = new Grid(W, H + 80) { items = stash.items };
            foreach (var s in SLOTS) { var it = equip[s]; equip[s] = null; if (it == null) continue; it.r = 0; if (it.grid != null) { foreach (var o in it.grid.items) Stow(o); it.grid.items.Clear(); } Stow(it); }
            foreach (var o in pockets.items) Stow(o); pockets = new Grid(pockets.w, pockets.h);

            var rows = new Dictionary<string, Need>(); Need Row(string id) { if (!rows.TryGetValue(id, out var r)) { rows[id] = r = new Need { id = id }; plan.rows.Add(r); } return r; }
            var load = new List<(Item to, Item from)>();
            Item Gun(Item q)
            {
                // Из одинаковых стволов берётся тот, на котором больше нужных обвесов
                int Same(Item o) { int n = 0; for (int k = 0; k < Mods.SLOTS.Length; k++) { string a = o.mods?[k], b = q.mods?[k]; if (a != null) n += a == b ? 10 : -1; } return n; }
                var r = Row(q.id); r.need++; var w = stash.items.Where(o => o.id == q.id).OrderByDescending(Same).FirstOrDefault(); if (w != null) { r.have++; stash.Take(w.uid); } else if (Get(q.id, 1, r, plan, now, rnd, false) > 0) w = new Item(q.id);
                if (w == null) { if (q.mods != null) foreach (var m in q.mods) if (m != null) { var x = Row(m); x.need++; x.why = "нет самого оружия"; } return null; }
                if (w.mag > 0) { Inv.Give(stash, w.magId, w.mag); w.mag = 0; w.magId = null; }
                for (int k = 0; k < Mods.SLOTS.Length; k++)
                {
                    string has = w.mods?[k], want = q.mods?[k]; if (has == want) { if (want != null) { Row(want).need++; Row(want).have++; } continue; } if (has != null) { w.mods = Mods.With(w.mods, k, null); Stow(new Item(has)); }
                    if (want != null) { var m = Row(want); m.need++; if (Get(want, 1, m, plan, now, rnd) > 0) w.mods = Mods.With(w.mods, k, want); }
                }
                if (q.mag > 0 && q.magId != null) load.Add((w, q)); return w;
            }
            Item One(Item q) { if (q.d.cat == "weapon") return Gun(q); var r = Row(q.id); r.need++; return Get(q.id, 1, r, plan, now, rnd) > 0 ? new Item(q.id) : null; }
            foreach (var s in new[] { "w1", "w2", "armor", "pack", "knife" }) if (set.equip.TryGetValue(s, out var q) && q != null && One(q) is { } it) { it.x = it.y = it.r = 0; it.fold = false; equip[s] = it; }

            // Расходники считаются вместе: патроны в магазинах, карманы, рюкзак
            var into = new List<(Grid to, Item q)>(); foreach (var q in set.pockets.items) into.Add((pockets, q)); if (set.equip["pack"]?.grid is { } pg) foreach (var q in pg.items) into.Add((equip["pack"]?.grid, q));
            foreach (var (to, q) in into) if (q.d.stack < 2 && to != null && One(q) is { } it) { if (it.grid != null) it.fold = q.fold; if (to.Fits(it, q.x, q.y, q.r)) to.Place(it, q.x, q.y, q.r); else if (!to.Add(it)) Stow(it); }
            var want2 = new Dictionary<string, int>(); void Want(string id, int n) { want2.TryGetValue(id, out int k); want2[id] = k + n; } foreach (var (w, q) in load) Want(q.magId, Math.Min(q.mag, w.gun.mag)); foreach (var (to, q) in into) if (q.d.stack > 1) { if (to != null) Want(q.id, q.n); else { var r = Row(q.id); r.need += q.n; r.why = "не в чем нести, рюкзака нет"; } }
            var left = new Dictionary<string, int>(); foreach (var e in want2) { var r = Row(e.Key); r.need += e.Value; left[e.Key] = Get(e.Key, e.Value, r, plan, now, rnd); }
            foreach (var (w, q) in load) { int n = Math.Min(left[q.magId], Math.Min(q.mag, w.gun.mag)); if (n > 0) { w.mag = n; w.magId = q.magId; left[q.magId] -= n; } }
            foreach (var (to, q) in into) if (q.d.stack > 1 && to != null) { int n = Math.Min(left[q.id], q.n); if (n == 0) continue; left[q.id] -= n; var it = new Item(q.id, n); if (to.Fits(it, q.x, q.y, q.r)) to.Place(it, q.x, q.y, q.r); else if (!to.Add(it)) Stow(it); }
            quick = (string[])set.quick.Clone();

            var all = stash.items; stash = new Grid(W, H); var loose = new List<Item>(); foreach (var o in all) if (o.y + o.H <= H) stash.items.Add(o); else loose.Add(o); var no = new List<string>();
            foreach (var o in loose.OrderByDescending(o => o.W * o.H)) { if (stash.Add(o)) continue; if (o.CanFold) { o.fold = true; if (stash.Add(o)) continue; } no.Add(o.d.name); }
            if (no.Count > 0) plan.error = "Вещи с вас не помещаются в схрон: " + string.Join(", ", no.Distinct().Take(3)) + (no.Distinct().Count() > 3 ? " и другие" : "") + ". Освободите место, комплект не надет."; return plan;
        }
        void Stow(Item it) { if (stash.Add(it) || it.n <= 0) return; it.y = stash.h; stash.items.Add(it); }
        /// <summary>Достаёт n штук: из схрона, с верстака, от торговцев. Возвращает, сколько достал, и записывает в строку, откуда.</summary>
        int Get(string id, int n, Need row, Outfit plan, double now, Func<double> rnd, bool look = true)
        {
            var g = new[] { stash }; int left = n; if (look) { left = Inv.Consume(g, id, n); row.have += n - left; }
            while (left > 0) { double was = money, en = EnergyNow(now); string why = Make(id, now, rnd, plan); if (why != null) { if (why.Length > 0) row.why = why; break; } Inv.Consume(g, id, 1); row.made++; left--; row.cost += was - money; plan.cost += was - money; plan.energy += en - EnergyNow(now); }
            double price = Data.items[id].price; if (left > 0 && Seller(id)) { int k = price > 0 ? (int)Math.Min(left, Math.Floor(money / price)) : left; money -= k * price; row.bought += k; row.cost += k * price; plan.cost += k * price; left -= k; if (left > 0) row.why = "не хватает денег"; } else if (left > 0) row.why ??= "торговцы не продают";
            if (left == 0) row.why = null; return n - left;
        }
        static bool Seller(string id) => Data.traders.Values.Any(t => t.stock.Any(s => s.id == id));
        /// <summary>Собирает одну вещь на верстаке, недостающие ресурсы докупает. Возвращает причину отказа, пустую строку, если такой вещи не собирают, или null, если получилось.</summary>
        string Make(string id, double now, Func<double> rnd, Outfit plan)
        {
            var d = Data.items[id]; string key = null; foreach (var e in Data.recipes) if (e.Value.@out[d.tier] is { } l && Array.IndexOf(l, d.@base) >= 0) { key = e.Key; break; } if (key == null) return "";
            if (bench < d.tier) return $"нужен верстак {d.tier} уровня"; if (!Node(key, d.tier).open) return "ветка на доске ремесла закрыта"; if (EnergyNow(now) < CraftCost(key, d.tier)) return "не хватает энергии";
            var lack = new List<(string id, int n)>(); double sum = 0; foreach (var (b, need) in Data.recipes[key].inputs) { int k = need - ResCount(b, d.tier); if (k <= 0) continue; string res = b + "_" + d.tier; if (!Seller(res)) return "не хватает ресурсов: " + Data.items[res].name.ToLowerInvariant(); lack.Add((res, k)); sum += Data.items[res].price * k; }
            if (sum > money) return "не хватает денег на ресурсы"; money -= sum; foreach (var (res, k) in lack) Inv.Give(stash, res, k); var r = Craft(key, d.tier, d.@base, now, rnd); if (!r.ok) return r.msg.ToLowerInvariant(); if (r.up != null) plan.up ??= r.up; return null;
        }
    }
}
