// Карта рейда в манере топографических листов: подложка рисуется один раз в текстуру, отметки лежат поверх неё.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace S20.Client
{
    /// <summary>Простая сглаженная графика в массив точек. Координаты в метрах карты, y вниз.</summary>
    sealed class Raster
    {
        public readonly int W; public readonly float k; public readonly Vector3[] px;
        public Raster(int w, float size, Color bg) { W = w; k = w / size; px = new Vector3[w * w]; var c = V(bg); for (int i = 0; i < px.Length; i++) px[i] = c; }
        static Vector3 V(Color c) => new Vector3(c.r, c.g, c.b);
        delegate float Sd(float x, float y);
        void Draw(float x0, float y0, float x1, float y1, Color col, float a, Sd d)
        {
            int X0 = Mathf.Max(0, (int)(x0 * k) - 2), X1 = Mathf.Min(W - 1, (int)(x1 * k) + 2), Y0 = Mathf.Max(0, (int)(y0 * k) - 2), Y1 = Mathf.Min(W - 1, (int)(y1 * k) + 2); var c = V(col);
            for (int y = Y0; y <= Y1; y++) for (int x = X0; x <= X1; x++) { float q = Mathf.Clamp01(.5f - d((x + .5f) / k, (y + .5f) / k) * k) * a; if (q > 0) px[y * W + x] = Vector3.Lerp(px[y * W + x], c, q); }
        }
        public void Disc(double cx, double cy, double r, Color c, float a = 1) { float X = (float)cx, Y = (float)cy, R = (float)r; Draw(X - R, Y - R, X + R, Y + R, c, a, (x, y) => Mathf.Sqrt((x - X) * (x - X) + (y - Y) * (y - Y)) - R); }
        public void Ring(double cx, double cy, double r, double w, Color c) { float X = (float)cx, Y = (float)cy, R = (float)r, H = (float)w / 2; Draw(X - R - H, Y - R - H, X + R + H, Y + R + H, c, 1, (x, y) => Mathf.Abs(Mathf.Sqrt((x - X) * (x - X) + (y - Y) * (y - Y)) - R) - H); }
        public void Seg(double ax, double ay, double bx, double by, double w, Color c, float a = 1)
        {
            float x0 = (float)ax, y0 = (float)ay, dx = (float)(bx - ax), dy = (float)(by - ay), H = (float)w / 2, L = Mathf.Max(1e-6f, dx * dx + dy * dy);
            Draw(Mathf.Min(x0, x0 + dx) - H, Mathf.Min(y0, y0 + dy) - H, Mathf.Max(x0, x0 + dx) + H, Mathf.Max(y0, y0 + dy) + H, c, a, (x, y) => { float t = Mathf.Clamp01(((x - x0) * dx + (y - y0) * dy) / L), u = x - x0 - dx * t, v = y - y0 - dy * t; return Mathf.Sqrt(u * u + v * v) - H; });
        }
        public void Box(double cx, double cy, double rot, double w, double d, Color? fill, Color? line = null, double lw = .5)
        {
            float X = (float)cx, Y = (float)cy, c = Mathf.Cos((float)rot), s = Mathf.Sin((float)rot), hw = (float)w / 2, hd = (float)d / 2, R = Mathf.Sqrt(hw * hw + hd * hd) + 1, l = (float)lw / 2;
            float D(float x, float y) { float u = x - X, v = y - Y, a = Mathf.Abs(u * c + v * s) - hw, b = Mathf.Abs(-u * s + v * c) - hd; return Mathf.Max(a, b); } if (fill != null) Draw(X - R, Y - R, X + R, Y + R, fill.Value, 1, D); if (line != null) Draw(X - R, Y - R, X + R, Y + R, line.Value, 1, (x, y) => Mathf.Abs(D(x, y)) - l);
        }
        public void Path(IList<Pt> p, double w, Color c, double dash = 0, double gap = 0)
        {
            double run = 0; for (int i = 0; i + 1 < p.Count; i++) { double L = U.Dist(p[i], p[i + 1]); if (dash == 0) { Seg(p[i].x, p[i].y, p[i + 1].x, p[i + 1].y, w, c); continue; } for (double t = 0; t < L;) { double m = run % (dash + gap), n = Math.Min(L - t, m < dash ? dash - m : dash + gap - m); if (n < 1e-4) n = 1e-4; if (m < dash) { double a = t / L, b = (t + n) / L; Seg(U.Lerp(p[i].x, p[i + 1].x, a), U.Lerp(p[i].y, p[i + 1].y, a), U.Lerp(p[i].x, p[i + 1].x, b), U.Lerp(p[i].y, p[i + 1].y, b), w, c); } t += n; run += n; } }
        }
        /// <summary>Косая штриховка внутри круга.</summary>
        public void Hatch(double cx, double cy, double r, double step, double w, Color c, float a) { double q = Math.Sqrt(.5); for (double s = -r + step / 2; s < r; s += step) { double L = Math.Sqrt(r * r - s * s), mx = cx - s * q, my = cy + s * q; Seg(mx - L * q, my - L * q, mx + L * q, my + L * q, w, c, a); } }
        public Texture2D Tex() { var t = new Texture2D(W, W, TextureFormat.RGBA32, true) { name = "Карта", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp }; var o = new Color32[W * W]; for (int y = 0; y < W; y++) for (int x = 0; x < W; x++) { var c = px[y * W + x]; o[(W - 1 - y) * W + x] = new Color(c.x, c.y, c.z, 1); } t.SetPixels32(o); t.Apply(true, true); return t; }
    }

    public sealed class TopoMap
    {
        public readonly MapData map; public readonly Texture2D tex;
        public static readonly Dictionary<string, string> RULE = new Dictionary<string, string> { ["nopack"] = "без рюкзака", ["noarmor"] = "без брони" };
        public TopoMap(MapData map)
        {
            this.map = map; float S = (float)map.size; Color H(string c) => V3.Hex(c); var ink = H("#2b2620"); var paper = H("#ece3c8"); var c = new Raster(S > 300 ? 1500 : 1024, S, paper);
            foreach (var p in map.props) if (p.t == "spruce" || p.t == "pine" || p.t == "birch") c.Disc(p.x, p.y, 4.6, H("#b9cd97"));
            // Горизонтали
            const float st = 3; const double STEP = 1.5; int N = (int)(S / st) + 1; double thin = S > 300 ? 1.35 : 1, lo = 1e9, hi = -1e9; var h = new double[N, N]; for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { double v = h[i, j] = map.land.At(i * st, j * st); lo = Math.Min(lo, v); hi = Math.Max(hi, v); } var P = new List<(double x, double y)>(); int q = (int)Math.Ceiling(lo / STEP);
            for (double lv = q * STEP + .01; lv < hi; lv += STEP, q++) for (int j = 0; j < N - 1; j++) for (int i = 0; i < N - 1; i++)
                    {
                        double a = h[i, j], b = h[i + 1, j], d = h[i + 1, j + 1], e = h[i, j + 1]; P.Clear(); if (a > lv != b > lv) P.Add((i + (lv - a) / (b - a), j)); if (b > lv != d > lv) P.Add((i + 1, j + (lv - b) / (d - b))); if (e > lv != d > lv) P.Add((i + (lv - e) / (d - e), j + 1)); if (a > lv != e > lv) P.Add((i, j + (lv - a) / (e - a)));
                        for (int k = 0; k + 1 < P.Count; k += 2) c.Seg(P[k].x * st, P[k].y * st, P[k + 1].x * st, P[k + 1].y * st, (q % 4 != 0 ? .22 : .45) * thin, H("#b98550"), .75f);
                    }
            foreach (var o in map.paint) if (o.k == "rect" && Regex.IsMatch(o.mat ?? "", "concrete|asphalt|gravel|milground")) c.Box(o.x, o.y, o.rot, o.w, o.d, H("#ddd4bd"));
            foreach (var o in map.paint) if (o.k == "line" && o.pts != null) { c.Path(o.pts, o.w * .6, H("#8a7a5e")); c.Path(o.pts, Math.Max(.4, o.w * .6 - 1), H("#f4ecd6")); }
            foreach (var p in map.props) if (p.t == "pond") { c.Disc(p.x, p.y, p.s, H("#a3cbd6")); c.Ring(p.x, p.y, p.s, .6, H("#2f7590")); }
            foreach (var r in map.roads) if (r.mat == "asphalt") c.Path(r.pts, r.w * .95, ink); foreach (var r in map.roads) if (r.mat == "asphalt") c.Path(r.pts, r.w * .62, H("#e2a862")); else c.Path(r.pts, .9, H("#5c4a33"), 4, 2.4);
            void Vec(Prop p, double L, double w, string col) { double a = Math.Cos(p.rot) * L / 2, b = Math.Sin(p.rot) * L / 2; c.Seg(p.x - a, p.y - b, p.x + a, p.y + b, w, H(col)); }
            foreach (var p in map.props) { if (p.t == "picket") Vec(p, p.len > 0 ? p.len : 2.5, .35, "#7a6b55"); else if (p.t == "po2") Vec(p, p.len > 0 ? p.len : 3, .7, "#514840"); else if (p.t == "rails") { double L = p.len > 0 ? p.len : 9; Vec(p, L, 1.7, "#2b2620"); double ax = Math.Cos(p.rot), ay = Math.Sin(p.rot); for (double u = -L / 2; u < L / 2; u += 4.4) c.Seg(p.x + ax * u, p.y + ay * u, p.x + ax * Math.Min(L / 2, u + 2.2), p.y + ay * Math.Min(L / 2, u + 2.2), 1.1, H("#f3ebd4")); }
                else if (Regex.IsMatch(p.t, "boxcar|cistern|cargo|garage|truck|tractor|heli|btr")) c.Box(p.x, p.y, p.rot, 5.5, 2.4, H("#6d6050")); else if (Regex.IsMatch(p.t, "tower|chimney|pylon|vtank")) { c.Disc(p.x, p.y, p.t == "vtank" ? 2.4 : 1.5, ink); c.Disc(p.x, p.y, .6, paper); } else if (p.t == "well") { c.Disc(p.x, p.y, 1.1, H("#2f7590")); c.Disc(p.x, p.y, .5, paper); } }
            foreach (var b in map.buildings) c.Box(b.x, b.y, b.rot, b.w, b.d, H(b.kind == "house" ? "#6b5344" : b.kind == "lab" ? "#8b4636" : "#3f3832"), ink);
            var A = map.areas.Find(a => a.infected); if (A != null) { c.Disc(A.x, A.y, A.r, H("#ce9a20"), .2f); c.Hatch(A.x, A.y, A.r, 4.6, .8, H("#b03c18"), .62f); c.Ring(A.x, A.y, A.r, 1.4, H("#b5341c")); }
            tex = c.Tex();
        }
        /// <summary>Цвета стрелок на карте, миникарте и компасе: игрок, его отряд, товарищ без связи.</summary>
        public const string ME = "#e0301a", MATE = "#1a7ae0", AWAY = "#6f6a60";
        /// <summary>Знаки Окон, места нарядов, зонда и отряда. yaw есть только у стрелок: туда смотрит человек.</summary>
        public static IEnumerable<(string id, double x, double y, string glyph, string bg, string text, float? yaw)> Marks(RaidRoom r)
        {
            foreach (var e in r.exits) { bool on = r.ExitOpen(e); yield return ("e" + e.id, e.x, e.y, e.rule ?? "window", on ? e.rule != null ? "#c0651d" : "#2f6d4a" : AWAY, e.rule != null ? RULE[e.rule] : on ? "выход" : null, null); }
            foreach (var m in r.marks) yield return ("m" + m.id, m.x, m.y, "quest", "#b5341c", "", null); if (r.probe != null && r.conts.Contains(r.probe)) yield return ("p", r.probe.x, r.probe.y, "probe", "#2b5f86", "зонд", null);
            foreach (var p in r.players.Values) if (p.mate && !p.gone) { if (p.dead) yield return (p.id, p.x, p.y, "skull", AWAY, p.nick, null); else yield return (p.id, p.x, p.y, "arrow", p.online ? MATE : AWAY, p.nick, (float)p.yaw); }
        }
    }

    /// <summary>Стрелка человека на карте. Светлая обводка с тёмным краем видна и на бумаге, и на лесу, и на крыше.</summary>
    sealed class Pointer : VisualElement
    {
        public Pointer(string color, float size)
        {
            pickingMode = PickingMode.Ignore; style.position = Position.Absolute; style.width = style.height = size; style.translate = new Translate(Length.Percent(-50), Length.Percent(-50)); var col = V3.Hex(color);
            generateVisualContent += c =>
            {
                var p = c.painter2D; float k = size / 2; Vector2 V(float x, float y) => new Vector2(k + x * k, k + y * k); void Way() { p.BeginPath(); p.MoveTo(V(0, -.8f)); p.LineTo(V(.58f, .66f)); p.LineTo(V(0, .34f)); p.LineTo(V(-.58f, .66f)); p.ClosePath(); }
                p.lineJoin = LineJoin.Round; p.strokeColor = new Color(.1f, .08f, .06f, .9f); p.lineWidth = size * .2f; Way(); p.Stroke(); p.strokeColor = new Color(1, .98f, .92f); p.lineWidth = size * .125f; Way(); p.Stroke(); p.fillColor = col; Way(); p.Fill();
            };
        }
        /// <summary>Поворачивает стрелку по взгляду. Угол в радианах, как в правилах: ноль смотрит на восток.</summary>
        public void Turn(float yaw) => style.rotate = new Rotate(new Angle(yaw * Mathf.Rad2Deg + 90));
    }

    /// <summary>Набор знаков, который переставляется без пересоздания.</summary>
    sealed class Signs
    {
        readonly VisualElement host; readonly float size; readonly Dictionary<string, (VisualElement e, string look)> all = new Dictionary<string, (VisualElement, string)>(); readonly HashSet<string> live = new HashSet<string>();
        public Signs(VisualElement host, float size) { this.host = host; this.size = size; }
        public void Begin() => live.Clear();
        /// <summary>yaw: куда повернуть стрелку. На компасе стрелка всегда смотрит вверх, на шкалу.</summary>
        public void Put(string id, string glyph, string bg, float x, float y, float a = 1, float? yaw = null)
        {
            live.Add(id); string look = glyph + bg; if (!all.TryGetValue(id, out var q) || q.look != look) { q.e?.RemoveFromHierarchy(); q = (glyph == "arrow" ? new Pointer(bg, size * 1.5f) : Ui.Sign(glyph, bg, size), look); host.hierarchy.Add(q.e); all[id] = q; }
            q.e.Put(x, y); q.e.style.opacity = a; if (yaw is float t && q.e is Pointer n) n.Turn(t);
        }
        public void End() { foreach (var id in all.Keys.Where(k => !live.Contains(k)).ToList()) { all[id].e.RemoveFromHierarchy(); all.Remove(id); } }
    }
}
