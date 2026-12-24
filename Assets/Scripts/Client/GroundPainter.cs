// Рисует карту земли: цвет и веса трёх видов деталей (красный — трава, зелёный — земля, синий — твёрдое покрытие).
// Кисти работают как на холсте браузера: линии с шириной, повёрнутые прямоугольники, неровные пятна.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using S20.Sim;
using UnityEngine;

namespace S20.Client
{
    public sealed class GroundPainter
    {
        static readonly Dictionary<string, (string c, string w)> MAT = new Dictionary<string, (string, string)>
        {
            ["grass"] = ("#6f6c3c", "#ff0000"), ["dirt"] = ("#7b6549", "#28d700"), ["garden"] = ("#574330", "#00ff00"), ["gravel"] = ("#746d5e", "#00d22d"), ["concrete"] = ("#807b6e", "#0000ff"), ["asphalt"] = ("#5d5d5a", "#0000ff"), ["milground"] = ("#78704f", "#46aa0f"),
            ["sand"] = ("#988459", "#00b400"), ["mud"] = ("#51442f", "#1ee100"), ["burnt"] = ("#322c26", "#00e614"), ["pale"] = ("#8f8764", "#3cc800"), ["planks"] = ("#5d4a34", "#0000ff"), ["shop"] = ("#77736a", "#0000ff"), ["tile"] = ("#776a55", "#0000ff"), ["lab"] = ("#87918a", "#0000ff"), ["barfloor"] = ("#5d4a34", "#0000ff"),
        };
        public const int N = 2048; readonly float k; readonly Color32[] A = new Color32[N * N], W = new Color32[N * N]; readonly float[] cov = new float[N * N]; int cx0, cy0, cx1, cy1;
        public Texture2D color, weight;

        public GroundPainter(MapData map)
        {
            k = (float)(N / map.size); Base(map);
            foreach (var r in map.roads)
            {
                Line(r.pts, r.w + 2.6, "dirt", .55f); Line(r.pts, r.w + .7, r.mat == "asphalt" ? "gravel" : "dirt", .85f);
                if (r.mat == "asphalt") Line(r.pts, r.w - .5, "asphalt"); else { Stroke(Smooth(r.pts), .6); Apply(V3.Hex("#6f6c3c"), null, .35f); }
            }
            var R = new Rng(unchecked((uint)(map.seed ^ 0x77)));
            foreach (var o in map.paint)
            {
                if (o.k == "line") { Line(o.pts, o.w + 1.2, o.mat == "dirt" ? "dirt" : "gravel", .5f); Line(o.pts, o.w, o.mat); continue; }
                var (c, w) = MAT[o.mat]; double sd = R.F() * 9;
                if (o.k == "rect") { Rect(o.x, o.y, o.w, o.d, o.rot); Apply(V3.Hex(c), V3.Hex(w), 1); continue; }
                foreach (var (q, al) in new[] { (1.25, .35f), (1.05, .6f), (.85, .85f) }) { Blob(o.x, o.y, t => o.r * q * (.86 + .16 * Math.Sin(t * 3 + sd) + .1 * Math.Sin(t * 5 + sd * 2)), o.r * q * 1.15); Apply(V3.Hex(c), V3.Hex(w), al); }
            }
            // Разводы и ржавчина
            var spots = new[] { V3.Hex("#2f2a22"), V3.Hex("#8f8a70"), V3.Hex("#5a4630") }; int n = (int)(1500 * map.size * map.size / (480 * 480)) + 200;
            for (int i = 0; i < n; i++) { double x = R.F() * map.size, y = R.F() * map.size, r = .6 + R.F() * 3.2; Ellipse(x, y, r, r * (.4 + R.F() * .6), R.F() * 3); Apply(spots[R.Int(0, 2)], null, (float)(.04 + R.F() * .07)); }
            color = Make(A, true); weight = Make(W, false);
        }
        static Texture2D Make(Color32[] px, bool srgb) { var t = new Texture2D(N, N, TextureFormat.RGBA32, true, !srgb) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 6, name = srgb ? "Цвет земли" : "Веса земли" }; t.SetPixels32(px); t.Apply(true, false); return t; }
        /// <summary>Вес травы 0..1 и вес твёрдого покрытия в точке карты.</summary>
        public (float grass, float hard) At(double x, double y) { int i = Mathf.Clamp((int)(x * k), 0, N - 1), j = Mathf.Clamp((int)(y * k), 0, N - 1); var c = W[j * N + i]; return (c.r / 255f, c.b / 255f); }

        /// <summary>Основа: пятна сухой травы, мха и хвои.</summary>
        void Base(MapData map)
        {
            const int n = 384; var im = new Vector3[n * n]; var n1 = new Noise((map.seed & 0xfff) + 3); var n2 = new Noise((map.seed & 0xfff) + 77); var forest = new Noise(map.seed & 0xffff);
            Vector3 c0 = new Vector3(118, 112, 62), c1 = new Vector3(92, 96, 52), c2 = new Vector3(104, 84, 52) * .86f, c3 = new Vector3(133, 117, 66);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                double X = (double)x / n * map.size, Y = (double)y / n * map.size; float a = (float)n1.At(X / 11, Y / 11), b = (float)n2.At(X / 26, Y / 26), f = Mathf.Clamp01(((float)forest.At(X / 46, Y / 46) - .42f) * 4);
                var v = Vector3.Lerp(Vector3.Lerp(c0, c1, Mathf.Clamp01((b - .35f) * 3)), c3, Mathf.Clamp01((a - .55f) * 4)); im[y * n + x] = Vector3.Lerp(v, c2, f * Mathf.Clamp((a - .3f) * 2.4f, .25f, .95f));
            }
            Parallel.For(0, N, y =>
            {
                float fy = Mathf.Max(0, (y + .5f) * n / N - .5f); int y0 = Math.Min((int)fy, n - 1), y1 = Math.Min(y0 + 1, n - 1); float ty = fy - y0;
                for (int x = 0; x < N; x++) { float fx = Mathf.Max(0, (x + .5f) * n / N - .5f); int x0 = Math.Min((int)fx, n - 1), x1 = Math.Min(x0 + 1, n - 1); float tx = fx - x0; var v = Vector3.Lerp(Vector3.Lerp(im[y0 * n + x0], im[y0 * n + x1], tx), Vector3.Lerp(im[y1 * n + x0], im[y1 * n + x1], tx), ty); A[y * N + x] = new Color32((byte)v.x, (byte)v.y, (byte)v.z, 255); W[y * N + x] = new Color32(255, 0, 0, 255); }
            });
        }
        void Line(IList<Pt> pts, double w, string mat, float a = 1) { Stroke(Smooth(pts), w); var (c, q) = MAT[mat]; Apply(V3.Hex(c), V3.Hex(q), a); }
        /// <summary>Плавная линия: дуги между серединами отрезков.</summary>
        static List<Vector2> Smooth(IList<Pt> p)
        {
            var o = new List<Vector2>(); Vector2 V(Pt q) => new Vector2((float)q.x, (float)q.y); var a = V(p[0]); o.Add(a);
            for (int i = 1; i < p.Count - 1; i++) { var c = V(p[i]); var b = (c + V(p[i + 1])) / 2; for (int s = 1; s <= 8; s++) { float t = s / 8f, u = 1 - t; o.Add(u * u * a + 2 * u * t * c + t * t * b); } a = b; }
            o.Add(V(p[p.Count - 1])); return o;
        }

        /* ---------- Кисти пишут покрытие, Apply переносит его в цвет ---------- */
        void Begin(double x0, double y0, double x1, double y1) { cx0 = Mathf.Clamp((int)(x0 * k) - 2, 0, N - 1); cy0 = Mathf.Clamp((int)(y0 * k) - 2, 0, N - 1); cx1 = Mathf.Clamp((int)(x1 * k) + 2, 0, N - 1); cy1 = Mathf.Clamp((int)(y1 * k) + 2, 0, N - 1); for (int y = cy0; y <= cy1; y++) Array.Clear(cov, y * N + cx0, cx1 - cx0 + 1); }
        void Stroke(List<Vector2> p, double w)
        {
            float hw = (float)w / 2 * k; Vector2 lo = p[0], hi = p[0]; foreach (var q in p) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); } Begin(lo.x - w, lo.y - w, hi.x + w, hi.y + w);
            for (int i = 0; i + 1 < p.Count; i++)
            {
                Vector2 a = p[i] * k, b = p[i + 1] * k, d = b - a; float L2 = Mathf.Max(1e-6f, d.sqrMagnitude); int x0 = Math.Max(cx0, (int)(Mathf.Min(a.x, b.x) - hw - 1)), x1 = Math.Min(cx1, (int)(Mathf.Max(a.x, b.x) + hw + 1)), y0 = Math.Max(cy0, (int)(Mathf.Min(a.y, b.y) - hw - 1)), y1 = Math.Min(cy1, (int)(Mathf.Max(a.y, b.y) + hw + 1));
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { float px = x + .5f - a.x, py = y + .5f - a.y, t = Mathf.Clamp01((px * d.x + py * d.y) / L2), ex = px - d.x * t, ey = py - d.y * t, c = hw + .5f - Mathf.Sqrt(ex * ex + ey * ey); if (c > cov[y * N + x]) cov[y * N + x] = c > 1 ? 1 : c; }
            }
        }
        void Fill(double x, double y, double R, Func<float, float, float> f) { Begin(x - R, y - R, x + R, y + R); float ox = (float)x * k, oy = (float)y * k; for (int j = cy0; j <= cy1; j++) for (int i = cx0; i <= cx1; i++) cov[j * N + i] = Mathf.Clamp01(f(i + .5f - ox, j + .5f - oy)); }
        void Rect(double x, double y, double w, double d, double rot) { float c = Mathf.Cos((float)rot), s = Mathf.Sin((float)rot), hw = (float)w / 2 * k, hd = (float)d / 2 * k; Fill(x, y, Math.Sqrt(w * w + d * d) / 2, (px, py) => Mathf.Clamp01(hw + .5f - Mathf.Abs(px * c + py * s)) * Mathf.Clamp01(hd + .5f - Mathf.Abs(py * c - px * s))); }
        void Ellipse(double x, double y, double rx, double ry, double rot) { float c = Mathf.Cos((float)rot), s = Mathf.Sin((float)rot), a = (float)rx * k, b = (float)ry * k, m = Mathf.Min(a, b); Fill(x, y, Math.Max(rx, ry), (px, py) => { float u = (px * c + py * s) / a, v = (py * c - px * s) / b; return (1 - Mathf.Sqrt(u * u + v * v)) * m + .5f; }); }
        void Blob(double x, double y, Func<double, double> r, double R) => Fill(x, y, R, (px, py) => (float)r(Math.Atan2(py, px)) * k - Mathf.Sqrt(px * px + py * py) + .5f);
        void Apply(Color32 c, Color32? w, float a)
        {
            for (int y = cy0; y <= cy1; y++) for (int x = cx0, i = y * N + cx0; x <= cx1; x++, i++) { float q = cov[i] * a; if (q <= 0) continue; Mix(ref A[i], c, q); if (w != null) Mix(ref W[i], w.Value, q); }
        }
        static void Mix(ref Color32 d, Color32 s, float a) { d.r = (byte)(d.r + (s.r - d.r) * a + .5f); d.g = (byte)(d.g + (s.g - d.g) * a + .5f); d.b = (byte)(d.b + (s.b - d.b) * a + .5f); }
    }
}
