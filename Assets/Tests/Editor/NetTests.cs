// Проверки общего сервера: несколько клиентов в одном процессе, связь с задержкой, разбросом и потерями, время идёт быстрее настоящего.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using S20.Sim;
using S20.Sim.Net;
using Frame = S20.Sim.Net.Frame;

namespace S20.Tests
{
    public class NetTests
    {
        const double TICK = GameServer.TICK;
        [OneTimeSetUp] public void Load() => new SimTests().Load();

        /// <summary>Сеть в памяти. Надёжные сообщения приходят по порядку, быстрые могут потеряться и обогнать друг друга.</summary>
        sealed class Line : IPeer, ILink
        {
            public readonly World net; public double lag, jitter, loss; public bool dead; readonly Random rnd; double upAt, downAt; readonly List<(double t, bool fast, Msg k, byte[] b)> up = new List<(double, bool, Msg, byte[])>(), down = new List<(double, bool, Msg, byte[])>(); public long upBytes, downBytes; public int maxFast;
            public Line(World net, double lag, double jitter, double loss, int seed) { this.net = net; this.lag = lag; this.jitter = jitter; this.loss = loss; rnd = new Random(seed); }
            double Late() => net.clock + lag / 2 + rnd.NextDouble() * jitter;
            public void ToServer(Msg k, byte[] b, bool fast) { if (dead) return; upBytes += b.Length; if (fast) { if (rnd.NextDouble() >= loss) up.Add((Late(), true, k, b)); } else up.Add((upAt = Math.Max(upAt, Late() + (rnd.NextDouble() < loss ? 0.2 : 0)), false, k, b)); }
            public void ToClient(Msg k, byte[] b, bool fast) { if (dead) return; downBytes += b.Length; if (fast) { maxFast = Math.Max(maxFast, b.Length); if (rnd.NextDouble() >= loss) down.Add((Late(), true, k, b)); } else down.Add((downAt = Math.Max(downAt, Late() + (rnd.NextDouble() < loss ? 0.2 : 0)), false, k, b)); }
            static bool Pop(List<(double t, bool fast, Msg k, byte[] b)> l, double now, out (double t, bool fast, Msg k, byte[] b) q) { int at = -1; for (int i = 0; i < l.Count; i++) if (l[i].t <= now && (at < 0 || l[i].t < l[at].t)) at = i; q = default; if (at < 0) return false; q = l[at]; l.RemoveAt(at); return true; }
            public void Deliver(Lobby lobby) { while (Pop(up, net.clock, out var q)) if (q.fast) lobby.Fast(this, q.b); else lobby.Message(this, q.k, q.b); if ((dead || closed && up.Count == 0) && !told) { told = true; lobby.Leave(this); } }
            bool told, closed; public bool Next(out Msg kind, out byte[] body) { bool ok = Pop(down, net.clock, out var q); kind = q.k; body = q.b; return ok; }
            void IPeer.Send(Msg kind, byte[] body) => ToClient(kind, body, false); void IPeer.Fast(byte[] body) => ToClient(Msg.Fast, body, true); void ILink.Send(Msg kind, byte[] body) => ToServer(kind, body, false); void ILink.Fast(byte[] body) => ToServer(Msg.Fast, body, true);
            public int Backlog => 0; public double Silence => dead ? 99 : 0; public string Where => "память"; public bool Open => !dead && !(closed && down.Count == 0); public string Why => "обрыв"; public double Ping => lag; public void Close() { closed = true; }
        }
        sealed class Cl
        {
            public NetClient n; public Line line; public World w; public string name; public List<string> said = new List<string>(); public Action<Cl> think = _ => { }; public List<Ev> seen = new List<Ev>(); public Mirror M => n.world; public Player Me => n.world.me; public PlayerInput I => n.world.me.input; public bool Play => n.phase == NetClient.Phase.Play; public bool Raid => Play && n.world.room is RaidRoom; public RaidRoom R => (RaidRoom)n.world.room;
            public double drift, jerk; double lx, ly; bool had;
            public void Step()
            {
                n.Update(w.clock); if (n.phase == NetClient.Phase.Show) { n.Shown(); had = false; } if (!Play) return; think(this); n.Tick(w.clock); seen.AddRange(M.room.events); M.room.events.Clear(); double x = Me.x + Me.ox, y = Me.y + Me.oy; if (had) jerk = Math.Max(jerk, U.Dist(x, y, lx, ly)); lx = x; ly = y; had = true;
            }
        }
        sealed class World
        {
            public double clock = 1000; public MemoryStore store = new MemoryStore(); public Lobby lobby; public List<Cl> all = new List<Cl>(); public List<string> log = new List<string>(); int seeds = 1; public double lag = 0.08, jitter = 0.02, loss = 0.03; static readonly Dictionary<int, MapData> maps = new Dictionary<int, MapData>();
            public World(int seed = 5, Func<int, MapData> map = null) { lobby = new Lobby(store) { seed = () => seed, log = s => log.Add(s) }; if (map != null) lobby.raidMap = map; gen = map; } readonly Func<int, MapData> gen;
            public Cl Join(string name, string client = null, string nick = null)
            {
                var c = new Cl { w = this, name = name }; c.n = new NetClient(nick ?? name, client ?? name, () => c.line = new Line(this, lag, jitter, loss, seeds++)) { say = (s, _) => c.said.Add(s) }; if (gen != null) c.n.raidMap = gen; all.Add(c); return c;
            }
            public void Run(double sec, Func<bool> until = null)
            {
                int n = (int)(sec / TICK); for (int i = 0; i < n; i++) { clock += TICK; foreach (var c in all) c.line?.Deliver(lobby); lobby.Step(TICK); foreach (var c in all) c.Step(); if (until != null && until()) return; }
                if (until != null) Assert.Fail($"не дождались за {sec} с: {string.Join(" | ", log.Skip(Math.Max(0, log.Count - 6)))} | {string.Join(", ", all.Select(c => c.name + ":" + c.n.phase + ":" + c.n.why + ":" + string.Join("/", c.said)))}");
            }
            /// <summary>Ждёт то, что считается в другом потоке: установку связи и сборку карты.</summary>
            public void Wait(Func<bool> until, double sec = 60) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (!until()) { Run(TICK * 2); Thread.Sleep(1); if (sw.Elapsed.TotalSeconds > sec) Assert.Fail($"не дождались: {string.Join(" | ", log.Skip(Math.Max(0, log.Count - 6)))} | {string.Join(", ", all.Select(c => c.name + ":" + c.n.phase + ":" + c.n.why))}"); } }
            public void Bar(params Cl[] list) => Wait(() => list.All(c => c.Play && c.M.room.kind == "bar" && c.M.now > 0));
            public void ToRaid(params Cl[] list) { Bar(list); foreach (var c in list) c.n.Do(new Cmd { t = "queue" }); Wait(() => list.All(c => c.Raid && c.M.run)); }
            /// <summary>Комната сервера, в которой игрок c.</summary>
            public Player Real(Cl c) { var seats = (System.Collections.IDictionary)typeof(Lobby).GetField("seats", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(lobby); var s = seats[c.n.nick.ToLowerInvariant()]; return ((Session)s.GetType().GetField("ses").GetValue(s)).me; }
            public Room Hall(Cl c) { var seats = (System.Collections.IDictionary)typeof(Lobby).GetField("seats", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(lobby); var s = seats[c.n.nick.ToLowerInvariant()]; return ((Session)s.GetType().GetField("ses").GetValue(s)).room; }
        }
        static void Quiet(World w, Cl c) { var r = (RaidRoom)w.Hall(c); foreach (var n in r.npcs) { n.dead = true; } }

        [Test] public void N00_Числа_и_сообщения_переживают_пересылку()
        {
            var e = new Ev { t = "shot", who = "@a", by = "7", x = 1.5, y = -2, z = 3, yaw = 1, cls = "smg", kickP = 0.1, luck = 77, n = -4, npc = true, big = true, up = new Up { kind = "open", key = "smg", tier = 2, level = 1 }, summary = new Summary { result = "out", time = 5, gain = -3 } }; var w = new Wr(); Codec.Write(w, e); var o = Codec.Event(new Rd(w.Done()));
            foreach (var f in typeof(Ev).GetFields()) if (f.FieldType == typeof(double)) Assert.AreEqual((double)f.GetValue(e), (double)f.GetValue(o), 1e-6, f.Name); else if (f.FieldType != typeof(Up) && f.FieldType != typeof(Summary)) Assert.AreEqual(f.GetValue(e), f.GetValue(o), f.Name); Assert.AreEqual("smg", o.up.key); Assert.AreEqual(-3, o.summary.gain); Assert.IsTrue(double.IsNaN(Codec.Event(new Rd(One(new Ev { t = "a" }))).z));
            byte[] One(Ev q) { var v = new Wr(); Codec.Write(v, q); return v.Done(); }
            var c = new Cmd { t = "move", from = new Loc { c = "loot", uid = "a1", x = -1, y = 3, r = 1 }, to = new Loc { c = "equip", slot = "w1" }, i = 5 }; c.buy.Add(("pm_1", 2)); c.sell.Add(("pack", "u", 3)); w = new Wr(); Codec.Write(w, c); var d = Codec.Command(new Rd(w.Done())); Assert.AreEqual((-1, 3, 1, "a1"), (d.from.x, d.from.y, d.from.r, d.from.uid)); Assert.AreEqual("w1", d.to.slot); Assert.AreEqual(("pm_1", 2), d.buy[0]); Assert.AreEqual(("pack", "u", 3), d.sell[0]);
            var big = new byte[5000]; for (int i = 0; i < big.Length; i++) big[i] = (byte)(i % 7); var fr = Frame.Make(12, big); Assert.Less(fr.Length, 1000); var body = new byte[fr.Length - Frame.HEAD]; Buffer.BlockCopy(fr, Frame.HEAD, body, 0, body.Length); Assert.AreEqual(big, Frame.Open(fr[4], body, 9000).body); Assert.Throws<WireException>(() => Frame.Open(fr[4], body, 3000));
            foreach (var (s, ok) in new[] { ("Вася", true), ("a", false), ("  Ли  Хо ", true), ("12345678901234567", false), ("а/б", false), ("", false), (null, false) }) Assert.AreEqual(ok, Net.Nick(s) != null, s ?? "null"); Assert.AreEqual("Ли Хо", Net.Nick("  Ли  Хо ")); Assert.IsTrue(Net.Address("192.168.0.5", out var h, out int p)); Assert.AreEqual(("192.168.0.5", Net.PORT), (h, p)); Assert.IsTrue(Net.Address(" host:81 ", out h, out p)); Assert.AreEqual(("host", 81), (h, p)); Assert.IsFalse(Net.Address("a:b", out _, out _)); Assert.IsFalse(Net.Address("", out _, out _)); Assert.IsFalse(Net.Address("a b", out _, out _));
        }
        [Test] public void N01_Двое_видят_друг_друга_в_баре()
        {
            var w = new World(); var a = w.Join("Аня"); w.Bar(a); var b = w.Join("Боря"); w.Bar(a, b); w.Run(1); Assert.AreEqual(2, a.M.room.players.Count); var ab = a.M.room.players[b.n.id]; Assert.AreEqual("Боря", ab.nick); Assert.IsFalse(ab.gone);
            double x = b.Me.x, y = b.Me.y; b.think = c => { c.I.my = 1; c.I.yaw = 1; }; w.Run(1.5); b.think = c => c.I.my = 0; w.Run(1); Assert.Greater(U.Dist(x, y, b.Me.x, b.Me.y), 1); Assert.Less(U.Dist(ab, b.Me), 0.05); Assert.Less(U.Dist(w.Real(b), b.Me), 0.02); Assert.AreEqual(0, b.M.fixes, b.M.lastFix); Assert.IsTrue(a.said.Any(s => s.Contains("Боря")), string.Join("|", a.said));
            var late = w.Join("Вася"); w.Bar(late); w.Run(0.5); Assert.AreEqual(3, late.M.room.players.Count); b.n.Quit(); w.Run(1); Assert.AreEqual(2, a.M.room.players.Count);
        }
        [Test] public void N02_Торговля_и_сумка_через_сервер()
        {
            var w = new World { lag = 0.2 }; var a = w.Join("Аня"); w.Bar(a); w.Run(1); var p = a.Me.p; double m = p.money; string id = Data.traders.Values.SelectMany(t => t.stock).Select(s => s.id).First(s => Data.items[s].price * 2 < m && Data.items[s].w * Data.items[s].h == 1 && !p.stash.items.Any(o => o.id == s) && !p.pockets.items.Any(o => o.id == s));
            var r = a.n.Do(new Cmd { t = "trade", trader = Trader(id), dest = "stash", buy = { (id, 2) } }); Assert.IsTrue(r.ok, r.msg); Assert.Less(p.money, m); var it = p.stash.items.First(o => o.id == id); string uid = it.uid;
            // Сразу же, не дожидаясь ответа, перекладываем купленное: номера предметов у клиента и сервера одинаковы
            r = a.n.Do(new Cmd { t = "move", from = new Loc { c = "stash", uid = uid }, to = new Loc { c = "pockets", x = -1, y = -1 } }); Assert.IsTrue(r.ok, r.msg); w.Run(1.5); var real = w.Real(a).p; Assert.IsTrue(a.said.Count == 0, string.Join("|", a.said)); Assert.AreEqual(real.money, a.Me.p.money, 1e-6);
            Assert.AreEqual(Bag(real), Bag(a.Me.p)); Assert.AreEqual(Bag(w.store.Load("u-аня"), false), Bag(real, false));
            r = a.n.Do(new Cmd { t = "trade", trader = Trader("med_1"), dest = "stash", buy = { ("med_1", 99999) } }); Assert.IsFalse(r.ok); r = a.n.Do(new Cmd { t = "trade", trader = Trader("med_1"), dest = "stash", sell = { ("stash", a.Me.p.stash.items[0].uid, -5) } }); Assert.IsFalse(r.ok);
            Res got = null; a.n.Ask(new Cmd { t = "craft", key = "нет", tier = 9, @base = "x" }, q => got = q); w.Run(1); Assert.IsNotNull(got); Assert.IsFalse(got.ok); Assert.AreEqual(NetClient.Phase.Play, a.n.phase);
        }
        static MapData Village(int seed) => MapGen.GenerateVillage(seed);
        [Test] public void N03_Движение_совпадает_с_сервером_при_плохой_связи()
        {
            var w = new World(5, Village) { lag = 0.12, jitter = 0.05, loss = 0.06 }; var a = w.Join("Аня"); w.ToRaid(a); Quiet(w, a); var rnd = new Random(3); int t = 0; double way = 0, x0 = a.Me.x, y0 = a.Me.y; a.seen.Clear();
            a.think = c =>
            {
                var i = c.I; way += U.Dist(c.Me.x, c.Me.y, x0, y0); x0 = c.Me.x; y0 = c.Me.y; if (t++ % 40 == 0) { i.mx = rnd.Next(-1, 2); i.my = rnd.Next(-1, 2) + 0.5 > 0 ? 1 : -1; i.sprint = rnd.Next(2) == 0; i.crouch = rnd.Next(5) == 0; i.lean = rnd.Next(-1, 2); i.fire = rnd.Next(4) == 0; i.aim = rnd.Next(4) == 0; } i.yaw += Math.Sin(t * 0.02) * 0.05; i.pitch = Math.Sin(t * 0.013) * 0.4; i.jump = t % 90 < 6;
                if (t % 170 == 0) c.n.Act("reload"); if (t % 260 == 0) c.n.Act("slot", t % 520 == 0 ? "w1" : "knife"); if (t % 700 == 0) c.n.Act("quick", null, 0);
            };
            w.Run(60); a.think = c => { c.I.mx = c.I.my = 0; c.I.fire = c.I.jump = false; }; w.Run(1); var real = w.Real(a); Console.WriteLine($"   путь {way:0} м, поправок {a.M.fixes}, наибольшая {a.M.drift:0.000} м, последняя {a.M.lastFix}, выстрелов {a.seen.Count(e => e.t == "shot")}, лез {a.seen.Count(e => e.t == "climb")}, рывок картинки {a.jerk:0.00} м, вверх {a.line.upBytes / 61 / 1024.0:0.0} КБ/с, вниз {a.line.downBytes / 61 / 1024.0:0.0} КБ/с");
            Assert.Greater(way, 60); Assert.Less(U.Dist(real, a.Me), 0.02); Assert.AreEqual(real.hp, a.Me.hp, 1); Assert.AreEqual(real.shots, a.Me.shots); Assert.LessOrEqual(a.M.fixes, 6, a.M.lastFix); Assert.Less(a.jerk, 0.5); Assert.AreEqual(Bag(real.p), Bag(a.Me.p)); Assert.LessOrEqual(a.line.maxFast, Net.DATAGRAM);
        }
        /// <summary>Ставит игроков друг напротив друга на ровном месте.</summary>
        static void Duel(World w, Cl a, Cl b, double d)
        {
            var room = w.Hall(a); var A = w.Real(a); var B = w.Real(b); var s = room.space; for (int k = 0; k < 4000; k++) { double x = 20 + k * 7.3 % (room.map.size - 40), y = 20 + k * 3.1 % (room.map.size - 40); bool ok = true; for (double q = -4; q <= 4 && ok; q += 1) ok = s.Free(x, y + q, 0.6) && s.Free(x + d, y + q, 0.6) && s.Clear(x, y, room.Ground(x, y) + 1.6, x + d, y + q, room.Ground(x + d, y + q) + 1.2) && Math.Abs(room.Ground(x + d, y + q) - room.Ground(x, y)) < 0.8 && room.map.land.Water(x, y + q) < 0.05 && room.map.land.Water(x + d, y + q) < 0.05; if (!ok) continue; SimTests.Place(room, A, x, y); SimTests.Place(room, B, x + d, y); return; }
            Assert.Fail("нет ровного места");
        }
        static void Aim(Cl c, Ent e, double up = 0) { SimTests.LookAt(c.Me, e.x, e.y, e.Chest + up); }
        [Test] public void N04_Попадания_по_бегущему_игроку_засчитываются()
        {
            var w = new World(5, Village) { lag = 0.15, jitter = 0.02 }; var a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); b.n.Do(new Cmd { t = "squad", i = 2 }); w.Run(0.5); Assert.AreEqual(2, b.n.queue.squad); w.ToRaid(a, b); Quiet(w, a); var A = w.Real(a); var B = w.Real(b); Assert.Greater(U.Dist(A, B), 60, "отряды стартуют порознь"); Assert.IsFalse(a.M.room.players[b.n.id].mate);
            string rifle = Data.itemList.First(o => o.cls == "assault").id; var g = new Item(rifle) { mag = 30 }; g.magId = Data.items.Keys.First(k => k.StartsWith("ammo" + g.d.cal)); A.p.equip["w1"] = g; Duel(w, a, b, 14); w.Run(1.5); a.n.Act("slot", "w1"); w.Run(1); Assert.AreEqual(rifle, a.M.room.Weapon(a.Me).id); int t = 0; a.seen.Clear(); b.seen.Clear();
            b.think = c => { t++; c.I.yaw = Math.PI; c.I.mx = t / 60 % 2 == 0 ? 1 : -1; }; a.think = c => { Aim(c, c.M.room.players[b.n.id]); c.I.aim = true; c.I.fire = t > 40 && t % 12 < 2 && !w.Real(b).dead; if (B.hp < 60) B.hp = 100; }; w.Run(5); a.think = b.think = c => { c.I.mx = 0; c.I.fire = false; }; w.Run(1);
            int shots = a.seen.Count(e => e.t == "shot" && e.who == a.n.id), hits = a.seen.Count(e => e.t == "hit" && e.byPlayer), hurt = b.seen.Count(e => e.t == "hit" && e.who == b.n.id); Console.WriteLine($"   выстрелов {shots}, попаданий {hits}, поправок {a.M.fixes}/{b.M.fixes}"); Assert.Greater(shots, 10); Assert.Greater(hits, shots * 0.7); Assert.AreEqual(hits, hurt); Assert.AreEqual(shots, b.seen.Count(e => e.t == "shot" && e.who == a.n.id));
        }
        [Test] public void N05_Свои_не_ранят_друг_друга_и_стартуют_вместе()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); var b = w.Join("Боря"); w.ToRaid(a, b); Quiet(w, a); w.Run(0.5); Assert.Less(U.Dist(w.Real(a), w.Real(b)), 5); Assert.IsTrue(a.M.room.players[b.n.id].mate); Duel(w, a, b, 6); w.Run(1); a.think = c => { Aim(c, c.M.room.players[b.n.id]); c.I.fire = c.seen.Count % 2 == 0; }; w.Run(3); Assert.AreEqual(100, w.Real(b).hp); Assert.Greater(w.Real(a).shots, 0); Assert.IsFalse(a.seen.Any(e => e.t == "hit"));
        }
        [Test] public void N06_Смерть_оставляет_тело_с_вещами()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); b.n.Do(new Cmd { t = "squad", i = 2 }); w.ToRaid(a, b); Quiet(w, a); Duel(w, a, b, 3); w.Run(1); var B = w.Real(b); string gun = B.p.equip["w1"].id; int things = B.p.pockets.items.Count; B.hp = 5; a.seen.Clear();
            a.think = c => { Aim(c, c.M.room.players[b.n.id]); c.I.fire = !B.dead && c.seen.Count % 2 == 0; }; w.Run(5, () => B.dead); a.think = c => { }; w.Run(1); Assert.IsTrue(b.Me.dead); Assert.AreEqual(0, a.said.Count(s => s.Contains("погиб")), "врагу о смерти не сообщают"); Assert.AreEqual("dead", b.Me.summary.result); Assert.AreEqual("Аня", b.Me.summary.by); Assert.IsTrue(a.M.room.players[b.n.id].dead); Assert.IsTrue(a.seen.Any(e => e.t == "kill" && e.name == "Боря")); Assert.AreEqual(1, w.Real(a).p.kills);
            var body = a.M.room.conts.Find(c => c.body == b.n.id); Assert.IsNotNull(body); Assert.IsTrue(body.grid.items.Any(o => o.id == gun)); Assert.IsNull(w.store.Load("u-боря").equip["w1"]);
            // Тело обыскивается как любое другое
            Res r = null; a.n.Ask(new Cmd { t = "interact", a = "cont", i = body.id }, q => r = q); w.Run(1); Assert.IsTrue(r.ok && r.open, r.msg); Assert.IsNotNull(a.Me.open); w.Run(12); body = a.M.room.conts.Find(c => c.body == b.n.id); Assert.IsTrue(body.searched); var it = body.grid.items.First(o => o.d.w * o.d.h == 1); string uid = it.uid; r = a.n.Do(new Cmd { t = "move", from = new Loc { c = "loot", uid = uid }, to = new Loc { c = "pack", x = -1, y = -1 } }); if (!r.ok) r = a.n.Do(new Cmd { t = "move", from = new Loc { c = "loot", uid = uid }, to = new Loc { c = "pockets", x = -1, y = -1 } }); Assert.IsTrue(r.ok, r.msg); w.Run(1); Assert.AreEqual(Bag(w.Real(a).p), Bag(a.Me.p)); Assert.AreEqual(0, a.said.Count(s => s.Contains("нет")));
            b.n.Ask(new Cmd { t = "leave" }, null); w.Bar(b); w.Run(0.5); Assert.IsFalse(b.Me.dead); Assert.AreEqual(1, b.Me.p.deaths); Assert.IsTrue(b.Me.p.stash.items.Count > 0); Assert.IsTrue(a.M.room.players[b.n.id].dead, "тело осталось лежать"); Assert.IsNotNull(a.M.room.players[b.n.id].p.equip["w1"], "одежда тела не меняется"); Assert.AreEqual(0, b.n.queue.raids.Count, "вернуться в тот же рейд нельзя");
        }
        [Test] public void N07_Двое_берут_одну_вещь()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); var b = w.Join("Боря"); w.ToRaid(a, b); Quiet(w, a); var room = (RaidRoom)w.Hall(a); var box = room.conts.Where(c => c.type != "art" && c.type != "ground" && c.grid.items.Count >= 2 && c.grid.items.All(o => o.d.w * o.d.h <= 2)).First(c => room.space.NearestFree(c.x, c.y, 2) >= 0); var A = w.Real(a); var B = w.Real(b); SimTests.Place(room, A, box.x + 0.9, box.y); SimTests.Place(room, B, box.x - 0.9, box.y); w.Run(1.5);
            Res ra = null, rb = null; a.n.Ask(new Cmd { t = "interact", a = "cont", i = box.id }, q => ra = q); b.n.Ask(new Cmd { t = "interact", a = "cont", i = box.id }, q => rb = q); w.Run(1); Assert.IsTrue(ra.ok && rb.ok, ra.msg + rb.msg); w.Run(6); Assert.IsTrue(a.Me.open.searched && b.Me.open.searched); int total = box.grid.items.Count; string uid = a.Me.open.grid.items[0].uid; Assert.IsNotNull(b.Me.open.grid.Find(uid)); int pa = Count(A), pb = Count(B);
            // Оба кладут к себе одну и ту же вещь в один и тот же миг: у каждого она на мгновение появляется, достаётся одному
            foreach (var c in new[] { a, b }) { var r = c.n.Do(new Cmd { t = "move", from = new Loc { c = "loot", uid = uid }, to = new Loc { c = "pack", x = -1, y = -1 } }); Assert.IsTrue(r.ok, r.msg); } w.Run(1.5);
            Assert.AreEqual(1, a.said.Concat(b.said).Count(s => s == "Предмета уже нет")); Assert.AreEqual(Bag(A.p), Bag(a.Me.p)); Assert.AreEqual(Bag(B.p), Bag(b.Me.p)); Assert.AreEqual(total - 1, box.grid.items.Count); foreach (var c in new[] { a, b }) Assert.AreEqual(string.Join(",", box.grid.items.Select(o => o.uid)), string.Join(",", c.Me.open.grid.items.Select(o => o.uid)));
            // Брошенное на землю видит второй
            var thing = a.Me.p.equip["pack"].grid.items.Concat(a.Me.p.pockets.items).First(); var from = new Loc { c = a.Me.p.pockets.Find(thing.uid) != null ? "pockets" : "pack", uid = thing.uid }; Assert.IsTrue(a.n.Do(new Cmd { t = "drop", from = from }).ok); Assert.AreEqual(1, a.M.room.conts.Count(c => c.type == "ground")); w.Run(1); Assert.AreEqual(1, a.M.room.conts.Count(c => c.type == "ground")); var pile = b.M.room.conts.First(c => c.type == "ground"); Assert.IsTrue(pile.grid.items.Any(o => o.uid == thing.uid));
            Assert.IsTrue(b.n.Do(new Cmd { t = "close" }).ok); w.Run(1); Assert.IsNull(b.Me.open); Assert.IsNull(B.open); rb = null; b.n.Ask(new Cmd { t = "interact", a = "cont", i = 999999 }, q => rb = q); w.Run(1); Assert.IsFalse(rb.ok);
        }
        static int Count(Player p) => p.p.pockets.items.Count + (p.p.equip["pack"]?.grid.items.Count ?? 0);
        [Test] public void N08_Очередь_и_набор_в_рейд()
        {
            var w = new World(5, Village); var c = Enumerable.Range(1, 7).Select(i => w.Join("Игрок" + i)).ToArray(); w.Bar(c); for (int i = 0; i < 5; i++) c[i].n.Do(new Cmd { t = "queue" }); w.Run(1); Assert.AreEqual(5, c[6].n.queue.list.Count); Assert.IsFalse(c[6].n.queue.me); Assert.IsTrue(c[0].n.queue.me); double left = c[6].n.queue.until - w.clock; Assert.Greater(left, 55); Assert.Less(left, 60.5);
            // Можно передумать
            c[4].n.Do(new Cmd { t = "unqueue" }); w.Run(0.5); Assert.AreEqual(4, c[6].n.queue.list.Count); for (int i = 4; i < 7; i++) { c[i].n.Do(new Cmd { t = "queue" }); w.Run(0.2); } w.Run(0.5); Assert.IsTrue(c[6].n.queue.all); Assert.Less(c[6].n.queue.until - w.clock, 5);
            w.Wait(() => c.Count(q => q.Raid && q.M.run) == 6); var rest = c.Single(q => !q.Raid); Assert.AreSame(c[6], rest); w.Run(1); Assert.AreEqual(1, rest.n.queue.bar); Assert.IsTrue(rest.n.queue.me, "остался в очереди на следующий рейд"); Assert.AreEqual(0, rest.n.queue.raids.Count, "в рейде шестеро, мест нет");
            // Он один в баре и в очереди: следующий рейд собирается для него сразу
            w.Wait(() => rest.Raid && rest.M.run); Assert.AreEqual(2, w.lobby.Raids); Assert.AreEqual(1, rest.M.room.players.Count); foreach (var q in c.Take(6)) Assert.AreEqual(6, q.M.room.players.Count);
            // Освободилось место: в идущий рейд можно войти первые три минуты
            var late = w.Join("Опоздавший"); w.Bar(late); w.Run(0.5); Assert.AreEqual(1, late.n.queue.raids.Count); c[0].n.Ask(new Cmd { t = "leave" }, null); w.Bar(c[0]); w.Run(0.5); Assert.AreEqual(2, late.n.queue.raids.Count); Assert.AreEqual(1, c[0].n.queue.raids.Count, "в брошенный рейд вернуться нельзя");
            var full = late.n.queue.raids.First(r => r.crew.Count == 5); Res res = null; late.n.Ask(new Cmd { t = "join", tier = full.id }, r => res = r); w.Wait(() => late.Raid && late.M.run); w.Run(0.5); Assert.AreEqual(7, late.M.room.players.Count, "шестеро живых и один погибший"); Assert.AreEqual(1, late.M.room.players.Values.Count(p => p.dead)); res = null; c[0].n.Ask(new Cmd { t = "join", tier = full.id }, r => res = r); w.Run(1); Assert.IsFalse(res.ok);
        }
        [Test] public void N09_Обрыв_связи_и_возвращение()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); var b = w.Join("Боря"); w.ToRaid(a, b); Quiet(w, a); w.Run(1); a.think = c => { c.I.my = 1; c.I.sprint = true; }; w.Run(2); var A = w.Real(a); double x = A.x, y = A.y; a.think = c => { }; a.line.dead = true; w.Run(0.1); Assert.IsTrue(a.n.Lost); w.Run(0.1); Assert.IsFalse(b.M.room.players[a.n.id].online); Assert.IsTrue(b.said.Any(s => s.Contains("связь потеряна")));
            w.Wait(() => a.Raid && !a.n.Lost && a.M.run); w.Run(0.5); Assert.AreSame(A, w.Real(a)); Assert.Less(U.Dist(A.x, A.y, x, y), 3); Assert.Less(U.Dist(A, a.Me), 0.05); Assert.IsTrue(b.M.room.players[a.n.id].online); Assert.IsTrue(b.said.Any(s => s.Contains("снова на связи")));
            // Чужой не займёт ник, а с того же компьютера можно войти заново
            var z = w.Join("чужой", "другой", "аня"); w.Wait(() => z.n.phase == NetClient.Phase.Off); StringAssert.Contains("уже в игре", z.n.why); w.all.Remove(z); var a2 = w.Join("аня2", "Аня", "аня"); w.Wait(() => a2.Raid && a2.M.run); Assert.AreSame(A, w.Real(a2)); w.all.Remove(a);
            // Все отключились: рейд ждёт, через полчаса тело погибает
            var room = w.Hall(b); a2.line.dead = b.line.dead = true; w.all.Remove(a2); w.all.Remove(b); w.Run(0.2); foreach (var l in new[] { a2, b }) l.line.Deliver(w.lobby); double t = room.t; for (int i = 0; i < 600; i++) w.lobby.Step(TICK); Assert.AreEqual(t, room.t, 0.05); Assert.AreEqual(1, w.lobby.Raids); for (int i = 0; i < 1900; i++) w.lobby.Step(1); Assert.AreEqual(0, w.lobby.Raids); Assert.IsNull(w.store.Load("u-аня").equip["w1"]); Assert.AreEqual(1, w.store.Load("u-аня").deaths);
            var a3 = w.Join("Аня"); w.Bar(a3); w.Run(0.5); Assert.IsTrue(a3.said.Any(s => s.Contains("погибли")), string.Join("|", a3.said));
        }
        [Test] public void N10_Мусор_в_сообщениях_не_роняет_сервер()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); w.ToRaid(a); var rnd = new Random(9); var kinds = (Msg[])Enum.GetValues(typeof(Msg)); int dropped = 0; var good = new Wr(); good.U32(1); Codec.Write(good, new Cmd { t = "move", from = new Loc { c = "pack", uid = "x" }, to = new Loc { c = "equip", slot = "w1" } }); var ok = good.Done();
            for (int i = 0; i < 6000; i++)
            {
                byte[] b; if (i % 3 == 0) { b = (byte[])ok.Clone(); for (int k = 0; k < 3; k++) b[rnd.Next(b.Length)] = (byte)rnd.Next(256); } else { b = new byte[rnd.Next(80)]; rnd.NextBytes(b); } var l = new Line(w, 0, 0, 0, i); if (i % 2 == 0) { var h = new Wr(); h.U16(Net.VERSION).U32(Data.Hash).Str("Мусор").Str("m"); w.lobby.Message(l, Msg.Hello, h.Done()); w.lobby.Message(l, Msg.Do, b); w.lobby.Fast(l, b); }
                w.lobby.Message(l, kinds[rnd.Next(kinds.Length)], b); w.lobby.Fast(l, b); if (i % 50 == 0) w.lobby.Step(TICK); w.lobby.Leave(l); dropped++;
            }
            foreach (var t in new[] { "move", "split", "unload", "drop", "use", "fold", "mod", "unmod", "set.save", "set.name", "set.drop", "set.wear", "bind", "trade", "sort", "craft", "quest.take", "quest.done", "quest.drop", "interact", "join", "нет" }) foreach (string at in new[] { "a", "б" }) { Res r = null; a.n.Ask(new Cmd { t = t, a = at, id = at, key = at, trader = at, dest = at, i = -7, tier = -3 }, q => r = q); w.Run(0.4); Assert.IsNotNull(r, t); Assert.IsTrue(!r.ok || t == "bind" || t == "sort" || t == "quest.drop", t); } Assert.IsTrue(a.Play);
        }
        [Test] public void N11_Выход_через_окно()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); w.ToRaid(a); Quiet(w, a); var room = (RaidRoom)w.Hall(a); var e = room.exits.First(q => q.rule == "nopack"); SimTests.Place(room, w.Real(a), e.x, e.y); w.Run(1); Assert.AreEqual("nopack", a.Me.exit?.block); Assert.IsTrue(a.n.Do(new Cmd { t = "drop", from = new Loc { c = "equip", slot = "pack" } }).ok); w.Run(1); Assert.IsNull(a.Me.exit.block); Assert.IsFalse(a.Me.exit.on);
            a.think = c => { }; Res r = null; w.Hall(a).npcs.Clear(); a.n.Ask(new Cmd { t = "interact", a = "exit" }, q => r = q); w.Run(1); Assert.IsTrue(r.ok, r.msg); Assert.IsTrue(a.Me.exit.on); Assert.Greater(a.Me.exit.t, 0.5); w.Run(7, () => a.Me.gone); Assert.AreEqual("out", a.Me.summary.result); Assert.AreEqual(1, w.store.Load("u-аня").outs); a.n.Ask(new Cmd { t = "leave" }, null); w.Bar(a); Assert.AreEqual(1, a.Me.p.outs); w.Run(1); Assert.AreEqual(0, w.lobby.Raids);
        }
        [Test] public void N12_Сервер_перезапустили_посреди_рейда()
        {
            var w = new World(5, Village); var a = w.Join("Аня"); w.ToRaid(a); string before = Bag(w.store.Load("u-аня"), false); w.lobby.Shutdown(); w.lobby = new Lobby(w.store) { raidMap = Village, log = s => w.log.Add(s) }; w.Wait(() => a.Play && a.M.room.kind == "bar" && !a.n.Lost); w.Run(0.5); Assert.AreEqual(before, Bag(a.Me.p, false));
        }
        [Test] public void N13_Игроки_в_рейде_не_проходят_друг_сквозь_друга()
        {
            // Идёт прямо на стоящего, потом оба навстречу, потом трое кружат вплотную. Клиент и сервер должны получать одно и то же
            var w = new World(5, Village) { lag = 0.1, jitter = 0.03, loss = 0.04 }; var a = w.Join("Аня"); var b = w.Join("Боря"); w.ToRaid(a, b); Quiet(w, a); Duel(w, a, b, 4); w.Run(1); var A = w.Real(a); var B = w.Real(b); double x = B.x, y = B.y, near = 9, shown = 9;
            void Close() { near = Math.Min(near, U.Dist(A, B)); var q = a.M.room.players[b.n.id]; shown = Math.Min(shown, U.Dist(a.Me, q)); } void Go(Cl c, Ent to, bool run) { c.I.yaw = Math.Atan2(to.y - c.Me.y, to.x - c.Me.x); c.I.my = 1; c.I.sprint = run; }
            a.jerk = 0; int fix = a.M.fixes; a.think = c => { Go(c, c.M.room.players[b.n.id], true); Close(); }; w.Run(3); Console.WriteLine($"   бежит на стоящего: ближе всего {near:0.00} м, на экране {shown:0.00} м, поправок {a.M.fixes - fix}, рывок {a.jerk:0.00} м, {a.M.lastFix}"); Assert.Greater(near, Room.SIDE - 0.05); Assert.Greater(shown, Room.SIDE - 0.05); Assert.Less(U.Dist(B.x, B.y, x, y), 0.02, "стоящего не сдвинуть"); Assert.LessOrEqual(a.M.fixes - fix, 12); Assert.Less(a.jerk, 0.25); Assert.Less(U.Dist(A, a.Me), 0.06);
            foreach (var (lag, jitter, run, far) in new[] { (0.1, 0.03, false, 0.4), (0.1, 0.03, true, 0.35), (0.005, 0.002, false, 0.45), (0.005, 0.002, true, 0.4) })
            {
                foreach (var c in new[] { a, b }) { c.line.lag = lag; c.line.jitter = jitter; c.line.loss = lag > 0.05 ? 0.04 : 0; } a.think = b.think = c => { c.I.my = 0; c.I.sprint = false; }; w.Run(2.5); Duel(w, a, b, run ? 8 : 4); w.Run(1.2); near = shown = 9; a.jerk = b.jerk = 0; fix = a.M.fixes + b.M.fixes; double side = B.x - A.x; bool swap = false;
                a.think = c => { Go(c, c.M.room.players[b.n.id], run); Close(); swap |= (B.x - A.x) * side < 0 && Math.Abs(B.y - A.y) < 0.3; }; b.think = c => Go(c, c.M.room.players[a.n.id], run); w.Run(2.5); Console.WriteLine($"   навстречу {(run ? "бегом" : "шагом")}, задержка {lag * 1000:0} мс: ближе всего {near:0.00} м, на экране {shown:0.00} м, поправок {a.M.fixes + b.M.fixes - fix}, рывок {Math.Max(a.jerk, b.jerk):0.00} м");
                Assert.IsFalse(swap, "поменялись местами"); Assert.Greater(near, far); Assert.Greater(shown, 0.55); Assert.LessOrEqual(a.M.fixes + b.M.fixes - fix, 30); Assert.Less(Math.Max(a.jerk, b.jerk), 0.3);
            }
            a.think = b.think = c => { c.I.my = 0; c.I.sprint = false; }; w.Run(1.5); fix = a.M.fixes; w.Run(1); Assert.AreEqual(fix, a.M.fixes, "стоя рядом, поправок нет"); Assert.Less(U.Dist(A, a.Me), 0.04); Assert.Less(U.Dist(B, b.Me), 0.04);
        }
        [Test] public void N14_В_баре_игроки_проходят_друг_сквозь_друга()
        {
            var w = new World(); var a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); w.Run(1); var A = w.Real(a); var B = w.Real(b); var room = w.Hall(a); SimTests.Place(room, B, A.x, A.y); w.Run(1); Assert.Less(U.Dist(A, B), 0.01, "стоят в одном месте"); double x = B.x, y = B.y; b.think = c => { c.I.my = 1; c.I.yaw = 1; }; w.Run(1); Assert.Greater(U.Dist(B.x, B.y, x, y), 1); Assert.Less(U.Dist(B, b.Me), 0.02 + Room.WALK * 0.2); Assert.AreEqual(0, b.M.fixes > 1 ? b.M.fixes : 0, b.M.lastFix);
        }
        [Test] public void N16_Обвесы_и_гардероб_через_сервер()
        {
            var w = new World(5, Village) { lag = 0.1 }; var a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); var A = w.Real(a); A.p.equip["w1"] = new Item("m4_3") { mag = 30, magId = "ammo556_1" }; foreach (var id in new[] { "supp_assault_3", "xmag_assault_3", "optic_2", "holo_2" }) Inv.Give(A.p.stash, id); Inv.Give(A.p.pockets, "ammo556_1", 60); w.Run(1.5);
            Res Put(string id) => a.n.Do(new Cmd { t = "mod", from = new Loc { c = "stash", uid = a.Me.p.stash.items.Find(o => o.id == id).uid }, to = new Loc { c = "equip", slot = "w1" } });
            // Ставится сразу, не дожидаясь ответа, и сервер получает то же самое. Замена прицела возвращает прежний под тем же номером
            foreach (var id in new[] { "supp_assault_3", "xmag_assault_3", "optic_2", "holo_2" }) { Assert.IsTrue(Put(id).ok, id); Assert.IsNotNull(a.Me.p.equip["w1"].mods); w.Run(0.05); } Assert.AreEqual(45, a.Me.p.equip["w1"].gun.mag); w.Run(1.5); A = w.Real(a); Assert.AreEqual(Bag(A.p), Bag(a.Me.p)); Assert.AreEqual("holo_2", A.p.equip["w1"].mods[3]); Assert.AreEqual(0, a.said.Count, string.Join("|", a.said));
            Assert.AreEqual("supp_assault_3", b.M.room.players[a.n.id].p.equip["w1"].mods?[0], "обвесы видны другим"); Assert.IsFalse(a.n.Do(new Cmd { t = "unmod", from = new Loc { c = "equip", slot = "w1" }, slot = "grip" }).ok);
            Res r = null; a.n.Ask(new Cmd { t = "set.save", i = -1, id = "Лес" }, q => r = q); w.Run(1); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual("Лес", a.Me.p.sets.Single().name); Assert.AreEqual("xmag_assault_3", a.Me.p.sets[0].equip["w1"].mods[2]); Assert.AreEqual(0, b.Me.p.sets.Count);
            // В рейде: магазин на 45, выстрел глушится у всех, картина клиента не расходится с сервером
            w.ToRaid(a, b); Quiet(w, a); w.Run(1); Assert.AreEqual(1, a.Me.p.sets.Count); a.n.Act("slot", "w1"); a.n.Act("reload"); w.Run(4); Assert.AreEqual(45, a.Me.p.equip["w1"].mag); int fix = a.M.fixes; b.seen.Clear(); a.think = c => { c.I.fire = true; c.I.aim = w.clock % 2 > 1; c.I.my = 1; }; w.Run(4); a.think = c => { c.I.fire = c.I.aim = false; c.I.my = 0; }; w.Run(1); Assert.IsTrue(b.seen.Any(e => e.t == "shot" && e.who == a.n.id && e.silent)); Assert.LessOrEqual(a.M.fixes - fix, 3, a.M.lastFix); Assert.AreEqual(w.Real(a).p.equip["w1"].mag, a.Me.p.equip["w1"].mag);
            // Погиб, вернулся в бар и собрал тот же комплект
            w.Hall(a).Damage(w.Real(a), 999, new Hurt { kind = "burn" }); w.Run(1); a.n.Ask(new Cmd { t = "leave" }, null); w.Bar(a); w.Run(1); Assert.IsNull(a.Me.p.equip["w1"]); A = w.Real(a); A.p.money = 500000; Inv.Give(A.p.stash, "m4_3"); w.Run(1); a.said.Clear(); r = null; a.n.Ask(new Cmd { t = "set.wear", i = 0 }, q => r = q); w.Run(1); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual("m4_3", a.Me.p.equip["w1"].id); Assert.AreEqual("holo_2", a.Me.p.equip["w1"].mods[3]); StringAssert.Contains("Не хватает", r.msg); Assert.AreEqual(Bag(w.Real(a).p), Bag(a.Me.p)); Assert.AreEqual(w.Real(a).p.money, a.Me.p.money, 1e-6);
        }
        [Test] public void N17_Выбор_патронов_через_сервер()
        {
            var w = new World(5, Village) { lag = 0.1 }; var a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); var A = w.Real(a); A.p.equip["w1"] = new Item("ak74_3") { mag = 30, magId = "ammo545_1" }; foreach (var g in A.p.Bags()) g.items.Clear(); Inv.Give(A.p.Bags(), "ammo545_3", 40); Inv.Give(A.p.Bags(), "ammo545_1", 30); w.Run(1.5); w.ToRaid(a, b); Quiet(w, a); w.Run(1); a.n.Act("slot", "w1"); w.Run(1);
            (int, string) Mag(Player p) => (p.p.equip["w1"].mag, p.p.equip["w1"].magId); int fix = a.M.fixes; a.n.Act("ammo", null, 3); w.Run(0.1); Assert.AreEqual("ammo545_3", a.Me.reload?.ammo, "клиент не ждёт ответа"); w.Run(4); A = w.Real(a); Assert.AreEqual((30, "ammo545_3"), Mag(A)); Assert.AreEqual(Mag(A), Mag(a.Me)); Assert.AreEqual(Bag(A.p), Bag(a.Me.p)); Assert.AreEqual(60, Inv.Count(a.Me.p.Bags(), o => o.id == "ammo545_1"));
            // Расстрелял магазин: автоматическая перезарядка берёт выбранный тип, потом то, что осталось. Клиент и сервер согласны
            var kinds = new HashSet<string>(); a.think = c => { c.I.fire = true; c.I.pitch = 1; if (c.Me.reload != null) kinds.Add(c.Me.reload.ammo); }; w.Run(14); a.think = c => c.I.fire = false; w.Run(4); CollectionAssert.AreEquivalent(new[] { "ammo545_3", "ammo545_1" }, kinds); Assert.AreEqual(Mag(w.Real(a)), Mag(a.Me)); Assert.AreEqual(Bag(w.Real(a).p), Bag(a.Me.p)); Assert.LessOrEqual(a.M.fixes - fix, 3, a.M.lastFix);
            // Сумки забиты: прежние патроны падают рядом, об этом узнаёт только их хозяин, а кучу видят оба
            A = w.Real(a); foreach (var g in A.p.Bags()) g.items.Clear(); A.p.equip["w1"].mag = 30; A.p.equip["w1"].magId = "ammo545_1"; Inv.Give(A.p.Bags(), "ammo545_5", 35); while (Inv.Give(A.p.Bags(), "nails") == 0) { } w.Run(1.5); a.seen.Clear(); b.seen.Clear(); a.n.Act("ammo", null, 5); w.Run(5); Assert.AreEqual((30, "ammo545_5"), Mag(a.Me)); Assert.AreEqual(30, a.seen.Single(e => e.t == "spill").n); Assert.IsFalse(b.seen.Any(e => e.t == "spill"));
            foreach (var c in new[] { a, b }) Assert.AreEqual(30, c.R.conts.Where(o => o.type == "ground").Sum(o => o.grid.items.Where(q => q.id == "ammo545_1").Sum(q => q.n)), c.name); Assert.AreEqual(Bag(w.Real(a).p), Bag(a.Me.p));
        }
        [Test] public void N15_Меню_разработчика_на_сервере()
        {
            // Без ключа сервер отказывает и ничего не меняет
            var w = new World(5, Village); var a = w.Join("Аня"); w.Bar(a); w.Run(0.5); Assert.IsFalse(a.n.dev); double money = w.Real(a).p.money; Res r = null; foreach (var c in new[] { "money", "cheat", "seed", "give" }) { r = null; a.n.Ask(new Cmd { t = "dev", a = c, i = 77, id = "ak74_5" }, q => r = q); w.Run(0.5); Assert.IsFalse(r.ok, c); } Assert.AreEqual(money, w.Real(a).p.money); Assert.AreEqual(0, (int)w.Real(a).cheat);
            // С ключом работает, видят оба
            w = new World(5, Village); w.lobby.dev = true; a = w.Join("Аня"); var b = w.Join("Боря"); w.Bar(a, b); Assert.IsTrue(a.n.dev); void Do(string c, int i = 0, string id = null) { r = null; a.n.Ask(new Cmd { t = "dev", a = c, i = i, id = id }, q => r = q); w.Run(0.5); Assert.IsNotNull(r, c); Assert.IsTrue(r.ok, c + ": " + r.msg); }
            Do("money", 5000); Assert.AreEqual(w.Real(a).p.money, a.Me.p.money); Do("give", 1, "sv98_5"); Assert.IsTrue(a.Me.p.stash.items.Any(o => o.id == "sv98_5")); Do("cheat", 15); Assert.AreEqual(15, (int)a.Me.cheat); Assert.AreEqual(0, (int)b.Me.cheat); Do("seed", 9); w.ToRaid(a, b); Assert.AreEqual(9, a.R.map.seed); Assert.AreEqual(9, b.R.map.seed); Assert.AreEqual(15, (int)w.Real(a).cheat); Assert.AreEqual(15, (int)a.Me.cheat, "и в рейде"); Assert.AreEqual(0, (int)b.Me.cheat);
            var room = (RaidRoom)w.Hall(a); Do("kill"); Assert.AreEqual(0, room.Living); Assert.AreEqual(0, a.R.Living); Assert.AreEqual(0, b.R.Living); Do("spawn", 4, "dog"); Assert.AreEqual(4, b.R.Living); Do("calm", 1); Assert.IsTrue(b.R.calm); Do("kill"); Do("exits"); Assert.IsTrue(b.R.exitsOpen);
            a.seen.Clear(); b.seen.Clear(); foreach (var k in Dev.WEATHER.Where(q => q != room.map.weather).ToList()) { Do("weather", 0, k); Assert.AreEqual(k, a.R.map.weather); Assert.AreEqual(k, b.R.map.weather); Assert.AreEqual(1, a.seen.Count(e => e.t == "weather" && e.kind == k)); Assert.AreEqual(1, b.seen.Count(e => e.t == "weather" && e.kind == k)); }
            double t0 = room.t; Do("skip", 120); Assert.AreEqual(room.t, a.M.now, 0.3); Assert.AreEqual(room.t, b.M.now, 0.3); Assert.Greater(room.t, t0 + 119);
            // Перенос и стрельба без расхода: клиент и сервер согласны, поправка одна на перенос
            Do("goto", 0, "exit"); w.Run(1); Assert.Less(U.Dist(a.Me, w.Real(a)), 0.05); Assert.Less(U.Dist(a.Me, room.exits[0]), 12); var seen = b.M.room.players[a.n.id]; Assert.Less(U.Dist(seen, w.Real(a)), 0.1); Do("goto", 0, "start"); w.Run(1);
            w.Real(a).p.equip["w1"].mag = 3; w.Run(1); int fix = a.M.fixes; a.think = c => { c.I.my = 1; c.I.fire = w.clock % 1 > 0.5; c.I.sprint = !c.I.fire; }; w.Run(6); Assert.AreEqual(100, a.Me.stam, 0.01); Assert.AreEqual(w.Real(a).p.equip["w1"].mag, a.Me.p.equip["w1"].mag); Assert.LessOrEqual(a.M.fixes - fix, 4, a.M.lastFix); a.think = c => { c.I.my = 0; c.I.fire = c.I.sprint = false; }; room.Damage(w.Real(a), 500, new Hurt { kind = "anom" }); w.Run(0.5); Assert.IsFalse(a.Me.dead);
            // Кто вернулся после обрыва, видит ту же погоду и те же послабления
            string sky = room.map.weather; a.line.dead = true; w.Run(1); w.Wait(() => a.Raid && !a.n.Lost && a.M.now > 0 && a.line.Open); w.Run(1); Assert.AreEqual(sky, a.R.map.weather); Assert.AreEqual(15, (int)a.Me.cheat); Assert.IsTrue(a.R.exitsOpen);
        }
        static string Trader(string id) => Data.traders.First(t => t.Value.stock.Any(s => s.id == id)).Key;
        static string Bag(Profile p, bool uid = true) { string G(Grid g) => string.Join(",", g.items.Select(I)); string I(Item o) => o == null ? "-" : $"{o.id}*{o.n}@{o.x}.{o.y}.{o.r}{(uid ? o.uid : "")}{(o.mods != null ? "(" + string.Join("+", o.mods) + ")" : "")}{(o.grid != null ? "[" + G(o.grid) + "]" : "")}"; return G(p.stash) + "|" + G(p.pockets) + "|" + string.Join(",", Profile.SLOTS.Select(s => I(p.equip[s]))); }
    }
}
