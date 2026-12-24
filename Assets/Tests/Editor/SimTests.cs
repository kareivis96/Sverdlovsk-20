// Те же 12 проверок ядра, что в браузерной версии, и сверка карт с ней по контрольным числам.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using S20.Sim;

namespace S20.Tests
{
    public class SimTests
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
                Assert.AreEqual(e.S("loot"), string.Join("|", room.conts.Take(40).Select(c => c.type + ":" + string.Join(",", c.grid.items.Select(i => i.id + "*" + i.n)))), at + "добыча"); Assert.AreEqual(e.S("foes"), string.Join("|", room.npcs.Select(n => n.type + n.gunId)), at + "враги");
                room.npcs.Clear(); room.anoms.Clear(); int k = 0;
                for (int t = 0; t < 420; t++)
                {
                    var i = pl.input; i.yaw = Math.Atan2(240 - pl.y, 240 - pl.x) + Math.Sin(t / 40.0) * 0.6; i.mx = t > 200 && t < 280 ? 1 : 0; i.my = 1; i.sprint = t > 60 && t < 190; if (t == 120 || t == 300) room.StartRoll(pl);
                    room.Step(1.0 / 60); if (t % 20 == 19) foreach (double v in new[] { pl.x, pl.y, pl.stam, pl.face }) Assert.AreEqual(e["path"][k++].num, v, 1e-6, at + "движение, шаг " + t);
                }
            }
        }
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
        [Test] public void T04_Тир_открывается_узлом_предыдущего()
        {
            var p = Profile.Create(); Inv.Give(p.stash, "ak74_2"); var g = p.stash.items.Find(o => o.id == "ak74_2"); Res Wear() => p.Move(new Loc { c = "stash", uid = g.uid }, new Loc { c = "equip", slot = "w1" });
            Assert.IsFalse(Wear().ok); p.AddFame("wear", "assault", 1, 140); Assert.IsTrue(Wear().ok);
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
                var room = (RaidRoom)s.room; var me = s.me; double maxMs = 0; var w = new System.Diagnostics.Stopwatch(); var foe = room.npcs.First(n => n.gun != null); me.x = foe.x - 7; me.y = foe.y; room.space.Resolve(me, 0.42);
                for (int i = 0; i < 60 * 40; i++)
                {
                    Npc near = null; double bd = 40; foreach (var n in room.npcs) { double d = U.Dist(n, me); if (!n.dead && d < bd && room.space.Sees(me.x, me.y, n.x, n.y)) { bd = d; near = n; } }
                    me.hp = 100; if (i % 600 == 0) Inv.Give(s.profile.equip["pack"].grid, "ammo9mm_1", 30); var q = g.Input("bot"); q.yaw = near != null ? Math.Atan2(near.y - me.y, near.x - me.x) : me.yaw + 0.02; q.fire = near != null; q.mx = 0; q.my = near != null ? 0 : 1; q.sprint = false;
                    w.Restart(); g.Tick(TICK); if (i > 5) maxMs = Math.Max(maxMs, w.Elapsed.TotalMilliseconds);
                }
                Assert.Greater(me.run.kills, 0, "бот никого не убил"); Assert.IsTrue(room.npcs.Any(n => n.fireT < 60 && n.fireT != 9), "враги не стреляли"); Assert.Less(maxMs, 60, "слишком долгий шаг"); Assert.IsTrue(room.conts.Any(c => c.type == "body"));
                var inp = g.Input("bot"); inp.fire = false; inp.mx = inp.my = 0; foreach (var n in room.npcs) n.dead = true; room.anoms.Clear();
                // Обычный выход закрыт до пяти минут, выход со штрафом пускает сразу
                var plain = room.exits.Find(e => e.rule == null); if (plain.infected) s.profile.equip["armor"] = new Item("science_1"); me.x = plain.x; me.y = plain.y; g.Tick(TICK); Assert.Less(room.t, RaidRoom.EXIT_OPEN); Assert.AreEqual("closed", me.exit.block);
                var ex = room.exits.Find(e => e.rule == "nopack"); me.x = ex.x; me.y = ex.y; if (ex.infected) s.profile.equip["armor"] = new Item("science_1"); g.Tick(TICK); g.Tick(TICK); Assert.AreEqual("nopack", me.exit.block);
                Assert.IsTrue(g.Command("bot", new Cmd { t = "drop", from = new Loc { c = "equip", slot = "pack" } }).ok); for (int i = 0; i < 60 * 7 && me.summary == null; i++) { me.hp = 100; g.Tick(TICK); }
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
            room.conts.Add(c); it = new Item("ammo545_1", 30); c.grid.Add(it); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = L("loot", it), to = At("pockets", 2, 1) }).ok); Assert.AreEqual(60, stack.n); Assert.AreEqual(20, p.pockets.At(2, 1).n);
            Assert.AreEqual(0, Inv.Give(p.Bags(), "ammo545_1", 25)); Assert.AreEqual(45, p.pockets.At(2, 1).n); Assert.AreEqual(2, pk.items.Count + p.pockets.items.Count);
        }
        [Test] public void T16_Бинокль_в_слоте_оружия()
        {
            var p = Profile.Create(); Assert.IsTrue(Data.traders["luba"].stock.Any(x => x.id == "binoc_1")); Assert.IsTrue(p.Trade("luba", new List<(string, int)> { ("binoc_1", 1) }, NoSell, "stash").ok);
            var b = p.stash.items.Find(o => o.id == "binoc_1"); Assert.IsFalse(p.Move(L("stash", b), new Loc { c = "equip", slot = "knife" }).ok); Assert.IsTrue(p.Move(L("stash", b), new Loc { c = "equip", slot = "w1" }).ok); Assert.AreSame(b, p.equip["w1"]);
            var room = new RaidRoom(MapGen.GenerateVillage(3)); room.npcs.Clear(); var me = room.AddPlayer("a", p); Assert.AreEqual("w2", me.active); room.SelectSlot(me, "w1"); Assert.AreEqual("w1", me.active); me.input.fire = true; for (int i = 0; i < 60; i++) room.Step(TICK); room.StartReload(me);
            Assert.AreEqual(0, room.bullets.Count); Assert.IsNull(me.reload); Assert.IsFalse(room.events.Any(e => e.t == "shot" || e.t == "dry" || e.t == "noammo")); room.OnPlayerDeath(me, new Hurt { kind = "repeat" }); Assert.AreEqual("pm_1", p.lost.gun);
        }
        [Test] public void T17_Сохранение_и_загрузка_профиля()
        {
            var p = Profile.Create(); p.AddFame("wear", "assault", 1, 200); p.AddFame("craft", "pack", 1, 40); p.money = 4321.5; p.bench = 3; p.active.Add(new QuestState { id = "dogs", prog = 4 }); p.done["roll"] = 2; p.notes.Add(5); p.lost = new LostKit { gun = "ak74_2", armor = "combat_2" }; p.quick[2] = "stew"; p.kills = 17;
            Inv.Give(p.stash, "sv98_3"); p.stash.items.Last().r = 0; string dir = Path.Combine(Path.GetTempPath(), "s20-save-" + U.Uid());
            try
            {
                var st = new FileStore(dir); Assert.IsFalse(st.Has("me")); st.Save("me", p); st.Save("me", p); var q = new FileStore(dir).Load("me"); Assert.AreEqual(SaveFormat.ToJson(p), SaveFormat.ToJson(q)); Assert.AreEqual(p.equip["pack"].grid.items.Count, q.equip["pack"].grid.items.Count); Assert.AreEqual("ammo9mm_1", q.equip["w1"].magId);
                File.WriteAllText(Path.Combine(dir, "me.json"), "{\"v\":1,"); Assert.AreEqual(4321.5, new FileStore(dir).Load("me").money, "испорченный файл заменяется прошлой записью");
                var srv = new GameServer(new FileStore(dir)); var s = srv.Join("me"); Assert.AreEqual(4321.5, s.profile.money); Assert.IsTrue(srv.Command("me", new Cmd { t = "trade", trader = "luba", buy = new List<(string, int)> { ("bread", 1) }, dest = "stash" }).ok); Assert.AreEqual(s.profile.money, new FileStore(dir).Load("me").money);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
        /* ---------- Прерванный рейд ---------- */
        static void InDir(Action<string> fn) { string dir = Path.Combine(Path.GetTempPath(), "s20-raid-" + U.Uid()); fn(dir); Directory.Delete(dir, true); }
        /// <summary>Рейд, в котором уже многое случилось: бой, начатый обыск, рана, еда, наряд, брошенный рюкзак.</summary>
        static GameServer Busy(IStore st, int seed, out Session s)
        {
            var g = new GameServer(st); s = g.Join("a"); var mark = Data.quests.First(q => q.Value.type == "mark").Key; s.profile.active.Add(new QuestState { id = mark }); s.profile.lost = new LostKit { gun = "ak74_2", armor = "combat_2", pack = "pack_2" }; Assert.IsTrue(g.Command("a", new Cmd { t = "raid", seed = seed }).ok);
            var room = (RaidRoom)s.room; var me = s.me; foreach (var n in room.npcs.Take(6).ToList()) room.Damage(n, 9999, new Hurt { kind = "bullet", src = me }); Assert.AreEqual(6, me.run.kills);
            var c = room.conts.First(x => x.type != "body" && x.type != "art" && x.grid.items.Count >= 3 && !room.map.areas.Any(a => a.infected && U.Dist(a, x) < a.r + 10)); me.x = c.x + 1; me.y = c.y; room.space.Resolve(me, 0.42); Assert.IsTrue(g.Command("a", new Cmd { t = "interact" }).open);
            foreach (var n in room.npcs) if (!n.dead && U.Dist(n, me) < 60) { n.x = room.map.size - n.x; n.y = room.map.size - n.y; } for (int i = 0; i < 32; i++) g.Tick(TICK); Assert.IsTrue(c.grid.items.Any(o => o.hid) && c.grid.items.Any(o => !o.hid), "обыск начат и не закончен");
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
                foreach (var k in new[] { "armor", "pack" }) q.profile.equip[k] = null; var e0 = now.exits.First(e => e.rule != null); q.me.x = e0.x; q.me.y = e0.y; for (int i = 0; i < 60 * 7; i++) g2.Tick(TICK); Assert.AreEqual("out", q.me.summary?.result); Assert.AreEqual(6, q.me.summary.kills);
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
                foreach (var bad in new[] { "", "{", "{\"v\":1}", "[]", old.Substring(0, old.Length / 2), old.Replace("\"v\":1,\"seed\"", "\"v\":99,\"seed\"") }) { Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); File.WriteAllText(file, bad); q = Again(); Assert.IsNull(q.raid); Assert.IsNotNull(q.notice); Assert.AreEqual("ppsh_1", q.profile.equip["w1"].id, "снаряжение до рейда на месте"); Assert.AreEqual(0, q.profile.deaths); }
                Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); var g2 = new GameServer(new FileStore(dir)) { raidMap = x => MapGen.GenerateRaid(x + 1) }; q = g2.Join("a"); var r = g2.Command("a", new Cmd { t = "resume" }); Assert.IsTrue(r.ok); Assert.IsNotNull(r.msg); Assert.AreEqual("bar", q.room.kind); Assert.AreEqual("ppsh_1", q.profile.equip["w1"].id); Assert.IsNull(Again().raid);
                Directory.Delete(dir, true); st = new FileStore(dir); g = Busy(st, 4, out s); st.Flush(); q = (g2 = new GameServer(new FileStore(dir))).Join("a"); Assert.IsTrue(g2.Command("a", new Cmd { t = "reset" }).ok); Assert.IsNull(q.raid); Assert.AreEqual(0, q.profile.raids); Assert.IsNull(Again().raid);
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
            me.x = spot.x; me.y = spot.y; n.x = spot.x + Math.Cos(a) * 8; n.y = spot.y + Math.Sin(a) * 8; n.yaw = a + Math.PI; for (int i = 0; i < 600 && me.hp > 99; i++) g.Tick(TICK); Assert.Less(me.hp, 99, "враг ранил игрока"); Assert.AreSame(me, n.target); me.hp = 100;
            Assert.IsTrue(g.Command("a", new Cmd { t = "suspend" }).ok); Assert.IsTrue(g.Command("a", new Cmd { t = "resume" }).ok); var m = ((RaidRoom)s.room).npcs.Single(); Assert.AreSame(s.me, m.target, "враг помнит игрока"); Assert.IsNotNull(s.me.st); for (int i = 0; i < 57; i++) g.Tick(TICK); Assert.AreEqual(100, s.me.hp, 0.01, "первую секунду не стреляет"); for (int i = 0; i < 900 && s.me.hp > 99; i++) g.Tick(TICK); Assert.Less(s.me.hp, 99, "потом бой продолжается");
        }
        [Test] public void T18_Бар_проходим_и_все_места_работают()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); var bar = (BarRoom)s.room; var seen = Flood(bar.map, bar.map.start); Assert.AreEqual(10, bar.act.Count);
            foreach (var a in bar.act) { Assert.IsTrue(Reach(bar.map, seen, a.x, a.y), a.label); s.me.x = a.x; s.me.y = a.y; bar.space.Resolve(s.me, 0.42); var n = g.Command("a", new Cmd { t = "interact" }).act; Assert.AreSame(a, n?.act, a.label); }
            Assert.AreEqual(3, Data.patrons.Count); Assert.IsFalse(g.Command("a", new Cmd { t = "drop", from = new Loc { c = "equip", slot = "w1" } }).ok);
        }
        [Test] public void T10_Заражение_убивает_без_костюма()
        {
            foreach (var suit in new[] { "combat_1", "science_1" })
            {
                var room = new RaidRoom(9); var p = Profile.Create(); p.equip["armor"] = new Item(suit); var me = room.AddPlayer("a", p); room.Enter(me); room.npcs.Clear(); room.anoms.Clear();
                var A = room.map.areas.Find(a => a.infected); me.x = A.gate.x; me.y = A.gate.y; double k = 6 / U.Dist(A, me); me.x += (A.x - me.x) * k; me.y += (A.y - me.y) * k; for (int i = 0; i < 60 * 8; i++) room.Step(TICK); Assert.AreEqual(suit == "combat_1", me.dead, suit);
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
            var c = room.conts.First(x => x.grid.items.Count >= 2); s.me.x = c.x + 1; s.me.y = c.y; Assert.IsTrue(g.Command("a", new Cmd { t = "interact" }).open); int total = s.me.open.grid.items.Count(o => o.hid); Assert.Greater(total, 0);
            string first = s.me.open.grid.items[0].uid; Assert.IsFalse(g.Command("a", new Cmd { t = "move", from = new Loc { c = "loot", uid = first }, to = new Loc { c = "pack" } }).ok);
            for (int i = 0; i < 60 * 0.42 * (total + 1); i++) { s.me.x = s.me.open?.x + 1 ?? s.me.x; g.Tick(TICK); } Assert.IsTrue(c.searched); Assert.IsTrue(g.Command("a", new Cmd { t = "move", from = new Loc { c = "loot", uid = first }, to = new Loc { c = "pack" } }).ok);
        }
    }
}
