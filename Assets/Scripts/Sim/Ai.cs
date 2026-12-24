// Поведение врагов: обход, замечание цели, перестрелка, ближний бой, поиск.
using System;
using System.Linq;

namespace S20.Sim
{
    public static class Ai
    {
        const double ACTIVE = 72;
        static double Pref(string cls) => cls == "shotgun" ? 6.5 : cls == "pistol" ? 9 : cls == "smg" ? 10.5 : cls == "assault" ? 15 : 25;
        static (int, int) Burst(string cls) => cls == "shotgun" ? (1, 2) : cls == "pistol" ? (2, 3) : cls == "smg" ? (4, 7) : cls == "assault" ? (3, 6) : (1, 1);

        public static string GunFor(string b, int tier) { var tiers = Data.weaponTiers[b]; int t = tiers[0]; foreach (int k in tiers) if (k <= tier) t = k; return b + "_" + t; }

        public static Npc Make(Room room, Spawn s)
        {
            var d = Data.enemies[s.type]; var r = room.rng; string gunId = s.gun ?? (d.guns != null ? GunFor(r.Pick(d.guns), d.tier) : null); int nid = room.Id();
            var n = new Npc { nid = nid, id = nid.ToString(), type = s.type, d = d, faction = d.faction, x = s.x, y = s.y, hp = d.hp, maxhp = d.hp, r = d.r > 0 ? d.r : 0.42 * d.scale };
            n.yaw = s.face ?? r.F() * U.TAU; n.gunId = gunId; n.gun = gunId != null ? Data.items[gunId] : null; n.mag = n.gun?.mag ?? 0; n.kit = s.kit; n.home = new Pt(s.x, s.y); n.roam = s.roam; n.queue = s.queue; n.area = s.area;
            n.cd = r.F(); n.wait = r.Range(0, 5); n.think = r.F() * 0.2; n.special = r.Range(0, 3); n.cloak = d.cloak ? 0.08 : 1; n.hunt = s.hunt; n.px = n.x; n.py = n.y; n.pface = n.yaw; return n;
        }
        static bool Hostile(Ent a, Ent b) => a.faction != b.faction;

        /// <summary>Шум будит спящих и зовёт к источнику.</summary>
        public static void HearNoise(Room room, double x, double y, double R, Ent src)
        {
            foreach (var n in room.npcs)
            {
                if (n.dead || n.target != null || n.faction == src.faction) continue;
                if (U.Dist(n.x, n.y, x, y) < R) { n.state = "alert"; double a = room.rng.F() * U.TAU, k = room.rng.Range(0, 5); n.dest = new Pt(x + Math.Cos(a) * k, y + Math.Sin(a) * k); n.path = null; n.alertT = 9; }
            }
        }
        public static void Hurt(Room room, Npc n, Hurt o)
        {
            n.revealT = 2.5; n.hurtT = 0;
            if (o.src != null && !n.dead && Hostile(n, o.src)) { if (n.target == null) Acquire(room, n, o.src, 0.35); n.last = new Pt(o.src.x, o.src.y); if (n.gun != null && n.strafeT > 0.4 && room.rng.Chance(0.5)) { n.strafe *= -1; n.strafeT = 0.8; } }
        }
        static void Acquire(Room room, Npc n, Ent tg, double k = 1)
        {
            if (n.target == tg) return;
            n.target = tg; n.state = "combat"; n.last = new Pt(tg.x, tg.y); n.react = n.d.react * k * room.rng.Range(0.8, 1.3); n.lostT = 0; n.path = null; n.dest = null;
            if (tg is Player) room.Emit(new Ev { t = "spotted", who = n.id, x = n.x, y = n.y, type = n.type, rig = n.d.rig ?? "gun" });
            foreach (var m in room.npcs) if (m != n && !m.dead && m.target == null && m.faction == n.faction && U.Dist(m, n) < 15) { m.state = "alert"; m.dest = new Pt(tg.x, tg.y); m.alertT = 8; m.path = null; m.aware = Math.Max(m.aware, 0.5); }
        }
        static Ent Look(Room room, Npc n, out double bd)
        {
            double sight = Math.Min(n.d.sense, (room as RaidRoom)?.sight ?? 27); Ent best = null; double bestD = double.PositiveInfinity;
            void Check(Ent e, double R)
            {
                if (e.dead || !Hostile(n, e)) return; double d = U.Dist(n, e); if (d > R || d >= bestD) return;
                double a = Math.Abs(U.AngDiff(n.yaw, Math.Atan2(e.y - n.y, e.x - n.x)));
                if (d > 4.2 && a > (n.target == e ? 2.4 : n.d.rig == "dog" ? 2.6 : 1.15)) return;
                if (!room.space.Sees(n.x, n.y, e.x, e.y)) return; best = e; bestD = d;
            }
            foreach (var p in room.players.Values) Check(p, sight * (p.sprint || p.fireT < 0.5 ? 1.2 : 1));
            foreach (var m in room.npcs) if (m != n && m.faction != n.faction && !m.dead && Math.Abs(m.x - n.x) < 12 && Math.Abs(m.y - n.y) < 12) Check(m, 12);
            bd = bestD; return best;
        }

        static bool Follow(RaidRoom room, Npc n, double x, double y, double speed, double dt)
        {
            n.pathT -= dt; double moved = n.pd != null ? U.Dist(n.pd.x, n.pd.y, x, y) : 99;
            if ((n.path == null || moved > 2.5) && n.pathT <= 0 && room.pathBudget > 0) { room.pathBudget--; n.path = room.space.Path(n.x, n.y, x, y, 5000); n.pi = 0; n.pd = new Pt(x, y); n.pathT = 0.55 + room.rng.F() * 0.3; }
            if (n.path == null || n.pi >= n.path.Count) { Steer(n, 0, 0, dt); return n.path != null; }
            var w = n.path[n.pi]; double dx = w.x - n.x, dy = w.y - n.y, d = U.Hypot(dx, dy);
            if (d < 0.45) { n.pi++; if (n.pi >= n.path.Count) { n.path = null; return true; } return false; }
            Steer(n, dx / d * speed, dy / d * speed, dt);
            n.stuck = n.speed < speed * 0.2 ? n.stuck + dt : 0; if (n.stuck > 0.8) { n.path = null; n.stuck = 0; n.pathT = 0; }
            return false;
        }
        static void Steer(Npc n, double vx, double vy, double dt) { double a = 1 - Math.Exp(-dt * 9); n.vx += (vx - n.vx) * a; n.vy += (vy - n.vy) * a; }
        static void FaceMove(Npc n, double dt, double k) { if (n.speed > 0.4) n.yaw = U.TurnTo(n.yaw, Math.Atan2(n.vy, n.vx), k * dt); }

        public static void Step(RaidRoom room, Npc n, double dt, double near)
        {
            n.fireT += dt; n.meleeT += dt; n.hurtT += dt; n.revealT -= dt;
            if (near > ACTIVE && n.target == null) { n.vx = n.vy = n.speed = 0; return; }
            var d = n.d; var r = room.rng; n.cd -= dt; n.special -= dt; n.strafeT -= dt;
            if ((n.think -= dt) <= 0)
            {
                n.think = 0.16 + r.F() * 0.08; var e = Look(room, n, out double k);
                if (e != null)
                {
                    n.aware += 0.2 / (0.25 + k / 26 * 0.9) * (n.state == "alert" ? 2 : 1);
                    if (n.aware >= 1 || n.target != null || k < 3.5) { if (n.target == null || (e != n.target && k < U.Dist(n, n.target) * 0.6)) Acquire(room, n, e); n.aware = 1; }
                    if (e == n.target) { n.vis = true; n.last = new Pt(e.x, e.y); n.lostT = 0; } else n.vis = false;
                }
                else { n.vis = false; n.aware = Math.Max(0, n.aware - 0.06); }
            }
            if (n.target != null && n.target.dead) { n.target = null; n.state = "return"; n.path = null; }

            if (n.target != null) { if (n.gun != null) FightGun(room, n, dt); else FightMelee(room, n, dt); }
            else if (n.state == "alert")
            {
                n.alertT -= dt; bool done = n.dest == null || Follow(room, n, n.dest.x, n.dest.y, d.speed * 0.8, dt); FaceMove(n, dt, 5);
                if (done) { n.yaw += Math.Sin(room.t * 1.7 + n.nid) * dt * 1.6; Steer(n, 0, 0, dt); }
                if (n.alertT <= 0) { n.state = "return"; n.path = null; }
            }
            else if (n.state == "return") { if (Follow(room, n, n.home.x, n.home.y, d.speed * 0.55, dt)) n.state = "idle"; FaceMove(n, dt, 4); }
            else Idle(room, n, dt);

            if (n.charge is { } c) { c.t -= dt; n.vx = c.dx * c.v; n.vy = c.dy * c.v; n.charge = c.t <= 0 ? null : c; }
            foreach (var m in room.npcs) if (m != n && !m.dead) { double dx = n.x - m.x, dy = n.y - m.y, q = dx * dx + dy * dy, R = n.r + m.r + 0.12; if (q < R * R && q > 1e-6) { double k = Math.Sqrt(q), f = (R - k) / k * 0.5; n.x += dx * f; n.y += dy * f; } }
            double ox = n.x, oy = n.y; n.x += n.vx * dt; n.y += n.vy * dt; room.space.Resolve(n, n.r); n.speed = U.Dist(ox, oy, n.x, n.y) / dt;
            if (n.charge != null && n.speed < 2) n.charge = null;
            if (d.cloak) { double k = n.target != null && U.Dist(n, n.target) < 4.5 ? 1 : n.revealT > 0 || n.meleeT < 0.8 ? 0.9 : 0.08; n.cloak += (k - n.cloak) * Math.Min(1, dt * 4); }
        }

        static void Idle(RaidRoom room, Npc n, double dt)
        {
            var r = room.rng;
            if (n.hunt) { Player b = null; double bd = 1e9; foreach (var p in room.players.Values) { double k = U.Dist(p, n); if (!p.dead && k < bd) { bd = k; b = p; } } if (b != null) { Follow(room, n, b.x, b.y, n.d.speed * 0.75, dt); FaceMove(n, dt, 6); return; } }
            if (n.queue) { Steer(n, 0, 0, dt); return; }
            if (n.dest != null) { if (Follow(room, n, n.dest.x, n.dest.y, n.d.loop ? 1.3 : n.d.speed * 0.38, dt)) { n.dest = null; n.wait = r.Range(2, 7); } FaceMove(n, dt, 4); return; }
            Steer(n, 0, 0, dt);
            if ((n.wait -= dt) > 0) { if (n.gun != null) n.yaw += Math.Sin(room.t * 0.6 + n.nid * 1.7) * dt * 0.5; return; }
            // «Соседи» ходят между двумя точками, остальные обходят округу
            if (n.d.loop) { n.loopA ??= r.F() * U.TAU; n.side = !n.side; double k = n.side ? 5 : -5; n.dest = new Pt(n.home.x + Math.Cos(n.loopA.Value) * k, n.home.y + Math.Sin(n.loopA.Value) * k); }
            else { double a = r.F() * U.TAU, k = r.Range(1, n.roam); n.dest = new Pt(n.home.x + Math.Cos(a) * k, n.home.y + Math.Sin(a) * k); }
            if (!room.space.Walkable(n.dest.x, n.dest.y)) { n.dest = null; n.wait = 0.5; }
        }
        static void Search(RaidRoom room, Npc n, double dt)
        {
            n.lostT += dt; bool at = n.last != null && Follow(room, n, n.last.x, n.last.y, n.d.speed * (n.gun != null ? 0.8 : 1), dt);
            if (at) n.yaw += Math.Sin(n.lostT * 2 + n.nid) * dt * 2.2; else FaceMove(n, dt, 7);
            if (n.lostT > (n.gun != null ? 8 : 6)) { n.target = null; n.aware = 0.4; n.state = "return"; n.path = null; n.charge = null; }
        }
        static void FightGun(RaidRoom room, Npc n, double dt)
        {
            var t = n.target; var r = room.rng; var g = n.gun; double k = U.Dist(n, t), ang = Math.Atan2(t.y - n.y, t.x - n.x);
            if (n.reload > 0 && (n.reload -= dt) <= 0) n.mag = g.mag;
            if (!n.vis) { n.react = Math.Max(n.react, 0.25); Search(room, n, dt); return; }
            if ((n.errT -= dt) <= 0) { n.errT = r.Range(0.25, 0.55); n.err = (r.F() + r.F() - 1) * n.d.aim * (1 + t.speed * 0.13) * (t.sprint ? 1.25 : 1); }
            n.yaw = U.TurnTo(n.yaw, ang + n.err, n.d.turn * dt); double pref = Pref(g.cls);
            if (n.strafeT <= 0) { n.strafeT = r.Range(0.7, 2); n.strafe = r.Chance(0.3) ? 0 : r.Sign(); }
            if (k > pref * 1.3) Follow(room, n, t.x, t.y, n.d.speed * (n.burst > 0 ? 0.6 : 0.9), dt);
            else { n.path = null; double back = k < pref * 0.5 ? -0.8 : 0, side = n.strafe * (n.reload > 0 ? 0.85 : 0.5), v = n.d.speed; Steer(n, (Math.Cos(ang) * back - Math.Sin(ang) * side) * v, (Math.Sin(ang) * back + Math.Cos(ang) * side) * v, dt); }
            if ((n.react -= dt) > 0 || n.reload > 0 || n.cd > 0) return;
            if (Math.Abs(U.AngDiff(n.yaw, ang)) > 0.16 || k > g.range * 1.15) return;
            if (n.mag <= 0) { n.reload = g.reload * 1.25; room.Emit(new Ev { t = "reload", who = n.id, x = n.x, y = n.y, dur = n.reload }); return; }
            if (n.burst <= 0) { var (a, b) = Burst(g.cls); n.burst = r.Int(a, b); }
            n.mag--; n.burst--; n.fireT = 0; n.cd = n.burst > 0 ? 60 / Math.Min(g.rpm, 700) : r.Range(0.55, 1.25) * (g.cls == "sniper" ? 2 : 1);
            room.Shoot(n, g, n.yaw, g.spread * 1.15, g.dmg, Data.items["ammo" + g.cal + "_" + Math.Min(3, n.d.tier)].pen);
        }
        static void FightMelee(RaidRoom room, Npc n, double dt)
        {
            var t = n.target; var a = n.d.atk; double k = U.Dist(n, t), ang = Math.Atan2(t.y - n.y, t.x - n.x), reach = a.range + (t is Npc ? t.r : 0.4) * 0.5; void Growl() => room.Emit(new Ev { t = "growl", x = n.x, y = n.y, type = n.type });
            if (!n.vis && k > 3) { Search(room, n, dt); return; }
            if (n.charge == null) n.yaw = U.TurnTo(n.yaw, ang, (n.wind > 0 ? 2.5 : 8) * dt);
            if (n.wind > 0)
            { // замах: после него удар проходит, если цель всё ещё рядом
                Steer(n, 0, 0, dt);
                if ((n.wind -= dt) <= 0)
                {
                    n.meleeT = 0;
                    if (n.windKind == "charge") { n.charge = (Math.Cos(n.yaw), Math.Sin(n.yaw), a.charge, 1.1); n.hitOnce = false; Growl(); }
                    else if (k < reach * 1.25 && Math.Abs(U.AngDiff(n.yaw, ang)) < 1) HitMelee(room, n, t, 1);
                    n.cd = a.cd;
                }
                return;
            }
            if (n.charge != null) { if (!n.hitOnce && k < reach + 0.3) { n.hitOnce = true; HitMelee(room, n, t, 1.3); } return; }
            if (k < reach) { n.path = null; Steer(n, 0, 0, dt); if (n.cd <= 0) { n.wind = a.wind; n.windKind = "hit"; Growl(); } return; }
            if (a.charge > 0 && n.special <= 0 && k > 5 && k < 14 && n.vis) { n.special = 5; n.wind = 0.6; n.windKind = "charge"; Growl(); return; }
            if ((n.d.crawl || n.d.rig == "dog") && n.special <= 0 && k > 2.4 && k < 5.5 && n.vis) { n.special = room.rng.Range(2.5, 4); n.charge = (Math.Cos(ang), Math.Sin(ang), n.d.speed * 1.55, 0.42); n.hitOnce = false; n.meleeT = 0; return; }
            // Дворняги заходят с боков, пока ждут своей очереди
            if (n.d.rig == "dog" && n.cd > 0 && k < 5) { double s = (n.nid % 2 != 0 ? 1 : -1) * 0.8; Steer(n, (Math.Cos(ang) * 0.25 - Math.Sin(ang) * s) * n.d.speed, (Math.Sin(ang) * 0.25 + Math.Cos(ang) * s) * n.d.speed, dt); return; }
            Follow(room, n, t.x, t.y, n.d.speed * (n.d.loop && k > 9 ? 0.6 : 1), dt);
        }
        static void HitMelee(RaidRoom room, Npc n, Ent t, double m)
        {
            room.Damage(t, n.d.atk.dmg * m * (t is Npc ? 0.6 : 1), new Hurt { kind = "melee", src = n, pen = U.Clamp(n.d.tier * 0.06, 0, 0.4), at = true, x = t.x, y = t.y });
            if (n.d.atk.burn > 0 && t is Player p) p.burn = Math.Max(p.burn, n.d.atk.burn);
        }
    }
}
