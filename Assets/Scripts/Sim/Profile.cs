// Профиль игрока: снаряжение, схрон, деньги, прокачка, наряды. Чистые функции над данными, в онлайн-версии живут на сервере.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    /// <summary>Ответ на команду.</summary>
    public sealed class Res
    {
        public bool ok; public string msg, id; public double sum; public int back; public Up up; public Near act; public bool open;
        public static Res Ok() => new Res { ok = true };
        public static Res Err(string msg) => new Res { msg = msg };
    }
    public sealed class Up { public string kind, key; public int tier, level; }
    public sealed class NodeInfo { public double fame, req; public bool open, done; public int mastery; }
    public sealed class QuestState { public string id; public int prog; }
    public sealed class LostKit { public string gun, armor, pack; }
    public sealed class Buff { public string id; public Dictionary<string, double> buff; public double t, dur; }
    /// <summary>Откуда и куда двигается предмет: c это pockets, pack, stash, loot или equip.</summary>
    public sealed class Loc { public string c, uid, slot; public int x = -1, y = -1, r; }

    public sealed class Derived { public double prot, anom, weight, cap, over, speed, stam, regen, aim; public bool seal; public int quick; }

    public sealed partial class Profile
    {
        public static readonly string[] SLOTS = { "armor", "w1", "w2", "knife", "pack" };
        public const int QUICK_MAX = 6;

        public double money = 12000, energy = Data.energyMax, energyAt; public int bench = 1;
        public Grid stash = new Grid(10, 24), pockets = new Grid(4, 2);
        public Dictionary<string, Item> equip = new Dictionary<string, Item> { ["armor"] = null, ["w1"] = null, ["w2"] = null, ["knife"] = null, ["pack"] = null };
        public string[] quick = { "med_1", "bread", null, null, null, null };
        public Dictionary<string, double> craft = new Dictionary<string, double>();
        public List<int> notes = new List<int> { 0 }; public LostKit lost;
        public List<QuestState> active = new List<QuestState>(); public Dictionary<string, int> done = new Dictionary<string, int>(); public List<string> offer = new List<string> { "roll", "dogs", "tomato" };
        public int raids, outs, deaths, kills; public double earned;
        /// <summary>Комплекты из гардероба.</summary>
        public List<Preset> sets = new List<Preset>();

        public Profile Clone()
        {
            var p = (Profile)MemberwiseClone();
            p.stash = stash.Clone(); p.pockets = pockets.Clone(); p.equip = equip.ToDictionary(e => e.Key, e => e.Value?.Clone()); p.quick = (string[])quick.Clone();
            p.craft = new Dictionary<string, double>(craft); p.notes = new List<int>(notes);
            p.active = active.Select(a => new QuestState { id = a.id, prog = a.prog }).ToList(); p.done = new Dictionary<string, int>(done); p.offer = new List<string>(offer); p.sets = new List<Preset>(sets);
            return p;
        }
        void Assign(Profile c)
        {
            money = c.money; energy = c.energy; energyAt = c.energyAt; bench = c.bench; stash = c.stash; pockets = c.pockets; equip = c.equip; quick = c.quick; craft = c.craft; notes = c.notes; lost = c.lost;
            active = c.active; done = c.done; offer = c.offer; raids = c.raids; outs = c.outs; deaths = c.deaths; kills = c.kills; earned = c.earned; sets = c.sets;
        }

        public static Profile Create(double now = -1)
        {
            var p = new Profile { energyAt = now < 0 ? U.Now() : now };
            p.equip["armor"] = new Item("combat_1"); p.equip["w1"] = new Item("ppsh_1"); p.equip["w2"] = new Item("pm_1"); p.equip["knife"] = new Item("knife_1"); p.equip["pack"] = new Item("pack_1");
            Inv.Give(p.equip["pack"].grid, "ammo9mm_1", 150); Inv.Give(p.pockets, "med_1", 3); Inv.Give(p.pockets, "bread", 1);
            Inv.Give(p.stash, "aks74u_1", 1); Inv.Give(p.stash, "ammo545_1", 120); Inv.Give(p.stash, "science_1", 1); Inv.Give(p.stash, "med_1", 3); Inv.Give(p.stash, "stew", 2);
            foreach (var (r, n) in new[] { ("armor_comp_1", 4), ("tarp_1", 3), ("weapon_comp_1", 3), ("oil_1", 2), ("parts_pistol_1", 2), ("thread_1", 3), ("cloth_1", 5) }) Inv.Give(p.stash, r, n);
            foreach (var s in new[] { "w1", "w2" }) { p.equip[s].magId = "ammo9mm_1"; p.equip[s].mag = p.equip[s].d.mag; }
            return p;
        }

        /* ---------- Ремесло, схема как в Albion: узел тира открывает следующий. Надевать можно всё, что нашлось или куплено ---------- */
        public static readonly double[] CRAFT_REQ = { 0, 120, 360, 1000, 2700, 6000 }, CRAFT_FAME = { 0, 40, 90, 200, 450, 1000 };
        public const int MASTERY_MAX = 10;

        /// <summary>С какого уровня начинается ветка: у обвесов новичкового нет, и опытный открыт сразу.</summary>
        public static int First(string key) { if (Data.recipes.TryGetValue(key, out var r)) for (int t = 1; t < 6; t++) if (r.@out[t]?.Length > 0) return t; return 1; }
        public NodeInfo Node(string key, int tier)
        {
            craft.TryGetValue(key + ":" + tier, out double fame); craft.TryGetValue(key + ":" + (tier - 1), out double prev);
            double req = CRAFT_REQ[tier]; bool isDone = fame >= req;
            return new NodeInfo { fame = fame, req = req, open = tier <= First(key) || prev >= CRAFT_REQ[tier - 1], done = isDone, mastery = isDone ? Math.Min(MASTERY_MAX, (int)Math.Floor((fame - req) / (req * 0.4))) : 0 };
        }
        public Up AddFame(string key, int tier, double amount)
        {
            var before = Node(key, tier); if (!before.open) return null;
            craft[key + ":" + tier] = before.fame + U.Round(amount);
            var after = Node(key, tier);
            if (!before.done && after.done && tier < 5) return new Up { kind = "open", key = key, tier = tier + 1 };
            if (after.mastery > before.mastery) return new Up { kind = "mastery", key = key, tier = tier, level = after.mastery };
            return null;
        }

        /* ---------- Производные характеристики ---------- */
        public List<Grid> Bags() => equip["pack"] != null ? new List<Grid> { pockets, equip["pack"].grid } : new List<Grid> { pockets };
        public Derived Derive(List<Buff> buffs = null)
        {
            var a = equip["armor"]?.d; var pk = equip["pack"]?.d;
            double Sum(string k) { double s = 0; if (buffs != null) foreach (var b in buffs) if (b.buff.TryGetValue(k, out double v)) s += v; return s; }
            double weight = 0;
            foreach (var s in SLOTS) if (equip[s] != null) weight += Inv.Weight(equip[s]);
            foreach (var o in pockets.items) weight += Inv.Weight(o);
            double cap = 22 + (pk?.carry ?? 0) + (a?.carry ?? 0) + Sum("carry"), over = Math.Max(0, weight / cap - 1);
            return new Derived
            {
                prot = Math.Min(0.85, (a?.prot ?? 0) + Sum("prot")), anom = Math.Min(0.97, (a?.anom ?? 0) + Sum("anom")), seal = a?.seal ?? false,
                quick = a?.quick ?? 1, weight = weight, cap = cap, over = over, speed = (1 + (a?.speed ?? 0) + Sum("speed")) * Math.Max(0.45, 1 - over * 1.1), stam = 1 + Sum("stam"), regen = Sum("regen"), aim = Sum("aim"),
            };
        }


        public bool Armed(string slot) => equip[slot] != null;

        /* ---------- Перемещение предметов ---------- */
        /// <summary>Расходники: лекарства, еда, патроны. Сами они ложатся в карманы, пока там есть место, а остальные вещи в рюкзак.</summary>
        public static bool Handy(ItemDef d) => d.cat == "med" || d.cat == "food" || d.cat == "ammo";
        string[] Order(ItemDef d) => equip["pack"] == null ? new[] { "pockets" } : Handy(d) ? new[] { "pockets", "pack" } : new[] { "pack", "pockets" };
        /// <summary>Карманы и рюкзак в том порядке, в каком их занимает эта вещь.</summary>
        public List<Grid> Bags(ItemDef d) => Order(d).Select(c => GridOf(c)).ToList();
        public Grid GridOf(string c, Cont loot = null) => c == "pockets" ? pockets : c == "stash" ? stash : c == "pack" ? equip["pack"]?.grid : c == "loot" ? loot?.grid : null;
        static string SlotKind(string slot) => slot == "w1" || slot == "w2" ? "weapon" : slot;
        Res CheckSlot(string slot, Item it)
        {
            var d = it.d;
            return SlotKind(slot) != d.cat && SlotKind(slot) != d.slot ? Res.Err("Этот предмет сюда не надеть") : null;
        }
        public Res Move(Loc from, Loc to, Cont loot = null, bool inRaid = false)
        {
            if ((from.c == "stash" || to.c == "stash") && inRaid) return Res.Err("Схрон остался в баре");
            bool fe = from.c == "equip"; var src = fe ? null : GridOf(from.c, loot);
            var it = fe ? equip[from.slot] : src?.Find(from.uid);
            if (it == null) return Res.Err("Предмета уже нет");
            var d = it.d; int x, y, r;

            if (to.c == "bags")
            { // к себе, куда вещи положено. Остаток стопки идёт дальше по порядку
                Res last = null; bool some = false; foreach (var c in Order(d)) { if (c == from.c || (fe && from.slot == "pack" && c == "pack")) continue; last = Move(from, new Loc { c = c }, loot, inRaid); some |= last.ok; if (last.ok && (fe ? equip[from.slot] != it : src.Find(it.uid) == null)) return last; }
                return some ? Res.Ok() : last ?? Res.Err("Нет места");
            }

            if (to.c == "equip")
            {
                var bad = CheckSlot(to.slot, it); if (bad != null) return bad;
                var old = equip[to.slot]; if (old == it) return Res.Ok();
                if (fe) { equip[from.slot] = old; equip[to.slot] = it; return Res.Ok(); }
                if (to.slot == "pack" && old != null)
                {
                    // Содержимое старого рюкзака перекладывается в новый целиком или обмен не происходит
                    var items = old.grid.items.Where(o => o != it).Select(o => o.Copy()).OrderByDescending(o => o.d.w * o.d.h).ToList();
                    var g = new Grid(it.grid.w, it.grid.h); foreach (var o in it.grid.items) g.items.Add(o.Copy());
                    foreach (var o in items) if (!g.Add(o)) return Res.Err("Вещи из старого рюкзака не помещаются в новый");
                    var holder = from.c == "pack" ? null : src;
                    var bare = old.Copy(); bare.grid = new Grid(old.grid.w, old.grid.h); bare.r = 0;
                    if (holder != null)
                    {
                        holder.Take(it.uid);
                        if (!Squeeze(holder, bare, out x, out y, out r)) { holder.Place(it, it.x, it.y, it.r); return Res.Err("Старый рюкзак некуда положить"); }
                        holder.Place(bare, x, y, r);
                    }
                    else { if (!Squeeze(g, bare, out x, out y, out r)) return Res.Err("Старый рюкзак некуда положить"); g.Place(bare, x, y, r); }
                    it.fold = false; it.grid = g; equip["pack"] = it; return Res.Ok();
                }
                src.Take(it.uid); it.fold = false;
                if (old != null)
                {
                    var g = src; bool found;
                    if (src.Fits(old, it.x, it.y, 0)) { x = it.x; y = it.y; r = 0; found = true; } else found = src.FindSpot(old, out x, out y, out r);
                    if (!found) foreach (var b in Bags()) if (b.FindSpot(old, out x, out y, out r)) { g = b; found = true; break; }
                    if (!found) { src.Place(it, it.x, it.y, it.r); return Res.Err("Снятое некуда положить"); }
                    g.Place(old, x, y, r);
                }
                equip[to.slot] = it; return Res.Ok();
            }

            var dst = GridOf(to.c, loot);
            if (dst == null) return Res.Err("Нет рюкзака");
            if (d.cat == "pack" && it.grid.items.Count > 0) return Res.Err("Сначала разберите рюкзак");
            if (fe && from.slot == "pack" && to.c == "pack") return Res.Err("Рюкзак сам в себя не влезет");
            if (d.cat == "pack" && dst == it.grid) return Res.Err("Рюкзак сам в себя не влезет");
            void Detach() { if (fe) equip[from.slot] = null; else src.Take(it.uid); }

            // Подобранное сначала расходится по начатым стопкам в карманах и рюкзаке, где бы они ни лежали
            if (!fe && Bag(to.c) && (from.c == "loot" || (to.x < 0 && !Bag(from.c))) && d.stack > 1)
            {
                int was = it.n; if (Inv.TopUp(Bags(), it)) { src.Take(it.uid); return Res.Ok(); }
                if (it.n < was && (to.x < 0 ? !dst.HasSpot(it) : !dst.Fits(it, to.x, to.y, to.r))) return Res.Ok(); // остаток не поместился и лежит, где лежал
            }
            if (to.x < 0)
            { // автоматическое место
                int n0 = it.n; var probe = fe ? it : it.Copy();
                if (d.cat == "pack" && src != dst && !dst.HasSpot(it) && it.CanFold) { probe.fold = true; if (!dst.HasSpot(probe)) { probe.fold = false; return Res.Err("Нет места"); } if (fe) equip[from.slot] = null; else src.Take(it.uid); dst.Add(probe); return Res.Ok(); }
                if (!dst.HasSpot(it) && !dst.items.Any(o => o.id == it.id && o.n < d.stack && o != it)) return Res.Err("Нет места");
                if (src == dst) return Res.Ok();
                if (fe) { equip[from.slot] = null; dst.Add(probe); return Res.Ok(); }
                if (dst.Add(probe)) src.Take(it.uid); else { it.n = probe.n; if (it.n == n0) return Res.Err("Нет места"); }
                return Res.Ok();
            }
            var target = dst.At(to.x, to.y);
            if (target != null && target != it && target.id == it.id && d.stack > 1)
            {
                int k = Math.Min(d.stack - target.n, it.n);
                if (k > 0) { target.n += k; it.n -= k; if (it.n <= 0) Detach(); return Res.Ok(); }
                if (it.n == target.n) return Res.Err("Стопка полная");
            }
            if (!dst.Fits(it, to.x, to.y, to.r)) return Swap(from, to, it, src, dst, false);
            Detach(); dst.Place(it, to.x, to.y, to.r); return Res.Ok();
        }
        static bool Bag(string c) => c == "pockets" || c == "pack";
        /// <summary>Ищет место рюкзаку: как есть, а если тесно, то свёрнутому.</summary>
        static bool Squeeze(Grid g, Item pack, out int x, out int y, out int r)
        {
            if (g.FindSpot(pack, out x, out y, out r)) return true; if (!pack.CanFold) return false;
            pack.fold = true; if (g.FindSpot(pack, out x, out y, out r)) return true; pack.fold = false; return false;
        }
        /// <summary>Сворачивает пустой рюкзак в 1 × 2 клетки или разворачивает его обратно.</summary>
        public Res Fold(Loc from, Cont loot = null)
        {
            var g = GridOf(from.c, loot); var it = g?.Find(from.uid); if (it == null || it.hid) return Res.Err("Предмета уже нет");
            if (it.d.cat != "pack") return Res.Err("Свернуть можно только рюкзак"); if (it.grid.items.Count > 0) return Res.Err("Сначала разберите рюкзак");
            it.fold = !it.fold; if (it.fold || g.Fits(it, it.x, it.y, it.r)) return Res.Ok();
            if (!g.FindSpot(it, out int x, out int y, out int r)) { it.fold = true; return Res.Err("Нет места, чтобы развернуть рюкзак"); }
            it.x = x; it.y = y; it.r = r; return Res.Ok();
        }
        /// <summary>Поменяется ли предмет местами с теми, на которые его тащат. Ничего не двигает.</summary>
        public bool CanSwap(Loc from, Loc to, Cont loot = null)
        {
            bool fe = from.c == "equip"; var src = fe ? null : GridOf(from.c, loot); var dst = GridOf(to.c, loot); var it = fe ? equip[from.slot] : src?.Find(from.uid);
            if (it == null || dst == null || to.x < 0 || it.hid || (it.d.cat == "pack" && (it.grid.items.Count > 0 || dst == it.grid))) return false;
            return Swap(from, to, it, src, dst, true).ok;
        }
        /// <summary>
        /// Обмен местами. Предмет ложится на выбранные клетки, а всё, что под ним лежало, уходит на освободившееся место:
        /// сначала с тем же взаимным расположением, потом как поместится, потом на ближайшие свободные клетки той же сетки.
        /// Обмен проходит целиком или не проходит.
        /// </summary>
        Res Swap(Loc from, Loc to, Item it, Grid src, Grid dst, bool dry)
        {
            var no = Res.Err("Не помещается"); int tw = to.r != 0 ? it.BH : it.BW, th = to.r != 0 ? it.BW : it.BH;
            if (to.x < 0 || to.y < 0 || to.x + tw > dst.w || to.y + th > dst.h) return no;
            var under = dst.Under(it, to.x, to.y, to.r); if (under.Count == 0) return no;
            if (under.Any(o => o.hid)) return Res.Err("Сначала осмотрите");
            if (src == null)
            { // с фигуры в сетку: меняется один предмет, который подходит в тот же слот
                var o = under[0]; if (under.Count > 1) return no;
                var bad = CheckSlot(from.slot, o); if (bad != null) return bad;
                if (dry) return Res.Ok();
                dst.Take(o.uid); dst.Place(it, to.x, to.y, to.r); o.r = 0; o.fold = false; equip[from.slot] = o; return Res.Ok();
            }
            if (under.Any(o => o.grid != null && (o.grid == src || o.grid.items.Count > 0))) return Res.Err("Сначала разберите рюкзак");
            var moved = under.Append(it).Select(o => (o, o.x, o.y, o.r)).ToList(); List<Item> a = src.items, b = dst.items;
            int fx = it.x, fy = it.y, fw = it.W, fh = it.H; bool ok = true;
            src.items = new List<Item>(a); if (src != dst) dst.items = new List<Item>(b);
            src.Take(it.uid); foreach (var o in under) dst.Take(o.uid); dst.Place(it, to.x, to.y, to.r);
            var rest = under.OrderByDescending(o => o.W * o.H).ToList();
            for (int i = 0; i < rest.Count; i++) { var o = rest[i]; int x = fx + o.x - to.x, y = fy + o.y - to.y; if (x >= fx && y >= fy && x + o.W <= fx + fw && y + o.H <= fy + fh && src.Fits(o, x, y, o.r)) { src.Place(o, x, y, o.r); rest.RemoveAt(i--); } }
            foreach (var o in rest) if (!Near(src, o, fx, fy, fw, fh)) { ok = false; break; }
            if (ok && !dry) return Res.Ok();
            src.items = a; dst.items = b; foreach (var (o, x, y, r) in moved) { o.x = x; o.y = y; o.r = r; }
            return ok ? Res.Ok() : no;
        }
        /// <summary>Ставит предмет внутрь освободившегося прямоугольника, а если тесно, то на ближайшее к нему свободное место.</summary>
        static bool Near(Grid g, Item o, int fx, int fy, int fw, int fh)
        {
            int bx = -1, by = 0, br = 0; double best = double.PositiveInfinity;
            for (int k = 0, turns = o.BW == o.BH ? 1 : 2; k < turns; k++)
            {
                int r = k == 0 ? o.r : o.r != 0 ? 0 : 1, w = r != 0 ? o.BH : o.BW, h = r != 0 ? o.BW : o.BH;
                for (int y = 0; y + h <= g.h; y++) for (int x = 0; x + w <= g.w; x++)
                    {
                        bool inside = x >= fx && y >= fy && x + w <= fx + fw && y + h <= fy + fh; double q = inside ? (y - fy) * 0.01 + (x - fx) * 0.001 + k * 0.0001 : 10 + Math.Abs(x - fx) + Math.Abs(y - fy) + k * 0.5;
                        if (q < best && g.Fits(o, x, y, r)) { best = q; bx = x; by = y; br = r; }
                    }
            }
            if (bx < 0) return false; g.Place(o, bx, by, br); return true;
        }
        /// <summary>Раскладывает схрон заново в порядке, который прислал клиент.</summary>
        public Res SortStash(IEnumerable<string> order)
        {
            var list = order.Concat(stash.items.Select(o => o.uid)).Distinct().Select(stash.Find).Where(o => o != null).ToList(); var g = new Grid(stash.w, stash.h);
            foreach (var o in list) if (!g.Add(o.Copy())) return Res.Err("Не удалось разложить: слишком плотно");
            stash = g; return Res.Ok();
        }
        public Res Split(Loc from, Cont loot = null)
        {
            var g = GridOf(from.c, loot); var it = g?.Find(from.uid);
            if (it == null || it.n < 2) return Res.Err("Нечего делить");
            var half = new Item(it.id, it.n / 2); if (!g.FindSpot(half, out int x, out int y, out int r)) return Res.Err("Нет места");
            it.n -= half.n; g.Place(half, x, y, r); return Res.Ok();
        }
        /// <summary>Разряжает оружие в сумку: патроны из магазина не пропадают.</summary>
        public Res Unload(Item it)
        {
            if (it == null || it.mag == 0) return Res.Ok();
            int left = Inv.Give(Bags(), it.magId, it.mag); it.mag = left; if (left == 0) it.magId = null;
            return left > 0 ? Res.Err("Патроны не помещаются") : Res.Ok();
        }

        /* ---------- Торговля ---------- */
        public static double SellPrice(string trader, Item it) { var t = Data.traders[trader]; return !t.buys.Contains(it.d.cat) || it.d.price == 0 ? 0 : Math.Max(1, Math.Floor(it.d.price * t.buyRate)) + (it.mods != null ? it.mods.Sum(m => m == null ? 0 : Math.Floor(Data.items[m].price * t.buyRate)) : 0); }
        /// <summary>Сделка проходит целиком или не проходит.</summary>
        public Res Trade(string trader, List<(string id, int n)> buy, List<(string c, string uid, int n)> sell, string dest = "pack")
        {
            if (!Data.traders.TryGetValue(trader, out var t)) return Res.Err("Торговца нет на месте");
            var c = Clone(); double sum = 0;
            foreach (var s in sell)
            {
                var g = c.GridOf(s.c); var it = g?.Find(s.uid);
                if (it == null) return Res.Err("Предмета уже нет");
                if (it.grid != null && it.grid.items.Count > 0) return Res.Err("Сначала разберите рюкзак");
                double pr = SellPrice(trader, it); int n = Math.Min(it.n, s.n); if (n <= 0) return Res.Err("Предмета уже нет");
                if (pr == 0) return Res.Err($"{t.name} такое не берёт");
                if (it.mag > 0 && Inv.Give(c.stash, it.magId, it.mag) > 0) return Res.Err("Патроны из магазина не помещаются в схрон");
                sum += pr * n; it.n -= n; if (it.n <= 0) g.Take(it.uid);
            }
            double income = sum;
            foreach (var b in buy) { if (!t.stock.Any(x => x.id == b.id) || b.n <= 0) return Res.Err("Такого товара нет"); sum -= Data.items[b.id].price * b.n; }
            if (c.money + sum < 0) return Res.Err("Не хватает денег");
            // Купленное с собой уходит в схрон, только когда в карманах и рюкзаке нет места
            foreach (var b in buy) { int left = dest == "stash" ? b.n : Inv.Give(c.Bags(Data.items[b.id]), b.id, b.n); if (left > 0 && Inv.Give(new List<Grid> { c.stash }, b.id, left) > 0) return Res.Err("Покупки не помещаются"); }
            c.money += sum; c.earned += income; Assign(c);
            return new Res { ok = true, sum = sum };
        }
        /// <summary>Списанный комплект: защита от тупика, когда нет ни оружия, ни денег.</summary>
        public bool NeedsCharity() { bool armed = Armed("w1") || Armed("w2") || stash.items.Any(o => o.d.cat == "weapon") || Bags().Any(g => g.items.Any(o => o.d.cat == "weapon")); return !armed && money < 4000; }
        public Res Charity()
        {
            if (!NeedsCharity()) return Res.Err("Вам есть с чем идти");
            var g = Bags(); g.Add(stash);
            equip["w1"] = new Item("pm_1") { mag = 8, magId = "ammo9mm_1" }; equip["pack"] ??= new Item("pack_1"); equip["armor"] ??= new Item("combat_1");
            Inv.Give(g, "ammo9mm_1", 60); Inv.Give(g, "med_1", 2); return Res.Ok();
        }

        /* ---------- Крафт ---------- */
        public double EnergyNow(double now) => Math.Min(Data.energyMax, energy + (now - energyAt) / 1000 / Data.energyRegenS);
        List<Grid> CraftGrids() { var g = new List<Grid> { stash }; g.AddRange(Bags()); return g; }
        /// <summary>Сколько ресурса качеством не ниже tier.</summary>
        public int ResCount(string b, int tier) => Inv.Count(CraftGrids(), o => o.d.@base == b && o.d.cat == "res" && o.d.tier >= tier);
        public double CraftCost(string key, int tier) => U.Round(Data.craftEnergy[tier] * (1 - Node(key, tier).mastery * 0.02));
        public Res Craft(string key, int tier, string b, double now = -1, Func<double> rnd = null)
        {
            if (now < 0) now = U.Now(); rnd ??= new Random().NextDouble;
            if (!Data.recipes.TryGetValue(key, out var r) || r.@out[tier] == null || !r.@out[tier].Contains(b)) return Res.Err("Нет такого рецепта");
            var nd = Node(key, tier); double cost = CraftCost(key, tier);
            if (bench < tier) return Res.Err($"Нужен верстак {tier} уровня");
            if (!nd.open) return Res.Err($"Нужен узел «{Data.classes[key]}: {Data.tiers[tier].name}» на доске ремесла");
            if (EnergyNow(now) < cost) return Res.Err("Не хватает энергии");
            if (r.inputs.Any(i => ResCount(i.@base, tier) < i.need)) return Res.Err("Не хватает ресурсов");
            string id = b + "_" + tier; var item = new Item(id); var g = CraftGrids().FirstOrDefault(x => x.HasSpot(item));
            if (g == null) return Res.Err("Готовое изделие некуда положить");
            int back = 0;
            foreach (var (bs, need) in r.inputs)
            {
                int left = need; for (int t = tier; t <= 5 && left > 0; t++) left = Inv.Consume(CraftGrids(), bs + "_" + t, left); // сначала самые дешёвые подходящие
                if (rnd() < nd.mastery * 0.03) { Inv.Give(stash, bs + "_" + tier, 1); back++; }
            }
            energy = EnergyNow(now) - cost; energyAt = now; g.Add(item);
            return new Res { ok = true, id = id, back = back, up = AddFame(key, tier, CRAFT_FAME[tier]) };
        }
        public int JunkCount(string id) => Inv.Count(CraftGrids(), o => o.id == id);
        public Res UpgradeBench()
        {
            if (!Data.bench.TryGetValue(bench + 1, out var u)) return Res.Err("Верстак лучше уже не станет");
            if (money < u.money) return Res.Err("Не хватает денег");
            if (u.items.Any(i => JunkCount(i.id) < i.n)) return Res.Err("Не хватает деталей");
            money -= u.money; foreach (var (id, n) in u.items) Inv.Consume(CraftGrids(), id, n);
            bench++; return Res.Ok();
        }

        /* ---------- Наряды ---------- */
        public void RollOffers(Rng rng)
        {
            var pool = Data.questKeys.Where(q => !active.Any(a => a.id == q)).ToList();
            var o = rng.Shuffle(pool.Where(q => !done.ContainsKey(q))); o.AddRange(rng.Shuffle(pool.Where(q => done.ContainsKey(q)))); offer = o.Take(3).ToList();
        }
        public Res TakeQuest(string id)
        {
            if (!offer.Contains(id)) return Res.Err("Наряд уже закрыт");
            if (active.Count >= 3) return Res.Err("Не больше трёх нарядов сразу");
            offer.Remove(id); active.Add(new QuestState { id = id }); return Res.Ok();
        }
        public int QuestProgress(QuestState a) { var q = Data.quests[a.id]; return q.type == "bring" || q.type == "mark" ? Math.Min(q.n, Inv.Count(CraftGrids(), o => o.id == q.item)) : Math.Min(q.n, a.prog); }
        public Res TurnIn(string id)
        {
            var p = Clone(); var a = p.active.FirstOrDefault(x => x.id == id); var q = Data.quests[id];
            if (a == null) return Res.Err("Такого наряда у вас нет");
            if (p.QuestProgress(a) < q.n) return Res.Err("Наряд ещё не выполнен");
            if (q.item != null) Inv.Consume(p.CraftGrids(), q.item, q.n);
            p.active.Remove(a); p.done.TryGetValue(id, out int k); p.done[id] = k + 1; p.money += q.money;
            foreach (var (i, n) in q.items) if (Inv.Give(p.CraftGrids(), i, n) > 0) return Res.Err("Награда не помещается, освободите место в схроне");
            Assign(p); return new Res { ok = true, sum = q.money };
        }
        public Res DropQuest(string id) { active.RemoveAll(x => x.id == id); return Res.Ok(); }
    }
}
