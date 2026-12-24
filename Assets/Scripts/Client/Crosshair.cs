// Перекрестие, метка попадания, прицельные сетки и окуляр. Рисуется линиями поверх картинки, размеры в точках экрана высотой 1080.
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace S20.Client
{
    /// <summary>Перекрестие по настройкам игрока. Тот же элемент показан в окне настроек.</summary>
    public sealed class Crosshair : VisualElement
    {
        public static readonly string[] SHAPES = { "крест", "крест без верхней линии", "круг", "уголок", "только точка" };
        public static readonly int[] COLORS = { 0xE8F0E0, 0x7CFF6B, 0x4FE3FF, 0xFFE14D, 0xFF9A3D, 0xFF4A36, 0xFF6BD6, 0x101410 };
        readonly Settings s; float gap, alpha = 1; bool dot;
        public Crosshair(Settings s) { this.s = s; pickingMode = PickingMode.Ignore; style.position = Position.Absolute; style.left = style.right = style.top = style.bottom = 0; generateVisualContent += c => { var r = contentRect; if (alpha > .01f) Paint(c.painter2D, new Vector2(Mathf.Round(r.width / 2), Mathf.Round(r.height / 2))); }; }
        /// <summary>spread: насколько линии разошлись из-за разброса. only: оставить одну точку.</summary>
        public void Set(float spread, float a, bool only) { if (Mathf.Abs(spread - gap) < .25f && Mathf.Abs(a - alpha) < .02f && only == dot) return; gap = spread; alpha = a; dot = only; MarkDirtyRepaint(); }
        public void Redraw() => MarkDirtyRepaint();

        void Paint(Painter2D p, Vector2 c)
        {
            var col = V3.Hex(s.crossColor); col.a = s.crossA * alpha; var dark = new Color(0, 0, 0, col.a * .75f); float o = s.crossLine, w = s.crossW, g = s.crossGap + gap, L = s.crossLen; p.lineCap = LineCap.Butt; p.lineJoin = LineJoin.Miter;
            void Line(Vector2 a, Vector2 b) { p.BeginPath(); p.MoveTo(c + a); p.LineTo(c + b); p.Stroke(); }
            void Shape(float x)
            { // x: припуск обводки
                p.lineWidth = w + x * 2; if (dot || s.cross == 4 || L < .5f && s.cross != 2) return;
                if (s.cross == 2) { p.BeginPath(); p.Arc(c, g + L, 0, 360); p.ClosePath(); p.Stroke(); return; }
                if (s.cross == 3) { p.BeginPath(); p.MoveTo(c + new Vector2(-L - x * .7f, g + L + x * .7f)); p.LineTo(c + new Vector2(0, g)); p.LineTo(c + new Vector2(L + x * .7f, g + L + x * .7f)); p.Stroke(); return; }
                Line(new Vector2(g - x, 0), new Vector2(g + L + x, 0)); Line(new Vector2(-g + x, 0), new Vector2(-g - L - x, 0)); Line(new Vector2(0, g - x), new Vector2(0, g + L + x)); if (s.cross == 0) Line(new Vector2(0, -g + x), new Vector2(0, -g - L - x));
            }
            float d = dot || s.cross == 4 ? Mathf.Max(3, s.crossDot) : s.crossDot; void Dot(float x) { if (d < .5f) return; p.BeginPath(); p.Arc(c, d / 2 + x, 0, 360); p.ClosePath(); p.Fill(); }
            if (o > 0) { p.strokeColor = p.fillColor = dark; Shape(o); Dot(o); } p.strokeColor = p.fillColor = col; Shape(0); Dot(0);
        }
    }

    /// <summary>Метка попадания: белая, при попадании в голову оранжевая, при убийстве красная.</summary>
    public sealed class HitMark : VisualElement
    {
        float left, size; Color col;
        public HitMark() { pickingMode = PickingMode.Ignore; style.position = Position.Absolute; style.left = style.right = style.top = style.bottom = 0; style.opacity = 0; generateVisualContent += c => { var p = c.painter2D; var m = contentRect.size / 2; p.lineCap = LineCap.Butt; foreach (bool back in new[] { true, false }) { p.lineWidth = back ? 5 : 2.5f; p.strokeColor = back ? new Color(0, 0, 0, .55f) : col; foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) { var d = new Vector2(x, y); p.BeginPath(); p.MoveTo(m + d * (7 - (back ? 1 : 0))); p.LineTo(m + d * (7 + size + (back ? 1 : 0))); p.Stroke(); } } }; }
        public void Show(bool head, bool kill) { if (!kill && left > .2f && col.g < .5f) return; col = V3.Hex(kill ? "#ff4a30" : head ? "#ffb04a" : "#f4f1e4"); size = kill ? 12 : 8; left = kill ? .45f : .28f; MarkDirtyRepaint(); }
        public void Tick(float dt) { if (left <= 0) return; left -= dt; style.opacity = Mathf.Clamp01(left * 6); }
    }

    /// <summary>Марка прицела: точка коллиматора, сетка оптики в круглом окуляре, шкала бинокля.</summary>
    public sealed class Reticle : VisualElement
    {
        int kind, tier; float alpha;
        public Reticle() { pickingMode = PickingMode.Ignore; style.position = Position.Absolute; style.left = style.right = style.top = style.bottom = 0; generateVisualContent += c => { if (kind > 0) Paint(c.painter2D, contentRect.size); }; }
        public void Set(Hands h)
        {
            int k = h?.def == null || h.ads < .7f ? 0 : h.sight.scope ? h.ads < .82f ? 0 : h.def.cat == "optic" ? 4 : 3 : h.sight.dot ? h.def.tier == 3 || h.def.cls == "pistol" ? 1 : 2 : 0; float a = k == 0 ? 0 : k > 2 ? 1 : Mathf.Clamp01((h.ads - .7f) * 4); int t = h?.def?.tier ?? 0; if (k == kind && Mathf.Abs(a - alpha) < .02f && t == tier) return; kind = k; alpha = a; tier = t; MarkDirtyRepaint();
        }
        void Paint(Painter2D p, Vector2 s)
        {
            var c = s / 2; void Line(float x0, float y0, float x1, float y1) { p.BeginPath(); p.MoveTo(c + new Vector2(x0, y0)); p.LineTo(c + new Vector2(x1, y1)); p.Stroke(); } void Disc(Vector2 q, float r) { p.BeginPath(); p.Arc(q, r, 0, 360); p.ClosePath(); p.Fill(); } p.lineCap = LineCap.Butt;
            var red = new Color(1, .16f, .08f, alpha);
            if (kind <= 2)
            {
                p.fillColor = new Color(1, .1f, .05f, .16f * alpha); Disc(c, 7); p.fillColor = red; Disc(c, 2.4f); if (kind == 1) return; p.strokeColor = red; p.lineWidth = 1.6f; p.BeginPath(); p.Arc(c, 30, 0, 360); p.ClosePath(); p.Stroke(); foreach (int k in new[] { -1, 1 }) { Line(k * 26, 0, k * 36, 0); Line(0, k * 26, 0, k * 36); } return;
            }
            // Окуляр: всё вокруг него чёрное, край мягкий
            float R = s.y * (kind == 4 ? .43f : .455f), X = kind == 4 ? s.y * .27f : 0; p.fillColor = Color.black; p.BeginPath(); p.MoveTo(Vector2.zero); p.LineTo(new Vector2(s.x, 0)); p.LineTo(s); p.LineTo(new Vector2(0, s.y)); p.ClosePath(); float t = X > 0 ? Mathf.Acos(X / R) * Mathf.Rad2Deg : 0;
            void Glass(float r) { if (X <= 0) { p.Arc(c, r, 0, 360); p.ClosePath(); return; } float q = Mathf.Acos(Mathf.Min(1, X / r)) * Mathf.Rad2Deg; p.Arc(c + new Vector2(X, 0), r, 180 + q, 540 - q); p.Arc(c - new Vector2(X, 0), r, q, 360 - q); p.ClosePath(); }
            p.MoveTo(X > 0 ? c + new Vector2(0, -R * Mathf.Sin(t * Mathf.Deg2Rad)) : c + new Vector2(R, 0)); Glass(R); p.Fill(FillRule.OddEven); for (int i = 0; i < 9; i++) { p.strokeColor = new Color(0, 0, 0, .42f - i * .045f); p.lineWidth = 7; p.BeginPath(); Glass(R - 3 - i * 6); p.Stroke(); }
            var ink = new Color(.03f, .03f, .02f, .92f); p.strokeColor = ink; float u = s.y / 1080;
            if (kind == 4)
            { // деления бинокля
                p.lineWidth = 1.5f * u; Line(-160 * u, 0, 160 * u, 0); for (int i = -8; i <= 8; i++) Line(i * 20 * u, 0, i * 20 * u, (i % 2 == 0 ? -14 : -8) * u); Line(0, -44 * u, 0, 30 * u); return;
            }
            // Сетка по образцу ПСО: угольники по дальности и шкала боковых поправок
            p.lineWidth = 2 * u; for (int i = 0; i < 4; i++) { float y = i * 44 * u, w = (i == 0 ? 13 : 9) * u; p.strokeColor = i == 0 && tier >= 4 ? red : ink; p.BeginPath(); p.MoveTo(c + new Vector2(-w, y + w * 1.15f)); p.LineTo(c + new Vector2(0, y)); p.LineTo(c + new Vector2(w, y + w * 1.15f)); p.Stroke(); }
            p.strokeColor = ink; for (int i = 1; i <= 10; i++) foreach (int k in new[] { -1, 1 }) Line(k * i * 22 * u, 0, k * i * 22 * u, (i % 5 == 0 ? 16 : 9) * u); foreach (int k in new[] { -1, 1 }) { Line(k * 230 * u, 0, k * R * .98f, 0); } Line(0, 190 * u, 0, R * .98f);
        }
    }
}
