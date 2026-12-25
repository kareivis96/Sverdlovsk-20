// Проверки ядра: карты, инвентарь, торговля, рейд целиком. Карты сверяются с браузерной версией по контрольным числам, движение нет: от первого лица оно другое.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using S20.Sim;

namespace S20.Tests
{
    public partial class SimTests
    {
        public static string Root = "Assets";
        const double TICK = GameServer.TICK;
        [OneTimeSetUp] public void Load() => Data.Load(File.ReadAllText(Path.Combine(Root, "Resources/data.json")));

        static bool[] Flood(MapData m, Pt a)
        { // достижимость заливкой по навигационной сетке
            var s = m.space; int n = s.nn, st = s.NearestFree(a.x, a.y); var seen = new bool[n * n]; var q = new Stack<int>(); q.Push(st); seen[st] = true;
            while (q.Count > 0) { int c = q.Pop(); foreach (int d in new[] { 1, -1, n, -n }) if (!seen[c + d] && s.nav[c + d] == 0) { seen[c + d] = true; q.Push(c + d); } }
            return seen;
        }
        static bool Reach(MapData m, bool[] seen, double x, double y) { int i = m.space.NearestFree(x, y); return i >= 0 && seen[i]; }
        static void CheckMap(MapData m, string name, double contShare)
        {
            var seen = Flood(m, m.start);
            foreach (var e in m.exits) Assert.IsTrue(Reach(m, seen, e.x, e.y), $"{name}: выход {e.name} недостижим");
            int bad = m.conts.Count(c => !Enumerable.Range(0, 8).Any(k => Reach(m, seen, c.x + Math.Cos(k * 0.785) * 1.3, c.y + Math.Sin(k * 0.785) * 1.3)));
            Assert.LessOrEqual(bad, m.conts.Count * contShare, $"{name}: недостижимых контейнеров {bad} из {m.conts.Count}");
            Assert.LessOrEqual(m.spawns.Count(s => !Reach(m, seen, s.x, s.y)), 3, $"{name}: запертые враги");
        }

        [Test] public void T00_Совпадение_с_браузерной_версией()
        {
            var f = J.Parse(File.ReadAllText(Path.Combine(Root, "Tests/Editor/js-fixture.json"))); var rng = new Rng(12345); var noise = new Noise(777);
            foreach (var v in f["rng"].arr) Assert.AreEqual(v.num, rng.F(), 0);
            for (int i = 0; i < 20; i++) Assert.AreEqual(f["noise"][i].num, noise.At(i * 1.37 - 9, i * 0.71 - 4), 1e-12);
            foreach (var e in f["maps"].arr)
            {
                int seed = e.I("seed"); var m = MapGen.GenerateRaid(seed); var room = new RaidRoom(MapGen.GenerateRaid(seed)); var pl = room.AddPlayer("a", Profile.Create(0)); string at = "seed " + seed + ": ";
                double Sum<T>(List<T> l, Func<T, double> g) { double s = 0; for (int i = 0; i < l.Count; i++) s += g(l[i]) * (i % 97 + 1); return s; }
                Assert.AreEqual(e.S("areas"), string.Join("|", m.areas.Select(a => a.key + a.garrison)), at + "области"); Assert.AreEqual(e.S("kinds"), string.Join(",", m.props.Take(400).Select(p => p.t)), at + "объекты");
                var nums = new List<double>(); void XY<T>(List<T> l, Func<T, double> x, Func<T, double> y) { nums.Add(l.Count); nums.Add(Sum(l, x)); nums.Add(Sum(l, y)); }
                XY(m.props, o => o.x, o => o.y); nums.Add(Sum(m.props, o => o.rot)); nums.Add(Sum(m.props, o => o.s)); nums.Add(Sum(m.props, o => o.v)); XY(m.walls, o => o.x, o => o.y); nums.Add(Sum(m.walls, o => o.len + o.y0 + o.h)); XY(m.conts, o => o.x, o => o.y); nums.Add(Sum(m.conts, o => o.rot + o.tier));
                XY(m.spawns, o => o.x, o => o.y); nums.Add(Sum(m.spawns, o => o.roam)); XY(m.lights, o => o.x, o => o.y); nums.Add(Sum(m.lights, o => o.flick + o.i)); XY(m.anoms, o => o.x, o => o.y); XY(m.arts, o => o.x, o => o.y); nums.Add(Sum(m.arts, o => o.tier)); XY(m.exits, o => o.x, o => o.y);
                nums.AddRange(new[] { m.start.x, m.start.y, m.hub.x, m.hub.y, m.space.nav.Sum(v => (double)v), m.space.cols.Count });
                for (int i = 0; i < nums.Count; i++) Assert.AreEqual(e["nums"][i].num, nums[i], 1e-5, at + "число " + i);
                Assert.AreEqual(e.S("weather"), m.weather); Assert.AreEqual(e.S("infected"), m.infected); Assert.AreEqual(e.S("rules"), string.Join("|", m.exits.Select(x => x.area + ":" + (x.rule ?? "null"))));
                Assert.AreEqual(e.S("loot"), string.Join("|", room.conts.Take(40).Select(c => c.type + ":" + string.Join(",", c.grid.items.Where(i => i.d.cat != "mod").Select(i => i.id + "*" + i.n)))), at + "добыча"); Assert.AreEqual(e.S("foes"), string.Join("|", room.npcs.Select(n => n.type + n.gunId)), at + "враги");
            }
        }
        /// <summary>Переносит игрока на землю в точке.</summary>
        public static void Place(Room room, Player me, double x, double y) { me.x = x; me.y = y; room.space.Resolve(me, 0.42); room.Drop(me); me.vx = me.vy = 0; }
        /// <summary>Поворачивает взгляд игрока на точку.</summary>
        public static void LookAt(Player me, double x, double y, double z) { me.yaw = me.input.yaw = Math.Atan2(y - me.y, x - me.x); var e = me.Eye; me.pitch = me.input.pitch = Math.Atan2(z - e.z, U.Dist(e.x, e.y, x, y)); }
        [Test] public void T01_Одинаковый_seed_даёт_одинаковую_карту()
        {
            string S(MapData m) => string.Join(";", m.props.Select(p => p.t + p.x + p.y + p.rot)) + string.Join(";", m.exits.Select(p => p.name + p.x + p.rule)) + string.Join(";", m.conts.Select(p => p.type + p.x + p.tier));
            Assert.AreEqual(S(MapGen.GenerateRaid(77)), S(MapGen.GenerateRaid(77))); Assert.AreEqual(S(MapGen.GenerateVillage(77)), S(MapGen.GenerateVillage(77)));
        }
        [Test] public void T02_25_карт_области_выходы_заражение_достижимость()
        {
            for (int k = 1; k <= 25; k++)
            {
                var m = MapGen.GenerateRaid(k * 101); string at = "seed " + k * 101; Assert.AreEqual(4, m.areas.Count); Assert.AreEqual(1, m.areas.Count(a => a.infected)); Assert.AreEqual(4, m.exits.Count); Assert.AreEqual(1, m.exits.Count(e => e.rule == "nopack"));
                var na = m.exits.Where(e => e.rule == "noarmor").ToList(); Assert.AreEqual(1, na.Count); Assert.IsFalse(na[0].infected); CheckMap(m, at, 0.04); Assert.Greater(m.areas.Min(a => U.Dist(a, m.start) - a.r), 20, at + ": старт внутри области");
            }
        }
        [Test] public void T02б_25_деревень_проходимы()
        {
            for (int k = 1; k <= 25; k++) { var m = MapGen.GenerateVillage(k * 37); Assert.AreEqual(3, m.exits.Count); CheckMap(m, "деревня " + k * 37, 0.05); Assert.Greater(U.Dist(m.areas[0], m.start) - m.areas[0].r, 5); Assert.IsTrue(m.spawns.All(s => s.type == "scrapper")); Assert.GreaterOrEqual(m.spawns.Count, 9); }
        }
        [Test] public void T03_Инвентарь_рюкзак_не_прячется_в_рюкзак()
        {
            var p = Profile.Create(); var sv = new Item("sv98_5"); Assert.AreEqual((5, 2), (sv.W, sv.H)); int before = p.equip["pack"].grid.items.Count; Assert.Greater(before, 0);
            Assert.IsFalse(p.Move(new Loc { c = "equip", slot = "pack" }, new Loc { c = "stash" }).ok); Inv.Give(p.stash, "pack_3"); var big = p.stash.items.Find(o => o.id == "pack_3");
            Assert.IsTrue(p.Move(new Loc { c = "stash", uid = big.uid }, new Loc { c = "equip", slot = "pack" }).ok); Assert.AreEqual("pack_3", p.equip["pack"].id); Assert.AreEqual(before, p.equip["pack"].grid.items.Count); Assert.IsTrue(p.stash.items.Any(o => o.id == "pack_1"));
        }
        [Test] public void T04_Надеть_можно_любой_уровень_а_собрать_по_узлам()
        {
            var p = Profile.Create(); foreach (var (id, slot) in new[] { ("ak74_5", "w1"), ("combat_5", "armor"), ("science_4", "armor") }) { Inv.Give(p.stash, id); var it = p.stash.items.Find(o => o.id == id); Assert.IsTrue(p.Move(L("stash", it), new Loc { c = "equip", slot = slot }).ok, id); Assert.AreSame(it, p.equip[slot]); }
            Assert.IsTrue(p.Node("pistol", 1).open); Assert.IsFalse(p.Node("pistol", 2).open); var u = p.AddFame("pistol", 1, 120); Assert.AreEqual("open", u?.kind); Assert.AreEqual(2, u.tier); Assert.IsTrue(p.Node("pistol", 2).open); Assert.IsNull(p.AddFame("smg", 3, 50), "закрытый узел не растёт");
        }
        static readonly List<(string, string, int)> NoSell = new List<(string, string, int)>(); static readonly List<(string, int)> NoBuy = new List<(string, int)>();
        [Test] public void T05_Сделка_целиком_или_никак()
        {
            var p = Profile.Create(); double m = p.money; Assert.IsFalse(p.Trade("raya", new List<(string, int)> { ("sks_1", 2) }, NoSell, "stash").ok); Assert.AreEqual(m, p.money);
            Assert.IsTrue(p.Trade("raya", new List<(string, int)> { ("ammo9mm_1", 60) }, NoSell).ok); Assert.AreEqual(m - 60 * Data.items["ammo9mm_1"].price, p.money);
            var a = p.stash.items.Find(o => o.id == "aks74u_1"); var r = p.Trade("raya", NoBuy, new List<(string, string, int)> { ("stash", a.uid, 1) }, "stash"); Assert.IsTrue(r.ok); Assert.AreEqual(Data.items["aks74u_1"].price / 2, r.sum);
            Assert.IsFalse(p.Trade("raya", new List<(string, int)> { ("ak74_3", 1) }, NoSell).ok);
        }
        [Test] public void T06_Крафт_ресурсы_энергия_верстак_узел()
        {
            var p = Profile.Create(); p.stash.items.Clear(); double now = p.energyAt; Inv.Give(p.stash, "weapon_comp_1", 1); Inv.Give(p.stash, "oil_3", 1); Inv.Give(p.stash, "parts_pistol_2", 2);
            var r = p.Craft("pistol", 1, "pm", now); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual(110, p.EnergyNow(now)); Assert.AreEqual(114, p.EnergyNow(now + 60000)); Assert.IsFalse(p.Craft("pistol", 2, "glock", now).ok);
            foreach (var k in Data.recipes) for (int t = 1; t < 6; t++) foreach (var b in k.Value.@out[t]) Assert.IsTrue(Data.items.ContainsKey(b + "_" + t));
        }
        [Test] public void T07_Награда_не_пропадает_если_схрон_забит()
        {
            var p = Profile.Create(); p.active = new List<QuestState> { new QuestState { id = "dogs", prog = 8 } }; double m = p.money; foreach (var g in p.Bags().Append(p.stash)) { g.items.Clear(); while (Inv.Give(g, "bread") == 0) { } }
            Assert.IsFalse(p.TurnIn("dogs").ok); Assert.AreEqual(m, p.money); Assert.AreEqual(1, p.active.Count); p.stash.items.Clear(); Assert.IsTrue(p.TurnIn("dogs").ok); Assert.AreEqual(m + 3200, p.money); Assert.AreEqual(0, p.active.Count); Assert.AreEqual(2, Inv.Count(new[] { p.stash }, o => o.id == "stew"));
        }
        [Test] public void T08_Патроны_из_проданного_ствола_не_пропадают()
        {
            var p = Profile.Create(); var gun = new Item("pm_1") { mag = 8, magId = "ammo9mm_1" }; p.pockets.items.Clear(); p.pockets.Place(gun, 0, 0); while (Inv.Give(p.stash, "nails") == 0) { } while (Inv.Give(p.stash, "bread") == 0) { }
            Assert.IsFalse(p.Trade("raya", NoBuy, new List<(string, string, int)> { ("pockets", gun.uid, 1) }).ok); Assert.AreEqual(1, p.pockets.items.Count);
        }
        [Test] public void T09_Бот_проходит_рейд_погибает_и_выходит()
        {
            foreach (bool village in new[] { false, true })
            {
                var g = new GameServer(new MemoryStore()); if (village) g.raidMap = s0 => MapGen.GenerateVillage(s0); var s = g.Join("bot"); Assert.IsTrue(g.Command("bot", new Cmd { t = "raid", seed = 4242 }).ok);
                var room = (RaidRoom)s.room; var me = s.me; double maxMs = 0; var w = new System.Diagnostics.Stopwatch(); var foe = room.npcs.First(n => n.gun != null); Place(room, me, foe.x - 7, foe.y);
                for (int i = 0; i < 60 * 40; i++)
                {
                    Npc near = null; double bd = 40; var eye = me.Eye; foreach (var n in room.npcs) { double d = U.Dist(n, me); if (!n.dead && d < bd && room.space.Clear(eye.x, eye.y, eye.z, n.x, n.y, n.Chest)) { bd = d; near = n; } }
                    me.hp = 100; if (i % 600 == 0) Inv.Give(s.profile.equip["pack"].grid, "ammo9mm_1", 30); var q = g.Input("bot"); if (near != null) LookAt(me, near.x, near.y, near.Chest); else { q.yaw = me.yaw + 0.02; q.pitch = 0; } q.fire = near != null; q.mx = 0; q.my = near != null ? 0 : 1; q.sprint = false;
                    w.Restart(); g.Tick(TICK); if (i > 5) maxMs = Math.Max(maxMs, w.Elapsed.TotalMilliseconds);
                }
                Assert.Greater(me.run.kills, 0, "бот никого не убил"); Assert.IsTrue(room.npcs.Any(n => n.fireT < 60 && n.fireT != 9), "враги не стреляли"); Assert.Less(maxMs, 60, "слишком долгий шаг"); Assert.IsTrue(room.conts.Any(c => c.type == "body"));
                var inp = g.Input("bot"); inp.fire = false; inp.mx = inp.my = 0; foreach (var n in room.npcs) n.dead = true; room.anoms.Clear();
                // Обычный выход закрыт до пяти минут, выход со штрафом пускает сразу
                var plain = room.exits.Find(e => e.rule == null); if (plain.infected) s.profile.equip["armor"] = new Item("science_1"); Place(room, me, plain.x, plain.y); g.Tick(TICK); Assert.Less(room.t, RaidRoom.EXIT_OPEN); Assert.AreEqual("closed", me.exit.block);
                var ex = room.exits.Find(e => e.rule == "nopack"); Place(room, me, ex.x, ex.y); if (ex.infected) s.profile.equip["armor"] = new Item("science_1"); g.Tick(TICK); g.Tick(TICK); Assert.AreEqual("nopack", me.exit.block);
                Assert.IsTrue(g.Command("bot", new Cmd { t = "drop", from = new Loc { c = "equip", slot = "pack" } }).ok); room.conts.Clear(); g.Tick(TICK); Assert.IsTrue(g.Command("bot", new Cmd { t = "interact" }).ok); for (int i = 0; i < 60 * 7 && me.summary == null; i++) { me.hp = 100; g.Tick(TICK); }
                Assert.AreEqual("out", me.summary?.result); Assert.IsTrue(g.Command("bot", new Cmd { t = "leave" }).ok); Assert.AreEqual("bar", s.room.kind);
                // Смерть: снаряжение теряется
                g.Command("bot", new Cmd { t = "raid", seed = 5 }); s.room.Damage(s.me, 9999, new Hurt { kind = "burn" }); Assert.AreEqual("dead", s.me.summary.result); Assert.IsTrue(s.profile.equip.Values.All(x => x == null)); Assert.AreEqual(0, s.profile.pockets.items.Count); Assert.Greater(s.profile.stash.items.Count, 0);
            }
        }
        static Loc L(string c, Item it) => new Loc { c = c, uid = it.uid }; static Loc At(string c, int x, int y, int r = 0) => new Loc { c = c, x = x, y = y, r = r };
        [Test] public void T13_Обмен_местами_при_перетаскивании()
        {
            var p = Profile.Create(); p.stash.items.Clear(); var pk = p.equip["pack"].grid; pk.items.Clear();
            // Предмет 2×2 на четыре по одной клетке: из схрона в рюкзак
            var big = new Item("motor"); Assert.AreEqual((2, 2), (big.W, big.H)); p.stash.Place(big, 4, 6); var small = new[] { "med_1", "bread", "stew", "kvass" }.Select(id => new Item(id)).ToArray(); for (int i = 0; i < 4; i++) pk.Place(small[i], 1 + i % 2, 1 + i / 2);
            Assert.IsTrue(p.CanSwap(L("stash", big), At("pack", 1, 1))); Assert.AreEqual((4, 6), (big.x, big.y)); Assert.AreEqual(4, pk.items.Count);
            Assert.IsTrue(p.Move(L("stash", big), At("pack", 1, 1)).ok); Assert.AreSame(big, pk.At(2, 2)); Assert.AreEqual(1, pk.items.Count); for (int i = 0; i < 4; i++) Assert.AreSame(small[i], p.stash.At(4 + i % 2, 6 + i / 2), "расположение сохраняется");
            // И обратно: одна клетка на предмет 2×2, он уходит на ближайшее свободное место
            Assert.IsTrue(p.Move(L("stash", small[0]), At("pack", 1, 1)).ok); Assert.AreSame(small[0], pk.At(1, 1)); Assert.IsNotNull(p.stash.Find(big.uid));
            // Внутри одной сетки, разные размеры
            p.stash.items.Clear(); var gun = new Item("ak74_2"); var a = new Item("nails"); var b = new Item("tape"); p.stash.Place(gun, 0, 0); p.stash.Place(a, 5, 0); p.stash.Place(b, 6, 0);
            Assert.IsTrue(p.Move(L("stash", gun), At("stash", 5, 0)).ok); Assert.AreEqual((5, 0), (gun.x, gun.y)); Assert.AreEqual((0, 0), (a.x, a.y)); Assert.AreEqual((1, 0), (b.x, b.y));
            // Обмен невозможен: всё остаётся на местах
            p.pockets.items.Clear(); var c = new Item("bread"); p.pockets.Place(c, 0, 0); for (int i = 1; i < 8; i++) p.pockets.Place(new Item("nails", 5), i % 4, i / 4);
            Assert.IsFalse(p.Move(L("pockets", c), At("stash", 5, 0)).ok); Assert.AreSame(c, p.pockets.At(0, 0)); Assert.AreEqual((5, 0), (gun.x, gun.y)); Assert.AreEqual(3, p.stash.items.Count);
            // С фигуры на предмет в схроне: оружие меняется с оружием, с банкой нет
            var sks = new Item("sks_1"); p.stash.items.Clear(); p.stash.Place(sks, 0, 0); p.stash.Place(new Item("bread"), 6, 6); var worn = p.equip["w1"];
            Assert.IsFalse(p.Move(new Loc { c = "equip", slot = "w1" }, At("stash", 6, 6)).ok); Assert.IsTrue(p.Move(new Loc { c = "equip", slot = "w1" }, At("stash", 0, 0)).ok); Assert.AreSame(sks, p.equip["w1"]); Assert.AreSame(worn, p.stash.At(0, 0));
        }
        [Test] public void T14_Обмен_ничего_не_теряет_и_не_накладывает()
        {
            var r = new Rng(99); var ids = Data.itemList.Where(d => d.w * d.h <= 8 && d.cat != "pack").Select(d => d.id).ToList(); int swaps = 0;
            for (int k = 0; k < 60; k++)
            {
                var p = Profile.Create(); p.equip["pack"] = new Item("pack_4"); p.stash.items.Clear(); for (int i = 0; i < 40; i++) p.stash.Add(new Item(r.Pick(ids))); for (int i = 0; i < 14; i++) p.equip["pack"].grid.Add(new Item(r.Pick(ids)));
                string Bag() => string.Join(",", p.stash.items.Concat(p.equip["pack"].grid.items).Concat(p.pockets.items).GroupBy(o => o.id).OrderBy(g => g.Key).Select(g => g.Key + g.Sum(o => o.n))); string before = Bag();
                for (int i = 0; i < 40; i++)
                {
                    string c1 = r.PickOf("stash", "pack"), c2 = r.PickOf("stash", "pack"); Grid g1 = p.GridOf(c1), g2 = p.GridOf(c2); if (g1.items.Count == 0) continue; var it = r.Pick(g1.items); var to = At(c2, r.Int(0, g2.w - 1), r.Int(0, g2.h - 1), r.Int(0, 1));
                    bool free = g2.Fits(it, to.x, to.y, to.r), can = p.CanSwap(L(c1, it), to); var res = p.Move(L(c1, it), to); if (!free && can) { Assert.IsTrue(res.ok); swaps++; }
                    foreach (var g in new[] { g1, g2 }) foreach (var o in g.items) Assert.IsTrue(g.Fits(o, o.x, o.y, o.r), "наложение после обмена");
                }
                Assert.AreEqual(before, Bag());
            }
            Assert.Greater(swaps, 100);
        }
        [Test] public void T15_Подобранное_ложится_в_начатую_стопку()
        {
            var g = new GameServer(new MemoryStore()) { raidMap = s0 => MapGen.GenerateVillage(s0) }; var s = g.Join("a"); g.Command("a", new Cmd { t = "raid", seed = 11 }); var p = s.profile; var room = (RaidRoom)s.room; room.npcs.Clear(); var pk = p.equip["pack"].grid;
            p.pockets.items.Clear(); pk.items.Clear(); var stack = new Item("ammo545_1", 20); pk.Place(stack, 3, 2); var c = new Cont { id = 9999, type = "ground", x = s.me.x, y = s.me.y, grid = new Grid(8, 8), searched = true }; room.conts.Add(c); s.me.open = c;
            var it = new Item("ammo545_1", 30); c.grid.Add(it); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = L("loot", it), to = new Loc { c = "pockets" } }).ok); Assert.AreEqual(50, stack.n); Assert.AreEqual(0, p.pockets.items.Count); Assert.AreEqual(0, c.grid.items.Count);
            // Излишек занимает новую клетку там, куда тащили
            Assert.IsNull(s.me.open, "опустевшая куча закрывается"); s.me.open = c; room.conts.Add(c); it = new Item("ammo545_1", 30); c.grid.Add(it); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = L("loot", it), to = At("pockets", 2, 1) }).ok); Assert.AreEqual(60, stack.n); Assert.AreEqual(20, p.pockets.At(2, 1).n);
            Assert.AreEqual(0, Inv.Give(p.Bags(), "ammo545_1", 25)); Assert.AreEqual(45, p.pockets.At(2, 1).n); Assert.AreEqual(2, pk.items.Count + p.pockets.items.Count);
        }
        [Test] public void T16_Бинокль_из_старой_записи_возвращается_деньгами()
        {
            Assert.IsFalse(Data.items.ContainsKey("binoc_1")); Assert.IsFalse(Data.traders["luba"].stock.Any(x => x.id == "binoc_1")); var p = Profile.Create(); p.equip["w2"] = null; string old = SaveFormat.ToJson(p), one = "{\"id\":\"binoc_1\",\"n\":1,\"x\":0,\"y\":20,\"r\":0}";
            string with = old.Replace("\"stash\":[", "\"stash\":[" + one + ",").Replace("\"w2\":null", "\"w2\":" + one); Assert.AreEqual(old.Length + one.Length * 2 + 1 - 4, with.Length, "запись устроена иначе");
            var q = SaveFormat.FromJson(with); Assert.AreEqual(p.money + 5600, q.money); Assert.AreEqual(p.stash.items.Count, q.stash.items.Count); Assert.IsNull(q.equip["w2"]); Assert.AreEqual(p.money + 5600, SaveFormat.FromJson(SaveFormat.ToJson(q)).money, "второй раз не платят");
            // Прерванный рейд: бинокль был в руках и в ящике
            InDir(dir =>
            {
                string file = Path.Combine(dir, "a.raid.json"); var st = new FileStore(dir); var g = Busy(st, 4, out var s); s.me.active = "w2"; double money = s.profile.money; g.Command("a", new Cmd { t = "suspend" }); st.Flush(); string raid = File.ReadAllText(file); var m = System.Text.RegularExpressions.Regex.Match(raid, "\"w2\":(null|\\{[^}]*\\})"); Assert.IsTrue(m.Success);
                raid = raid.Substring(0, m.Index) + "\"w2\":" + one + raid.Substring(m.Index + m.Length); int at = raid.IndexOf("\"items\":[{", raid.IndexOf("\"conts\":")); Assert.Greater(at, 0); raid = raid.Insert(at + 9, one + ","); File.WriteAllText(file, raid);
                st = new FileStore(dir); var g2 = new GameServer(st); var again = g2.Join("a"); Assert.IsNotNull(again.raid); Assert.IsTrue(g2.Command("a", new Cmd { t = "resume" }).ok); Assert.AreEqual("raid", again.room.kind); Assert.IsNull(again.profile.equip["w2"]); Assert.AreEqual(money + 2800, again.profile.money); again.me.input.fire = true; for (int i = 0; i < 90; i++) g2.Tick(TICK); Assert.IsNull(again.me.summary); st.Flush();
            });
        }
        [Test] public void T17_Сохранение_и_загрузка_профиля()
        {
            var p = Profile.Create(); p.AddFame("pack", 1, 40); p.money = 4321.5; p.bench = 3; p.active.Add(new QuestState { id = "dogs", prog = 4 }); p.done["roll"] = 2; p.notes.Add(5); p.lost = new LostKit { gun = "ak74_2", armor = "combat_2" }; p.quick[2] = "stew"; p.kills = 17;
            Inv.Give(p.stash, "sv98_3"); p.stash.items.Last().r = 0; string dir = Path.Combine(Path.GetTempPath(), "s20-save-" + U.Uid());
            try
            {
                var st = new FileStore(dir); Assert.IsFalse(st.Has("me")); st.Save("me", p); st.Save("me", p); var q = new FileStore(dir).Load("me"); Assert.AreEqual(SaveFormat.ToJson(p), SaveFormat.ToJson(q)); Assert.AreEqual(p.equip["pack"].grid.items.Count, q.equip["pack"].grid.items.Count); Assert.AreEqual("ammo9mm_1", q.equip["w1"].magId);
                // Записи прошлых версий с веткой ношения открываются, узлы ремесла остаются
                var old = SaveFormat.FromJson(SaveFormat.ToJson(p).Replace("\"craft\":", "\"wear\":{\"assault:1\":200,\"combat:2\":15},\"craft\":")); Assert.AreEqual(SaveFormat.ToJson(p), SaveFormat.ToJson(old)); Assert.AreEqual(40, old.Node("pack", 1).fame);
                File.WriteAllText(Path.Combine(dir, "me.json"), "{\"v\":1,"); Assert.AreEqual(4321.5, new FileStore(dir).Load("me").money, "испорченный файл заменяется прошлой записью");
                var srv = new GameServer(new FileStore(dir)); var s = srv.Join("me"); Assert.AreEqual(4321.5, s.profile.money); Assert.IsTrue(srv.Command("me", new Cmd { t = "trade", trader = "luba", buy = new List<(string, int)> { ("bread", 1) }, dest = "stash" }).ok); Assert.AreEqual(s.profile.money, new FileStore(dir).Load("me").money);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
        /* ---------- Обыск, выход и свёрнутые рюкзаки ---------- */
        static GameServer Village(int seed, out Session s, out RaidRoom room) { var g = new GameServer(new MemoryStore()) { raidMap = s0 => MapGen.GenerateVillage(s0) }; s = g.Join("a"); Assert.IsTrue(g.Command("a", new Cmd { t = "raid", seed = seed }).ok); room = (RaidRoom)s.room; room.npcs.Clear(); room.anoms.Clear(); return g; }
        static Cont Box(RaidRoom room, Player me, params Item[] items) { var c = new Cont { id = 9999, type = "ground", name = "ящик", x = me.x + 1, y = me.y, grid = new Grid(6, 6), searched = true }; foreach (var it in items) c.grid.Add(it); room.conts.Add(c); me.open = c; return c; }
        [Test] public void T24_Вещь_применяется_прямо_из_ящика()
        {
            var g = Village(11, out var s, out var room); var me = s.me; var p = s.profile; foreach (var b in p.Bags()) b.items.RemoveAll(o => o.d.cat == "med" || o.d.cat == "food"); void Run(double sec) { for (int i = 0; i < sec * 60; i++) g.Tick(TICK); }
            var med = new Item("med_1", 2); var food = new Item("bread", 1); var c = Box(room, me, med, food); me.hp = 30; Cmd Use(Item it) => new Cmd { t = "use", from = L("loot", it) };
            Assert.IsTrue(g.Command("a", Use(med)).ok); Assert.IsFalse(g.Command("a", Use(food)).ok, "две вещи разом не применить"); Assert.AreEqual(2, med.n); int st = c.stamp; Run(Data.items["med_1"].use + 0.1); Assert.AreEqual(1, med.n); Assert.Greater(c.stamp, st); Assert.IsNotNull(me.heal); Run(3); Assert.Greater(me.hp, 31); Assert.AreEqual(0, Inv.Count(p.Bags(), o => o.id == "med_1"));
            Assert.IsTrue(g.Command("a", Use(food)).ok); Run(Data.items["bread"].use + 0.1); Assert.IsFalse(c.grid.items.Contains(food)); Assert.IsTrue(me.buffs.Any(b => b.id == "bread"));
            // Отошёл от ящика: аптечка осталась на месте. Переложил к себе на ходу: тратится та же стопка
            Assert.IsTrue(g.Command("a", Use(med)).ok); g.Command("a", new Cmd { t = "close" }); c.x += 9; Run(0.1); Assert.IsNull(me.use); Assert.AreEqual(1, med.n); c.x -= 9; me.open = c;
            Assert.IsTrue(g.Command("a", Use(med)).ok); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = L("loot", med), to = new Loc { c = "pockets" } }).ok); Run(Data.items["med_1"].use + 0.1); Assert.AreEqual(0, Inv.Count(p.Bags(), o => o.id == "med_1"));
            var hid = new Item("med_1") { hid = true }; c = Box(room, me, hid); Assert.IsFalse(g.Command("a", Use(hid)).ok, "неосмотренное применить нельзя");
        }
        [Test] public void T25_Выход_начинается_по_кнопке()
        {
            var g = Village(11, out var s, out var room); var me = s.me; var p = s.profile; room.conts.Clear(); var e = room.exits.Find(x => x.rule == "nopack"); void Run(double sec) { for (int i = 0; i < sec * 60; i++) { me.hp = 100; g.Tick(TICK); } } Res F() => g.Command("a", new Cmd { t = "interact" });
            Place(room, me, e.x, e.y); Run(0.1); Assert.AreEqual("nopack", me.exit.block); var no = F(); Assert.IsFalse(no.ok); StringAssert.Contains("без рюкзака", no.msg); p.equip["pack"] = null;
            Run(RaidRoom.EXIT_HOLD + 2); Assert.IsNull(me.summary, "сам по себе круг никого не выводит"); Assert.IsFalse(me.exit.on); Assert.AreEqual(0, me.exit.t);
            Assert.IsTrue(F().ok); Run(2); Assert.IsTrue(me.exit.on); Assert.AreEqual(2, me.exit.t, 0.05); Assert.IsTrue(F().ok); Run(RaidRoom.EXIT_HOLD); Assert.IsNull(me.summary, "второе нажатие отменяет выход");
            Assert.IsTrue(F().ok); Run(3); Place(room, me, e.x + e.r + 3, e.y); Run(0.1); Assert.IsNull(me.exit); Place(room, me, e.x, e.y); Run(RaidRoom.EXIT_HOLD); Assert.IsNull(me.summary, "шаг из круга сбрасывает отсчёт");
            Assert.IsTrue(F().ok); Run(3); p.equip["pack"] = new Item("pack_1"); Run(0.1); Assert.IsFalse(me.exit.on); p.equip["pack"] = null; Run(0.1); Assert.IsTrue(F().ok); Run(RaidRoom.EXIT_HOLD + 0.1); Assert.AreEqual("out", me.summary?.result);
        }
        [Test] public void T26_Пустой_рюкзак_сворачивается()
        {
            var p = Profile.Create(); p.stash.items.Clear(); var big = new Item("pack_5"); p.stash.Place(big, 0, 0); Assert.AreEqual((3, 4), (big.W, big.H)); Assert.IsTrue(p.Fold(L("stash", big)).ok); Assert.AreEqual((1, 2), (big.W, big.H)); Assert.IsTrue(p.Move(L("stash", big), At("stash", 4, 4, 1)).ok); Assert.AreEqual((2, 1), (big.W, big.H)); Assert.IsNull(p.stash.At(4, 5)); Assert.AreSame(big, p.stash.At(5, 4));
            // Разворачивается на месте, а если рядом тесно, то там, где поместится
            var bread = new Item("bread"); p.stash.Place(bread, 5, 5); Assert.IsTrue(p.Fold(L("stash", big)).ok); Assert.IsFalse(big.fold); foreach (var o in p.stash.items) Assert.IsTrue(p.stash.Fits(o, o.x, o.y, o.r)); Assert.IsTrue(p.Fold(L("stash", big)).ok);
            var q = SaveFormat.FromJson(SaveFormat.ToJson(p)); Assert.IsTrue(q.stash.items.Find(o => o.id == "pack_5").fold); Assert.AreEqual(SaveFormat.ToJson(p), SaveFormat.ToJson(q));
            // В карманах 4 × 2 он помещается только свёрнутым и обратно там не разворачивается
            p.pockets.items.Clear(); Assert.IsTrue(p.Move(L("stash", big), new Loc { c = "pockets" }).ok); big = p.pockets.items[0]; Assert.IsTrue(big.fold); Assert.IsFalse(p.Fold(L("pockets", big)).ok); Assert.IsTrue(big.fold);
            // Непустой не сворачивается, надетый разворачивается сам, снятый пустой при тесноте сворачивается сам
            var full = new Item("pack_2"); full.grid.Add(new Item("bread")); p.stash.items.Clear(); p.stash.Place(full, 0, 0); Assert.IsFalse(p.Fold(L("stash", full)).ok); Assert.IsFalse(p.Fold(L("stash", new Item("bread"))).ok);
            p.equip["pack"].grid.items.Clear(); for (int i = 2; i < 4; i++) for (int j = 0; j < 2; j++) p.pockets.Place(new Item("nails"), i, j); Assert.IsTrue(p.pockets.Take(big.uid) != null); p.pockets.Place(big, 0, 0, 0); Assert.IsTrue(p.Move(L("pockets", big), new Loc { c = "equip", slot = "pack" }).ok); Assert.AreSame(big, p.equip["pack"]); Assert.IsFalse(big.fold); var old = p.pockets.items.Single(o => o.d.cat == "pack"); Assert.AreEqual("pack_1", old.id); Assert.IsTrue(old.fold);
            p.pockets.items.Clear(); Assert.IsTrue(p.Move(new Loc { c = "equip", slot = "pack" }, new Loc { c = "pockets" }).ok); Assert.IsNull(p.equip["pack"]); Assert.IsTrue(p.pockets.items.Single().fold); p.stash.items.Clear(); Assert.IsTrue(p.Move(L("pockets", big), new Loc { c = "stash" }).ok); Assert.IsTrue(p.stash.items.Single().fold);
        }
        [Test] public void T27_Применение_можно_отменить()
        {
            var g = Village(11, out var s, out var room); var me = s.me; var it = new Item("med_2", 2); s.profile.pockets.items.Clear(); s.profile.pockets.Add(it); me.hp = 40;
            Assert.IsTrue(g.Command("a", new Cmd { t = "use", from = L("pockets", it) }).ok); for (int i = 0; i < 20; i++) g.Tick(TICK); Assert.IsNotNull(me.use); room.events.Clear();
            Assert.IsTrue(g.Command("a", new Cmd { t = "action", a = "cancel" }).ok); Assert.IsNull(me.use); Assert.IsTrue(room.events.Any(e => e.t == "unuse")); for (int i = 0; i < 60 * 6; i++) g.Tick(TICK); Assert.AreEqual(2, it.n, "аптечка цела"); Assert.AreEqual(40, me.hp, 1e-9); Assert.IsNull(me.heal);
            // Из ящика тоже
            var c = Box(room, me, new Item("med_2", 2)); it = c.grid.items[0]; Assert.IsTrue(g.Command("a", new Cmd { t = "use", from = L("loot", it) }).ok); g.Tick(TICK); g.Command("a", new Cmd { t = "action", a = "cancel" }); Assert.IsNull(me.use); Assert.AreEqual(2, it.n);
        }
        [Test] public void T28_Расходники_сначала_в_карманы()
        {
            var g = Village(11, out var s, out var room); var me = s.me; var p = s.profile; var pk = p.equip["pack"].grid; p.pockets.items.Clear(); pk.items.Clear(); Res Take(Item it) => g.Command("a", new Cmd { t = "move", from = L("loot", it), to = new Loc { c = "bags" } });
            var c = Box(room, me, new Item("med_1", 2), new Item("bread"), new Item("ammo545_1", 40), new Item("nails", 3), new Item("motor")); foreach (var it in c.grid.items.ToList()) Assert.IsTrue(Take(it).ok, it.id); Assert.AreEqual(0, c.grid.items.Count);
            CollectionAssert.AreEquivalent(new[] { "med_1", "bread", "ammo545_1" }, p.pockets.items.Select(o => o.id)); CollectionAssert.AreEquivalent(new[] { "nails", "motor" }, pk.items.Select(o => o.id));
            // Начатая стопка важнее кармана, а из полных карманов расходник идёт в рюкзак
            p.pockets.items.Clear(); pk.items.Clear(); pk.Place(new Item("med_1"), 0, 0); c = Box(room, me, new Item("med_1", 1)); Assert.IsTrue(Take(c.grid.items[0]).ok); Assert.AreEqual(2, pk.At(0, 0).n); Assert.AreEqual(0, p.pockets.items.Count);
            for (int i = 0; i < 8; i++) p.pockets.Place(new Item("tape"), i % 4, i / 4); c = Box(room, me, new Item("stew")); Assert.IsTrue(Take(c.grid.items[0]).ok); Assert.IsTrue(pk.items.Any(o => o.id == "stew"));
            // Остаток стопки, который не влез в карманы, не теряется и не застревает в ящике
            p.pockets.items.Clear(); pk.items.Clear(); int st = Data.items["ammo545_1"].stack; for (int i = 0; i < 7; i++) p.pockets.Place(new Item("tape"), i % 4, i / 4); p.pockets.Place(new Item("ammo545_1", st - 10), 3, 1); c = Box(room, me, new Item("ammo545_1", 30)); Assert.IsTrue(Take(c.grid.items[0]).ok); Assert.AreEqual(0, c.grid.items.Count); Assert.AreEqual(st, p.pockets.At(3, 1).n); Assert.AreEqual(20, pk.items.Single().n);
            // Покупка с собой: карманы, рюкзак и только потом схрон
            p = Profile.Create(); p.pockets.items.Clear(); p.equip["pack"].grid.items.Clear(); p.stash.items.Clear(); p.stash.Add(new Item("med_1")); p.money = 1e6; Assert.IsTrue(p.Trade("luba", new List<(string, int)> { ("med_1", 2), ("bread", 1) }, NoSell).ok); Assert.AreEqual(2, Inv.Count(new List<Grid> { p.pockets }, o => o.id == "med_1")); Assert.AreEqual(1, p.stash.items.Single().n);
        }
        /* ---------- Прерванный рейд ---------- */
        static void InDir(Action<string> fn) { string dir = Path.Combine(Path.GetTempPath(), "s20-raid-" + U.Uid()); fn(dir); Directory.Delete(dir, true); }
        /// <summary>Рейд, в котором уже многое случилось: бой, начатый обыск, рана, еда, наряд, брошенный рюкзак.</summary>
        static GameServer Busy(IStore st, int seed, out Session s)
        {
            var g = new GameServer(st); s = g.Join("a"); var mark = Data.quests.First(q => q.Value.type == "mark").Key; s.profile.active.Add(new QuestState { id = mark }); s.profile.lost = new LostKit { gun = "ak74_2", armor = "combat_2", pack = "pack_2" }; Assert.IsTrue(g.Command("a", new Cmd { t = "raid", seed = seed }).ok);
            var room = (RaidRoom)s.room; var me = s.me; foreach (var n in room.npcs.Take(6).ToList()) room.Damage(n, 9999, new Hurt { kind = "bullet", src = me }); Assert.AreEqual(6, me.run.kills);
            var c = room.conts.First(x => x.type != "body" && x.type != "art" && x.grid.items.Count >= 3 && !room.map.areas.Any(a => a.infected && U.Dist(a, x) < a.r + 10)); Place(room, me, c.x + 1, c.y); LookAt(me, c.x, c.y, room.ZOf(c) + 0.3); Assert.IsTrue(g.Command("a", new Cmd { t = "interact" }).open);
            foreach (var n in room.npcs) if (!n.dead && U.Dist(n, me) < 60) { n.x = room.map.size - n.x; n.y = room.map.size - n.y; room.Drop(n); } for (int i = 0; i < 32; i++) g.Tick(TICK); Assert.IsTrue(c.grid.items.Any(o => o.hid) && c.grid.items.Any(o => !o.hid), "обыск начат и не закончен");
            g.Command("a", new Cmd { t = "close" }); me.hp = 41.5; me.burn = 1; Inv.Give(me.p.Bags(), "med_1", 1); me.buffs.Add(new Buff { id = "bread", buff = Data.items["bread"].buff, t = 31, dur = Data.items["bread"].dur }); for (int i = 0; i < 40; i++) g.Tick(TICK); return g;
        }
        [Test] public void T19_Прерванный_рейд_продолжается_с_того_же_места()
        {
            foreach (int seed in new[] { 4, 77, 2024 }) InDir(dir =>
            {
                var g = Busy(new FileStore(dir), seed, out var s); var was = (RaidRoom)s.room; string before = was.Snapshot(s.me); g.Shutdown();
                var st = new FileStore(dir); var g2 = new GameServer(st); var q = g2.Join("a"); Assert.IsNotNull(q.raid, "рейд ждёт решения"); Assert.AreEqual("bar", q.room.kind); Assert.AreEqual(was.t, q.raid.t, 0.01); Assert.IsFalse(g2.Command("a", new Cmd { t = "raid" }).ok, "второй рейд не начать"); Assert.IsFalse(g2.Command("a", new Cmd { t = "trade", trader = "luba", buy = new List<(string, int)> { ("bread", 1) } }).ok);
                Assert.IsTrue(g2.Command("a", new Cmd { t = "resume" }).ok); var now = (RaidRoom)q.room; Assert.IsNull(q.raid); Assert.AreEqual(before, now.Snapshot(q.me), "всё состояние рейда совпадает"); Assert.AreEqual(s.profile.raids, q.profile.raids);
                Assert.AreEqual(6, now.npcs.Count(n => n.dead)); Assert.AreEqual(was.marks.Count, now.marks.Count); Assert.Greater(now.marks.Count, 0); Assert.IsTrue(was.exits.Select(e => e.name + e.rule).SequenceEqual(now.exits.Select(e => e.name + e.rule))); Assert.AreEqual(was.map.weather + was.map.infected, now.map.weather + now.map.infected);
                double t0 = now.t; now.npcs.RemoveAll(n => !n.dead); q.me.burn = 0; for (int i = 0; i < 60 * 8; i++) g2.Tick(TICK); Assert.Greater(now.t, t0 + 7.9); Assert.IsFalse(q.me.dead); // рейд идёт дальше и заканчивается как обычно
                foreach (var k in new[] { "armor", "pack" }) q.profile.equip[k] = null; var e0 = now.exits.First(e => e.rule != null); Place(now, q.me, e0.x, e0.y); now.conts.Clear(); g2.Tick(TICK); Assert.IsTrue(g2.Command("a", new Cmd { t = "interact" }).ok); for (int i = 0; i < 60 * 7; i++) g2.Tick(TICK); Assert.AreEqual("out", q.me.summary?.result); Assert.AreEqual(6, q.me.summary.kills);
                st.Flush(); var after = new GameServer(new FileStore(dir)).Join("a"); Assert.IsNull(after.raid, "законченный рейд не предлагается"); Assert.AreEqual(1, after.profile.outs);
            });
        }
        [Test] public void T20_Отказ_от_рейда_оставляет_без_вещей()
        {
            InDir(dir =>
            {
                var g = Busy(new FileStore(dir), 4, out var s); int stash = s.profile.stash.items.Count; double money = s.profile.money; string gun = s.profile.equip["w1"].id; g.Shutdown(); var st = new FileStore(dir); var g2 = new GameServer(st); var q = g2.Join("a"); Assert.IsTrue(g2.Command("a", new Cmd { t = "abandon" }).ok);
                void Naked(Session o) { Assert.IsNull(o.raid); Assert.AreEqual("bar", o.room.kind); Assert.IsTrue(Profile.SLOTS.All(k => o.profile.equip[k] == null), "слоты пусты"); Assert.AreEqual(0, o.profile.pockets.items.Count); Assert.AreEqual(stash, o.profile.stash.items.Count); Assert.AreEqual(money, o.profile.money); Assert.AreEqual(1, o.profile.deaths); Assert.AreEqual(1, o.profile.raids); Assert.AreEqual(6, o.profile.kills); Assert.AreEqual(gun, o.profile.lost.gun); Assert.AreEqual(100, o.me.hp); }
                Naked(q); Assert.IsFalse(g2.Command("a", new Cmd { t = "resume" }).ok); st.Flush(); Naked(new GameServer(new FileStore(dir)).Join("a")); Assert.IsTrue(g2.Command("a", new Cmd { t = "raid", seed = 5 }).ok, "можно идти в новый рейд"); st.Flush();
            });
        }
        [Test] public void T21_Запись_рейда_не_воскресает_и_не_ломает_игру()
        {
            InDir(dir =>
            {
                string file = Path.Combine(dir, "a.raid.json"); Session Again() => new GameServer(new FileStore(dir)).Join("a"); var st = new FileStore(dir); var g = Busy(st, 4, out var s); st.Flush(); Assert.IsTrue(File.Exists(file)); string old = File.ReadAllText(file);
                s.me.hp = 1; s.room.Damage(s.me, 500, new Hurt { kind = "anom" }); g.Tick(TICK); st.Flush(); Assert.IsFalse(File.Exists(file), "после смерти записи нет"); File.WriteAllText(file, old); var q = Again(); Assert.IsNull(q.raid, "старая запись не отменяет смерть"); Assert.IsNull(q.notice); Assert.IsNull(q.profile.equip["w1"]);
                foreach (var bad in new[] { "", "{", "{\"v\":1}", "[]", old.Substring(0, old.Length / 2), old.Replace($"\"v\":{RaidRoom.SNAP},\"seed\"", "\"v\":1,\"seed\"") }) { Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); File.WriteAllText(file, bad); q = Again(); Assert.IsNull(q.raid); Assert.IsNotNull(q.notice); Assert.AreEqual("ppsh_1", q.profile.equip["w1"].id, "снаряжение до рейда на месте"); Assert.AreEqual(0, q.profile.deaths); }
                Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); st = new FileStore(dir); var g2 = new GameServer(st) { raidMap = x => MapGen.GenerateRaid(x + 1) }; q = g2.Join("a"); var r = g2.Command("a", new Cmd { t = "resume" }); Assert.IsTrue(r.ok); Assert.IsNotNull(r.msg); Assert.AreEqual("bar", q.room.kind); Assert.AreEqual("ppsh_1", q.profile.equip["w1"].id); st.Flush(); Assert.IsNull(Again().raid);
                Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); st = new FileStore(dir); q = (g2 = new GameServer(st)).Join("a"); Assert.IsTrue(g2.Command("a", new Cmd { t = "reset" }).ok); Assert.IsNull(q.raid); Assert.AreEqual(0, q.profile.raids); st.Flush(); Assert.IsNull(Again().raid);
            });
        }
        [Test] public void T22_Рейд_пишется_сам_и_из_него_можно_выйти_в_меню()
        {
            InDir(dir =>
            {
                RaidInfo Disk(FileStore f) { f.Flush(); return new GameServer(new FileStore(dir)).Join("a").raid; } var st = new FileStore(dir); var g = new GameServer(st); var s = g.Join("a"); g.Command("a", new Cmd { t = "raid", seed = 4 }); Assert.AreEqual(0, Disk(st).t, 0.01, "запись есть с первой секунды"); ((RaidRoom)s.room).npcs.Clear();
                for (int i = 0; i < 60 * 12; i++) g.Tick(TICK); double t = Disk(st).t; Assert.Greater(t, s.room.t - 5.1, "потеряно не больше пяти секунд"); for (int i = 0; i < 70; i++) g.Tick(TICK); s.me.hp = 30; g.Tick(TICK); g.Tick(TICK); Assert.AreEqual(30, Disk(st).hp, 0.5, "рана записывается сразу");
                double x = s.me.x, at = s.room.t; Assert.IsTrue(g.Command("a", new Cmd { t = "suspend" }).ok); Assert.AreEqual("bar", s.room.kind); Assert.IsNotNull(s.raid); for (int i = 0; i < 60; i++) g.Tick(TICK); Assert.IsTrue(g.Command("a", new Cmd { t = "resume" }).ok); Assert.AreEqual(at, s.room.t, 0.01, "в меню время рейда стоит"); Assert.AreEqual(x, s.me.x, 0.01);
                Assert.IsTrue(g.Command("a", new Cmd { t = "leave" }).ok); Assert.IsNull(s.profile.equip["w1"]); Assert.IsNull(Disk(st));
            });
        }
        [Test] public void T23_Возврат_посреди_перестрелки_даёт_секунду()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); g.Command("a", new Cmd { t = "raid", seed = 4 }); var room = (RaidRoom)s.room; var n = room.npcs.First(q => q.gun != null); room.npcs.RemoveAll(q => q != n); var me = s.me; var A = room.map.areas.Find(q => !q.infected);
            var spot = A.spots.First(p => Enumerable.Range(0, 16).Any(k => room.space.Free(p.x + Math.Cos(k * .39) * 8, p.y + Math.Sin(k * .39) * 8, .6) && room.space.Sees(p.x, p.y, p.x + Math.Cos(k * .39) * 8, p.y + Math.Sin(k * .39) * 8))); double a = Enumerable.Range(0, 16).Select(k => k * .39).First(k => room.space.Free(spot.x + Math.Cos(k) * 8, spot.y + Math.Sin(k) * 8, .6) && room.space.Sees(spot.x, spot.y, spot.x + Math.Cos(k) * 8, spot.y + Math.Sin(k) * 8));
            Place(room, me, spot.x, spot.y); n.x = spot.x + Math.Cos(a) * 8; n.y = spot.y + Math.Sin(a) * 8; room.Drop(n); n.yaw = a + Math.PI; for (int i = 0; i < 600 && me.hp > 99; i++) g.Tick(TICK); Assert.Less(me.hp, 99, "враг ранил игрока"); Assert.AreSame(me, n.target); me.hp = 100;
            Assert.IsTrue(g.Command("a", new Cmd { t = "suspend" }).ok); Assert.IsTrue(g.Command("a", new Cmd { t = "resume" }).ok); var m = ((RaidRoom)s.room).npcs.Single(); Assert.AreSame(s.me, m.target, "враг помнит игрока"); Assert.IsNotNull(s.me.st); for (int i = 0; i < 57; i++) g.Tick(TICK); Assert.AreEqual(100, s.me.hp, 0.01, "первую секунду не стреляет"); for (int i = 0; i < 900 && s.me.hp > 99; i++) g.Tick(TICK); Assert.Less(s.me.hp, 99, "потом бой продолжается");
        }
        [Test] public void T18_Бар_проходим_и_все_места_работают()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); var bar = (BarRoom)s.room; var seen = Flood(bar.map, bar.map.start); Assert.AreEqual(10, bar.act.Count);
            foreach (var a in bar.act) { Assert.IsTrue(Reach(bar.map, seen, a.x, a.y), a.label); Place(bar, s.me, a.x, a.y); LookAt(s.me, a.At.x, a.At.y, 1.2); var n = g.Command("a", new Cmd { t = "interact" }).act; Assert.AreSame(a, n?.act, a.label); }
            Assert.AreEqual(3, Data.patrons.Count); Assert.IsFalse(g.Command("a", new Cmd { t = "drop", from = new Loc { c = "equip", slot = "w1" } }).ok);
        }
        [Test] public void T10_Заражение_убивает_без_костюма()
        {
            foreach (var suit in new[] { "combat_1", "science_1" })
            {
                var room = new RaidRoom(9); var p = Profile.Create(); p.equip["armor"] = new Item(suit); var me = room.AddPlayer("a", p); room.Enter(me); room.npcs.Clear(); room.anoms.Clear();
                var A = room.map.areas.Find(a => a.infected); double k = 6 / U.Dist(A, A.gate); Place(room, me, U.Lerp(A.gate.x, A.x, k), U.Lerp(A.gate.y, A.y, k)); for (int i = 0; i < 60 * 8; i++) room.Step(TICK); Assert.AreEqual(suit == "combat_1", me.dead, suit);
            }
        }
        [Test] public void T11_Комната_держит_двух_игроков()
        {
            var room = new RaidRoom(3); Player a = room.AddPlayer("a", Profile.Create()), b = room.AddPlayer("b", Profile.Create()); room.Enter(a); room.Enter(b); b.x += 3; a.input.my = 1; for (int i = 0; i < 60; i++) room.Step(TICK);
            Assert.Greater(U.Dist(a, b), 1); Assert.AreEqual(2, room.players.Count); Assert.Greater(Inv.Count(new[] { a.p.pockets }, _ => true), 0);
        }
        [Test] public void T12_Обыск_открывает_предметы_по_одному()
        {
            var g = new GameServer(new MemoryStore()) { raidMap = s0 => MapGen.GenerateVillage(s0) }; var s = g.Join("a"); g.Command("a", new Cmd { t = "raid", seed = 11 }); var room = (RaidRoom)s.room; room.npcs.Clear();
            var c = room.conts.First(x => x.grid.items.Count >= 2); Place(room, s.me, c.x + 1, c.y); LookAt(s.me, c.x, c.y, room.ZOf(c) + 0.3); Assert.IsTrue(g.Command("a", new Cmd { t = "interact" }).open); int total = s.me.open.grid.items.Count(o => o.hid); Assert.Greater(total, 0);
            string first = s.me.open.grid.items[0].uid; Assert.IsFalse(g.Command("a", new Cmd { t = "move", from = new Loc { c = "loot", uid = first }, to = new Loc { c = "pack" } }).ok);
            for (int i = 0; i < 60 * 0.42 * (total + 1); i++) { s.me.x = s.me.open?.x + 1 ?? s.me.x; g.Tick(TICK); } Assert.IsTrue(c.searched); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = new Loc { c = "loot", uid = first }, to = new Loc { c = "pack" } }).ok);
        }
    }
}
