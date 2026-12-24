// Рельеф карты. Строится после генератора и своим шумом, поэтому seed даёт те же постройки, что и на плоской карте.
// Порядок такой: холмы и овраги, выровненные площадки, полотно дорог, места под дома, чаши прудов, ограничение крутизны.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    public sealed class Pool { public double x, y, r, z; }

    /// <summary>Сетка высот. Между узлами высота берётся по тем же треугольникам, из которых клиент строит землю.</summary>
    public sealed class Land
    {
        /// <summary>Шаг сетки и запас за краем карты, метры.</summary>
        public const double STEP = 1.5, PAD = 120;
        public static readonly Land Flat = new Land(0);
        public readonly double size; public readonly int n; public readonly float[] h; public double min, max; public readonly List<Pool> pools = new List<Pool>();
        readonly float[] hold;
        Land(double size) { this.size = size; if (size <= 0) return; n = (int)Math.Ceiling((size + PAD * 2) / STEP) + 1; h = new float[n * n]; hold = new float[n * n]; }

        public double At(double x, double y)
        {
            if (h == null) return 0;
            double u = U.Clamp((x + PAD) / STEP, 0, n - 1.001), v = U.Clamp((y + PAD) / STEP, 0, n - 1.001); int i = (int)u, j = (int)v, k = j * n + i; double fx = u - i, fy = v - j, a = h[k], c = h[k + n + 1];
            return fx > fy ? a + (h[k + 1] - a) * fx + (c - h[k + 1]) * fy : a + (h[k + n] - a) * fy + (c - h[k + n]) * fx;
        }
        /// <summary>Подъём на метр по обеим осям.</summary>
        public (double gx, double gy) Slope(double x, double y, double e = 0.9) => h == null ? (0, 0) : ((At(x + e, y) - At(x - e, y)) / (2 * e), (At(x, y + e) - At(x, y - e)) / (2 * e));
        /// <summary>Глубина воды в точке. Ноль на суше.</summary>
        public double Water(double x, double y) { foreach (var p in pools) if (U.Dist(p.x, p.y, x, y) < p.r) return Math.Max(0, p.z - At(x, y)); return 0; }
        /// <summary>Расстояние вдоль луча до земли или max.</summary>
        public double Ray(double x, double y, double z, double dx, double dy, double dz, double max)
        {
            if (h == null) return dz < -1e-9 ? Math.Min(max, Math.Max(0, z / -dz)) : max;
            if (Math.Min(z, z + dz * max) > this.max) return max; double hl = U.Hypot(dx, dy), step = hl > 0.05 ? 1.2 / hl : 1.2, t = 0; if (z < At(x, y) - 0.02) return 0;
            while (t < max)
            {
                double q = Math.Min(max, t + step); if (z + dz * q < At(x + dx * q, y + dy * q)) { double a = t, b = q; for (int i = 0; i < 9; i++) { double m = (a + b) / 2; if (z + dz * m < At(x + dx * m, y + dy * m)) b = m; else a = m; } return a; }
                t = q;
            }
            return max;
        }

        /* ---------- Построение ---------- */
        delegate double Dist(double x, double y);
        double X(int i) => i * STEP - PAD;
        /// <summary>Обходит узлы, до которых от края фигуры не дальше blend. k равно единице внутри и спадает к нулю на расстоянии blend.</summary>
        void Each(double cx, double cy, double R, double blend, Dist sd, Action<int, double> f)
        {
            int i0 = Math.Max(0, (int)((cx - R - blend + PAD) / STEP)), i1 = Math.Min(n - 1, (int)((cx + R + blend + PAD) / STEP) + 1), j0 = Math.Max(0, (int)((cy - R - blend + PAD) / STEP)), j1 = Math.Min(n - 1, (int)((cy + R + blend + PAD) / STEP) + 1);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { double d = sd(X(i), X(j)); if (d < blend) f(j * n + i, d <= 0 ? 1 : 1 - U.Smooth(0, blend, d)); }
        }
        static Dist Disc(double cx, double cy, double r) => (x, y) => U.Dist(x, y, cx, cy) - r;
        static Dist Rect(double cx, double cy, double rot, double hw, double hd) { double c = Math.Cos(rot), s = Math.Sin(rot); return (x, y) => { double u = x - cx, v = y - cy, a = Math.Abs(u * c + v * s) - hw, b = Math.Abs(-u * s + v * c) - hd; return a > 0 && b > 0 ? U.Hypot(a, b) : Math.Max(a, b); }; }
        double Mean(double cx, double cy, double R, Dist sd) { double s = 0; int c = 0; Each(cx, cy, R, 0.01, sd, (k, q) => { s += h[k]; c++; }); return c > 0 ? s / c : At(cx, cy); }
        /// <summary>Выравнивает площадку. flat меньше единицы оставляет часть прежних неровностей.</summary>
        void Pad(double cx, double cy, double R, double blend, Dist sd, double z, double flat = 1, bool firm = true) => Each(cx, cy, R, blend, sd, (k, q) => { double w = q * flat * (firm && q >= 1 ? 1 : 1 - hold[k]); h[k] = (float)U.Lerp(h[k], z, w); if (firm) hold[k] = (float)Math.Max(hold[k], w); });

        public static Land Build(MapData m)
        {
            var L = new Land(m.size); var h = L.h; int n = L.n; double S = m.size; var big = new Noise((m.seed & 0xfff) + 41); var fine = new Noise((m.seed & 0xfff) + 977);
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
                {
                    double x = L.X(i), y = L.X(j), v = (big.At(x / 105, y / 105, 3) - 0.5) * 34 + (fine.At(x / 26, y / 26, 2) - 0.5) * 2.6, gully = Math.Abs(fine.At(x / 120 + 7, y / 120 + 3, 2) - 0.5), edge = Math.Min(Math.Min(x, y), Math.Min(S - x, S - y));
                    // Овраги идут по линии уровня второго шума. К краю карты местность поднимается и закрывает горизонт.
                    h[j * n + i] = (float)(v - U.Smooth(0.075, 0, gully) * 3.8 + U.Smooth(12, -90, edge) * 20);
                }
            foreach (var a in m.areas) { double M = L.Mean(a.x, a.y, a.r, Disc(a.x, a.y, a.r)), keep = a.key == "village" ? 0.42 : 0.3; L.Each(a.x, a.y, a.r * 0.8, a.r * 0.75, Disc(a.x, a.y, a.r * 0.8), (k, q) => h[k] = (float)U.Lerp(h[k], M + (h[k] - M) * keep, q)); }
            // Дворы завода, складов и лаборатории ровные: в них стоят заборы и крупные корпуса
            foreach (var a in m.areas)
            {
                double w = a.key == "industrial" ? 53 : a.key == "military" ? 57 : a.key == "lab" ? 44 : 0, d = a.key == "industrial" ? 47 : a.key == "military" ? 51 : 39; if (w == 0) continue;
                double c = Math.Cos(a.rot), s = Math.Sin(a.rot); var R = Rect(a.x, a.y, a.rot, w, d); L.Pad(a.x, a.y, U.Hypot(w, d), 24, R, L.Mean(a.x, a.y, U.Hypot(w, d), R));
            }
            foreach (var s in m.sites) { double r = s.r * 0.8; L.Pad(s.x, s.y, r, 9, Disc(s.x, s.y, r), L.Mean(s.x, s.y, r, Disc(s.x, s.y, r)), 0.94); }
            foreach (var a in m.arts) L.Pad(a.x, a.y, 5.5, 7, Disc(a.x, a.y, 5.5), L.Mean(a.x, a.y, 5.5, Disc(a.x, a.y, 5.5)) - 0.35, 0.85);
            L.Roads(m);
            void Spot(double x, double y, double r) => L.Pad(x, y, r, 5, Disc(x, y, r), L.Mean(x, y, r, Disc(x, y, r)), 1, false);
            foreach (var e in m.exits) Spot(e.x, e.y, 3.4); if (m.start != null) Spot(m.start.x, m.start.y, 3);
            // Место под дом шире стен на шаг сетки с запасом: пол и стены всегда лежат на ровном
            foreach (var b in m.buildings) { double w = b.w / 2 + 2.4, d = b.d / 2 + 2.4, R = U.Hypot(w, d); var q = Rect(b.x, b.y, b.rot, w, d); L.Pad(b.x, b.y, R, 4.5, q, L.Mean(b.x, b.y, R, q)); }
            foreach (var p in m.props) if (p.t == "pond") L.Pond(p);
            L.Relax(); L.min = double.MaxValue; L.max = double.MinValue; foreach (float v in h) { if (v < L.min) L.min = v; if (v > L.max) L.max = v; }
            return L;
        }
        /// <summary>Полотно дороги идёт по сглаженному профилю, обочина плавно сходит к местности.</summary>
        void Roads(MapData m)
        {
            var near = new float[n * n]; var level = new float[n * n];
            foreach (var r in m.roads)
            {
                bool hard = r.mat == "asphalt"; var pts = new List<Pt>(); for (int i = 0; i + 1 < r.pts.Count; i++) { double D = U.Dist(r.pts[i], r.pts[i + 1]); for (double t = 0; t < D; t += 1) pts.Add(new Pt(U.Lerp(r.pts[i].x, r.pts[i + 1].x, t / D), U.Lerp(r.pts[i].y, r.pts[i + 1].y, t / D))); }
                if (pts.Count < 2) continue; int c = pts.Count, win = hard ? 16 : 8; var z = new double[c]; for (int i = 0; i < c; i++) z[i] = At(pts[i].x, pts[i].y);
                for (int pass = 0; pass < 2; pass++) { var q = new double[c]; for (int i = 0; i < c; i++) { int w = Math.Min(win, Math.Min(i, c - 1 - i)); double s = 0; for (int k = -w; k <= w; k++) s += z[i + k]; q[i] = s / (2 * w + 1); } z = q; }
                double half = r.w / 2 + (hard ? 1.6 : 0.8), blend = hard ? 8 : 4; Array.Fill(near, 99f);
                for (int i = 0; i < c; i++) { double px = pts[i].x, py = pts[i].y, lv = z[i]; int i0 = Math.Max(0, (int)((px - half - blend + PAD) / STEP)), i1 = Math.Min(n - 1, (int)((px + half + blend + PAD) / STEP) + 1), j0 = Math.Max(0, (int)((py - half - blend + PAD) / STEP)), j1 = Math.Min(n - 1, (int)((py + half + blend + PAD) / STEP) + 1); for (int j = j0; j <= j1; j++) for (int g = i0; g <= i1; g++) { float d = (float)U.Dist(X(g), X(j), px, py); int k = j * n + g; if (d < near[k]) { near[k] = d; level[k] = (float)lv; } } }
                for (int k = 0; k < near.Length; k++) if (near[k] < half + blend) h[k] = (float)U.Lerp(h[k], level[k], (1 - U.Smooth(half, half + blend, near[k])) * (1 - hold[k]));
            }
        }
        void Pond(Prop p)
        {
            double R = p.s, z = double.MaxValue; for (int i = 0; i < 24; i++) { double a = i * U.TAU / 24; z = Math.Min(z, At(p.x + Math.Cos(a) * (R + 1), p.y + Math.Sin(a) * (R + 1))); }
            Pad(p.x, p.y, R + 1.6, 10, Disc(p.x, p.y, R + 1.6), z); Each(p.x, p.y, R, 0.01, Disc(p.x, p.y, R), (k, q) => { int i = k % n, j = k / n; double d = U.Dist(X(i), X(j), p.x, p.y) / R; h[k] = (float)(z - 0.95 * (1 - d * d)); hold[k] = 1; });
            pools.Add(new Pool { x = p.x, y = p.y, r = R + 0.6, z = z - 0.16 });
        }
        /// <summary>Осыпает слишком крутые склоны. Ровные площадки не трогает.</summary>
        void Relax()
        {
            const double MAX = 0.62 * STEP;
            for (int pass = 0; pass < 30; pass++)
            {
                bool any = false; void Edge(int a, int b) { double d = h[b] - h[a], over = Math.Abs(d) - MAX; if (over <= 0.01) return; double wa = 1 - hold[a], wb = 1 - hold[b], w = wa + wb; if (w < 0.02) return; any = true; double s = Math.Sign(d) * over * 0.9; h[a] += (float)(s * wa / w); h[b] -= (float)(s * wb / w); }
                for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { int k = j * n + i; if (i + 1 < n) Edge(k, k + 1); if (j + 1 < n) Edge(k, k + n); }
                if (!any) break;
            }
        }
    }
}
