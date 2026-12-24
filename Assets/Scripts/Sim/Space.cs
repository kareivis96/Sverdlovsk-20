// Пространство: коллайдеры (круги и повёрнутые прямоугольники), лучи, навигационная сетка и поиск пути.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    /// <summary>Препятствие: круг или повёрнутый прямоугольник с высотой. z — земля под ним, lo — низ над землёй (не ноль у перемычек и крыш), h — верх над землёй.</summary>
    public sealed class Col
    {
        /// <summary>Материал стены или вид предмета: от него зависит след пули.</summary>
        public string tag;
        public bool round, thin; public double x, y, r, hx, hy, c = 1, s, h, z, lo = -0.8;
        public double Top => z + h; public double Low => z + lo;
        public static Col Circle(double x, double y, double r, double h) => new Col { round = true, x = x, y = y, r = r, h = h };
        public static Col Box(double x, double y, double hx, double hy, double rot, double h) => new Col { x = x, y = y, hx = hx, hy = hy, c = Math.Cos(rot), s = Math.Sin(rot), h = h };
        public double Ex => round ? r : Math.Abs(hx * c) + Math.Abs(hy * s);
        public double Ey => round ? r : Math.Abs(hx * s) + Math.Abs(hy * c);
    }

    public sealed class Space
    {
        const double CELL = 6;
        public const double NAV = 0.7;
        public readonly double size;
        readonly int n;
        readonly List<Col>[] cells;
        public readonly List<Col> cols = new List<Col>();
        /// <summary>Всё, что висит над головой: перемычки, стена над окном, крыши. На проходимость не влияет.</summary>
        public readonly List<Col> airs = new List<Col>(); readonly List<Col>[] high;
        public Land land = Land.Flat;
        public int nn; public byte[] nav;
        float[] gs; int[] from, stamp; int tick;

        public Space(double size) { this.size = size; n = (int)Math.Ceiling(size / CELL); cells = new List<Col>[n * n]; high = new List<Col>[n * n]; for (int i = 0; i < cells.Length; i++) { cells[i] = new List<Col>(); high[i] = new List<Col>(); } }
        int Ci(double v) => U.Clamp((int)Math.Floor(v / CELL), 0, n - 1);

        public void Add(Col c) => Add(c, cols, cells);
        public void AddAir(Col c, double lo) { c.lo = lo; Add(c, airs, high); }
        void Add(Col c, List<Col> all, List<Col>[] grid)
        {
            all.Add(c); double e = c.Ex, f = c.Ey;
            int x0 = Ci(c.x - e), x1 = Ci(c.x + e), y0 = Ci(c.y - f), y1 = Ci(c.y + f);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) grid[y * n + x].Add(c);
        }
        /// <summary>Ставит все препятствия на рельеф.</summary>
        public void Settle(Land l) { land = l; foreach (var c in cols) c.z = l.At(c.x, c.y); foreach (var c in airs) c.z = l.At(c.x, c.y); }

        /* ---------- Объёмные проверки ---------- */
        /// <summary>Выталкивает стоящего человека. Мешает только то, что выше step над ступнями и ниже макушки.</summary>
        public void Slide(Pt o, double r, double feet, double head, double step)
        {
            for (int k = 0; k < 2; k++)
            {
                int x0 = Ci(o.x - r), x1 = Ci(o.x + r), y0 = Ci(o.y - r), y1 = Ci(o.y + r);
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { foreach (var c in cells[y * n + x]) if (c.Top > feet + step && c.Low < head) Push(o, r, c); foreach (var c in high[y * n + x]) if (c.Top > feet + step && c.Low < head) Push(o, r, c); }
            }
            o.x = U.Clamp(o.x, 1, size - 1); o.y = U.Clamp(o.y, 1, size - 1);
        }
        /// <summary>Высота опоры под ногами: земля или верх предмета, на который можно шагнуть с высоты feet.</summary>
        public double Support(double x, double y, double r, double feet, double step)
        {
            double b = land.At(x, y); int x0 = Ci(x - r), x1 = Ci(x + r), y0 = Ci(y - r), y1 = Ci(y + r);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { foreach (var c in cells[j * n + i]) { double t = c.Top; if (t > b && t <= feet + step && Overlap(x, y, r, c)) b = t; } foreach (var c in high[j * n + i]) { double t = c.Top; if (t > b && t <= feet + step && Overlap(x, y, r, c)) b = t; } }
            return b;
        }
        /// <summary>Мешает ли что-нибудь столбу радиуса r между высотами lo и hi.</summary>
        public bool Blocked(double x, double y, double r, double lo, double hi)
        {
            if (land.At(x, y) > lo) return true; int x0 = Ci(x - r), x1 = Ci(x + r), y0 = Ci(y - r), y1 = Ci(y + r);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) { foreach (var c in cells[j * n + i]) if (c.Top > lo && c.Low < hi && Overlap(x, y, r, c)) return true; foreach (var c in high[j * n + i]) if (c.Top > lo && c.Low < hi && Overlap(x, y, r, c)) return true; }
            return false;
        }
        /// <summary>Высота потолка над точкой feet.</summary>
        public double Ceiling(double x, double y, double r, double feet)
        {
            double b = double.PositiveInfinity; int x0 = Ci(x - r), x1 = Ci(x + r), y0 = Ci(y - r), y1 = Ci(y + r);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) foreach (var c in high[j * n + i]) { double t = c.Low; if (t < b && t > feet + 0.4 && Overlap(x, y, r, c)) b = t; }
            return b;
        }
        /// <summary>Что остановило последний луч Cast: препятствие, земля (col == null) и нормаль поверхности.</summary>
        public Col hitCol; public double hitX, hitY, hitZ;
        /// <summary>Луч в объёме по единичному вектору. Возвращает расстояние до препятствия или земли, не больше max. soft: тонкие стволы и столбы взгляду не мешают.</summary>
        public double Cast(double x, double y, double z, double dx, double dy, double dz, double max, bool soft = false)
        {
            int cx = (int)Math.Floor(x / CELL), cy = (int)Math.Floor(y / CELL); double best = land.Ray(x, y, z, dx, dy, dz, max), INF = double.PositiveInfinity; hitCol = null; hitX = hitY = 0; hitZ = 1;
            int sx = dx > 0 ? 1 : -1, sy = dy > 0 ? 1 : -1; bool fx = Math.Abs(dx) > 1e-9, fy = Math.Abs(dy) > 1e-9;
            double tdx = fx ? Math.Abs(CELL / dx) : INF, tdy = fy ? Math.Abs(CELL / dy) : INF, tx = fx ? (dx > 0 ? (cx + 1) * CELL - x : x - cx * CELL) / Math.Abs(dx) : INF, ty = fy ? (dy > 0 ? (cy + 1) * CELL - y : y - cy * CELL) / Math.Abs(dy) : INF, t = 0;
            while (t < best)
            {
                if (cx < 0 || cy < 0 || cx >= n || cy >= n) break; int k = cy * n + cx;
                foreach (var c in cells[k]) { if (soft && c.thin) continue; double d = Hit(x, y, z, dx, dy, dz, c, out int side); if (d < best) { best = d; hitCol = c; Normal(c, side, x + dx * d, y + dy * d, dx, dy, dz); } }
                foreach (var c in high[k]) { double d = Hit(x, y, z, dx, dy, dz, c, out int side); if (d < best) { best = d; hitCol = c; Normal(c, side, x + dx * d, y + dy * d, dx, dy, dz); } }
                if (tx < ty) { t = tx; tx += tdx; cx += sx; } else { t = ty; ty += tdy; cy += sy; }
            }
            if (hitCol == null && best < max) { var (gx, gy) = land.Slope(x + dx * best, y + dy * best); double q = Math.Sqrt(gx * gx + gy * gy + 1); hitX = -gx / q; hitY = -gy / q; hitZ = 1 / q; }
            return best;
        }
        /// <summary>Видна ли точка b из точки a.</summary>
        public bool Clear(double ax, double ay, double az, double bx, double by, double bz)
        {
            double dx = bx - ax, dy = by - ay, dz = bz - az, d = Math.Sqrt(dx * dx + dy * dy + dz * dz); return d < 0.01 || Cast(ax, ay, az, dx / d, dy / d, dz / d, d, true) >= d - 0.02;
        }
        /// <summary>side: 0 верх или низ, 1 торец по оси x, 2 по оси y, 3 круг.</summary>
        static double Hit(double x, double y, double z, double dx, double dy, double dz, Col c, out int side)
        {
            const double INF = double.PositiveInfinity; side = 0; double ox = x - c.x, oy = y - c.y, t0 = 0, t1 = INF, lo = c.z + c.lo - z, hi = c.z + c.h - z;
            if (c.round)
            {
                double A = dx * dx + dy * dy, q = ox * ox + oy * oy - c.r * c.r; if (A < 1e-12) { if (q > 0) return INF; } else { double b = ox * dx + oy * dy, D = b * b - q * A; if (D < 0) return INF; D = Math.Sqrt(D); t1 = (-b + D) / A; if (t1 < 0) return INF; double a = (-b - D) / A; if (a > 0) { t0 = a; side = 3; } }
            }
            else
            {
                double lx = ox * c.c + oy * c.s, ly = -ox * c.s + oy * c.c, vx = dx * c.c + dy * c.s, vy = -dx * c.s + dy * c.c;
                if (Math.Abs(vx) < 1e-9) { if (Math.Abs(lx) > c.hx) return INF; } else { double a = (-c.hx - lx) / vx, b = (c.hx - lx) / vx; if (a > b) (a, b) = (b, a); if (a > t0) { t0 = a; side = 1; } if (b < t1) t1 = b; }
                if (Math.Abs(vy) < 1e-9) { if (Math.Abs(ly) > c.hy) return INF; } else { double a = (-c.hy - ly) / vy, b = (c.hy - ly) / vy; if (a > b) (a, b) = (b, a); if (a > t0) { t0 = a; side = 2; } if (b < t1) t1 = b; }
            }
            if (Math.Abs(dz) < 1e-9) { if (lo > 0 || hi < 0) return INF; } else { double a = lo / dz, b = hi / dz; if (a > b) (a, b) = (b, a); if (a > t0) { t0 = a; side = 0; } if (b < t1) t1 = b; }
            return t0 <= t1 ? t0 : INF;
        }
        void Normal(Col c, int side, double px, double py, double dx, double dy, double dz)
        {
            hitX = hitY = hitZ = 0; if (side == 0) { hitZ = dz > 0 ? -1 : 1; return; } if (side == 3) { hitX = (px - c.x) / c.r; hitY = (py - c.y) / c.r; return; }
            double vx = dx * c.c + dy * c.s, vy = -dx * c.s + dy * c.c; if (side == 1) { double q = vx > 0 ? -1 : 1; hitX = c.c * q; hitY = c.s * q; } else { double q = vy > 0 ? -1 : 1; hitX = -c.s * q; hitY = c.c * q; }
        }

        /// <summary>Выталкивает круг из препятствий.</summary>
        public void Resolve(Pt o, double r)
        {
            for (int k = 0; k < 2; k++)
            {
                int x0 = Ci(o.x - r), x1 = Ci(o.x + r), y0 = Ci(o.y - r), y1 = Ci(o.y + r);
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) foreach (var c in cells[y * n + x]) Push(o, r, c);
            }
            o.x = U.Clamp(o.x, 1, size - 1); o.y = U.Clamp(o.y, 1, size - 1);
        }
        public bool Free(double x, double y, double r)
        {
            int x0 = Ci(x - r), x1 = Ci(x + r), y0 = Ci(y - r), y1 = Ci(y + r);
            for (int j = y0; j <= y1; j++) for (int i = x0; i <= x1; i++) foreach (var c in cells[j * n + i]) if (Overlap(x, y, r, c)) return false;
            return true;
        }
        /// <summary>Расстояние до первого препятствия высотой не ниже minH вдоль единичного вектора. minR отсекает тонкие круглые объекты вроде стволов.</summary>
        public double Ray(double x, double y, double dx, double dy, double max, double minH = 1.2, double minR = 0)
        {
            int cx = (int)Math.Floor(x / CELL), cy = (int)Math.Floor(y / CELL); double best = max;
            int sx = dx > 0 ? 1 : -1, sy = dy > 0 ? 1 : -1;
            double tdx = dx != 0 ? Math.Abs(CELL / dx) : double.PositiveInfinity, tdy = dy != 0 ? Math.Abs(CELL / dy) : double.PositiveInfinity;
            double tx = dx != 0 ? (dx > 0 ? (cx + 1) * CELL - x : x - cx * CELL) / Math.Abs(dx) : double.PositiveInfinity;
            double ty = dy != 0 ? (dy > 0 ? (cy + 1) * CELL - y : y - cy * CELL) / Math.Abs(dy) : double.PositiveInfinity;
            double t = 0;
            while (t < best)
            {
                if (cx < 0 || cy < 0 || cx >= n || cy >= n) break;
                foreach (var c in cells[cy * n + cx]) if (c.h >= minH && !(c.round && c.r < minR)) { double d = RayHit(x, y, dx, dy, c); if (d < best) best = d; }
                if (tx < ty) { t = tx; tx += tdx; cx += sx; } else { t = ty; ty += tdy; cy += sy; }
            }
            return best;
        }
        public bool Sees(double ax, double ay, double bx, double by, double minH = 1.2)
        {
            double dx = bx - ax, dy = by - ay, d = U.Hypot(dx, dy);
            return d < 0.01 || Ray(ax, ay, dx / d, dy / d, d, minH) >= d - 0.01;
        }

        /* ---------- Навигация ---------- */
        public void BuildNav()
        {
            int m = nn = (int)Math.Floor(size / NAV); var g = nav = new byte[m * m]; const double pad = 0.3;
            foreach (var c in cols)
            {
                double e = c.Ex + pad, f = c.Ey + pad;
                int x0 = Math.Max(0, (int)Math.Floor((c.x - e) / NAV)), x1 = Math.Min(m - 1, (int)Math.Ceiling((c.x + e) / NAV));
                int y0 = Math.Max(0, (int)Math.Floor((c.y - f) / NAV)), y1 = Math.Min(m - 1, (int)Math.Ceiling((c.y + f) / NAV));
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (g[y * m + x] == 0 && Overlap((x + 0.5) * NAV, (y + 0.5) * NAV, pad, c)) g[y * m + x] = 1;
            }
            for (int i = 0; i < m; i++) g[i] = g[i * m] = g[m * (m - 1) + i] = g[i * m + m - 1] = 1;
            gs = new float[m * m]; from = new int[m * m]; stamp = new int[m * m]; tick = 0;
        }
        public Pt CellPt(int i) => new Pt((i % nn + 0.5) * NAV, (i / nn + 0.5) * NAV);
        public bool Walkable(double x, double y) { int i = (int)Math.Floor(x / NAV), j = (int)Math.Floor(y / NAV); return i >= 0 && j >= 0 && i < nn && j < nn && nav[j * nn + i] == 0; }
        public int NearestFree(double x, double y, int max = 8)
        {
            int m = nn, cx = U.Clamp((int)Math.Floor(x / NAV), 0, m - 1), cy = U.Clamp((int)Math.Floor(y / NAV), 0, m - 1);
            for (int r = 0; r <= max; r++) for (int j = -r; j <= r; j++) for (int i = -r; i <= r; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != r) continue;
                        int a = cx + i, b = cy + j;
                        if (a >= 0 && b >= 0 && a < m && b < m && nav[b * m + a] == 0) return b * m + a;
                    }
            return -1;
        }
        public bool LineWalk(double ax, double ay, double bx, double by)
        {
            double d = U.Hypot(bx - ax, by - ay); int k = (int)Math.Ceiling(d / (NAV * 0.5));
            for (int i = 1; i <= k; i++) if (!Walkable(ax + (bx - ax) * i / k, ay + (by - ay) * i / k)) return false;
            return true;
        }
        readonly Heap heap = new Heap();
        /// <summary>A* по сетке. Возвращает спрямлённый список точек или null.</summary>
        public List<Pt> Path(double ax, double ay, double bx, double by, int limit = 9000)
        {
            int m = nn, s = NearestFree(ax, ay), e = NearestFree(bx, by);
            if (s < 0 || e < 0) return null;
            if (LineWalk(ax, ay, bx, by)) return new List<Pt> { new Pt(bx, by) };
            int T = ++tick, ex = e % m, ey = e / m;
            double H(int i) { int dx = Math.Abs(i % m - ex), dy = Math.Abs(i / m - ey); return Math.Max(dx, dy) + 0.414 * Math.Min(dx, dy); }
            heap.Clear(); gs[s] = 0; from[s] = -1; stamp[s] = T; heap.Push(s, H(s));
            int best = s, cnt = 0; double bestH = H(s);
            while (heap.Count > 0 && cnt++ < limit)
            {
                int c = heap.Pop();
                if (c == e) { best = e; break; }
                double h = H(c); if (h < bestH) { bestH = h; best = c; }
                double g0 = gs[c];
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                    {
                        if (i == 0 && j == 0) continue;
                        int k = c + j * m + i;
                        if (nav[k] != 0 || (i != 0 && j != 0 && (nav[c + i] != 0 || nav[c + j * m] != 0))) continue;
                        double g = g0 + (i != 0 && j != 0 ? 1.414 : 1);
                        if (stamp[k] != T || g < gs[k] - 1e-4) { gs[k] = (float)g; from[k] = c; stamp[k] = T; heap.Push(k, g + H(k)); }
                    }
            }
            var pts = new List<Pt>();
            for (int i = best; i >= 0; i = from[i]) pts.Add(CellPt(i));
            pts.Reverse();
            var o = new List<Pt>(); int q = 0;
            while (q < pts.Count - 1)
            {
                int j = Math.Min(pts.Count - 1, q + 24);
                while (j > q + 1 && !LineWalk(pts[q].x, pts[q].y, pts[j].x, pts[j].y)) j--;
                o.Add(pts[j]); q = j;
            }
            if (best == e && o.Count > 0) o[o.Count - 1] = new Pt(bx, by);
            return o.Count > 0 ? o : null;
        }

        static void Push(Pt o, double r, Col c)
        {
            double dx = o.x - c.x, dy = o.y - c.y;
            if (c.round)
            {
                double D = U.Hypot(dx, dy), m = r + c.r;
                if (D < m) { if (D < 1e-4) { o.x += m; return; } o.x = c.x + dx / D * m; o.y = c.y + dy / D * m; }
                return;
            }
            double lx = dx * c.c + dy * c.s, ly = -dx * c.s + dy * c.c, qx = U.Clamp(lx, -c.hx, c.hx), qy = U.Clamp(ly, -c.hy, c.hy), nx = lx - qx, ny = ly - qy, d = U.Hypot(nx, ny);
            if (d >= r) return;
            double px, py;
            if (d > 1e-5) { double k = r / d; px = qx + nx * k; py = qy + ny * k; }
            else
            { // центр внутри прямоугольника: выталкиваем к ближней стороне
                double ax = c.hx - Math.Abs(lx), ay = c.hy - Math.Abs(ly);
                if (ax < ay) { px = (lx < 0 ? -1 : 1) * (c.hx + r); py = ly; } else { px = lx; py = (ly < 0 ? -1 : 1) * (c.hy + r); }
            }
            o.x = c.x + px * c.c - py * c.s; o.y = c.y + px * c.s + py * c.c;
        }
        static bool Overlap(double x, double y, double r, Col c)
        {
            double dx = x - c.x, dy = y - c.y;
            if (c.round) return dx * dx + dy * dy < (r + c.r) * (r + c.r);
            double lx = Math.Max(Math.Abs(dx * c.c + dy * c.s) - c.hx, 0), ly = Math.Max(Math.Abs(-dx * c.s + dy * c.c) - c.hy, 0);
            return lx * lx + ly * ly < r * r;
        }
        static double RayHit(double x, double y, double dx, double dy, Col c)
        {
            double ox = x - c.x, oy = y - c.y; const double INF = double.PositiveInfinity;
            if (c.round)
            {
                double b = ox * dx + oy * dy, q = ox * ox + oy * oy - c.r * c.r, D = b * b - q;
                if (D < 0) return INF;
                double t = -b - Math.Sqrt(D);
                return t >= 0 ? t : q < 0 ? 0 : INF;
            }
            double lx = ox * c.c + oy * c.s, ly = -ox * c.s + oy * c.c, vx = dx * c.c + dy * c.s, vy = -dx * c.s + dy * c.c, t0 = 0, t1 = INF;
            if (Math.Abs(vx) < 1e-9) { if (Math.Abs(lx) > c.hx) return INF; }
            else { double a = (-c.hx - lx) / vx, b = (c.hx - lx) / vx; if (a > b) (a, b) = (b, a); t0 = Math.Max(t0, a); t1 = Math.Min(t1, b); }
            if (Math.Abs(vy) < 1e-9) { if (Math.Abs(ly) > c.hy) return INF; }
            else { double a = (-c.hy - ly) / vy, b = (c.hy - ly) / vy; if (a > b) (a, b) = (b, a); t0 = Math.Max(t0, a); t1 = Math.Min(t1, b); }
            return t0 <= t1 ? t0 : INF;
        }

        sealed class Heap
        {
            int[] K = new int[1024]; double[] V = new double[1024]; public int Count;
            public void Clear() { Count = 0; }
            public void Push(int k, double v)
            {
                if (Count == K.Length) { Array.Resize(ref K, Count * 2); Array.Resize(ref V, Count * 2); }
                int i = Count++;
                while (i > 0) { int p = (i - 1) >> 1; if (V[p] <= v) break; K[i] = K[p]; V[i] = V[p]; i = p; }
                K[i] = k; V[i] = v;
            }
            public int Pop()
            {
                int top = K[0], m = --Count, k = K[m]; double v = V[m];
                if (m > 0)
                {
                    int i = 0;
                    for (;;) { int c = 2 * i + 1; if (c >= m) break; if (c + 1 < m && V[c + 1] < V[c]) c++; if (V[c] >= v) break; K[i] = K[c]; V[i] = V[c]; i = c; }
                    K[i] = k; V[i] = v;
                }
                return top;
            }
        }
    }
}
