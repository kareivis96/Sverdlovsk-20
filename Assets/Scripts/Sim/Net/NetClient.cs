// Клиент общего сервера: подключение, вход в комнаты, команды с немедленным откликом. О графике и сокетах не знает.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace S20.Sim.Net
{
    /// <summary>Связь с сервером, как её видит клиент.</summary>
    public interface ILink
    {
        void Send(Msg kind, byte[] body); void Fast(byte[] body); bool Next(out Msg kind, out byte[] body);
        /// <summary>Ping: время ответа в секундах. Why: из-за чего связь закрылась.</summary>
        bool Open { get; } string Why { get; } double Ping { get; } void Close();
    }
    /// <summary>Очередь у гермодвери, как её показывает окно.</summary>
    public sealed class QueueInfo
    {
        /// <summary>until: когда рейд уйдёт, по часам клиента; меньше нуля, если отсчёта нет. all: собрались все, отсчёт короткий.</summary>
        public double until = -1; public int bar, squad = 1; public bool me, all; public List<(string nick, int squad)> list = new List<(string, int)>(); public List<(int id, double t, List<string> crew)> raids = new List<(int, double, List<string>)>();
        /// <summary>Часы клиента, когда пришли эти данные.</summary>
        public double at;
    }

    public sealed class NetClient
    {
        /// <summary>Dial: устанавливается связь. Load: собирается карта. Show: карта готова, клиент строит сцену. Sync: ждём состояние комнаты. Play: игра. Off: всё закончилось, причина в why.</summary>
        public enum Phase { Dial, Load, Show, Sync, Play, Off }
        sealed class Local : Rules { protected override void Save(Session s) { } protected override Res Travel(Session s, Cmd c) => null; }
        const double RETRY = 45, DIAL_GAP = 2; static readonly HashSet<string> HERE = new HashSet<string> { "move", "split", "unload", "drop", "fold", "mod", "unmod", "bind", "sort", "trade", "charity", "bench", "quest.take", "quest.done", "quest.drop", "close" };
        readonly Func<ILink> dial; readonly string client; Task<ILink> calling; ILink link; readonly Rules rules = new Local(); double lostAt = -1, dialAt = -1; bool welcomed;
        /// <summary>Сервер разрешает меню разработчика.</summary>
        public bool dev;
        public Phase phase { get; private set; } = Phase.Dial; public string nick { get; private set; } public string id { get; private set; } public string why { get; private set; } string stamp = "";
        /// <summary>Комната, которую показывает клиент. Пока связь потеряна, остаётся прежняя.</summary>
        public Mirror world { get; private set; } public QueueInfo queue { get; private set; } = new QueueInfo(); public double Ping => link?.Ping ?? 0;
        /// <summary>Связь прервалась посреди игры, клиент пробует подключиться снова.</summary>
        public bool Lost => lostAt >= 0; public string kind { get; private set; }
        public Action<string, bool> say = (_, __) => { }; public Func<int, MapData> raidMap = MapGen.GenerateRaid;
        uint visit; int seed; (string kind, int seed, MapData map) cache; Task<(MapData map, ulong print)> building; ulong print; uint sent, answered; readonly Dictionary<uint, Action<Res>> asks = new Dictionary<uint, Action<Res>>(); readonly HashSet<uint> own = new HashSet<uint>(); readonly List<(Action<Res> f, Res r)> done = new List<(Action<Res>, Res)>(); readonly string[] parts = new string[Net.PARTS]; readonly List<string> conts = new List<string>(); readonly Queue<int> acts = new Queue<int>();

        /// <summary>dial устанавливает связь и может ждать: вызывается в стороне от главного потока.</summary>
        public NetClient(string nick, string client, Func<ILink> dial) { this.nick = nick; this.client = client; this.dial = dial; }
        bool Waiting => answered != sent;

        /* ---------- Связь ---------- */
        /// <summary>Разбирает всё, что пришло. Вызывается каждый кадр.</summary>
        public void Update(double clock)
        {
            if (phase == Phase.Off) return; if (link == null) { Dial(clock); if (link == null) return; }
            // Сначала сообщения, потом обрыв: перед закрытием сервер пишет причину
            bool open = link.Open; for (int n = 0; n < 4000 && link != null && link.Next(out var k, out var body); n++) try { Take(k, body, clock); } catch (WireException e) { End("Сервер прислал то, чего клиент не понимает: " + e.Message + "."); return; } catch (Exception e) when (e is FormatException || e is NullReferenceException || e is ArgumentException || e is IndexOutOfRangeException || e is InvalidOperationException) { End("Ответ сервера не разобран: " + e.Message + "."); return; }
            if (phase == Phase.Off || link == null) return; if (!open) { Broken(clock); return; }
            if (building != null && building.IsCompleted)
            {
                var job = building; building = null; if (job.IsFaulted) { End("Не удалось собрать карту."); return; } cache = (kind, seed, job.Result.map); print = job.Result.print; Room r = kind == "bar" ? new BarRoom() : (Room)new RaidRoom(cache.map); world = new Mirror(visit, r, id, nick); phase = Phase.Show;
            }
        }
        void Dial(double clock)
        {
            if (calling == null) { if (clock < dialAt) return; calling = Task.Run(dial); return; } if (!calling.IsCompleted) return; var c = calling; calling = null;
            if (c.IsFaulted || c.Result == null) { string text = (c.Exception?.InnerException ?? c.Exception)?.Message; if (!Lost) End(text ?? "Сервер не отвечает."); else if (clock - lostAt > RETRY) End("Связь с сервером потеряна."); else dialAt = clock + DIAL_GAP; return; }
            link = c.Result; welcomed = false; sent = answered = 0; var w = new Wr(); w.U16(Net.VERSION).U32(Data.Hash).Str(nick).Str(client); link.Send(Msg.Hello, w.Done());
        }
        /// <summary>Связь закрылась. Из игры пробуем вернуться, при первом подключении сообщаем причину.</summary>
        void Broken(double clock)
        {
            string text = link.Why; link.Close(); link = null; Forget(); building = null; if (id == null) { End(text ?? "Сервер не отвечает."); return; } if (!Lost) lostAt = clock; dialAt = clock + 0.3; if (clock - lostAt > RETRY) End("Связь с сервером потеряна.");
        }
        void Forget() { asks.Clear(); own.Clear(); done.Clear(); conts.Clear(); acts.Clear(); Array.Clear(parts, 0, Net.PARTS); answered = sent; queue = new QueueInfo(); }
        void End(string text) { why = text; phase = Phase.Off; link?.Close(); link = null; Forget(); U.skew = 0; if (calling != null) { calling.ContinueWith(t => { if (!t.IsFaulted) t.Result?.Close(); }); calling = null; } }
        /// <summary>Игрок отключается сам.</summary>
        public void Quit() { if (phase == Phase.Off) return; link?.Send(Msg.Bye, new byte[0]); End(null); }

        void Take(Msg k, byte[] body, double clock)
        {
            var r = new Rd(body); if (k == Msg.Refuse) { End(r.Str()); return; } if (k == Msg.Say) { string text = r.Str(); say(text, r.Bit()); return; }
            if (k == Msg.Welcome) { id = r.Str(); nick = r.Str(); stamp = r.Str(); U.skew = 0; U.skew = r.F64() - U.Now(); dev = r.Bit(); welcomed = true; return; } if (!welcomed) return;
            if (k == Msg.Result) { uint n = r.U32(); Result(n, Codec.Result(r)); return; }
            if (k == Msg.Queue) { Queue(r.Str(), clock); return; }
            if (k == Msg.Place)
            {
                visit = r.U32(); kind = r.Str(); seed = r.I32(); r.I32(); lostAt = -1; Forget(); phase = Phase.Load; int n = seed; string what = kind; var gen = raidMap; var ready = cache.map != null && cache.kind == kind && cache.seed == seed ? cache.map : null;
                building = Task.Run(() => { var m = ready ?? (what == "bar" ? MapGen.GenerateBar() : gen(n)); return (m, Net.Print(m)); }); return;
            }
            if (r.U32() != visit || world == null || world.visit != visit || phase < Phase.Sync) return;
            switch (k)
            {
                case Msg.Full: world.Full(r, clock); phase = Phase.Play; break;
                case Msg.Fast: world.Snap(r, clock); break; case Msg.Events: world.Events(r); break; case Msg.Crew: world.Crew(r.Str()); break; case Msg.Npcs: world.Npcs(r.Str()); break; case Msg.State: world.Probe(r.I32()); break;
                // Пока сервер не ответил на свои же команды, его состояние старше того, что игрок видит в сумке
                case Msg.Conts: if (Waiting) conts.Add(r.Str()); else world.Conts(r.Str()); break;
                case Msg.Part: { int i = r.U8(); if (i >= Net.PARTS) break; if (Waiting) parts[i] = r.Str(); else world.Section((Part)i, r.Str()); break; }
            }
        }
        void Queue(string json, double clock)
        {
            var j = J.Parse(json); double left = j.N("left"); var q = new QueueInfo { at = clock, until = left < 0 ? -1 : clock + left, bar = j.I("bar"), me = j.I("me") != 0, squad = j.I("squad", 1), all = j.I("all") != 0 }; foreach (var o in j["list"].arr) q.list.Add((o.S("nick"), o.I("squad", 1)));
            foreach (var o in j["raids"].arr) { var crew = new List<string>(); foreach (var c in o["crew"].arr) crew.Add(c.str); q.raids.Add((o.I("id"), o.N("t"), crew)); } queue = q;
        }
        void Result(uint n, Res r)
        {
            if (n > answered) answered = n; if (asks.TryGetValue(n, out var f)) { asks.Remove(n); if (f != null) done.Add((f, r)); } else if (own.Remove(n) && !r.ok && r.msg != null) say(r.msg, true); if (Waiting) return;
            if (world != null && phase == Phase.Play) { foreach (var c in conts) world.Conts(c); for (int i = 0; i < Net.PARTS; i++) if (parts[i] != null) world.Section((Part)i, parts[i]); } conts.Clear(); Array.Clear(parts, 0, Net.PARTS);
            var list = done.ToArray(); done.Clear(); foreach (var (g, q) in list) g(q);
        }

        /* ---------- Игра ---------- */
        /// <summary>Сцена построена, можно входить в комнату.</summary>
        public void Shown() { if (phase != Phase.Show) return; phase = Phase.Sync; var w = new Wr(); w.U32(visit).U64(print); link?.Send(Msg.Ready, w.Done()); }
        /// <summary>Такт игры, 60 раз в секунду.</summary>
        public void Tick(double clock) { if (phase != Phase.Play || world == null || link == null) return; int act = acts.Count > 0 ? acts.Dequeue() : 0; world.Tick(clock, act); link.Fast(world.Inputs()); }
        /// <summary>Нажатие: перезарядка, смена оружия, быстрый слот, отмена. Уходит вместе с движением.</summary>
        public void Act(string a, string slot = null, int i = 0) { int k = Inp.Code(a, slot, i); if (k > 0 && acts.Count < 4) acts.Enqueue(k); }
        /// <summary>Команда с немедленным откликом: клиент выполняет её у себя, сервер повторяет. Если сервер откажет, вернётся его состояние.</summary>
        public Res Do(Cmd c)
        {
            if (phase != Phase.Play || Lost) return Res.Err("Нет связи с сервером"); if (!HERE.Contains(c.t)) { Ask(c, null); return Res.Ok(); }
            uint n = sent + 1; U.Stamp(stamp + n.ToString("x") + "."); Res r; try { r = rules.Run(world.ses, c); } finally { U.Stamp(null); } if (!r.ok) return r; own.Add(Post(c)); return r;
        }
        /// <summary>Команда, исход которой решает сервер. f вызывается, когда он ответит.</summary>
        public void Ask(Cmd c, Action<Res> f) { if (phase != Phase.Play || Lost) { f?.Invoke(Res.Err("Нет связи с сервером")); return; } asks[Post(c)] = f; }
        uint Post(Cmd c) { var w = new Wr(); w.U32(++sent); Codec.Write(w, c); link.Send(Msg.Do, w.Done()); return sent; }
        /// <summary>Кнопка взаимодействия. В баре решает сам клиент, в рейде сервер проверяет расстояние и отвечает.</summary>
        public void Interact(Action<Res> f)
        {
            var room = world.room; var me = world.me; if (me.dead || me.gone) return; var n = room.Nearest(me); if (room.kind == "bar") { f(new Res { ok = true, act = n }); return; }
            if (n == null && me.exit == null) return; Ask(new Cmd { t = "interact", a = n?.kind ?? "exit", i = n?.cont?.id ?? n?.mark?.id ?? 0 }, f);
        }
    }
}
