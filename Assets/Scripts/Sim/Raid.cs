// Рейд как комната: враги, контейнеры, выходы, заражение, аномалии, события по времени.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    public sealed partial class RaidRoom : Room
    {
        public const double EXIT_OPEN = 300, RAID_TIME = 1500, EXIT_HOLD = 6, REVEAL = 0.42;
        public double sight; public List<Exit> exits; public List<Anom> anoms; public List<Mark> marks = new List<Mark>(); public List<(double x, double y, double t)> pings = new List<(double, double, double)>();
        public bool exitsOpen; public int pathBudget; public Cont probe; double probeT, hootT; int warned;

        public RaidRoom(int seed) : this(MapGen.GenerateRaid(seed)) { }
        public RaidRoom(MapData m) : base(m)
        {
            sight = Sight(m.weather);
            exits = m.exits; foreach (var e in exits) e.id = Id(); anoms = m.anoms; foreach (var a in anoms) a.phase = rng.F() * 5;
            var lr = new Rng(unchecked((uint)(m.seed ^ 0x5bd1e995))); var mr = new Rng(unchecked((uint)(m.seed ^ 0x3c6ef372)));
            foreach (var c in m.conts) { var d = Data.containers[c.type]; conts.Add(Fill(new Cont { id = Id(), type = c.type, name = d.name, x = c.x, y = c.y, rot = c.rot, area = c.area }, Data.RollContainer(lr, c.type, c.tier).Concat(Data.RollMods(mr, c.type, c.tier)), d.w, d.h)); }
            foreach (var a in m.arts) { var it = Data.RollCat(lr, "artifact", a.tier); var d = Data.items[it.id]; conts.Add(Fill(new Cont { id = Id(), type = "art", tier = d.tier, name = d.name, x = a.x, y = a.y }, new List<Roll> { it }, 2, 2, false)); }
            foreach (var s in m.spawns) npcs.Add(Ai.Make(this, s));
            probeT = rng.Range(110, 260); hootT = rng.Range(330, 700);
        }
        Cont Fill(Cont c, IEnumerable<Roll> list, int w, int h, bool hide = true)
        {
            c.grid = new Grid(w, h); c.searched = !hide;
            foreach (var l in list) { if (l.note >= 0) { c.note = l.note; continue; } var it = new Item(l.id, l.n) { hid = hide }; c.grid.Add(it); /* не поместилось, значит предмета просто нет */ }
            return c;
        }
        public void Enter(Player pl)
        {
            var p = pl.p; p.raids++; pl.entryValue = Carried(p); pl.enterT = t;
            // Вещи, потерянные в прошлом рейде, может носить Дублёр
            if (map.only == null && p.lost != null && rng.Chance(0.4))
            {
                var A = rng.Pick(map.areas); var s = rng.Pick(A.spots); var n = Ai.Make(this, new Spawn { type = "double", x = s.x, y = s.y, roam = 12, area = A.key, gun = p.lost.gun, kit = p.lost });
                int i = space.NearestFree(n.x, n.y); if (i >= 0) { var q = space.CellPt(i); n.x = q.x; n.y = q.y; Drop(n); } npcs.Add(n); p.lost = null;
            }
            foreach (var a in p.active)
            {
                var q = Data.quests[a.id]; if (q.type != "mark" || Inv.Count(new List<Grid>(p.Bags()) { p.stash }, o => o.id == q.item) > 0) continue;
                var A = map.areas.Find(x => x.key == q.area); if (A == null) continue; var s = rng.Pick(A.marks); marks.Add(new Mark { id = Id(), quest = a.id, item = q.item, x = s.x, y = s.y, area = A.key, who = pl.id });
            }
        }
        static double Carried(Profile p) { double v = 0; foreach (var s in Profile.SLOTS) if (p.equip[s] != null) v += Inv.Value(p.equip[s]); foreach (var o in p.pockets.items) v += Inv.Value(o); return v; }

        public override void Noise(double x, double y, double R, Ent src) { Ai.HearNoise(this, x, y, R, src); pings.Add((x, y, t)); }
        protected override void OnNpcHurt(Npc n, Hurt o) => Ai.Hurt(this, n, o);
        protected override void Footfall(Player p, double R) => Ai.HearSteps(this, p, R);
        public override void Shoot(Ent e, ItemDef w, double x, double y, double z, double yaw, double pitch, double spread, double dmg, double pen, double kickP = 0, double kickY = 0, uint luck = 0) { base.Shoot(e, w, x, y, z, yaw, pitch, spread, dmg, pen, kickP, kickY, luck); if (e is Npc) { pings.Add((e.x, e.y, t)); if (rng.Chance(0.2)) Ai.HearNoise(this, e.x, e.y, w.noise * 0.5, e); } }

        protected override void Update(double dt)
        {
            pathBudget = 3; var pls = players.Values.Where(p => !p.dead && !p.gone).ToList();
            for (int i = 0, c = npcs.Count; i < c; i++) { var n = npcs[i]; if (n.dead) continue; if (calm) { n.vx = n.vy = n.speed = 0; n.fireT += dt; n.meleeT += dt; n.hurtT += dt; continue; } double near = 1e9; foreach (var p in pls) near = Math.Min(near, U.Dist(p, n)); Ai.Step(this, n, dt, near); }
            foreach (var p in pls) { Hazards(p, dt); Extraction(p, dt); Reveal(p, dt); }
            if (pings.Count > 0 && t - pings[0].t > 2.5) pings.RemoveAt(0);
            // Расписание рейда
            if (!exitsOpen && t >= EXIT_OPEN) { exitsOpen = true; News("exit", "Открылись все окна. Выйти можно через любое, отметки на карте.", true); }
            if (probeT > 0 && t > probeT) { probeT = 0; DropProbe(); }
            if (hootT > 0 && t > hootT) { hootT = 0; if (map.only == null) Hoot(pls); }
            double left = RAID_TIME - t;
            if (left < 300 && warned < 1) { warned = 1; News("siren", "До Повтора пять минут. Кто не вышел, останется в городе.", true, true); }
            if (left < 60 && warned < 2) { warned = 2; News("siren", "До Повтора одна минута.", true, true); }
            if (left <= 0) foreach (var p in pls) if (!p.dead && !p.gone) { p.dead = true; p.hp = 0; OnPlayerDeath(p, new Hurt { kind = "repeat" }); }
        }
        void News(string icon, string text, bool big = false, bool siren = false) => Emit(new Ev { t = "news", icon = icon, text = text, big = big, siren = siren });
        void DropProbe()
        {
            var m = map;
            for (int i = 0; i < 60; i++)
            {
                var rd = rng.Pick(m.roads); var q = rng.Pick(rd.pts); double x = q.x + rng.Range(-12, 12), y = q.y + rng.Range(-12, 12);
                if (x < 30 || y < 30 || x > m.size - 30 || y > m.size - 30 || !space.Free(x, y, 1.6) || (m.only == null && m.areas.Any(A => U.Dist(A.x, A.y, x, y) < A.r))) continue;
                var d = Data.containers["drop"]; double rot = rng.F() * 6; var c = Fill(new Cont { id = Id(), type = "drop", name = d.name, x = x, y = y, rot = rot, born = t }, Data.RollContainer(rng, "drop", 3).Concat(Data.RollMods(rng, "drop", 3)), d.w, d.h);
                conts.Add(c); probe = c; Emit(new Ev { t = "probe", x = x, y = y }); News("probe", "«Контур» сбросил грузовой зонд. Место отмечено на карте.");
                for (int k = 0; k < 3; k++) { string type = m.only ?? rng.PickOf("merc", "merc", "scrapper", "brigadier"); var s = new Spawn { type = type, x = x + 6 + k * 1.5, y = y + rng.Range(-5, 5), roam = 7 }; if (space.Free(s.x, s.y, 0.6)) npcs.Add(Ai.Make(this, s)); }
                return;
            }
        }
        void Hoot(List<Player> pls)
        {
            var p = rng.Pick(pls); if (p == null) return; News("siren", "На заводе дали гудок. Дворняги снялись с места.", false, true); double a = rng.F() * 6.28;
            for (int i = 0; i < 5; i++) { double x = U.Clamp(p.x + Math.Cos(a) * 48 + i * 1.4, 8, map.size - 8), y = U.Clamp(p.y + Math.Sin(a) * 48 + i % 2 * 1.6, 8, map.size - 8); int k = space.NearestFree(x, y, 14); if (k >= 0) { var q = space.CellPt(k); npcs.Add(Ai.Make(this, new Spawn { type = "dog", x = q.x, y = q.y, hunt = true, roam = 10 })); } }
        }

        void Hazards(Player p, double dt)
        {
            var st = p.st ?? p.p.Derive(p.buffs); var A = map.areas.Find(a => U.Dist(a, p) < a.r); p.area = A; if (A != null) A.visited = true;
            if (A != null && A.infected && !st.seal) { p.infect = Math.Min(6, p.infect + dt); Damage(p, (7 + p.infect * 5) * dt, new Hurt { kind = "infect" }); } else p.infect = 0;
            p.anomaly = null;
            foreach (var a in anoms)
            {
                double d = U.Dist(a, p); if (d > a.r + 6) continue; if (d < a.r + 3.5) p.anomaly = a.kind;
                if (a.kind == "volt") { a.phase -= dt; if (a.phase <= 0) { a.phase = 1.7; Emit(new Ev { t = "zap", x = a.x, y = a.y, r = a.r }); if (d < a.r + 0.3) Damage(p, 38, new Hurt { kind = "anom" }); } continue; }
                if (d > a.r + 0.2) continue;
                Damage(p, (a.kind == "steam" ? 24 : a.kind == "plumb" ? 15 : 7) * dt, new Hurt { kind = "anom" });
                if (a.snd == 0 || t - a.snd > 0.6) { a.snd = t; Emit(new Ev { t = "burnin", x = a.x, y = a.y, kind = a.kind }); }
            }
        }
        /// <summary>«Отвес» тянет к середине, «Заевшая пластинка» не даёт бежать.</summary>
        protected override void Drag(Player p, double dt)
        {
            foreach (var a in anoms)
            {
                if (a.kind != "groove" && a.kind != "plumb" || Math.Abs(a.x - p.x) > a.r + 0.2) continue; double d = U.Dist(a, p); if (d > a.r + 0.2) continue;
                if (a.kind == "groove") p.slow = 0.25; else { double k = 3.4 * dt * (1 - p.st.anom * 0.6); p.x += (a.x - p.x) / (d + 0.1) * k; p.y += (a.y - p.y) / (d + 0.1) * k; }
            }
        }
        /// <summary>В какой области игрок и какая аномалия рядом: то, что показывает экран.</summary>
        internal void Sense(Player p)
        {
            p.area = map.areas.Find(a => U.Dist(a, p) < a.r); if (p.area != null) p.area.visited = true; p.anomaly = null; foreach (var a in anoms) if (U.Dist(a, p) < a.r + 3.5) p.anomaly = a.kind;
            var e = exits.Find(x => U.Dist(x, p) < x.r); if (e == null) p.exit = null; else if (p.exit?.e != e) p.exit = new ExitState { e = e }; if (p.exit != null) p.exit.block = ExitBlock(e, p);
        }
        public static string AnomalyName(string k) => k == "steam" ? "Накипь" : k == "volt" ? "Трансформатор" : k == "plumb" ? "Отвес" : "Заевшая пластинка";
        /// <summary>Выходы без рюкзака и без брони открыты с начала рейда, остальные через пять минут.</summary>
        public bool ExitOpen(Exit e) => exitsOpen || e.rule != null;
        /// <summary>Почему выход не пускает игрока. null, если пускает.</summary>
        public string ExitBlock(Exit e, Player p) => !ExitOpen(e) ? "closed" : e.rule == "nopack" && p.p.equip["pack"] != null ? "nopack" : e.rule == "noarmor" && p.p.equip["armor"] != null ? "noarmor" : null;
        void Extraction(Player p, double dt)
        {
            if (p.dead) return; var e = exits.Find(x => U.Dist(x, p) < x.r); if (e == null) { p.exit = null; return; }
            // Отсчёт идёт только после нажатия кнопки. Шаг из круга или надетый запрет его сбрасывают
            string block = ExitBlock(e, p); bool on = block == null && p.exit != null && p.exit.e == e && p.exit.on; p.exit = new ExitState { e = e, block = block, on = on, t = on ? p.exit.t + dt : 0 };
            if (p.exit.t >= EXIT_HOLD) { p.gone = true; Finish(p, "out", e, null, 0); }
        }
        void Reveal(Player p, double dt)
        {
            var c = p.open; if (c == null || c.searched) return; c.revT += dt; if (c.revT < REVEAL) return; c.revT = 0;
            var it = c.grid.items.Find(o => o.hid); if (it != null) { it.hid = false; c.stamp++; Emit(new Ev { t = "reveal", who = p.id, tier = it.d.tier }); }
            if (!c.grid.items.Any(o => o.hid)) { c.searched = true; c.stamp++; if (c.note >= 0) GiveNote(p, c); }
        }
        void GiveNote(Player p, Cont c) { int i = c.note; c.note = -1; if (!p.p.notes.Contains(i)) { p.p.notes.Add(i); p.run.notes++; Emit(new Ev { t = "note", who = p.id, i = i, title = Data.notes[i].t }); } }

        /// <summary>Кнопка взаимодействия в круге Окна: начинает выход или отменяет начатый.</summary>
        Res Leave(Player p)
        {
            var x = p.exit; if (x == null || p.dead || p.gone) return new Res(); if (x.block != null) return Res.Err(ExitWhy(x.block, EXIT_OPEN - t));
            x.on = !x.on; x.t = 0; Emit(new Ev { t = "exit", who = p.id, x = x.e.x, y = x.e.y, n = x.on ? 1 : 0 }); return Res.Ok();
        }
        public static string ExitWhy(string block, double left) => block == "nopack" ? "Окно узкое: пройдёте только без рюкзака" : block == "noarmor" ? "Окно не пропускает металл: снимите броню" : $"Окно откроется через {(int)Math.Ceiling(left) / 60}:{(int)Math.Ceiling(left) % 60:00}";

        /// <summary>Объект, на который смотрит игрок.</summary>
        public override Near Nearest(Player p)
        {
            Mark bm = null; Cont bc = null; double best = double.PositiveInfinity;
            foreach (var m in marks) { if (m.who != p.id) continue; double k = Gaze(p, m, Ground(m.x, m.y) + 0.2, 0.3); if (k - 0.3 < best) { best = k - 0.3; bm = m; } }
            foreach (var c in conts) { if (Math.Abs(c.x - p.x) > 4 || Math.Abs(c.y - p.y) > 4) continue; double h = Data.contSize.TryGetValue(c.type, out var z) ? z[2] : 0.3, k = Gaze(p, c, ZOf(c) + h * 0.6, h > 1 ? 0.45 : 0.3); if (k < best) { best = k; bc = c; } }
            if (double.IsInfinity(best)) return null; return bc != null ? new Near { kind = "cont", cont = bc, label = bc.name, empty = bc.searched && bc.grid.items.Count == 0 } : new Near { kind = "mark", mark = bm, label = Data.items[bm.item].name };
        }
        public Res Interact(Player p) => Interact(p, Nearest(p));
        /// <summary>То же, но предмет выбрал клиент: kind это cont, mark или exit. Сервер проверяет, что до него можно дотянуться.</summary>
        public Res Interact(Player p, string kind, int id)
        {
            if (kind == "exit") return Leave(p); Near n = null; bool Close(Pt o) => U.Dist(o, p) < 4.5;
            if (kind == "cont") { var c = conts.Find(q => q.id == id); if (c != null && Close(c)) n = new Near { kind = "cont", cont = c }; } else if (kind == "mark") { var m = marks.Find(q => q.id == id && q.who == p.id); if (m != null && Close(m)) n = new Near { kind = "mark", mark = m }; }
            return n == null ? Res.Err("Предмета уже нет") : Interact(p, n);
        }
        Res Interact(Player p, Near n)
        {
            if (n == null) return Leave(p);
            if (n.kind == "mark") { if (Inv.Give(p.p.Bags(Data.items[n.mark.item]), n.mark.item, 1) > 0) return Res.Err("В рюкзаке нет места"); marks.Remove(n.mark); Emit(new Ev { t = "pickup", who = p.id, id = n.mark.item }); return Res.Ok(); }
            var c = n.cont;
            if (c.type == "art") { var it = c.grid.items.FirstOrDefault(); if (it != null && Inv.Give(p.p.Bags(it.d), it.id, 1) > 0) return Res.Err("В рюкзаке нет места"); conts.Remove(c); if (it != null) Emit(new Ev { t = "pickup", who = p.id, id = it.id }); return Res.Ok(); }
            p.open = c; if (!c.opened) { c.opened = true; Emit(new Ev { t = "open", x = c.x, y = c.y, type = c.type }); } if (c.searched && c.note >= 0) GiveNote(p, c);
            return new Res { ok = true, open = true };
        }

        protected override void OnNpcDeath(Npc n, Hurt o)
        {
            Emit(new Ev { t = "death", who = n.id, x = n.x, y = n.y, type = n.type, dx = o.dx, dy = o.dy, by = o.src?.id });
            var b = Data.bodies[n.d.loot]; var list = Data.RollBody(rng, n.d.loot); string fit = n.d.outfit ?? ""; bool sci = fit.Contains("merc3") || fit.Contains("curator");
            if (n.gun != null) { if (n.kit?.gun != null || rng.Chance(b.gun)) list.Insert(0, new Roll { id = n.gunId }); int at = U.Clamp(Data.RollTier(rng, n.d.tier - 0.5), 1, 5); list.Add(new Roll { id = "ammo" + n.gun.cal + "_" + at, n = rng.Int(8, Math.Min(40, Data.items["ammo" + n.gun.cal + "_1"].stack)) }); }
            if (n.kit != null) { if (n.kit.armor != null) list.Insert(0, new Roll { id = n.kit.armor }); if (n.kit.pack != null) list.Insert(0, new Roll { id = n.kit.pack }); }
            else if (b.armor > 0 && rng.Chance(b.armor)) list.Add(new Roll { id = (sci || rng.Chance(0.3) ? "science" : "combat") + "_" + n.d.tier });
            if (b.pack > 0 && n.kit == null && rng.Chance(b.pack)) list.Add(new Roll { id = "pack_" + n.d.tier }); list.AddRange(Data.RollMods(rng, n.d.loot, b.tier));
            conts.Add(Fill(new Cont { id = Id(), type = "body", body = n.id, name = n.d.name, x = n.x, y = n.y, rot = n.yaw }, list, 8, 8));
            if (o.src is Player k) CreditKill(k, n, o);
        }
        void CreditKill(Player p, Npc n, Hurt o)
        {
            var pr = p.p; p.run.kills++; pr.kills++;
            foreach (var q in pr.active) { var Q = Data.quests[q.id]; if (Q.type == "kill" && (Q.target != null ? Q.target == n.type : Q.faction == n.faction) && q.prog < Q.n) { q.prog++; Emit(new Ev { t = "quest", who = p.id, id = q.id, prog = q.prog, n = Q.n }); } }
            Emit(new Ev { t = "kill", who = p.id, name = n.d.name, tier = n.d.tier });
        }
        public override void OnPlayerDeath(Player p, Hurt o)
        {
            var pr = p.p; double lostValue = Carried(pr); if (multi) Corpse(p); Strip(pr); p.open = null;
            string by = o.kind == "infect" ? "заражение" : o.kind == "anom" ? "аномалия" : o.kind == "burn" ? "ожоги" : o.kind == "fall" ? "падение" : o.kind == "repeat" ? "Повтор" : (o.src as Npc)?.d.name ?? (o.src as Player)?.nick ?? "неизвестно";
            if (o.src is Player k && k != p) { k.run.kills++; k.p.kills++; Emit(new Ev { t = "kill", who = k.id, name = p.nick, tier = 5 }); }
            Emit(new Ev { t = "playerdeath", who = p.id, x = p.x, y = p.y, dx = o.dx, dy = o.dy }); Finish(p, "dead", null, by, lostValue);
        }
        /// <summary>В общем рейде вещи погибшего остаются при теле, их может забрать любой.</summary>
        void Corpse(Player p)
        {
            var list = new List<Item>(); foreach (var s in Profile.SLOTS) { var it = p.p.equip[s]; if (it == null) continue; var o = it.Copy(); o.r = 0; if (it.grid != null) { list.AddRange(it.grid.items); o.grid = new Grid(it.grid.w, it.grid.h); } list.Add(o); }
            list.AddRange(p.p.pockets.items); if (list.Count == 0) return; list = list.OrderByDescending(o => o.BW * o.BH).ToList();
            for (int h = 8; h < 60; h += 2)
            {
                var g = new Grid(8, h); bool ok = true; foreach (var o in list) { if (!g.FindSpot(o, out int x, out int y, out int r)) { ok = false; break; } g.Place(o, x, y, r); } if (!ok) continue;
                foreach (var o in list) o.hid = true; conts.Add(new Cont { id = Id(), type = "body", body = p.id, name = p.nick != null ? "Тело игрока " + p.nick : "Сталкер", x = p.x, y = p.y, rot = p.face, grid = g, z = p.z > Ground(p.x, p.y) + 0.12 ? p.z : (double?)null }); return;
            }
        }
        void Finish(Player p, string result, Exit exit, string by, double lostValue)
        {
            var pr = p.p; p.open = null; if (result == "out") { pr.outs++; foreach (var q in pr.active) if (Data.quests[q.id].type == "extract") q.prog++; }
            pr.RollOffers(rng); foreach (var b in pr.Bags()) foreach (var o in b.items) o.hid = false;
            p.summary = new Summary { result = result, exit = exit?.name, by = by, time = t - p.enterT, kills = p.run.kills, notes = p.run.notes, gain = result == "out" ? Carried(pr) - p.entryValue : -lostValue };
            Emit(new Ev { t = "finish", who = p.id, summary = p.summary });
        }
    }

    /// <summary>Бар «Дублёр»: торговцы, верстак, схрон, наряды, гермодверь в рейд. Стрелять и бросать вещи здесь нельзя.</summary>
    public sealed class BarRoom : Room
    {
        public readonly List<Act> act;
        public BarRoom() : base(MapGen.GenerateBar())
        {
            act = map.act;
            // Ящики за прилавком только стоят, открыть их нельзя
            foreach (var c in map.conts) conts.Add(new Cont { id = Id(), type = c.type, name = "", x = c.x, y = c.y, rot = c.rot, grid = new Grid(1, 1), searched = true });
        }
        public override Near Nearest(Player p)
        {
            Act b = null; double best = double.PositiveInfinity; foreach (var a in act) { if (U.Dist(a, p) > 2.4 && U.Dist(a.At, p) > 2.4) continue; double k = Gaze(p, a.At, a.npc == null ? 1.1 : a.npc.sit ? 1.1 : 1.45, 0.6, 4.4); if (k < best) { best = k; b = a; } }
            return b == null ? null : new Near { kind = b.kind, act = b, label = b.label };
        }
        protected override void Update(double dt) { foreach (var p in players.Values) { p.hp = Math.Min(100, p.hp + 0.4); p.open = null; } }
    }
}
