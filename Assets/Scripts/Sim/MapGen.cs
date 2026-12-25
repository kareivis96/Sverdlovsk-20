// Генератор карты рейда. Результат это чистые данные: клиент строит по ним геометрию, правила берут из них столкновения.
// Порядок обращений к генератору случайных чисел менять нельзя, иначе seed даст другую карту, чем браузерная версия.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    public sealed class Prop
    {
        public string t, mat, text, outfit; public double x, y, rot, s = 1, len, w, th; public int v, tier, b = -1; public bool broken, wreck, ghost;
    }
    public sealed class WallSeg { public double x, y, len, rot, y0, h, th; public string mat; public bool part; public int b; }
    public sealed class Building { public double x, y, rot, w, d, h; public string roof, roofMat, kind, floor, area; public bool dark; }
    public sealed class Paint { public string k, mat; public double x, y, w, d, rot, r; public Pt[] pts; }
    public sealed class ContSpec { public string type, area; public double x, y, rot, tier; }
    public sealed class Spawn : Pt { public string type, area, gun; public double roam = 8; public double? face; public bool queue, hunt; public LostKit kit; }
    public sealed class LightSpec { public double x, y, h, i, r, flick; public int color; }
    public sealed class Anom : Pt { public string kind; public double r, phase, snd; }
    public sealed class ArtSpec { public double x, y; public int tier; }
    public sealed class Area : Pt
    {
        public string key, garrison; public double r, rot; public bool infected, visited; public Pt gate;
        public List<Pt> spots = new List<Pt>(), exits = new List<Pt>(), marks = new List<Pt>();
    }
    public sealed class Road { public List<Pt> pts; public double w; public string mat; }
    public sealed class Exit : Pt { public string area, name, rule; public double r = 2.6; public bool infected; public int id; }
    public sealed class Site { public string kind, name; public double x, y, r = 10; public bool small; }
    /// <summary>Человек, который стоит или сидит на месте.</summary>
    public sealed class Folk : Pt { public string outfit, gun; public double face; public bool sit; public int tier, pack, gunTier; }
    /// <summary>Место в баре, с которым взаимодействуют: trader, bench, stash, radio, exit, patron.</summary>
    public sealed class Act : Pt { public string kind, id, label; public int i; public Folk npc; /// <summary>Предмет, на который смотрит игрок, когда пользуется местом.</summary>
        public Pt look; public Pt At => npc != null ? npc : look ?? this; }

    public sealed class MapData
    {
        public string kind = "raid", weather, infected, only; public int seed; public double size; public Pt start, hub; public double? startYaw;
        public List<Area> areas; public List<Prop> props; public List<WallSeg> walls; public List<Building> buildings; public List<Paint> paint; public List<Road> roads;
        public List<ContSpec> conts; public List<Spawn> spawns; public List<LightSpec> lights; public List<Anom> anoms; public List<ArtSpec> arts; public List<Exit> exits; public List<Site> sites; public List<Act> act; public Space space;
        public Land land => space != null ? space.land : Land.Flat;
        /// <summary>Поднимает готовую карту на рельеф. Вызывается последним: генератор о высотах не знает.</summary>
        public MapData Raise() { space.Settle(Land.Build(this)); return this; }
    }

    /// <summary>Локальная система координат: точка и поворот.</summary>
    public readonly struct Frame
    {
        public readonly double x, y, rot, c, s;
        public Frame(double x, double y, double rot = 0) { this.x = x; this.y = y; this.rot = rot; c = Math.Cos(rot); s = Math.Sin(rot); }
        public Pt At(double lx, double ly) => new Pt(x + lx * c - ly * s, y + lx * s + ly * c);
        public Frame Sub(double lx, double ly, double r = 0) { var p = At(lx, ly); return new Frame(p.x, p.y, rot + r); }
    }
    /// <summary>Проём в стене: позиция от центра, ширина, вид (door, window, gate).</summary>
    public readonly struct Gap { public readonly double pos, w; public readonly string kind; public Gap(double pos, double w, string kind) { this.pos = pos; this.w = w; this.kind = kind; } }
    public sealed class Sides { public Gap[] n, s, w, e; }
    public sealed class BOpt { public double h = 2.8, th = 0.26, pad = 1.5; public string roof = "gable", roofMat = "slate", kind = "house", floor = "planks"; public bool dark; }

    public sealed class Builder
    {
        public readonly Rng r; public readonly double size; public readonly Space space;
        public readonly List<Prop> props = new List<Prop>(); public readonly List<WallSeg> walls = new List<WallSeg>(); public readonly List<Building> buildings = new List<Building>(); public readonly List<Paint> paint = new List<Paint>();
        public readonly List<ContSpec> conts = new List<ContSpec>(); public readonly List<Spawn> spawns = new List<Spawn>(); public readonly List<LightSpec> lights = new List<LightSpec>(); public readonly List<Anom> anoms = new List<Anom>();
        public readonly List<ArtSpec> arts = new List<ArtSpec>(); public readonly List<Area> areas = new List<Area>(); public readonly List<Road> roads = new List<Road>(); public readonly List<Exit> exits = new List<Exit>(); public readonly List<Site> sites = new List<Site>();
        readonly int on; readonly byte[] occ;
        public double lootTier = 1.6; public string area; int bIndex = -1;
        const double K = 1.5;

        public Builder(double size, Rng rng) { r = rng; this.size = size; space = new Space(size); on = (int)Math.Ceiling(size / K); occ = new byte[on * on]; }

        /* занятость для леса и мелких объектов */
        void Cells(double x, double y, double R, out int a, out int b, out int c, out int d) { a = Math.Max(0, (int)Math.Floor((x - R) / K)); b = Math.Min(on - 1, (int)Math.Floor((x + R) / K)); c = Math.Max(0, (int)Math.Floor((y - R) / K)); d = Math.Min(on - 1, (int)Math.Floor((y + R) / K)); }
        public void Mark(double x, double y, double R) { Cells(x, y, R, out int a, out int b, out int c, out int d); for (int j = c; j <= d; j++) for (int i = a; i <= b; i++) if (U.Dist((i + 0.5) * K, (j + 0.5) * K, x, y) <= R + 0.75) occ[j * on + i] = 1; }
        public bool Open(double x, double y, double R)
        {
            if (!(x > R && y > R && x < size - R && y < size - R)) return false;
            Cells(x, y, R, out int a, out int b, out int c, out int d); for (int j = c; j <= d; j++) for (int i = a; i <= b; i++) if (U.Dist((i + 0.5) * K, (j + 0.5) * K, x, y) <= R + 0.75 && occ[j * on + i] != 0) return false;
            return true;
        }
        void MarkRect(Frame F, double w, double d, double pad) { for (double x = -w / 2 - pad; x <= w / 2 + pad; x += 1.2) for (double y = -d / 2 - pad; y <= d / 2 + pad; y += 1.2) { var p = F.At(x, y); Mark(p.x, p.y, 0.8); } }

        /// <summary>Ставит объект. o задаёт вариант и размеры, координаты в него допишутся.</summary>
        public Prop Put(Frame F, string t, double lx = 0, double ly = 0, double lrot = 0, Prop o = null)
        {
            var p = F.At(lx, ly); o ??= new Prop(); o.t = t; o.x = p.x; o.y = p.y; o.rot = F.rot + lrot; o.b = bIndex; props.Add(o); double s = o.s;
            if (!Data.props.TryGetValue(t, out var spec)) throw new Exception("Нет описания объекта " + t);
            if (spec != null && !o.ghost)
            {
                if (spec.round) { var k = Col.Circle(p.x, p.y, spec.r * s, spec.h * s); k.thin = spec.r <= 0.36 && spec.h > 1.2; k.tag = t; space.Add(k); }
                else { var q = new Frame(p.x, p.y, o.rot).At(spec.ox, spec.oy); var k = Col.Box(q.x, q.y, spec.hx * s, spec.hy * s, o.rot, spec.h * s); k.tag = t; space.Add(k); }
                if (bIndex < 0) Mark(p.x, p.y, spec.round ? spec.r * s : Math.Max(spec.hx, spec.hy) * s);
            }
            return o;
        }
        public void Cont(Frame F, string type, double lx, double ly, double lrot = 0, double tier = -1)
        {
            var p = F.At(lx, ly); double rot = F.rot + lrot; var z = Data.contSize[type];
            var k = Col.Box(p.x, p.y, z[0], z[1], rot, z[2]); k.tag = type; space.Add(k); if (bIndex < 0) Mark(p.x, p.y, 1);
            conts.Add(new ContSpec { type = type, x = p.x, y = p.y, rot = rot, tier = tier < 0 ? lootTier : tier, area = area });
        }
        public void Light(Frame F, double lx, double ly, int color, double h = 2.5, double i = 1, double r = 11, double flick = 0) { var p = F.At(lx, ly); lights.Add(new LightSpec { x = p.x, y = p.y, h = h, color = color, i = i, r = r, flick = flick }); }
        public void Npc(Frame F, string type, double lx, double ly, double roam = 8, bool queue = false, double? face = null) { var p = F.At(lx, ly); spawns.Add(new Spawn { type = type, x = p.x, y = p.y, roam = roam, area = area, queue = queue, face = face }); }
        public void Floor(Frame F, double w, double d, string mat) { paint.Add(new Paint { k = "rect", x = F.x, y = F.y, w = w, d = d, rot = F.rot, mat = mat }); }
        public void Line(double w, string mat, params Pt[] pts) { paint.Add(new Paint { k = "line", w = w, mat = mat, pts = pts }); }
        public void Blob(double x, double y, double R, string mat) { paint.Add(new Paint { k = "blob", x = x, y = y, r = R, mat = mat }); }

        /// <summary>Стена между точками локальной системы. Внутренняя сторона слева по направлению.</summary>
        public void Wall(Frame F, double x1, double y1, double x2, double y2, string mat, Gap[] gaps = null, double h = 2.8, double th = 0.26, bool part = false)
        {
            double L = U.Dist(x1, y1, x2, y2), rot = Math.Atan2(y2 - y1, x2 - x1); var W = F.Sub((x1 + x2) / 2, (y1 + y2) / 2, rot);
            void Piece(double a, double b, double y0, double h1, bool solid)
            {
                if (b - a < 0.02) return;
                var p = W.At((a + b) / 2, 0); walls.Add(new WallSeg { x = p.x, y = p.y, len = b - a, rot = W.rot, y0 = y0, h = h1, th = th, mat = mat, part = part, b = bIndex });
                var k = Col.Box(p.x, p.y, (b - a) / 2, th / 2, W.rot, y0 + h1); k.tag = mat; if (solid) space.Add(k); else space.AddAir(k, y0);
            }
            double cur = -L / 2;
            foreach (var g in (gaps ?? new Gap[0]).OrderBy(q => q.pos))
            {
                double a = g.pos - g.w / 2, b = g.pos + g.w / 2; Piece(cur, a, 0, h, true);
                if (g.kind == "window") { Piece(a, b, 0, 0.95, true); Piece(a, b, 2.05, h - 2.05, false); Put(W, "windowframe", g.pos, 0, 0, new Prop { w = g.w, th = th, broken = r.Chance(0.6), mat = mat }); }
                else if (g.kind == "door") { Piece(a, b, 2.2, h - 2.2, false); if (r.Chance(0.6)) Put(W, "doorleaf", a, 0, r.Range(1.4, 2.1), new Prop { mat = mat, w = g.w }); }
                else if (g.kind == "gate") Piece(a, b, Math.Min(h - 0.4, 4), Math.Max(0.4, h - 4), false);
                cur = b;
            }
            Piece(cur, L / 2, 0, h, true);
        }
        /// <summary>Прямоугольное здание. Проёмы считаются вдоль локальных осей.</summary>
        public int House(Frame F, double w, double d, string mat, Sides q, BOpt o)
        {
            bIndex = buildings.Count; Gap[] Flip(Gap[] g) => g?.Select(p => new Gap(-p.pos, p.w, p.kind)).ToArray();
            buildings.Add(new Building { x = F.x, y = F.y, rot = F.rot, w = w, d = d, h = o.h, roof = o.roof, roofMat = o.roofMat, dark = o.dark, kind = o.kind, floor = o.floor, area = area });
            MarkRect(F, w, d, o.pad); Floor(F, w, d, o.floor); double a = w / 2, b = d / 2;
            // Крыша держит пули. Под сводом ангара, цеха и склада пусто, поэтому там она выше стен
            double rise = o.roof == "arch" ? d * 0.23 : o.roof == "saw" ? 1.4 : o.kind == "warehouse" ? d * 0.15 : 0; if (o.roof != "none") space.AddAir(Col.Box(F.x, F.y, a + 0.2, b + 0.2, F.rot, o.h + rise + 0.3), o.h + rise);
            Wall(F, -a, -b, a, -b, mat, q.n, o.h, o.th); Wall(F, a, b, -a, b, mat, Flip(q.s), o.h, o.th); Wall(F, -a, b, -a, -b, mat, Flip(q.w), o.h, o.th); Wall(F, a, -b, a, b, mat, q.e, o.h, o.th);
            return bIndex;
        }
        public void End() { bIndex = -1; }
        public void Fence(Frame F, double x1, double y1, double x2, double y2, string type, double step, double skip = 0, (double x, double y, double r)[] gates = null)
        {
            double L = U.Dist(x1, y1, x2, y2), rot = Math.Atan2(y2 - y1, x2 - x1); int n = Math.Max(1, U.Round(L / step));
            for (int i = 0; i < n; i++)
            {
                double t = (i + 0.5) / n, x = U.Lerp(x1, x2, t), y = U.Lerp(y1, y2, t);
                if (r.Chance(skip) || (gates != null && gates.Any(g => U.Dist(g.x, g.y, x, y) < g.r))) continue;
                Put(F, type, x, y, rot, new Prop { len = L / n });
            }
        }
    }

    public static class MapGen
    {
        public const double RAID_SIZE = 480;
        const double Q = Math.PI / 2;
        static Gap Door(double p, double w = 1.5) => new Gap(p, w, "door");
        static Gap Win(double p, double w) => new Gap(p, w, "window");
        static Gap Gate(double p, double w) => new Gap(p, w, "gate");
        static Gap[] G(params Gap[] g) => g;
        static Prop V(int v) => new Prop { v = v };
        static Prop Txt(string s) => new Prop { text = s };

        /* ---------- Деревня ---------- */
        static (Pt inside, Pt door) Izba(Builder B, Frame F, double tier)
        {
            var r = B.r; double w = r.Range(8.4, 10.4), d = r.Range(6.6, 7.8), a = w / 2, b = d / 2, px = r.Range(-1, 1);
            B.lootTier = tier;
            string mat = r.PickOf("log", "log", "logblue", "loggreen");
            var sides = new Sides { s = G(Door(-a + 1.6), Win(a - 2.2, 1.3)), n = G(Win(-a + 2.4, 1.2), Win(a - 2.4, 1.2)), e = G(Win(0, 1.2)), w = r.Chance(0.4) ? G(Door(-0.6)) : G(Win(0, 1.1)) };
            B.House(F, w, d, mat, sides, new BOpt { roof = "gable", roofMat = r.PickOf("slate", "slate", "rust", "shingle"), kind = "house", h = 2.7 });
            B.Wall(F, px, -b, px, b, "plank", G(Door(r.Range(0.4, 1.4))), 2.6, 0.14, true);
            B.Put(F, "stove", px + 1.25, -b + 1.1, 0);
            B.Put(F, "table", a - 1.5, b - 1.6, r.Range(-0.1, 0.1)); B.Put(F, "stool", a - 2.6, b - 1.5, r.F() * 3);
            B.Put(F, "carpet", a - 0.2, -0.6, Q, V(r.Int(0, 2)));
            if (r.Chance(0.8)) B.Put(F, "bed", a - 1.3, -b + 0.8, 0);
            var spots = r.Shuffle(new[] { ("fridge", px - 0.6, -b + 0.6, 0.0), ("cabinet", -a + 1.0, -b + 0.5, 0.0), ("chest", a - 0.65, 0.1, Q), ("woodbox", -a + 0.6, 0.4, Q), ("medbox", px - 0.4, b - 0.7, Q), ("locker", -a + 2.8, b - 0.5, 0.0) });
            for (int i = 0, n = r.Int(2, 4); i < n; i++) B.Cont(F, spots[i].Item1, spots[i].Item2, spots[i].Item3, spots[i].Item4);
            if (r.Chance(0.25)) B.Light(F, a - 1.5, b - 1.6, 0xffb468, 1.6, 0.8, 8, 0.2);
            B.End();
            // Двор
            if (r.Chance(0.7)) B.Put(F, "woodpile", a + 1.2, -b + 1.6, Q);
            if (r.Chance(0.6)) B.Put(F, "outhouse", -a + 0.6, -b - 5, r.Range(-0.2, 0.2));
            if (r.Chance(0.45)) B.Put(F, "laundry", a * 0.3, -b - 3.2, r.Range(-0.2, 0.2));
            B.Put(F, "bench", a - 2.2, b + 0.6, 0);
            if (r.Chance(0.6)) { var g = F.Sub(0, -b - 6.5); B.Floor(g, w - 1, 5, "garden"); if (r.Chance(0.5)) B.Put(g, "scarecrow", r.Range(-2, 2), 0, r.F() * 3); }
            B.Fence(F, -a - 2.5, b + 2.6, a + 2.5, b + 2.6, "picket", 2.5, 0.22, new (double, double, double)[] { (-a + 1.6, b + 2.6, 1.7) });
            B.Fence(F, -a - 2.5, b + 2.6, -a - 2.5, -b - 9, "picket", 2.5, 0.3); B.Fence(F, a + 2.5, b + 2.6, a + 2.5, -b - 9, "picket", 2.5, 0.3);
            return (F.At(a - 2, 0), F.At(-a + 1.6, b + 1.5));
        }
        static void Village(Builder B, Frame F, Area A)
        {
            var r = B.r;
            B.Line(4.6, "dirt", F.At(-52, r.Range(-3, 3)), F.At(-20, r.Range(-2, 2)), F.At(15, r.Range(-2, 2)), F.At(56, 0));
            int k = 0;
            var lots = r.Shuffle(new double[] { -43, -25, -7, 11, 29 }.SelectMany(x => new[] { (x, -13.5, 0.0), (x + 5, 13.5, Math.PI) }));
            int n = r.Int(7, 9);
            foreach (var (x, y, rot) in lots.Take(n))
            {
                var h = Izba(B, F.Sub(x + r.Range(-1, 1), y + r.Range(-1.2, 1.2), rot + r.Range(-0.1, 0.1)), Data.areas["village"].lootTier);
                A.spots.Add(h.inside); A.spots.Add(h.door); if (k++ < 3) A.marks.Add(h.inside);
            }
            foreach (var (x, y, rot) in lots.Skip(n))
            { // пустые дворы: сарай, трактор, стог
                var L = F.Sub(x, y + Math.Sign(y) * 2, rot); string t = r.PickOf("tractor", "hay", "garage");
                B.Put(L, t, 0, 0, r.Range(-0.4, 0.4)); B.Put(L, "hay", 4, 2); A.exits.Add(L.At(-3, 4.5)); A.spots.Add(L.At(2, 5));
            }
            B.Put(F, "well", r.Range(-6, 6), 4.2); B.Put(F, "polewire", -34, 4.6); B.Put(F, "polewire", -10, 4.6); B.Put(F, "polewire", 14, 4.6); B.Put(F, "polewire", 38, 4.6);
            B.Put(F, "sign", 50, 4, Q, Txt("Верхние Повторки")); B.Put(F, "lada", r.Range(18, 26), 3.4, r.Range(-0.4, 0.4), V(r.Int(0, 3)));
            var cem = F.Sub(-48, 24 * r.Sign(), 0);
            for (int i = 0; i < 9; i++) B.Put(cem, "cross", (i % 3) * 2.2 + r.Range(-0.4, 0.4), (i / 3) * 2.4 + r.Range(-0.4, 0.4), r.Range(-0.2, 0.2));
            A.exits.Add(F.At(-50, 0)); A.exits.Add(F.At(44, -26)); A.exits.Add(F.At(-20, 27)); A.spots.Add(F.At(0, 0)); A.spots.Add(F.At(30, 0)); A.spots.Add(F.At(-30, 0)); A.spots.Add(cem.At(2, 8));
            B.Cont(F, "woodbox", 40, 5, 0.3);
        }

        /* ---------- Промзона ---------- */
        static void Perimeter(Builder B, Frame F, double hx, double hy, string type, double step, (double, double, double)[] gates, double skip)
        {
            B.Fence(F, -hx, -hy, hx, -hy, type, step, skip, gates); B.Fence(F, hx, -hy, hx, hy, type, step, skip, gates);
            B.Fence(F, hx, hy, -hx, hy, type, step, skip, gates); B.Fence(F, -hx, hy, -hx, -hy, type, step, skip, gates);
        }
        static void Industrial(Builder B, Frame F, Area A)
        {
            var r = B.r; double T = Data.areas["industrial"].lootTier; B.lootTier = T;
            B.Floor(F, 104, 92, "gravel"); B.Line(6, "concrete", F.At(52, 0), F.At(30, 0), F.At(27, 22), F.At(-40, 24));
            Perimeter(B, F, 50, 44, "po2", 3, new (double, double, double)[] { (50, 0, 4.5), (-50, r.Range(-20, 20), 4), (r.Range(-20, 20), 44, 4), (r.Range(-30, 10), -44, 3.5) }, 0.05);
            // Главный цех
            var H = F.Sub(-8, -12); const double w = 48, d = 30;
            B.House(H, w, d, "brick", new Sides { e = G(Gate(4, 5), Door(-9, 1.6)), w = G(Gate(-4, 5)), s = G(Door(-14, 1.7), Win(-6, 2.6), Win(2, 2.6), Door(10, 1.7), Win(17, 2.6)), n = G(Win(-16, 2.6), Win(-8, 2.6), Door(0, 1.7), Win(8, 2.6), Win(16, 2.6)) },
                new BOpt { h = 6.5, th = 0.45, roof = "saw", roofMat = "metal", floor = "shop", kind = "factory", dark = true });
            foreach (var x in new[] { -16, -8, 0, 8, 16 }) foreach (var y in new[] { -5, 5 }) B.Put(H, "column", x, y);
            var rowT = r.Shuffle(new[] { "lathe", "press", "lathe", "conveyor" });
            for (int i = 0; i < 5; i++) { B.Put(H, rowT[0] == "conveyor" ? "lathe" : rowT[0], -18 + i * 5.4, -11.5, r.Range(-0.05, 0.05)); if (r.Chance(0.8)) B.Put(H, rowT[1] == "conveyor" ? "press" : rowT[1], -13 + i * 5.4, 0.2, r.Range(-0.05, 0.05)); }
            B.Put(H, "furnace", -20.5, 6.5); B.Put(H, "ladle", -16.5, 9.5); B.Put(H, "crane", 0, 0); B.Put(H, "conveyor", -4, 9.5); B.Put(H, "forklift", 5, 9, r.F() * 6); B.Put(H, "spool", 9.5, -1.5);
            // Конторка мастера внутри цеха
            B.Wall(H, 14, -15, 14, -7, "plaster", G(Door(1.5), Win(-2.4, 1.4)), 2.8, 0.16, true); B.Wall(H, 24, -7, 14, -7, "plaster", G(Win(0, 1.8)), 2.8, 0.16, true);
            B.Put(H, "desk", 20.5, -11, 0.1); B.Cont(H, "safe", 23.2, -14.1, 0, T + 0.6); B.Cont(H, "archive", 17, -14.3, 0); B.Cont(H, "locker", 19.5, -14.5, 0);
            B.Cont(H, "toolbox", -22, -13.8, 0); B.Cont(H, "toolbox", 3.2, -14.3, 0); B.Cont(H, "locker", -23.4, -9, Q); B.Cont(H, "locker", -23.4, 11, Q); B.Cont(H, "woodbox", 12, 13.4, 0.2); B.Cont(H, "gear", 22.6, 13, 0.1); B.Cont(H, "toolbox", -2, 13.9, 0);
            foreach (var (x, y) in new (double, double)[] { (-15, -6), (0, 7), (13, 4), (19, -11) }) B.Light(H, x, y, 0xffd9a0, 3.6, 1, 14, r.Chance(0.3) ? 0.7 : 0);
            B.End(); A.marks.Add(H.At(18.5, -9)); A.marks.Add(H.At(-9, -7)); foreach (var (x, y) in new (double, double)[] { (0, 3), (-12, -3), (11, -2), (18, 9), (-20, 1) }) A.spots.Add(H.At(x, y));
            // Ремонтная мастерская и бытовка
            var M = F.Sub(24, 32);
            B.House(M, 22, 12, "silicate", new Sides { n = G(Gate(-5, 4.2), Door(5), Win(8.5, 1.6)), s = G(Win(0, 2), Win(6, 2)), w = G(Door(0)) }, new BOpt { h = 3.6, roof = "flat", roofMat = "tar", floor = "concrete", kind = "shop" });
            B.Wall(M, 2, -6, 2, 6, "plaster", G(Door(1)), 3, 0.16, true);
            string car = r.PickOf("uaz", "lada"); B.Put(M, car, -5, 0.6, Q + r.Range(-0.1, 0.1), V(1)); B.Cont(M, "toolbox", -9.8, -4.6, 0); B.Cont(M, "toolbox", -9.9, 4.9, 0); B.Cont(M, "medbox", 10.4, 0, Q); B.Cont(M, "locker", 4.2, 5.5, 0); B.Cont(M, "fridge", 9.8, 5.3, 0); B.Put(M, "table", 6.6, 1.2); B.Put(M, "bunk", 3.4, -4.6, Q);
            B.Light(M, -4, 0, 0xffe0b0, r: 12); B.End(); A.spots.Add(M.At(6, -1.5)); A.spots.Add(M.At(-7, -9)); A.marks.Add(M.At(5, 3));
            // Склад и двор
            var S = F.Sub(-32, 31);
            B.House(S, 26, 13, "metal", new Sides { n = G(Gate(4, 4.6), Door(-8, 1.6)), e = G(Door(0, 1.6)) }, new BOpt { h = 4.6, roof = "gable", roofMat = "metal", floor = "concrete", kind = "warehouse", dark = true });
            for (int i = 0; i < 4; i++) B.Put(S, "rack", -9.5 + i * 4.6, 5.2, 0);
            B.Put(S, "pallet", -4, 0.2); B.Put(S, "pallet", -2.4, 0.8, 0.3); B.Put(S, "milcrates", 7, 3);
            B.Cont(S, "woodbox", -12, -2, Q); B.Cont(S, "gear", -7, 0.5, 0.2); B.Cont(S, "woodbox", 11.2, 4.8, 0.3); B.Light(S, 0, 0, 0xcfe0ff, flick: 0.5); B.End(); A.spots.Add(S.At(2, 0)); A.marks.Add(S.At(-9, 2));
            B.Put(F, "chimney", 32, -30); B.Put(F, "vtank", 40, -22); B.Put(F, "vtank", 40, -34); B.Put(F, "trafo", 24, -36); B.Put(F, "ebox", 21, -36);
            for (int i = 0; i < 4; i++) B.Put(F, "cargo", r.Range(34, 44), 12 + i * 3.4 - (i > 1 ? 0 : 0.2), r.Range(-0.06, 0.06), V(r.Int(0, 4)));
            for (int i = -3; i < 4; i++) B.Put(F, "rails", -i * 12, -34, 0);
            B.Put(F, "cistern", -28, -34, 0); B.Put(F, "boxcar", -14, -34, 0, V(r.Int(0, 2))); if (r.Chance(0.6)) B.Put(F, "boxcar", 1.5, -34, 0, V(r.Int(0, 2)));
            B.Cont(F, "woodbox", -8, -31, 0.3); B.Cont(F, "gear", 8.5, -31.5, 0.1);
            for (int i = 0; i < 4; i++) B.Put(F, "heatpipe", -46 + i * 6, 12, 0);
            B.Put(F, "scrapheap", 40, 2); B.Put(F, "scrapheap", -44, 38); B.Put(F, "pipes", 8, 22, 0.2); B.Put(F, "truck", 12, 14, r.Range(-0.2, 0.2), V(1));
            for (int i = 0; i < 10; i++) { double px = r.Range(-46, 46), py = r.PickOf(20, 26, -40, 41); var q = F.At(px, py); if (B.Open(q.x, q.y, 1)) B.Put(F, "barrel", px, py, r.F() * 6, V(r.Int(0, 3))); }
            B.Put(F, "lamp", 47, -6); B.Put(F, "lamp", 20, 20); B.Put(F, "lamp", -22, 20); B.Light(F, 47, -5, 0xffc27a, 5.6, 1, 16);
            B.Put(F, "sign", 53, 6, Q, Txt("Завод «Вторая смена»")); B.Put(F, "booth", 47, 7); B.Put(F, "gatebar", 50, 0, Q);
            foreach (var (x, y) in new (double, double)[] { (-45, -24), (44, 38), (32, -14), (-47, 24) }) A.exits.Add(F.At(x, y));
            foreach (var (x, y) in new (double, double)[] { (38, 7), (22, 6), (-40, 20), (20, -20), (-2, 24) }) A.spots.Add(F.At(x, y));
        }

        /* ---------- Военные склады ---------- */
        static void Military(Builder B, Frame F, Area A)
        {
            var r = B.r; double T = Data.areas["military"].lootTier; B.lootTier = T;
            B.Floor(F, 112, 100, "milground"); B.Line(8, "concrete", F.At(56, 0), F.At(-40, 0)); B.Line(6, "concrete", F.At(-8, -38), F.At(-8, 38));
            Perimeter(B, F, 54, 48, "po2", 3, new (double, double, double)[] { (54, 0, 5), (r.Range(-30, 0), 48, 3), (-54, r.Range(-24, 24), 3), (r.Range(10, 40), -48, 3) }, 0);
            foreach (var (x, y) in new (double, double)[] { (50, 44), (-50, 44), (-50, -44), (50, -44) }) B.Put(F, "tower", x, y);
            // Арочные хранилища
            void Hang(double lx, double ly, string kind)
            {
                var S = F.Sub(lx, ly);
                B.House(S, 26, 12, "arch", new Sides { e = G(Gate(0, 4.6)), w = G(Door(0, 1.6)), n = G(Door(-4, 1.6)) }, new BOpt { h = 3.4, roof = "arch", roofMat = "metal", floor = "concrete", kind = "hangar", dark = true, th = 0.3 });
                for (int i = 0; i < 4; i++) { B.Put(S, "rack", -9.4 + i * 4.8, 4.9, 0); if (i != 1) B.Put(S, "rack", -9.4 + i * 4.8, -4.9, 0); if (r.Chance(0.7)) B.Put(S, "milcrates", -8 + i * 4.8, r.Range(-0.8, 0.8), r.Range(-0.2, 0.2)); }
                var list = kind == "guns" ? new[] { "weapon", "weapon", "ammo", "ammo" } : kind == "gear" ? new[] { "gear", "gear", "ammo", "medbox" } : new[] { "ammo", "ammo", "weapon", "gear" };
                double[] cx = { -11.6, 9.8, 3.2, -4.6 }, cy = { 2.6, -4.6, 3.2, 3.2 };
                for (int i = 0; i < 4; i++) if (r.Chance(0.85)) B.Cont(S, list[i], cx[i], cy[i], i == 0 ? Q : r.Range(-0.1, 0.1));
                B.Light(S, -5, 0, 0xe8f0ff, 3, 1, 12, r.Chance(0.4) ? 0.6 : 0); B.Light(S, 6, 0, 0xe8f0ff, 3, 1, 12); B.End();
                A.spots.Add(S.At(-6, 0.2)); A.spots.Add(S.At(6.6, 1.6)); A.spots.Add(S.At(15.5, 0)); A.marks.Add(S.At(0.5, 2));
            }
            var kinds = r.Shuffle(new[] { "guns", "gear", "ammo", "guns" });
            Hang(-32, 24, kinds[0]); Hang(-32, -24, kinds[1]); Hang(14, -34, kinds[2]);
            // Казарма
            var K = F.Sub(24, 28);
            B.House(K, 34, 13, "silicate", new Sides { n = G(Door(-13, 1.8), Win(-6, 1.5), Win(0, 1.5), Win(6, 1.5), Door(13, 1.8)), s = G(Win(-12, 1.5), Win(-4, 1.5), Win(4, 1.5), Win(12, 1.5)), w = G(Door(0, 1.6)) }, new BOpt { h = 3.2, roof = "flat", roofMat = "tar", floor = "tile", kind = "barracks" });
            B.Wall(K, -17, -2.4, 17, -2.4, "plaster", G(Door(-12), Door(-3), Door(6), Door(14)), 3, 0.16, true);
            foreach (var x in new[] { -8, 1, 10 }) B.Wall(K, x, -2.4, x, 6.5, "plaster", x == 1 ? G() : G(Door(1.6)), 3, 0.16, true);
            for (int i = 0; i < 3; i++) { B.Put(K, "bunk", -15.6 + i * 2.5, 5, Q); B.Put(K, "bunk", -6.6 + i * 2.6, 5, Q); }
            B.Put(K, "desk", 5, 2.6, 0.2); B.Put(K, "desk", 14.4, 3, 0); B.Cont(K, "locker", -16.5, 0.4, Q); B.Cont(K, "locker", -7.4, 0, Q); B.Cont(K, "safe", 16.2, 5.8, 0, T + 0.5); B.Cont(K, "archive", 12, 6, 0); B.Cont(K, "medbox", 3.4, 6.1, 0); B.Cont(K, "fridge", 8.6, 5.8, 0);
            B.Light(K, -12, 2, 0xffe6b8); B.Light(K, 13, 2, 0xffe6b8, flick: 0.4); B.End(); foreach (var (x, y) in new (double, double)[] { (-12, 1.6), (6, 0.6), (13, 0), (0, -4.4) }) A.spots.Add(K.At(x, y)); A.marks.Add(K.At(13, 1.2)); A.marks.Add(K.At(7.6, 2));
            // Двор
            B.Put(F, "radome", 40, -30); B.Put(F, "heli", -10, 34, r.Range(-0.5, 0.5)); B.Put(F, "btr", 0, -11, r.Range(-0.3, 0.3)); B.Put(F, "truck", 30, 11.6, Math.PI, V(0)); if (r.Chance(0.7)) B.Put(F, "btr", -46, 6, Q + 0.1);
            B.Put(F, "rocket", 10, 11.5, 0.1); B.Put(F, "uaz", 24, -12, r.Range(-0.3, 0.3), V(0)); B.Put(F, "booth", 50, 7.4); B.Put(F, "gatebar", 54, 0, Q); B.Put(F, "sign", 58, 7, Q, Txt("Стой! Стреляют"));
            foreach (var (x, y, a) in new (double, double, double)[] { (46, 5, Q), (46, -5, Q), (34, 4, 0.1), (-16, 6, Q), (-16, -7, Q), (6, 6.4, 0), (36, -7, 0.2) }) B.Put(F, "sandbags", x, y, a);
            foreach (var (x, y) in new (double, double)[] { (62, 3), (62, -4), (60, -8) }) B.Put(F, "hedgehog", x, y, r.F() * 3);
            foreach (var (x, y) in new (double, double)[] { (44, 10), (-12, 12), (-12, -14), (26, 18) }) { B.Put(F, "lamp", x, y); B.Light(F, x, y, 0xfff0c8, 5.6, 1, 15); }
            for (int i = 0; i < 5; i++) { double px = r.Range(-20, 34), py = r.PickOf(14, -16) + r.Range(-1, 1); B.Put(F, "milcrates", px, py, r.F()); }
            B.Cont(F, "ammo", 40, 4.6, 0.2); B.Cont(F, "weapon", -5, 31, r.F(), T + 0.3);
            foreach (var (x, y) in new (double, double)[] { (-48, -36), (46, 38), (-14, -40), (-48, 38) }) A.exits.Add(F.At(x, y));
            foreach (var (x, y) in new (double, double)[] { (44, 0), (20, 0), (-10, 0), (-38, 0), (0, 22), (34, -20) }) A.spots.Add(F.At(x, y));
        }

        /* ---------- Лаборатория ---------- */
        static void Lab(Builder B, Frame F, Area A)
        {
            var r = B.r; double T = Data.areas["lab"].lootTier; const double D = 1.7; B.lootTier = T;
            void W(double x1, double y1, double x2, double y2, params Gap[] g) => B.Wall(F, x1, y1, x2, y2, "lab", g, 3.2, 0.24, true);
            B.Floor(F, 84, 74, "concrete");
            B.House(F, 60, 48, "concrete", new Sides { e = G(Door(0, 2.4)), w = G(Door(r.PickOf(-11.7, 11.7), 1.7)), s = G(Door(15.9, 1.6)) }, new BOpt { h = 3.6, roof = "flat", roofMat = "concrete", floor = "lab", kind = "lab", dark = true, th = 0.5 });
            // Зал установки, вокруг кольцевой коридор
            W(-11, -9, 11, -9, Door(r.Range(-6, 6), 2.2)); W(11, 9, -11, 9, Door(r.Range(-6, 6), 2.2), Win(r.PickOf(-9, 9), 1.6));
            W(-11, 9, -11, -9, Win(-5, 1.8), Win(5, 1.8)); W(11, -9, 11, 9, Door(0, 2.4), Win(6, 1.8));
            B.Put(F, "reactor", 0, 0); foreach (var (x, y, a) in new (double, double, double)[] { (-8.6, -5.5, Q), (-8.6, 3.5, Q), (7.6, -7, 0), (5.5, 7.4, Math.PI) }) B.Put(F, "console", x, y, a);
            B.Cont(F, "science", -5.5, -8.2, 0, 5); B.Cont(F, "safe", 10, 8, 0, 5);
            B.Light(F, 0, 0, 0x7fe8ff, 3.4, 2.2, 17, 0.25);
            // Комнаты: верхний и нижний ряд, боковые секции
            double[][] rows = { new double[] { -24, -13 }, new double[] { 13, 24 } }; double[] xs = { -30, -17, -5.5, 5.5, 17, 30 }; var rooms = new List<(double x0, double x1, double y0, double y1, int k)>();
            var mid = new[] { 1, 2, 3 }.Select(i => Door((xs[i] + xs[i + 1]) / 2, D)).ToArray();
            W(-30, -13, 30, -13, mid); W(-30, 13, 30, 13, mid);
            for (int k = 0; k < 2; k++)
            {
                double y0 = rows[k][0], y1 = rows[k][1];
                for (int i = 1; i < 5; i++) W(xs[i], y0, xs[i], y1, i == 1 || i == 4 ? G(Door(0, D)) : r.Chance(0.4) ? G(Door(r.Range(-2, 2), D)) : G());
                for (int i = 0; i < 5; i++) rooms.Add((xs[i], xs[i + 1], y0, y1, k));
            }
            W(-15, 13, -15, -13, Door(-6.5, D), Door(6.5, D)); W(15, -13, 15, 13, Door(0, 2.4), Door(-9, D), Door(9, D));
            W(-30, 0, -15, 0, Door(r.Range(-3, 3), D)); W(15, -4.5, 30, -4.5); W(15, 4.5, 30, 4.5);
            rooms.Add((-30, -15, -13, 0, 2)); rooms.Add((-30, -15, 0, 13, 2)); rooms.Add((15, 30, -13, -4.5, 2)); rooms.Add((15, 30, 4.5, 13, 2));
            var types = r.Shuffle(new[] { "archive", "samples", "samples", "server", "med", "control", "storage", "dorm", "archive", "chem", "chem", "storage", "med", "control" });
            for (int qi = 0; qi < rooms.Count; qi++)
            {
                var q = rooms[qi]; double cx = (q.x0 + q.x1) / 2, cy = (q.y0 + q.y1) / 2, w = q.x1 - q.x0, d = q.y1 - q.y0, back = q.k == 0 ? -d / 2 + 0.7 : d / 2 - 0.7, sx = q.k == 2 ? Math.Sign(cx) * (w / 2 - 0.8) : 0; var L = F.Sub(cx, cy); string t = types[qi]; bool side = q.k == 2;
                (double x, double y, double a) Far(double o) => side ? (sx, o, Q) : (o, back, 0); // точка у дальней от входа стены
                void P2(string type, (double x, double y, double a) p) => B.Put(L, type, p.x, p.y, p.a);
                void C(string type, (double x, double y, double a) p) => B.Cont(L, type, p.x, p.y, p.a);
                (double, double, double) Rot((double x, double y, double a) p, double a) => (p.x, p.y, a);
                if (t == "samples") { for (int j = -1; j <= 1; j++) P2("vat", Rot(Far(j * 2.2), 0)); C("science", Far(-(side ? 3 : 4))); }
                else if (t == "archive") { P2("desk", (0, 0.4, r.Range(-0.2, 0.2))); C("archive", Far(-2)); C("archive", Far(-0.8)); if (r.Chance(0.5)) C("safe", Far(2.4)); }
                else if (t == "server") { for (int j = -2; j <= 2; j++) P2("server", Rot(Far(j * 1.1), side ? Q : 0)); C("toolbox", Far(side ? 3.4 : 3.1)); }
                else if (t == "med") { P2("gurney", (-1.6, 0, 0.1)); P2("gurney", (1.6, 0.2, -0.1)); C("medbox", Far(-2)); C("science", Far(1.6)); }
                else if (t == "control") { P2("console", Far(-1.4)); P2("console", Far(1.4)); C("locker", Far(side ? 3.3 : 3.1)); }
                else if (t == "dorm") { P2("bunk", Far(-2.4)); P2("bunk", Far(0.4)); C("locker", Far(side ? 3.3 : 3)); C("fridge", Far(-(side ? 3.4 : 4.2))); }
                else if (t == "chem") { P2("labtable", (-1.5, 0, 0)); P2("labtable", (1.5, 0, 0)); C("science", Far(-1.8)); if (r.Chance(0.6)) C("medbox", Far(1)); }
                else { P2("milcrates", Far(-2)); P2("barrel", (1.6, 0.4, 0)); C("gear", Far(0.6)); C("weapon", Far(side ? 3 : 3.2)); }
                if (r.Chance(0.75)) { int col = r.PickOf(0xff4a30, 0xdff2ff, 0xdff2ff, 0xffd9a0); B.Light(L, 0, 0, col, 2.9, 1, 10, r.Chance(0.35) ? 0.8 : 0); }
                double ax = r.Range(-1, 1); A.spots.Add(L.At(ax, side ? r.Range(-1, 1) : 0)); if (t != "dorm") A.marks.Add(L.At(side ? 0 : 2.8, q.k == 0 ? 2 : -2));
            }
            foreach (var (x, y) in new (double, double)[] { (13, -11), (-13, 11), (13, 11), (-13, -11) }) B.Light(F, x, y, 0xff3a20, 3, 0.9, 10);
            B.End(); foreach (var (x, y) in new (double, double)[] { (13, 0), (-13, 0), (0, 11), (0, -11), (7, 3), (25, 0) }) A.spots.Add(F.At(x, y));
            // Снаружи
            Perimeter(B, F, 41, 36, "po2", 3, new (double, double, double)[] { (41, 0, 5), (-41, r.Range(-15, 15), 3.5), (r.Range(-20, 20), 36, 3.5) }, 0.08);
            foreach (var (x, y) in new (double, double)[] { (-35, -20), (-35, 12), (36, -22) }) B.Put(F, "vent", x, y);
            B.Put(F, "trafo", 35, 22); B.Put(F, "trafo", 35, 26.5); B.Put(F, "booth", 38, 6); B.Put(F, "sandbags", 35, -4, Q); B.Put(F, "sandbags", 35, 4, Q); B.Put(F, "spool", -34, 28); B.Put(F, "lamp", 37, -7); B.Light(F, 37, -7, 0xdff2ff, 5.6, 1, 16);
            B.Put(F, "sign", 46, 6, Q, Txt("НИИ «Повтор» корпус Х-20")); B.Put(F, "uaz", 36, 14, 0.3, V(2));
            foreach (var (x, y) in new (double, double)[] { (-36, 30), (36, -31), (-36, -31) }) A.exits.Add(F.At(x, y)); foreach (var (x, y) in new (double, double)[] { (36, 0), (-36, 0), (0, 31) }) A.spots.Add(F.At(x, y));
        }
        static double AreaR(string key) => key == "village" ? 60 : key == "industrial" ? 62 : key == "military" ? 66 : 52;
        static void BuildArea(string key, Builder B, Frame F, Area A) { if (key == "village") Village(B, F, A); else if (key == "industrial") Industrial(B, F, A); else if (key == "military") Military(B, F, A); else Lab(B, F, A); }

        /* ---------- Случайные места между областями ---------- */
        static readonly (string k, double r, Action<Builder, Frame> f)[] WILD =
        {
            ("gas", 11, (B, F) => { B.Floor(F, 18, 13, "concrete"); B.Put(F, "canopy", 0, 1); B.Put(F, "pump", -2.4, 1); B.Put(F, "pump", 2.4, 1); B.Put(F, "kiosk", 0, -4.6); B.Put(F, "lada", 5.5, 1.5, Q + 0.2, V(2)); B.Cont(F, "fridge", 1.9, -4.4); B.Cont(F, "toolbox", -2.2, -4.4); }),
            ("garages", 12, (B, F) => { B.Floor(F, 22, 16, "gravel"); for (int i = 0; i < 5; i++) if (B.r.Chance(0.8)) B.Put(F, "garage", -8 + i * 4, -4, 0, V(B.r.Int(0, 3))); B.Cont(F, "toolbox", -6, 1.6, 0.2); B.Cont(F, "woodbox", 5, 1.4, -0.3); B.Put(F, "lada", 1, 4, 0.4, V(3)); B.Put(F, "scrapheap", 9, 4); }),
            ("playground", 11, (B, F) => { B.Floor(F, 16, 15, "sand"); B.Put(F, "rocketplay", -4, -3); B.Put(F, "slide", 3, -3, 0.4); B.Put(F, "swing", 0, 4); B.Put(F, "bench", 6, 3, Q); B.Cont(F, "woodbox", -5.6, 3, 0.4); }),
            ("hut", 10, (B, F) => Izba(B, F, 2)),
            ("wagons", 13, (B, F) => { B.Put(F, "rails", -6, 0); B.Put(F, "rails", 6, 0); B.Put(F, "boxcar", -5, 0, 0.02, V(1)); B.Put(F, "cistern", 7, 0.3, 0.1); B.Cont(F, "woodbox", -4, 3, 0.2); B.Cont(F, "gear", 3, 3.2, 0.5); }),
            ("watertower", 8, (B, F) => { B.Put(F, "watertower", 0, 0); B.Cont(F, "toolbox", 2.8, 0.6, 1); B.Put(F, "pipes", -4, 2, 0.5); }),
            ("busstop", 9, (B, F) => { B.Floor(F, 10, 6, "concrete"); B.Put(F, "busstop", 0, -0.4); B.Put(F, "bench", 0, -0.4); B.Cont(F, "woodbox", 3.6, -0.6, 0.2); for (int i = 0; i < 4; i++) B.Npc(F, "neighbor", -1.6 + i * 1.1, 1.4, 8, true, F.rot + Q); }),
            ("stele", 9, (B, F) => { B.Floor(F, 12, 7, "concrete"); B.Put(F, "stele", 0, -1, 0, Txt("СВЕРДЛОВСК-20")); B.Put(F, "bush", -4.5, 0); B.Put(F, "bush", 4.5, 0.4); B.Cont(F, "chest", 1, 2.2, 0.4, 2.2); }),
            ("farm", 13, (B, F) => { B.Put(F, "hay", -5, -3); B.Put(F, "hay", -1.5, -4); B.Put(F, "tractor", 4, 0, 0.5); B.Put(F, "woodpile", -5, 3, 0.2); B.Cont(F, "woodbox", 0, 2, 0.3); B.Npc(F, "hog", 1, -1); if (B.r.Chance(0.5)) B.Npc(F, "hog", 6, 4); }),
        };
        static readonly (string k, string name, double r, Action<Builder, Frame> f)[] EVENTS =
        {
            ("camp", "Костёр «Вторчермета»", 11, (B, F) => { B.Put(F, "fire", 0, 0); B.Light(F, 0, 0, 0xff8a3a, 0.8, 1.7, 12, 0.35); B.Put(F, "tent", -4.4, 2, 0.4); B.Put(F, "tent", 4, 3, -0.5); B.Put(F, "log", 0, -2.3); B.Cont(F, "gear", -3, -2.8, 0.4, 2.2); B.Cont(F, "ammo", 3.4, -1.6, 0.1, 2); foreach (var (x, y) in new (double, double)[] { (1.6, 1.2), (-1.8, 0.6), (0.4, 2.2) }) B.Npc(F, "scrapper", x, y, 4); B.Npc(F, "brigadier", -2, 3.6, 7); }),
            ("convoy", "Застрявший караул", 13, (B, F) => { B.Put(F, "truck", 0, 0, 0.3, V(0)); B.Put(F, "uaz", 7, 2.4, -0.3, V(0)); B.Put(F, "sandbags", -4, 4, 0.3); B.Cont(F, "weapon", -4.6, -1, 0.3, 3.3); B.Cont(F, "ammo", -3.2, 1.8, 0, 3); foreach (var (x, y) in new (double, double)[] { (-6, 5), (3, 5) }) B.Npc(F, "sentry", x, y, 5); B.Npc(F, "sergeant", 0, 4, 6); for (int i = 0; i < 4; i++) B.Npc(F, "dog", 16 + i, -6 + i, 14); }),
            ("wreck", "Упавший Ми-8", 14, (B, F) => { B.Blob(F.x, F.y, 8, "burnt"); B.Put(F, "heli", 0, 0, 0.2, new Prop { wreck = true }); B.Cont(F, "weapon", 3, 3, 0.7, 3.6); B.Cont(F, "gear", -4, 3, 0.2, 3.4); B.Cont(F, "medbox", -1, -3, 0.1, 3); foreach (var (x, y) in new (double, double)[] { (5, 5), (-6, 4), (2, -5) }) B.Npc(F, "merc", x, y, 8); }),
            ("den", "Собачья яма", 10, (B, F) => { B.Blob(F.x, F.y, 5, "mud"); B.Put(F, "bigrock", -3, -2); B.Put(F, "log", 2, -3, 0.5); B.Put(F, "dead", 4, 2); B.Cont(F, "chest", -1, 1, 0.8, 2.4); for (int i = 0; i < 6; i++) B.Npc(F, "dog", Math.Cos(i) * 3, Math.Sin(i) * 3, 10); }),
            ("shift", "Огневые работы", 12, (B, F) => { for (int i = 0; i < 3; i++) B.Put(F, "heatpipe", -6 + i * 6, 0); B.Put(F, "spool", 3, 3); B.Cont(F, "toolbox", -3, 2.4, 0.2, 3); B.Cont(F, "toolbox", 5, -2.6, 0.2, 3); B.Npc(F, "welder", -2, -2.6, 5); B.Npc(F, "welder", 4, 3.8, 5); B.Light(F, -2, -1.6, 0x9fd0ff, 1.2, 1.6, 9, 0.95); }),
        };
        static readonly string[] ANOM = { "steam", "volt", "plumb", "groove" };

        static void AnomalyField(Builder B, double x, double y, int n, double tier)
        {
            var r = B.r; string kind = r.PickOf(ANOM); var F = new Frame(x, y);
            B.Blob(x, y, 6, kind == "volt" ? "burnt" : "pale");
            for (int i = 0; i < n; i++)
            {
                double a = (double)i / n * U.TAU + r.Range(-0.3, 0.3), R = r.Range(2.6, 5); var p = F.At(Math.Cos(a) * R, Math.Sin(a) * R);
                B.anoms.Add(new Anom { kind = r.Chance(0.75) ? kind : r.PickOf(ANOM), x = p.x, y = p.y, r = r.Range(1.3, 1.9) });
            }
            B.arts.Add(new ArtSpec { x = x, y = y, tier = U.Clamp(U.Round(tier + r.Range(-0.8, 0.9)), 1, 5) }); B.Mark(x, y, 7);
        }

        /* ---------- Общие части карты ---------- */
        static void MakeRoad(Builder B, Pt a, Pt b, double w, string mat, double wob)
        {
            var r = B.r; int n = Math.Max(3, U.Round(U.Dist(a, b) / 22)); double nx = -(b.y - a.y), ny = b.x - a.x, L = U.Hypot(nx, ny), ph = r.F() * 9; var pts = new List<Pt>();
            for (int i = 0; i <= n; i++) { double t = (double)i / n, k = Math.Sin(t * Math.PI) * Math.Sin(t * 5 + ph) * wob; pts.Add(new Pt(U.Lerp(a.x, b.x, t) + nx / L * k, U.Lerp(a.y, b.y, t) + ny / L * k)); }
            B.roads.Add(new Road { pts = pts, w = w, mat = mat });
            for (int i = 0; i < n; i++) for (double t = 0; t < 1; t += 0.12) B.Mark(U.Lerp(pts[i].x, pts[i + 1].x, t), U.Lerp(pts[i].y, pts[i + 1].y, t), w / 2 + 0.6);
        }
        static Pt FindOpen(Builder B, double R)
        {
            var r = B.r; double S = B.size;
            for (int i = 0; i < 90; i++) { double x = r.Range(R + 14, S - R - 14), y = r.Range(R + 14, S - R - 14); if (B.Open(x, y, R) && !B.areas.Any(A => U.Dist(x, y, A.x, A.y) < A.r + R)) return new Pt(x, y); }
            return null;
        }
        /// <summary>Лес: густота по шуму, березняки и ельники пятнами, потом кусты и камни.</summary>
        static void Forest(Builder B, Noise noise, int trees, int small)
        {
            var r = B.r; double S = B.size;
            for (int i = 0; i < trees; i++)
            {
                double x = r.Range(3, S - 3), y = r.Range(3, S - 3), n = noise.At(x / 46, y / 46); bool border = Math.Min(Math.Min(x, y), Math.Min(S - x, S - y)) < 13;
                if (!border && r.F() > (n - 0.34) * 2.1) continue;
                if (!B.Open(x, y, border ? 0.8 : 1.5)) continue;
                double sp = noise.At(x / 60 + 40, y / 60 + 90); string t = r.Chance(0.05) ? "dead" : sp > 0.54 ? "birch" : sp > 0.4 ? (r.Chance(0.5) ? "pine" : "birch") : "spruce";
                double a = r.F() * U.TAU; B.Put(new Frame(x, y, a), t, 0, 0, 0, new Prop { s = r.Range(0.75, 1.25), v = r.Int(0, 2) });
            }
            var W = new[] { ("bush", 6.0), ("fern", 5.0), ("rock", 1.6), ("stump", 1.0), ("log", 0.8), ("bigrock", 0.5) };
            for (int i = 0; i < small; i++) { double x = r.Range(6, S - 6), y = r.Range(6, S - 6); if (!B.Open(x, y, 0.7)) continue; string t = r.Weighted(W); double a = r.F() * U.TAU; B.Put(new Frame(x, y, a), t, 0, 0, 0, new Prop { s = r.Range(0.7, 1.3), v = r.Int(0, 2) }); }
        }
        static Pt Snap(Space space, Pt p) { if (space.Free(p.x, p.y, 0.45)) return new Pt(p.x, p.y); int i = space.NearestFree(p.x, p.y, 12); return i < 0 ? p : space.CellPt(i); }
        static MapData Pack(Builder B, int seed) => new MapData { seed = seed, size = B.size, areas = B.areas, props = B.props, walls = B.walls, buildings = B.buildings, paint = B.paint, roads = B.roads, conts = B.conts, spawns = B.spawns, lights = B.lights, anoms = B.anoms, arts = B.arts, exits = B.exits, sites = B.sites, space = B.space };
        static readonly (string, double)[] WEATHER = { ("overcast", 4), ("fog", 2.4), ("rain", 2.4), ("sunset", 2.4), ("night", 1.8) };

        /// <summary>Карта рейда. seed полностью определяет результат.</summary>
        public static MapData GenerateRaid(int seed)
        {
            var r = new Rng(unchecked((uint)seed)); const double S = RAID_SIZE; var B = new Builder(S, r); var noise = new Noise(seed & 0xffff);
            double hx = S / 2 + r.Range(-22, 22); var hub = new Pt(hx, S / 2 + r.Range(-22, 22));
            var keys = r.Shuffle(Data.areaKeys); string infected = r.Pick(keys);
            // Четыре области в четырёх четвертях карты
            for (int i = 0; i < 4; i++)
            {
                string key = keys[i]; double R = AreaR(key), m = R + 22; bool qx = i % 2 == 1, qy = i >> 1 == 1;
                double x = qx ? r.Range(S / 2 + R + 14, S - m) : r.Range(m, S / 2 - R - 14), y = qy ? r.Range(S / 2 + R + 14, S - m) : r.Range(m, S / 2 - R - 14);
                double rot = Math.Floor(Math.Atan2(hub.y - y, hub.x - x) / Q + 0.5) * Q + r.Range(-0.12, 0.12); var F = new Frame(x, y, rot);
                var A = new Area { key = key, x = x, y = y, r = R, rot = rot, infected = key == infected };
                B.areas.Add(A); B.area = key; BuildArea(key, B, F, A);
                B.Mark(x, y, key == "village" ? 22 : R * 0.62); A.gate = F.At(R - (key == "lab" ? 8 : 4), 0);
                var g = r.Pick(Data.garrisons[key]); A.garrison = g.name;
                foreach (var (type, n) in g.groups) for (int k = 0, c = Math.Max(1, U.Round(n * r.Range(0.8, 1.15))); k < c; k++) { var p = r.Pick(A.spots); double px = p.x + r.Range(-1.5, 1.5), py = p.y + r.Range(-1.5, 1.5); B.spawns.Add(new Spawn { type = type, x = px, y = py, roam = type == "commandant" ? 6 : r.Range(6, 16), area = key }); }
                if (key == "lab" || (key == "industrial" && r.Chance(0.5))) { var p = r.Pick(A.spots.Skip(A.spots.Count - 3).ToList()); B.anoms.Add(new Anom { kind = r.PickOf(ANOM), x = p.x + 3, y = p.y + 3, r = 1.5 }); }
                B.area = null;
            }
            // Дороги: от центра к воротам каждой области, тропы между соседними областями, выезд к краю карты
            foreach (var A in B.areas) MakeRoad(B, hub, A.gate, 5.4, "asphalt", 9);
            double e1 = hub.x + r.Range(-20, 20), e2 = hub.x + r.Range(-20, 20); MakeRoad(B, hub, r.PickOf(new Pt(e1, 2), new Pt(e2, S - 2)), 5.4, "asphalt", 7);
            foreach (var (a, b) in new[] { (0, 1), (1, 3), (3, 2), (2, 0) }) if (r.Chance(0.75)) { Pt p = r.Pick(B.areas[a].exits), q = r.Pick(B.areas[b].exits); MakeRoad(B, p, q, 2.4, "dirt", 12); }
            B.Blob(hub.x, hub.y, 8, "asphalt"); B.Put(new Frame(hub.x + 8, hub.y + 8, 0.6), "sign", 0, 0, 0, Txt("Свердловск-20"));

            // События и случайные места
            B.lootTier = 1.7;
            foreach (var e in r.Shuffle(EVENTS).Take(4)) { var p = FindOpen(B, e.r); if (p == null) continue; e.f(B, new Frame(p.x, p.y, r.F() * U.TAU)); B.Mark(p.x, p.y, e.r * 0.6); B.sites.Add(new Site { kind = e.k, name = e.name, x = p.x, y = p.y, r = e.r }); }
            var wild = r.Shuffle(WILD.Select(w => w.k).Concat(new[] { "hut", "busstop" }));
            foreach (var k in wild) { var w = WILD.First(q => q.k == k); var p = FindOpen(B, w.r); if (p == null) continue; w.f(B, new Frame(p.x, p.y, r.F() * U.TAU)); B.End(); B.Mark(p.x, p.y, w.r * 0.55); B.sites.Add(new Site { kind = k, x = p.x, y = p.y, small = true, r = w.r }); }
            for (int i = 0, n = r.Int(5, 7); i < n; i++) { var p = FindOpen(B, 8); if (p != null) { int c = r.Int(3, 6); AnomalyField(B, p.x, p.y, c, r.Range(1.4, 3.6)); } }
            for (int i = 0; i < 3; i++) { var p = FindOpen(B, 9); if (p != null) Pond(B, p, r.Range(3.5, 6.5)); }
            foreach (var f in new[] { 0.18, 0.5, 0.82 }) { double y = S * f + r.Range(-10, 10); for (int i = 0; i < 6; i++) { double x = 40 + i * 80 + r.Range(-6, 6); if (f == 0.5 && B.Open(x, y, 3)) B.Put(new Frame(x, y), "pylon"); } }
            // Бродячие
            var ROAM = new[] { ("dog", 5.0), ("neighbor", 3.0), ("scrapper", 3.0), ("hog", 1.5), ("draft", 0.6) };
            for (int i = 0; i < 9; i++) { var p = FindOpen(B, 3); if (p == null) continue; string t = r.Weighted(ROAM); for (int k = 0, n = t == "dog" ? r.Int(2, 4) : r.Int(1, 2); k < n; k++) B.spawns.Add(new Spawn { type = t, x = p.x + k, y = p.y + k * 0.7, roam = 22 }); }
            for (int i = 0; i < 10; i++) { var p = FindOpen(B, 3); if (p != null) { double a = r.F() * 6; B.Cont(new Frame(p.x, p.y, a), r.PickOf("woodbox", "woodbox", "chest", "ammo", "toolbox"), 0, 0); } }

            Forest(B, noise, 9000, 1500);
            B.space.BuildNav();
            // Выходы: по одному на область, один без рюкзака, один без брони (заражённая область для него исключена)
            foreach (var A in B.areas) { var p = Snap(B.space, r.Pick(A.exits)); B.exits.Add(new Exit { area = A.key, name = ExitName(A.key), x = p.x, y = p.y, infected = A.infected }); }
            var noArmor = r.Pick(B.exits.Where(e => !e.infected).ToList()); noArmor.rule = "noarmor"; r.Pick(B.exits.Where(e => e != noArmor).ToList()).rule = "nopack";
            // Точка входа: край карты, как можно дальше от областей
            Pt start = FindStart(B, 70, 30, 16);
            foreach (var s in B.spawns) { var p = Snap(B.space, s); s.x = p.x; s.y = p.y; }
            foreach (var A in B.areas) A.marks = A.marks.Select(p => Snap(B.space, p)).ToList();
            var map = Pack(B, seed); map.weather = r.Weighted(WEATHER); map.start = start; map.hub = hub; map.infected = infected; return map.Raise();
        }
        static string ExitName(string key) => key == "village" ? "Окно у околицы" : key == "industrial" ? "Окно за цехом" : key == "military" ? "Окно у ограждения" : "Окно вентиляции";
        static void Pond(Builder B, Pt p, double R) { B.props.Add(new Prop { t = "pond", x = p.x, y = p.y, s = R }); B.space.Add(Col.Circle(p.x, p.y, R * 0.86, 0.1)); B.Blob(p.x, p.y, R + 2, "mud"); B.Mark(p.x, p.y, R + 1); }
        static Pt FindStart(Builder B, int tries, double edge, double inset)
        {
            var r = B.r; double S = B.size, best = -1; Pt start = null;
            for (int i = 0; i < tries; i++)
            {
                int side = r.Int(0, 3); double t = r.Range(edge, S - edge); var p = side == 0 ? new Pt(t, inset) : side == 1 ? new Pt(t, S - inset) : side == 2 ? new Pt(inset, t) : new Pt(S - inset, t);
                double d = double.PositiveInfinity; foreach (var A in B.areas) d = Math.Min(d, U.Dist(p, A) - A.r); foreach (var s in B.spawns) d = Math.Min(d, U.Dist(p, s) + 8); d += r.Range(0, 14);
                if (d > best && B.space.Free(p.x, p.y, 0.6)) { best = d; start = p; }
            }
            return start == null ? null : Snap(B.space, start);
        }

        /* ---------- Бар «Дублёр» ---------- */
        public static MapData GenerateBar()
        {
            var B = new Builder(60, new Rng(20)); var F = new Frame(30, 30);
            B.House(F, 30, 20, "bar", new Sides(), new BOpt { h = 3.4, roof = "none", floor = "barfloor", kind = "bar", th = 0.4 });
            B.Wall(F, -15, -4.2, -8.6, -4.2, "bar", G(Door(1.8, 1.7)), 3.4, 0.3, true);
            B.Wall(F, 7.4, 10, 7.4, 3.4, "bar", null, 3.4, 0.3, true);
            // Буфет Любы
            B.Put(F, "counter", -5.4, -5.6); B.Put(F, "counter", -2.4, -5.6); B.Put(F, "counter", -7.2, -7.4, Q, new Prop()); B.Put(F, "bottles", -4.4, -9.5); B.Put(F, "bottles", -1.1, -9.5); B.Put(F, "tv", -7.4, -9.3, 0.3);
            // Оружие: Рая
            B.Put(F, "counter", 6.2, -5.8); B.Put(F, "counter", 9.2, -5.8); B.Put(F, "gunwall", 7.6, -9.75); B.Cont(F, "weapon", 11.6, -9.2, 0); B.Cont(F, "ammo", 4.2, -9.2, 0); B.Put(F, "milcrates", 13.6, -8.8, Q);
            // Завхоз
            B.Put(F, "counter", 10.8, 3.8, Q); B.Put(F, "counter", 10.8, 6.8, Q); B.Put(F, "shelfgear", 14.5, 3.2, Q); B.Put(F, "shelfgear", 14.5, 6.4, Q); B.Put(F, "mannequin", 13.6, 9, -2.2, new Prop { outfit = "science", tier = 1 }); B.Put(F, "mannequin", 9.6, 9.2, -1.8, new Prop { outfit = "combat", tier = 2 });
            // Верстак, схрон, радиоточка, выход
            B.Put(F, "workbench", -12, 9.2, Math.PI); B.Put(F, "toolwall", -12, 9.8, Math.PI, new Prop { ghost = true }); B.Put(F, "stash", -14.4, 2.6, -Q); B.Put(F, "wardrobe", -14.44, -1.3, -Q); B.Put(F, "radioset", 2, -9.2); B.Put(F, "hermo", 2.2, 9.75, Math.PI);
            B.Put(F, "bunk", -14, -8.8, 0); B.Put(F, "bunk", -14, -6, 0); B.Put(F, "rug", -11, -7.4, 0);
            foreach (var (x, y) in new[] { (-5.4, 0.4), (-1.0, 2.6), (3.6, -0.6), (-6.4, 5.6) }) { B.Put(F, "bartable", x, y); for (int i = 0; i < 3; i++) { double a = i * 2.1 + x; B.Put(F, "stool", x + Math.Cos(a) * 0.95, y + Math.Sin(a) * 0.95, a); } }
            B.Put(F, "sofa", -2.2, 9.2, Math.PI); B.Put(F, "piano", 6.7, 8.4, Q); foreach (var (x, y) in new[] { (1.2, -3.6), (1.2, 4.4), (-9.0, 2.8) }) B.Put(F, "column", x, y, 0, V(9));
            B.Put(F, "garland", -3, -2.4, 0); foreach (var (x, y, a, v) in new[] { (-10.5, -9.78, 0.0, 0), (4, -9.78, 0, 1), (-14.78, 6.8, -Q, 2), (14.78, -3, Q, 3), (-6, 9.78, Math.PI, 1) }) B.Put(F, "poster", x, y, a, V(v));
            foreach (var (x, y, c, i) in new[] { (-4.0, -6.6, 0xffb060, 1.3), (7.6, -7.2, 0xffe2b0, 1.3), (12.6, 5, 0xffe2b0, 1.2), (-12, 7.8, 0xfff0d0, 1.3), (-1, 1.4, 0xffa050, 1.4), (2.2, 8, 0xff5030, 0.9), (-12.6, -7, 0xffb878, 0.8), (-12.1, -1.2, 0xffe2b0, 1.1) }) B.Light(F, x, y, c, 2.7, i, 12);
            B.End(); B.space.BuildNav();
            Act A(string kind, double x, double y, string label, string id = null, int i = 0, Folk npc = null, (double x, double y)? look = null) { var p = F.At(x, y); return new Act { kind = kind, x = p.x, y = p.y, label = label, id = id, i = i, npc = npc, look = look is { } q ? F.At(q.x, q.y) : null }; }
            Folk N(string outfit, double x, double y, double face, bool sit = false) { var p = F.At(x, y); return new Folk { outfit = outfit, x = p.x, y = p.y, face = face, sit = sit }; }
            var map = Pack(B, 20); map.kind = "bar"; map.weather = "bar"; map.start = F.At(2.2, 6.4); map.startYaw = -Q; map.hub = map.start;
            map.act = new List<Act>
            {
                A("trader", -4, -4.6, "Люба: расходники", "luba", 0, N("luba", -4, -7, Q)), A("trader", 7.7, -4.8, "Рая: оружие", "raya", 0, N("raya", 7.7, -7.2, Q)), A("trader", 9.8, 5.2, "Завхоз: снаряжение", "zavhoz", 0, N("zavhoz", 12.3, 5.3, Math.PI)),
                A("bench", -12, 7.8, "Верстак", look: (-12, 9.2)), A("stash", -13.2, 2.6, "Схрон", look: (-14.4, 2.6)), A("wardrobe", -13.2, -1.3, "Гардероб: комплекты", look: (-14.4, -1.3)), A("radio", 2, -7.8, "Радиоточка: наряды", look: (2, -9.2)), A("exit", 2.2, 8.4, "Гермодверь: в рейд", look: (2.2, 9.75)),
                A("patron", -6.4, 0.7, "Поговорить", null, 0, N("patron1", -6.4, 0.7, 0, true)), A("patron", -0.4, 3.4, "Поговорить", null, 1, N("patron2", -0.3, 3.5, -2.2, true)), A("patron", 4.5, -0.9, "Поговорить", null, 2, N("patron3", 4.5, -0.9, 2.8, true)),
            };
            return map;
        }

        /// <summary>Отдельная карта на одну деревню: первый кусок игры на Unity. Враги одного типа, три выхода по общим правилам.</summary>
        public static MapData GenerateVillage(int seed, string enemy = "scrapper")
        {
            var r = new Rng(unchecked((uint)seed)); const double S = 210; var B = new Builder(S, r); var noise = new Noise(seed & 0xffff);
            double x = S / 2 + r.Range(-6, 6), y = S / 2 + r.Range(-6, 6), rot = r.Int(0, 3) * Q + r.Range(-0.12, 0.12); var F = new Frame(x, y, rot);
            var A = new Area { key = "village", x = x, y = y, r = AreaR("village"), rot = rot, garrison = "Сборщики" }; B.areas.Add(A); B.area = "village"; Village(B, F, A);
            B.Mark(x, y, 22); A.gate = F.At(A.r - 4, 0);
            int n = r.Int(9, 12); for (int i = 0; i < n; i++) { var p = r.Pick(A.spots); double px = p.x + r.Range(-1.5, 1.5), py = p.y + r.Range(-1.5, 1.5); B.spawns.Add(new Spawn { type = enemy, x = px, y = py, roam = r.Range(6, 16), area = "village" }); }
            B.area = null;
            // Дорога через деревню от края до края
            double c = Math.Cos(rot), s = Math.Sin(rot); Pt Edge(double k) { double tx = c * k > 0 ? (S - 2 - x) / (c * k) : c * k < 0 ? (2 - x) / (c * k) : 1e9, ty = s * k > 0 ? (S - 2 - y) / (s * k) : s * k < 0 ? (2 - y) / (s * k) : 1e9, t = Math.Min(tx, ty); return new Pt(x + c * k * t, y + s * k * t); }
            MakeRoad(B, A.gate, Edge(1), 5.4, "asphalt", 3); MakeRoad(B, F.At(-52, 0), Edge(-1), 3.4, "dirt", 4);
            // Костёр на опушке и пара ящиков в лесу
            B.lootTier = 1.7;
            for (int i = 0; i < 40; i++) { double cx = r.Range(24, S - 24), cy = r.Range(24, S - 24); if (U.Dist(cx, cy, x, y) < 52 || !B.Open(cx, cy, 8)) continue; var C = new Frame(cx, cy, r.F() * U.TAU); B.Put(C, "fire", 0, 0); B.Light(C, 0, 0, 0xff8a3a, 0.8, 1.7, 12, 0.35); B.Put(C, "tent", -4.4, 2, 0.4); B.Put(C, "tent", 4, 3, -0.5); B.Put(C, "log", 0, -2.3); B.Cont(C, "gear", -3, -2.8, 0.4, 2.2); B.Cont(C, "ammo", 3.4, -1.6, 0.1, 2); B.Npc(C, enemy, 1.6, 1.2, 4); B.Npc(C, enemy, -1.8, 0.6, 4); B.Npc(C, enemy, 0.4, 2.2, 4); B.Mark(cx, cy, 7); B.sites.Add(new Site { kind = "camp", name = "Костёр «Вторчермета»", x = cx, y = cy }); break; }
            for (int i = 0; i < 40; i++) { double px = r.Range(26, S - 26), py = r.Range(26, S - 26); if (B.Open(px, py, 8)) { Pond(B, new Pt(px, py), r.Range(3.5, 5)); break; } }
            for (int i = 0; i < 5; i++) for (int k = 0; k < 40; k++) { double px = r.Range(16, S - 16), py = r.Range(16, S - 16); if (!B.Open(px, py, 2.5)) continue; double a = r.F() * 6; B.Cont(new Frame(px, py, a), r.PickOf("woodbox", "woodbox", "chest", "ammo", "toolbox"), 0, 0); break; }
            Forest(B, noise, 2600, 420);
            B.space.BuildNav();
            var ex = r.Shuffle(A.exits); string[] names = { "Окно у околицы", "Окно за огородами", "Окно у кладбища" }; string[] rules = { null, "noarmor", "nopack" };
            for (int i = 0; i < 3 && i < ex.Count; i++) { var p = Snap(B.space, ex[i]); B.exits.Add(new Exit { area = "village", name = names[i], x = p.x, y = p.y, rule = rules[i] }); }
            foreach (var q in B.spawns) { var p = Snap(B.space, q); q.x = p.x; q.y = p.y; }
            A.marks = A.marks.Select(p => Snap(B.space, p)).ToList();
            var start = FindStart(B, 60, 24, 12); var map = Pack(B, seed); map.weather = r.Weighted(WEATHER); map.start = start; map.hub = new Pt(x, y); map.only = enemy; return map.Raise();
        }
    }
}
