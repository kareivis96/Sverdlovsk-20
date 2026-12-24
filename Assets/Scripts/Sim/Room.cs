// Комната: общая логика бара и рейда. Хранит сущности, двигает их шагами фиксированной длины и складывает события в очередь.
// Комната ничего не знает о графике. Клиент читает состояние, а меняет его только командами.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    /// <summary>Событие для клиента: звук, вспышка, сообщение. Заполнены только поля, нужные этому виду.</summary>
    public sealed class Ev
    {
        public string t, who, type, cls, @base, cat, kind, id, name, icon, text, title, rig; public double x, y, yaw, dx, dy, dmg, dur, fx, fy, r, fame; public bool hasFrom, silent, npc, player, byPlayer, blood, big, siren;
        public int tier, i, prog, n; public Up up; public Summary summary;
    }
    public sealed class Summary { public string result, exit, by; public double time, fame, gain; public int kills, notes; public List<Up> ups; }
    public sealed class PlayerInput { public double mx, my, yaw; public bool sprint, fire, aim; }
    public sealed class RollState { public double t, T, dx, dy; }
    public sealed class ReloadState { public double t, total; public string ammo; }
    public sealed class UseState { public double t, total; public string id; }
    public sealed class HealState { public double t, rate; }
    public sealed class RunStats { public int kills, notes; public double fame, dealt; public List<Up> ups = new List<Up>(); }
    public sealed class ExitState { public Exit e; public string block; public double t; }

    public abstract class Ent : Pt
    {
        public string id, faction; public double vx, vy, yaw, face, hp = 100, maxhp = 100, speed, fireT = 9, meleeT = 9, hurtT = 9, deadT, r = Room.PLAYER_R; public bool dead, sprint;
        /// <summary>Состояние прошлого шага: клиент плавно ведёт фигуру между двумя шагами.</summary>
        public double px, py, pface, proll;
        public abstract double Prot { get; }
    }
    public sealed class Player : Ent
    {
        public Profile p; public PlayerInput input = new PlayerInput(); public Derived st; public double stam = 100, stamWait, cd, bloom, burn, dryT, slow, infect, entryValue, enterT; public string active = "w1", anomaly;
        public RollState roll; public ReloadState reload; public UseState use; public HealState heal; public List<Buff> buffs = new List<Buff>(); public Cont open; public Area area; public ExitState exit; public bool gone; public Summary summary; public bool saved; public RunStats run = new RunStats();
        public override double Prot => p.Derive(buffs).prot;
    }
    public sealed class Npc : Ent
    {
        public int nid; public string type, gunId, state = "idle", area, windKind; public EnemyDef d; public ItemDef gun; public int mag, burst, pi; public LostKit kit; public Pt home, last, dest, pd; public double roam; public Ent target; public List<Pt> path; public double? loopA;
        public double aware, lostT, react, err, errT, cd, reload, strafe = 1, strafeT, wait, pathT, think, wind, special, cloak = 1, revealT, alertT, stuck; public (double dx, double dy, double v, double t)? charge; public bool queue, hunt, vis, hitOnce, side;
        public override double Prot => d.prot;
    }
    public sealed class Cont : Pt { public int id, tier, stamp, note = -1; public string type, name, area, body; public double rot, revT, born; public Grid grid; public bool searched, opened; }
    public sealed class Mark : Pt { public int id; public string quest, item, area, who; }
    public sealed class Near { public string kind, label; public Cont cont; public Mark mark; public Act act; public bool empty; public Pt At => cont != null ? cont : mark != null ? mark : act; }
    public sealed class Bullet { public double x, y, x0, y0, dx, dy, v, d, max, eff, dmg, pen; public Ent src; public int id, tier; public bool low, dead; public string cls; }
    public struct Hurt { public string kind; public Ent src; public double pen, x, y, dx, dy; public bool at; }

    public abstract class Room
    {
        public const double PLAYER_R = 0.42, WALK = 4.3, SPRINT = 7, ROLL_T = 0.6, ROLL_V = 8.2, ROLL_COST = 24, SPRINT_COST = 13, STAM_REGEN = 17;
        public readonly MapData map; public readonly Space space; public double t; public readonly Rng rng; public string kind => map.kind;
        public readonly Dictionary<string, Player> players = new Dictionary<string, Player>(); public List<Npc> npcs = new List<Npc>(); public List<Bullet> bullets = new List<Bullet>(); public List<Cont> conts = new List<Cont>(); public List<Ev> events = new List<Ev>();
        protected int ids = 1;

        protected Room(MapData map) { this.map = map; space = map.space; rng = new Rng(unchecked((uint)((long)map.seed * 7919))); }
        public void Emit(Ev e) => events.Add(e);
        public int Id() => ids++;

        public Player AddPlayer(string id, Profile p)
        {
            var s = map.start; var pl = new Player { id = id, faction = "player", p = p, x = s.x, y = s.y, yaw = map.startYaw ?? Math.Atan2(map.size / 2 - s.y, map.size / 2 - s.x), active = p.Armed("w1") ? "w1" : p.Armed("w2") ? "w2" : p.equip["knife"] != null ? "knife" : p.equip["w1"] != null ? "w1" : "w2" };
            pl.input.yaw = pl.face = pl.pface = pl.yaw; pl.px = pl.x; pl.py = pl.y; players[id] = pl; return pl;
        }
        public Item Weapon(Player pl) => pl.p.equip[pl.active];

        /* ---------- Команды игрока ---------- */
        public void SelectSlot(Player pl, string slot)
        {
            if (pl.dead || pl.p.equip[slot] == null || pl.active == slot) return;
            pl.active = slot; pl.reload = null; pl.use = null; pl.cd = Math.Max(pl.cd, 0.35); Emit(new Ev { t = "swap", who = pl.id, x = pl.x, y = pl.y });
        }
        public void StartRoll(Player pl)
        {
            if (pl.dead || pl.roll != null || pl.stam < ROLL_COST || (kind == "bar" && pl.use != null)) return;
            double mx = pl.input.mx, my = pl.input.my, c = Math.Cos(pl.yaw), s = Math.Sin(pl.yaw), L = U.Hypot(mx, my);
            double dx = L > 0 ? (c * my - s * mx) / L : Math.Cos(pl.face), dy = L > 0 ? (s * my + c * mx) / L : Math.Sin(pl.face);
            pl.roll = new RollState { T = ROLL_T, dx = dx, dy = dy }; pl.stam -= ROLL_COST; pl.stamWait = 0.8; pl.reload = null; pl.use = null; Emit(new Ev { t = "roll", who = pl.id, x = pl.x, y = pl.y });
        }
        public void StartReload(Player pl)
        {
            var it = Weapon(pl); if (pl.dead || it == null || it.d.cat != "weapon" || pl.reload != null || pl.roll != null || it.mag >= it.d.mag) return;
            string best = PickAmmo(pl, it);
            if (best == null) { if (pl.dryT <= 0) { Emit(new Ev { t = "noammo", who = pl.id }); pl.dryT = 1.2; } return; }
            pl.reload = new ReloadState { total = it.d.reload, ammo = best }; pl.use = null; Emit(new Ev { t = "reload", who = pl.id, x = pl.x, y = pl.y, dur = it.d.reload });
        }
        /// <summary>Тот же тип, что в магазине, если он есть в сумке; иначе лучший из имеющихся.</summary>
        static string PickAmmo(Player pl, Item it)
        {
            var g = pl.p.Bags(); if (it.mag > 0 && it.magId != null && Inv.Count(g, o => o.id == it.magId) > 0) return it.magId;
            for (int t = 5; t > 0; t--) { string id = "ammo" + it.d.cal + "_" + t; if (Inv.Count(g, o => o.id == id) > 0) return id; }
            return null;
        }
        void FinishReload(Player pl)
        {
            var it = Weapon(pl); var g = pl.p.Bags(); string id = pl.reload.ammo;
            if (it.magId != id && it.mag > 0) { Inv.Give(g, it.magId, it.mag); it.mag = 0; }
            int need = it.d.mag - it.mag, left = Inv.Consume(g, id, need); it.mag += need - left; it.magId = id; pl.reload = null;
        }
        public void UseQuick(Player pl, int i) { if (pl.dead || i < 0 || i >= pl.p.Derive(pl.buffs).quick || i >= pl.p.quick.Length) return; if (pl.p.quick[i] != null) UseItem(pl, pl.p.quick[i]); }
        public bool UseItem(Player pl, string id)
        {
            if (!Data.items.TryGetValue(id, out var d) || (d.cat != "med" && d.cat != "food") || pl.use != null || pl.roll != null || Inv.Count(pl.p.Bags(), o => o.id == id) == 0) return false;
            pl.use = new UseState { id = id, total = d.use }; pl.reload = null; Emit(new Ev { t = "use", who = pl.id, cat = d.cat, x = pl.x, y = pl.y }); return true;
        }
        void FinishUse(Player pl)
        {
            var d = Data.items[pl.use.id]; pl.use = null; if (Inv.Consume(pl.p.Bags(), d.id, 1) > 0) return;
            if (d.cat == "med") { pl.heal = new HealState { rate = d.heal / d.dur, t = d.dur }; pl.burn = 0; }
            else { pl.buffs.RemoveAll(b => b.id == d.id); pl.buffs.Add(new Buff { id = d.id, buff = d.buff, t = d.dur, dur = d.dur }); }
        }

        /* ---------- Шаг симуляции ---------- */
        public void Step(double dt)
        {
            t += dt;
            foreach (var pl in players.Values) { pl.px = pl.x; pl.py = pl.y; pl.pface = pl.face; pl.proll = pl.roll?.t ?? 0; }
            foreach (var n in npcs) { n.px = n.x; n.py = n.y; n.pface = n.yaw; }
            foreach (var pl in players.Values) if (!pl.dead) StepPlayer(pl, dt);
            Update(dt); StepBullets(dt);
        }
        protected virtual void Update(double dt) { }
        public virtual void Noise(double x, double y, double R, Ent src) { }
        protected virtual void OnNpcHurt(Npc n, Hurt o) { }
        protected virtual void OnNpcDeath(Npc n, Hurt o) { }
        public virtual void OnPlayerDeath(Player p, Hurt o) { }
        public abstract Near Nearest(Player p);

        void StepPlayer(Player pl, double dt)
        {
            var i = pl.input; var st = pl.p.Derive(pl.buffs); var knife = pl.active == "knife" ? pl.p.equip["knife"]?.d : null;
            pl.st = st; pl.yaw = i.yaw; pl.fireT += dt; pl.meleeT += dt; pl.hurtT += dt; pl.dryT -= dt; pl.cd -= dt; pl.bloom = Math.Max(0, pl.bloom - dt * 0.22); pl.slow = Math.Max(0, pl.slow - dt);
            if (pl.p.equip[pl.active] == null) { foreach (var k in new[] { "w1", "w2", "knife" }) if (pl.p.equip[k] != null) { pl.active = k; break; } pl.reload = null; }
            if (i.fire) pl.sprint = false;

            double L = U.Hypot(i.mx, i.my), dx = 0, dy = 0;
            if (L > 0.01) { double c = Math.Cos(pl.yaw), s = Math.Sin(pl.yaw), k = 1 / Math.Max(1, L); dx = (c * i.my - s * i.mx) * k; dy = (s * i.my + c * i.mx) * k; L = Math.Min(1, L); }
            // Спринт: персонаж смотрит только туда, куда бежит
            pl.sprint = i.sprint && L > 0.1 && !i.fire && pl.use == null && st.over < 0.25 && (pl.sprint ? pl.stam > 0 : pl.stam > 12);
            double v = (pl.sprint ? SPRINT : WALK) * st.speed * (knife != null ? 1 + knife.move : 1);
            if (i.aim && !pl.sprint) v *= 0.6; if (pl.use != null) v *= 0.6; if (pl.slow > 0) v *= 0.4;
            if (pl.roll != null)
            {
                pl.roll.t += dt; double k = 1 - pl.roll.t / ROLL_T * 0.35; pl.vx = pl.roll.dx * ROLL_V * k; pl.vy = pl.roll.dy * ROLL_V * k;
                pl.face = U.TurnTo(pl.face, Math.Atan2(pl.roll.dy, pl.roll.dx), 30 * dt); if (pl.roll.t >= ROLL_T) pl.roll = null;
            }
            else
            {
                double a = 1 - Math.Exp(-dt * 14); pl.vx += (dx * v - pl.vx) * a; pl.vy += (dy * v - pl.vy) * a;
                pl.face = U.TurnTo(pl.face, pl.sprint ? Math.Atan2(dy, dx) : pl.yaw, (pl.sprint ? 12 : 20) * dt);
            }
            if (pl.sprint) { pl.stam -= SPRINT_COST * dt; pl.stamWait = 0.5; } else if ((pl.stamWait -= dt) <= 0) pl.stam += STAM_REGEN * st.stam * dt * (L != 0 ? 0.75 : 1);
            pl.stam = U.Clamp(pl.stam, 0, 100); pl.x += pl.vx * dt; pl.y += pl.vy * dt; space.Resolve(pl, PLAYER_R); pl.speed = U.Hypot(pl.vx, pl.vy);

            if (pl.reload != null && (pl.reload.t += dt) >= pl.reload.total) FinishReload(pl);
            if (pl.use != null && (pl.use.t += dt) >= pl.use.total) FinishUse(pl);
            if (pl.heal != null) { pl.hp = Math.Min(100, pl.hp + pl.heal.rate * dt); if ((pl.heal.t -= dt) <= 0) pl.heal = null; }
            if (st.regen != 0) pl.hp = Math.Min(100, pl.hp + st.regen * dt);
            foreach (var b in pl.buffs) b.t -= dt; pl.buffs.RemoveAll(b => b.t <= 0);
            if (pl.burn > 0) { pl.burn -= dt; Damage(pl, 5 * dt, new Hurt { kind = "burn" }); }
            if (i.fire && kind != "bar") Attack(pl, st);
            if (pl.open != null && U.Dist(pl, pl.open) > 3.4) { pl.open = null; Emit(new Ev { t = "closeloot", who = pl.id }); }
        }
        static double Bloom(string cls) => cls == "assault" ? 0.013 : cls == "smg" ? 0.011 : cls == "pistol" ? 0.018 : cls == "shotgun" ? 0.04 : 0.05;
        void Attack(Player pl, Derived st)
        {
            if (pl.cd > 0 || pl.roll != null || pl.use != null || pl.reload != null || Math.Abs(U.AngDiff(pl.face, pl.yaw)) > 0.35) return;
            var it = Weapon(pl); if (it == null || it.d.cat == "optic") return; // в бинокль только смотрят
            if (pl.active == "knife")
            {
                pl.cd = it.d.rate; pl.meleeT = 0; Emit(new Ev { t = "slash", who = pl.id, x = pl.x, y = pl.y });
                for (int q = 0, c = npcs.Count; q < c; q++) { var n = npcs[q]; if (!n.dead && U.Dist(n, pl) < 1.9 + n.r && Math.Abs(U.AngDiff(pl.yaw, Math.Atan2(n.y - pl.y, n.x - pl.x))) < 0.9) Damage(n, it.d.dmg, new Hurt { kind = "melee", src = pl, pen = 0.4, at = true, x = n.x, y = n.y }); }
                return;
            }
            if (it.mag <= 0) { StartReload(pl); if (pl.reload == null && pl.dryT < 0.9) { Emit(new Ev { t = "dry", x = pl.x, y = pl.y }); pl.cd = 0.4; } return; }
            var w = it.d; var ws = pl.p.WeaponStats(it); Data.items.TryGetValue(it.magId ?? "", out var a); double mul = a?.dmgMul ?? 1, pen = a?.pen ?? 0;
            it.mag--; pl.cd = 60 / w.rpm; pl.fireT = 0;
            double move = 1 + pl.speed / WALK * 0.7, spread = (ws.spread * move * (pl.input.aim ? 0.5 : 1) + pl.bloom) * (1 - st.aim);
            Shoot(pl, w, pl.yaw, spread, ws.dmg * mul, pen); pl.bloom = Math.Min(0.13, pl.bloom + Bloom(w.cls)); Noise(pl.x, pl.y, w.noise, pl);
        }
        public virtual void Shoot(Ent e, ItemDef w, double yaw, double spread, double dmg, double pen)
        {
            double cx = Math.Cos(yaw), cy = Math.Sin(yaw), m = Math.Min(0.85, Math.Max(0.05, space.Ray(e.x, e.y, cx, cy, 0.85) - 0.05)), x = e.x + cx * m, y = e.y + cy * m;
            for (int i = 0; i < w.pellets; i++)
            {
                double g = (rng.F() + rng.F() - 1) * spread * (w.pellets > 1 ? 1.25 : 1), a = yaw + g;
                bullets.Add(new Bullet { id = Id(), x = x, y = y, x0 = x, y0 = y, dx = Math.Cos(a), dy = Math.Sin(a), v = w.speed * rng.Range(0.95, 1.05), max = w.range * 1.5, eff = w.range, dmg = dmg, pen = pen, src = e, tier = w.tier, low = rng.Chance(0.45), cls = w.cls });
            }
            Emit(new Ev { t = "shot", who = e.id, x = x, y = y, yaw = yaw, cls = w.cls, silent = w.silent, @base = w.@base, npc = e is Npc });
        }

        void StepBullets(double dt)
        {
            for (int q = 0, cnt = bullets.Count; q < cnt; q++)
            {
                var b = bullets[q]; double len = b.v * dt, minH = b.low && b.d > 2.5 ? 0.8 : 1.2, best = space.Ray(b.x, b.y, b.dx, b.dy, len, minH); Ent hit = null; bool wall = best < len - 1e-6;
                void Test(Ent e, double r)
                {
                    if (e == b.src || e.dead || e.faction == b.src.faction) return;
                    double ox = e.x - b.x, oy = e.y - b.y, tt = ox * b.dx + oy * b.dy; if (tt < -r || tt > best + r) return;
                    double c = Math.Abs(ox * b.dy - oy * b.dx); if (c < r) { double h = Math.Max(0, tt - Math.Sqrt(r * r - c * c)); if (h < best) { best = h; hit = e; } }
                }
                foreach (var n in npcs) Test(n, n.r + 0.06); foreach (var p in players.Values) Test(p, PLAYER_R);
                b.x += b.dx * best; b.y += b.dy * best; b.d += best;
                if (hit != null)
                {
                    double fall = b.d > b.eff ? Math.Max(0.35, 1 - (b.d - b.eff) / b.eff) : 1;
                    Damage(hit, b.dmg * fall * (b.src is Npc ? (hit is Npc ? 0.4 : 0.6) : 1), new Hurt { kind = "bullet", src = b.src, pen = b.pen, at = true, x = b.x, y = b.y, dx = b.dx, dy = b.dy }); b.dead = true;
                }
                else if (wall) { Emit(new Ev { t = "impact", x = b.x, y = b.y, dx = b.dx, dy = b.dy }); b.dead = true; }
                else if (b.d >= b.max) b.dead = true;
            }
            bullets.RemoveAll(b => b.dead);
        }

        /// <summary>Весь урон проходит здесь. kind: bullet, melee, burn, anom, infect.</summary>
        public void Damage(Ent e, double amount, Hurt o)
        {
            if (e.dead || kind == "bar") return;
            var pl = e as Player; bool direct = o.kind == "bullet" || o.kind == "melee";
            if (pl != null && pl.roll != null && pl.roll.t < ROLL_T * 0.7 && direct) return;
            double prot = direct ? e.Prot * (1 - o.pen) : o.kind == "anom" && pl != null ? pl.p.Derive(pl.buffs).anom : 0, dmg = amount * (1 - prot);
            e.hp -= dmg; if (o.kind != "burn" && o.kind != "infect") e.hurtT = 0;
            if (direct)
            {
                Emit(new Ev { t = "hit", who = e.id, player = pl != null, x = o.at ? o.x : e.x, y = o.at ? o.y : e.y, dx = o.dx, dy = o.dy, dmg = dmg, byPlayer = o.src is Player, hasFrom = o.src != null, fx = o.src?.x ?? 0, fy = o.src?.y ?? 0, blood = (e as Npc)?.d.outfit != "welder" });
                if (o.src is Player s) s.run.dealt += dmg;
            }
            if (e is Npc n) OnNpcHurt(n, o);
            if (e.hp <= 0) { e.hp = 0; e.dead = true; e.deadT = t; if (pl != null) OnPlayerDeath(pl, o); else OnNpcDeath((Npc)e, o); }
        }

        /// <summary>Бросает предмет рядом с игроком: в существующую кучу или в новую.</summary>
        public Cont DropNear(Player pl, Item it)
        {
            Cont c = null; foreach (var k in conts) if (k.type == "ground" && U.Dist(k, pl) < 1.6 && k.grid.HasSpot(it)) { c = k; break; }
            if (c == null) { c = new Cont { id = Id(), type = "ground", name = "Вещи на земле", x = pl.x + Math.Cos(pl.face) * 0.7, y = pl.y + Math.Sin(pl.face) * 0.7, rot = pl.face, grid = new Grid(8, 8) }; space.Resolve(c, 0.3); conts.Add(c); }
            c.grid.Add(it); c.stamp++; Emit(new Ev { t = "drop", x = c.x, y = c.y }); return c;
        }
        /// <summary>Рюкзак сбрасывается вместе с содержимым.</summary>
        public bool DropPack(Player pl)
        {
            var pk = pl.p.equip["pack"]; if (pk == null) return false; var d = pk.d; var g = new Grid(Math.Max(d.gw, d.w), d.gh + d.h);
            foreach (var o in pk.grid.items) g.Place(o, o.x, o.y, o.r); g.Place(new Item(pk.id), 0, d.gh, 0); pl.p.equip["pack"] = null;
            conts.Add(new Cont { id = Id(), type = "packdrop", tier = d.tier, name = d.name + " на земле", x = pl.x, y = pl.y, rot = pl.face, grid = g, searched = true }); Emit(new Ev { t = "drop", x = pl.x, y = pl.y }); return true;
        }
    }
}
