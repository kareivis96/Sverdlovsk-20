// Оружие в сборе: корпус, надульник, рукоятка, магазин и прицел из отдельных моделей. Модели готовит Tools/guns.mjs.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace S20.Client
{
    /// <summary>Прицельное приспособление модели. Числа в сантиметрах модели.</summary>
    public struct Sight
    {
        /// <summary>Высота линии прицеливания, увеличение, расстояние от глаза до начала ствольной коробки в метрах.</summary>
        public float line, zoom, eye; /// <summary>Коллиматор с красной точкой; голографический с кольцом; оптика; подсветка сетки.</summary>
        public bool dot, ring, scope, lit; /// <summary>Отверстие, которого нет в модели: прорезь целика, окно коллиматора.</summary>
        public Vector4 a0, a1; /// <summary>Мушка, если в модели её нет: x, низ, верх.</summary>
        public Vector3? post; /// <summary>Окуляр оптики: где кончается труба и радиус линзы.</summary>
        public float rear, lens; /// <summary>Какую долю высоты экрана занимает линза у глаза.</summary>
        public const float SIZE = .66f;

        static Sight Iron(float line, float zoom = 1.3f, float eye = .17f) => new Sight { line = line, zoom = zoom, eye = eye };
        /// <summary>Прорезь: от x0 до x1, всё выше y0, полуширина w.</summary>
        Sight Notch(float x0, float x1, float y0, float w) { a0 = new Vector4(x0, x1, y0 + 3, w); a1 = new Vector4(3, 0, 0, 0); return this; }
        /// <summary>Закрывает прорезь сверху: получается диоптр.</summary>
        Sight Rim(float half) { a0.z += half - a1.x; a1.x = half; return this; }
        /// <summary>Мушка и целик самого оружия.</summary>
        public static Sight Iron(string b)
        {
            switch (b)
            {
                case "ak74": case "vityaz": case "saiga": return Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f);
                case "aks74u": { var s = Iron(4.5f).Notch(22.4f, 23.6f, 3.95f, .42f); s.post = new Vector3(41.8f, 3, 4.45f); return s; }
                case "m4": return Iron(6.25f).Notch(2.5f, 12.5f, 5.3f, .45f).Rim(1.15f);
                case "mp5": return Iron(5.6f);
                case "ppsh": return Iron(5.02f);
                case "sks": { var s = Iron(4.45f, 1.9f); s.post = new Vector3(72.5f, 2, 4.4f); return s; }
                case "sv98": return Iron(4.6f, 1.9f).Notch(21, 23, 4.2f, .4f);
                case "mr133": return Iron(3.5f, 1.2f);
                case "pm": return Iron(3.48f, 1.2f, .5f);
                case "glock": return Iron(4.02f, 1.2f, .5f).Notch(-.8f, .8f, 3.55f, .32f);
                default: return Iron(4);
            }
        }
        /// <summary>Прицел-обвес на планке at. m: размеры его модели.</summary>
        public static Sight Of(ItemDef d, Vector2 at, J m, bool pistol)
        {
            float x = at.x, y = at.y; if (d.kind == "optic")
            { // Глаз стоит так, чтобы линза заняла на экране SIZE
                float len = (float)m["len"].num, r = (float)m["bell"].num * .78f, end = x - len / 2 - .1f; return new Sight { line = y + (float)m["y"].num, zoom = (float)d.fx["zoom"], scope = true, lit = d.tier >= 4, rear = end, lens = r, eye = r * Hands.GS / (SIZE * Mathf.Tan(Hands.ADS * Mathf.Deg2Rad / 2)) - end * Hands.GS };
            }
            bool holo = d.kind == "holo"; if (pistol) return new Sight { line = y + (holo ? 2.75f : 2.05f), zoom = 1.25f, eye = .48f, dot = true, ring = holo, a0 = holo ? new Vector4(x - .8f, x + 3, y + 2.75f, 1.05f) : new Vector4(x - 1.4f, x + 2.4f, y + 2.05f, .85f), a1 = new Vector4(holo ? 1.2f : .95f, 0, 0, 0) };
            return holo ? new Sight { line = y + 3.85f, zoom = 1.4f, eye = .15f, dot = true, ring = true, a0 = new Vector4(x - .9f, x + 4.6f, y + 3.85f, 1.25f), a1 = new Vector4(1.5f, 0, 0, 0) } : new Sight { line = y + 2.6f, zoom = 1.4f, eye = .15f, dot = true, a0 = new Vector4(x - 4, x + 6, y + 2.6f, 1.6f), a1 = new Vector4(0, 1, 0, 0) };
        }
    }

    /// <summary>Точки оружия в сантиметрах модели.</summary>
    public sealed class GunMeta
    {
        public Vector2 grip, fore, mag; public Vector3? muzzle, laser; public bool pistol, knife;
        public GunMeta(J j) { Vector3 V(string k) { var a = j[k].arr; return new Vector3((float)a[0].num, (float)a[1].num, a.Count > 2 ? (float)a[2].num : 0); } bool H(string k) => j.Has(k) && j[k]?.arr != null; grip = V("grip"); fore = H("fore") ? (Vector2)V("fore") : grip; mag = H("mag") ? (Vector2)V("mag") : grip; if (H("muzzle")) muzzle = V("muzzle"); if (H("laser")) laser = V("laser"); pistol = j.B("pistol"); knife = j.B("knife"); }
    }

    /// <summary>Оружие или нож с тем, что на нём стоит.</summary>
    public sealed class GunKit
    {
        public readonly string key; public readonly GunMeta meta; public readonly Sight sight; readonly MeshPack pack; readonly List<(string k, Vector2 at)> parts = new List<(string, Vector2)>(); readonly string magazine; Mesh body, all;
        /// <summary>Как левая рука держит цевьё: ладонью снизу или кулаком за вертикальную рукоятку; наклон ладони.</summary>
        public readonly bool fist; public readonly float tilt;
        internal GunKit(MeshPack p, string key, ItemDef d, string[] mods)
        {
            pack = p; this.key = key; string k = d.@base + "|" + d.tier; var j = p.meta["guns"][k]; meta = new GunMeta(j); void Put(string part, Vector2 at = default) { if (p.Has(part)) parts.Add((part, at)); } Put("gun|" + k); if (meta.knife) return;
            Vector2 At(J o, string n) { var a = o[n].arr; return new Vector2((float)a[0].num, (float)a[1].num); } ItemDef Mod(int i) => mods?[i] is string id ? Data.items[id] : null; ItemDef mz = Mod(0), gr = Mod(1), mg = Mod(2), st = Mod(3);
            if (mz != null) { string n = $"{mz.kind}|{d.cls}|{mz.tier}"; var at = At(j, "muz"); Put(n, at); meta.muzzle = at + new Vector2((float)p.meta["mods"][n]["len"].num, 0); } else if (p.Has("dev|" + k)) { var at = At(j, "muz"); Put("dev|" + k, at); meta.muzzle = at + new Vector2((float)j["dev"].num, 0); }
            if (gr != null) { string n = gr.kind + "|" + gr.tier; var at = At(j, "under"); Put(n, at); meta.fore = at + At(p.meta["mods"][n], "hold"); fist = gr.kind == "rk"; tilt = fist ? 0 : -.3f; }
            if (st != null) { string n = st.kind + "|" + st.tier + (meta.pistol && st.kind != "optic" ? "|p" : ""); var at = At(j, "rail"); Put("plate|" + k); Put(n, at); sight = Sight.Of(st, at, p.meta["mods"][n], meta.pistol); } else { Put("iron|" + k); sight = Sight.Iron(d.@base); }
            string m = mg != null ? $"{mg.kind}|{d.@base}|{mg.tier}" : "stock|" + k; if (p.Has(m)) magazine = m;
        }
        /// <summary>Всё, кроме магазина. Магазин отдельно, чтобы его можно было вынуть.</summary>
        public Mesh Body => body ? body : body = pack.Join(key + "|корпус", parts);
        public Mesh Mag => magazine != null ? pack.Get(magazine) : null;
        public Mesh All => all ? all : all = magazine != null ? pack.Join(key, Everything) : Body;
        List<(string k, Vector2 at)> Everything => magazine != null ? parts.Append((magazine, default)).ToList() : parts;
        /// <summary>Границы модели после поворота m.</summary>
        public Bounds Span(Matrix4x4 m) => pack.Span(Everything, m);
    }

    /// <summary>Иконки оружия с обвесами. Снимаются в игре тем же светом, что и готовые, и остаются в памяти до выхода.</summary>
    public static class GunIcons
    {
        public static Lib lib; static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>(); static Material mat; const int CELL = 96;
        public static Texture2D Get(ItemDef d, string[] mods)
        {
            var kit = lib.Gun(d, mods); if (cache.TryGetValue(kit.key, out var t) && t) return t; if (!mat) mat = Lib.New("Icon"); int W = d.w * CELL, H = d.h * CELL;
            // Поворот и поля такие же, как у готовых иконок в Tools/export-page.mjs. Ось Z у модели отражена
            var M = Matrix4x4.Rotate(Quaternion.AngleAxis(.16f * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(-.24f * Mathf.Rad2Deg, Vector3.up)) * Matrix4x4.Scale(new Vector3(1, 1, -1)); var b = kit.Span(M); float k = Mathf.Max(b.size.x / W, b.size.y / H) / .88f / 2; var c = b.center;
            var P = GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(c.x - W * k, c.x + W * k, c.y - H * k, c.y + H * k, -500 - c.z, 500 - c.z), true); var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 8); mat.SetMatrix("_IconM", M); mat.SetMatrix("_IconP", P);
            var cb = new CommandBuffer { name = "Иконка" }; cb.SetRenderTarget(rt); cb.ClearRenderTarget(true, true, Color.clear); cb.DrawMesh(kit.All, Matrix4x4.identity, mat, 0, 0); Graphics.ExecuteCommandBuffer(cb); cb.Release();
            var was = RenderTexture.active; RenderTexture.active = rt; t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = kit.key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear }; t.ReadPixels(new Rect(0, 0, W, H), 0, 0, false); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
            // По краям цвет смешан с пустотой: возвращаем его, чтобы не было тёмной каймы
            var px = t.GetPixels(); for (int i = 0; i < px.Length; i++) { float a = px[i].a; if (a > 0 && a < 1) { px[i].r = Mathf.Min(1, px[i].r / a); px[i].g = Mathf.Min(1, px[i].g / a); px[i].b = Mathf.Min(1, px[i].b / a); } } t.SetPixels(px); t.Apply(true, true); return cache[kit.key] = t;
        }
    }
}
