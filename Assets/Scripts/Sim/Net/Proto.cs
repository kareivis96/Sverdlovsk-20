// Что именно ходит между клиентом и сервером: ввод, состояние игрока, фигуры, события, команды.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim.Net
{
    public static class Net
    {
        /// <summary>Меняется вместе с форматом сообщений или правилами: старый клиент к новому серверу не подключится.</summary>
        public const int VERSION = 4, PORT = 7979, SEATS = 6, NICK_MIN = 2, NICK_MAX = 16;
        /// <summary>Снимок мира уходит раз в столько тактов. Чужие фигуры показываются с отставанием LAG секунд, чтобы потерянный снимок не дёргал картинку.</summary>
        public const int SNAP_EVERY = 2; public const double LAG = 0.1, BACK_MAX = 0.4;
        /// <summary>Сколько частей в Part.</summary>
        public const int PARTS = 5;
        /// <summary>Больше этого в один пакет UDP не кладём: дальше его начнут резать на части.</summary>
        public const int DATAGRAM = 1200;

        /// <summary>Приводит ник к виду, в котором он хранится. null, если такой ник не годится.</summary>
        public static string Nick(string s)
        {
            if (s == null) return null; s = string.Join(" ", s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)); if (s.Length < NICK_MIN || s.Length > NICK_MAX) return null;
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-') || char.IsSurrogate(c)) return null; return s;
        }
        /// <summary>Адрес вида 192.168.0.5, 192.168.0.5:7979 или имя машины.</summary>
        public static bool Address(string s, out string host, out int port)
        {
            host = null; port = PORT; s = (s ?? "").Trim(); int k = s.LastIndexOf(':'); if (k >= 0) { if (!int.TryParse(s.Substring(k + 1), out port) || port < 1 || port > 65535) return false; s = s.Substring(0, k).Trim(); }
            if (s.Length == 0 || s.Any(c => char.IsWhiteSpace(c) || c == '/' || c == ':')) return false; host = s; return true;
        }
        /// <summary>Отпечаток карты: клиент и сервер собирают её сами из одного числа и должны получить одно и то же.</summary>
        public static ulong Print(MapData m)
        {
            ulong h = 14695981039346656037; void N(double v) { long q = (long)Math.Floor(v * 200 + 0.5); unchecked { for (int i = 0; i < 64; i += 16) h = (h ^ (ushort)(q >> i)) * 1099511628211; } } void S(string s) { if (s != null) foreach (char c in s) unchecked { h = (h ^ c) * 1099511628211; } }
            S(m.kind); S(m.infected); // погоды здесь нет: её меняют на ходу, и сервер присылает её отдельно N(m.size); N(m.start.x); N(m.start.y); foreach (var p in m.props) { S(p.t); N(p.x); N(p.y); N(p.s); } foreach (var w in m.walls) { N(w.x); N(w.y); N(w.len); N(w.y0); N(w.h); }
            foreach (var c in m.conts) { S(c.type); N(c.x); N(c.y); } foreach (var s in m.spawns) { S(s.type); N(s.x); N(s.y); } if (m.exits != null) foreach (var e in m.exits) { S(e.area); S(e.rule); N(e.x); N(e.y); } if (m.anoms != null) foreach (var a in m.anoms) { S(a.kind); N(a.x); N(a.y); }
            return h;
        }
        static readonly string[] SLOT = { "w1", "w2", "knife" };
        public static int Slot(string s) => Math.Max(0, Array.IndexOf(SLOT, s)); public static string Slot(int i) => SLOT[i % 3];
        internal static int Item(string id) => id != null && Data.items.TryGetValue(id, out var d) ? d.index : 0xffff;
        internal static string Item(int i) => i == 0xffff ? null : i < Data.itemList.Count ? Data.itemList[i].id : throw new WireException("нет такого предмета");
        internal static int B8(double v, double k) => (int)U.Clamp(Math.Floor(v * k + 0.5), -127, 127) & 255; internal static double S8(int b, double k) => (sbyte)b / k;
        internal static int A16(double a) { a = U.AngDiff(0, a); return (int)Math.Floor((a / U.TAU + 0.5) * 65536) & 0xffff; } internal static double Ang(int v) => (v / 65536.0 - 0.5) * U.TAU;
    }

    /// <summary>Виды сообщений. Первые три знает только слой связи.</summary>
    public enum Msg { Ping = 1, Pong, Fast, Hello = 10, Ready, Do, Bye, Welcome = 20, Refuse, Place, Full, Crew, Npcs, Conts, Events, Part, Result, Queue, Say, State }
    /// <summary>Части личного состояния, которые сервер присылает заново, когда они изменились.</summary>
    public enum Part { Bags, Stash, Stats, Self, Sets }

    /// <summary>Ввод игрока за один такт. Клиент двигает по нему себя сразу, сервер повторяет тот же шаг у себя.</summary>
    public struct Inp
    {
        public uint seq; public float yaw, pitch, view; public sbyte mx, my, lean; public byte keys, act; /// <summary>Через сколько двухсотых секунды после view этот шаг сделает сервер, по оценке клиента.</summary>
        public byte lead;
        public const int SIZE = 18, RELOAD = 2, CANCEL = 3, SLOT = 4, QUICK = 10, AMMO = 20;
        public static Inp From(PlayerInput i, uint seq, int act, double view, double lead)
        {
            sbyte C(double v) => (sbyte)Math.Round(U.Clamp(v, -1, 1) * 100);
            return new Inp { seq = seq, yaw = (float)i.yaw, pitch = (float)U.Clamp(i.pitch, -1.5, 1.5), view = (float)view, lead = (byte)U.Clamp(Math.Round(lead * 200), 0, 70), mx = C(i.mx), my = C(i.my), lean = C(i.lean), act = (byte)act, keys = (byte)((i.sprint ? 1 : 0) | (i.fire ? 2 : 0) | (i.aim ? 4 : 0) | (i.jump ? 8 : 0) | (i.crouch ? 16 : 0)) };
        }
        public void To(PlayerInput i) { i.yaw = yaw; i.pitch = U.Clamp(pitch, -1.5, 1.5); i.mx = U.Clamp(mx / 100.0, -1, 1); i.my = U.Clamp(my / 100.0, -1, 1); i.lean = U.Clamp(lean / 100.0, -1, 1); i.sprint = (keys & 1) != 0; i.fire = (keys & 2) != 0; i.aim = (keys & 4) != 0; i.jump = (keys & 8) != 0; i.crouch = (keys & 16) != 0; }
        public void Write(Wr w) => w.F32(yaw).F32(pitch).F32(view).U8(mx & 255).U8(my & 255).U8(lean & 255).U8(keys).U8(act).U8(lead);
        public static Inp Read(Rd r, uint seq) => new Inp { seq = seq, yaw = (float)r.F32(), pitch = (float)r.F32(), view = (float)r.F32(), mx = (sbyte)r.U8(), my = (sbyte)r.U8(), lean = (sbyte)r.U8(), keys = (byte)r.U8(), act = (byte)r.U8(), lead = (byte)r.U8() };
        /// <summary>Один шаг игрока. Вызывается одинаково на сервере и у клиента, иначе их картины разойдутся.</summary>
        internal static void Step(Room room, Player pl, in Inp i, double dt)
        {
            i.To(pl.input); pl.view = i.view; pl.lead = Math.Min(70, (int)i.lead) / 200.0; if (i.act == RELOAD) Rules.Act(room, pl, "reload", null, 0); else if (i.act == CANCEL) Rules.Act(room, pl, "cancel", null, 0);
            else if (i.act >= SLOT && i.act < SLOT + 3) Rules.Act(room, pl, "slot", Net.Slot(i.act - SLOT), 0); else if (i.act >= QUICK && i.act < QUICK + Profile.QUICK_MAX) Rules.Act(room, pl, "quick", null, i.act - QUICK); else if (i.act > AMMO && i.act <= AMMO + 5) Rules.Act(room, pl, "ammo", null, i.act - AMMO); room.StepPlayer(pl, dt);
        }
        public static int Code(string a, string slot, int i) => a == "reload" ? RELOAD : a == "cancel" ? CANCEL : a == "slot" ? SLOT + Net.Slot(slot) : a == "quick" ? QUICK + i : a == "ammo" ? AMMO + i : 0;
    }

    /// <summary>Всё состояние игрока, которое клиент считает сам, не дожидаясь ответа. Сервер возвращает своё, и при расхождении клиент начинает с него.</summary>
    public sealed class Pred
    {
        const int N = 21;
        /// <summary>Допуски: меньшее расхождение даёт округление при пересылке.</summary>
        static readonly double[] TOL = { .004, .004, .004, .03, .03, .03, .01, .01, .005, .012, .005, .05, .06, .005, .005, .0006, .005, .005, .005, .005, .04 };
        /// <summary>Рядом с другим игроком допуски шире: чужое место приходит округлённым до сантиметра, и толчок у клиента выходит чуть другим.</summary>
        static readonly double[] TOL_NEAR = { .035, .035, .035, .8, .8, .3, .2, .01, .02, .012, .1, .5, .3, .05, .005, .002, .005, .005, .005, .005, .8 }; bool near;
        readonly double[] v = new double[N]; int flags; uint shots;
        double ct, cT, x0, y0, z0, x1, y1, top, dx, dy, ex, ey; double lt, lT, ut, uT; int ammo, use; string uid; readonly int[] mag = new int[2], mid = new int[2];
        const int AIR = 1, HELD = 2, QUEUED = 4, JUMPED = 8, HOP = 16, SPRINT = 32, OVER = 64, CLIMB = 128, RELOAD = 512, USE = 1024, ACTIVE = 2048;
        public double X => v[0]; public double Y => v[1]; public double Z => v[2];

        public static Pred Of(Player p)
        {
            var o = new Pred { near = p.touch > 0 }; var v = o.v; double T(double t) => Math.Max(-1, t);
            v[0] = p.x; v[1] = p.y; v[2] = p.z; v[3] = p.vx; v[4] = p.vy; v[5] = p.vz; v[6] = p.face; v[7] = p.crouch; v[8] = p.lean; v[9] = p.ads; v[10] = T(p.low); v[11] = p.stepT; v[12] = p.stam; v[13] = T(p.stamWait); v[14] = T(p.cd); v[15] = p.bloom; v[16] = T(p.dryT); v[17] = p.slow; v[18] = T(p.strike); v[19] = Math.Min(9, p.fireT); v[20] = p.speed;
            o.shots = p.shots; o.flags = (p.air ? AIR : 0) | (p.held ? HELD : 0) | (p.queued ? QUEUED : 0) | (p.jumped ? JUMPED : 0) | (p.hop ? HOP : 0) | (p.sprint ? SPRINT : 0) | Net.Slot(p.active) * ACTIVE;
            if (p.climb is { } c) { o.flags |= CLIMB | (c.over ? OVER : 0); o.ct = c.t; o.cT = c.T; o.x0 = c.x0; o.y0 = c.y0; o.z0 = c.z0; o.x1 = c.x1; o.y1 = c.y1; o.top = c.top; o.dx = c.dx; o.dy = c.dy; o.ex = c.ex; o.ey = c.ey; }
            if (p.reload is { } l) { o.flags |= RELOAD; o.lt = l.t; o.lT = l.total; o.ammo = Net.Item(l.ammo); } if (p.use is { } u) { o.flags |= USE; o.ut = u.t; o.uT = u.total; o.use = Net.Item(u.id); o.uid = u.it?.uid; }
            for (int i = 0; i < 2; i++) { var it = p.p.equip[i == 0 ? "w1" : "w2"]; o.mag[i] = it?.mag ?? 0; o.mid[i] = Net.Item(it?.magId); }
            return o;
        }
        public void To(Player p)
        {
            p.x = v[0]; p.y = v[1]; p.z = v[2]; p.vx = v[3]; p.vy = v[4]; p.vz = v[5]; p.face = v[6]; p.crouch = v[7]; p.lean = v[8]; p.ads = v[9]; p.low = v[10]; p.stepT = v[11]; p.stam = v[12]; p.stamWait = v[13]; p.cd = v[14]; p.bloom = v[15]; p.dryT = v[16]; p.slow = v[17]; p.strike = v[18]; p.fireT = v[19]; p.speed = v[20];
            bool F(int k) => (flags & k) != 0; p.shots = shots; p.air = F(AIR); p.held = F(HELD); p.queued = F(QUEUED); p.jumped = F(JUMPED); p.hop = F(HOP); p.sprint = F(SPRINT); p.active = Net.Slot(flags / ACTIVE & 3);
            p.climb = F(CLIMB) ? new ClimbState { t = ct, T = cT, x0 = x0, y0 = y0, z0 = z0, x1 = x1, y1 = y1, top = top, dx = dx, dy = dy, ex = ex, ey = ey, over = F(OVER) } : null;
            p.reload = F(RELOAD) ? new ReloadState { t = lt, total = lT, ammo = Net.Item(ammo) } : null; if (!F(USE)) p.use = null; else { string id = Net.Item(use); if (p.use == null || p.use.id != id) p.use = new UseState { id = id, it = Find(p, uid) }; p.use.t = ut; p.use.total = uT; }
            for (int i = 0; i < 2; i++) { var it = p.p.equip[i == 0 ? "w1" : "w2"]; if (it == null) continue; it.mag = mag[i]; it.magId = Net.Item(mid[i]); }
        }
        static Item Find(Player p, string uid) { if (uid == null) return null; foreach (var g in p.p.Bags()) if (g.Find(uid) is { } it) return it; return p.open?.grid.Find(uid); }
        /// <summary>Сошлось ли с тем, что получилось у клиента.</summary>
        public bool Same(Pred o)
        {
            if (flags != o.flags || shots != o.shots) return false; var tol = near || o.near ? TOL_NEAR : TOL; for (int i = 0; i < N; i++) if (Math.Abs(i == 6 ? U.AngDiff(v[i], o.v[i]) : v[i] - o.v[i]) > tol[i]) return false; bool Near(double a, double b, double e = .005) => Math.Abs(a - b) <= e;
            if ((flags & CLIMB) != 0 && !(Near(ct, o.ct) && Near(cT, o.cT) && Near(x1, o.x1) && Near(y1, o.y1))) return false;
            if ((flags & RELOAD) != 0 && !(Near(lt, o.lt) && ammo == o.ammo)) return false; if ((flags & USE) != 0 && !(Near(ut, o.ut) && use == o.use)) return false; for (int i = 0; i < 2; i++) if (mag[i] != o.mag[i] || mid[i] != o.mid[i]) return false; return true;
        }
        /// <summary>В чём расхождение. Нужно проверкам.</summary>
        public string Diff(Pred o)
        {
            var s = new List<string>(); if (flags != o.flags) s.Add($"флаги {flags}/{o.flags}"); if (shots != o.shots) s.Add($"выстрелы {shots}/{o.shots}"); for (int i = 0; i < N; i++) if (Math.Abs(i == 6 ? U.AngDiff(v[i], o.v[i]) : v[i] - o.v[i]) > TOL[i]) s.Add($"[{i}] {v[i]:0.####}/{o.v[i]:0.####}");
            for (int i = 0; i < 2; i++) if (mag[i] != o.mag[i] || mid[i] != o.mid[i]) s.Add($"магазин{i} {mag[i]}/{o.mag[i]}"); return string.Join(" ", s);
        }
        public void Write(Wr w)
        {
            w.U16(flags).U32(shots); foreach (double q in v) w.F32(q); if ((flags & CLIMB) != 0) foreach (double q in new[] { ct, cT, x0, y0, z0, x1, y1, top, dx, dy, ex, ey }) w.F32(q);
            if ((flags & RELOAD) != 0) w.F32(lt).F32(lT).U16(ammo); if ((flags & USE) != 0) w.F32(ut).F32(uT).U16(use).Str(uid); for (int i = 0; i < 2; i++) w.U16(mag[i]).U16(mid[i]);
        }
        public static Pred Read(Rd r)
        {
            var o = new Pred { flags = r.U16(), shots = r.U32() }; for (int i = 0; i < N; i++) o.v[i] = r.F32(); if ((o.flags & CLIMB) != 0) { o.ct = r.F32(); o.cT = r.F32(); o.x0 = r.F32(); o.y0 = r.F32(); o.z0 = r.F32(); o.x1 = r.F32(); o.y1 = r.F32(); o.top = r.F32(); o.dx = r.F32(); o.dy = r.F32(); o.ex = r.F32(); o.ey = r.F32(); }
            if ((o.flags & RELOAD) != 0) { o.lt = r.F32(); o.lT = r.F32(); o.ammo = r.U16(); } if ((o.flags & USE) != 0) { o.ut = r.F32(); o.uT = r.F32(); o.use = r.U16(); o.uid = r.Str(64); }
            for (int i = 0; i < 2; i++) { o.mag[i] = r.U16(); o.mid[i] = r.U16(); } return o;
        }
    }

    /// <summary>Враг в снимке мира: 16 байт.</summary>
    public struct NpcRec : IEquatable<NpcRec>
    {
        public ulong a, b; public const int SIZE = 16;
        /// <summary>Место врага в списке комнаты: список только растёт, и у клиента он такой же.</summary>
        public int Index => (int)(a & 0xffff); public double X => (a >> 16 & 0xffff) / 100.0; public double Y => (a >> 32 & 0xffff) / 100.0; public double Yaw => Net.Ang((int)(a >> 48)); int B(int i) => (int)(b >> i * 8 & 255);
        public double Pitch => Net.S8(B(0), 80); public double Vx => Net.S8(B(1), 10); public double Vy => Net.S8(B(2), 10); public int Flags => B(3); public double Crouch => B(4) / 255.0; public double Cloak => B(5) / 255.0; public double Hp => B(6) / 255.0;
        public const int RELOAD = 1, WIND = 2, MELEE = 4, ANGRY = 8;
        public static NpcRec Of(Npc n, int index)
        {
            ulong I(int v) => (uint)v; ulong U16(double v) => (uint)U.Clamp((int)Math.Floor(v * 100 + 0.5), 0, 65535); ulong Q(double v) => (uint)Math.Ceiling(U.Clamp(v, 0, 1) * 255); int f = (n.reload > 0 ? RELOAD : 0) | (n.wind > 0 ? WIND : 0) | (n.meleeT < 0.12 ? MELEE : 0) | (n.target != null ? ANGRY : 0);
            return new NpcRec { a = I(index & 0xffff) | U16(n.x) << 16 | U16(n.y) << 32 | I(Net.A16(n.yaw)) << 48, b = I(Net.B8(n.pitch, 80)) | I(Net.B8(n.vx, 10)) << 8 | I(Net.B8(n.vy, 10)) << 16 | I(f) << 24 | Q(n.crouch) << 32 | Q(n.cloak) << 40 | Q(n.hp / n.maxhp) << 48 };
        }
        public bool Equals(NpcRec o) => a == o.a && b == o.b;
        public void Write(Wr w) => w.U64(a).U64(b); public static NpcRec Read(Rd r) => new NpcRec { a = r.U64(), b = r.U64() };
    }

    /// <summary>Другой игрок в снимке мира.</summary>
    public struct ManRec
    {
        public int num, flags; public double x, y, z, yaw, face, pitch, crouch, lean, vx, vy, hp; public const int SIZE = 21;
        public const int SPRINT = 1, AIR = 2, CLIMB = 8, RELOAD = 16, USE = 32, AIM = 64, DEAD = 128, ACTIVE = 256;
        public static ManRec Of(Player p) => new ManRec { num = p.num, x = p.x, y = p.y, z = p.z, yaw = p.yaw, face = p.face, pitch = p.pitch, crouch = p.crouch, lean = p.lean, vx = p.vx, vy = p.vy, hp = p.hp, flags = (p.sprint ? SPRINT : 0) | (p.air ? AIR : 0) | (p.climb != null ? CLIMB : 0) | (p.reload != null ? RELOAD : 0) | (p.use != null ? USE : 0) | (p.ads > 0.5 ? AIM : 0) | (p.dead ? DEAD : 0) | Net.Slot(p.active) * ACTIVE };
        public void Write(Wr w)
        {
            int C(double v) => (int)U.Clamp(Math.Floor(v * 100 + 0.5), 0, 65535); w.U8(num).U16(C(x)).U16(C(y)).U16(C(z + 100)).U16(Net.A16(yaw)).U16(Net.A16(face)).U8(Net.B8(pitch, 80)).U8((int)(U.Clamp(crouch, 0, 1) * 255)).U8(Net.B8(lean, 250)).U16(C(vx + 100)).U16(C(vy + 100)).U16(flags).U8((int)Math.Ceiling(U.Clamp(hp, 0, 100)));
        }
        public static ManRec Read(Rd r)
        {
            var o = new ManRec { num = r.U8(), x = r.U16() / 100.0, y = r.U16() / 100.0, z = r.U16() / 100.0 - 100, yaw = Net.Ang(r.U16()), face = Net.Ang(r.U16()), pitch = Net.S8(r.U8(), 80), crouch = r.U8() / 255.0, lean = Net.S8(r.U8(), 250), vx = r.U16() / 100.0 - 100, vy = r.U16() / 100.0 - 100, flags = r.U16(), hp = r.U8() }; return o;
        }
    }

    /// <summary>События, команды и ответы.</summary>
    public static class Codec
    {
        /// <summary>Событие: битовая маска заполненных полей и сами поля.</summary>
        public static void Write(Wr w, Ev e)
        {
            var s = new[] { e.who, e.type, e.cls, e.@base, e.cat, e.kind, e.id, e.name, e.icon, e.text, e.title, e.rig, e.zone, e.by }; var d = new[] { e.x, e.y, e.yaw, e.dx, e.dy, e.dmg, e.dur, e.fx, e.fy, e.r, e.pitch, e.dz, e.nx, e.ny, e.nz - 1, e.kickP, e.kickY, e.spread }; var n = new[] { e.tier, e.i, e.prog, e.n };
            ulong m = 0; for (int i = 0; i < s.Length; i++) if (s[i] != null) m |= 1ul << i; for (int i = 0; i < d.Length; i++) if (d[i] != 0) m |= 1ul << 14 + i; for (int i = 0; i < n.Length; i++) if (n[i] != 0) m |= 1ul << 32 + i;
            if (!double.IsNaN(e.z)) m |= 1ul << 36; if (e.luck != 0) m |= 1ul << 37; if (e.summary != null) m |= 1ul << 38; if (e.up != null) m |= 1ul << 39; var b = new[] { e.hasFrom, e.silent, e.npc, e.player, e.byPlayer, e.blood, e.big, e.siren }; for (int i = 0; i < b.Length; i++) if (b[i]) m |= 1ul << 40 + i;
            w.Str(e.t).U64(m); foreach (var q in s) if (q != null) w.Str(q); foreach (double q in d) if (q != 0) w.F32(q); foreach (int q in n) if (q != 0) w.I32(q); if (!double.IsNaN(e.z)) w.F32(e.z); if (e.luck != 0) w.U32(e.luck);
            if (e.summary is { } y) w.Str(y.result).Str(y.exit).Str(y.by).F64(y.time).F64(y.gain).I32(y.kills).I32(y.notes); if (e.up is { } u) w.Str(u.kind).Str(u.key).I32(u.tier).I32(u.level);
        }
        public static Ev Event(Rd r)
        {
            var e = new Ev { t = r.Str(64) }; ulong m = r.U64(); bool On(int i) => (m >> i & 1) != 0; string S(int i) => On(i) ? r.Str(2000) : null; double D(int i) => On(14 + i) ? r.F32() : 0; int I(int i) => On(32 + i) ? r.I32() : 0;
            e.who = S(0); e.type = S(1); e.cls = S(2); e.@base = S(3); e.cat = S(4); e.kind = S(5); e.id = S(6); e.name = S(7); e.icon = S(8); e.text = S(9); e.title = S(10); e.rig = S(11); e.zone = S(12); e.by = S(13);
            e.x = D(0); e.y = D(1); e.yaw = D(2); e.dx = D(3); e.dy = D(4); e.dmg = D(5); e.dur = D(6); e.fx = D(7); e.fy = D(8); e.r = D(9); e.pitch = D(10); e.dz = D(11); e.nx = D(12); e.ny = D(13); e.nz = D(14) + 1; e.kickP = D(15); e.kickY = D(16); e.spread = D(17); e.tier = I(0); e.i = I(1); e.prog = I(2); e.n = I(3);
            if (On(36)) e.z = r.F32(); if (On(37)) e.luck = r.U32(); if (On(38)) e.summary = new Summary { result = r.Str(), exit = r.Str(), by = r.Str(), time = r.F64(), gain = r.F64(), kills = r.I32(), notes = r.I32() }; if (On(39)) e.up = new Up { kind = r.Str(), key = r.Str(), tier = r.I32(), level = r.I32() };
            e.hasFrom = On(40); e.silent = On(41); e.npc = On(42); e.player = On(43); e.byPlayer = On(44); e.blood = On(45); e.big = On(46); e.siren = On(47); return e;
        }

        static readonly string[] PLACES = { "pockets", "pack", "stash", "loot", "bags", "equip" };
        static void Write(Wr w, Loc l) { w.Bit(l != null); if (l != null) w.U8(Array.IndexOf(PLACES, l.c)).Str(l.uid).Str(l.slot).U16(l.x).U16(l.y).U8(l.r); }
        static Loc Place(Rd r)
        {
            if (!r.Bit()) return null; int c = r.U8(); if (c >= PLACES.Length) throw new WireException("нет такого места"); var l = new Loc { c = PLACES[c], uid = r.Str(64), slot = r.Str(16), x = (short)r.U16(), y = (short)r.U16(), r = r.U8() != 0 ? 1 : 0 };
            if (l.slot != null && Array.IndexOf(Profile.SLOTS, l.slot) < 0 || l.c == "equip" && l.slot == null) throw new WireException("нет такого слота"); return l;
        }
        public static void Write(Wr w, Cmd c)
        {
            w.Str(c.t).Str(c.a).Str(c.slot).Str(c.id).Str(c.trader).Str(c.dest).Str(c.key).Str(c.@base).I32(c.i).I32(c.tier); Write(w, c.from); Write(w, c.to);
            w.U16(c.buy.Count); foreach (var (id, n) in c.buy) w.Str(id).I32(n); w.U16(c.sell.Count); foreach (var (g, uid, n) in c.sell) w.Str(g).Str(uid).I32(n); w.U16(c.order?.Count ?? 0); if (c.order != null) foreach (var o in c.order) w.Str(o);
        }
        public static Cmd Command(Rd r)
        {
            string S() => r.Str(200); var c = new Cmd { t = S() ?? "", a = S(), slot = S(), id = S(), trader = S(), dest = S(), key = S(), @base = S(), i = r.I32(), tier = r.I32(), from = Place(r), to = Place(r) }; int Many() { int n = r.U16(); if (n > 1000) throw new WireException("список слишком длинный"); return n; }
            for (int i = 0, n = Many(); i < n; i++) c.buy.Add((S(), r.I32())); for (int i = 0, n = Many(); i < n; i++) c.sell.Add((S(), S(), r.I32())); for (int i = 0, n = Many(); i < n; i++) (c.order ??= new List<string>()).Add(S());
            if (c.t == "sort") c.order ??= new List<string>(); return c;
        }
        public static void Write(Wr w, Res q) { w.Bit(q.ok).Bit(q.open).Str(q.msg).Str(q.id).F64(q.sum).I32(q.back).Bit(q.up != null); if (q.up is { } u) w.Str(u.kind).Str(u.key).I32(u.tier).I32(u.level); }
        public static Res Result(Rd r) { var q = new Res { ok = r.Bit(), open = r.Bit(), msg = r.Str(), id = r.Str(), sum = r.F64(), back = r.I32() }; if (r.Bit()) q.up = new Up { kind = r.Str(), key = r.Str(), tier = r.I32(), level = r.I32() }; return q; }
    }
}
