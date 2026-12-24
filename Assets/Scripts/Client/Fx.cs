// Эффекты: частицы, лучи ЛЦУ и трассеры, следы крови, гильзы, Окна, осадки и туман.
// Координаты как в правилах: x, высота, y карты. В Unity они переводятся при записи в сетку.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using S20.Sim;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace S20.Client
{
    [StructLayout(LayoutKind.Sequential)] struct FxVtx { public Vector3 p; public Vector4 c, a, b; }

    /// <summary>Сетка из четырёхугольников, которую переписывают каждый кадр.</summary>
    sealed class FxMesh
    {
        static readonly VertexAttributeDescriptor[] L = { new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4) };
        readonly Mesh m; public readonly FxVtx[] v; public readonly int cap; public int n; public readonly Material mat; const MeshUpdateFlags F = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;
        public FxMesh(string name, int cap, string shader, string tex, Transform root)
        {
            this.cap = cap; v = new FxVtx[cap * 4]; m = new Mesh { name = name }; m.MarkDynamic(); m.SetVertexBufferParams(cap * 4, L); var ix = new ushort[cap * 6]; for (int i = 0; i < cap; i++) { int q = i * 4, k = i * 6; ix[k] = (ushort)q; ix[k + 1] = (ushort)(q + 1); ix[k + 2] = (ushort)(q + 2); ix[k + 3] = (ushort)q; ix[k + 4] = (ushort)(q + 2); ix[k + 5] = (ushort)(q + 3); }
            m.SetIndexBufferParams(ix.Length, IndexFormat.UInt16); m.SetIndexBufferData(ix, 0, 0, ix.Length, F); mat = Lib.New(shader); if (tex != null) mat.SetTexture("_MainTex", Lib.Tex("Sprites/" + tex));
            var g = new GameObject(name); g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; Flush();
        }
        public void Flush() { m.SetVertexBufferData(v, 0, 0, n * 4, 0, F); m.SetSubMesh(0, new SubMeshDescriptor(0, n * 6), F); m.bounds = new Bounds(Vector3.zero, Vector3.one * 5000); }
    }

    struct Part { public float x, y, z, vx, vy, vz, life, s0, s1, a, g, drag; public Vector3 c; public float t; }
    /// <summary>Спрайты: живые частицы и одноразовые точки текущего кадра.</summary>
    sealed class Parts
    {
        readonly FxMesh m; readonly List<Part> p = new List<Part>(); readonly float gain;
        public Parts(string name, string tex, bool add, int cap, Transform root, float gain = 1, bool soft = false) { m = new FxMesh(name, cap, add ? "FxSpriteAdd" : "FxSpriteAlpha", tex, root); m.mat.SetFloat("_Soft", soft ? 1 : 0); this.gain = gain; }
        public void Clear() => p.Clear();
        public void Emit(Part q) { if (p.Count > m.cap - 120) return; if (q.s1 == 0) q.s1 = q.s0; if (q.a == 0) q.a = 1; q.t = q.life; p.Add(q); }
        public void Begin() => m.n = 0;
        public void Dot(double x, double y, double z, float s, Vector3 c, float a = 1, float rot = 0) { if (m.n >= m.cap) return; Put(new Vector3((float)x, (float)y, -(float)z), s, new Vector4(c.x * gain, c.y * gain, c.z * gain, a), rot); }
        void Put(Vector3 q, float s, Vector4 c, float rot) { int i = m.n++ * 4; var v = m.v; for (int k = 0; k < 4; k++) { v[i + k].p = q; v[i + k].c = c; v[i + k].a = new Vector4(k == 0 || k == 3 ? -1 : 1, k < 2 ? -1 : 1, s, rot); } }
        public void Update(float dt)
        {
            for (int i = 0; i < p.Count; i++)
            {
                var o = p[i]; o.t -= dt; if (o.t <= 0) { p[i] = p[p.Count - 1]; p.RemoveAt(p.Count - 1); i--; continue; }
                float q = Mathf.Max(0, 1 - o.drag * dt); o.vx *= q; o.vz *= q; o.vy = o.vy * q - o.g * dt; o.x += o.vx * dt; o.y += o.vy * dt; o.z += o.vz * dt; float fl = o.g > 0 && o.vy < 0 ? V3.Ground(o.x, o.z) + .03f : -999; if (o.y < fl) { o.y = fl; o.vy *= -.25f; o.vx *= .5f; o.vz *= .5f; } p[i] = o;
                float t = 1 - o.t / o.life; Dot(o.x, o.y, o.z, o.s0 + (o.s1 - o.s0) * t, o.c, o.a * Mathf.Min(1, t * 8) * (1 - t), i);
            }
            m.Flush();
        }
    }
    /// <summary>Ленты от точки к точке, повёрнутые к камере.</summary>
    sealed class Beams
    {
        readonly FxMesh m; public Beams(Transform root) { m = new FxMesh("Лучи", 300, "FxBeam", null, root); }
        public void Begin() => m.n = 0; public bool Full => m.n > m.cap - 12;
        /// <summary>fade — яркость в конце относительно начала. Отрицательная ширина — ровный цвет без белой середины (луч ЛЦУ).</summary>
        public void Add(Vector3 a, Vector3 b, float w, Vector3 c, float al, float fade = 1) { if (m.n >= m.cap) return; int i = m.n++ * 4; for (int k = 0; k < 4; k++) m.v[i + k] = new FxVtx { p = a, b = b, c = new Vector4(c.x, c.y, c.z, al), a = new Vector4(k == 1 || k == 2 ? 1 : 0, k < 2 ? -1 : 1, w, fade) }; }
        public void Flush() => m.Flush();
    }

    public sealed class Fx
    {
        sealed class Shell { public Transform t; public Vector3 p, v; public float r, w, left, yaw; }
        sealed class Mist { public float x, z, y, s, v, a, r; }
        sealed class Anomaly { public Anom a; public GameObject g; public (Transform t, float r, float a, float h, float v)[] peb; }
        sealed class Arc { public Vector3[] p; public float t, l; }
        sealed class Window { public Exit e; public Material ring, shaft; public GameObject g; public float open; public Vector3 c; }
        readonly Transform root; readonly Lib lib; Transform room; readonly Parts glow, smoke, blob, flash; readonly Beams beams; readonly FxMesh stains, holes; int stainN, holeN; readonly HashSet<string> walls = new HashSet<string>(); static readonly Vector3 RED = new Vector3(1, .035f, .012f); readonly List<Shell> shells = new List<Shell>(); readonly Mesh shellMesh; readonly List<Mist> mist = new List<Mist>(); readonly List<Window> win = new List<Window>(); readonly List<Anomaly> an = new List<Anomaly>(); readonly List<Arc> arcs = new List<Arc>(); Material pebMat; Area inf; bool rain, bar; string weather;
        public Vector3 amb = Vector3.one * .5f; float time;
        public Fx(Lib lib, Transform parent)
        {
            this.lib = lib; root = new GameObject("Эффекты").transform; root.SetParent(parent, false); stains = new FxMesh("Пятна", 140, "FxStain", "blob", root); holes = new FxMesh("Пробоины", 200, "FxStain", "blob", root); smoke = new Parts("Дым", "smoke", false, 900, root, 1, true); blob = new Parts("Капли", "blob", false, 500, root); glow = new Parts("Свечение", "glow", true, 700, root, 1.3f); flash = new Parts("Вспышки", "flash", true, 160, root, 1.4f); beams = new Beams(root);
            var s = new VMesh(); s.Bar(new Vector3(0, -.0275f, 0), new Vector3(0, .0275f, 0), .012f, V3.Hex("#c79a45"), VMesh.Mat(.3f, .9f), 6); shellMesh = s.Build("Гильза");
        }
        static float R => Random.value; static float RR(float a, float b) => a + (b - a) * Random.value; public static Vector3 Lin(Color c) { c = c.linear; return new Vector3(c.r, c.g, c.b); }
        Vector3 Tint(float r, float g, float b) => new Vector3(r * amb.x, g * amb.y, b * amb.z);

        public void Reset(MapData map, Room rm)
        {
            var rr = rm as RaidRoom; bar = map.kind == "bar"; inf = map.areas?.Find(q => q.infected); foreach (var o in an) UnityEngine.Object.Destroy(o.g.GetComponentInChildren<MeshRenderer>(true).sharedMaterial); an.Clear(); arcs.Clear(); foreach (var w in win) { UnityEngine.Object.Destroy(w.ring); UnityEngine.Object.Destroy(w.shaft); } if (room) UnityEngine.Object.Destroy(room.gameObject); room = new GameObject("Комната").transform; room.SetParent(root, false); win.Clear(); mist.Clear(); shells.Clear(); stains.n = stainN = holes.n = holeN = 0; stains.Flush(); holes.Flush(); walls.Clear(); foreach (var w in map.walls) if (!Lib.IsLog(w.mat)) walls.Add(w.mat); glow.Clear(); smoke.Clear(); blob.Clear(); flash.Clear(); weather = map.weather; rain = weather == "rain"; if (rain) MakeRain();
            if (bar) return; int n = weather == "fog" ? 34 : weather == "rain" ? 14 : weather == "night" ? 12 : 7; float a = weather == "fog" ? .17f : .09f; for (int i = 0; i < n; i++) mist.Add(new Mist { x = RR(-40, 40), z = RR(-40, 40), y = RR(.2f, 1.6f), s = RR(8, 15), v = RR(.15f, .6f), a = a * RR(.6f, 1.2f), r = R * 6 });
            if (rr == null) return; foreach (var e in rr.exits) MakeWindow(e); foreach (var o in rr.anoms) MakeAnomaly(o);
        }
        /// <summary>Аномалия: рисунок на земле, у отвеса ещё и камни, которые ходят по кругу.</summary>
        void MakeAnomaly(Anom a)
        {
            var g = new GameObject("Аномалия " + a.kind); g.transform.SetParent(room, false); g.transform.position = V3.On(a.x, a.y); float r = (float)a.r + .35f; var disc = Drape(a.x, a.y, r);
            var m = Lib.New("FxDisc"); m.SetFloat("_Open", a.kind == "steam" ? 0 : a.kind == "volt" ? 1 : a.kind == "plumb" ? 2 : 3); m.SetFloat("_Soft", (float)(a.x % 17)); Obj("Круг", disc, m, g.transform); var o = new Anomaly { a = a, g = g };
            if (a.kind == "plumb")
            {
                o.peb = new (Transform, float, float, float, float)[9];
                for (int i = 0; i < 9; i++) { var b = new GameObject("Камень"); b.transform.SetParent(g.transform, false); b.transform.localScale = Vector3.one * RR(.1f, .24f); b.AddComponent<MeshFilter>().sharedMesh = lib.props.Get("rock|" + i % 3); b.AddComponent<MeshRenderer>().sharedMaterial = lib.Prop; o.peb[i] = (b.transform, RR(.35f, (float)a.r), R * 6, RR(.3f, 1.7f), RR(.5f, 1.3f)); }
            }
            an.Add(o);
        }
        /// <summary>Квадратный лист, который повторяет землю под собой.</summary>
        static Mesh Drape(double x, double y, float r)
        {
            int n = V3.land.h == null ? 1 : Mathf.CeilToInt(r * 2 / .5f); float z = V3.Ground(x, y), st = r * 2 / n; var q = new Tris(); Vector3 P(int i, int j) { float u = -r + i * st, v = -r + j * st; return new Vector3(u, V3.Ground(x + u, y + v) - z + .045f, v); } Vector2 T(int i, int j) => new Vector2(i / (float)n, 1 - j / (float)n);
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) q.Quad(P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), P(i, j), Vector3.up, T(i, j + 1), T(i + 1, j + 1), T(i + 1, j), T(i, j)); return q.Build();
        }
        /// <summary>Разряд. Высоты считаются от земли.</summary>
        void MakeArc(double ax, double ay, double az, double bx, double by, double bz, float life)
        {
            const int n = 6; var p = new Vector3[n + 1]; Vector3 a = V3.On(ax, az, ay), b = V3.On(bx, bz, by); for (int i = 0; i <= n; i++) { p[i] = Vector3.Lerp(a, b, i / (float)n); if (i > 0 && i < n) p[i] += new Vector3(RR(-.22f, .22f), RR(-.16f, .16f), RR(-.22f, .22f)); } arcs.Add(new Arc { p = p, t = life, l = life });
        }
        /// <summary>Разряд трансформатора.</summary>
        public void Zap(double x, double z, double r)
        {
            float X = (float)x, Z = (float)z, q = (float)r, G = V3.Ground(x, z); glow.Emit(new Part { x = X, y = G + .7f, z = Z, life = .22f, s0 = q * 5, s1 = q * 3, c = new Vector3(.5f, 1.1f, 2.4f), a = 1 }); for (int i = 0; i < 7; i++) MakeArc(x, .05, z, x + RR(-q, q) * 1.2f, RR(.4f, 2.2f), z + RR(-q, q) * 1.2f, .24f);
            for (int i = 0; i < 12; i++) glow.Emit(new Part { x = X, y = G + .3f, z = Z, vx = RR(-4, 4), vy = RR(1, 5), vz = RR(-4, 4), life = RR(.2f, .5f), s0 = .1f, s1 = .03f, c = new Vector3(1.5f, 2.6f, 4), g = 9 });
        }
        void Anomalies(float dt, double px, double pz)
        {
            foreach (var o in an)
            {
                var a = o.a; bool on = U.Dist(a.x, a.y, px, pz) < 90; if (o.g.activeSelf != on) o.g.SetActive(on); if (!on) continue; float x = (float)a.x, z = (float)a.y, r0 = (float)a.r, q = R * 6.28f, G = V3.Ground(x, z);
                switch (a.kind)
                {
                    case "steam":
                        if (R < dt * 22) { float r = Mathf.Sqrt(R) * r0 * .8f, X = x + Mathf.Cos(q) * r, Z = z + Mathf.Sin(q) * r; smoke.Emit(new Part { x = X, y = G + .1f, z = Z, vx = RR(-.2f, .2f), vy = RR(1.2f, 3), vz = RR(-.2f, .2f), life = RR(.7f, 1.5f), s0 = .3f, s1 = 1.5f, c = Tint(1.05f, 1, .92f), a = .34f, drag = .8f }); if (R < .3f) glow.Emit(new Part { x = X, y = G + .1f, z = Z, vy = RR(1, 3), life = .5f, s0 = .14f, s1 = .04f, c = new Vector3(3, 1.2f, .3f), g = 4 }); }
                        break;
                    case "volt": if (R < dt * 5) MakeArc(x + Mathf.Cos(q) * r0, .05, z + Mathf.Sin(q) * r0, x + RR(-.6f, .6f), RR(.1f, .9f), z + RR(-.6f, .6f), .1f); break;
                    case "plumb":
                        foreach (var p in o.peb) { float w = p.a + time * p.v; p.t.localPosition = new Vector3(Mathf.Cos(w) * p.r, p.h + Mathf.Sin(time * 1.4f + p.a) * .12f, -Mathf.Sin(w) * p.r); p.t.localRotation = Quaternion.Euler(w * 57.3f, w * 40, 0); }
                        if (R < dt * 10) { float r = r0 + 1.4f; smoke.Emit(new Part { x = x + Mathf.Cos(q) * r, y = G + RR(.1f, 1), z = z + Mathf.Sin(q) * r, vx = -Mathf.Cos(q) * 2.4f, vz = -Mathf.Sin(q) * 2.4f, vy = .2f, life = .8f, s0 = .3f, s1 = .06f, c = Tint(.5f, .45f, .36f), a = .5f }); }
                        break;
                    default: if (R < dt * 3) glow.Emit(new Part { x = x + RR(-1, 1) * r0, y = G + .1f, z = z + RR(-1, 1) * r0, vy = RR(.3f, .7f), life = RR(.8f, 1.6f), s0 = .09f, s1 = .03f, c = new Vector3(1.4f, .8f, .3f), a = .7f }); break;
                }
            }
            for (int i = arcs.Count - 1; i >= 0; i--) { var a = arcs[i]; a.t -= dt; if (a.t <= 0) { arcs.RemoveAt(i); continue; } for (int k = 0; k + 1 < a.p.Length; k++) beams.Add(a.p[k], a.p[k + 1], .05f, new Vector3(.55f, .8f, 1), a.t / a.l); }
            // Споры заражения вокруг игрока
            if (inf != null && U.Dist(inf.x, inf.y, px, pz) < inf.r + 16) for (int i = 0; i < 2; i++) if (R < dt * 26)
            {
                float q = R * 6.28f, r = Mathf.Sqrt(R) * 16, x = (float)px + Mathf.Cos(q) * r, z = (float)pz + Mathf.Sin(q) * r; if (U.Dist(x, z, inf.x, inf.y) > inf.r) continue; float G = V3.Ground(x, z); smoke.Emit(new Part { x = x, y = G + RR(.1f, 2.8f), z = z, vx = RR(-.4f, .4f), vy = RR(.05f, .4f), vz = RR(-.4f, .4f), life = RR(2, 4), s0 = RR(.025f, .05f), s1 = .03f, c = Tint(1.5f, 1.25f, .4f), a = 1.6f });
                if (R < .25f) smoke.Emit(new Part { x = x, y = G + .4f, z = z, vx = RR(-.3f, .3f), vy = .1f, vz = RR(-.3f, .3f), life = RR(3, 5), s0 = 1.6f, s1 = 3.4f, c = Tint(.85f, .72f, .3f), a = .2f });
            }
        }
        GameObject Obj(string name, Mesh m, Material mat, Transform p) { var g = new GameObject(name); g.transform.SetParent(p, false); g.AddComponent<MeshFilter>().sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; return g; }
        void MakeRain()
        {
            const int n = 1300; var p = new Vector3[n * 2]; var u = new Vector2[n * 2]; var ix = new int[n * 2]; for (int i = 0; i < n; i++) { float x = R, z = R, o = R, v = RR(.85f, 1.2f); for (int k = 0; k < 2; k++) { p[i * 2 + k] = new Vector3(x, k, z); u[i * 2 + k] = new Vector2(o, v); ix[i * 2 + k] = i * 2 + k; } }
            var m = new Mesh { name = "Дождь", vertices = p, uv = u }; m.SetIndices(ix, MeshTopology.Lines, 0); m.bounds = new Bounds(Vector3.zero, Vector3.one * 5000); Obj("Дождь", m, Lib.New("FxRain"), room);
        }
        void MakeWindow(Exit e)
        {
            var c = V3.Hex(e.rule != null ? "#ff9a4a" : "#ffe0a0"); var g = new GameObject("Окно " + e.name); g.transform.SetParent(room, false); g.transform.position = V3.On(e.x, e.y); float r = (float)e.r; Vector2 U(float x, float y) => new Vector2(x, y);
            var ring = Lib.New("FxRing"); ring.SetColor("_Color", c); Obj("Кольцо", Drape(e.x, e.y, r), ring, g.transform);
            var t = new Tris(); const int n = 40; for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2 / n, b = (i + 1) * Mathf.PI * 2 / n; Vector3 P(float k, float y) => new Vector3(Mathf.Cos(k) * r * .9f, y, Mathf.Sin(k) * r * .9f); t.Quad(P(a, -.7f), P(b, -.7f), P(b, 5.4f), P(a, 5.4f), Vector3.up, U((float)i / n, 0), U((i + 1f) / n, 0), U((i + 1f) / n, 1), U((float)i / n, 1)); }
            var shaft = Lib.New("FxShaft"); shaft.SetColor("_Color", c); Obj("Столб", t.Build(), shaft, g.transform); win.Add(new Window { e = e, ring = ring, shaft = shaft, g = g, c = Lin(c) });
        }

        /* ---------- Разовые эффекты ---------- */
        /// <summary>Выстрел: дым, гильза, а у чужих и вспышка. Свою вспышку вид рисует покадрово, чтобы она не отставала от дула.</summary>
        public void Shot(Vector3 p, Vector3 d, Vector3 port, Vector3 side, string cls, bool silent, bool own)
        {
            float big = cls == "shotgun" || cls == "sniper" ? 1.5f : cls == "pistol" ? .75f : 1, X = p.x, Y = p.y, Z = -p.z, dx = d.x, dy = d.y, dz = -d.z;
            if (!silent && !own) { flash.Emit(new Part { x = X + dx * .12f, y = Y + dy * .12f, z = Z + dz * .12f, life = .055f, s0 = .6f * big, s1 = .85f * big, c = new Vector3(6, 3.6f, 1.5f), a = 1.6f }); glow.Emit(new Part { x = X, y = Y, z = Z, life = .07f, s0 = 2 * big, c = new Vector3(2.2f, 1.2f, .5f), a = .7f }); }
            for (int i = 0; i < (silent ? 2 : 3); i++) { float f = own ? .35f + .25f * i : .2f * i, v = RR(1.2f, 4); smoke.Emit(new Part { x = X + dx * f, y = Y + dy * f, z = Z + dz * f, vx = dx * v, vy = dy * v + RR(.15f, .5f), vz = dz * v, life = RR(.3f, .7f), s0 = own ? .06f : .14f, s1 = (own ? .42f : .7f) * big, c = Tint(.75f, .74f, .7f), a = own ? .16f : .3f, drag = 4 }); }
            float n = RR(1.8f, 2.8f); if (shells.Count > 65) { UnityEngine.Object.Destroy(shells[0].t.gameObject); shells.RemoveAt(0); } var g = Obj("Гильза", shellMesh, lib.Item, room); shells.Add(new Shell { t = g.transform, p = new Vector3(port.x, port.y, -port.z), v = new Vector3(side.x * n - dx * RR(.2f, .7f), RR(1.3f, 2.2f), -side.z * n - dz * RR(.2f, .7f)), r = R * 6, w = RR(-20, 20), left = 14, yaw = Mathf.Atan2(dz, dx) });
        }
        /// <summary>Вспышка у дула в этом кадре.</summary>
        public void Muzzle(Vector3 p, Vector3 d, string cls, float k)
        {
            float big = (cls == "shotgun" || cls == "sniper" ? 1.5f : cls == "pistol" ? .7f : 1) * k; var c = new Vector3(6, 3.6f, 1.5f); for (int i = 0; i < 3; i++) { var q = p + d * (.03f + i * .07f * big); flash.Dot(q.x, q.y, -q.z, (.26f - i * .06f) * big, c, 1.1f - i * .25f, R * 6); } glow.Dot(p.x, p.y, -p.z, .55f * big, new Vector3(2.2f, 1.2f, .5f), .35f);
        }
        /// <summary>Из чего сделано то, во что попали: 0 камень, 1 дерево, 2 металл, 3 земля.</summary>
        static int Stuff(string k)
        {
            if (k == null || k == "ground" || k == "sandbags" || k == "hay") return 3; if (Lib.IsLog(k) || k == "plank" || k == "picket" || k == "birch" || k == "pine" || k == "spruce" || k == "dead" || k == "stump" || k == "log" || k == "woodpile" || k == "table" || k == "pallet" || k == "outhouse" || k == "spool" || k == "counter" || k == "bed" || k == "piano") return 1;
            return k.Contains("concrete") || k.Contains("brick") || k.Contains("plaster") || k == "po2" || k == "rock" || k == "bigrock" || k == "column" || k == "chimney" || k == "stele" || k == "stove" || k == "well" || k == "panel" || k == "lab" || k == "tile" ? 0 : 2;
        }
        /// <summary>Попадание в преграду: крошка, искры по металлу, отверстие в стене.</summary>
        public void Impact(Vector3 p, Vector3 d, Vector3 n, string kind)
        {
            int m = Stuff(kind); float X = p.x, Y = p.y, Z = -p.z, nx = n.x, ny = n.y, nz = -n.z; var c = m == 0 ? Tint(.72f, .69f, .62f) : m == 1 ? Tint(.6f, .47f, .32f) : m == 2 ? Tint(.5f, .5f, .5f) : Tint(.5f, .42f, .31f);
            for (int i = 0; i < (m == 2 ? 2 : 5); i++) { float v = RR(.4f, 2.4f); smoke.Emit(new Part { x = X + nx * .04f, y = Y + ny * .04f, z = Z + nz * .04f, vx = nx * v + RR(-.5f, .5f), vy = ny * v + RR(.1f, .9f), vz = nz * v + RR(-.5f, .5f), life = RR(.3f, .9f), s0 = .07f, s1 = RR(.35f, .7f), c = c, a = .5f, drag = 3.5f }); }
            if (m != 2) for (int i = 0; i < 6; i++) { float v = RR(1, 4); blob.Emit(new Part { x = X, y = Y, z = Z, vx = nx * v + RR(-1.4f, 1.4f), vy = ny * v + RR(.4f, 2.4f), vz = nz * v + RR(-1.4f, 1.4f), life = RR(.4f, .9f), s0 = RR(.015f, .045f), c = c * .7f, a = 2, g = 12 }); }
            if (m == 2 || m == 0 && R < .4f) for (int i = 0; i < 6; i++) { float v = RR(2, 7); glow.Emit(new Part { x = X, y = Y, z = Z, vx = nx * v + RR(-2.5f, 2.5f), vy = ny * v + RR(-.5f, 3), vz = nz * v + RR(-2.5f, 2.5f), life = RR(.12f, .35f), s0 = .035f, s1 = .01f, c = new Vector3(5, 2.8f, 1), g = 12 }); }
            if (kind != null && walls.Contains(kind)) { int i = holeN++ % holes.cap; holes.n = Mathf.Min(holes.cap, holeN); var k = m == 1 ? new Vector3(.05f, .03f, .015f) : m == 2 ? new Vector3(.03f, .03f, .03f) : new Vector3(.09f, .08f, .07f); Lay(holes, i, p + n * (.004f + i % 7 * .0004f), n, RR(.05f, .08f), R * 6, new Vector4(k.x * amb.x, k.y * amb.y, k.z * amb.z, .95f)); holes.Flush(); }
        }
        public void Hit(Vector3 p, Vector3 d, bool blood, bool big)
        {
            if (!blood) { Impact(p, d, -d, "metal"); return; } float X = p.x, Y = p.y, Z = -p.z, a = d.x, b = -d.z;
            smoke.Emit(new Part { x = X, y = Y, z = Z, vx = a * .8f, vy = .2f, vz = b * .8f, life = .35f, s0 = .1f, s1 = .45f, c = Tint(.45f, .06f, .04f), a = .5f, drag = 3 }); for (int i = 0; i < (big ? 14 : 8); i++) blob.Emit(new Part { x = X, y = Y + RR(-.06f, .06f), z = Z, vx = a * RR(.5f, 4) + RR(-1, 1), vy = RR(.2f, 2.2f), vz = b * RR(.5f, 4) + RR(-1, 1), life = RR(.3f, .7f), s0 = RR(.025f, .06f), s1 = RR(.03f, .08f), c = Tint(.42f, .045f, .03f), a = 1.8f, g = 9 });
            if (R < (big ? 1 : .55f)) Stain(X + a * RR(.3f, 1.2f), Z + b * RR(.3f, 1.2f), RR(.25f, .6f) * (big ? 1.4f : 1));
        }
        /// <summary>Плоское пятно по нормали поверхности.</summary>
        static void Lay(FxMesh m, int i, Vector3 o, Vector3 n, float s, float ang, Vector4 k)
        {
            var t = Vector3.Cross(n, Mathf.Abs(n.y) > .9f ? Vector3.right : Vector3.up).normalized; var b = Vector3.Cross(n, t); float c = Mathf.Cos(ang) * s / 2, d = Mathf.Sin(ang) * s / 2; Vector3 P(float u, float v) => o + t * (u * c - v * d) + b * (u * d + v * c);
            m.v[i * 4] = new FxVtx { p = P(-1, -1), c = k, a = new Vector4(0, 0) }; m.v[i * 4 + 1] = new FxVtx { p = P(1, -1), c = k, a = new Vector4(1, 0) }; m.v[i * 4 + 2] = new FxVtx { p = P(1, 1), c = k, a = new Vector4(1, 1) }; m.v[i * 4 + 3] = new FxVtx { p = P(-1, 1), c = k, a = new Vector4(0, 1) };
        }
        /// <summary>Пятно крови на земле.</summary>
        public void Stain(double x, double z, float s)
        {
            int i = stainN++ % stains.cap; stains.n = Mathf.Min(stains.cap, stainN); var col = V3.Hex("#4a0f0a").linear; Lay(stains, i, V3.On(x, z, .035 + i % 9 * .0012), V3.Normal(x, z), s, R * 6, new Vector4(col.r * amb.x, col.g * amb.y, col.b * amb.z, .78f)); stains.Flush();
        }
        public void Dust(double x, double z, int n = 5, float s = .7f) { float G = V3.Ground(x, z); for (int i = 0; i < n; i++) smoke.Emit(new Part { x = (float)x + RR(-.3f, .3f), y = G + .12f, z = (float)z + RR(-.3f, .3f), vx = RR(-.9f, .9f), vy = RR(.1f, .5f), vz = RR(-.9f, .9f), life = RR(.4f, .9f), s0 = .25f, s1 = s * RR(.8f, 1.4f), c = Tint(.55f, .49f, .38f), a = .35f, drag = 2 }); }
        public void Glow(double x, double y, double z, float s, Vector3 c, float a) => glow.Dot(x, y, z, s, c, a);
        /// <summary>Дым и искры костра или печи.</summary>
        public void Fire(double x, double z, float dt) { float G = V3.Ground(x, z); if (R < dt * 9) smoke.Emit(new Part { x = (float)x + RR(-.15f, .15f), y = G + .7f, z = (float)z + RR(-.15f, .15f), vx = RR(.1f, .5f), vy = RR(.7f, 1.3f), vz = RR(-.2f, .2f), life = RR(1.6f, 3), s0 = .3f, s1 = 1.7f, c = Tint(.34f, .33f, .32f), a = .22f, drag = .2f }); if (R < dt * 7) glow.Emit(new Part { x = (float)x + RR(-.2f, .2f), y = G + .4f, z = (float)z + RR(-.2f, .2f), vx = RR(-.3f, .5f), vy = RR(.9f, 2.1f), vz = RR(-.3f, .3f), life = RR(.5f, 1.3f), s0 = .07f, s1 = .02f, c = new Vector3(4, 1.6f, .4f), a = 1 }); if (R < dt * 26) flash.Emit(new Part { x = (float)x + RR(-.16f, .16f), y = G + RR(.2f, .4f), z = (float)z + RR(-.16f, .16f), vy = RR(.5f, 1.1f), life = RR(.22f, .45f), s0 = .5f, s1 = .16f, c = new Vector3(2.4f, .85f, .16f), a = .55f }); }

        public void Begin() { glow.Begin(); smoke.Begin(); blob.Begin(); flash.Begin(); beams.Begin(); }
        /// <summary>Луч ЛЦУ: тонкая полупрозрачная нить и точка там, где он упёрся.</summary>
        public void Laser(Vector3 a, Vector3 b, Vector3 eye, float k, bool dot)
        {
            if (beams.Full) return; beams.Add(a, b, -.0035f, RED, .3f * k, .7f); if (!dot) return; float d = Vector3.Distance(b, eye); b += (eye - b).normalized * .02f; glow.Dot(b.x, b.y, -b.z, .02f + d * .0032f, new Vector3(3.2f, .5f, .35f), .9f * k); glow.Dot(b.x, b.y, -b.z, .07f + d * .011f, RED, .5f * k);
        }
        /// <summary>Столб света над предметом наряда.</summary>
        public void Beacon(double x, double y) => beams.Add(V3.On(x, y, .4), V3.On(x, y, 2.8), .08f, new Vector3(.9f, .25f, .1f), .4f, 0);
        public void Tracer(Vector3 a, Vector3 b, bool own) { if (!beams.Full) beams.Add(a, b, .02f, new Vector3(1, .72f, .35f), own ? .55f : 1); }

        public void Update(float dt, Room rm, double px, double pz, Vector3 eye, bool outdoors)
        {
            time += dt; float X = (float)px, Z = (float)pz, G0 = V3.Ground(px, pz); var rr = rm as RaidRoom; Anomalies(dt, px, pz);
            foreach (var w in win)
            {
                double D = U.Dist(w.e.x, w.e.y, px, pz); w.g.SetActive(D < 140); w.open += ((rr.ExitOpen(w.e) ? 1 : 0) - w.open) * Mathf.Min(1, dt * 1.5f); w.ring.SetFloat("_Open", w.open); w.shaft.SetFloat("_Open", w.open);
                if (D < 40 && w.open > .5f && R < dt * 12) { float q = R * 6.28f, r = Mathf.Sqrt(R) * (float)w.e.r * .85f; glow.Emit(new Part { x = (float)w.e.x + Mathf.Cos(q) * r, y = V3.Ground(w.e.x, w.e.y) + .1f, z = (float)w.e.y + Mathf.Sin(q) * r, vy = RR(.5f, 1.3f), life = RR(1, 2.2f), s0 = .1f, s1 = .04f, c = w.c * 2, a = .9f }); }
            }
            if (!bar && weather != "night" && R < dt * 2.2f) { float q = R * 6.28f, r = RR(3, 18); blob.Emit(new Part { x = X + Mathf.Cos(q) * r, y = G0 + RR(4, 7), z = Z + Mathf.Sin(q) * r, vx = RR(-.7f, .7f), vy = -.9f, vz = RR(-.7f, .7f), life = 6, s0 = .05f, c = Tint(.85f, .52f, .12f), a = 2 }); }
            if (rain) for (int i = 0; i < 3; i++) if (R < dt * 60) { float q = R * 6.28f, r = outdoors ? Mathf.Sqrt(R) * 16 : 7 + R * 9; float ax = X + Mathf.Cos(q) * r, az = Z + Mathf.Sin(q) * r; smoke.Emit(new Part { x = ax, y = V3.Ground(ax, az) + .04f, z = az, vy = .4f, life = .2f, s0 = .03f, s1 = .12f, c = Tint(1.2f, 1.3f, 1.35f), a = .8f }); }
            foreach (var m in mist) { m.x += m.v * dt; const float W = 80; float x = Mathf.Repeat(m.x - X + 40, W) - 40, z = Mathf.Repeat(m.z - Z + 40, W) - 40, d = Mathf.Sqrt(x * x + z * z), k = 1 - Mathf.Min(1, d / 40); smoke.Dot(X + x, V3.Ground(X + x, Z + z) + m.y, Z + z, m.s, Tint(.85f, .9f, .9f), m.a * Mathf.Min(1, k * 2.4f) * Mathf.Clamp01((d - 5) / 7) * (outdoors ? 1 : .25f), m.r + time * .02f * m.v); }
            for (int i = 0; i < shells.Count; i++)
            {
                var s = shells[i]; s.left -= dt; if (s.left <= 0) { UnityEngine.Object.Destroy(s.t.gameObject); shells.RemoveAt(i--); continue; } float fl = V3.Ground(s.p.x, s.p.z) + .012f; if (s.p.y <= fl && s.v.y <= 0) continue;
                s.v.y -= 9.8f * dt; s.p += s.v * dt; s.r += s.w * dt; if (s.p.y < fl) { s.p.y = fl; s.v.y = s.v.y < -1.2f ? -s.v.y * .35f : 0; s.v.x *= .5f; s.v.z *= .5f; s.w *= .5f; if (s.v.y == 0) s.v = Vector3.zero; } s.t.SetPositionAndRotation(V3.At(s.p.x, s.p.z, s.p.y), Quaternion.Euler(s.p.y > fl + .01f ? s.r * 57.3f : 90, s.yaw * 57.3f, 90));
            }
            smoke.Update(dt); blob.Update(dt); glow.Update(dt); flash.Update(dt); beams.Flush();
        }
    }
}
