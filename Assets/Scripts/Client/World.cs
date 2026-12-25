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
        public readonly MeshPack props = new MeshPack("Models/props"), actors = new MeshPack("Models/actors"), guns = new MeshPack("Models/guns"), extra = new MeshPack("Models/extra"); readonly Dictionary<string, Material> mats = new Dictionary<string, Material>(); readonly J metres; public readonly Texture2D detail;
        readonly Dictionary<string, GunKit> kits = new Dictionary<string, GunKit>();
        /// <summary>Оружие или нож в сборе. Одинаковые сборки общие.</summary>
        public GunKit Gun(ItemDef d, string[] mods = null) { string k = mods == null ? d.id : d.id + "|" + string.Join("|", mods); if (!kits.TryGetValue(k, out var g)) kits[k] = g = new GunKit(guns, k, d, mods); return g; }
        public Lib()
        {
            GunIcons.lib = this;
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
        /// <summary>Тот же материал для помещения. dim: какая доля света неба туда не попадает.</summary>
        Material Dimmed(string k, float dim, Func<Material> f) => Memo(dim > 0 ? k + "~" + dim : k, () => { var m = f(); m.SetFloat("_Dim", dim); return m; });
        public Material Prop => Memo("prop", () => New("Prop"));
        public Material PropIn(float dim) => dim > 0 ? Dimmed("prop", dim, () => New("Prop")) : Prop;
        public Material Item => Memo("item", () => New("Item"));

        static readonly Dictionary<string, string> LOGS = new Dictionary<string, string> { ["log"] = "#8d6d4e", ["logblue"] = "#6a8a98", ["loggreen"] = "#71886c" };
        public static bool IsLog(string m) => m != null && LOGS.ContainsKey(m);
        /// <summary>Двухцветная окраска: масляная краска до 1.45 м, выше побелка, между ними полоса.</summary>
        static readonly Dictionary<string, string[]> PAINT = new Dictionary<string, string[]> { ["house"] = new[] { "#8aa39a", "#cfc7b2", "#7a5a44" }, ["factory"] = new[] { "#5f8072", "#bdb8a8", "#3f5a50" }, ["shop"] = new[] { "#6f8d8a", "#c5c0b0", "#4a5f5c" }, ["barracks"] = new[] { "#6d8a93", "#cac5b5", "#46606a" }, ["lab"] = new[] { "#8fa59b", "#c2c8be", "#5f7a70" }, ["bar"] = new[] { "#48665a", "#c3b288", "#8a4a30" } };
        public Material Inner(string kind, float dim = 0) => Dimmed("in:" + kind, dim, () => { var p = PAINT.TryGetValue(kind, out var q) ? q : PAINT["house"]; var m = Surface("Wall", kind == "lab" ? "lab" : "plaster"); m.SetFloat("_Paint", 1); m.SetColor("_Lo", V3.Hex(p[0])); m.SetColor("_Hi", V3.Hex(p[1])); m.SetColor("_Line", V3.Hex(p[2])); m.SetFloat("_Rough", .7f); return m; });
        public Material Outer(string mat, float dim = 0) => Dimmed("out:" + mat, dim, () =>
        {
            if (LOGS.TryGetValue(mat, out var c)) { var l = Surface("Wall", "log"); l.SetColor("_Color", V3.Hex(c)); return l; }
            var m = Surface("Wall", mat == "brick" || mat == "silicate" || mat == "plank" || mat == "metal" || mat == "arch" || mat == "concrete" ? mat : "plaster"); if (mat == "metal" || mat == "arch") { m.SetFloat("_Rough", .62f); m.SetFloat("_Metal", .25f); } return m;
        });
        public Material Plain(string color, float dim = 0) => Dimmed("plain:" + color, dim, () => { var m = New("Plain"); m.SetColor("_Color", V3.Hex(color)); return m; });
        public Material FloorMat(string f, float dim = 0) => Dimmed("fl:" + f, dim, () => { string n = f == "shop" ? "shop" : f == "concrete" ? "concfloor" : f == "tile" ? "tilefloor" : f == "lab" ? "labfloor" : f == "barfloor" ? "barfloor" : "planks"; var m = Surface("Floor", n); m.SetFloat("_Rough", f == "barfloor" ? .5f : f == "lab" || f == "tile" ? .55f : .85f); return m; });
        /// <summary>Потолок: доски в избах, побелка в остальных домах, панели в лаборатории.</summary>
        public Material Ceiling(string kind, float dim) => Dimmed("ce:" + kind, dim, () => { var m = Surface("Floor", kind == "house" ? "planks" : kind == "lab" ? "lab" : "plaster"); m.SetFloat("_Rough", .9f); m.SetColor("_Lo", kind == "house" ? new Color(1.25f, 1.15f, 1) : kind == "bar" ? new Color(.62f, .55f, .45f) : new Color(.95f, .93f, .88f)); return m; });
        public Material RoofMat(string name, float dim = 0) => Dimmed("rf:" + name, dim, () => { var m = Surface("Roof", name); if (name == "tin") { m.SetFloat("_Rough", .6f); m.SetFloat("_Metal", .3f); } return m; });
        public Material Sign(int i) => Memo("sign:" + i, () => { var m = New("Roof"); m.SetTexture("_MainTex", Tex("Signs/sign" + i)); m.SetFloat("_TexM", 1); m.SetFloat("_Rough", .75f); return m; });
    }

    public sealed class World
    {
        /// <summary>Много одинаковых предметов на одном участке: рисуются одним вызовом.</summary>
        sealed class Batch { public Mesh m; public Material mat; public Matrix4x4[] a; public Bounds b; public float cull; public bool shadow; }
        /// <summary>Участок травы. Первые half пучков распределены равномерно, вдали рисуются только они.</summary>
        sealed class Turf { public Matrix4x4[] a; public int n, half; public Bounds b; }
        const float TURF = 10, CELL = 40;
        public readonly MapData map; public readonly Transform root; readonly Lib lib; public readonly GroundPainter ground; public Building at; public int count; readonly List<Batch> batches = new List<Batch>(); readonly List<Mesh> own = new List<Mesh>();
        Mesh tuft; Material tuftMat; readonly Dictionary<long, Turf> turf = new Dictionary<long, Turf>(); readonly List<(double d, int i, int j)> want = new List<(double, int, int)>(); Noise gn; bool first = true;
        /// <summary>Дальность травы из настроек, метры. Ноль убирает её.</summary>
        public float grassR = 42;

        public World(MapData map, Lib lib, Transform parent)
        {
            this.map = map; this.lib = lib; root = new GameObject("Мир").transform; root.SetParent(parent, false); double S = map.size;
            ground = new GroundPainter(map); Shader.SetGlobalVector("_S20Ground", new Vector4((float)S, 0, 0, 0)); Terrain();
            for (int i = 0; i < map.buildings.Count; i++) { var B = map.buildings[i]; Floor(B); if (B.roof != "none") BuildRoof(B, i); Ceiling(B); } Walls();
            Props(); Water(); gn = new Noise((map.seed & 0xfff) + 9); tuft = Tuft(); tuftMat = Lib.New("Grass"); tuftMat.SetTexture("_MainTex", ground.color);
            if (lib.props.missing.Count > 0) Debug.LogWarning("Не хватает моделей: " + string.Join(", ", lib.props.missing));
        }
        /// <summary>Чем меньше предмет, тем ближе он перестаёт рисоваться. Слоям 8, 9 и 10 камера задаёт свою дальность.</summary>
        static int Layer(float r) => r < .4f ? 8 : r < .9f ? 9 : r < 2.2f ? 10 : 0;
        static float Far(float r) => r < .4f ? 38 : r < .9f ? 75 : r < 2.2f ? 150 : 340;
        public static void Cull(Camera cam, float zoom) { var d = new float[32]; d[8] = 38 * zoom; d[9] = 75 * zoom; d[10] = 150 * zoom; cam.layerCullDistances = d; cam.layerCullSpherical = true; }
        /// <summary>Увеличение прицела: в него мелкие предметы видны дальше.</summary>
        public float zoom = 1; /// <summary>Увеличение всего кадра. Что видно только в оптике, рисуется для одной камеры lens.</summary>
        public float wide = 1; public Camera lens;
        GameObject Make(string name, Mesh mesh, Material mat, Transform parent, bool shadow = true)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; return g;
        }
        Mesh Own(Mesh m) { own.Add(m); return m; }
        static Vector2 U2(double u, double v) => new Vector2((float)u, (float)v);
        static Vector4 E(double x, double z, double a, double b) => new Vector4((float)x, (float)z, (float)a, (float)b);
        /// <summary>Сколько света неба теряется внутри здания.</summary>
        public static float Dim(Building B) => B == null || B.kind == "bar" ? 0 : B.dark ? .82f : .5f;
        double Base(Building B) => map.land.At(B.x, B.y);

        /* ---------- Земля ---------- */
        /// <summary>Рельеф кусками по 48 метров. Диагональ клетки та же, что в правилах, поэтому ноги и пули сходятся с картинкой.</summary>
        void Terrain()
        {
            var m = Lib.New("Ground"); m.SetTexture("_MainTex", ground.color); m.SetTexture("_WgtTex", ground.weight); var L = map.land;
            if (L.h == null) { var t = new Tris(); float a = -90, b = (float)map.size + 90; t.Quad(new Vector3(a, 0, b), new Vector3(b, 0, b), new Vector3(b, 0, a), new Vector3(a, 0, a), Vector3.up, default, default, default, default); Make("Земля", Own(t.Build("Земля")), m, root, false); return; }
            const int Q = 32; int n = L.n; float H(int i, int j) => L.h[Mathf.Clamp(j, 0, n - 1) * n + Mathf.Clamp(i, 0, n - 1)]; float st = (float)Land.STEP, pad = (float)Land.PAD;
            for (int cj = 0; cj < n - 1; cj += Q) for (int ci = 0; ci < n - 1; ci += Q)
            {
                int w = Math.Min(Q, n - 1 - ci), d = Math.Min(Q, n - 1 - cj); var p = new Vector3[(w + 1) * (d + 1)]; var nn = new Vector3[p.Length]; var ix = new ushort[w * d * 6]; int k = 0;
                for (int j = 0; j <= d; j++) for (int i = 0; i <= w; i++) { int a = ci + i, b = cj + j, q = j * (w + 1) + i; p[q] = new Vector3(a * st - pad, H(a, b), -(b * st - pad)); nn[q] = new Vector3(H(a - 1, b) - H(a + 1, b), 2 * st, H(a, b + 1) - H(a, b - 1)).normalized; }
                for (int j = 0; j < d; j++) for (int i = 0; i < w; i++) { int a = j * (w + 1) + i, b = a + 1, c = a + w + 2, e = a + w + 1; ix[k++] = (ushort)a; ix[k++] = (ushort)b; ix[k++] = (ushort)c; ix[k++] = (ushort)a; ix[k++] = (ushort)c; ix[k++] = (ushort)e; }
                var mesh = Own(new Mesh { name = "Земля" }); mesh.vertices = p; mesh.normals = nn; mesh.SetIndices(ix, MeshTopology.Triangles, 0); mesh.UploadMeshData(true); Make("Земля", mesh, m, root, false);
            }
        }
        void Water()
        {
            var r = new Rng((uint)map.seed + 5); foreach (var p in map.land.pools)
            {
                const int n = 40; var t = new Tris(); float R = (float)p.r * 1.12f; Vector3 V(double a) => new Vector3((float)Math.Cos(a) * R, 0, (float)Math.Sin(a) * R); for (int i = 0; i < n; i++) t.Tri(Vector3.zero, V((i + 1) * U.TAU / n), V(i * U.TAU / n), Vector3.up, default, default, default);
                Make("Пруд", Own(t.Build()), lib.Memo("water", () => Lib.New("Water")), root, false).transform.position = V3.At(p.x, p.y, p.z);
                var S = new VMesh(); Color32 reed = V3.Hex("#8a8a4c"), cat = V3.Hex("#5a3d28"), tw = VMesh.Mat(.95f, 0, 0, .45f);
                for (int i = 0; i < 110; i++) { double a = r.F() * U.TAU, q = p.r * r.Range(.72, 1.02), h = r.Range(.8, 1.7), x = Math.Cos(a) * q, z = Math.Sin(a) * q; float y = (float)(map.land.At(p.x + x, p.y + z) - p.z); var b = new Vector3((float)x, y, (float)z); var e = b + new Vector3((float)r.Range(-.15, .15), (float)h, (float)r.Range(-.15, .15)); S.Bar(b, e, .014f, reed, tw, 4, .005f); if (i % 3 == 0) S.Bar(new Vector3(e.x, e.y - .2f, e.z), new Vector3(e.x, e.y, e.z), .03f, cat, tw, 6); }
                Make("Камыш", Own(S.Build("Камыш")), lib.Prop, root).transform.position = V3.At(p.x, p.y, p.z);
                for (int i = 0; i < 6; i++) { double a = r.F() * U.TAU, x = p.x + Math.Cos(a) * p.r, y = p.y + Math.Sin(a) * p.r; var m = lib.props.Get("rock|" + i % 3); if (!m) continue; var g = Make("Камень", m, lib.Prop, root); g.transform.SetPositionAndRotation(V3.On(x, y, -.05), V3.Yaw(r.F() * 6)); g.transform.localScale = Vector3.one * (float)r.Range(.4, .8); }
            }
        }

        /* ---------- Дома ---------- */
        void Floor(Building B)
        {
            var t = new Tris(); float a = (float)B.w / 2, b = (float)B.d / 2; t.Quad(new Vector3(-a, 0, b), new Vector3(a, 0, b), new Vector3(a, 0, -b), new Vector3(-a, 0, -b), Vector3.up, E(-a, b, a, b), E(a, b, a, b), E(a, -b, a, b), E(-a, -b, a, b));
            var g = Make("Пол", Own(t.Build()), lib.FloorMat(B.floor, Dim(B)), root, false); g.transform.SetPositionAndRotation(V3.At(B.x, B.y, Base(B) + .02), V3.Yaw(B.rot));
        }
        /// <summary>Под этими крышами видны стропила, потолка нет.</summary>
        static bool Open(Building B) => B.roof == "arch" || B.roof == "saw" || B.kind == "warehouse";
        void Ceiling(Building B)
        {
            if (Open(B)) return; var t = new Tris(); float a = (float)B.w / 2, b = (float)B.d / 2, h = (float)B.h - .02f; t.Quad(new Vector3(-a, h, -b), new Vector3(a, h, -b), new Vector3(a, h, b), new Vector3(-a, h, b), Vector3.down, E(-a, -b, a, b), E(a, -b, a, b), E(a, b, a, b), E(-a, b, a, b));
            var g = Make("Потолок", Own(t.Build()), lib.Ceiling(B.kind, Dim(B)), root); g.transform.SetPositionAndRotation(V3.At(B.x, B.y, Base(B)), V3.Yaw(B.rot)); if (B.kind != "house" && B.kind != "bar") return;
            // Балки поперёк потолка
            var s = new VMesh(); int n = Math.Max(2, (int)(B.w / (B.kind == "bar" ? 3.2 : 1.9))); for (int i = 0; i < n; i++) s.Box(new Vector3((float)(-B.w / 2 + B.w * (i + .5) / n), h - .08f, 0), new Vector3(.16f, .16f, (float)B.d - .1f), V3.Hex(B.kind == "bar" ? "#4a3a2c" : "#7a6448"), VMesh.Mat(.9f)); g = Make("Балки", Own(s.Build("Балки")), lib.PropIn(Dim(B)), root); g.transform.SetPositionAndRotation(V3.At(B.x, B.y, Base(B)), V3.Yaw(B.rot));
        }

        /* ---------- Стены ---------- */
        void Walls()
        {
            var by = new Dictionary<string, Tris>(); var low = new Dictionary<int, double>(); Tris Get(int b, string k) { string id = b + "|" + k; if (!by.TryGetValue(id, out var t)) by[id] = t = new Tris(); return t; } int lone = -1;
            foreach (var w in map.walls)
            {
                var B = w.b >= 0 ? map.buildings[w.b] : null; int id = w.b; if (B == null) { id = --lone; low[id] = map.land.At(w.x, w.y) - .12; } else if (!low.ContainsKey(id)) low[id] = Base(B);
                double c = Math.Cos(w.rot), s = Math.Sin(w.rot), L = w.len / 2, H = w.th / 2, y0 = w.y0, y1 = w.y0 + w.h, uo = w.x * c + w.y * s; if (w.part && B != null && y1 > B.h - .4) y1 = B.h; // перегородка доходит до потолка
                Vector3 T(double x, double y, double z) => new Vector3((float)(w.x + x * c - z * s), (float)y, (float)(w.y + x * s + z * c)); Vector3 D(double x, double y, double z) => new Vector3((float)(x * c - z * s), (float)y, (float)(x * s + z * c));
                string kind = B == null ? "house" : B.kind == "factory" || B.kind == "shop" || B.kind == "barracks" || B.kind == "lab" || B.kind == "bar" ? B.kind : "house"; bool sheet = w.mat == "metal" || w.mat == "arch" || w.mat == "plank";
                string inner = sheet ? "s:" + w.mat : "i:" + kind, outer = w.part || w.mat == "bar" ? inner : "o:" + w.mat; Tris I = Get(id, inner), O = Get(id, outer), top = Get(id, "top");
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
                if (kv.Value.Empty) continue; int cut = kv.Key.IndexOf('|'), b = int.Parse(kv.Key.Substring(0, cut)); string k = kv.Key.Substring(cut + 1); float dim = b >= 0 ? Dim(map.buildings[b]) : 0; var mat = k == "top" ? lib.Plain("#5a5146") : k == "end" ? lib.Plain("#b0925f") : k[0] == 'i' ? lib.Inner(k.Substring(2), dim) : lib.Outer(k.Substring(2), k[0] == 's' ? dim : 0);
                Make("Стены " + kv.Key, Own(kv.Value.Build()), mat, root, k != "top").transform.position = new Vector3(0, (float)low[b], 0);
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
        /// <summary>Двускатная, арочная, зубчатая или плоская. У открытых изнутри крыш есть тёмная изнанка и стропила.</summary>
        void BuildRoof(Building B, int i)
        {
            var t = new Tris(); var gab = new Tris(); var lining = new Tris(); var glass = new Tris(); var deco = new VMesh(); var beams = new VMesh(); double a = B.w / 2, b = B.d / 2, h = B.h; string name = B.roofMat == "rust" ? "rust" : B.roofMat == "shingle" ? "shingle" : B.roofMat == "metal" ? "tin" : B.roofMat == "tar" ? "tar" : B.roofMat == "concrete" ? "concrete" : "slate";
            Vector3 P(double x, double y, double z) => new Vector3((float)x, (float)y, (float)z); Vector2 Z2 = Vector2.zero; Color32 steel = V3.Hex("#4c5552"), rough = VMesh.Mat(.7f, .4f); bool open = Open(B);
            void Truss(double x, double rise) { beams.Box(P(x, h + .06, 0), P(.12, .16, B.d - .2), steel, rough); beams.Bar(P(x, h + .06, 0), P(x, h + rise - .12, 0), .05f, steel, rough, 5); foreach (int s in new[] { 1, -1 }) beams.Bar(P(x, h + .1, s * b * .5), P(x, h + rise * .52, 0), .04f, steel, rough, 5); }
            if (B.roof == "gable")
            {
                double o = B.kind == "warehouse" ? .3 : .55, R = B.d * (B.kind == "warehouse" ? .22 : .42), ex = a + o, ez = b + o, y0 = h - o * R / b, L = U.Hypot(ez, R + o * R / b), ny = ez / L, nz = (R + o * R / b) / L; const double th = .12;
                foreach (int s in new[] { 1, -1 })
                {
                    var N = P(0, ny, nz * s); Vector3 v0 = P(-ex, y0 + th, s * ez), v1 = P(ex, y0 + th, s * ez), v2 = P(ex, h + R + th, 0), v3 = P(-ex, h + R + th, 0); Vector2 u0 = U2(0, 0), u1 = U2(ex * 2, 0), u2 = U2(ex * 2, L), u3 = U2(0, L); if (s > 0) t.Quad(v0, v1, v2, v3, N, u0, u1, u2, u3); else t.Quad(v1, v0, v3, v2, N, u1, u0, u3, u2);
                    // Изнанка: снаружи видны свесы, внутри склада вся крыша
                    Vector3 e0 = P(-ex, y0, s * ez), e1 = P(ex, y0, s * ez), e2 = P(ex, h + R, 0), e3 = P(-ex, h + R, 0); var under = open ? lining : gab; if (s > 0) under.Quad(e1, e0, e3, e2, -N, u1, u0, u3, u2); else under.Quad(e0, e1, e2, e3, -N, u0, u1, u2, u3);
                    Vector2 w0 = U2(0, 0), w1 = U2(ex * 2, 0), w2 = U2(ex * 2, .1), w3 = U2(0, .1); if (s > 0) t.Quad(e0, e1, v1, v0, Vector3.forward, w0, w1, w2, w3); else t.Quad(e1, e0, v0, v1, Vector3.back, w0, w1, w2, w3);
                    foreach (int q in new[] { 1, -1 }) { Vector3 g0 = P(q * ex, y0, s * ez), g1 = P(q * ex, y0 + th, s * ez), g2 = P(q * ex, h + R + th, 0), g3 = P(q * ex, h + R, 0), n = P(q, 0, 0); if (q * s > 0) gab.Quad(g0, g3, g2, g1, n, Z2, Z2, Z2, Z2); else gab.Quad(g0, g1, g2, g3, n, Z2, Z2, Z2, Z2); }
                }
                foreach (int q in new[] { 1, -1 }) gab.Tri(P(q * a, h - .02, b * q), P(q * a, h - .02, -b * q), P(q * a, h + R - .02, 0), P(q, 0, 0), U2(0, 0), U2(B.d, 0), U2(b, R));
                if (open) for (double x = -a + 2.6; x < a - 1; x += 4.2) Truss(x, R);
                if (B.kind == "house")
                {
                    Color32 stone = VMesh.Mat(.95f), wood = VMesh.Mat(.85f), pane = VMesh.Mat(.12f, .1f); double cy = h + R * .45; deco.Box(P(a * .2, cy + .75, -b * .35), P(.55, 1.5, .55), V3.Hex("#8f4b39"), stone); deco.Box(P(a * .2, cy + 1.46, -b * .35), P(.66, .12, .66), V3.Hex("#77402f"), stone); deco.Box(P(a * .2, cy + 1.56, -b * .35), P(.36, .1, .36), V3.Hex("#26201c"), stone);
                    foreach (int q in new[] { 1, -1 }) { deco.Box(P(q * (a + .02), h + R * .32 + .25, 0), P(.04, .5, .44), V3.Hex("#b9c0b4"), wood); deco.Box(P(q * (a + .03), h + R * .32 + .25, 0), P(.05, .38, .32), V3.Hex("#3c4a48"), pane); }
                }
            }
            else if (B.roof == "arch")
            {
                double R = B.d * .3, zz = b + .16; const int n = 16; (double z, double y) C(int k, double d) { double q = Math.PI * k / n; return (Math.Cos(q) * (zz - d), h - .05 + Math.Sin(q) * (R - d)); } double run = 0;
                for (int k = 0; k < n; k++)
                {
                    var p = C(k, 0); var q = C(k + 1, 0); var p1 = C(k, .07); var q1 = C(k + 1, .07); double L = U.Hypot(q.z - p.z, q.y - p.y); var N = P(0, (p.z - q.z) / L, (q.y - p.y) / L); double X = a + .25;
                    t.Quad(P(-X, p.y, p.z), P(X, p.y, p.z), P(X, q.y, q.z), P(-X, q.y, q.z), N, U2(0, run), U2(X * 2, run), U2(X * 2, run + L), U2(0, run + L)); lining.Quad(P(X, p1.y, p1.z), P(-X, p1.y, p1.z), P(-X, q1.y, q1.z), P(X, q1.y, q1.z), -N, U2(X * 2, run), U2(0, run), U2(0, run + L), U2(X * 2, run + L)); run += L;
                    foreach (int s in new[] { 1, -1 }) foreach (var (face, d) in new[] { (gab, .0), (lining, -.08) }) { double x = s * (a + d); face.Tri(P(x, h - .05, 0), P(x, p.y, p.z), P(x, q.y, q.z), P(s, 0, 0), U2(0, 0), U2(p.z, p.y - h), U2(q.z, q.y - h)); }
                    for (double x = -a + 2; x < a; x += 3.4) beams.Bar(P(x, p1.y - .04, p1.z * .99), P(x, q1.y - .04, q1.z * .99), .06f, steel, rough, 5);
                }
            }
            else if (B.roof == "saw")
            { // цех: ряд скатов, между ними остекление
                int n = Math.Max(2, U.Round(B.w / 6)); double s = B.w / n, R = 2.3, e = .2;
                for (int k = 0; k < n; k++)
                {
                    double x0 = -a + k * s, x1 = x0 + s, L = U.Hypot(s, R); var N = P(-R / L, s / L, 0); Vector3 A = P(x0, h + .06, b + e), Bb = P(x1, h + R, b + e), C = P(x1, h + R, -b - e), D = P(x0, h + .06, -b - e); t.Quad(A, Bb, C, D, N, U2(0, 0), U2(0, L), U2(B.d, L), U2(B.d, 0)); var dn = Vector3.up * .08f; lining.Quad(D - dn, C - dn, Bb - dn, A - dn, -N, U2(B.d, 0), U2(B.d, L), U2(0, L), U2(0, 0));
                    glass.Quad(P(x1, h, b + e), P(x1, h, -b - e), P(x1, h + R, -b - e), P(x1, h + R, b + e), P(1, 0, 0), Z2, Z2, Z2, Z2); for (double z = -b; z <= b; z += 1.6) beams.Box(P(x1, h + R / 2, z), P(.08, R, .07), steel, rough); beams.Box(P(x1, h + R / 2, 0), P(.08, .07, B.d), steel, rough); beams.Box(P(x1, h, 0), P(.22, .3, B.d), steel, rough); beams.Box(P(x1, h + R - .02, 0), P(.2, .12, B.d + e * 2), steel, rough);
                    foreach (int q in new[] { 1, -1 }) { gab.Tri(P(x0, h, q * b), P(x1, h, q * b), P(x1, h + R, q * b), P(0, 0, q), U2(0, 0), U2(s, 0), U2(s, R)); lining.Tri(P(x0, h, q * (b - .06)), P(x1, h, q * (b - .06)), P(x1, h + R, q * (b - .06)), P(0, 0, -q), U2(0, 0), U2(s, 0), U2(s, R)); }
                }
            }
            else
            {
                double e = .25, X = a + e, Z = b + e, y1 = h + .22; t.Quad(P(-X, y1, Z), P(X, y1, Z), P(X, y1, -Z), P(-X, y1, -Z), Vector3.up, U2(0, 0), U2(X * 2, 0), U2(X * 2, Z * 2), U2(0, Z * 2));
                gab.Quad(P(-X, h, Z), P(X, h, Z), P(X, y1, Z), P(-X, y1, Z), Vector3.forward, U2(0, 0), U2(X * 2, 0), U2(X * 2, .2), U2(0, .2)); gab.Quad(P(X, h, -Z), P(-X, h, -Z), P(-X, y1, -Z), P(X, y1, -Z), Vector3.back, U2(0, 0), U2(X * 2, 0), U2(X * 2, .2), U2(0, .2)); gab.Quad(P(X, h, Z), P(X, h, -Z), P(X, y1, -Z), P(X, y1, Z), Vector3.right, U2(0, 0), U2(Z * 2, 0), U2(Z * 2, .2), U2(0, .2)); gab.Quad(P(-X, h, -Z), P(-X, h, Z), P(-X, y1, Z), P(-X, y1, -Z), Vector3.left, U2(0, 0), U2(Z * 2, 0), U2(Z * 2, .2), U2(0, .2)); gab.Quad(P(-X, h, -Z), P(X, h, -Z), P(X, h, Z), P(-X, h, Z), Vector3.down, U2(0, 0), U2(X * 2, 0), U2(X * 2, Z * 2), U2(0, Z * 2));
            }
            var g = new GameObject("Крыша " + i).transform; g.SetParent(root, false); g.SetPositionAndRotation(V3.At(B.x, B.y, Base(B)), V3.Yaw(B.rot)); float dim = Dim(B);
            void Add(Tris q, Material mat, bool shadow = true) { if (!q.Empty) Make("Часть", Own(q.Build()), mat, g, shadow); }
            Add(t, lib.RoofMat(name)); Add(gab, lib.RoofMat(B.roof == "gable" && B.kind == "house" ? "plank" : B.roof == "flat" ? "concrete" : "tin")); Add(lining, lib.RoofMat(name, dim), false); Add(glass, lib.Plain("#a9b8b4"), false); if (!deco.Empty) Make("Труба", Own(deco.Build("Труба")), lib.Memo("deco", () => Lib.New("RoofDeco")), g); if (!beams.Empty) Make("Стропила", Own(beams.Build("Стропила")), lib.PropIn(dim), g, false);
        }

        /* ---------- Объекты ---------- */
        static string S(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        static string Key(Prop p) => p.t == "windowframe" ? $"windowframe|{S(p.w)}|{S(p.th)}|{(p.broken ? 1 : 0)}" : p.t == "doorleaf" ? $"doorleaf|{S(p.w)}|{p.mat}" : p.t == "heli" ? "heli|" + (p.wreck ? 1 : 0) : p.t == "mannequin" ? $"mannequin|{p.outfit}|{p.tier}" : p.t + "|" + p.v;
        static bool IsTree(string t) => t == "birch" || t == "pine" || t == "spruce" || t == "dead";
        /// <summary>Место предмета на местности: в домах ровно, деревья и столбы стоят прямо, заборы идут по уклону, остальное лежит на склоне.</summary>
        (Vector3 p, Quaternion q) Stand(string t, double x, double y, double rot, Bounds b, float s, bool inside)
        {
            if (map.land.h == null || inside) return (V3.On(x, y), V3.Yaw(rot)); var (gx, gy) = map.land.Slope(x, y, 1.2); float g = (float)U.Hypot(gx, gy);
            if (t == "po2" || t == "picket" || t == "rails" || t == "heatpipe") { double k = gx * Math.Cos(rot) + gy * Math.Sin(rot); return (V3.On(x, y, -.04), V3.Yaw(rot) * Quaternion.Euler(0, 0, (float)Math.Atan(k) * Mathf.Rad2Deg)); }
            if (IsTree(t)) return (V3.On(x, y, -.05 - g * .3), V3.Yaw(rot)); if (t == "bush") return (V3.On(x, y, -.2 * s), V3.Lay(x, y, rot)); if (b.size.y * s > 2.2f && Mathf.Max(b.size.x, b.size.z) < b.size.y * 1.35f) return (V3.On(x, y, -g * Mathf.Min(.5f, b.extents.x * .5f)), V3.Yaw(rot)); return (V3.On(x, y), V3.Lay(x, y, rot));
        }
        void Props()
        {
            var stat = new GameObject("Объекты").transform; stat.SetParent(root, false); var list = new List<Prop>(map.props); double S = map.size; var r = new Rng(unchecked((uint)(map.seed ^ 0x33))); bool wild = map.kind == "raid"; var many = new Dictionary<(Mesh, Material, int, int), List<(Matrix4x4 m, float r, bool sh, string t)>>();
            if (wild) foreach (var A in map.areas) for (int i = 0, n = A.key == "village" ? 90 : 420; i < n; i++) { double a = r.F() * U.TAU, q = Math.Sqrt(r.F()) * A.r, x = A.x + Math.Cos(a) * q, y = A.y + Math.Sin(a) * q; if (map.space.Free(x, y, .4) && Inside(x, y) == null) list.Add(new Prop { t = "_lit", x = x, y = y, rot = r.F() * U.TAU, s = r.Range(.8, 1.3), v = A.key == "village" ? r.Int(0, 3) : r.Int(1, 8) }); }
            // Лес за границей карты: чем дальше, тем реже
            if (wild) for (int k = 0; k < 4; k++) for (int j = 0; j < 9; j++) for (int i = -9; i < S / 3.4 + 9; i++) { if (!r.Chance(j < 4 ? .85 : .6)) continue; double a = i * 3.4 + r.Range(-1.3, 1.3), b = -1.5 - j * 4 + r.Range(-1.5, 1.5); if (j > 0 && (a < -3 && k > 1 || a > S + 3 && k > 1)) continue; var (x, y) = k == 0 ? (a, b) : k == 1 ? (a, S - b) : k == 2 ? (b, a) : (S - b, a); list.Add(new Prop { t = r.Chance(.8) ? "spruce" : "pine", x = x, y = y, rot = r.F() * 6, s = r.Range(.85, 1.35), v = r.Int(0, 2) }); }
            foreach (var p in list)
            {
                if (p.t == "pond") continue; bool sign = p.t == "sign" || p.t == "stele" || p.t == "poster"; string key = sign && p.t != "poster" ? p.t + "|" + p.text : Key(p); bool flat = p.t == "poster"; var m = flat ? null : (lib.extra.Has(key) ? lib.extra : lib.props).Get(key); if (!m && !flat) continue; bool native = p.t == "po2" || p.t == "picket"; float sx = native && p.len > 0 ? (float)(p.len / (p.t == "po2" ? 3 : 2.5)) : (float)p.s, syz = native ? 1 : (float)p.s;
                var B = Inside(p.x, p.y); var bb = m ? m.bounds : new Bounds(Vector3.up, Vector3.one); float R = bb.extents.magnitude * syz; var (pos, rot) = Stand(p.t, p.x, p.y, p.rot, bb, syz, B != null); if (B != null) pos.y = (float)Base(B) + (map.land.h != null ? .01f : 0); var scale = new Vector3(sx, syz, syz); bool sh = p.t != "_lit" && p.t != "carpet" && R > .25f; var mat = lib.PropIn(Dim(B)); count++;
                if (!sign && B == null) { var c = (m, mat, Mathf.FloorToInt((float)p.x / CELL), Mathf.FloorToInt((float)p.y / CELL)); if (!many.TryGetValue(c, out var l)) many[c] = l = new List<(Matrix4x4, float, bool, string)>(); l.Add((Matrix4x4.TRS(pos, rot, scale), R, sh, p.t)); continue; }
                var g = flat ? new GameObject("Плакат") : Make(p.t, m, mat, stat, sh); var tr = g.transform; if (flat) tr.SetParent(stat, false); tr.SetPositionAndRotation(pos, rot); tr.localScale = scale; g.layer = Layer(R);
                if (sign && lib.props.meta["signs"][key] is J pan && pan.arr != null) foreach (var q in pan.arr)
                { // щит с надписью: ширина, высота, место, поворот, номер картинки
                    var v = q.arr.Select(o => (float)o.num).ToArray(); var t = new Tris(); float w = v[0] / 2, h = v[1] / 2, c = Mathf.Cos(v[5]), s = Mathf.Sin(v[5]); Vector3 C = new Vector3(v[2], v[3], -v[4]), X = new Vector3(c, 0, -s); t.Quad(C - X * w - Vector3.up * h, C + X * w - Vector3.up * h, C + X * w + Vector3.up * h, C - X * w + Vector3.up * h, new Vector3(s, 0, c), U2(0, 0), U2(1, 0), U2(1, 1), U2(0, 1)); Make("Надпись", Own(t.Build()), lib.Sign((int)v[6]), tr, false);
                }
            }
            foreach (var e in many)
            {
                var (m, mat, _, _) = e.Key; var l = e.Value; if (l.Count < 3) { foreach (var q in l) { var g = Make(q.t, m, mat, stat, q.sh); g.transform.SetPositionAndRotation(q.m.GetColumn(3), q.m.rotation); g.transform.localScale = q.m.lossyScale; g.layer = Layer(q.r); } continue; }
                Bounds Of(Matrix4x4 x) { var o = new Bounds(x.MultiplyPoint3x4(m.bounds.center), Vector3.zero); for (int i = 0; i < 8; i++) o.Encapsulate(x.MultiplyPoint3x4(m.bounds.center + Vector3.Scale(m.bounds.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); return o; }
                for (int i = 0; i < l.Count; i += 1000) { var part = l.Skip(i).Take(1000).ToList(); var b = Of(part[0].m); float R = 0; foreach (var q in part) { b.Encapsulate(Of(q.m)); R = Mathf.Max(R, q.r); } batches.Add(new Batch { m = m, mat = mat, a = part.Select(q => q.m).ToArray(), b = b, cull = Far(R), shadow = part[0].sh }); }
            }
            foreach (var l in map.lights) if (l.h >= 2.4 && l.h <= 3.8) { var m = lib.props.Get("_bulb|0"); if (m) { var g = Make("Лампа", m, lib.PropIn(Dim(Inside(l.x, l.y))), stat, false); g.transform.position = V3.On(l.x, l.y, l.h); g.layer = 10; } }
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
        Turf Sow(int ci, int cj)
        {
            const double st = .46; double S = map.size; var a = new List<Matrix4x4>(); var b = new List<Matrix4x4>(); double Fr(double v) { v = Math.Abs(Math.Sin(v) * 43758.5453); return v - Math.Floor(v); } float lo = 1e9f, hi = -1e9f;
            for (int j = (int)Math.Ceiling(cj * TURF / st); j * st < (cj + 1) * TURF; j++) for (int i = (int)Math.Ceiling(ci * TURF / st); i * st < (ci + 1) * TURF; i++)
            {
                double h1 = Fr(i * 127.1 + j * 311.7), h2 = Fr(i * 269.5 + j * 183.3), X = (i + h1) * st, Y = (j + h2) * st; bool wild = X < 0 || Y < 0 || X >= S || Y >= S; if (X < -30 || Y < -30 || X > S + 30 || Y > S + 30) continue; var (w, hard) = wild ? (1f, 0f) : ground.At(X, Y);
                if (w < .55 + h2 * .4 && (h2 > .09 || (hard > .78f && h2 > .022))) continue; double n = gn.At(X / 9, Y / 9, 2); if (n < .28 + h1 * .3 || Inside(X, Y) != null || map.land.Water(X, Y) > .02) continue; var up = V3.Normal(X, Y); if (up.y < .87f - h1 * .04f) continue;
                float s = (float)((.55 + n * .95) * (.75 + h2 * .5)); var p = V3.On(X, Y, -.02); lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); var m = Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0, (float)h1 * 360, 0), new Vector3(s, (float)(s * (.8 + n * .55)), s)); (((i * 7 + j * 3) % 5 + 5) % 5 < 2 ? a : b).Add(m);
            }
            var t = new Turf { half = a.Count }; a.AddRange(b); t.a = a.ToArray(); t.n = a.Count; t.b = new Bounds(new Vector3((ci + .5f) * TURF, (lo + hi) / 2 + .3f, -(cj + .5f) * TURF), new Vector3(TURF + 1, Mathf.Max(1, hi - lo + 1.4f), TURF + 1)); return t;
        }
        void Grass(double x, double y)
        {
            float R = grassR; Shader.SetGlobalVector("_S20Env", Shader.GetGlobalVector("_S20Env") is var e ? new Vector4(R * .68f, R, e.z, e.w) : default); if (R <= 0) return; int n = Mathf.CeilToInt(R / TURF), ci = (int)Math.Floor(x / TURF), cj = (int)Math.Floor(y / TURF); want.Clear(); var rp = new RenderParams(tuftMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
            for (int j = cj - n; j <= cj + n; j++) for (int i = ci - n; i <= ci + n; i++)
            {
                double dx = Math.Max(0, Math.Abs((i + .5) * TURF - x) - TURF / 2), dy = Math.Max(0, Math.Abs((j + .5) * TURF - y) - TURF / 2), d = U.Hypot(dx, dy); if (d > R) continue; long k = (long)(i + 5000) << 20 | (uint)(j + 5000); if (!turf.TryGetValue(k, out var t)) { want.Add((d, i, j)); continue; } int c = d < 14 ? t.n : t.half; if (c == 0) continue; rp.worldBounds = t.b; Graphics.RenderMeshInstanced(rp, tuft, 0, t.a, c);
            }
            want.Sort((a, b) => a.d.CompareTo(b.d)); for (int i = 0; i < want.Count && (first || i < 2); i++) turf[(long)(want[i].i + 5000) << 20 | (uint)(want[i].j + 5000)] = Sow(want[i].i, want[i].j); first = false;
            if (turf.Count > 400) foreach (var k in turf.Where(q => (q.Value.b.center - V3.On(x, y)).sqrMagnitude > R * R * 4).Select(q => q.Key).ToList()) turf.Remove(k);
        }

        /// <summary>Здание, внутри которого точка, или null.</summary>
        public Building Inside(double x, double y) { foreach (var B in map.buildings) { double dx = x - B.x, dy = y - B.y; if (dx * dx + dy * dy > (B.w * B.w + B.d * B.d) / 4 + 1) continue; double c = Math.Cos(B.rot), s = Math.Sin(B.rot); if (Math.Abs(dx * c + dy * s) < B.w / 2 + .1 && Math.Abs(-dx * s + dy * c) < B.d / 2 + .1) return B; } return null; }
        public void Update(Vector3 eye, double x, double y)
        {
            if (map.kind != "bar") Grass(x, y); float far = 1 / Mathf.Max(.002f, Shader.GetGlobalVector("_S20Fog").w) * 1.9f;
            foreach (var b in batches) { float d = Mathf.Sqrt(b.b.SqrDistance(eye)); if (d > b.cull * zoom || d > far) continue; var rp = new RenderParams(b.mat) { shadowCastingMode = b.shadow && d < 95 ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = b.b }; if (d > b.cull * wide) { if (!lens) continue; rp.camera = lens; } Graphics.RenderMeshInstanced(rp, b.m, 0, b.a); }
            at = Inside(x, y); if (at != null) Shader.SetGlobalVector("_S20In", new Vector4((float)at.x, -(float)at.y, (float)at.w / 2 + .1f, (float)at.d / 2 + .1f)); Shader.SetGlobalVector("_S20InR", at == null ? Vector4.zero : new Vector4((float)Math.Cos(at.rot), (float)Math.Sin(at.rot), 1, 0));
        }
        public void Dispose() { UnityEngine.Object.Destroy(root.gameObject); UnityEngine.Object.Destroy(ground.color); UnityEngine.Object.Destroy(ground.weight); UnityEngine.Object.Destroy(tuft); UnityEngine.Object.Destroy(tuftMat); foreach (var m in own) UnityEngine.Object.Destroy(m); }
    }
}
