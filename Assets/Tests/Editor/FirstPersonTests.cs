// Проверки вида от первого лица: рельеф, прыжок и присед, объёмная стрельба, отдача, укрытия.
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
        /// <summary>Пустое ровное поле 60 на 60 метров, на которое тест ставит то, что ему нужно.</summary>
        static (RaidRoom room, Player me) Field(Action<Builder, Frame> put = null, string gun = null)
        {
            var B = new Builder(60, new Rng(1)); var F = new Frame(30, 30); put?.Invoke(B, F); B.space.BuildNav();
            var m = new MapData { seed = 1, size = 60, weather = "overcast", start = new Pt(20, 30), startYaw = 0, hub = new Pt(30, 30), only = "scrapper", areas = B.areas, props = B.props, walls = B.walls, buildings = B.buildings, paint = B.paint, roads = B.roads, conts = B.conts, spawns = B.spawns, lights = B.lights, anoms = B.anoms, arts = B.arts, exits = B.exits, sites = B.sites, space = B.space };
            var room = new RaidRoom(m); var p = Profile.Create(); if (gun != null) { var it = new Item(gun); it.mag = it.d.mag; it.magId = "ammo" + it.d.cal + "_1"; p.equip["w1"] = it; } return (room, room.AddPlayer("a", p));
        }
        static Npc Foe(RaidRoom room, double x, double y, string type = "scrapper") { var n = Ai.Make(room, new Spawn { type = type, x = x, y = y, face = 0 }); n.queue = true; room.npcs.Add(n); return n; }
        static void Run(Room room, double sec, Action each = null) { for (int i = 0, n = (int)Math.Round(sec / TICK); i < n; i++) { each?.Invoke(); room.Step(TICK); } }
        /// <summary>Держит врага на месте и слепым, чтобы он не мешал измерять стрельбу.</summary>
        static void Freeze(Npc n) { n.target = null; n.aware = 0; n.react = 9; n.think = 9; n.vx = n.vy = 0; n.state = "idle"; n.dest = null; n.path = null; n.crouch = 0; n.hurtT = 9; }

        [Test] public void F01_Рельеф_повторяется_и_не_ломает_постройки()
        {
            foreach (int seed in new[] { 4242, 7, 101, 2024, 5, 88 })
            {
                var a = MapGen.GenerateRaid(seed); var b = MapGen.GenerateRaid(seed); Assert.IsTrue(a.land.h.SequenceEqual(b.land.h), "один seed, один рельеф"); double lo = 1e9, hi = -1e9;
                for (double y = 6; y < a.size - 6; y += 3) for (double x = 6; x < a.size - 6; x += 3) { double z = a.land.At(x, y); lo = Math.Min(lo, z); hi = Math.Max(hi, z); } Assert.Greater(hi - lo, 12, "перепад высот заметен"); Assert.Less(hi - lo, 45);
                foreach (var h in a.buildings) { var F = new Frame(h.x, h.y, h.rot); double z0 = a.land.At(h.x, h.y); for (double u = -.5; u <= .5; u += .1) for (double v = -.5; v <= .5; v += .1) { var p = F.At(u * h.w, v * h.d); Assert.AreEqual(z0, a.land.At(p.x, p.y), 0.004, $"seed {seed}: пол в здании {h.kind} неровный"); } }
                foreach (var r in a.roads.Where(r => r.mat == "asphalt")) for (int i = 0; i + 1 < r.pts.Count; i++) { double D = U.Dist(r.pts[i], r.pts[i + 1]); Assert.Less(Math.Abs(a.land.At(r.pts[i].x, r.pts[i].y) - a.land.At(r.pts[i + 1].x, r.pts[i + 1].y)) / D, 0.3, "дорога не круче 30%"); }
                foreach (var p in a.land.pools) { Assert.Greater(a.land.Water(p.x, p.y), 0.4); Assert.AreEqual(0, a.land.Water(p.x + p.r + 1, p.y)); }
            }
            Assert.AreEqual(0, MapGen.GenerateBar().land.At(10, 10));
        }
        [Test] public void F02_По_карте_можно_пройти_пешком()
        {
            foreach (int seed in new[] { 4242, 7, 31 })
            { // игрок с настоящими правилами движения идёт от входа к каждому выходу по найденному пути
                var room = new RaidRoom(seed); room.npcs.Clear(); room.anoms.Clear(); var me = room.AddPlayer("a", Profile.Create()); var S = room.space; int walked = 0;
                foreach (var e in room.exits)
                {
                    SimTests.Place(room, me, room.map.start.x, room.map.start.y); int guard = 0; List<Pt> path = null; for (int i = 0; i < 60 * 400; i++)
                    {
                        me.hp = 100; me.stam = 100; if (U.Dist(me, e) < 2) { walked++; break; } if (path == null || path.Count == 0) { path = S.Path(me.x, me.y, e.x, e.y, 60000); if (path == null || ++guard > 40) break; }
                        while (path.Count > 0 && U.Dist(path[0], me) < 0.7) path.RemoveAt(0); var q = path.Count > 0 ? path[0] : e; me.input.yaw = Math.Atan2(q.y - me.y, q.x - me.x); me.input.my = 1; me.input.sprint = true; room.Step(TICK); Assert.Less(Math.Abs(me.z - S.Support(me.x, me.y, 0.24, me.z, 0.5)), 1.2, "ноги у земли");
                        if (i % 240 == 239) path = null;
                    }
                }
                Assert.AreEqual(4, walked, $"seed {seed}: до всех выходов можно дойти");
            }
        }
        [Test] public void F03_Прыжок_присед_ящик_и_окно()
        {
            // Ящик 0,9 м на пути: пешком не пройти, с прыжка игрок на него встаёт
            var (room, me) = Field((B, F) => { B.Cont(F, "drop", -5, 0); B.Wall(F, 0, -8, 0, 8, "brick", new[] { new Gap(0, 1.6, "window") }, 3, 0.4); });
            me.input.yaw = 0; me.input.my = 1; Run(room, 2); Assert.Less(me.x, 24.5, "ящик не пускает"); Assert.AreEqual(0, me.z, 0.01);
            SimTests.Place(room, me, 26, 30); double top = 0; me.input.my = 0; me.input.jump = true; Run(room, 1, () => top = Math.Max(top, me.z)); Assert.AreEqual(0, me.z, 0.001, "приземлился"); Assert.Greater(top, 0.8); Assert.Less(top, 1.1); double again = 0; Run(room, 1, () => again = Math.Max(again, me.z)); Assert.AreEqual(0, again, 1e-9, "удержание не прыгает снова");
            // Окно: стоя не влезть, прыжок с приседом проводит внутрь
            SimTests.Place(room, me, 28, 30); me.input = new PlayerInput { yaw = 0, my = 1 }; Run(room, 2); Assert.Less(me.x, 29.9, "стена под окном держит"); me.input.jump = true; Run(room, 2); Assert.Less(me.x, 29.9, "в полный рост окно не пускает");
            SimTests.Place(room, me, 28.4, 30); me.input = new PlayerInput { yaw = 0, my = 1, jump = true, crouch = true }; Run(room, 2.5, () => me.input.jump = !me.air && me.x < 30 && !me.input.jump); Assert.Greater(me.x, 30.5, "прыжок с приседом проводит через окно");
            // Под низким нельзя встать
            var (r2, m2) = Field((B, F) => B.space.AddAir(Col.Box(20, 30, 3, 3, 0, 1.6), 1.3)); m2.crouch = 1; m2.input.crouch = true; Run(r2, .2); m2.input.crouch = false; Run(r2, .5); Assert.Greater(m2.crouch, 0.9, "над головой низко"); SimTests.Place(r2, m2, 25, 30); Run(r2, .5); Assert.AreEqual(0, m2.crouch, 0.01);
        }
        [Test] public void F04_Падение_с_высоты_ранит()
        {
            var (room, me) = Field(); me.z = 2; me.air = true; Run(room, 1); Assert.AreEqual(100, me.hp, "два метра безопасны"); me.z = 7; me.air = true; Run(room, 2); Assert.Less(me.hp, 80); Assert.Greater(me.hp, 0); Assert.AreEqual(0, me.z, 0.001);
        }
        [Test] public void F05_Пуля_летит_туда_куда_смотрит_игрок()
        {
            var (room, me) = Field(null, "sv98_5"); var n = Foe(room, 45, 30); double Shot(double z) { Freeze(n); n.hp = 1000; n.maxhp = 1000; SimTests.LookAt(me, n.x, n.y, n.z + z); me.input.aim = true; me.input.fire = false; Run(room, 2, () => Freeze(n)); me.input.fire = true; Run(room, 0.3, () => Freeze(n)); me.input.fire = false; var it = me.p.equip["w1"]; it.mag = it.d.mag; return 1000 - n.hp; }
            double body = Shot(1.2), head = Shot(1.65), legs = Shot(0.4), over = Shot(2.4); Assert.Greater(body, 60); Assert.AreEqual(body * 2.2, head, body * 0.05, "голова"); Assert.AreEqual(body * 0.7, legs, body * 0.05, "ноги"); Assert.AreEqual(0, over, 1e-9, "над головой мимо");
            Assert.IsTrue(room.events.Any(e => e.t == "hit" && e.zone == "head"));
        }
        [Test] public void F06_Укрытие_закрывает_присевшего()
        {
            var (room, me) = Field((B, F) => { for (int i = -2; i <= 2; i++) B.Put(F, "sandbags", -8, i * 2.4, Math.PI / 2); }); var n = Foe(room, 40, 30, "sentry"); SimTests.Place(room, me, 20.6, 30); n.yaw = Math.PI;
            Assert.IsTrue(Ai.Sees(room, n, me), "стоящего за мешками видно"); me.crouch = 1; Assert.IsFalse(Ai.Sees(room, n, me), "присевшего не видно"); me.crouch = 0; Assert.IsFalse(room.space.Clear(n.x, n.y, 0.5, me.x, me.y, 0.5), "понизу мешки держат пулю");
            // Перемычка над дверью держит, сама дверь пропускает
            var (r2, _) = Field((B, F) => B.Wall(F, 0, -8, 0, 8, "brick", new[] { new Gap(0, 1.6, "door"), new Gap(5, 1.6, "window") }, 3, 0.4)); var S = r2.space; Assert.IsTrue(S.Clear(25, 30, 1.5, 35, 30, 1.5)); Assert.IsFalse(S.Clear(25, 30, 2.6, 35, 30, 2.6)); Assert.IsFalse(S.Clear(25, 35, .5, 35, 35, .5)); Assert.IsTrue(S.Clear(25, 35, 1.5, 35, 35, 1.5)); Assert.IsFalse(S.Clear(25, 35, 2.5, 35, 35, 2.5)); Assert.IsFalse(S.Clear(25, 27, 1.5, 35, 27, 1.5));
        }
        [Test] public void F07_Холм_закрывает_обзор_и_ловит_пулю()
        {
            var m = MapGen.GenerateRaid(4242); var L = m.land; int hidden = 0, open = 0; var r = new Rng(5);
            for (int i = 0; i < 400; i++)
            {
                double x = r.Range(20, 400), y = r.Range(20, 400), a = r.F() * U.TAU, x2 = x + Math.Cos(a) * 60, y2 = y + Math.Sin(a) * 60; if (x2 < 5 || y2 < 5 || x2 > 475 || y2 > 475) continue; double z = L.At(x, y) + 1.6, z2 = L.At(x2, y2) + 1.2, d = Math.Sqrt(3600 + (z2 - z) * (z2 - z)); bool clear = L.Ray(x, y, z, (x2 - x) / d, (y2 - y) / d, (z2 - z) / d, d) >= d - .01;
                bool truth = true; for (double t = 0.002; t < 1; t += 0.002) if (U.Lerp(z, z2, t) < L.At(U.Lerp(x, x2, t), U.Lerp(y, y2, t)) - 0.12) truth = false; bool sure = true; for (double t = 0.002; t < 1; t += 0.002) if (U.Lerp(z, z2, t) < L.At(U.Lerp(x, x2, t), U.Lerp(y, y2, t)) + 0.12) sure = false; if (!truth) { Assert.IsFalse(clear, "луч прошёл сквозь холм"); hidden++; } if (sure) { Assert.IsTrue(clear, "луч остановился в воздухе"); open++; }
            }
            Assert.Greater(hidden, 60); Assert.Greater(open, 60);
        }
        [Test] public void F08_Отдача_разброс_и_одиночный_огонь()
        {
            var (room, me) = Field(null, "ak74_2"); me.input.yaw = 0; Run(room, 0.6); double hip = me.cone; me.input.aim = true; Run(room, 0.6); double ads = me.cone; Assert.AreEqual(1, me.ads, 1e-9); Assert.Less(ads, hip * 0.3, "через прицел точнее"); me.input.aim = false; me.input.my = 1; Run(room, 0.6); Assert.Greater(me.cone, hip * 1.3, "на ходу хуже"); me.input.my = 0;
            room.events.Clear(); me.input.fire = true; Run(room, 1); var shots = room.events.Where(e => e.t == "shot").ToList(); Assert.Greater(shots.Count, 8, "автомат бьёт очередью"); Assert.IsTrue(shots.All(e => e.kickP > 0.005 && Math.Abs(e.kickY) < e.kickP), "каждый выстрел подбрасывает ствол");
            // Прицел не уводит само ядро: взгляд меняет только игрок
            Assert.AreEqual(0, me.pitch, 1e-9); foreach (var id in new[] { "pm_1", "sks_1", "saiga_2", "sv98_2" }) { (room, me) = Field(null, id); Run(room, 1); room.events.Clear(); me.input.fire = true; Run(room, 2); Assert.AreEqual(1, room.events.Count(e => e.t == "shot"), id + ": одно нажатие, один выстрел"); me.input.fire = false; Run(room, 0.2); me.input.fire = true; Run(room, 0.3); Assert.AreEqual(2, room.events.Count(e => e.t == "shot"), id); }
            Assert.Greater(Data.items["sv98_2"].recoil, Data.items["ak74_2"].recoil); Assert.Greater(Data.items["ak74_2"].recoil, Data.items["ak74_5"].recoil);
        }
        [Test] public void F09_Спринт_опускает_оружие_рывок_спасает_от_удара()
        {
            var (room, me) = Field(null, "ak74_2"); me.input = new PlayerInput { my = 1, sprint = true }; Run(room, 0.7); Assert.IsTrue(me.sprint); Assert.Greater(me.speed, 6); room.events.Clear(); me.input.fire = true; Run(room, 0.1); Assert.IsFalse(room.events.Any(e => e.t == "shot"), "сначала оружие поднимается"); Run(room, 0.3); Assert.IsTrue(room.events.Any(e => e.t == "shot"));
            me.input = new PlayerInput { my = -1, sprint = true }; Run(room, 0.4); Assert.IsFalse(me.sprint, "назад не бегают"); me.input = new PlayerInput { my = 1, sprint = true, crouch = true }; Run(room, 0.5); Assert.IsFalse(me.sprint); Assert.Less(me.speed, 2.4, "вприсядку медленно");
            me.input = new PlayerInput { mx = 1 }; double y = me.y; room.StartRoll(me); Assert.IsNotNull(me.roll); room.Damage(me, 30, new Hurt { kind = "melee", src = Foe(room, 50, 50) }); Assert.AreEqual(100, me.hp, "удар прошёл мимо"); room.Damage(me, 10, new Hurt { kind = "bullet", src = room.npcs[0] }); Assert.Less(me.hp, 100, "пуля попадает"); Run(room, 0.4); Assert.IsNull(me.roll); Assert.Greater(me.y - y, 2, "рывок вправо");
        }
        [Test] public void F10_Наклон_выносит_голову_но_не_сквозь_стену()
        {
            var (room, me) = Field((B, F) => B.Wall(F, -15, 0.75, -5, 0.75, "brick")); me.input.yaw = 0; me.input.lean = -1; Run(room, 0.5); Assert.AreEqual(-Room.LEAN, me.lean, 0.01); Assert.Less(me.Eye.y, me.y - 0.3, "влево от взгляда на восток это на север"); me.input.lean = 1; Run(room, 0.5); Assert.Greater(me.lean, 0); Assert.Less(me.Eye.y, 30.75 - 0.13 - 0.1, "голова не заходит в стену"); me.input.lean = 0; Run(room, 0.5); Assert.AreEqual(0, me.lean, 1e-6);
        }
        [Test] public void F11_Взгляд_выбирает_предмет()
        {
            var (room, me) = Field((B, F) => { B.Cont(F, "woodbox", -8.6, -0.7); B.Cont(F, "safe", -8.6, 0.7); }); var box = room.conts.Find(c => c.type == "woodbox"); var safe = room.conts.Find(c => c.type == "safe");
            SimTests.LookAt(me, box.x, box.y, 0.4); Assert.AreSame(box, room.Nearest(me)?.cont); SimTests.LookAt(me, safe.x, safe.y, 0.5); Assert.AreSame(safe, room.Nearest(me)?.cont); me.input.yaw = Math.PI; Assert.IsNull(room.Nearest(me), "за спиной ничего не открыть");
        }
        [Test] public void F12_Снизу_до_крыши_не_дотянуться()
        {
            var (room, me) = Field((B, F) => B.Put(F, "truck", -10, 0)); me.x = 20; me.y = 30; me.z = me.pz = 2.7; var dog = Foe(room, 16, 30, "dog"); dog.queue = false; Run(room, 6); Assert.AreEqual(2.7, me.z, 0.01, "игрок стоит на кузове"); Assert.AreEqual(100, me.hp, "дворняга не достаёт");
            SimTests.Place(room, me, dog.x + 1.5, dog.y); Run(room, 8); Assert.Less(me.hp, 100, "на земле достаёт");
        }
        [Test] public void F13_Присед_и_высота_сохраняются()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); g.Command("a", new Cmd { t = "raid", seed = 4 }); var room = (RaidRoom)s.room; room.npcs.Clear(); s.me.input.crouch = true; s.me.input.pitch = -0.3; for (int i = 0; i < 60; i++) g.Tick(TICK); double z = s.me.z; Assert.AreEqual(room.Ground(s.me.x, s.me.y), z, 0.05);
            Assert.IsTrue(g.Command("a", new Cmd { t = "suspend" }).ok); Assert.IsTrue(g.Command("a", new Cmd { t = "resume" }).ok); Assert.AreEqual(z, s.me.z, 0.01); Assert.AreEqual(1, s.me.crouch, 0.01); Assert.AreEqual(-0.3, s.me.pitch, 0.001);
        }
    }
}
