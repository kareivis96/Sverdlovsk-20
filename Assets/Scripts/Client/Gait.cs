// Кривые движения человека: углы суставов по фазе шага и ход переката. Фаза 0 — касание земли стопой.
// Углы заданы в градусах: бедро (+ вперёд), колено (+ согнуто), стопа (наклон к земле, + носок вверх).
using UnityEngine;

namespace S20.Client
{
    public static class Gait
    {
        const int N = 64; const float RAD = Mathf.PI / 180;
        /// <summary>Гладкая кривая через ключи t, v, t, v… loop — замкнутая по t = 0..1.</summary>
        static float[] Curve(bool loop, float k, params float[] q)
        {
            int n = q.Length / 2; var o = new float[N + 1]; int M(int i) => ((i % n) + n) % n;
            (float t, float v) K(int i) => loop ? (q[M(i) * 2] + Mathf.Floor((float)i / n), q[M(i) * 2 + 1]) : (q[Mathf.Clamp(i, 0, n - 1) * 2], q[Mathf.Clamp(i, 0, n - 1) * 2 + 1]);
            float T(int i) { var a = K(i - 1); var b = K(i + 1); return !loop && (i <= 0 || i >= n - 1) ? 0 : (b.v - a.v) / (b.t - a.t); }
            for (int s = 0; s <= N; s++)
            {
                float t = (float)s / N; int i = loop ? -1 : 0; while (i < (loop ? n : n - 2) && K(i + 1).t <= t) i++;
                var a = K(i); var b = K(i + 1); float d = b.t - a.t, u = d != 0 ? (t - a.t) / d : 0, u2 = u * u, u3 = u2 * u; o[s] = ((2 * u3 - 3 * u2 + 1) * a.v + (u3 - 2 * u2 + u) * d * T(i) + (3 * u2 - 2 * u3) * b.v + (u3 - u2) * d * T(i + 1)) * k;
            }
            return o;
        }
        static float At(float[] c, float t) { float x = (t - Mathf.Floor(t)) * N; int i = Mathf.Min(N - 1, (int)x); return c[i] + (c[i + 1] - c[i]) * (x - i); }

        static readonly float[][] WALK =
        {
            Curve(true, RAD, 0, 27, .15f, 17, .3f, 4, .45f, -10, .55f, -18, .63f, -13, .75f, 9, .87f, 26),
            Curve(true, RAD, 0, 5, .13f, 16, .3f, 7, .45f, 9, .55f, 30, .66f, 58, .76f, 50, .88f, 14),
            Curve(true, RAD, 0, 16, .1f, 0, .35f, 0, .47f, -12, .57f, -48, .68f, -50, .8f, -8, .92f, 14),
        };
        static readonly float[][] JOG =
        {
            Curve(true, RAD, 0, 30, .12f, 16, .25f, -6, .35f, -20, .45f, -12, .58f, 14, .7f, 36, .82f, 42, .92f, 36),
            Curve(true, RAD, 0, 14, .12f, 34, .25f, 24, .35f, 18, .46f, 52, .58f, 82, .68f, 74, .8f, 38, .9f, 14),
            Curve(true, RAD, 0, 6, .08f, 0, .2f, -4, .3f, -28, .37f, -55, .5f, -80, .65f, -55, .8f, -10, .92f, 8),
        };
        static readonly float[][] SPRINT =
        {
            Curve(true, RAD, 0, 36, .1f, 16, .2f, -8, .28f, -25, .36f, -23, .47f, 8, .58f, 44, .68f, 66, .78f, 68, .9f, 50),
            Curve(true, RAD, 0, 18, .1f, 34, .2f, 24, .28f, 16, .38f, 62, .5f, 108, .6f, 114, .7f, 92, .8f, 50, .9f, 18),
            Curve(true, RAD, 0, 3, .1f, -6, .2f, -30, .28f, -60, .45f, -100, .6f, -78, .75f, -25, .9f, 14),
        };
        /// <summary>Углы одной ноги. w — от шага к бегу трусцой, r — от трусцы к спринту, go — размах от нуля до полного.</summary>
        public static (float hip, float knee, float foot) Leg(float t, float w, float r, float go) { float M(int n) => Mathf.Lerp(Mathf.Lerp(At(WALK[n], t), At(JOG[n], t), w), At(SPRINT[n], t), r) * go; return (M(0), M(1), M(2)); }
        /// <summary>Сколько радиан фазы приходится на метр пути: шаг короткий, в спринте длинный.</summary>
        public static float Cadence(float w, float r) => Mathf.Lerp(Mathf.Lerp(4.6f, 2.5f, w), 1.9f, r);
        /// <summary>Отрыв от земли между толчком одной ногой и касанием другой.</summary>
        public static float Flight(float t, float w, float r) { float x = (t * 2 - Mathf.Floor(t * 2)) / 2, from = Mathf.Lerp(.36f, .28f, r); return x > from ? Mathf.Sin((x - from) / (.5f - from) * Mathf.PI) * Mathf.Lerp(.022f, .06f, r) * w : 0; }

        // Перекат вперёд: присед и нырок, группировка через лопатки, выход на ноги
        static readonly float[] TURN = Curve(false, Mathf.PI * 2, 0, 0, .12f, .05f, .26f, .22f, .5f, .57f, .7f, .87f, .85f, .97f, 1, 1), TUCK = Curve(false, 1, 0, 0, .12f, .6f, .24f, 1, .66f, 1, .82f, .66f, 1, 0);
        public static float RollTurn(float r) => At(TURN, Mathf.Min(.9999f, r));
        public static float RollTuck(float r) => Mathf.Clamp01(At(TUCK, Mathf.Min(.9999f, r)));
    }
}
