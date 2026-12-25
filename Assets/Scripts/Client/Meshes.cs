// Сетки: чтение выгруженных моделей и построители для геометрии, которую считает сама игра.
// Построители принимают координаты браузерной версии (x, высота, y карты) и сами отражают ось Z под Unity.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using S20.Sim;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace S20.Client
{
    public static class V3
    {
        /// <summary>Рельеф показанной комнаты.</summary>
        public static Land land = Land.Flat;
        public static float Ground(double x, double y) => (float)land.At(x, y);
        /// <summary>Точка на высоте h над землёй в координатах Unity.</summary>
        public static Vector3 On(double x, double y, double h = 0) => new Vector3((float)x, (float)(land.At(x, y) + h), -(float)y);
        /// <summary>Нормаль склона.</summary>
        public static Vector3 Normal(double x, double y) { var (gx, gy) = land.Slope(x, y); return new Vector3(-(float)gx, 1, (float)gy).normalized; }
        /// <summary>Поворот предмета, который лежит на склоне. lay: насколько он следует за склоном.</summary>
        public static Quaternion Lay(double x, double y, double yaw, float lay = 1) => Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, Normal(x, y), lay)) * Yaw(yaw);
        /// <summary>Направление взгляда: угол на карте и наклон вверх.</summary>
        public static Vector3 Dir(double yaw, double pitch) => new Vector3((float)(Math.Cos(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), -(float)(Math.Sin(yaw) * Math.Cos(pitch)));
        /// <summary>Точка карты на высоте h в координатах Unity.</summary>
        public static Vector3 At(double x, double y, double h = 0) => new Vector3((float)x, (float)h, -(float)y);
        public static Quaternion Yaw(double a) => Quaternion.Euler(0, (float)(a * 180 / Math.PI), 0);
        public static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.magenta;
        public static Color Hex(int h) => new Color32((byte)(h >> 16), (byte)(h >> 8), (byte)h, 255);
    }

    /// <summary>Файл с моделями, выгруженный из браузерной версии. Сетки создаются по первому запросу.</summary>
    public sealed class MeshPack
    {
        struct Rec { public int vo, vc, io, ic, ib; }
        readonly byte[] data; readonly int body; readonly Dictionary<string, Rec> recs = new Dictionary<string, Rec>(); readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();
        public readonly J meta; public readonly HashSet<string> missing = new HashSet<string>();
        public static readonly VertexAttributeDescriptor[] LAYOUT =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.UNorm8, 4),
        };
        public MeshPack(string res)
        {
            data = Resources.Load<TextAsset>(res).bytes; if (BitConverter.ToUInt32(data, 0) != 0x4d303253) throw new Exception("Не файл моделей: " + res);
            int n = (int)BitConverter.ToUInt32(data, 4); body = 8 + n; var h = J.Parse(Encoding.UTF8.GetString(data, 8, n)); meta = h["meta"];
            foreach (var (k, v) in h["meshes"].obj) { var a = v.arr; recs[k] = new Rec { vo = (int)a[0].num, vc = (int)a[1].num, io = (int)a[2].num, ic = (int)a[3].num, ib = (int)a[4].num }; }
        }
        public int Count => recs.Count;
        public bool Has(string k) => recs.ContainsKey(k);
        /// <summary>Цвет и материал первой вершины модели.</summary>
        public (Color32 c, Color32 m) Tint(string k) { if (!recs.TryGetValue(k, out var r)) return (new Color32(200, 160, 130, 255), VMesh.Mat(.8f)); int o = body + r.vo; Color32 C(int i) => new Color32(data[i], data[i + 1], data[i + 2], data[i + 3]); return (C(o + 16), C(o + 20)); }
        public Mesh Get(string k)
        {
            if (cache.TryGetValue(k, out var m)) return m; if (!recs.TryGetValue(k, out var r)) { if (missing.Add(k)) Debug.LogWarning("Нет модели " + k); return cache[k] = null; }
            m = new Mesh { name = k }; const MeshUpdateFlags F = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds; m.SetVertexBufferParams(r.vc, LAYOUT); m.SetVertexBufferData(data, body + r.vo, 0, r.vc * 24, 0, F);
            m.SetIndexBufferParams(r.ic, r.ib == 2 ? IndexFormat.UInt16 : IndexFormat.UInt32); m.SetIndexBufferData(data, body + r.io, 0, r.ic * r.ib, F); m.SetSubMesh(0, new SubMeshDescriptor(0, r.ic), F);
            if (k.StartsWith("gun|")) Lens(k.Substring(4), m, r); var b = new Bounds(P(r, 0), Vector3.zero); for (int i = 1; i < r.vc; i++) b.Encapsulate(P(r, i)); b.Expand(0.1f); m.bounds = b; m.UploadMeshData(true); return cache[k] = m;
        }
        /// <summary>Линза ЛЦУ в файле моделей светится цветом уровня. Здесь она становится тёмным стеклом: огонька на чужом оружии быть не должно.</summary>
        void Lens(string gun, Mesh m, Rec r)
        {
            if (!(meta["guns"][gun]?["laser"] is J l) || l.arr == null) return; var at = new Vector3((float)l.arr[0].num, (float)l.arr[1].num, -(l.arr.Count > 2 ? (float)l.arr[2].num : 0)); var v = new byte[r.vc * 24]; Array.Copy(data, body + r.vo, v, 0, v.Length);
            for (int i = 0; i < r.vc; i++) if (v[i * 24 + 22] > 0 && (P(r, i) - at).sqrMagnitude < 1.2f) { v[i * 24 + 16] = 58; v[i * 24 + 17] = 16; v[i * 24 + 18] = 13; v[i * 24 + 22] = 0; } m.SetVertexBufferData(v, 0, 0, v.Length, 0, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
        }
        /// <summary>Складывает несколько моделей в одну сетку. Сдвиг в координатах модели.</summary>
        public Mesh Join(string name, List<(string k, Vector2 at)> parts)
        {
            if (parts.Count == 1 && parts[0].at == default) return Get(parts[0].k); if (cache.TryGetValue(name, out var m)) return m; int vc = 0, ic = 0; foreach (var (k, _) in parts) { vc += recs[k].vc; ic += recs[k].ic; }
            var v = new byte[vc * 24]; var ix = new int[ic]; int v0 = 0, i0 = 0; Bounds b = default; const MeshUpdateFlags F = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            foreach (var (k, at) in parts)
            {
                var r = recs[k]; Array.Copy(data, body + r.vo, v, v0 * 24, r.vc * 24); for (int i = 0; i < r.vc; i++) { var p = P(r, i) + (Vector3)at; int o = (v0 + i) * 24; if (at != default) { BitConverter.TryWriteBytes(new Span<byte>(v, o, 4), p.x); BitConverter.TryWriteBytes(new Span<byte>(v, o + 4, 4), p.y); } if (v0 + i == 0) b = new Bounds(p, Vector3.zero); else b.Encapsulate(p); }
                for (int i = 0; i < r.ic; i++) ix[i0 + i] = v0 + (r.ib == 2 ? BitConverter.ToUInt16(data, body + r.io + i * 2) : (int)BitConverter.ToUInt32(data, body + r.io + i * 4)); v0 += r.vc; i0 += r.ic;
            }
            m = new Mesh { name = name }; m.SetVertexBufferParams(vc, LAYOUT); m.SetVertexBufferData(v, 0, 0, v.Length, 0, F); m.SetIndexBufferParams(ic, IndexFormat.UInt32); m.SetIndexBufferData(ix, 0, 0, ic, F); m.SetSubMesh(0, new SubMeshDescriptor(0, ic), F); b.Expand(.1f); m.bounds = b; m.UploadMeshData(true); return cache[name] = m;
        }
        /// <summary>Границы моделей после поворота m.</summary>
        public Bounds Span(List<(string k, Vector2 at)> parts, Matrix4x4 m) { Bounds b = default; bool any = false; foreach (var (k, at) in parts) { var r = recs[k]; for (int i = 0; i < r.vc; i++) { var p = m.MultiplyPoint3x4(P(r, i) + (Vector3)at); if (any) b.Encapsulate(p); else { b = new Bounds(p, Vector3.zero); any = true; } } } return b; }
        Vector3 P(Rec r, int i) { int o = body + r.vo + i * 24; return new Vector3(BitConverter.ToSingle(data, o), BitConverter.ToSingle(data, o + 4), BitConverter.ToSingle(data, o + 8)); }
    }

    /// <summary>Треугольники с текстурными координатами: стены, крыши, полы, таблички.</summary>
    public sealed class Tris
    {
        readonly List<Vector3> p = new List<Vector3>(), n = new List<Vector3>(); readonly List<Vector4> u = new List<Vector4>(); readonly List<int> ix = new List<int>();
        public bool Empty => p.Count == 0;
        int Add(Vector3 v, Vector3 q, Vector4 t) { p.Add(new Vector3(v.x, v.y, -v.z)); n.Add(new Vector3(q.x, q.y, -q.z)); u.Add(t); return p.Count - 1; }
        /// <summary>Четырёхугольник против часовой стрелки, если смотреть с лицевой стороны в исходных координатах.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn, Vector4 ua, Vector4 ub, Vector4 uc, Vector4 ud)
        {
            int i = Add(a, nn, ua); Add(b, nn, ub); Add(c, nn, uc); Add(d, nn, ud); ix.Add(i); ix.Add(i + 2); ix.Add(i + 1); ix.Add(i); ix.Add(i + 3); ix.Add(i + 2);
        }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 nn, Vector4 ua, Vector4 ub, Vector4 uc) { int i = Add(a, nn, ua); Add(b, nn, ub); Add(c, nn, uc); ix.Add(i); ix.Add(i + 2); ix.Add(i + 1); }
        public Mesh Build(string name = "tris")
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; m.SetVertices(p); m.SetNormals(n); m.SetUVs(0, u); m.SetTriangles(ix, 0); m.RecalculateBounds(); return m;
        }
    }

    /// <summary>Мелкая геометрия с цветом и свойствами в вершинах, того же вида, что выгруженные модели.</summary>
    public sealed class VMesh
    {
        [StructLayout(LayoutKind.Sequential)] struct Vtx { public Vector3 p; public sbyte nx, ny, nz, nw; public Color32 c, m; }
        readonly List<Vtx> v = new List<Vtx>(); readonly List<int> ix = new List<int>();
        public bool Empty => v.Count == 0;
        int Add(Vector3 p, Vector3 n, Color32 c, Color32 m) { v.Add(new Vtx { p = new Vector3(p.x, p.y, -p.z), nx = (sbyte)Mathf.RoundToInt(n.x * 127), ny = (sbyte)Mathf.RoundToInt(n.y * 127), nz = (sbyte)Mathf.RoundToInt(-n.z * 127), c = c, m = m }); return v.Count - 1; }
        /// <summary>Свойства материала: шероховатость, металл, свечение, качание.</summary>
        public static Color32 Mat(float rough, float metal = 0, float glow = 0, float sway = 0) => new Color32((byte)(rough * 255), (byte)(metal * 255), (byte)(glow / 2 * 255), (byte)(sway * 255));
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color32 col, Color32 m) { int i = Add(a, n, col, m); Add(b, n, col, m); Add(c, n, col, m); Add(d, n, col, m); ix.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 }); }
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color32 ca, Color32 cb, Color32 cc, Color32 m) { int i = Add(a, n, ca, m); Add(b, n, cb, m); Add(c, n, cc, m); ix.AddRange(new[] { i, i + 2, i + 1 }); }
        /// <summary>Брусок: c — центр.</summary>
        public void Box(Vector3 c, Vector3 size, Color32 col, Color32 m, Quaternion? rot = null)
        {
            var q = rot ?? Quaternion.identity; var h = size / 2; Vector3 P(float x, float y, float z) => c + q * new Vector3(x * h.x, y * h.y, z * h.z);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), q * Vector3.forward, col, m); Quad(P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), q * Vector3.back, col, m);
            Quad(P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), q * Vector3.right, col, m); Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), q * Vector3.left, col, m);
            Quad(P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), P(-1, 1, -1), q * Vector3.up, col, m); Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), q * Vector3.down, col, m);
        }
        /// <summary>Стержень между двумя точками.</summary>
        public void Bar(Vector3 a, Vector3 b, float r, Color32 col, Color32 m, int seg = 5, float r2 = -1)
        {
            if (r2 < 0) r2 = r; var d = (b - a).normalized; var s = Vector3.Cross(d, Mathf.Abs(d.y) > .9f ? Vector3.right : Vector3.up).normalized; var t = Vector3.Cross(d, s);
            for (int i = 0; i < seg; i++) { float p = i * Mathf.PI * 2 / seg, q = (i + 1) * Mathf.PI * 2 / seg, w = (p + q) / 2; Vector3 A(float k) => s * Mathf.Cos(k) + t * Mathf.Sin(k); Quad(a + A(p) * r, a + A(q) * r, b + A(q) * r2, b + A(p) * r2, A(w), col, m); }
        }
        /// <summary>Гладкое кольцо вокруг оси x: от радиуса r0 в точке x0 до r1 в точке x1, центр на высоте y.</summary>
        public void Ring(float x0, float r0, float x1, float r1, float y, Color32 col, Color32 m, int seg = 72)
        {
            var side = new Vector2(r0 - r1, x1 - x0).normalized; int first = v.Count; for (int i = 0; i <= seg; i++) { float a = i * Mathf.PI * 2 / seg, c = Mathf.Cos(a), s = Mathf.Sin(a); var n = new Vector3(side.x, s * side.y, c * side.y); Add(new Vector3(x0, y + s * r0, c * r0), n, col, m); Add(new Vector3(x1, y + s * r1, c * r1), n, col, m); }
            for (int i = 0; i < seg; i++) { int k = first + i * 2; ix.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
        }
        public Mesh Build(string name)
        {
            var m = new Mesh { name = name }; m.SetVertexBufferParams(v.Count, MeshPack.LAYOUT); m.SetVertexBufferData(v, 0, 0, v.Count); m.indexFormat = IndexFormat.UInt32; m.SetTriangles(ix, 0); m.RecalculateBounds(); return m;
        }
    }
}
