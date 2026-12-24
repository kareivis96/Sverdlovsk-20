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
                float q = Mathf.Max(0, 1 - o.drag * dt); o.vx *= q; o.vz *= q; o.vy = o.vy * q - o.g * dt; o.x += o.vx * dt; o.y += o.vy * dt; o.z += o.vz * dt; if (o.g > 0 && o.y < .04f) { o.y = .04f; o.vy *= -.25f; o.vx *= .5f; o.vz *= .5f; } p[i] = o;
                float t = 1 - o.t / o.life; Dot(o.x, o.y, o.z, o.s0 + (o.s1 - o.s0) * t, o.c, o.a * Mathf.Min(1, t * 8) * (1 - t), i);
            }
            m.Flush();
        }
    }
    /// <summary>Ленты от точки к точке, повёрнутые к камере.</summary>
    sealed class Beams
    {
        readonly FxMesh m; public Beams(Transform root) { m = new FxMesh("Лучи", 300, "FxBeam", null, root); }
        public void Begin() => m.n = 0;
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
        readonly Transform root; readonly Lib lib; Transform room; readonly Parts glow, smoke, blob, flash; readonly Beams beams; readonly FxMesh stains; int stainN; readonly List<Shell> shells = new List<Shell>(); readonly Mesh shellMesh; readonly List<Mist> mist = new List<Mist>(); readonly List<Window> win = new List<Window>(); readonly List<Anomaly> an = new List<Anomaly>(); readonly List<Arc> arcs = new List<Arc>(); Material pebMat; Area inf; bool rain, bar; string weather;
        public Vector3 amb = Vector3.one * .5f; float time;
        public Fx(Lib lib, Transform parent)
        {
            this.lib = lib; root = new GameObject("Эффекты").transform; root.SetParent(parent, false); stains = new FxMesh("Пятна", 140, "FxStain", "blob", root); smoke = new Parts("Дым", "smoke", false, 900, root, 1, true); blob = new Parts("Капли", "blob", false, 500, root); glow = new Parts("Свечение", "glow", true, 700, root, 1.3f); flash = new Parts("Вспышки", "flash", true, 160, root, 1.4f); beams = new Beams(root);
            var s = new VMesh(); s.Bar(new Vector3(0, -.0275f, 0), new Vector3(0, .0275f, 0), .012f, V3.Hex("#c79a45"), VMesh.Mat(.3f, .9f), 6); shellMesh = s.Build("Гильза");
        }
        static float R => Random.value; static float RR(float a, float b) => a + (b - a) * Random.value; public static Vector3 Lin(Color c) { c = c.linear; return new Vector3(c.r, c.g, c.b); }
        Vector3 Tint(float r, float g, float b) => new Vector3(r * amb.x, g * amb.y, b * amb.z);

        public void Reset(MapData map, Room rm)
        {
            var rr = rm as RaidRoom; bar = map.kind == "bar"; inf = map.areas?.Find(q => q.infected); foreach (var o in an) UnityEngine.Object.Destroy(o.g.GetComponentInChildren<MeshRenderer>(true).sharedMaterial); an.Clear(); arcs.Clear(); foreach (var w in win) { UnityEngine.Object.Destroy(w.ring); UnityEngine.Object.Destroy(w.shaft); } if (room) UnityEngine.Object.Destroy(room.gameObject); room = new GameObject("Комната").transform; room.SetParent(root, false); win.Clear(); mist.Clear(); shells.Clear(); stains.n = stainN = 0; stains.Flush(); glow.Clear(); smoke.Clear(); blob.Clear(); flash.Clear(); weather = map.weather; rain = weather == "rain"; if (rain) MakeRain();
            if (bar) return; int n = weather == "fog" ? 34 : weather == "rain" ? 14 : weather == "night" ? 12 : 7; float a = weather == "fog" ? .17f : .09f; for (int i = 0; i < n; i++) mist.Add(new Mist { x = RR(-32, 32), z = RR(-32, 32), y = RR(.5f, 1.7f), s = RR(7, 13), v = RR(.15f, .6f), a = a * RR(.6f, 1.2f), r = R * 6 });
            if (rr == null) return; foreach (var e in rr.exits) MakeWindow(e); foreach (var o in rr.anoms) MakeAnomaly(o);
        }
        /// <summary>Аномалия: рисунок на земле, у отвеса ещё и камни, которые ходят по кругу.</summary>
        void MakeAnomaly(Anom a)
        {
            var g = new GameObject("Аномалия " + a.kind); g.transform.SetParent(room, false); g.transform.position = V3.At(a.x, a.y); float r = (float)a.r + .35f; Vector2 U(float x, float y) => new Vector2(x, y); var q = new Tris(); q.Quad(new Vector3(-r, .045f, r), new Vector3(r, .045f, r), new Vector3(r, .045f, -r), new Vector3(-r, .045f, -r), Vector3.up, U(0, 0), U(1, 0), U(1, 1), U(0, 1));
            var m = Lib.New("FxDisc"); m.SetFloat("_Open", a.kind == "steam" ? 0 : a.kind == "volt" ? 1 : a.kind == "plumb" ? 2 : 3); m.SetFloat("_Soft", (float)(a.x % 17)); Obj("Круг", q.Build(), m, g.transform); var o = new Anomaly { a = a, g = g };
            if (a.kind == "plumb")
            {
                o.peb = new (Transform, float, float, float, float)[9];
                for (int i = 0; i < 9; i++) { var b = new GameObject("Камень"); b.transform.SetParent(g.transform, false); b.transform.localScale = Vector3.one * RR(.1f, .24f); b.AddComponent<MeshFilter>().sharedMesh = lib.props.Get("rock|" + i % 3); b.AddComponent<MeshRenderer>().sharedMaterial = lib.Prop; o.peb[i] = (b.transform, RR(.35f, (float)a.r), R * 6, RR(.3f, 1.7f), RR(.5f, 1.3f)); }
            }
            an.Add(o);
        }
        void MakeArc(double ax, double ay, double az, double bx, double by, double bz, float life)
        {
            const int n = 6; var p = new Vector3[n + 1]; Vector3 a = V3.At(ax, az, ay), b = V3.At(bx, bz, by); for (int i = 0; i <= n; i++) { p[i] = Vector3.Lerp(a, b, i / (float)n); if (i > 0 && i < n) p[i] += new Vector3(RR(-.22f, .22f), RR(-.16f, .16f), RR(-.22f, .22f)); } arcs.Add(new Arc { p = p, t = life, l = life });
        }
        /// <summary>Разряд трансформатора.</summary>
        public void Zap(double x, double z, double r)
        {
            float X = (float)x, Z = (float)z, q = (float)r; glow.Emit(new Part { x = X, y = .7f, z = Z, life = .22f, s0 = q * 5, s1 = q * 3, c = new Vector3(.5f, 1.1f, 2.4f), a = 1 }); for (int i = 0; i < 7; i++) MakeArc(x, .05, z, x + RR(-q, q) * 1.2f, RR(.4f, 2.2f), z + RR(-q, q) * 1.2f, .24f);
            for (int i = 0; i < 12; i++) glow.Emit(new Part { x = X, y = .3f, z = Z, vx = RR(-4, 4), vy = RR(1, 5), vz = RR(-4, 4), life = RR(.2f, .5f), s0 = .1f, s1 = .03f, c = new Vector3(1.5f, 2.6f, 4), g = 9 });
        }
        void Anomalies(float dt, double px, double pz)
        {
            foreach (var o in an)
            {
                var a = o.a; bool on = U.Dist(a.x, a.y, px, pz) < 42; if (o.g.activeSelf != on) o.g.SetActive(on); if (!on) continue; float x = (float)a.x, z = (float)a.y, r0 = (float)a.r, q = R * 6.28f;
                switch (a.kind)
                {
                    case "steam":
                        if (R < dt * 22) { float r = Mathf.Sqrt(R) * r0 * .8f, X = x + Mathf.Cos(q) * r, Z = z + Mathf.Sin(q) * r; smoke.Emit(new Part { x = X, y = .1f, z = Z, vx = RR(-.2f, .2f), vy = RR(1.2f, 3), vz = RR(-.2f, .2f), life = RR(.7f, 1.5f), s0 = .3f, s1 = 1.5f, c = Tint(1.05f, 1, .92f), a = .34f, drag = .8f }); if (R < .3f) glow.Emit(new Part { x = X, y = .1f, z = Z, vy = RR(1, 3), life = .5f, s0 = .14f, s1 = .04f, c = new Vector3(3, 1.2f, .3f), g = 4 }); }
                        break;
                    case "volt": if (R < dt * 5) MakeArc(x + Mathf.Cos(q) * r0, .05, z + Mathf.Sin(q) * r0, x + RR(-.6f, .6f), RR(.1f, .9f), z + RR(-.6f, .6f), .1f); break;
                    case "plumb":
                        foreach (var p in o.peb) { float w = p.a + time * p.v; p.t.localPosition = new Vector3(Mathf.Cos(w) * p.r, p.h + Mathf.Sin(time * 1.4f + p.a) * .12f, -Mathf.Sin(w) * p.r); p.t.localRotation = Quaternion.Euler(w * 57.3f, w * 40, 0); }
                        if (R < dt * 10) { float r = r0 + 1.4f; smoke.Emit(new Part { x = x + Mathf.Cos(q) * r, y = RR(.1f, 1), z = z + Mathf.Sin(q) * r, vx = -Mathf.Cos(q) * 2.4f, vz = -Mathf.Sin(q) * 2.4f, vy = .2f, life = .8f, s0 = .3f, s1 = .06f, c = Tint(.5f, .45f, .36f), a = .5f }); }
                        break;
                    default: if (R < dt * 3) glow.Emit(new Part { x = x + RR(-1, 1) * r0, y = .1f, z = z + RR(-1, 1) * r0, vy = RR(.3f, .7f), life = RR(.8f, 1.6f), s0 = .09f, s1 = .03f, c = new Vector3(1.4f, .8f, .3f), a = .7f }); break;
                }
            }
            for (int i = arcs.Count - 1; i >= 0; i--) { var a = arcs[i]; a.t -= dt; if (a.t <= 0) { arcs.RemoveAt(i); continue; } for (int k = 0; k + 1 < a.p.Length; k++) beams.Add(a.p[k], a.p[k + 1], .08f, new Vector3(.55f, .8f, 1), a.t / a.l); }
            // Споры заражения вокруг игрока
            if (inf != null && U.Dist(inf.x, inf.y, px, pz) < inf.r + 16) for (int i = 0; i < 2; i++) if (R < dt * 26)
            {
                float q = R * 6.28f, r = Mathf.Sqrt(R) * 16, x = (float)px + Mathf.Cos(q) * r, z = (float)pz + Mathf.Sin(q) * r; if (U.Dist(x, z, inf.x, inf.y) > inf.r) continue; smoke.Emit(new Part { x = x, y = RR(.1f, 2.5f), z = z, vx = RR(-.4f, .4f), vy = RR(.05f, .4f), vz = RR(-.4f, .4f), life = RR(2, 4), s0 = RR(.05f, .1f), s1 = .06f, c = Tint(1.5f, 1.25f, .4f), a = 1.6f });
                if (R < .25f) smoke.Emit(new Part { x = x, y = .4f, z = z, vx = RR(-.3f, .3f), vy = .1f, vz = RR(-.3f, .3f), life = RR(3, 5), s0 = 1.6f, s1 = 3.4f, c = Tint(.85f, .72f, .3f), a = .2f });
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
            var c = V3.Hex(e.rule != null ? "#ff9a4a" : "#ffe0a0"); var g = new GameObject("Окно " + e.name); g.transform.SetParent(room, false); g.transform.position = V3.At(e.x, e.y); float r = (float)e.r; Vector2 U(float x, float y) => new Vector2(x, y);
            var q = new Tris(); q.Quad(new Vector3(-r, .05f, r), new Vector3(r, .05f, r), new Vector3(r, .05f, -r), new Vector3(-r, .05f, -r), Vector3.up, U(0, 0), U(1, 0), U(1, 1), U(0, 1)); var ring = Lib.New("FxRing"); ring.SetColor("_Color", c); Obj("Кольцо", q.Build(), ring, g.transform);
            var t = new Tris(); const int n = 40; for (int i = 0; i < n; i++) { float a = i * Mathf.PI * 2 / n, b = (i + 1) * Mathf.PI * 2 / n; Vector3 P(float k, float y) => new Vector3(Mathf.Cos(k) * r * .9f, y, Mathf.Sin(k) * r * .9f); t.Quad(P(a, 0), P(b, 0), P(b, 4.2f), P(a, 4.2f), Vector3.up, U((float)i / n, 0), U((i + 1f) / n, 0), U((i + 1f) / n, 1), U((float)i / n, 1)); }
            var shaft = Lib.New("FxShaft"); shaft.SetColor("_Color", c); Obj("Столб", t.Build(), shaft, g.transform); win.Add(new Window { e = e, ring = ring, shaft = shaft, g = g, c = Lin(c) });
        }

        /* ---------- Разовые эффекты ---------- */
        public void Shot(double x, double y, double z, double yaw, string cls, bool silent)
        {
            float c = Mathf.Cos((float)yaw), s = Mathf.Sin((float)yaw), big = cls == "shotgun" || cls == "sniper" ? 1.5f : cls == "pistol" ? .75f : 1, X = (float)x, Y = (float)y, Z = (float)z;
            if (!silent) { flash.Emit(new Part { x = X + c * .12f, y = Y, z = Z + s * .12f, life = .055f, s0 = .95f * big, s1 = 1.25f * big, c = new Vector3(6, 3.6f, 1.5f), a = 1.6f }); glow.Emit(new Part { x = X, y = Y, z = Z, life = .07f, s0 = 2.6f * big, c = new Vector3(2.2f, 1.2f, .5f), a = .8f }); }
            for (int i = 0; i < (silent ? 2 : 3); i++) smoke.Emit(new Part { x = X + c * .2f * i, y = Y, z = Z + s * .2f * i, vx = c * RR(.6f, 2.2f), vy = RR(.2f, .6f), vz = s * RR(.6f, 2.2f), life = RR(.35f, .8f), s0 = .16f, s1 = .75f * big, c = Tint(.75f, .74f, .7f), a = .3f, drag = 3 });
            float n = RR(2, 3.2f); if (shells.Count > 65) { UnityEngine.Object.Destroy(shells[0].t.gameObject); shells.RemoveAt(0); } var g = Obj("Гильза", shellMesh, lib.Item, room); shells.Add(new Shell { t = g.transform, p = new Vector3(X - c * .6f, Y + .02f, Z - s * .6f), v = new Vector3(-s * n + RR(-.4f, .4f), RR(1.6f, 2.6f), c * n + RR(-.4f, .4f)), r = R * 6, w = RR(-20, 20), left = 14, yaw = (float)yaw });
        }
        public void Impact(double x, double y, double z, double dx, double dz)
        {
            float X = (float)x, Y = (float)y, Z = (float)z, a = (float)dx, b = (float)dz; for (int i = 0; i < 5; i++) smoke.Emit(new Part { x = X, y = Y, z = Z, vx = -a * RR(.3f, 2) + RR(-.8f, .8f), vy = RR(.2f, 1.4f), vz = -b * RR(.3f, 2) + RR(-.8f, .8f), life = RR(.3f, .8f), s0 = .12f, s1 = .6f, c = Tint(.62f, .57f, .48f), a = .5f, drag = 3 });
            for (int i = 0; i < 4; i++) glow.Emit(new Part { x = X, y = Y, z = Z, vx = -a * RR(1, 5) + RR(-2, 2), vy = RR(.5f, 3), vz = -b * RR(1, 5) + RR(-2, 2), life = RR(.12f, .3f), s0 = .09f, s1 = .02f, c = new Vector3(4, 2.2f, .8f), g = 12 });
        }
        public void Hit(double x, double y, double z, double dx, double dz, bool blood, bool big)
        {
            if (!blood) { Impact(x, y, z, dx, dz); return; } float X = (float)x, Y = (float)y, Z = (float)z, a = (float)dx, b = (float)dz;
            for (int i = 0; i < (big ? 12 : 7); i++) blob.Emit(new Part { x = X, y = Y + RR(-.15f, .15f), z = Z, vx = a * RR(.5f, 4) + RR(-1, 1), vy = RR(.2f, 2.2f), vz = b * RR(.5f, 4) + RR(-1, 1), life = RR(.3f, .6f), s0 = RR(.07f, .16f), s1 = RR(.1f, .24f), c = Tint(.42f, .045f, .03f), a = 1.6f, g = 9 });
            if (R < (big ? 1 : .55f)) Stain(X + a * RR(.3f, 1.2f), Z + b * RR(.3f, 1.2f), RR(.35f, .8f) * (big ? 1.4f : 1));
        }
        public void Stain(double x, double z, float s)
        {
            int i = stainN++ % 140; stains.n = Mathf.Min(140, stainN); float a = R * 6, c = Mathf.Cos(a) * s / 2, d = Mathf.Sin(a) * s / 2; var o = new Vector3((float)x, .035f + i % 9 * .0012f, -(float)z); var col = V3.Hex("#4a0f0a").linear; var k = new Vector4(col.r * amb.x, col.g * amb.y, col.b * amb.z, .78f);
            Vector3 P(float u, float v) => o + new Vector3(u * c - v * d, 0, u * d + v * c); stains.v[i * 4] = new FxVtx { p = P(-1, -1), c = k, a = new Vector4(0, 0) }; stains.v[i * 4 + 1] = new FxVtx { p = P(1, -1), c = k, a = new Vector4(1, 0) }; stains.v[i * 4 + 2] = new FxVtx { p = P(1, 1), c = k, a = new Vector4(1, 1) }; stains.v[i * 4 + 3] = new FxVtx { p = P(-1, 1), c = k, a = new Vector4(0, 1) }; stains.Flush();
        }
        public void Dust(double x, double z, int n = 5, float s = .7f) { for (int i = 0; i < n; i++) smoke.Emit(new Part { x = (float)x + RR(-.3f, .3f), y = .12f, z = (float)z + RR(-.3f, .3f), vx = RR(-.9f, .9f), vy = RR(.1f, .5f), vz = RR(-.9f, .9f), life = RR(.4f, .9f), s0 = .25f, s1 = s * RR(.8f, 1.4f), c = Tint(.55f, .49f, .38f), a = .35f, drag = 2 }); }
        public void Glow(double x, double y, double z, float s, Vector3 c, float a) => glow.Dot(x, y, z, s, c, a);
        /// <summary>Дым и искры костра или печи.</summary>
        public void Fire(double x, double z, float dt) { if (R < dt * 9) smoke.Emit(new Part { x = (float)x + RR(-.15f, .15f), y = .7f, z = (float)z + RR(-.15f, .15f), vx = RR(.1f, .5f), vy = RR(.7f, 1.3f), vz = RR(-.2f, .2f), life = RR(1.6f, 3), s0 = .3f, s1 = 1.7f, c = Tint(.34f, .33f, .32f), a = .22f, drag = .2f }); if (R < dt * 7) glow.Emit(new Part { x = (float)x + RR(-.2f, .2f), y = .4f, z = (float)z + RR(-.2f, .2f), vx = RR(-.3f, .5f), vy = RR(.9f, 2.1f), vz = RR(-.3f, .3f), life = RR(.5f, 1.3f), s0 = .07f, s1 = .02f, c = new Vector3(4, 1.6f, .4f), a = 1 }); if (R < dt * 26) flash.Emit(new Part { x = (float)x + RR(-.16f, .16f), y = RR(.2f, .4f), z = (float)z + RR(-.16f, .16f), vy = RR(.5f, 1.1f), life = RR(.22f, .45f), s0 = .5f, s1 = .16f, c = new Vector3(2.4f, .85f, .16f), a = .55f }); }

        public void Begin() { glow.Begin(); smoke.Begin(); blob.Begin(); flash.Begin(); beams.Begin(); }
        public void Laser(Vector3 a, Vector3 b, Vector3 c, float k = 1) { beams.Add(a, b, -.026f, c, .5f * k, .5f); beams.Add(b - new Vector3(.035f, 0, 0), b + new Vector3(.035f, 0, 0), -.055f, c, .85f * k); glow.Dot(b.x, b.y, -b.z, .24f, c * 1.2f, .55f * k); }
        /// <summary>Столб света над предметом наряда.</summary>
        public void Beacon(double x, double y) => beams.Add(V3.At(x, y, .4), V3.At(x, y, 2.6), .12f, new Vector3(.9f, .25f, .1f), .4f, 0);
        public void Tracer(Vector3 a, Vector3 b) => beams.Add(a, b, .06f, new Vector3(1, .72f, .35f), 1);

        public void Update(float dt, Room rm, double px, double pz, bool outdoors)
        {
            time += dt; float X = (float)px, Z = (float)pz; var rr = rm as RaidRoom; Anomalies(dt, px, pz);
            foreach (var w in win)
            {
                double D = U.Dist(w.e.x, w.e.y, px, pz); w.g.SetActive(D < 60); w.open += ((rr.ExitOpen(w.e) ? 1 : 0) - w.open) * Mathf.Min(1, dt * 1.5f); w.ring.SetFloat("_Open", w.open); w.shaft.SetFloat("_Open", w.open);
                if (D < 40 && w.open > .5f && R < dt * 12) { float q = R * 6.28f, r = Mathf.Sqrt(R) * (float)w.e.r * .85f; glow.Emit(new Part { x = (float)w.e.x + Mathf.Cos(q) * r, y = .1f, z = (float)w.e.y + Mathf.Sin(q) * r, vy = RR(.5f, 1.3f), life = RR(1, 2.2f), s0 = .1f, s1 = .04f, c = w.c * 2, a = .9f }); }
            }
            if (!bar && weather != "night" && R < dt * 2.2f) { float q = R * 6.28f, r = RR(3, 18); blob.Emit(new Part { x = X + Mathf.Cos(q) * r, y = RR(4, 7), z = Z + Mathf.Sin(q) * r, vx = RR(-.7f, .7f), vy = -.9f, vz = RR(-.7f, .7f), life = 5, s0 = .09f, c = Tint(.85f, .52f, .12f), a = 2 }); }
            if (rain) for (int i = 0; i < 3; i++) if (R < dt * 60) { float q = R * 6.28f, r = outdoors ? Mathf.Sqrt(R) * 16 : 7 + R * 9; smoke.Emit(new Part { x = X + Mathf.Cos(q) * r, y = .05f, z = Z + Mathf.Sin(q) * r, vy = .5f, life = .22f, s0 = .06f, s1 = .22f, c = Tint(1.2f, 1.3f, 1.35f), a = .8f }); }
            foreach (var m in mist) { m.x += m.v * dt; const float W = 64; float x = Mathf.Repeat(m.x - X + 32, W) - 32, z = Mathf.Repeat(m.z - Z + 32, W) - 32, k = 1 - Mathf.Min(1, Mathf.Sqrt(x * x + z * z) / 32); smoke.Dot(X + x, m.y, Z + z, m.s, Tint(.85f, .9f, .9f), m.a * Mathf.Min(1, k * 2.4f) * (outdoors ? 1 : .25f), m.r + time * .02f * m.v); }
            for (int i = 0; i < shells.Count; i++)
            {
                var s = shells[i]; s.left -= dt; if (s.left <= 0) { UnityEngine.Object.Destroy(s.t.gameObject); shells.RemoveAt(i--); continue; } if (s.p.y <= .02f && s.v.y <= 0) continue;
                s.v.y -= 9.8f * dt; s.p += s.v * dt; s.r += s.w * dt; if (s.p.y < .02f) { s.p.y = .02f; s.v.y = s.v.y < -1.2f ? -s.v.y * .35f : 0; s.v.x *= .5f; s.v.z *= .5f; s.w *= .5f; if (s.v.y == 0) s.v = Vector3.zero; } s.t.SetPositionAndRotation(V3.At(s.p.x, s.p.z, s.p.y), Quaternion.Euler(s.p.y > .03f ? s.r * 57.3f : 90, s.yaw * 57.3f, 90));
            }
            smoke.Update(dt); blob.Update(dt); glow.Update(dt); flash.Update(dt); beams.Flush();
        }
    }
}
