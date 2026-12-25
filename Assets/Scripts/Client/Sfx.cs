// Звук: записи из Assets/Resources/Sounds. Их делает Tools/sounds.py моделью Stable Audio 3, описания лежат в Tools/sounds.json.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;

namespace S20.Client
{
    public sealed class Sfx
    {
        /// <summary>Источник со своим фильтром: далёкое и то, что за стеной, звучит глуше.</summary>
        sealed class Voice { public AudioSource s; public AudioLowPassFilter low; }
        readonly Dictionary<string, AudioClip[]> bank; readonly Voice[] pool = new Voice[28]; int next; readonly List<AudioSource> loops = new List<AudioSource>(); readonly GameObject host; readonly Dictionary<string, float> last = new Dictionary<string, float>(), feet = new Dictionary<string, float>(); readonly Dictionary<string, int> turn = new Dictionary<string, int>(); double lx, ly, lz, lyaw; Room at; readonly AudioSource ui, window; AudioSource radio;
        public Settings set; float vol => set.vol * set.fx; float back => set.vol * set.amb; public int played;
        public Sfx(Transform parent)
        {
            host = new GameObject("Звук"); host.transform.SetParent(parent, false); AudioSource Src(GameObject g) { var s = g.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; s.dopplerLevel = 0; return s; }
            for (int i = 0; i < pool.Length; i++) { var g = new GameObject("Голос"); g.transform.SetParent(host.transform, false); pool[i] = new Voice { s = Src(g), low = g.AddComponent<AudioLowPassFilter>() }; pool[i].low.enabled = false; } ui = Src(host); window = Src(host);
            // Имя файла: ключ, подчёркивание, номер варианта
            bank = Resources.LoadAll<AudioClip>("Sounds").GroupBy(c => c.name.Substring(0, c.name.LastIndexOf('_'))).ToDictionary(g => g.Key, g => g.OrderBy(c => c.name, StringComparer.Ordinal).ToArray()); if (bank.Count == 0) Debug.LogError("S20: нет звуков в Resources/Sounds");
        }
        /// <summary>Случайный вариант, но не тот, что звучал только что.</summary>
        AudioClip Pick(string k) { if (!bank.TryGetValue(k, out var a)) { if (Gate("нет " + k, 1e6f)) Debug.LogError("S20: нет звука " + k); return null; } turn.TryGetValue(k, out int was); int i = a.Length == 1 ? 0 : (was + UnityEngine.Random.Range(1, a.Length)) % a.Length; turn[k] = i; return a[i]; }
        /// <summary>Звук того, что игрок сейчас ест или чем лечится: он обрывается вместе с этим занятием.</summary>
        AudioSource bite; AudioClip biteOf;
        void Play(string k, float v, float pan = 0, float pitch = 1, double delay = 0, float cut = 22000) { var c = Pick(k); if (!c) return; var p = pool[next++ % pool.Length]; var s = p.s; s.Stop(); s.clip = c; s.volume = v * vol; s.panStereo = pan; s.pitch = pitch; p.low.enabled = cut < 18000; p.low.cutoffFrequency = cut; played++; if (delay > 0) s.PlayDelayed((float)delay); else s.Play(); }
        /// <summary>Громкость, сторона и глухота по положению источника. За спиной звук тише, за стеной и вдали теряет верх.</summary>
        void At(string k, double x, double y, double reach, float v, double delay = 0)
        {
            double d = U.Dist(x, y, lx, ly), g = Math.Pow(U.Clamp(1 - d / reach, 0, 1), 1.7); if (g < .012) return; if (d > 3 && Math.Cos(Math.Atan2(y - ly, x - lx) - lyaw) < -.2) g *= .72;
            double cut = 22000 * Math.Exp(-d / 70); if (d > 1.5 && at != null && !at.space.Clear(lx, ly, lz, x, y, at.Ground(x, y) + 1.2)) cut = Math.Min(cut * .4, 2600);
            Play(k, (float)g * v, (float)(U.Clamp(Math.Sin(Math.Atan2(y - ly, x - lx) - lyaw), -1, 1) * Math.Min(.85, d / 9)), UnityEngine.Random.Range(.96f, 1.04f), delay, (float)Math.Max(500, cut));
        }
        /// <summary>Выстрел: вблизи слышен сам ствол, дальше сотни метров остаётся глухой хлопок с эхом. Звук отстаёт от вспышки.</summary>
        void Shot(string k, Ev e, double far) { double delay = far > 45 ? far / 340 : 0; float dist = Mathf.Clamp01((float)(far - 45) / 60); if (dist < 1) At(k, e.x, e.y, 260, 1 - dist, delay); if (dist > 0) At("dist", e.x, e.y, 420, dist, delay); }
        bool Gate(string k, float gap) { float t = Time.unscaledTime; if (last.TryGetValue(k, out float q) && t - q < gap) return false; last[k] = t; return true; }
        public void Ui(string k) { var c = Pick(k == "open" ? "ui.open" : k); if (!c) return; played++; ui.PlayOneShot(c, .7f * set.vol * set.uiv); }

        /// <summary>Под крышей ли игрок: там пол звучит твёрже, а улица слышна слабее.</summary>
        public Func<bool> Indoors;
        /// <summary>Свист пули, которая прошла рядом с головой.</summary>
        void Near(Ev e, Player me)
        {
            if (e.who == me.id || me.dead || !Gate("whiz", .06f)) return; var h = me.Eye; double cp = Math.Cos(e.pitch), dx = Math.Cos(e.yaw) * cp, dy = Math.Sin(e.yaw) * cp, dz = Math.Sin(e.pitch), x = h.x - e.x, y = h.y - e.y, z = h.z - e.z, k = x * dx + y * dy + z * dz; if (k < 4 || k > 150) return;
            double a = x - dx * k, b = y - dy * k, c = z - dz * k, d = Math.Sqrt(a * a + b * b + c * c); if (d > 2.6) return; Play("whiz", (float)(.75 * (1 - d / 3)), (float)U.Clamp((-a * -Math.Sin(lyaw) + -b * Math.Cos(lyaw)) * .6, -.8, .8), UnityEngine.Random.Range(.9f, 1.15f), k / 700);
        }
        public void Event(Ev e, Player me)
        {
            bool mine = e.who == me.id; switch (e.t)
            {
                case "shot": Near(e, me); double far = U.Dist(e.x, e.y, me.x, me.y); if (e.silent) At("silent", e.x, e.y, 34, .8f); else Shot(bank.ContainsKey("shot." + e.cls) ? "shot." + e.cls : "shot.assault", e, far); break;
                case "climb": if (mine) { Play("roll", .42f); Play("thud", .2f, 0, 1.15f, .16); } else { At("roll", e.x, e.y, 16, .6f); At("thud", e.x, e.y, 16, .3f, .16); } break;
                case "unuse": if (mine && bite && bite.clip == biteOf) bite.Stop(); break;
                case "jump": if (mine) Play("roll", .22f); else At("roll", e.x, e.y, 14, .4f); break; case "land": { float k = Mathf.Clamp01((float)(e.r - 1.5) / 7); if (mine) Play(me.wet ? "splash" : "thud", .12f + .6f * k); else At("thud", e.x, e.y, 24, .3f + .6f * k); break; }
                case "reload": At("magout", e.x, e.y, 16, .8f, .1); At("mag", e.x, e.y, 16, .9f, e.dur * .55); At("bolt", e.x, e.y, 16, .9f, e.dur * .86); break; case "dry": case "noammo": Play("click", .8f); break;
                case "swap": case "roll": case "slash": At(e.t, e.x, e.y, 14, .8f); break; case "impact": if (Gate("imp", .03f)) At("impact", e.x, e.y, 26, .5f); break;
                case "hit": if (e.player && mine) Play("hurt", .8f); else if (Gate("hit", .03f)) { At("hit", e.x, e.y, 34, .7f); if (e.byPlayer) Play("mark", .6f); } break;
                case "death": At("death", e.x, e.y, 34, .8f); break; case "zap": At("zap", e.x, e.y, 24, .8f); break; case "burnin": At(e.kind == "groove" || e.kind == "plumb" ? e.kind : "steam", e.x, e.y, 14, .8f); break; case "growl": if (Gate("gr" + e.type, .7f)) At(bank.ContainsKey("growl." + e.type) ? "growl." + e.type : "growl.neighbor", e.x, e.y, 30, .9f); break;
                case "spotted": if (e.rig == "gun" && Gate("sp", 1.4f)) At("shout", e.x, e.y, 34, 1); break; case "open": At("open", e.x, e.y, 14, .7f); break; case "reveal": Play(e.tier >= 3 ? "rare" : "reveal", .7f); break; case "pickup": Play("move", .7f); break; case "drop": if (mine || e.who == null) Play("move", .7f); else At("move", e.x, e.y, 9, .7f); break; case "note": Play("note", .8f); break; case "use": At(e.cat == "med" ? e.id == "med_1" ? "bandage" : "med" : Array.IndexOf(Hands.DRINKS, e.id) >= 0 ? "drink" : "eat", e.x, e.y, 10, .8f); if (mine) { bite = pool[(next + pool.Length - 1) % pool.Length].s; biteOf = bite.clip; } break; case "exit": if (mine && e.n > 0) { window.clip = bank["window"][0]; window.volume = .5f * vol; window.Play(); } break; case "news": Play(e.siren ? "siren" : "chime", .7f); break; case "probe": At("probe", e.x, e.y, 220, 1); break; case "playerdeath": if (mine) Play("end", .9f); else At("death", e.x, e.y, 40, .9f); break;
            }
        }
        /// <summary>Фон комнаты. Ветер ослаблен впятеро: он должен угадываться, а не заглушать шаги.</summary>
        public void Ambient(string weather)
        {
            foreach (var s in loops) UnityEngine.Object.Destroy(s); loops.Clear(); want.Clear(); radio = null;
            void L(string k, float v, float inside, float p = 1) { var s = host.AddComponent<AudioSource>(); s.clip = Pick("loop." + k); s.loop = true; s.spatialBlend = 0; s.pitch = p; s.volume = 0; s.priority = 10; if (s.clip) s.time = UnityEngine.Random.value * s.clip.length * .9f; s.Play(); loops.Add(s); want.Add((s, v, inside)); }
            if (weather == "bar") { L("hum", .1f, .1f); L("room", .05f, .05f); L("radio", 0, 0); radio = loops[2]; return; }
            float w = weather == "fog" ? .024f : .052f; L("wind", w, w * .4f, weather == "rain" ? 1.1f : 1); if (weather == "menu") return;
            L("drone", weather == "night" ? .17f : .1f, .08f); L("inside", 0, .1f); if (weather == "night") L("night", .13f, .04f); else if (weather != "rain") L("day", weather == "fog" ? .07f : .12f, .03f); if (weather == "rain") L("rain", .5f, .17f);
        }
        /// <summary>Петли фона: громкость снаружи и под крышей.</summary>
        readonly List<(AudioSource s, float v, float inside)> want = new List<(AudioSource, float, float)>();
        /// <summary>Каждый кадр: положение слушателя, шаги, сердце, далёкие звуки.</summary>
        /// <param name="step">Нога игрока коснулась земли в этом кадре. Шаги звучат в такт покачиванию камеры.</param>
        public void Update(float dt, Player me, double yaw, Room room, bool quiet, bool step = false)
        {
            at = room; bool roof = !quiet && room.map.kind == "raid" && Indoors != null && Indoors(); foreach (var (s, v, inside) in want) if (s != radio) s.volume = Mathf.MoveTowards(s.volume, (roof ? inside : v) * back * (quiet ? .5f : 1), dt * .35f * Mathf.Max(v, inside) + .0004f);
            if (window.isPlaying) { bool on = me.exit != null && me.exit.on && me.summary == null && !quiet; window.volume = Mathf.MoveTowards(window.volume, on ? .5f * vol : 0, dt * (on ? 2 : .9f)); if (!on && window.volume <= 0) window.Stop(); }
            bool inBar = room.kind == "bar"; if (radio) { var a = room.map.act.Find(q => q.kind == "radio"); radio.volume = Mathf.MoveTowards(radio.volume, a == null ? 0 : (.08f + .3f * (float)U.Clamp(1 - U.Dist(a, me) / 16, 0, 1)) * back, dt * .6f); }
            if (quiet) return; lx = me.x; ly = me.y; lz = me.Eye.z; lyaw = yaw; string sole = inBar ? "floor" : "step"; float hot = (me.anomaly != null ? .55f : 0) + (me.area != null && me.area.infected ? .35f : 0); if (hot > 0 && !me.dead && UnityEngine.Random.value < dt * 26 * hot) Play("geiger", .5f);
            void Foot(Ent e, double reach) { double v = U.Hypot(e.vx, e.vy); if (v < .4) return; feet.TryGetValue(e.id, out float q); q += (float)v * dt; if (q > (e.sprint ? 1.9f : 1.45f)) { q = 0; if (e == me) Play(sole, e.sprint ? .26f : .15f, 0, UnityEngine.Random.Range(.92f, 1.08f)); else At("step", e.x, e.y, reach, e.sprint ? .9f : .6f); } feet[e.id] = q; }
            if (step && !me.dead && me.roll == null) { float v = me.sprint ? .4f : me.crouch > .5 ? .08f : .24f; Play(me.wet ? "splash" : roof ? "floor" : sole, me.wet ? v * 1.4f : v, 0, UnityEngine.Random.Range(.92f, 1.08f)); } foreach (var n in room.npcs) if (!n.dead && U.Dist(n, me) < 26) Foot(n, 26); foreach (var q in room.players.Values) if (q != me && !q.dead && !q.gone && !q.air && U.Dist(q, me) < 26) Foot(q, q.crouch > .5 ? 9 : 26); if (!me.dead && me.hp < 32 && Gate("hb", .62f + (float)me.hp / 90)) Play("heart", .8f); if (!inBar && UnityEngine.Random.value < dt * .028f) Play("far", .16f, UnityEngine.Random.Range(-.8f, .8f));
        }
    }
}
