// Меню разработчика: команды, чтобы сразу попасть в нужное место и в нужное состояние.
// В одиночной игре работают всегда, на общем сервере только если он запущен с ключом --dev.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    /// <summary>Послабления игрока. Держатся до выключения и переходят из бара в рейд и обратно.</summary>
    [Flags] public enum Cheat { None = 0, God = 1, Ammo = 2, Stamina = 4, Ghost = 8 }

    public static class Dev
    {
        public static readonly string[] WEATHER = { "overcast", "fog", "rain", "sunset", "night" };
        /// <summary>Больше живых врагов на карте не ставится: снимок мира для сети рассчитан примерно на это число.</summary>
        public const int CROWD = 240;

        public static Res Run(Room room, Session s, Cmd c)
        {
            var me = s.me; var p = s.profile;
            switch (c.a)
            {
                case "cheat": s.cheat = me.cheat = (Cheat)(c.i & 15); return Res.Ok();
                case "heal": me.hp = me.stam = 100; me.burn = me.infect = 0; me.heal = null; return Res.Ok();
                case "money": p.money = U.Clamp(p.money + c.i, 0, 1e9); return Res.Ok();
                case "give": return Give(room, me, c.id, c.i);
                case "craft":
                    foreach (var k in Data.recipes.Keys) for (int t = 1; t <= 5; t++) { p.craft.TryGetValue(k + ":" + t, out double had); p.craft[k + ":" + t] = Math.Max(had, Profile.CRAFT_REQ[t]); }
                    p.bench = Math.Max(p.bench, Data.bench.Keys.Max()); p.energy = Data.energyMax; p.energyAt = U.Now(); return Res.Ok();
            }
            return room is RaidRoom r ? r.Dev(me, c) : Res.Err("Это работает только в рейде");
        }
        /// <summary>В баре вещь ложится в схрон, в рейде в карманы и рюкзак, а что не поместилось, рядом на землю. Оружие приходит заряженным.</summary>
        static Res Give(Room room, Player me, string id, int n)
        {
            if (id == null || !Data.items.TryGetValue(id, out var d)) return Res.Err("Такой вещи нет"); bool bar = room.kind == "bar"; int stack = Math.Max(1, d.stack); n = U.Clamp(n, 1, stack * 10);
            var to = bar ? new List<Grid> { me.p.stash } : me.p.Bags(d);
            while (n > 0)
            {
                int k = Math.Min(n, stack); n -= k; if (stack > 1 && (k = Inv.Give(to, id, k)) == 0) continue;
                var it = new Item(id, k); if (d.cat == "weapon") { it.mag = d.mag; it.magId = "ammo" + d.cal + "_" + d.tier; }
                var g = to.Find(q => q.HasSpot(it)); if (g != null) g.Add(it); else if (bar) return Res.Err("В схроне нет места"); else room.DropNear(me, it);
            }
            return Res.Ok();
        }
    }

    public sealed partial class RaidRoom
    {
        /// <summary>Враги стоят на месте и ничего не делают.</summary>
        public bool calm;
        public int Living => npcs.Count(n => !n.dead);

        internal Res Dev(Player me, Cmd c)
        {
            switch (c.a)
            {
                case "calm": calm = c.i != 0; return Res.Ok();
                case "kill": foreach (var n in npcs.ToList()) if (!n.dead && (c.i <= 0 || U.Dist(n, me) < c.i)) Damage(n, 1e6, new Hurt { kind = "burn" }); return Res.Ok();
                case "spawn":
                    if (c.id == null || !Data.enemies.ContainsKey(c.id)) return Res.Err("Такого врага нет");
                    for (int i = 0, k = U.Clamp(c.i, 1, 20); i < k; i++)
                    {
                        if (Living >= Sim.Dev.CROWD) return Res.Err("Врагов на карте уже слишком много"); double a = me.yaw + rng.Range(-0.5, 0.5), d = rng.Range(10, 16); var q = Near(me.x + Math.Cos(a) * d, me.y + Math.Sin(a) * d); if (q == null) return Res.Err("Рядом нет свободного места");
                        npcs.Add(Ai.Make(this, new Spawn { type = c.id, x = q.x, y = q.y, roam = 8, face = Math.Atan2(me.y - q.y, me.x - q.x) }));
                    }
                    return Res.Ok();
                case "exits": exitsOpen = true; return Res.Ok();
                case "probe": probeT = 0; DropProbe(); return Res.Ok();
                case "skip": t = Math.Max(t, Math.Min(t + U.Clamp(c.i, 0, 3600), RAID_TIME - 20)); return Res.Ok();
                case "weather": if (Array.IndexOf(Sim.Dev.WEATHER, c.id) < 0) return Res.Err("Такой погоды нет"); Weather(c.id); return Res.Ok();
                case "goto":
                    {
                        Pt to = c.id == "exit" ? c.i >= 0 && c.i < exits.Count ? exits[c.i] : null : c.id == "area" ? c.i >= 0 && c.i < map.areas.Count ? map.areas[c.i] : null : c.id == "mark" ? marks.Find(m => m.who == me.id) : c.id == "probe" ? probe : c.id == "start" ? map.start : c.id == "map" ? new Pt(c.i, c.tier) : null;
                        if (to == null) return Res.Err("Такого места на карте нет"); var q = Near(to.x, to.y); if (q == null) return Res.Err("Там негде встать"); Put(me, q); return Res.Ok();
                    }
            }
            return Res.Err("Неизвестная команда " + c.a);
        }
        /// <summary>Ближайшее место, где можно встать.</summary>
        Pt Near(double x, double y)
        {
            x = U.Clamp(x, 4, map.size - 4); y = U.Clamp(y, 4, map.size - 4); if (space.Free(x, y, 0.45)) return new Pt(x, y); int i = space.NearestFree(x, y, 40); return i < 0 ? null : space.CellPt(i);
        }
        void Put(Player me, Pt q)
        {
            if (me.open != null) { me.open = null; Emit(new Ev { t = "closeloot", who = me.id }); } CancelUse(me); me.reload = null; me.climb = null; me.x = q.x; me.y = q.y; me.vx = me.vy = me.fell = 0; me.hop = false; me.exit = null; Drop(me);
        }
        /// <summary>Меняет погоду на ходу. Враги видят дальше или ближе, картинку меняет клиент по событию.</summary>
        public void Weather(string w) { if (w == map.weather) return; map.weather = w; sight = Sight(w); Emit(new Ev { t = "weather", kind = w }); }
        static double Sight(string w) => w == "fog" ? 32 : w == "rain" ? 46 : w == "night" ? 26 : 62;
    }
}
