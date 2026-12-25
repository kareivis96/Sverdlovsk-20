// Общий сервер: один бар на всех, очередь у гермодвери, рейды до шести человек. О сокетах ничего не знает: сообщения приносит и уносит IPeer.
// Все методы вызываются из одного потока, карта рейда собирается в стороне.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace S20.Sim.Net
{
    /// <summary>Один подключённый клиент, как его видит сервер.</summary>
    public interface IPeer
    {
        /// <summary>Доставляется всегда и по порядку.</summary>
        void Send(Msg kind, byte[] body);
        /// <summary>Может потеряться: снимок мира, который через миг устареет.</summary>
        void Fast(byte[] body);
        /// <summary>Сколько байт ещё не ушло. Silence: сколько секунд от клиента ничего нет.</summary>
        int Backlog { get; } double Silence { get; } string Where { get; } void Close();
    }

    public sealed class Lobby : Rules
    {
        public const double GATHER = 60, HURRY = 5, SOLO = 2, LOADING = 45, LATE = 180, FROZEN = 1800; public const int SQUADS = 3, CROWD = 24;
        /// <summary>Комната, где сейчас могут быть люди. run: время идёт. Пока все загружаются, рейд стоит.</summary>
        sealed class Place
        {
            public int id, nums; public string kind; public int seed; public Room room; public ulong print; public bool run; public double made, frozen; public Task<(Room room, ulong print)> job; public RaidRoom Raid => room as RaidRoom;
            public readonly Dictionary<int, (int stamp, bool opened)> conts = new Dictionary<int, (int, bool)>(); public int npcs; public readonly Dictionary<string, string> crew = new Dictionary<string, string>(); public readonly HashSet<string> been = new HashSet<string>(); public readonly Dictionary<int, Pt> starts = new Dictionary<int, Pt>(); public bool[] reach; public int probe = -1, spots, tries, errors;
        }
        /// <summary>Игрок сервера. Живёт, пока он в сети или пока его тело в рейде.</summary>
        sealed class Seat
        {
            public string id, nick, client, notice; public IPeer peer; public Session ses; public Place at; public bool here, queued; public double queuedAt; public int squad = 1; public uint visit;
            public readonly Queue<Inp> inputs = new Queue<Inp>(); public uint got, ack, snap; public double credit, idle; public readonly string[] parts = new string[Net.PARTS]; public bool force, resync; public string stamp; public readonly List<(uint n, Res r)> results = new List<(uint, Res)>(); public readonly List<(NpcRec r, double t)> npcs = new List<(NpcRec, double)>(); public string queue;
            /// <summary>waiting: клиент ещё собирает карту. early: он ответил раньше, чем карта собралась на сервере.</summary>
            public bool waiting; public double asked; public (uint visit, ulong print)? early;
            public Player Me => ses.me; public bool Online => peer != null; public bool Alive => here && Me != null && !Me.dead && !Me.gone;
        }
        /// <summary>Что сказать тому, кто погиб, пока был не в сети.</summary>
        readonly Dictionary<string, string> news = new Dictionary<string, string>();
        readonly IStore store; readonly Dictionary<string, Seat> seats = new Dictionary<string, Seat>(); readonly Dictionary<IPeer, Seat> peers = new Dictionary<IPeer, Seat>(); readonly List<Place> places = new List<Place>(); readonly Place bar; double clock, readySince = -1; int placeIds, tick, joins; readonly Random rnd = new Random(); static readonly Profile nobody = new Profile();
        public Action<string> log = _ => { };
        /// <summary>Какую карту собирать для рейда. Клиент собирает такую же.</summary>
        public Func<int, MapData> raidMap = MapGen.GenerateRaid;
        /// <summary>Число для карты. Проверки подставляют своё.</summary>
        public Func<int> seed;
        /// <summary>Карта для следующего рейда, если её выбрали в меню разработчика.</summary>
        int? next;

        public Lobby(IStore store)
        {
            this.store = store; seed = () => rnd.Next(1, int.MaxValue); var room = new BarRoom { multi = true }; bar = new Place { id = 0, kind = "bar", room = room, print = Net.Print(room.map), run = true }; Prepare(bar); places.Add(bar);
        }
        public int Online => seats.Values.Count(s => s.Online); public int Raids => places.Count - 1; public string Describe() => $"в сети {Online}, в баре {seats.Values.Count(s => s.Online && s.at == bar)}, рейдов {Raids}";
        static string Json(Action<SaveFormat.W> f) { var w = new SaveFormat.W { uids = true }; f(w); return w.ToString(); }
        static byte[] Body(Action<Wr> f) { var w = new Wr(); f(w); return w.Done(); }
        void Prepare(Place p) { p.room.drive = Drive; foreach (var c in p.room.conts) p.conts[c.id] = (c.stamp, c.opened); p.npcs = p.room.npcs.Count; }

        /* ---------- Вход и выход ---------- */
        public void Message(IPeer peer, Msg kind, byte[] body)
        {
            peers.TryGetValue(peer, out var s); var r = new Rd(body);
            try
            {
                if (kind == Msg.Hello) { if (s == null) Hello(peer, r); return; } if (s == null) throw new WireException("сначала нужно представиться");
                switch (kind)
                {
                    case Msg.Ready: Ready(s, r.U32(), r.U64()); break;
                    case Msg.Do: { uint n = r.U32(); var c = Codec.Command(r); U.Stamp(s.stamp + n.ToString("x") + "."); Res q; try { q = Do(s, c); } finally { U.Stamp(null); } if (!q.ok) s.resync = true; s.results.Add((n, q)); s.force = true; break; }
                    case Msg.Bye: Leave(peer, "вышел"); peer.Close(); break;
                    default: throw new WireException("неизвестное сообщение " + kind);
                }
            }
            catch (WireException e) { log($"{s?.nick ?? peer.Where}: {e.Message}, соединение закрыто"); Leave(peer, "ошибка связи"); peer.Close(); }
        }
        void Refuse(IPeer peer, string why) { log($"{peer.Where}: отказ. {why}"); peer.Send(Msg.Refuse, Body(w => w.Str(why))); peer.Close(); }
        void Hello(IPeer peer, Rd r)
        {
            if (r.Left < 6 || r.U16() != Net.VERSION || r.U32() != Data.Hash) { Refuse(peer, "Версии игры и сервера не совпадают. Возьмите клиент из той же сборки, что и сервер."); return; }
            string nick = Net.Nick(r.Str(200)), client = r.Str(200); if (nick == null) { Refuse(peer, $"Ник: от {Net.NICK_MIN} до {Net.NICK_MAX} букв и цифр."); return; }
            string key = nick.ToLowerInvariant(); if (seats.TryGetValue(key, out var s) && s.Online)
            {
                if (s.client != client && s.peer.Silence < 5) { Refuse(peer, $"Ник «{s.nick}» уже в игре."); return; } var old = s.peer; log($"{s.nick}: вошёл заново"); Drop(s); old.Close(); seats.TryGetValue(key, out s);
            }
            if (s == null)
            {
                if (seats.Count >= CROWD) { Refuse(peer, "На сервере нет мест."); return; } var p = store.Load("u-" + key) ?? Profile.Create();
                s = new Seat { id = "@" + key, nick = nick, ses = new Session { id = "@" + key, profile = p }, at = bar }; seats[key] = s; if (news.TryGetValue(key, out var text)) { s.notice = text; news.Remove(key); } Tell(bar, s, $"{nick} в баре.");
            }
            s.stamp = "k" + (++joins).ToString("x") + "."; s.client = client; s.peer = peer; peers[peer] = s; s.nick = nick; s.queue = null; log($"{nick} подключился ({peer.Where}), в сети {Online}"); peer.Send(Msg.Welcome, Body(w => w.Str(s.id).Str(nick).Str(s.stamp).F64(U.Now()).Bit(dev)));
            // Тело ждало в рейде: возвращаемся в него. Рейд, который кончился без игрока, приводит в бар
            if (s.at != bar && (!s.here || s.Me.dead || s.Me.gone)) ToBar(s); else Go(s, s.at);
        }
        /// <summary>Соединение закрылось.</summary>
        public void Leave(IPeer peer, string why = "потерял связь") { if (!peers.TryGetValue(peer, out var s)) return; log($"{s.nick} {why}, в сети {Online - 1}"); Drop(s); }
        void Drop(Seat s)
        {
            peers.Remove(s.peer); s.peer = null; s.queued = false; s.results.Clear(); s.inputs.Clear();
            // В рейде остаётся живое тело, из бара игрок уходит совсем
            if (s.at != bar && s.Alive) { s.Me.online = false; Neutral(s.Me); Tell(s.at, s, $"{s.nick}: связь потеряна. Тело осталось на месте.", true); return; } if (s.at == bar && s.here) Save(s.ses); Out(s); seats.Remove(s.nick.ToLowerInvariant());
        }
        /// <summary>Сообщение всем, кто в этой комнате, кроме одного.</summary>
        /// <summary>В баре слышат все, в рейде только свой отряд: врагу незачем знать, кто потерял связь или погиб.</summary>
        void Tell(Place p, Seat but, string text, bool bad = false) { foreach (var q in seats.Values) if (q != but && q.at == p && q.here && !q.waiting && (p == bar || q.Me.squad == but.Me.squad)) Say(q, text, bad); }
        static void Neutral(Player p) { var i = p.input; i.mx = i.my = i.lean = 0; i.sprint = i.fire = i.aim = i.jump = false; }
        /// <summary>Убирает игрока из комнаты. Погибший остаётся лежать.</summary>
        void Out(Seat s)
        {
            var me = s.ses.me; var p = s.at; if (p?.room != null && me != null && p.room.players.TryGetValue(s.id, out var q) && q == me) { if (me.dead) { me.p = nobody; me.online = false; } else p.room.players.Remove(s.id); } s.ses.me = null; s.ses.room = null; s.here = false;
        }
        /// <summary>Сообщает клиенту, какую карту собирать. Игрок появится там, когда клиент ответит, что готов.</summary>
        void Go(Seat s, Place p)
        {
            bool back = s.at == p && s.here; if (!back) { Out(s); s.at = p; } s.visit++; s.inputs.Clear(); s.got = s.ack = 0; s.idle = 0; s.results.Clear();
            s.waiting = true; s.asked = clock; if (s.Online) s.peer.Send(Msg.Place, Body(w => w.U32(s.visit).Str(p.kind).I32(p.seed).I32(p.id)));
        }
        void ToBar(Seat s) { Go(s, bar); }

        void Ready(Seat s, uint visit, ulong print)
        {
            if (visit != s.visit || !s.waiting) return; var p = s.at; if (p.room == null) { s.early = (visit, print); return; }
            if (print != p.print)
            {
                log($"{s.nick}: карта {p.seed} собралась иначе, чем на сервере"); if (p == bar) { var peer = s.peer; Refuse(peer, "Карта на вашей машине собралась иначе, чем на сервере. Проверьте, что версии совпадают."); Leave(peer, "отключён"); return; }
                // Чаще всего другому числу соответствует карта, которая сойдётся: рейд собирается заново для всех, кто ещё не вошёл
                if (!p.run && p.been.Count == 0 && p.tries < 3) { p.tries++; Build(p); foreach (var q in seats.Values.Where(q => q.at == p && q.Online).ToList()) Go(q, p); return; }
                s.notice = "Карта рейда на вашей машине собралась иначе. Вы снова в баре, попробуйте ещё раз."; ToBar(s); return;
            }
            s.waiting = false; s.early = null; if (!s.here) { Spawn(s, p); if (p != bar && p.run) Tell(p, s, $"{s.nick} догнал рейд."); } else if (!s.Me.online) Tell(p, s, $"{s.nick} снова на связи."); s.Me.online = true; Full(s); if (s.notice != null) { Say(s, s.notice); s.notice = null; }
        }
        void Spawn(Seat s, Place p)
        {
            var me = p.room.AddPlayer(s.id, s.ses.profile, Spot(p, s.squad)); me.nick = s.nick; me.cheat = s.ses.cheat; me.squad = p == bar ? 1 : s.squad; me.num = p.nums = p.nums % 250 + 1; s.ses.room = p.room; s.ses.me = me; s.here = true; if (p.Raid is { } r) { p.been.Add(s.id); r.Enter(me); } me.st = me.p.Derive(me.buffs);
        }
        void Say(Seat s, string text, bool bad = true) { if (s.Online) s.peer.Send(Msg.Say, Body(w => w.Str(text).Bit(bad))); }

        /* ---------- Команды ---------- */
        protected override void Save(Session s) => store.Save("u-" + s.id.Substring(1), s.profile);
        Seat Of(Session s) => seats[s.id.Substring(1)];
        Res Do(Seat s, Cmd c)
        {
            if (!s.here || s.waiting) return Res.Err("Идёт загрузка"); if (c.t == "action") return Res.Err("Это приходит вместе с движением"); if (c.t == "dev" && dev) log($"{s.nick}, меню разработчика: {c.a} {c.id} {c.i}");
            try { return Run(s.ses, c); } catch (Exception e) when (!(e is WireException)) { log($"{s.nick}: команда «{c.t}» не выполнена: {e.GetType().Name} {e.Message}"); return Res.Err("Сервер не смог это выполнить"); }
        }
        protected override Res Travel(Session ses, Cmd c)
        {
            var s = Of(ses); bool inBar = s.at == bar;
            switch (c.t)
            {
                case "leave": if (inBar) return Res.Ok(); if (s.Alive) { s.Me.dead = true; s.Me.hp = 0; s.at.room.OnPlayerDeath(s.Me, new Hurt { kind = "repeat" }); log($"{s.nick} бросил рейд"); } Settle(s); ToBar(s); return Res.Ok();
                case "raid": case "suspend": case "resume": case "abandon": case "reset": return Res.Err("На общем сервере этого нет");
                case "queue": case "squad": case "join": if (!inBar) return Res.Err("Это можно сделать только в баре"); if (c.i >= 1 && c.i <= SQUADS) s.squad = c.i; if (c.t == "squad") return Res.Ok(); break;
                case "unqueue": s.queued = false; return Res.Ok();
                case "dev": next = c.i; return Res.Ok(); default: return null;
            }
            if (Heavy(s)) return Res.Err("С таким весом вы не дойдёте"); if (c.t == "queue") { if (!s.queued) { s.queued = true; s.queuedAt = clock; } return Res.Ok(); }
            var p = places.Find(q => q.id == c.tier && Joinable(q)); if (p == null) return Res.Err("К этому рейду уже не присоединиться"); if (p.been.Contains(s.id)) return Res.Err("Вы уже были в этом рейде"); s.queued = false; Save(ses); log($"{s.nick} догоняет рейд {p.id}"); Go(s, p); return Res.Ok();
        }
        static bool Heavy(Seat s) => s.ses.profile.Derive().over > 0.6;
        int Living(Place p) => seats.Values.Count(s => s.at == p && (!s.here || s.Alive)); bool Joinable(Place p) => p != bar && p.run && p.room.t < LATE && Living(p) < Net.SEATS;

        /* ---------- Сбор в рейд ---------- */
        /// <summary>Очередь одна. Рейд уходит через минуту после первого, а если собрались все из бара или полная шестёрка, то через несколько секунд.</summary>
        void Gather()
        {
            var q = seats.Values.Where(s => s.queued && s.Online && s.at == bar && s.here).OrderBy(s => s.queuedAt).ToList(); int inBar = seats.Values.Count(s => s.Online && s.at == bar); double left = -1; bool all = q.Count > 0 && q.Count == inBar;
            if (q.Count == 0) readySince = -1;
            else
            {
                if (!all && q.Count < Net.SEATS) readySince = -1; else if (readySince < 0) readySince = clock; left = q[0].queuedAt + GATHER - clock; if (readySince >= 0) left = Math.Min(left, readySince + (Online == 1 ? SOLO : HURRY) - clock);
                if (left <= 0) { Launch(q.Take(Net.SEATS).ToList()); return; }
            }
            if (tick % 6 != 0) return; var raids = places.Where(Joinable).ToList(); string sign = string.Join("|", q.Select(s => s.nick + s.squad)) + $";{readySince:0.0};{inBar};" + string.Join("|", raids.Select(p => p.id + ":" + Living(p) + ":" + string.Join(",", Crew(p))));
            foreach (var s in seats.Values)
            {
                if (!s.Online || !s.here || s.at != bar) continue; string key = sign + s.queued + s.squad; if (s.queue == key) continue; s.queue = key;
                string json = Json(w => { w.Open('{').Key("left").Num(Math.Round(left, 2)).Key("bar").Num(inBar).Key("me").Num(s.queued ? 1 : 0).Key("squad").Num(s.squad).Key("all").Num(readySince >= 0 ? 1 : 0).Key("list").Open('['); foreach (var o in q) w.Open('{').Key("nick").Str(o.nick).Key("squad").Num(o.squad).Close('}'); w.Close(']').Key("raids").Open('['); foreach (var p in raids) if (!p.been.Contains(s.id)) { w.Open('{').Key("id").Num(p.id).Key("t").Num(Math.Round(p.room.t, 1)).Key("crew").Open('['); foreach (var n in Crew(p)) w.Str(n); w.Close(']').Close('}'); } w.Close(']').Close('}'); });
                s.peer.Send(Msg.Queue, Body(w => w.Str(json)));
            }
        }
        IEnumerable<string> Crew(Place p) => seats.Values.Where(s => s.at == p && (!s.here || s.Alive)).Select(s => s.nick);
        void Launch(List<Seat> team)
        {
            foreach (var s in team.Where(Heavy).ToList()) { s.queued = false; team.Remove(s); Say(s, "С таким весом вы не дойдёте. Рейд ушёл без вас."); } if (team.Count == 0) return;
            var p = new Place { id = ++placeIds, kind = "raid", made = clock }; Build(p); places.Add(p); readySince = -1; log($"Рейд {p.id}: {string.Join(", ", team.Select(s => s.nick))}, карта {p.seed}");
            foreach (var s in team) { s.queued = false; Save(s.ses); Go(s, p); }
        }
        void Build(Place p) { int n = p.seed = next ?? seed(); next = null; var gen = raidMap; p.room = null; p.job = Task.Run(() => { var m = gen(n); return ((Room)new RaidRoom(m) { multi = true }, Net.Print(m)); }); }
        /// <summary>Отряд начинает вместе. Другие отряды начинают как можно дальше от него и от областей.</summary>
        Pt Spot(Place p, int squad)
        {
            var m = p.room.map; var sp = p.room.space; if (p != bar) { p.reach ??= Reach(sp, m.start); if (!p.starts.ContainsKey(squad)) p.starts[squad] = p.starts.Count == 0 ? m.start : Start(p); } var a = p == bar ? m.start : p.starts[squad];
            for (int k = p.spots++ % 8, i = 0; i < 40; i++, k++) { double an = k * 0.785 + 0.4, R = (p == bar ? 0.85 : 1.3) + i * 0.08; var q = new Pt(a.x + Math.Cos(an) * R, a.y + Math.Sin(an) * R); if (sp.Free(q.x, q.y, 0.5) && sp.Walkable(q.x, q.y) && sp.LineWalk(a.x, a.y, q.x, q.y)) return q; }
            return a;
        }
        static bool[] Reach(Space s, Pt from)
        {
            int n = s.nn, at = s.NearestFree(from.x, from.y); var seen = new bool[n * n]; if (at < 0) return seen; var q = new Stack<int>(); q.Push(at); seen[at] = true;
            while (q.Count > 0) { int c = q.Pop(), x = c % n, y = c / n; void To(int i, int j) { if (i < 0 || j < 0 || i >= n || j >= n) return; int d = j * n + i; if (!seen[d] && s.nav[d] == 0) { seen[d] = true; q.Push(d); } } To(x + 1, y); To(x - 1, y); To(x, y + 1); To(x, y - 1); } return seen;
        }
        Pt Start(Place p)
        {
            var m = p.room.map; var sp = p.room.space; var r = new Rng((uint)(p.seed ^ p.starts.Count * 7331)); Pt best = m.start; double top = double.NegativeInfinity; double S = m.size;
            for (int i = 0; i < 300; i++)
            {
                double t = r.Range(28, S - 28); int side = r.Int(0, 3); var q = side == 0 ? new Pt(t, 16) : side == 1 ? new Pt(t, S - 16) : side == 2 ? new Pt(16, t) : new Pt(S - 16, t); int c = sp.NearestFree(q.x, q.y, 6); if (c < 0 || !p.reach[c]) continue; q = sp.CellPt(c); if (!sp.Free(q.x, q.y, 0.6)) continue;
                double d = 200; foreach (var a in p.starts.Values) d = Math.Min(d, U.Dist(a, q)); double k = 40; foreach (var a in m.areas) k = Math.Min(k, U.Dist(a, q) - a.r); foreach (var n in p.room.npcs) if (!n.dead) k = Math.Min(k, U.Dist(n, q) - 10); double v = d + k * 3; if (v > top) { top = v; best = q; }
            }
            return best;
        }

        /* ---------- Такт ---------- */
        /// <summary>Шаг игрока на сервере. Каждый присланный ввод выполняется ровно один раз; клиент, который шлёт быстрее времени, ждёт.</summary>
        void Drive(Player pl, double dt)
        {
            if (!seats.TryGetValue(pl.id.Substring(1), out var s) || s.Me != pl) { return; } s.credit = Math.Min(s.credit + 1, 30); int n = s.inputs.Count, take = n > 12 ? 4 : n > 4 ? 2 : 1; var room = s.at.room;
            if (n == 0)
            { // Ввода нет: короткая заминка ничего не меняет, при долгой тело стоит и падает само по себе
                if ((s.idle += dt) < (s.got == 0 ? 3 : 0.5) && s.Online) return; // только что вошёл: первый кадр у клиента долгий Neutral(pl); pl.input.crouch = pl.crouch > 0.5; pl.back = 0; room.StepPlayer(pl, dt); return;
            }
            s.idle = 0; for (; take > 0 && s.inputs.Count > 0 && s.credit >= 1 && !pl.dead; take--) { var i = s.inputs.Dequeue(); s.credit--; s.ack = i.seq; pl.back = U.Clamp(room.t - i.view, 0, Net.BACK_MAX); Inp.Step(room, pl, i, dt); }
        }
        /// <summary>Быстрое сообщение клиента: ввод за последние такты.</summary>
        public void Fast(IPeer peer, byte[] body)
        {
            if (!peers.TryGetValue(peer, out var s)) return;
            try
            {
                var r = new Rd(body); if (r.U32() != s.visit || s.waiting || !s.here) return; uint first = r.U32(); int n = r.U8(); for (int k = 0; k < n; k++) { var i = Inp.Read(r, first + (uint)k); if (i.seq > s.got && s.inputs.Count < 60) { s.inputs.Enqueue(i); s.got = i.seq; } }
            }
            catch (WireException) { } // испорченный пакет просто пропадает
        }
        public void Step(double dt)
        {
            clock += dt; tick++;
            foreach (var p in places.ToList())
            {
                if (p.job != null && p.job.IsCompleted)
                {
                    var job = p.job; p.job = null; if (job.IsFaulted) { log($"Рейд {p.id}: карта не собралась: {job.Exception.InnerException?.Message}"); foreach (var s in seats.Values.Where(s => s.at == p).ToList()) { s.notice = "Рейд не собрался. Попробуйте ещё раз."; ToBar(s); } places.Remove(p); continue; }
                    (p.room, p.print) = job.Result; Prepare(p); foreach (var s in seats.Values.Where(s => s.at == p && s.early != null).ToList()) { var (v, h) = s.early.Value; s.early = null; Ready(s, v, h); if (p.room == null) break; }
                }
                if (p.room == null) continue; if (p != bar && !Alive(p, dt)) continue;
                try { if (p.run) p.room.Step(dt); } catch (Exception e) { p.errors++; if (p.errors < 5) log($"{(p == bar ? "Бар" : "Рейд " + p.id)}: ошибка в такте: {e}"); }
                foreach (var s in seats.Values) if (s.at == p && s.here) Settle(s);
                Events(p); if (tick % 3 == 0) Things(p); if (tick % 6 == 0) People(p);
            }
            Gather();
            foreach (var s in seats.Values.ToList())
            {
                if (!s.Online) continue; if (s.waiting && clock - s.asked > LOADING * 4) { var q = s.peer; log($"{s.nick}: карта так и не загрузилась"); Refuse(q, "Карта загружалась слишком долго."); Leave(q, "отключён"); continue; }
                if (s.peer.Backlog > 4 << 20) { log($"{s.nick}: не успевает принимать, соединение закрыто"); var peer = s.peer; Leave(peer, "отключён"); peer.Close(); continue; } if (!s.here || s.waiting) { Answer(s); continue; }
                if (s.force || (tick + s.Me.num) % 6 == 0) { if (s.force) Things(s.at); if (s.resync) Resync(s); Parts(s, s.force); s.force = false; } Answer(s); if ((tick + s.Me.num) % Net.SNAP_EVERY == 0 && s.peer.Backlog < 48000) s.peer.Fast(Snap(s));
            }
        }
        /// <summary>Идёт ли этот рейд. Стоит, пока люди загружаются и пока в сети нет никого из живых.</summary>
        bool Alive(Place p, double dt)
        {
            var crew = seats.Values.Where(s => s.at == p).ToList(); if (crew.Count == 0) { places.Remove(p); log($"Рейд {p.id} закончен на {p.room.t:0} с"); return false; }
            if (!p.run && p.been.Count > 0 && (crew.All(s => s.here || !s.Online) || clock - p.made > LOADING)) { p.run = true; log($"Рейд {p.id} начался, игроков {p.been.Count}"); }
            if (!p.run && p.been.Count == 0 && clock - p.made > LOADING * 3) { foreach (var s in crew) ToBar(s); return false; }
            bool live = crew.Any(s => s.Alive && s.Online); if (!p.run) return true; if (live) { p.frozen = 0; return true; } p.frozen += dt; if (p.frozen < FROZEN || !crew.Any(s => s.Alive)) { foreach (var s in crew) if (!s.Online && !s.Alive) { Out(s); seats.Remove(s.nick.ToLowerInvariant()); } return false; }
            foreach (var s in crew.Where(s => s.Alive)) { s.Me.dead = true; s.Me.hp = 0; p.room.OnPlayerDeath(s.Me, new Hurt { kind = "repeat" }); Settle(s); log($"{s.nick} не вернулся в рейд {p.id}"); Out(s); seats.Remove(s.nick.ToLowerInvariant()); } return true;
        }
        /// <summary>Записывает итог рейда и убирает вышедшего.</summary>
        void Settle(Seat s)
        {
            var me = s.Me; if (me?.summary == null || me.saved) return; me.saved = true; Save(s.ses); if (me.gone) s.at.room.players.Remove(s.id); Tell(s.at, s, me.gone ? $"{s.nick}: вышел из рейда." : $"{s.nick}: погиб. Вещи остались при теле.", !me.gone);
            if (!s.Online) news[s.id.Substring(1)] = $"Пока вас не было, вы погибли в рейде. Причина: {me.summary.by}."; log($"{s.nick}: {(me.summary.result == "out" ? "вышел через «" + me.summary.exit + "»" : "погиб, причина: " + me.summary.by)}, рейд {s.at.id}, {me.summary.time:0} с");

        }

        /* ---------- Рассылка ---------- */
        static readonly HashSet<string> OWN = new HashSet<string> { "pickup", "note", "quest", "kill", "closeloot", "reveal", "noammo", "dry", "exit", "finish", "spill" };
        static readonly HashSet<string> GUESSED = new HashSet<string> { "shot", "jump", "land", "climb", "swap", "slash", "reload", "use", "unuse", "dry", "noammo", "drop" };
        static readonly HashSet<string> NEAR = new HashSet<string> { "hit", "growl", "spotted", "burnin", "zap", "jump", "land", "climb", "swap", "slash", "reload", "use", "unuse", "open", "drop" };
        void Events(Place p)
        {
            var list = p.room.events; if (list.Count == 0) return; foreach (var s in seats.Values)
            {
                if (s.at != p || !s.here || s.waiting || !s.Online) continue; var w = new Wr(); int n = 0; w.U32(s.visit).F64(p.room.t).U16(0);
                foreach (var e in list) { bool mine = e.who == s.id; if (e.t == "impact" || e.t == "weather" || OWN.Contains(e.t) && !mine || GUESSED.Contains(e.t) && mine || !mine && e.by != s.id && NEAR.Contains(e.t) && U.Dist(e.x, e.y, s.Me.x, s.Me.y) > 130) continue; Codec.Write(w, e); n++; }
                if (n == 0) continue; w.Set(12, (byte)n); w.Set(13, (byte)(n >> 8)); s.peer.Send(Msg.Events, w.Done());
            }
            list.Clear();
        }
        void All(Place p, Msg kind, Func<Seat, byte[]> f) { foreach (var s in seats.Values) if (s.at == p && s.here && !s.waiting && s.Online) s.peer.Send(kind, f(s)); }
        /// <summary>Ящики и враги, которые изменились или появились.</summary>
        void Things(Place p)
        {
            List<Cont> fresh = null; List<int> gone = null; foreach (var c in p.room.conts) if (!p.conts.TryGetValue(c.id, out var k) || k.stamp != c.stamp || k.opened != c.opened) { p.conts[c.id] = (c.stamp, c.opened); (fresh ??= new List<Cont>()).Add(c); }
            if (p.conts.Count > p.room.conts.Count) { var live = new HashSet<int>(p.room.conts.Select(c => c.id)); gone = p.conts.Keys.Where(k => !live.Contains(k)).ToList(); foreach (int k in gone) p.conts.Remove(k); }
            if (fresh != null || gone != null) { string json = Json(w => { w.Open('{').Key("list").Open('['); if (fresh != null) foreach (var c in fresh) RaidRoom.Write(w, c); w.Close(']').Key("gone").Open('['); if (gone != null) foreach (int k in gone) w.Num(k); w.Close(']').Close('}'); }); All(p, Msg.Conts, s => Body(w => w.U32(s.visit).Str(json))); }
            if (p.room.npcs.Count > p.npcs) { string json = Npcs(p, p.npcs); p.npcs = p.room.npcs.Count; All(p, Msg.Npcs, s => Body(w => w.U32(s.visit).Str(json))); }
            int pr = p.Raid?.probe?.id ?? -1; if (pr != p.probe) { p.probe = pr; All(p, Msg.State, s => Body(w => w.U32(s.visit).I32(pr))); }
        }
        /// <summary>Клиент выполнил у себя то, в чём сервер отказал: ящики рядом с ним присылаются заново.</summary>
        void Resync(Seat s)
        {
            s.resync = false; if (s.at == bar) return; string json = Json(w => { w.Open('{').Key("list").Open('['); foreach (var c in s.at.room.conts) if (U.Dist(c, s.Me) < 6) RaidRoom.Write(w, c); w.Close(']').Key("gone").Open('[').Close(']').Close('}'); }); s.peer.Send(Msg.Conts, Body(w => w.U32(s.visit).Str(json)));
        }
        static string Npcs(Place p, int from) => Json(w => { w.Open('['); for (int i = from; i < p.room.npcs.Count; i++) RaidRoom.Write(w, p.room.npcs[i]); w.Close(']'); });
        /// <summary>Кто в комнате и как одет. Погибший остаётся в том, в чём погиб.</summary>
        void People(Place p)
        {
            var fresh = new List<string>(); var gone = new List<string>(); foreach (var q in p.room.players.Values) { if (q.dead && p.crew.ContainsKey(q.id)) continue; string look = Look(q); if (p.crew.TryGetValue(q.id, out var old) && old == look) continue; p.crew[q.id] = look; fresh.Add(look); }
            foreach (var id in p.crew.Keys.ToList()) if (!p.room.players.ContainsKey(id)) { p.crew.Remove(id); gone.Add(id); } if (fresh.Count == 0 && gone.Count == 0) return; string json = People(fresh, gone); All(p, Msg.Crew, s => Body(w => w.U32(s.visit).Str(json)));
        }
        static string People(IEnumerable<string> list, IEnumerable<string> gone) => Json(w => { w.Open('{').Key("list").Open('['); foreach (var q in list) w.Raw(q); w.Close(']').Key("gone").Open('['); foreach (var q in gone) w.Str(q); w.Close(']').Close('}'); });
        static string Look(Player q) => Json(w => { w.Open('{').Key("id").Str(q.id).Key("num").Num(q.num).Key("nick").Str(q.nick).Key("squad").Num(q.squad).Key("on").Num(q.online ? 1 : 0); foreach (var s in Profile.SLOTS) { var it = q.p.equip[s]; w.Key(s).Str(it?.id); if (it?.mods != null) { w.Key(s + "m"); SaveFormat.Write(w, it.mods); } } w.Close('}'); });

        static string PartKey(Seat s, Part k)
        {
            if (k == Part.Sets) return Mirror.Sets(s.ses.profile); var p = s.ses.profile; var me = s.Me; var w = new SaveFormat.W { uids = true, noMag = k == Part.Bags };
            if (k == Part.Bags) SaveFormat.Bags(w.Open('{'), p); else if (k == Part.Stash) { w.Open('{').Key("stash"); SaveFormat.Write(w, p.stash); } else if (k == Part.Stats) SaveFormat.Stats(w.Open('{'), p); else Self(w.Open('{'), s, false); return w.Close('}').ToString();
        }
        static string PartJson(Seat s, Part k) => k == Part.Bags ? Json(w => { SaveFormat.Bags(w.Open('{'), s.ses.profile); w.Close('}'); }) : k == Part.Self ? Json(w => { Self(w.Open('{'), s, true); w.Close('}'); }) : null;
        static void Self(SaveFormat.W w, Seat s, bool full)
        {
            var me = s.Me; w.Key("cheat").Num((int)me.cheat).Key("open").Num(me.open?.id ?? -1).Key("buffs").Open('['); foreach (var b in me.buffs) w.Open('{').Key("id").Str(b.id).Key("t").Num(full ? Math.Round(b.t, 2) : Math.Floor((b.t + s.at.room.t) / 3)).Close('}'); w.Close(']').Key("marks").Open('[');
            if (s.at.Raid is { } r) foreach (var m in r.marks) if (m.who == s.id) w.Open('{').Key("id").Num(m.id).Key("quest").Str(m.quest).Key("item").Str(m.item).Key("area").Str(m.area).Key("x").Num(m.x).Key("y").Num(m.y).Close('}'); w.Close(']');
        }
        /// <summary>Отправляет изменившиеся части профиля. all: клиент только что что-то сделал и мог угадать неверно, нужны все.</summary>
        void Parts(Seat s, bool all)
        {
            for (int i = 0; i < Net.PARTS; i++) { var k = (Part)i; if ((k == Part.Stash && !all || k == Part.Sets) && s.at != bar) continue; string key = PartKey(s, k); if (key == s.parts[i] && !(all && k != Part.Sets && (k != Part.Stash || s.at == bar))) continue; s.parts[i] = key; string json = PartJson(s, k) ?? key; s.peer.Send(Msg.Part, Body(w => w.U32(s.visit).U8((int)k).Str(json))); }
        }
        void Answer(Seat s) { foreach (var (n, r) in s.results) s.peer.Send(Msg.Result, Body(w => { w.U32(n); Codec.Write(w, r); })); s.results.Clear(); }
        /// <summary>Полное состояние комнаты для того, кто в неё вошёл.</summary>
        void Full(Seat s)
        {
            var p = s.at; Things(p); People(p); s.npcs.Clear(); s.snap = 0; s.force = false; var me = s.Me; string conts = Json(w => { w.Open('['); foreach (var c in p.room.conts) RaidRoom.Write(w, c); w.Close(']'); }), npcs = Npcs(p, 0), crew = People(p.crew.Values, new string[0]);
            s.peer.Send(Msg.Full, Body(w => { w.U32(s.visit).F64(p.room.t).U8(Flags(p)).I32(p.probe).F64(me.enterT).Str(conts).Str(npcs).Str(crew); for (int i = 0; i < Net.PARTS; i++) { string key = PartKey(s, (Part)i); s.parts[i] = key; w.Str(PartJson(s, (Part)i) ?? key); } w.F32(me.yaw).F32(me.pitch); Own(w, s); })); s.queue = null;
        }
        /// <summary>Идёт ли время, открыты ли Окна, стоят ли враги, и номер погоды в старших битах: из меню разработчика её меняют на ходу.</summary>
        static int Flags(Place p) => (p.run ? 1 : 0) | (p.Raid is { } r ? (r.exitsOpen ? 2 : 0) | (r.calm ? 4 : 0) | Array.IndexOf(Dev.WEATHER, r.map.weather) + 1 << 3 : 0);
        static void Own(Wr w, Seat s) { var me = s.Me; w.U32(s.ack); Pred.Of(me).Write(w); w.F32(me.hp).U8((me.heal != null ? 1 : 0) | (me.burn > 0 ? 2 : 0) | (me.exit is { on: true } ? 4 : 0) | (me.dead ? 8 : 0)).F32(me.exit?.t ?? 0); }
        /// <summary>Снимок мира в один пакет: сам игрок, другие люди и столько врагов, сколько поместится. Первыми идут ближние и те, о ком дольше молчали.</summary>
        byte[] Snap(Seat s)
        {
            var p = s.at; var me = s.Me; var w = new Wr(Net.DATAGRAM); w.U32(s.visit).U32(++s.snap).F64(p.room.t).U8(Flags(p)); Own(w, s); var men = p.room.players.Values.Where(q => q != me && !q.gone).OrderBy(q => U.Dist(q, me)).Take(20).ToList(); w.U8(men.Count); foreach (var q in men) ManRec.Of(q).Write(w);
            var npcs = p.room.npcs; while (s.npcs.Count < npcs.Count) s.npcs.Add((default, -1)); int left = (Net.DATAGRAM - 24 - w.Length) / NpcRec.SIZE; var send = new List<(double k, int i, NpcRec r)>();
            for (int i = 0; i < npcs.Count; i++) { var n = npcs[i]; if (n.dead) continue; double d = U.Dist(n, me); if (d > 230) continue; var (was, at) = s.npcs[i]; double age = at < 0 ? 5 : clock - at; if (age < (d > 120 ? 0.12 : d > 60 ? 0.06 : 0)) continue; var r = NpcRec.Of(n, i); if (age < 1 && was.Equals(r)) continue; send.Add((age / (12 + d), i, r)); }
            if (send.Count > left) { send.Sort((a, b) => b.k.CompareTo(a.k)); send.RemoveRange(left, send.Count - left); } w.U8(send.Count); foreach (var (_, i, r) in send) { r.Write(w); s.npcs[i] = (r, clock); } return w.Done();
        }
        /// <summary>Остановка сервера. Кто был в рейде, вернётся в бар с тем, с чем вышел.</summary>
        public void Shutdown() { foreach (var s in seats.Values.ToList()) { if (s.at == bar && s.here) Save(s.ses); if (s.Online) { Say(s, "Сервер остановлен."); s.peer.Close(); } } store.Flush(); }
    }
}
