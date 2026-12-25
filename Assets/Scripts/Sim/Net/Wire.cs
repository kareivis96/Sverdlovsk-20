// Запись и чтение сетевых сообщений. Всё, что пришло из сети, читается с проверкой границ: испорченное сообщение даёт WireException и больше ничего.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace S20.Sim.Net
{
    public sealed class WireException : Exception { public WireException(string m) : base(m) { } }

    /// <summary>Растущий буфер. Числа пишутся младшим байтом вперёд.</summary>
    public sealed class Wr
    {
        byte[] b; int n; public int Length => n;
        public Wr(int size = 256) { b = new byte[size]; }
        void Room(int k) { if (n + k > b.Length) Array.Resize(ref b, Math.Max(b.Length * 2, n + k)); }
        public Wr U8(int v) { Room(1); b[n++] = (byte)v; return this; }
        public Wr Bit(bool v) => U8(v ? 1 : 0);
        public Wr U16(int v) { Room(2); b[n++] = (byte)v; b[n++] = (byte)(v >> 8); return this; }
        public Wr U32(uint v) { Room(4); for (int i = 0; i < 4; i++) b[n++] = (byte)(v >> i * 8); return this; }
        public Wr I32(int v) => U32(unchecked((uint)v));
        public Wr U64(ulong v) { Room(8); for (int i = 0; i < 8; i++) b[n++] = (byte)(v >> i * 8); return this; }
        public Wr F32(double v) => I32(BitConverter.SingleToInt32Bits((float)v));
        public Wr F64(double v) => U64(unchecked((ulong)BitConverter.DoubleToInt64Bits(v)));
        /// <summary>Строка с длиной. null и пустая строка различаются.</summary>
        public Wr Str(string s)
        {
            if (s == null) return U16(0xffff); int k = Encoding.UTF8.GetByteCount(s); if (k < 0xfffe) U16(k); else { U16(0xfffe); I32(k); }
            Room(k); Encoding.UTF8.GetBytes(s, 0, s.Length, b, n); n += k; return this;
        }
        public Wr Raw(byte[] d, int at, int k) { Room(k); Buffer.BlockCopy(d, at, b, n, k); n += k; return this; }
        public void Set(int at, byte v) => b[at] = v;
        public byte[] Done() { var o = new byte[n]; Buffer.BlockCopy(b, 0, o, 0, n); return o; }
    }

    public sealed class Rd
    {
        readonly byte[] b; int p; readonly int end; public int Left => end - p;
        public Rd(byte[] b, int at = 0, int len = -1) { this.b = b; p = at; end = len < 0 ? b.Length : at + len; if (end > b.Length || at < 0) throw new WireException("длина больше сообщения"); }
        void Need(int k) { if (k < 0 || end - p < k) throw new WireException("сообщение оборвано"); }
        public int U8() { Need(1); return b[p++]; }
        public bool Bit() => U8() != 0;
        public int U16() { Need(2); int v = b[p] | b[p + 1] << 8; p += 2; return v; }
        public uint U32() { Need(4); uint v = 0; for (int i = 0; i < 4; i++) v |= (uint)b[p++] << i * 8; return v; }
        public int I32() => unchecked((int)U32());
        public ulong U64() { Need(8); ulong v = 0; for (int i = 0; i < 8; i++) v |= (ulong)b[p++] << i * 8; return v; }
        /// <summary>Число. Бесконечность и «не число» в сети не бывают: NaN из чужого сообщения не должен попасть в правила.</summary>
        public double F32() { float v = BitConverter.Int32BitsToSingle(I32()); if (float.IsNaN(v) || float.IsInfinity(v)) throw new WireException("не число"); return v; }
        public double F64() { double v = BitConverter.Int64BitsToDouble(unchecked((long)U64())); if (double.IsNaN(v) || double.IsInfinity(v)) throw new WireException("не число"); return v; }
        public string Str(int max = 1 << 22)
        {
            int k = U16(); if (k == 0xffff) return null; if (k == 0xfffe) k = I32(); if (k < 0 || k > max) throw new WireException("строка слишком длинная"); Need(k);
            var s = Encoding.UTF8.GetString(b, p, k); p += k; return s;
        }
        public byte[] Rest() { var o = new byte[Left]; Buffer.BlockCopy(b, p, o, 0, o.Length); p = end; return o; }
    }

    /// <summary>Кадр потока TCP: длина, вид, содержимое. Большие кадры сжимаются.</summary>
    public static class Frame
    {
        const int PACK = 700; public const int HEAD = 5, MAX_IN = 1 << 16, MAX_OUT = 1 << 23; const byte Z = 0x80;
        public static byte[] Make(int kind, byte[] body, bool pack = true)
        {
            if (pack && body.Length > PACK) { var z = Pack(body); if (z.Length < body.Length) { body = z; kind |= Z; } }
            var o = new byte[HEAD + body.Length]; int k = body.Length; o[0] = (byte)k; o[1] = (byte)(k >> 8); o[2] = (byte)(k >> 16); o[3] = (byte)(k >> 24); o[4] = (byte)kind; Buffer.BlockCopy(body, 0, o, HEAD, k); return o;
        }
        public static int Size(byte[] head) => head[0] | head[1] << 8 | head[2] << 16 | head[3] << 24;
        /// <summary>Разбирает вид и содержимое. max: сколько байт допустимо после распаковки.</summary>
        public static (int kind, byte[] body) Open(byte raw, byte[] body, int max) => (raw & Z) != 0 ? (raw & 0x7f, Unpack(body, max)) : (raw, body);
        static byte[] Pack(byte[] d) { using var m = new MemoryStream(); using (var z = new DeflateStream(m, CompressionLevel.Fastest, true)) z.Write(d, 0, d.Length); return m.ToArray(); }
        static byte[] Unpack(byte[] d, int max)
        {
            try
            {
                using var z = new DeflateStream(new MemoryStream(d), CompressionMode.Decompress); using var m = new MemoryStream(); var buf = new byte[8192]; int k;
                while ((k = z.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, k); if (m.Length > max) throw new WireException("распакованное сообщение слишком большое"); }
                return m.ToArray();
            }
            catch (InvalidDataException) { throw new WireException("сжатие повреждено"); }
        }
    }
}
