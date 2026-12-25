// Математика и ГСЧ. Папка Sim не знает о Unity: те же правила сможет считать отдельный сервер.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    /// <summary>Точка на плоскости мира. x на восток, y на юг, метры.</summary>
    public class Pt
    {
        public double x, y;
        public Pt() { }
        public Pt(double x, double y) { this.x = x; this.y = y; }
    }

    public static class U
    {
        public const double TAU = Math.PI * 2;
        public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
        public static double Dist(double ax, double ay, double bx, double by) => Hypot(ax - bx, ay - by);
        public static double Dist(Pt a, Pt b) => Hypot(a.x - b.x, a.y - b.y);
        public static double Smooth(double a, double b, double v) { double t = Clamp((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
        /// <summary>Округление половины вверх, как в исходных таблицах.</summary>
        public static int Round(double v) => (int)Math.Floor(v + 0.5);

        /// <summary>Разница углов в диапазоне (-PI, PI].</summary>
        public static double AngDiff(double a, double b)
        {
            double d = (b - a) % TAU;
            if (d > Math.PI) d -= TAU;
            if (d <= -Math.PI) d += TAU;
            return d;
        }
        /// <summary>Поворот a к b не быстрее чем на max.</summary>
        public static double TurnTo(double a, double b, double max)
        {
            double d = AngDiff(a, b);
            return Math.Abs(d) <= max ? b : a + Math.Sign(d) * max;
        }

        static int uidCounter = 1;
        static readonly Random uidRnd = new Random();
        [ThreadStatic] static string stamp; [ThreadStatic] static int stamped;
        /// <summary>Номера предметов на время одной команды. Клиент и общий сервер выполняют её порознь, а новые предметы должны получить у обоих одинаковые номера. null возвращает обычную нумерацию.</summary>
        internal static void Stamp(string s) { stamp = s; stamped = 0; }
        public static string Uid() { if (stamp != null) return stamp + (++stamped).ToString("x"); int r; lock (uidRnd) r = uidRnd.Next(1000000000); return System.Threading.Interlocked.Increment(ref uidCounter).ToString("x") + r.ToString("x"); }
        /// <summary>На сколько часы сервера впереди часов этой машины, миллисекунды.</summary>
        public static double skew;
        public static double Now() => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds + skew;
    }

    /// <summary>Детерминированный генератор: один seed даёт одну и ту же карту на клиенте и сервере.</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(uint seed) { s = seed == 0 ? 1 : seed; }
        /// <summary>Внутреннее состояние, чтобы продолжить последовательность после загрузки.</summary>
        public uint State { get => s; set => s = value; }
        public double F()
        {
            unchecked
            {
                uint t = s = s + 0x6d2b79f5u;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Range(double a, double b) => a + (b - a) * F();
        public int Int(int a, int b) => (int)Math.Floor(Range(a, b + 1));
        public bool Chance(double p) => F() < p;
        public T Pick<T>(IReadOnlyList<T> arr) { double v = F(); return arr.Count == 0 ? default : arr[(int)Math.Floor(v * arr.Count)]; }
        public T PickOf<T>(params T[] arr) => arr[(int)Math.Floor(F() * arr.Length)];
        public int Sign() => F() < 0.5 ? -1 : 1;
        public List<T> Shuffle<T>(IEnumerable<T> src)
        {
            var a = new List<T>(src);
            for (int i = a.Count - 1; i > 0; i--) { int j = (int)Math.Floor(F() * (i + 1)); (a[i], a[j]) = (a[j], a[i]); }
            return a;
        }
        /// <summary>Выбор ключа по весам. Порядок записей важен: от него зависит повторяемость карты.</summary>
        public string Weighted(IReadOnlyList<(string k, double w)> table)
        {
            double sum = 0;
            foreach (var e in table) sum += e.w;
            double v = F() * sum;
            foreach (var e in table) { v -= e.w; if (v <= 0) return e.k; }
            return table[0].k;
        }
    }

    /// <summary>Сглаженный шум по значениям, 0..1.</summary>
    public sealed class Noise
    {
        readonly uint seed;
        public Noise(int seed) { this.seed = unchecked((uint)seed); }
        double H(int x, int y)
        {
            unchecked
            {
                uint n = (uint)x * 374761393u + (uint)y * 668265263u + seed * 1442695041u;
                n = (n ^ (n >> 13)) * 1274126177u;
                return (n ^ (n >> 16)) / 4294967296.0;
            }
        }
        double One(double x, double y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); double fx = x - xi, fy = y - yi;
            double u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
            return U.Lerp(U.Lerp(H(xi, yi), H(xi + 1, yi), u), U.Lerp(H(xi, yi + 1), H(xi + 1, yi + 1), u), v);
        }
        public double At(double x, double y, int oct = 3)
        {
            double a = 0.5, s = 0, n = 0;
            for (int i = 0; i < oct; i++) { s += a * One(x, y); n += a; x = x * 2.03 + 17.1; y = y * 2.03 + 9.7; a *= 0.5; }
            return s / n;
        }
    }
}
