// Проверки меню разработчика: каждая команда делает то, что написано на кнопке.
using System;
using System.Linq;
using NUnit.Framework;
using S20.Sim;

namespace S20.Tests
{
    public partial class SimTests
    {
        static Res Do(GameServer g, string a, int i = 0, string id = null, int tier = 0) => g.Command("a", new Cmd { t = "dev", a = a, i = i, id = id, tier = tier });
        static void Good(Res r) => Assert.IsTrue(r.ok, r.msg);

        [Test] public void F19_Меню_разработчика()
        {
            // Бар: вещи в схрон, деньги, ремесло. Послабления переходят в рейд
            var st = new MemoryStore(); var g = new GameServer(st) { raidMap = s0 => MapGen.GenerateVillage(s0) }; var s = g.Join("a"); var p = s.profile; double money = p.money; Good(Do(g, "money", 5000)); Assert.AreEqual(money + 5000, p.money); Good(Do(g, "money", -1000000000)); Assert.AreEqual(0, p.money);
            Good(Do(g, "give", 1, "sv98_5")); var gun = p.stash.items.Single(o => o.id == "sv98_5"); Assert.AreEqual(gun.d.mag, gun.mag); Assert.AreEqual("ammo762r_5".Substring(0, 4), gun.magId.Substring(0, 4)); Assert.IsTrue(Data.items.ContainsKey(gun.magId)); Assert.IsFalse(Do(g, "give", 1, "нет такого").ok);
            int stack = Data.items[gun.magId].stack; int had = Inv.Count(new[] { p.stash }, o => o.id == gun.magId); Good(Do(g, "give", stack * 2, gun.magId)); Assert.AreEqual(had + stack * 2, Inv.Count(new[] { p.stash }, o => o.id == gun.magId)); Assert.IsTrue(p.stash.items.All(o => o.n <= Math.Max(1, o.d.stack)));
            foreach (var d in Data.itemList) { var item = new Item(d.id); if (d.cat == "weapon") Assert.IsTrue(Data.items.ContainsKey("ammo" + d.cal + "_" + d.tier), d.id); }
            Res full = null; for (int i = 0; i < 200 && (full == null || full.ok); i++) full = Do(g, "give", 1, "pack_5"); Assert.IsFalse(full.ok, "схрон кончается, и об этом сказано"); p.stash.items.RemoveAll(o => o.id == "pack_5");
            Good(Do(g, "craft")); foreach (var k in Data.recipes.Keys) for (int t = 1; t <= 5; t++) Assert.IsTrue(p.Node(k, t).done, k + t); Assert.AreEqual(5, p.bench); Assert.IsFalse(Do(g, "spawn", 1, "dog").ok, "в баре врагов не ставят"); Assert.AreEqual(st.Load("a").bench, 5, "изменения в баре записаны");
            Good(Do(g, "cheat", (int)(Cheat.God | Cheat.Ammo | Cheat.Stamina | Cheat.Ghost))); p.equip["w1"] = new Item("sv98_5"); p.equip["pack"] = new Item("pack_1"); Assert.IsTrue(g.Command("a", new Cmd { t = "raid", seed = 31 }).ok); var room = (RaidRoom)s.room; var me = s.me; Assert.AreEqual(31, room.map.seed); Assert.AreEqual(15, (int)me.cheat);

            // Рейд: урон, силы, патроны, незаметность
            me.hp = 60; room.Damage(me, 500, new Hurt { kind = "anom" }); Assert.AreEqual(60, me.hp); me.burn = 3; Good(Do(g, "heal")); Assert.AreEqual(100, me.hp); Assert.AreEqual(0, me.burn);
            Good(Do(g, "kill")); Assert.AreEqual(0, room.Living); int n = room.npcs.Count; Good(Do(g, "spawn", 3, "scrapper")); Assert.AreEqual(n + 3, room.npcs.Count); Assert.AreEqual(3, room.Living); foreach (var q in room.npcs.Skip(n)) { Assert.Less(U.Dist(q, me), 40); Assert.IsTrue(room.space.Free(q.x, q.y, 0.3)); Assert.IsFalse(double.IsNaN(q.z)); }
            me.active = "w1"; me.input.my = 1; me.input.sprint = true; for (int i = 0; i < 600; i++) { me.input.fire = i % 120 > 60; me.input.sprint = !me.input.fire; g.Tick(1 / 60.0); Assert.AreEqual(100, me.stam); } var held = p.equip["w1"]; Assert.AreEqual(held.d.mag, held.mag, "магазин полон"); Assert.AreEqual(100, me.hp); Assert.IsTrue(room.npcs.All(q => q.target != me), "никто не заметил"); me.input = new PlayerInput();
            Good(Do(g, "cheat", (int)Cheat.God)); held.mag = 1; me.input.fire = false; g.Tick(1 / 60.0); me.cd = 0; me.input.fire = true; g.Tick(1 / 60.0); Assert.AreEqual(0, held.mag, "без послабления патрон тратится"); me.input = new PlayerInput();

            // Враги стоят
            Good(Do(g, "calm", 1)); g.Tick(1 / 60.0); var pos = room.npcs.Select(q => (q.x, q.y)).ToList(); for (int i = 0; i < 120; i++) g.Tick(1 / 60.0); Assert.IsTrue(pos.SequenceEqual(room.npcs.Select(q => (q.x, q.y)))); Good(Do(g, "calm")); Assert.IsFalse(room.calm);

            // Место, время, Окна, зонд, погода
            foreach (var (id, i) in new[] { ("start", 0), ("area", 0), ("exit", 0), ("exit", room.exits.Count - 1) }) { Good(Do(g, "goto", i, id)); Assert.IsTrue(room.space.Free(me.x, me.y, 0.3), id); Pt want = id == "start" ? room.map.start : id == "area" ? room.map.areas[i] : room.exits[i]; Assert.Less(U.Dist(me, want), 12, id); g.Tick(1 / 60.0); Assert.IsFalse(me.dead); }
            Good(Do(g, "goto", 40, "map", 50)); Assert.Less(U.Dist(me.x, me.y, 40, 50), 12); Assert.IsFalse(Do(g, "goto", 99, "exit").ok); Assert.IsFalse(Do(g, "goto", -1, "area").ok); Good(Do(g, "goto", -500, "map", 99999)); Assert.IsTrue(me.x > 0 && me.y < room.map.size);
            Assert.IsFalse(room.exitsOpen); Good(Do(g, "exits")); Assert.IsTrue(room.exits.All(room.ExitOpen)); Assert.IsNull(room.probe); Good(Do(g, "probe")); Assert.IsNotNull(room.probe); Good(Do(g, "goto", 0, "probe")); Assert.Less(U.Dist(me, room.probe), 6);
            double was = room.t; Good(Do(g, "skip", 60)); Assert.AreEqual(was + 60, room.t, 1e-9); Assert.IsFalse(Do(g, "weather", 0, "снег").ok); foreach (var w in Dev.WEATHER) { Good(Do(g, "weather", 0, w)); Assert.AreEqual(w, room.map.weather); Assert.AreEqual(w == "night" ? 26 : w == "fog" ? 32 : w == "rain" ? 46 : 62, room.sight); } room.events.Clear();
            Good(Do(g, "give", 1, "ak74_5")); Assert.IsTrue(p.Bags().Any(b => b.items.Any(o => o.id == "ak74_5")) || room.conts.Any(c => c.type == "ground" && c.grid.items.Any(o => o.id == "ak74_5"))); Good(Do(g, "give", 10, "sv98_5")); Assert.IsTrue(room.conts.Any(c => c.type == "ground" && c.grid.items.Any(o => o.id == "sv98_5")), "лишнее на земле");

            // Прерванный рейд помнит открытые Окна и погоду, послабления остались у игрока
            Assert.IsTrue(g.Command("a", new Cmd { t = "suspend" }).ok); Assert.AreEqual("bar", s.room.kind); Assert.IsTrue(g.Command("a", new Cmd { t = "resume" }).ok); room = (RaidRoom)s.room; Assert.IsTrue(room.exitsOpen); Assert.AreEqual("night", room.map.weather); Assert.AreEqual(26, room.sight); Assert.AreEqual(Cheat.God, s.me.cheat);
            for (int i = 0; i < 40; i++) Good(Do(g, "skip", 3600)); Assert.Less(room.t, RaidRoom.RAID_TIME); g.Tick(1 / 60.0); Assert.IsFalse(s.me.dead, "перемотка сама не убивает"); Res many = null; for (int i = 0; i < 40 && (many == null || many.ok); i++) many = Do(g, "spawn", 20, "dog"); Assert.IsFalse(many.ok); Assert.LessOrEqual(room.Living, Dev.CROWD);
        }
    }
}
