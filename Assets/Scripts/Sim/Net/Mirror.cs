// Копия серверной комнаты у клиента. Своего игрока двигает сама и сверяет с ответом сервера, чужих ведёт плавно с небольшим отставанием.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim.Net
{
    public sealed class Mirror
    {
        const int RING = 256, AHEAD = 90; public const double TICK = GameServer.TICK;
        struct Smp { public double t, x, y, z, yaw, face, pitch, crouch, lean, vx, vy, hp, cloak; public int flags; }
        /// <summary>Присланные положения одной фигуры.</summary>
        sealed class Track
        {
            readonly List<Smp> s = new List<Smp>();
            public void Add(Smp q)
            {
                int n = s.Count; if (n > 0 && q.t <= s[n - 1].t) return;
                // Пока фигура стоит, о ней не пишут. Движение началось только что, а не со времени прошлой записи
                if (n > 0 && q.t - s[n - 1].t > 0.2) { var l = s[n - 1]; l.t = q.t - 0.066; s.Add(l); } s.Add(q); while (s.Count > 40) s.RemoveAt(0);
            }
            public bool At(double t, out Smp o)
            {
                // Старое хранится ещё немного: по нему заново считаются шаги, которые поправил сервер
                o = default; int n = s.Count, i = 0; if (n == 0) return false; while (i < n - 2 && s[i + 1].t <= t) i++; var a = s[i]; if (n == 1 || t <= a.t) { o = a; return true; } var b = s[i + 1]; if (t >= b.t) { double k1 = Math.Min(0.12, t - b.t); o = b; o.x += b.vx * k1; o.y += b.vy * k1; return true; }
                double k = (t - a.t) / (b.t - a.t); if (U.Dist(a.x, a.y, b.x, b.y) > 6) k = 1; double L(double p, double q) => U.Lerp(p, q, k); o = a; o.x = L(a.x, b.x); o.y = L(a.y, b.y); o.z = L(a.z, b.z); o.yaw = a.yaw + U.AngDiff(a.yaw, b.yaw) * k; o.face = a.face + U.AngDiff(a.face, b.face) * k; o.pitch = L(a.pitch, b.pitch); o.crouch = L(a.crouch, b.crouch); o.lean = L(a.lean, b.lean); o.vx = L(a.vx, b.vx); o.vy = L(a.vy, b.vy); o.hp = L(a.hp, b.hp); o.cloak = L(a.cloak, b.cloak); return true;
            }
        }
        public readonly uint visit; public readonly Room room; public readonly Session ses; public Player me => ses.me; readonly RaidRoom raid;
        /// <summary>run: время на сервере идёт. now: который час сейчас на сервере. view: время, из которого показаны чужие фигуры.</summary>
        public bool run, ready; public double now, view; double off, lead = Net.LAG; bool timed;
        /// <summary>Сколько раз сервер поправил игрока и в чём было расхождение. Нужно проверкам и строке состояния.</summary>
        public int fixes; public string lastFix; public double drift;
        /// <summary>Растёт, когда сервер прислал в сумку, схрон или журнал не то, что игрок уже видит. Открытое окно тогда перерисовывается.</summary>
        public int version;
        /// <summary>Место, где они впервые разошлись. Нужно проверкам.</summary>
        public string odd;
        static string Odd(Part k, string a, string b) { int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; int q = Math.Max(0, i - 30); return $"{k}: у клиента «{a.Substring(q, Math.Min(70, a.Length - q))}», у сервера «{b.Substring(q, Math.Min(70, b.Length - q))}»"; }
        /// <summary>Сколько своих шагов ещё не подтверждено.</summary>
        public int Ahead => (int)(seq - ack); public bool Stalled => Ahead >= AHEAD;
        readonly Inp[] inputs = new Inp[RING]; readonly Pred[] states = new Pred[RING]; uint seq, ack, snap; bool exitOn; double exitT; readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>(); readonly Dictionary<int, Player> byNum = new Dictionary<int, Player>(); readonly List<(double t, Ev e)> later = new List<(double, Ev)>(); readonly HashSet<int> real = new HashSet<int>();

        public Mirror(uint visit, Room room, string id, string nick)
        {
            this.visit = visit; this.room = room; raid = room as RaidRoom; room.mirror = true; room.players.Clear(); var p = new Profile(); ses = new Session { id = id, room = room, profile = p }; ses.me = room.AddPlayer(id, p); me.nick = nick; room.conts.Clear(); room.npcs.Clear(); room.events.Clear(); raid?.marks.Clear(); room.Apart();
            room.seen = (Player o, double t, out Past s) => { s = default; if (!tracks.TryGetValue(o.id, out var k) || !k.At(t, out var q)) return false; s = new Past { x = q.x, y = q.y, z = q.z, crouch = q.crouch, vx = q.vx, vy = q.vy }; return true; };
        }

        Track Of(string id) { if (!tracks.TryGetValue(id, out var t)) tracks[id] = t = new Track(); return t; }

        /* ---------- Надёжные сообщения ---------- */
        public void Full(Rd r, double clock)
        {
            double t = r.F64(); int flags = r.U8(), probe = r.I32(); me.enterT = r.F64(); room.conts.Clear(); room.npcs.Clear(); tracks.Clear(); later.Clear(); real.Clear(); foreach (var o in J.Parse(r.Str()).arr) { var c = RaidRoom.ReadCont(o); room.conts.Add(c); real.Add(c.id); }
            Npcs(r.Str()); Crew(r.Str()); for (int i = 0; i < Net.PARTS; i++) Section((Part)i, r.Str()); me.yaw = me.face = me.pface = me.input.yaw = r.F32(); me.pitch = me.input.pitch = r.F32();
            seq = ack = 0; snap = 0; Time(t, clock, true); Flags(flags); Own(r); Room.Prev(me); Probe(probe); me.st = me.p.Derive(me.buffs); raid?.Sense(me); ready = true;
        }
        public void Probe(int id) { if (raid != null) raid.probe = room.conts.Find(c => c.id == id); }
        public void Npcs(string json) { if (raid == null) return; foreach (var o in J.Parse(json).arr) { var n = RaidRoom.ReadNpc(raid, o, null) ?? throw new WireException("незнакомый враг"); n.target = null; room.npcs.Add(n); } }
        public void Crew(string json)
        {
            var j = J.Parse(json); foreach (var o in j["list"].arr)
            {
                string id = o.S("id"); if (!room.players.TryGetValue(id, out var q)) { q = room.AddPlayer(id, new Profile()); q.gone = true; } byNum[q.num = o.I("num")] = q; q.nick = o.S("nick"); q.squad = o.I("squad", 1); q.online = o.I("on", 1) != 0; if (q == me) continue;
                foreach (var s in Profile.SLOTS) { string it = o.S(s); if (q.p.equip[s]?.id != it) q.p.equip[s] = it != null && Data.items.ContainsKey(it) ? new Item(it) : null; if (q.p.equip[s] is { } g && g.d.cat == "weapon") g.mods = Mods.Read(g.d, o[s + "m"]); }
            }
            foreach (var o in j["gone"].arr) if (o.str != me.id && room.players.TryGetValue(o.str ?? "", out var q)) { room.players.Remove(o.str); tracks.Remove(o.str); byNum.Remove(q.num); } foreach (var q in room.players.Values) q.mate = q != me && q.squad == me.squad;
        }
        public void Conts(string json)
        {
            Unguess(); var j = J.Parse(json); foreach (var o in j["list"].arr)
            {
                var c = RaidRoom.ReadCont(o); real.Add(c.id); var was = room.conts.Find(q => q.id == c.id); if (was == null) { room.conts.Add(c); continue; }
                was.grid = c.grid; was.opened = c.opened; was.searched = c.searched; was.note = c.note; was.x = c.x; was.y = c.y; was.z = c.z; was.name = c.name; was.stamp++;
            }
            foreach (var o in j["gone"].arr) { int id = (int)o.num; real.Remove(id); room.conts.RemoveAll(c => c.id == id); if (me.open?.id == id) me.open = null; }
        }
        /// <summary>Убирает кучи, которые клиент положил на землю сам, не дождавшись сервера.</summary>
        void Unguess() { if (raid != null) room.conts.RemoveAll(c => !real.Contains(c.id)); }
        /// <summary>Та же часть профиля, какой её сейчас видит игрок.</summary>
        string Mine(Part k)
        {
            if (k == Part.Sets) return Sets(ses.profile); var w = new SaveFormat.W { uids = true }; w.Open('{'); if (k == Part.Bags) SaveFormat.Bags(w, ses.profile); else if (k == Part.Stash) { w.Key("stash"); SaveFormat.Write(w, ses.profile.stash); } else SaveFormat.Stats(w, ses.profile); w.Close('}'); return w.ToString();
        }
        /// <summary>Комплекты из гардероба. Номера предметов в них ничего не значат и по сети не ходят.</summary>
        internal static string Sets(Profile p) { var w = new SaveFormat.W(); SaveFormat.Sets(w, p); return w.ToString(); }
        public void Section(Part k, string json)
        {
            // Клиент чаще всего угадал верно. Тогда предметы остаются теми же объектами, и вещь, которую сейчас тащат мышью, не пропадает из-под курсора
            if (k != Part.Self && ready) { string mine = Mine(k); if (mine == json) return; version++; odd = Odd(k, mine, json); }
            var j = J.Parse(json); var p = ses.profile; string use = me.use?.it?.uid; switch (k)
            {
                case Part.Bags:
                    { // Патроны в магазинах клиент считает сам
                        Item a = p.equip["w1"], b = p.equip["w2"]; SaveFormat.ReadBags(p, j); foreach (var (was, s) in new[] { (a, "w1"), (b, "w2") }) { var it = p.equip[s]; if (was != null && it != null && it.uid == was.uid && ready) { it.mag = was.mag; it.magId = was.magId; } } me.st = p.Derive(me.buffs); break;
                    }
                case Part.Stash: p.stash = new Grid(p.stash.w, p.stash.h); SaveFormat.ReadGrid(p.stash, j["stash"]); break;
                case Part.Stats: SaveFormat.ReadStats(p, j); break;
                case Part.Sets: SaveFormat.ReadSets(p, j); break;
                case Part.Self:
                    me.cheat = (Cheat)j.I("cheat"); int open = j.I("open", -1); me.open = open < 0 ? null : room.conts.Find(c => c.id == open); me.buffs.Clear(); foreach (var o in j["buffs"].arr) if (Data.items.TryGetValue(o.S("id") ?? "", out var d) && d.buff != null) me.buffs.Add(new Buff { id = d.id, buff = d.buff, t = o.N("t"), dur = d.dur });
                    if (raid != null) { raid.marks.Clear(); foreach (var o in j["marks"].arr) raid.marks.Add(new Mark { id = o.I("id"), quest = o.S("quest"), item = o.S("item"), area = o.S("area"), who = me.id, x = o.N("x"), y = o.N("y") }); } break;
            }
            if (use != null && me.use != null) { me.use.it = me.open?.grid.Find(use); foreach (var g in p.Bags()) me.use.it ??= g.Find(use); }
        }
        public void Events(Rd r) { double t = r.F64(); int n = r.U16(); for (int i = 0; i < n; i++) { var e = Codec.Event(r); if (Now(e)) Take(e); else later.Add((t, e)); } }
        /// <summary>Своё показывается сразу, чужое тогда, когда фигура на экране дойдёт до этого места.</summary>
        bool Now(Ev e) => e.who == me.id || e.t == "hit" && e.by == me.id || e.t == "news" || e.t == "probe";
        void Take(Ev e)
        {
            Ent who = null; if (e.who != null) { if (room.players.TryGetValue(e.who, out var q)) who = q; else who = room.npcs.Find(n => n.id == e.who); } e.byPlayer = e.by == me.id;
            switch (e.t)
            {
                case "shot": if (who == null) break; who.fireT = 0; if (e.id != null && Data.items.TryGetValue(e.id, out var w) && w.cat == "weapon") room.Bullets(who, w, e.x, e.y, e.z, e.yaw, e.pitch, e.spread, 0, 0, new Rng(e.luck)); break;
                case "hit": if (who != null) who.hurtT = 0; break; case "slash": if (who != null) who.meleeT = 0; break;
                case "death": if (who != null) { who.dead = true; who.hp = 0; who.deadT = now; who.x = who.px = e.x; who.y = who.py = e.y; who.vx = who.vy = who.speed = 0; } break;
                case "playerdeath": if (who != null) { who.dead = true; who.hp = 0; who.deadT = now; } break;
                case "finish": me.summary = e.summary; me.open = null; if (e.summary?.result == "out") me.gone = true; else me.dead = true; break;
                case "closeloot": me.open = null; break;
            }
            room.events.Add(e);
        }

        /* ---------- Снимки мира ---------- */
        public void Snap(Rd r, double clock)
        {
            uint n = r.U32(); if (!ready || n <= snap) return; snap = n; double t = r.F64(); Time(t, clock, false); Flags(r.U8()); Own(r);
            for (int i = 0, k = r.U8(); i < k; i++) { var m = ManRec.Read(r); if (byNum.TryGetValue(m.num, out var q) && q != me) Of(q.id).Add(new Smp { t = t, x = m.x, y = m.y, z = m.z, yaw = m.yaw, face = m.face, pitch = m.pitch, crouch = m.crouch, lean = m.lean, vx = m.vx, vy = m.vy, hp = m.hp, flags = m.flags }); }
            for (int i = 0, k = r.U8(); i < k; i++) { var m = NpcRec.Read(r); if (m.Index < room.npcs.Count) Of(room.npcs[m.Index].id).Add(new Smp { t = t, x = m.X, y = m.Y, yaw = m.Yaw, pitch = m.Pitch, crouch = m.Crouch, vx = m.Vx, vy = m.Vy, hp = m.Hp, cloak = m.Cloak, flags = m.Flags }); }
        }
        void Flags(int f) { bool go = (f & 1) != 0; if (go && !run) timed = false; run = go; if (raid == null) return; raid.exitsOpen = (f & 2) != 0; raid.calm = (f & 4) != 0; int w = (f >> 3) - 1; if (w >= 0 && w < Dev.WEATHER.Length) raid.Weather(Dev.WEATHER[w]); }
        /// <summary>Разница часов. Самый быстрый пакет показывает её точнее всех, поэтому вверх она тянется быстро, вниз медленно.</summary>
        void Time(double t, double clock, bool hard) { double d = t - clock; if (hard || !timed || Math.Abs(d - off) > 0.5) { off = d; now = t; view = Math.Max(0, t - Net.LAG); timed = !hard; } else off += (d - off) * (d > off ? 0.2 : 0.02); }
        void Own(Rd r)
        {
            uint a = r.U32(); var s = Pred.Read(r); me.hp = r.F32(); int f = r.U8(); exitT = r.F32(); exitOn = (f & 4) != 0; me.heal = (f & 1) != 0 ? me.heal ?? new HealState { t = 1 } : null; me.burn = (f & 2) != 0 ? 1 : 0; if ((f & 8) != 0 && !me.dead) { me.dead = true; me.deadT = now; }
            if (!ready) { s.To(me); return; } if (me.dead || me.gone || a < ack || a > seq) return; ack = a; if (a == 0) return; var mine = states[a % RING]; if (mine != null && s.Same(mine)) return;
            fixes++; if (mine != null) { lastFix = s.Diff(mine); drift = Math.Max(drift, U.Dist(s.X, s.Y, mine.X, mine.Y)); }
            // Начинаем с ответа сервера и заново проходим шаги, которых он ещё не видел
            double x = me.x + me.ox, y = me.y + me.oy, z = me.z + me.oz; var use = me.use; room.mute = true; s.To(me); states[a % RING] = s; for (uint q = a + 1; q <= seq; q++) { Room.Prev(me); Inp.Step(room, me, inputs[q % RING], TICK); states[q % RING] = Pred.Of(me); } room.mute = false; if (a == seq) Room.Prev(me);
            me.ox = x - me.x; me.oy = y - me.y; me.oz = z - me.z; if (Math.Abs(me.ox) + Math.Abs(me.oy) + Math.Abs(me.oz) > 4) me.ox = me.oy = me.oz = 0;
            if (use == null && me.use != null) room.Emit(new Ev { t = "use", who = me.id, cat = Data.items[me.use.id].cat, id = me.use.id, x = me.x, y = me.y }); else if (use != null && me.use == null) room.Emit(new Ev { t = "unuse", who = me.id, x = me.x, y = me.y });
        }

        /* ---------- Такт ---------- */
        /// <summary>Шаг копии на 1/60 секунды. act: код нажатой кнопки или 0.</summary>
        public void Tick(double clock, int act)
        {
            if (!ready) return; double dt = TICK; if (run) { double t = clock + off; now = Math.Max(now, t); double to = now - Net.LAG; view = Math.Abs(to - view) > 0.5 ? to : Math.Max(view, view + dt + U.Clamp((to - view) * 0.08, -dt * 0.5, dt * 0.5)); }
            room.t = now; double k = Math.Exp(-dt * 9); me.ox *= k; me.oy *= k; me.oz *= k;
            if (run && !me.dead && !me.gone && !Stalled) { lead += (Net.LAG + Ahead * TICK - lead) * 0.05; var i = Inp.From(me.input, ++seq, act, Math.Max(0, view), lead); double yaw = me.input.yaw, pitch = me.input.pitch; Room.Prev(me); Inp.Step(room, me, i, dt); inputs[seq % RING] = i; states[seq % RING] = Pred.Of(me); me.input.yaw = yaw; me.input.pitch = pitch; } else { Room.Prev(me); me.hurtT += dt; }
            foreach (var n in room.npcs) Move(n, dt); foreach (var q in room.players.Values) if (q != me) Move(q, dt);
            for (int i = 0; i < later.Count; i++) if (later[i].t <= view + 1e-6) { var e = later[i].e; later.RemoveAt(i--); Take(e); }
            if (run) room.StepBullets(dt); if (raid != null) { raid.Sense(me); if (me.exit != null) { me.exit.on = exitOn && me.exit.block == null; me.exit.t = exitOn ? exitT : 0; } }
        }
        void Move(Npc n, double dt)
        {
            n.px = n.x; n.py = n.y; n.pz = n.z; n.pface = n.yaw; n.pcrouch = n.crouch; n.fireT += dt; n.meleeT += dt; n.hurtT += dt; if (n.dead || !tracks.TryGetValue(n.id, out var t) || !t.At(view, out var s)) return;
            n.x = s.x; n.y = s.y; n.z = room.Ground(n.x, n.y); n.yaw = s.yaw; n.pitch = s.pitch; n.crouch = s.crouch; n.cloak = s.cloak; n.vx = s.vx; n.vy = s.vy; n.speed = U.Hypot(s.vx, s.vy); n.hp = s.hp * n.maxhp; n.reload = (s.flags & NpcRec.RELOAD) != 0 ? 1 : 0; n.wind = (s.flags & NpcRec.WIND) != 0 ? 0.3 : 0;
            bool m = (s.flags & NpcRec.MELEE) != 0; if (m && !n.hitOnce) n.meleeT = 0; n.hitOnce = m; if (U.Dist(n.px, n.py, n.x, n.y) > 4) { n.px = n.x; n.py = n.y; n.pz = n.z; }
        }
        void Move(Player q, double dt)
        {
            Room.Prev(q); q.fireT += dt; q.meleeT += dt; q.hurtT += dt; if (q.reload != null) q.reload.t = Math.Min(q.reload.total, q.reload.t + dt); if (!tracks.TryGetValue(q.id, out var t) || !t.At(view, out var s)) return; if (q.gone) { q.gone = false; q.px = s.x; q.py = s.y; q.pz = s.z; q.pface = s.face; q.pcrouch = s.crouch; }
            q.x = s.x; q.y = s.y; q.z = s.z; q.yaw = s.yaw; q.face = s.face; q.pitch = s.pitch; q.crouch = s.crouch; q.lean = s.lean; q.vx = s.vx; q.vy = s.vy; q.speed = U.Hypot(s.vx, s.vy); q.hp = s.hp; bool F(int k) => (s.flags & k) != 0; q.sprint = F(ManRec.SPRINT); q.air = F(ManRec.AIR); q.ads = F(ManRec.AIM) ? 1 : 0; q.active = Net.Slot(s.flags / ManRec.ACTIVE & 3);
            q.reload = F(ManRec.RELOAD) ? q.reload ?? new ReloadState { total = Math.Max(0.5, q.p.equip[q.active]?.gun.reload ?? 2) } : null; q.use = F(ManRec.USE) ? q.use ?? new UseState { id = "med_1", total = 3 } : null; if (F(ManRec.DEAD) && !q.dead) { q.dead = true; q.deadT = now; } if (U.Dist(q.px, q.py, q.x, q.y) > 4) { q.px = q.x; q.py = q.y; q.pz = q.z; }
        }
        /// <summary>Ввод, который сервер ещё не подтвердил: каждый пакет повторяет его, поэтому потеря одного ничего не меняет.</summary>
        public byte[] Inputs()
        {
            var w = new Wr(64); uint from = Math.Max(ack + 1, seq > 30 ? seq - 29 : 1); int n = seq >= from ? (int)(seq - from + 1) : 0; w.U32(visit).U32(from).U8(n); for (uint q = from; q <= seq && n > 0; q++) inputs[q % RING].Write(w); return w.Done();
        }
    }
}
