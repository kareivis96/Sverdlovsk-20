// Мир по данным карты: земля, стены, крыши, полы, пруд, объекты и трава.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace S20.Client
{
    /// <summary>Общие ресурсы сцены: модели, поверхности, материалы. Создаётся один раз.</summary>
    public sealed class Lib
    {
        public readonly MeshPack props = new MeshPack("Models/props"), actors = new MeshPack("Models/actors"); readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(); readonly J metres; public readonly Texture2D detail;
        public Lib()
        {
            metres = J.Parse(Resources.Load<TextAsset>("Surfaces/metres").text); detail = new Texture2D(1024, 1024, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "Детали" };
            var raw = Resources.Load<TextAsset>("Surfaces/detail").bytes; detail.SetPixelData(raw, 0); detail.Apply(true, true); Shader.SetGlobalTexture("_S20Det", detail);
        }
        public static Material New(string shader) { var s = Resources.Load<Shader>("Shaders/" + shader); if (!s) throw new Exception("Нет шейдера " + shader); return new Material(s) { name = shader, enableInstancing = true }; }
        public Material Memo(string k, Func<Material> f) { if (!mats.TryGetValue(k, out var m)) mats[k] = m = f(); return m; }
        public static Texture2D Tex(string path) => Resources.Load<Texture2D>(path);
        public Material Surface(string shader, string name)
        {
            var m = New(shader); m.SetTexture("_MainTex", Tex("Surfaces/" + name)); m.SetTexture("_NormTex", Tex("Surfaces/" + name + "_n")); m.SetFloat("_TexM", 1f / (float)metres[name].num); return m;
        }
        public Material Prop => Memo("prop", () => New("Prop"));
        public Material Item => Memo("item", () => New("Item"));

        static readonly Dictionary<string, string> LOGS = new Dictionary<string, string> { ["log"] = "#8d6d4e", ["logblue"] = "#6a8a98", ["loggreen"] = "#71886c" };
        public static bool IsLog(string m) => m != null && LOGS.ContainsKey(m);
        /// <summary>Двухцветная окраска: масляная краска до 1.45 м, выше побелка, между ними полоса.</summary>
        static readonly Dictionary<string, string[]> PAINT = new Dictionary<string, string[]> { ["house"] = new[] { "#8aa39a", "#cfc7b2", "#7a5a44" }, ["factory"] = new[] { "#5f8072", "#bdb8a8", "#3f5a50" }, ["shop"] = new[] { "#6f8d8a", "#c5c0b0", "#4a5f5c" }, ["barracks"] = new[] { "#6d8a93", "#cac5b5", "#46606a" }, ["lab"] = new[] { "#8fa59b", "#c2c8be", "#5f7a70" }, ["bar"] = new[] { "#48665a", "#c3b288", "#8a4a30" } };
        public Material Inner(string kind) => Memo("in:" + kind, () => { var p = PAINT.TryGetValue(kind, out var q) ? q : PAINT["house"]; var m = Surface("Wall", kind == "lab" ? "lab" : "plaster"); m.SetFloat("_Paint", 1); m.SetColor("_Lo", V3.Hex(p[0])); m.SetColor("_Hi", V3.Hex(p[1])); m.SetColor("_Line", V3.Hex(p[2])); m.SetFloat("_Rough", .7f); return m; });
        public Material Outer(string mat) => Memo("out:" + mat, () =>
        {
            if (LOGS.TryGetValue(mat, out var c)) { var l = Surface("Wall", "log"); l.SetColor("_Color", V3.Hex(c)); return l; }
            var m = Surface("Wall", mat == "brick" || mat == "silicate" || mat == "plank" || mat == "metal" || mat == "arch" || mat == "concrete" ? mat : "plaster"); if (mat == "metal" || mat == "arch") { m.SetFloat("_Rough", .62f); m.SetFloat("_Metal", .25f); } return m;
        });
        public Material Plain(string color) => Memo("plain:" + color, () => { var m = New("Plain"); m.SetColor("_Color", V3.Hex(color)); return m; });
        public Material FloorMat(string f) => Memo("fl:" + f, () => { string n = f == "shop" ? "shop" : f == "concrete" ? "concfloor" : f == "tile" ? "tilefloor" : f == "lab" ? "labfloor" : f == "barfloor" ? "barfloor" : "planks"; var m = Surface("Floor", n); m.SetFloat("_Rough", f == "barfloor" ? .5f : f == "lab" || f == "tile" ? .55f : .85f); return m; });
        public Material Sign(int i) => Memo("sign:" + i, () => { var m = New("Roof"); m.SetTexture("_MainTex", Tex("Signs/sign" + i)); m.SetFloat("_TexM", 1); m.SetFloat("_Rough", .75f); return m; });
    }

    public sealed class World
    {
        sealed class Roof { public Building b; public Material[] mats; public Renderer[] rends; public float fade = 1; }
        public readonly MapData map; public readonly Transform root; readonly Lib lib; readonly List<Roof> roofs = new List<Roof>(); public GroundPainter ground; public Building at;
        public int count; Mesh tuft; Material tuftMat; readonly List<Matrix4x4[]> grass = new List<Matrix4x4[]>(); readonly List<int> grassN = new List<int>(); Noise gn; double tx = 1e9, ty = 1e9;
        readonly Dictionary<long, List<GameObject>> small = new Dictionary<long, List<GameObject>>();

        public World(MapData map, Lib lib, Transform parent)
        {
            this.map = map; this.lib = lib; root = new GameObject("Мир").transform; root.SetParent(parent, false); double S = map.size;
            ground = new GroundPainter(map); Shader.SetGlobalVector("_S20Ground", new Vector4((float)S, 0, 0, 0));
            { var t = new Tris(); float a = -90, b = (float)S + 90; t.Quad(new Vector3(a, 0, b), new Vector3(b, 0, b), new Vector3(b, 0, a), new Vector3(a, 0, a), Vector3.up, default, default, default, default); var m = Lib.New("Ground"); m.SetTexture("_MainTex", ground.color); m.SetTexture("_WgtTex", ground.weight); Make("Земля", t.Build("Земля"), m, root, false); }
            foreach (var B in map.buildings) Floor(B); Walls(); for (int i = 0; i < map.buildings.Count; i++) if (map.buildings[i].roof != "none") BuildRoof(map.buildings[i], i);
            Props(); gn = new Noise((map.seed & 0xfff) + 9); tuft = Tuft(); tuftMat = Lib.New("Grass"); tuftMat.SetTexture("_MainTex", ground.color);
            if (lib.props.missing.Count > 0) Debug.LogWarning("Не хватает моделей: " + string.Join(", ", lib.props.missing));
        }
        GameObject Make(string name, Mesh mesh, Material mat, Transform parent, bool shadow = true)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; return g;
        }
        static Vector2 U2(double u, double v) => new Vector2((float)u, (float)v);

        void Floor(Building B)
        {
            var t = new Tris(); float a = (float)B.w / 2, b = (float)B.d / 2; Vector4 E(float x, float z) => new Vector4(x, z, a, b);
            t.Quad(new Vector3(-a, 0, b), new Vector3(a, 0, b), new Vector3(a, 0, -b), new Vector3(-a, 0, -b), Vector3.up, E(-a, b), E(a, b), E(a, -b), E(-a, -b)); var g = Make("Пол", t.Build(), lib.FloorMat(B.floor), root, false); g.transform.SetPositionAndRotation(V3.At(B.x, B.y, .02), V3.Yaw(B.rot));
        }

        /* ---------- Стены ---------- */
        void Walls()
        {
            var by = new Dictionary<string, Tris>(); Tris Get(int b, string k) { string id = b + "|" + k; if (!by.TryGetValue(id, out var t)) by[id] = t = new Tris(); return t; }
            foreach (var w in map.walls)
            {
                var B = w.b >= 0 ? map.buildings[w.b] : null; double c = Math.Cos(w.rot), s = Math.Sin(w.rot), L = w.len / 2, H = w.th / 2, y0 = w.y0, y1 = w.y0 + w.h, uo = w.x * c + w.y * s;
                Vector3 T(double x, double y, double z) => new Vector3((float)(w.x + x * c - z * s), (float)y, (float)(w.y + x * s + z * c)); Vector3 D(double x, double y, double z) => new Vector3((float)(x * c - z * s), (float)y, (float)(x * s + z * c));
                string kind = B == null ? "house" : B.kind == "factory" || B.kind == "shop" || B.kind == "barracks" || B.kind == "lab" || B.kind == "bar" ? B.kind : "house"; bool sheet = w.mat == "metal" || w.mat == "arch" || w.mat == "plank";
                string inner = sheet ? "o:" + w.mat : "i:" + kind, outer = w.part || w.mat == "bar" ? inner : "o:" + w.mat; Tris I = Get(w.b, inner), O = Get(w.b, outer), top = Get(w.b, "top");
                I.Quad(T(-L, y0, H), T(L, y0, H), T(L, y1, H), T(-L, y1, H), D(0, 0, 1), U2(uo - L, y0), U2(uo + L, y0), U2(uo + L, y1), U2(uo - L, y1));
                if (Lib.IsLog(w.mat) && !w.part)
                { // сруб: каждый венец это выпуклая полоса
                    const double Q = .245; const int seg = 6;
                    for (int k = (int)Math.Floor(y0 / Q); k * Q < y1 - .01; k++)
                    {
                        double cy = (k + .5) * Q;
                        for (int i = 0; i < seg; i++)
                        {
                            double a = -Math.PI / 2 + (double)i / seg * Math.PI, b = a + Math.PI / seg, ya = U.Clamp(cy + Math.Sin(a) * Q / 2, y0, y1), yb = U.Clamp(cy + Math.Sin(b) * Q / 2, y0, y1); if (yb - ya < .002) continue;
                            double za = -H - Math.Cos(a) * .1, zb = -H - Math.Cos(b) * .1, m = (a + b) / 2, va = k * .6 + i * .08, vb = va + .08; O.Quad(T(L, ya, za), T(-L, ya, za), T(-L, yb, zb), T(L, yb, zb), D(0, Math.Sin(m), -Math.Cos(m)), U2(uo + L, va), U2(uo - L, va), U2(uo - L, vb), U2(uo + L, vb));
                        }
                    }
                }
                else O.Quad(T(L, y0, -H), T(-L, y0, -H), T(-L, y1, -H), T(L, y1, -H), D(0, 0, -1), U2(uo + L, y0), U2(uo - L, y0), U2(uo - L, y1), U2(uo + L, y1));
                O.Quad(T(L, y0, H), T(L, y0, -H), T(L, y1, -H), T(L, y1, H), D(1, 0, 0), U2(0, y0), U2(w.th, y0), U2(w.th, y1), U2(0, y1)); O.Quad(T(-L, y0, -H), T(-L, y0, H), T(-L, y1, H), T(-L, y1, -H), D(-1, 0, 0), U2(0, y0), U2(w.th, y0), U2(w.th, y1), U2(0, y1));
                top.Quad(T(-L, y1, H), T(L, y1, H), T(L, y1, -H), T(-L, y1, -H), Vector3.up, U2(0, 0), U2(1, 0), U2(1, 1), U2(0, 1)); if (y0 > 0) O.Quad(T(-L, y0, -H), T(L, y0, -H), T(L, y0, H), T(-L, y0, H), Vector3.down, U2(0, 0), U2(w.len, 0), U2(w.len, w.th), U2(0, w.th));
            }
            for (int b = 0; b < map.buildings.Count; b++) LogEnds(map.buildings[b], b, Get);
            foreach (var kv in by)
            {
                if (kv.Value.Empty) continue; string k = kv.Key.Substring(kv.Key.IndexOf('|') + 1); var mat = k == "top" ? lib.Plain("#2a2622") : k == "end" ? lib.Plain("#b0925f") : k[0] == 'i' ? lib.Inner(k.Substring(2)) : lib.Outer(k.Substring(2)); Make("Стены " + kv.Key, kv.Value.Build(), mat, root, k != "top");
            }
        }
        /// <summary>Концы брёвен на углах срубов.</summary>
        void LogEnds(Building B, int b, Func<int, string, Tris> get)
        {
            string m = map.walls.Find(w => w.b == b && !w.part)?.mat; if (!Lib.IsLog(m)) return; Tris O = get(b, "o:" + m), E = get(b, "end"); double c = Math.Cos(B.rot), s = Math.Sin(B.rot); const double D = .245;
            Vector3 N(double x, double y, double z) => new Vector3((float)(x * c - z * s), (float)y, (float)(x * s + z * c));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) for (int k = 0; k * D < B.h - .1; k++)
            {
                bool along = (k + (sx * sz > 0 ? 1 : 0)) % 2 == 1; double cy = (k + .5) * D, dx = along ? sx : 0, dz = along ? 0 : sz, ex = along ? 0 : sx, ez = along ? sz : 0, X = sx * B.w / 2, Z = sz * B.d / 2; bool flip = (along ? sx * sz : -sx * sz) > 0;
                Vector3 P(double t, double a) { double q = Math.Cos(a) * .122, lx = X + dx * t + ex * q, lz = Z + dz * t + ez * q; return new Vector3((float)(B.x + lx * c - lz * s), (float)(cy + Math.Sin(a) * .122), (float)(B.y + lx * s + lz * c)); }
                for (int i = 0; i < 8; i++)
                {
                    double a = i / 8.0 * U.TAU, a2 = (i + 1) / 8.0 * U.TAU, q = (a + a2) / 2; var n = N(ex * Math.Cos(q), Math.Sin(q), ez * Math.Cos(q)); Vector3 v0 = P(-.1, a), v1 = P(.34, a), v2 = P(.34, a2), v3 = P(-.1, a2); Vector2 t0 = U2(0, i * .1), t1 = U2(.4, i * .1), t2 = U2(.4, i * .1 + .1), t3 = U2(0, i * .1 + .1);
                    if (flip) O.Quad(v3, v2, v1, v0, n, t3, t2, t1, t0); else O.Quad(v0, v1, v2, v3, n, t0, t1, t2, t3); var o = N(dx, 0, dz); var m0 = (P(.34, 0) + P(.34, Math.PI)) / 2; if (flip) E.Tri(m0, v2, v1, o, default, default, default); else E.Tri(m0, v1, v2, o, default, default, default);
                }
            }
        }

        /* ---------- Крыши ---------- */
        void BuildRoof(Building B, int i)
        {
            var t = new Tris(); var gab = new Tris(); var deco = new VMesh(); double a = B.w / 2, b = B.d / 2, h = B.h; string name = B.roofMat == "rust" ? "rust" : B.roofMat == "shingle" ? "shingle" : B.roofMat == "metal" ? "tin" : B.roofMat == "tar" ? "tar" : B.roofMat == "concrete" ? "concrete" : "slate";
            Vector3 P(double x, double y, double z) => new Vector3((float)x, (float)y, (float)z); Vector2 Z2 = Vector2.zero;
            if (B.roof == "gable")
            {
                double o = B.kind == "warehouse" ? .3 : .55, R = B.d * (B.kind == "warehouse" ? .22 : .42), ex = a + o, ez = b + o, y0 = h - o * R / b, L = U.Hypot(ez, R + o * R / b), ny = ez / L, nz = (R + o * R / b) / L; const double th = .12;
                foreach (int s in new[] { 1, -1 })
                {
                    var N = P(0, ny, nz * s); Vector3 v0 = P(-ex, y0 + th, s * ez), v1 = P(ex, y0 + th, s * ez), v2 = P(ex, h + R + th, 0), v3 = P(-ex, h + R + th, 0); Vector2 u0 = U2(0, 0), u1 = U2(ex * 2, 0), u2 = U2(ex * 2, L), u3 = U2(0, L); if (s > 0) t.Quad(v0, v1, v2, v3, N, u0, u1, u2, u3); else t.Quad(v1, v0, v3, v2, N, u1, u0, u3, u2);
                    Vector3 e0 = P(-ex, y0, s * ez), e1 = P(ex, y0, s * ez); Vector2 w0 = U2(0, 0), w1 = U2(ex * 2, 0), w2 = U2(ex * 2, .1), w3 = U2(0, .1); if (s > 0) t.Quad(e0, e1, v1, v0, Vector3.forward, w0, w1, w2, w3); else t.Quad(e1, e0, v0, v1, Vector3.back, w0, w1, w2, w3);
                    foreach (int q in new[] { 1, -1 }) { Vector3 g0 = P(q * ex, y0, s * ez), g1 = P(q * ex, y0 + th, s * ez), g2 = P(q * ex, h + R + th, 0), g3 = P(q * ex, h + R, 0), n = P(q, 0, 0); if (q * s > 0) gab.Quad(g0, g3, g2, g1, n, Z2, Z2, Z2, Z2); else gab.Quad(g0, g1, g2, g3, n, Z2, Z2, Z2, Z2); }
                }
                foreach (int q in new[] { 1, -1 }) gab.Tri(P(q * a, h - .02, b * q), P(q * a, h - .02, -b * q), P(q * a, h + R - .02, 0), P(q, 0, 0), U2(0, 0), U2(B.d, 0), U2(b, R));
                if (B.kind == "house")
                {
                    Color32 stone = VMesh.Mat(.95f), wood = VMesh.Mat(.85f), glass = VMesh.Mat(.12f, .1f); double cy = h + R * .45; deco.Box(P(a * .2, cy + .75, -b * .35), P(.55, 1.5, .55), V3.Hex("#8f4b39"), stone); deco.Box(P(a * .2, cy + 1.46, -b * .35), P(.66, .12, .66), V3.Hex("#77402f"), stone); deco.Box(P(a * .2, cy + 1.56, -b * .35), P(.36, .1, .36), V3.Hex("#26201c"), stone);
                    foreach (int q in new[] { 1, -1 }) { deco.Box(P(q * (a + .02), h + R * .32 + .25, 0), P(.04, .5, .44), V3.Hex("#b9c0b4"), wood); deco.Box(P(q * (a + .03), h + R * .32 + .25, 0), P(.05, .38, .32), V3.Hex("#3c4a48"), glass); }
                }
            }
            else { double e = .25, X = a + e, Z = b + e; t.Quad(P(-X, h + .12, Z), P(X, h + .12, Z), P(X, h + .12, -Z), P(-X, h + .12, -Z), Vector3.up, U2(0, 0), U2(X * 2, 0), U2(X * 2, Z * 2), U2(0, Z * 2)); }
            var g = new GameObject("Крыша " + i).transform; g.SetParent(root, false); g.SetPositionAndRotation(V3.At(B.x, B.y), V3.Yaw(B.rot)); var rm = new List<Material>(); var rr = new List<Renderer>();
            void Add(Mesh m, Material mat) { rm.Add(mat); rr.Add(Make("Часть", m, mat, g).GetComponent<Renderer>()); }
            var sm = lib.Surface("Roof", name); if (name == "tin") { sm.SetFloat("_Rough", .6f); sm.SetFloat("_Metal", .3f); } Add(t.Build(), sm); if (!gab.Empty) Add(gab.Build(), lib.Surface("Roof", "plank")); if (!deco.Empty) Add(deco.Build("Труба"), Lib.New("RoofDeco")); roofs.Add(new Roof { b = B, mats = rm.ToArray(), rends = rr.ToArray() });
        }

        /* ---------- Объекты ---------- */
        static string S(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        static string Key(Prop p) => p.t == "windowframe" ? $"windowframe|{S(p.w)}|{S(p.th)}|{(p.broken ? 1 : 0)}" : p.t == "doorleaf" ? $"doorleaf|{S(p.w)}|{p.mat}" : p.t == "heli" ? "heli|" + (p.wreck ? 1 : 0) : p.t == "mannequin" ? $"mannequin|{p.outfit}|{p.tier}" : p.t + "|" + p.v;
        void Props()
        {
            var stat = new GameObject("Объекты").transform; stat.SetParent(root, false); var list = new List<Prop>(map.props); double S = map.size;
            var r = new Rng(unchecked((uint)(map.seed ^ 0x33))); bool wild = map.kind == "raid";
            if (wild) foreach (var A in map.areas) for (int i = 0, n = A.key == "village" ? 90 : 420; i < n; i++) { double a = r.F() * U.TAU, q = Math.Sqrt(r.F()) * A.r, x = A.x + Math.Cos(a) * q, y = A.y + Math.Sin(a) * q; if (map.space.Free(x, y, .4) && Inside(x, y) == null) list.Add(new Prop { t = "_lit", x = x, y = y, rot = r.F() * U.TAU, s = r.Range(.8, 1.3), v = A.key == "village" ? r.Int(0, 3) : r.Int(1, 8) }); }
            if (wild) for (int k = 0; k < 4; k++) for (int i = -8; i < S / 2.6 + 8; i++) for (int j = 0; j < 4; j++) { double a = i * 2.6 + r.Range(-.9, .9), b = -1.5 - j * 3 + r.Range(-1, 1); var (x, y) = k == 0 ? (a, b) : k == 1 ? (a, S - b) : k == 2 ? (b, a) : (S - b, a); list.Add(new Prop { t = r.Chance(.75) ? "spruce" : "pine", x = x, y = y, rot = r.F() * 6, s = r.Range(.85, 1.3), v = r.Int(0, 2) }); }
            foreach (var p in list)
            {
                if (p.t == "pond") { Pond(p); continue; }
                bool sign = p.t == "sign" || p.t == "stele" || p.t == "poster"; string key = sign && p.t != "poster" ? p.t + "|" + p.text : Key(p); bool flat = p.t == "poster"; var m = flat ? null : lib.props.Get(key); if (!m && !flat) continue; bool native = p.t == "po2" || p.t == "picket"; float sx = native && p.len > 0 ? (float)(p.len / (p.t == "po2" ? 3 : 2.5)) : (float)p.s, syz = native ? 1 : (float)p.s;
                var g = flat ? new GameObject("Плакат") : Make(p.t, m, lib.Prop, stat, p.t != "_lit" && p.t != "carpet"); var tr = g.transform; if (flat) tr.SetParent(stat, false); tr.SetPositionAndRotation(V3.At(p.x, p.y), V3.Yaw(p.rot)); tr.localScale = new Vector3(sx, syz, syz); count++;
                if (sign && lib.props.meta["signs"][key] is J pan && pan.arr != null) foreach (var q in pan.arr)
                { // щит с надписью: ширина, высота, место, поворот, номер картинки
                    var v = q.arr.Select(o => (float)o.num).ToArray(); var t = new Tris(); float w = v[0] / 2, h = v[1] / 2, c = Mathf.Cos(v[5]), s = Mathf.Sin(v[5]); Vector3 C = new Vector3(v[2], v[3], -v[4]), R = new Vector3(c, 0, -s); t.Quad(C - R * w - Vector3.up * h, C + R * w - Vector3.up * h, C + R * w + Vector3.up * h, C - R * w + Vector3.up * h, new Vector3(s, 0, c), U2(0, 0), U2(1, 0), U2(1, 1), U2(0, 1)); Make("Надпись", t.Build(), lib.Sign((int)v[6]), tr, false);
                }
            }
            foreach (var l in map.lights) if (l.h >= 2.4 && l.h <= 3.8) { var m = lib.props.Get("_bulb|0"); if (m) Make("Лампа", m, lib.Prop, stat, false).transform.position = V3.At(l.x, l.y, l.h); }
        }
        void Pond(Prop p)
        {
            var r = new Rng((uint)(p.x * 9) + 1); const int n = 32; var t = new Tris(); Vector3 V(double a) { double q = p.s * (.92 + .1 * Math.Sin(a * 3 + p.x) + .06 * Math.Sin(a * 5 + p.y)); return new Vector3((float)(Math.Cos(a) * q), 0, (float)(Math.Sin(a) * q)); }
            for (int i = 0; i < n; i++) t.Tri(Vector3.zero, V((i + 1) * U.TAU / n), V(i * U.TAU / n), Vector3.up, default, default, default); Make("Пруд", t.Build(), lib.Memo("water", () => Lib.New("Water")), root, false).transform.position = V3.At(p.x, p.y, .03);
            var S = new VMesh(); Color32 reed = V3.Hex("#8a8a4c"), cat = V3.Hex("#5a3d28"), tw = VMesh.Mat(.95f, 0, 0, .45f);
            for (int i = 0; i < 70; i++) { double a = r.F() * U.TAU, q = p.s * r.Range(.86, 1.08), h = r.Range(.8, 1.7); var b = new Vector3((float)(Math.Cos(a) * q), 0, (float)(Math.Sin(a) * q)); var e = b + new Vector3((float)r.Range(-.15, .15), (float)h, (float)r.Range(-.15, .15)); S.Bar(b, e, .018f, reed, tw, 4, .006f); if (i % 3 == 0) S.Bar(new Vector3(b.x, (float)h - .1f, b.z), new Vector3(b.x, (float)h + .1f, b.z), .035f, cat, tw, 6); }
            Make("Камыш", S.Build("Камыш"), lib.Prop, root).transform.position = V3.At(p.x, p.y);
            for (int i = 0; i < 6; i++) { double a = r.F() * U.TAU; var m = lib.props.Get("rock|" + i % 3); if (!m) continue; var g = Make("Камень", m, lib.Prop, root); g.transform.SetPositionAndRotation(V3.At(p.x + Math.Cos(a) * p.s, p.y + Math.Sin(a) * p.s), V3.Yaw(r.F() * 6)); g.transform.localScale = Vector3.one * (float)r.Range(.4, .8); }
        }

        /* ---------- Трава ---------- */
        static Mesh Tuft()
        {
            var S = new VMesh(); var r = new Rng(11); var m = VMesh.Mat(.95f, 0, 0, .9f); Color32 G(float h) { byte v = (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(.55f + h * 1.05f) * 255, 0, 255); return new Color32(v, v, v, 255); }
            for (int i = 0; i < 17; i++)
            {
                double a = i / 17.0 * U.TAU + r.Range(-.3, .3), q = r.Range(0, .2), L = r.Range(.06, .26); float h = (float)r.Range(.16, .44), w = (float)r.Range(.014, .026); var b = new Vector3((float)(Math.Cos(a) * q), 0, (float)(Math.Sin(a) * q)); var n = new Vector3(-Mathf.Sin((float)a + .8f), 0, Mathf.Cos((float)a + .8f)) * w; var e = b + new Vector3((float)(Math.Cos(a) * L), h, (float)(Math.Sin(a) * L)); var mid = Vector3.Lerp(b, e, .55f) + Vector3.up * h * .12f; var up = new Vector3((float)Math.Cos(a) * .5f, .8f, (float)Math.Sin(a) * .5f);
                S.Tri(b - n, b + n, mid + n * .8f, up, G(0), G(0), G(h * .6f), m); S.Tri(b - n, mid + n * .8f, mid - n * .8f, up, G(0), G(h * .6f), G(h * .6f), m); S.Tri(mid - n * .8f, mid + n * .8f, e, up, G(h * .6f), G(h * .6f), G(h), m);
            }
            return S.Build("Трава");
        }
        void Grass(double x, double y)
        {
            grassN.Clear(); int k = 0, bi = 0; const double st = .46, R = 27; double S = map.size; Matrix4x4[] cur = null; double Fr(double v) { v = Math.Abs(Math.Sin(v) * 43758.5453); return v - Math.Floor(v); }
            for (int j = (int)Math.Floor((y - R) / st); j <= (y + R) / st; j++) for (int i = (int)Math.Floor((x - R) / st); i <= (x + R) / st; i++)
            {
                double h1 = Fr(i * 127.1 + j * 311.7), h2 = Fr(i * 269.5 + j * 183.3), X = (i + h1) * st, Y = (j + h2) * st; if (X < 0 || Y < 0 || X >= S || Y >= S || (X - x) * (X - x) + (Y - y) * (Y - y) > R * R) continue;
                var (w, hard) = ground.At(X, Y); if (w < .55 + h2 * .4 && (h2 > .09 || (hard > .78f && h2 > .022))) continue; double n = gn.At(X / 9, Y / 9, 2); if (n < .28 + h1 * .3 || Inside(X, Y) != null) continue; float s = (float)((.55 + n * .95) * (.75 + h2 * .5));
                if (cur == null) { if (bi >= grass.Count) grass.Add(new Matrix4x4[1000]); cur = grass[bi++]; k = 0; } cur[k++] = Matrix4x4.TRS(V3.At(X, Y), Quaternion.Euler(0, (float)h1 * 360, 0), new Vector3(s, (float)(s * (.8 + n * .55)), s)); if (k == 1000) { grassN.Add(k); cur = null; }
            }
            if (cur != null) grassN.Add(k);
        }

        /// <summary>Здание, внутри которого точка, или null.</summary>
        public Building Inside(double x, double y) { foreach (var B in map.buildings) { double dx = x - B.x, dy = y - B.y, c = Math.Cos(B.rot), s = Math.Sin(B.rot); if (Math.Abs(dx * c + dy * s) < B.w / 2 + .1 && Math.Abs(-dx * s + dy * c) < B.d / 2 + .1) return B; } return null; }
        public void Update(float dt, double x, double y)
        {
            if (map.kind != "bar" && U.Dist(x, y, tx, ty) > 3) { tx = x; ty = y; Grass(x, y); }
            var rp = new RenderParams(tuftMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, worldBounds = new Bounds(V3.At(x, y), Vector3.one * 70) }; for (int i = 0; i < grassN.Count; i++) Graphics.RenderMeshInstanced(rp, tuft, 0, grass[i], grassN[i]);
            at = Inside(x, y); if (at != null) Shader.SetGlobalVector("_S20In", new Vector4((float)at.x, -(float)at.y, (float)at.w / 2 + .3f, (float)at.d / 2 + .3f)); Shader.SetGlobalVector("_S20InR", at == null ? Vector4.zero : new Vector4((float)Math.Cos(at.rot), (float)Math.Sin(at.rot), 1, 0));
            foreach (var r in roofs)
            {
                float to = r.b == at ? 0 : 1; if (r.fade == to) continue; r.fade = to > r.fade ? Mathf.Min(1, r.fade + dt * 4) : Mathf.Max(0, r.fade - dt * 6); foreach (var m in r.mats) m.SetFloat("_Fade", r.fade);
                // Скрытая крыша продолжает давать тень: внутри дома должно быть темно
                foreach (var q in r.rends) q.shadowCastingMode = r.fade <= 0 ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }
        }
        public void Dispose() { UnityEngine.Object.Destroy(root.gameObject); UnityEngine.Object.Destroy(ground.color); UnityEngine.Object.Destroy(ground.weight); foreach (var r in roofs) foreach (var m in r.mats) UnityEngine.Object.Destroy(m); }
    }
}
