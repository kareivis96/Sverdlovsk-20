// Проверка живого сервера: несколько безголовых клиентов подключаются по настоящей сети, собираются в рейд, бегают, стреляют и обыскивают ящики.
// Запуск: dotnet run --project Server/Check -- 127.0.0.1:7979 --bots 6 --time 60
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using S20.Sim;
using S20.Sim.Net;

static class Check
{
    sealed class Bot
    {
        public NetClient n; public Random rnd; public List<string> said = new List<string>(); public int shots, hits, hurt, kills, raids, deaths, opened, taken, lost, frames; public double jerk, way, maxPing, stall; double lx, ly; bool had, was; public string err; List<Pt> path; int at; double think, turn, act, ask; Pt goal; public double fixes, drift; Mirror cur; bool asked; double leaveAt = -1;
        public bool Play => n.phase == NetClient.Phase.Play;
        void Count() { if (cur != null) { fixes += cur.fixes; drift = Math.Max(drift, cur.drift); } }
        public void Frame(double clock, double dt, bool queue)
        {
            n.Update(clock); if (n.phase == NetClient.Phase.Off) { err ??= n.why ?? "отключён"; return; } if (n.phase == NetClient.Phase.Show) { n.Shown(); had = false; } if (n.Lost && !was) lost++; was = n.Lost; if (!Play) return; if (n.world != cur) { Count(); cur = n.world; path = null; goal = null; asked = false; leaveAt = -1; if (cur.room is RaidRoom) raids++; }
            frames++; maxPing = Math.Max(maxPing, n.Ping); Drive(clock, queue); n.Tick(clock); if (cur.Stalled) stall += dt; var me = cur.me; foreach (var e in cur.room.events) if (e.t == "shot" && e.who == me.id) shots++; else if (e.t == "hit" && e.byPlayer) hits++; else if (e.t == "hit" && e.who == me.id) hurt++; else if (e.t == "kill") kills++; else if (e.t == "playerdeath" && e.who == me.id) deaths++; cur.room.events.Clear();
            double x = me.x + me.ox, y = me.y + me.oy; if (had) { double d = U.Dist(x, y, lx, ly); jerk = Math.Max(jerk, d); way += d; } lx = x; ly = y; had = true;
        }
        void Drive(double clock, bool queue)
        {
            var room = cur.room; var me = cur.me; var i = me.input; i.mx = i.my = 0; i.sprint = i.fire = i.aim = i.jump = false; if (room.kind == "bar") { if (queue && !n.queue.me && clock > ask) { ask = clock + 2; n.Do(new Cmd { t = "queue" }); } i.yaw += 0.02; i.my = Math.Sin(clock + me.num) > 0 ? 1 : 0; return; }
            if (me.dead || me.gone) { if (leaveAt < 0) leaveAt = clock + 2; if (clock > leaveAt && !asked) { asked = true; n.Ask(new Cmd { t = "leave" }, null); } return; } if (!cur.run) return;
            // Враг в прямой видимости: повернуться и стрелять
            Ent foe = null; double best = 60; foreach (var e in room.npcs) if (!e.dead && U.Dist(e, me) < best && room.space.Clear(me.x, me.y, me.Eye.z, e.x, e.y, e.Chest)) { best = U.Dist(e, me); foe = e; } foreach (var q in room.players.Values) if (q != me && !q.dead && !q.gone && !q.mate && U.Dist(q, me) < best && room.space.Clear(me.x, me.y, me.Eye.z, q.x, q.y, q.Chest)) { best = U.Dist(q, me); foe = q; }
            if (foe != null) { double want = Math.Atan2(foe.y - me.y, foe.x - me.x); i.yaw = U.TurnTo(i.yaw, want, 0.12); var e = me.Eye; i.pitch = Math.Atan2(foe.Chest - e.z, U.Dist(e.x, e.y, foe.x, foe.y)); i.aim = best > 8; i.fire = Math.Abs(U.AngDiff(i.yaw, want)) < 0.05 && frames % 14 < 7; i.mx = Math.Sin(clock * 1.3 + me.num) > 0 ? 1 : -1; if (clock > act) { act = clock + 3 + rnd.NextDouble() * 4; n.Act(rnd.Next(3) == 0 ? "roll" : rnd.Next(2) == 0 ? "reload" : "quick", null, 0); } return; }
            if (me.open != null) { var it = me.open.grid.items.Find(o => !o.hid); if (it != null && clock > think) { think = clock + 0.3; var r = n.Do(new Cmd { t = "move", from = new Loc { c = "loot", uid = it.uid }, to = new Loc { c = "bags", x = -1, y = -1 } }); if (r.ok) taken++; else n.Do(new Cmd { t = "close" }); } else if (me.open.searched && me.open.grid.items.Count == 0 || clock > think + 6) n.Do(new Cmd { t = "close" }); return; }
            var box = room.conts.Where(c => !c.opened && c.type != "art" && U.Dist(c, me) < 2.6).OrderBy(c => U.Dist(c, me)).FirstOrDefault(); if (box != null && clock > ask) { ask = clock + 2; opened++; think = clock + 0.5; n.Ask(new Cmd { t = "interact", a = "cont", i = box.id }, null); return; }
            // Иначе к ближайшему ящику или к случайной области
            if (goal == null || U.Dist(goal, me) < 1.8 || clock > turn) { turn = clock + 25; var c = room.conts.Where(q => !q.opened && U.Dist(q, me) > 3).OrderBy(q => U.Dist(q, me) + rnd.NextDouble() * 20).FirstOrDefault(); goal = c ?? (Pt)room.map.areas[rnd.Next(room.map.areas.Count)]; path = room.space.Path(me.x, me.y, goal.x, goal.y); at = 0; }
            var to = path != null && at < path.Count ? path[at] : goal; if (U.Dist(to, me) < 0.8 && path != null && at < path.Count) at++; double dir = Math.Atan2(to.y - me.y, to.x - me.x); i.yaw = U.TurnTo(i.yaw, dir, 0.1); i.pitch = 0; i.my = 1; i.sprint = Math.Sin(clock * 0.4 + me.num) > 0; i.jump = frames % 300 < 6; if (rnd.Next(600) == 0) n.Act("reload");
        }
        public void Finish() { Count(); cur = null; }
    }
    [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    static int Main(string[] a)
    {
        Console.OutputEncoding = new UTF8Encoding(false); string addr = "127.0.0.1"; int bots = 6; double time = 60; bool split = false; string name = "Бот"; bool churn = false; if (OperatingSystem.IsWindows()) timeBeginPeriod(1);
        for (int i = 0; i < a.Length; i++) if (a[i] == "--bots") bots = int.Parse(a[++i]); else if (a[i] == "--time") time = double.Parse(a[++i]); else if (a[i] == "--tcp") SockLink.tcpOnly = true; else if (a[i] == "--split") split = true; else if (a[i] == "--churn") churn = true; else if (a[i] == "--name") name = a[++i]; else addr = a[i];
        if (!Net.Address(addr, out var host, out int port)) { Console.WriteLine("Адрес не понят"); return 2; } Data.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data.json"))); var list = new List<Bot>(); var links = new Dictionary<Bot, SockLink>();
        for (int i = 0; i < bots; i++) { var b = new Bot { rnd = new Random(i + 1) }; b.n = new NetClient(name + " " + (i + 1), "check-" + name + i, () => { var l = new SockLink(host, port); lock (links) links[b] = l; return l; }) { say = (s, _) => b.said.Add(s) }; list.Add(b); }
        var clock = Stopwatch.StartNew(); double next = 0; int slow = 0; bool set = false; var rnd = new Random(5); double cut = 20;
        while (clock.Elapsed.TotalSeconds < time)
        {
            double now = clock.Elapsed.TotalSeconds; if (now < next) { Thread.Sleep(1); continue; } if (now - next > 0.25) { slow++; next = now; } next += Mirror.TICK; bool all = list.All(b => b.raids > 0 || b.Play); if (all && split && !set) { set = true; for (int i = 0; i < bots; i++) list[i].n.Do(new Cmd { t = "squad", i = i % 3 + 1 }); }
            if (churn && now > cut) { cut = now + 6; var b = list[rnd.Next(bots)]; lock (links) if (links.TryGetValue(b, out var l)) l.Close(); } foreach (var b in list) b.Frame(now, Mirror.TICK, all);
        }
        foreach (var b in list) { b.Finish(); if (b.n.phase != NetClient.Phase.Off) b.n.Quit(); }
        Thread.Sleep(300); int bad = 0; foreach (var b in list) { Console.WriteLine($"{b.n.nick}: рейдов {b.raids}, прошёл {b.way:0} м, выстрелов {b.shots}, попаданий {b.hits}, ранен {b.hurt}, убил {b.kills}, погиб {b.deaths}, ящиков {b.opened}, вещей {b.taken}; связь: ответ до {b.maxPing * 1000:0} мс, поправок {b.fixes}, наибольшая {b.drift:0.00} м, рывок {b.jerk:0.00} м, простой {b.stall:0.0} с, обрывов {b.lost}{(b.err != null ? "; ОШИБКА: " + b.err : "")}"); if (b.err != null || b.raids == 0) bad++; }
        var odd = list.SelectMany(b => b.said).Where(s => !s.Contains("в баре") && !s.Contains("погиб") && !s.Contains("вышел") && !s.Contains("связ") && !s.Contains("догнал")).GroupBy(s => s).ToList(); foreach (var g in odd) Console.WriteLine($"сообщение ×{g.Count()}: {g.Key}"); if (slow > 0) Console.WriteLine($"проверка сама отставала {slow} раз"); return bad;
    }
}
