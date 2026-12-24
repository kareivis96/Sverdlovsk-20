// Звук целиком синтезируется при запуске: файлов нет. Каждый звук собирается из отфильтрованного шума и тонов с огибающей.
using System;
using System.Collections.Generic;
using S20.Sim;
using UnityEngine;
using Rnd = System.Random;

namespace S20.Client
{
    /// <summary>Заготовка одного звука.</summary>
    sealed class Synth
    {
        public const int SR = 44100; readonly float[] b; static readonly Rnd rnd = new Rnd(20); public Synth(double sec) { b = new float[(int)(sec * SR)]; } public static double R => rnd.NextDouble();
        static float Env(double t, double a, double d) => t < 0 || t > a + d ? 0 : (float)(t < a ? t / a : Math.Pow(.0001, (t - a) / d));
        /// <summary>Шум через фильтр low, high или band.</summary>
        public Synth Hiss(string type, double f, double q, double peak, double a, double d, double t0 = 0, double f2 = 0)
        {
            int i0 = (int)(t0 * SR), n = (int)((a + d) * SR); double x1 = 0, x2 = 0, y1 = 0, y2 = 0, b0 = 0, b1 = 0, b2 = 0, a1 = 0, a2 = 0; for (int i = 0; i < n && i0 + i < b.Length; i++)
            {
                if (i % 32 == 0) { double fr = f2 > 0 ? f * Math.Pow(f2 / f, (double)i / n) : f, w = 2 * Math.PI * Math.Min(fr, 18000) / SR, c = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al; if (type == "low") { b1 = (1 - c) / a0; b0 = b2 = b1 / 2; } else if (type == "high") { b1 = -(1 + c) / a0; b0 = b2 = -b1 / 2; } else { b0 = al / a0; b1 = 0; b2 = -b0; } a1 = -2 * c / a0; a2 = (1 - al) / a0; }
                double x = R * 2 - 1, y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = x; y2 = y1; y1 = y; b[i0 + i] += (float)(y * peak) * Env((double)i / SR, a, d);
            } return this;
        }
        public Synth Tone(string type, double f, double f2, double peak, double a, double d, double t0 = 0, double wob = 0)
        {
            int i0 = (int)(t0 * SR), n = (int)((a + d) * SR); double ph = 0; if (f2 <= 0) f2 = f; for (int i = 0; i < n && i0 + i < b.Length; i++) { double t = (double)i / SR; ph += f * Math.Pow(f2 / f, (double)i / n) * (1 + wob * (Math.Sin(t * 170) > 0 ? 1 : -1)) / SR; double p = ph - Math.Floor(ph), v = type == "sine" ? Math.Sin(p * 2 * Math.PI) : type == "triangle" ? 1 - 4 * Math.Abs(p - .5) : type == "square" ? p < .5 ? .7 : -.7 : p * 2 - 1; b[i0 + i] += (float)(v * peak) * Env(t, a, d); } return this;
        }
        public Synth Click(double t = 0, double f = 2400, double v = .2) => Hiss("band", f, 6, v * 2.4, .001, .025, t).Tone("square", f * .32, f * .2, v * .16, .001, .02, t);
        /// <summary>Пропускает собранное через полосовой фильтр: так звучит маленький динамик.</summary>
        public Synth Band(double f, double q) { double w = 2 * Math.PI * f / SR, c = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al, x1 = 0, x2 = 0, y1 = 0, y2 = 0; for (int i = 0; i < b.Length; i++) { double x = b[i], y = (al * x - al * x2 + 2 * c * y1 - (1 - al) * y2) / a0; x2 = x1; x1 = x; y2 = y1; y1 = y; b[i] = (float)y; } return this; }
        /// <summary>Вальс из барного приёмника: 33 доли по 0,43 секунды.</summary>
        public static AudioClip Waltz()
        {
            const double T = .43; int[] M = { 69, 72, 76, 74, 72, 71, 69, 0, 0, 65, 69, 72, 71, 69, 67, 64, 0, 0, 67, 71, 74, 76, 74, 71, 72, 0, 69, 68, 71, 76, 69, 0, 0 }; int[][] B = { new[] { 45, 57, 60 }, new[] { 45, 57, 60 }, new[] { 41, 57, 60 }, new[] { 41, 53, 57 }, new[] { 40, 55, 59 }, new[] { 43, 55, 59 }, new[] { 45, 57, 60 }, new[] { 43, 55, 60 }, new[] { 40, 56, 59 }, new[] { 40, 56, 59 }, new[] { 45, 57, 60 } };
            double N(int m) => 440 * Math.Pow(2, (m - 69) / 12.0); var s = new Synth(33 * T); for (int i = 0; i < 33; i++) { var c = B[i / 3]; int k = i % 3; double t = i * T; s.Tone("triangle", N(c[k]), 0, k > 0 ? .16 : .34, .01, .4, t); if (k > 0) s.Tone("triangle", N(c[3 - k]), 0, .12, .01, .35, t); if (M[i] > 0) s.Tone("sawtooth", N(M[i]) * 1.003, 0, .1, .05, .75, t).Tone("sawtooth", N(M[i]) * .997, 0, .1, .05, .75, t); if (R < .4) s.Hiss("high", 2000, .5, .25, .001, .02, t + R * .4); } return s.Band(1300, .9).Clip("вальс");
        }
        /// <summary>Отзвук улицы: затухающие повторы с глухим верхом.</summary>
        public Synth Echo(double k) { int[] d = { 2203, 3109, 4507, 6011, 8017 }; var o = new float[b.Length]; for (int j = 0; j < d.Length; j++) { float lp = 0, g = (float)(k * (1 - j * .13)); var q = new float[b.Length]; for (int i = d[j]; i < b.Length; i++) { lp += (b[i - d[j]] + q[i - d[j]] * .62f - lp) * .22f; q[i] = lp; o[i] += lp * g; } } for (int i = 0; i < b.Length; i++) b[i] += o[i]; return this; }
        public AudioClip Clip(string name) { for (int i = 0; i < b.Length; i++) b[i] = (float)Math.Tanh(b[i] * 1.15); int f = Math.Min(400, b.Length); for (int i = 0; i < f; i++) b[b.Length - 1 - i] *= i / (float)f; var c = AudioClip.Create(name, b.Length, 1, SR, false); c.SetData(b, 0); return c; }
        /// <summary>Петля без щелчка на стыке.</summary>
        public static AudioClip Loop(string name, string type, double f, double q, double gain, double swing) { const double T = 9; int n = (int)(T * SR), x = SR; var s = new float[n + x]; double x1 = 0, x2 = 0, y1 = 0, y2 = 0; double b0 = 0, b1 = 0, b2 = 0, a1 = 0, a2 = 0; for (int i = 0; i < s.Length; i++) { if (i % 64 == 0) { double w = 2 * Math.PI * f * (1 + swing * Math.Sin(i * 2 * Math.PI / n * 2)) / SR, c = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al; if (type == "low") { b1 = (1 - c) / a0; b0 = b2 = b1 / 2; } else if (type == "high") { b1 = -(1 + c) / a0; b0 = b2 = -b1 / 2; } else { b0 = al / a0; b1 = 0; b2 = -b0; } a1 = -2 * c / a0; a2 = (1 - al) / a0; } double v = R * 2 - 1, y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2; x2 = x1; x1 = v; y2 = y1; y1 = y; s[i] = (float)(y * gain); } var o = new float[n]; for (int i = 0; i < n; i++) o[i] = i < x ? s[i] * i / x + s[n + i] * (1 - (float)i / x) : s[i]; var cl = AudioClip.Create(name, n, 1, SR, false); cl.SetData(o, 0); return cl; }
    }

    public sealed class Sfx
    {
        readonly Dictionary<string, AudioClip[]> bank = new Dictionary<string, AudioClip[]>(); readonly AudioSource[] pool = new AudioSource[28]; int next; readonly List<AudioSource> loops = new List<AudioSource>(); readonly Dictionary<string, AudioClip> lc = new Dictionary<string, AudioClip>(); readonly GameObject host; readonly Dictionary<string, float> last = new Dictionary<string, float>(), feet = new Dictionary<string, float>(); double lx, ly, lyaw; public Settings set; float vol => set.vol * set.fx; float back => set.vol * set.amb; public int played;
        void Def(string k, int n, Func<double, Synth> f) { var a = new AudioClip[n]; for (int i = 0; i < n; i++) a[i] = f(.93 + Synth.R * .14).Clip(k); bank[k] = a; }
        public Sfx(Transform parent)
        {
            host = new GameObject("Звук"); host.transform.SetParent(parent, false); for (int i = 0; i < pool.Length; i++) { var s = pool[i] = host.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; s.dopplerLevel = 0; } ui = host.AddComponent<AudioSource>(); ui.playOnAwake = false; ui.spatialBlend = 0;
            foreach (var (k, f, d, t, v) in new[] { ("pistol", 1500, .13, 175, .55), ("smg", 1700, .1, 160, .5), ("assault", 1250, .16, 130, .72), ("sniper", 900, .34, 95, 1.0), ("shotgun", 700, .3, 80, 1.0) }) Def("shot." + k, 4, j => new Synth(1.1).Hiss("high", 2400 * j, .7, .45 * v, .001, .035).Hiss("low", f * 2 * j, .8, 1.5 * v, .001, d, 0, f * .35).Tone("triangle", t * j, 38, .9 * v, .001, d * .9).Echo(.2));
            Def("silent", 3, j => new Synth(.2).Hiss("band", 900 * j, .8, .8, .002, .09).Hiss("high", 3800, .7, .16, .001, .04, .03)); Def("click", 2, j => new Synth(.1).Click(0, 2900 * j, .3)); Def("mag", 2, j => new Synth(.1).Click(0, 1400 * j, .42)); Def("bolt", 2, j => new Synth(.2).Click(0, 2300 * j, .4).Click(.07, 1700, .35));
            Def("swap", 1, j => new Synth(.25).Hiss("band", 800, 1, .25, .01, .12).Click(.12, 1900, .2)); Def("roll", 2, j => new Synth(.45).Hiss("low", 600 * j, .7, .8, .03, .28).Tone("sine", 90, 50, .3, .01, .14, .12)); Def("slash", 2, j => new Synth(.25).Hiss("band", 900 * j, 1.6, .7, .02, .13, 0, 3200)); Def("impact", 5, j => new Synth(.12).Hiss("band", 1400 + Synth.R * 2200, 2, .7, .001, .06)); Def("hit", 4, j => new Synth(.15).Hiss("low", 1300 * j, 1, .8, .001, .07).Tone("sine", 180 * j, 70, .4, .001, .07)); Def("hurt", 3, j => new Synth(.25).Tone("sine", 130 * j, 45, .8, .002, .16).Hiss("low", 900, .8, .7, .002, .1)); Def("mark", 1, j => new Synth(.08).Click(0, 3300, .16));
            Def("death", 3, j => new Synth(.8).Hiss("band", 420 * j, 3, .9, .03, .4, 0, 180).Tone("sine", 80, 40, .5, .004, .2, .35)); Def("shout", 5, j => { var s = new Synth(.6); double f = 135 + Synth.R * 50; int n = Synth.R > .5 ? 3 : 2; for (int i = 0; i < n; i++) s.Tone("sawtooth", f * (1.15 - i * .08), f * (.95 - i * .05), .13, .015, .13, i * .15).Tone("sine", 560 + Synth.R * 260, 520, .12, .015, .11, i * .15, .02).Tone("sine", 1150 + Synth.R * 400, 1100, .05, .015, .1, i * .15); return s; });
            Def("open", 2, j => new Synth(.4).Hiss("band", 520 * j, 5, .9, .05, .22, 0, 900).Click(.02, 1100, .3)); Def("reveal", 2, j => new Synth(.12).Hiss("band", 1500 * j, 1, .2, .004, .05)); Def("rare", 1, j => new Synth(.5).Tone("triangle", 660, 0, .1, .004, .35).Tone("triangle", 880, 0, .08, .004, .35, .06)); Def("note", 1, j => new Synth(.5).Hiss("high", 2600, .7, .14, .05, .16).Hiss("high", 3200, .7, .12, .03, .14, .2)); Def("bandage", 1, j => new Synth(.9).Hiss("high", 2200, .7, .18, .05, .3).Hiss("high", 2800, .7, .15, .05, .25, .5)); Def("eat", 1, j => new Synth(1.1).Click(0, 2100, .25).Hiss("band", 600, 3, .4, .03, .12, .4).Hiss("band", 560, 3, .4, .03, .12, .8));
            Def("tap", 1, j => new Synth(.08).Click(0, 1700, .2)); Def("ui.open", 1, j => new Synth(.18).Hiss("band", 700, 1.2, .2, .01, .1).Click(.04, 1200, .14)); Def("move", 2, j => new Synth(.12).Hiss("band", 1100 * j, 1, .22, .004, .06).Tone("sine", 170, 110, .14, .002, .05)); Def("no", 1, j => new Synth(.3).Tone("square", 150, 120, .09, .003, .1).Tone("square", 140, 110, .09, .003, .12, .12)); Def("up", 1, j => { var s = new Synth(1); double[] f = { 392, 494, 587, 784 }; for (int i = 0; i < 4; i++) s.Tone("triangle", f[i], 0, .13, .01, .5, i * .1); return s; }); Def("chime", 1, j => { var s = new Synth(1.6); double[] f = { 523, 392, 440, 330 }; for (int i = 0; i < 4; i++) s.Tone("triangle", f[i], 0, .1, .01, .55, i * .2).Tone("sine", f[i] * 2, 0, .03, .01, .4, i * .2); return s.Echo(.12); });
            Def("siren", 1, j => new Synth(7.6).Tone("sawtooth", 130, 410, .12, 2.2, 4.8).Echo(.1)); Def("probe", 1, j => new Synth(3).Hiss("band", 2400, 1, .5, 1.2, .5, 0, 300).Tone("sine", 60, 28, 1, .01, .9, 1.7).Hiss("low", 500, .7, 1.2, .01, .8, 1.7)); Def("end", 1, j => new Synth(1.8).Tone("sine", 110, 30, .8, .01, 1.6).Hiss("low", 700, .7, .8, .02, 1.4, 0, 90)); Def("step", 5, j => new Synth(.12).Hiss("low", 620 * j, .8, .8, .004, .07).Hiss("high", 2600, .6, .1, .01, .07)); Def("heart", 1, j => new Synth(.5).Tone("sine", 62, 40, .6, .01, .13).Tone("sine", 56, 38, .45, .01, .13, .19));
            Def("far", 4, j => { var s = new Synth(3); double k = Synth.R; if (k < .4) s.Tone("triangle", 310, 296, .4, .004, 1.8).Tone("sine", 742, 735, .16, .004, 1.1); else if (k < .7) for (int i = 0; i < 3; i++) s.Hiss("band", 480, 4, 1.2, .01, .12, i * .32); else s.Tone("sine", 74, 58, .8, .5, 2.2); return s.Echo(.2); });
            Def("cash", 1, j => new Synth(.6).Click(0, 2600, .2).Tone("sine", 1950, 0, .09, .002, .3, .05).Tone("sine", 2600, 0, .06, .002, .35, .09)); Def("craft", 1, j => { var s = new Synth(.8); for (int i = 0; i < 4; i++) s.Hiss("band", 1900 + i * 160, 9, .7, .001, .09, i * .15).Tone("triangle", 420 + i * 25, 300, .12, .001, .07, i * .15); return s; }); Def("geiger", 3, j => new Synth(.06).Click(0, 3600 * j, .3)); Def("floor", 4, j => new Synth(.12).Hiss("low", 900 * j, .8, .9, .004, .07));
            Def("zap", 3, j => new Synth(.35).Hiss("high", 1800 * j, .7, .55, .001, .16).Tone("sawtooth", 100 * j, 50, .3, .001, .22)); Def("groove", 2, j => new Synth(.5).Tone("sawtooth", 330 * j, 180, .16, .01, .35).Click(.36, 900, .3)); Def("plumb", 2, j => new Synth(.6).Tone("sine", 52 * j, 34, .7, .05, .5)); Def("steam", 3, j => new Synth(.55).Hiss("high", 2600 * j, .5, .4, .04, .45));
            foreach (var (k, a, b, t) in new[] { ("dog", 150, 95, .4), ("hog", 95, 60, .6), ("neighbor", 120, 88, .8), ("welder", 70, 52, .9), ("draft", 260, 140, .5), ("duty", 55, 48, 1.2) }) Def("growl." + k, 3, j => new Synth(t + .15).Tone("sawtooth", a * j, b, .3, .04, t, 0, .06).Tone("square", a * .5 * j, b * .5, .16, .04, t, 0, .09).Hiss("band", a * 5, 1.4, .5, .04, t).Band(a * 4.5, .5));
            lc["waltz"] = Synth.Waltz(); lc["hum"] = Synth.Loop("гул ламп", "low", 130, 2, 1, .1); lc["room"] = Synth.Loop("зал", "band", 420, .8, 1, .23); lc["wind"] = Synth.Loop("ветер", "band", 330, 1.1, 1, .45); lc["drone"] = Synth.Loop("гул", "low", 85, 3, 1.6, .2); lc["rain"] = Synth.Loop("дождь", "high", 2600, .6, .5, .05);
        }
        void Play(string k, float v, float pan = 0, float pitch = 1, double delay = 0) { if (!bank.TryGetValue(k, out var a)) return; var s = pool[next++ % pool.Length]; s.Stop(); s.clip = a[UnityEngine.Random.Range(0, a.Length)]; s.volume = v * vol; s.panStereo = pan; s.pitch = pitch; played++; if (delay > 0) s.PlayDelayed((float)delay); else s.Play(); }
        /// <summary>Громкость и сторона по положению источника.</summary>
        void At(string k, double x, double y, double reach, float v, double delay = 0) { double d = U.Dist(x, y, lx, ly), g = Math.Pow(U.Clamp(1 - d / reach, 0, 1), 1.7); if (g < .012) return; Play(k, (float)g * v, (float)(U.Clamp(Math.Sin(Math.Atan2(y - ly, x - lx) - lyaw), -1, 1) * Math.Min(.85, d / 9)), 1, delay); }
        bool Gate(string k, float gap) { float t = Time.unscaledTime; if (last.TryGetValue(k, out float q) && t - q < gap) return false; last[k] = t; return true; }
        public void Ui(string k) { if (set.fx > 0) Play(k == "open" ? "ui.open" : k, .7f * set.uiv / set.fx); else { ui.clip = bank[k == "open" ? "ui.open" : k][0]; ui.volume = .7f * set.vol * set.uiv; ui.Play(); } }
        AudioSource ui; AudioSource radio;

        public void Event(Ev e, Player me)
        {
            bool mine = e.who == me.id; switch (e.t)
            {
                case "shot": if (e.silent) At("silent", e.x, e.y, 26, .8f); else At(bank.ContainsKey("shot." + e.cls) ? "shot." + e.cls : "shot.assault", e.x, e.y, 105, 1); break;
                case "reload": At("mag", e.x, e.y, 16, .8f, .1); At("mag", e.x, e.y, 16, .9f, e.dur * .55); At("bolt", e.x, e.y, 16, .9f, e.dur * .86); break; case "dry": case "noammo": Play("click", .8f); break;
                case "swap": case "roll": case "slash": At(e.t, e.x, e.y, 14, .8f); break; case "impact": if (Gate("imp", .03f)) At("impact", e.x, e.y, 26, .5f); break;
                case "hit": if (e.player && mine) Play("hurt", .8f); else if (Gate("hit", .03f)) { At("hit", e.x, e.y, 34, .7f); if (e.byPlayer) Play("mark", .6f); } break;
                case "death": At("death", e.x, e.y, 34, .8f); break; case "zap": At("zap", e.x, e.y, 24, .8f); break; case "burnin": At(e.kind == "groove" || e.kind == "plumb" ? e.kind : "steam", e.x, e.y, 14, .8f); break; case "growl": if (Gate("gr" + e.type, .7f)) At(bank.ContainsKey("growl." + e.type) ? "growl." + e.type : "growl.neighbor", e.x, e.y, 30, .9f); break;
                case "spotted": if (e.rig == "gun" && Gate("sp", 1.4f)) At("shout", e.x, e.y, 34, 1); break; case "open": At("open", e.x, e.y, 14, .7f); break; case "reveal": Play(e.tier >= 3 ? "rare" : "reveal", .7f); break; case "pickup": case "drop": Play("move", .7f); break; case "note": Play("note", .8f); break; case "use": At(e.cat == "med" ? "bandage" : "eat", e.x, e.y, 10, .8f); break; case "up": Play("up", .7f); break; case "news": Play(e.siren ? "siren" : "chime", .7f); break; case "probe": At("probe", e.x, e.y, 220, 1); break; case "playerdeath": Play("end", .9f); break;
            }
        }
        /// <summary>Фон комнаты. Ветер ослаблен впятеро: он должен угадываться, а не заглушать шаги.</summary>
        public void Ambient(string weather)
        {
            foreach (var s in loops) UnityEngine.Object.Destroy(s); loops.Clear(); void L(string k, float v, float p = 1) { var s = host.AddComponent<AudioSource>(); s.clip = lc[k]; s.loop = true; s.spatialBlend = 0; s.pitch = p; s.volume = 0; s.priority = 10; s.Play(); loops.Add(s); s.name = host.name; want.Add((s, v)); } want.Clear(); radio = null;
            if (weather == "bar") { L("hum", .12f); L("room", .02f); L("waltz", 0); radio = loops[2]; return; }
            L("wind", weather == "fog" ? .024f : .052f, weather == "rain" ? 1.3f : 1); if (weather == "menu") return; L("drone", weather == "night" ? .4f : .26f); if (weather == "rain") L("rain", .34f);
        }
        readonly List<(AudioSource s, float v)> want = new List<(AudioSource, float)>();
        /// <summary>Каждый кадр: положение слушателя, шаги, сердце, далёкие звуки.</summary>
        public void Update(float dt, Player me, double yaw, Room room, bool quiet)
        {
            foreach (var (s, v) in want) if (s != radio) s.volume = Mathf.MoveTowards(s.volume, v * back * (quiet ? .5f : 1), dt * .5f + .002f);
            bool inBar = room.kind == "bar"; if (radio) { var a = room.map.act.Find(q => q.kind == "radio"); radio.volume = Mathf.MoveTowards(radio.volume, a == null ? 0 : (.08f + .3f * (float)U.Clamp(1 - U.Dist(a, me) / 16, 0, 1)) * back, dt * .6f); }
            if (quiet) return; lx = me.x; ly = me.y; lyaw = yaw; string sole = inBar ? "floor" : "step"; float hot = (me.anomaly != null ? .55f : 0) + (me.area != null && me.area.infected ? .35f : 0); if (hot > 0 && !me.dead && UnityEngine.Random.value < dt * 26 * hot) Play("geiger", .5f);
            void Foot(Ent e, double reach) { double v = U.Hypot(e.vx, e.vy); if (v < .4) return; feet.TryGetValue(e.id, out float q); q += (float)v * dt; if (q > (e.sprint ? 1.9f : 1.45f)) { q = 0; if (e == me) Play(sole, e.sprint ? .26f : .15f, 0, UnityEngine.Random.Range(.92f, 1.08f)); else At("step", e.x, e.y, reach, e.sprint ? .8f : .5f); } feet[e.id] = q; }
            if (!me.dead && me.roll == null) Foot(me, 1); foreach (var n in room.npcs) if (!n.dead && U.Dist(n, me) < 15) Foot(n, 15); if (!me.dead && me.hp < 32 && Gate("hb", .62f + (float)me.hp / 90)) Play("heart", .8f); if (!inBar && UnityEngine.Random.value < dt * .028f) Play("far", .16f, UnityEngine.Random.Range(-.8f, .8f));
        }
    }
}
