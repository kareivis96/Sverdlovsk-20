// Живая фигура: скелет из готовых частей и процедурная анимация (шаг, спринт, перекат, прицеливание, перезарядка, смерть).
// Все расчёты идут в координатах браузерной версии (x вперёд, y вверх, z вправо), узел сам переводит их в координаты Unity.
using System;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace S20.Client
{
    /// <summary>Что показывает фигура в этом кадре.</summary>
    public struct Pose { public double x, y, z, yaw, vx, vy, speed; /// <summary>Наклон оружия вверх, присед от 0 до 1, наклон в сторону.</summary>
        public float pitch, crouch, lean; public float roll, reload, fireT, meleeT, hurtT, hunch, headTilt, wind, fall; public bool sprint, dead, crawl, beast, using_, sit; /// <summary>Поворот головы в сторону собеседника.</summary>
        public float look; }
    /// <summary>Точки оружия в сантиметрах модели.</summary>
    public sealed class GunMeta
    {
        public Vector2 grip, fore, mag; public Vector3? muzzle, laser; public bool pistol, knife, optic;
        public GunMeta(J j) { Vector3 V(string k) { var a = j[k].arr; return new Vector3((float)a[0].num, (float)a[1].num, a.Count > 2 ? (float)a[2].num : 0); } bool H(string k) => j.Has(k) && j[k]?.arr != null; grip = V("grip"); fore = H("fore") ? (Vector2)V("fore") : grip; mag = H("mag") ? (Vector2)V("mag") : grip; if (H("muzzle")) muzzle = V("muzzle"); if (H("laser")) laser = V("laser"); pistol = j.B("pistol"); knife = j.B("knife"); optic = j.B("optic"); }
    }

    /// <summary>Общее у людей и зверей: корень, узлы скелета, прозрачность тени.</summary>
    public abstract class Rig
    {
        /// <summary>Узел скелета: хранит место и поворот в исходных координатах.</summary>
        protected sealed class Node
        {
            public readonly Transform t; public MeshFilter mf; public MeshRenderer mr; public Vector3 pos, rot; Quaternion? q;
            public Node(string name, Transform parent, Material mat = null) { var g = new GameObject(name); t = g.transform; t.SetParent(parent, false); if (mat) { mf = g.AddComponent<MeshFilter>(); mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off; } }
            public void Turn(Quaternion r) => q = r;
            public void Apply() { t.localPosition = new Vector3(pos.x, pos.y, -pos.z); var r = q ?? Euler(rot); t.localRotation = new Quaternion(-r.x, -r.y, r.z, r.w); }
        }
        /// <summary>Поворот с порядком осей XYZ, как в three.js.</summary>
        protected static Quaternion Euler(Vector3 e) => Quaternion.AngleAxis(e.x * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(e.y * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(e.z * Mathf.Rad2Deg, Vector3.forward);
        protected static float Lerp(float a, float b, float t) => a + (b - a) * t;
        /// <summary>Ставит фигуру на землю. lay: насколько она лежит вдоль склона.</summary>
        protected void Place(in Pose s, float lay = 0) => root.SetPositionAndRotation(V3.At(s.x, s.y, s.z), lay > 0 ? V3.Lay(s.x, s.y, s.yaw, lay) : V3.Yaw(s.yaw));
        /// <summary>Рука от плеча s тянется кистью в точку t, локоть уходит в сторону pole. Плечо и предплечье держат общую ось сгиба, чтобы грани блоков не перекручивались.</summary>
        protected static void Bend(Node u, Node f, Node h, Vector3 s, Vector3 t, Vector3 pole, float l1, float l2)
        {
            var d = t - s; float D = d.magnitude, max = (l1 + l2) * .995f; if (D > max) { d *= max / D; D = max; t = s + d; }
            float a = Mathf.Acos(Mathf.Clamp((l1 * l1 + D * D - l2 * l2) / (2 * l1 * D), -1, 1)); d.Normalize(); pole = (pole - d * Vector3.Dot(pole, d)).normalized; var ax = Vector3.Cross(pole, d); var e = s + d * (Mathf.Cos(a) * l1) + pole * (Mathf.Sin(a) * l1);
            Quaternion Turn(Vector3 v) => Quaternion.LookRotation(ax, -v.normalized); // ось z узла вдоль оси сгиба, ось y против направления кости
            u.pos = s; u.Turn(Turn(e - s)); f.pos = e; var q = Turn(t - e); f.Turn(q); h.pos = t; h.Turn(q);
        }

        protected readonly Lib lib; public readonly Transform root; public readonly Material mat; protected Node[] all; bool shadow = true;
        /// <summary>Нога, коснувшаяся земли в этом кадре, или −1.</summary>
        public int step = -1; public GunMeta meta;
        protected Rig(Lib lib, Material mat, Transform parent, string name, float size) { this.lib = lib; this.mat = mat; root = new GameObject(name).transform; root.SetParent(parent, false); root.localScale = Vector3.one * size; }
        public abstract void Update(float dt, in Pose s);
        protected void Flush() { foreach (var n in all) n.Apply(); }
        public void SetShadow(bool on) { if (shadow == on) return; shadow = on; Cast(on ? ShadowCastingMode.On : ShadowCastingMode.Off); }
        /// <summary>Своё тело игрок видит только как тень.</summary>
        public void Cast(ShadowCastingMode m) { foreach (var n in all) if (n.mr) n.mr.shadowCastingMode = m; }
        public void Destroy() => UnityEngine.Object.Destroy(root.gameObject);
    }

    /// <summary>Дворняга или хряк.</summary>
    public sealed class Quadruped : Rig
    {
        readonly bool dog; readonly float h; readonly Node tilt, body, head, jaw, tail; readonly Node[] legs = new Node[4], shins = new Node[4]; float phase, dead, t;
        public Quadruped(Lib lib, Material mat, Transform parent, string type) : base(lib, mat, parent, type, type == "dog" ? 1.2f : 1.1f)
        {
            dog = type == "dog"; h = dog ? .5f : .62f; t = UnityEngine.Random.value * 9; Mesh M(string n) => lib.actors.Get($"quad|{type}|{n}"); Node N(string n, Node p, string m, Vector3 pos) { var o = new Node(n, p.t, mat) { pos = pos }; o.mf.sharedMesh = M(m); return o; }
            tilt = new Node("Наклон", root); body = N("Тело", tilt, "body", new Vector3(0, h, 0)); head = N("Голова", body, "head", dog ? new Vector3(.42f, .12f, 0) : new Vector3(.62f, .06f, 0)); jaw = N("Челюсть", head, "jaw", new Vector3(.12f, dog ? -.045f : -.14f, 0)); tail = N("Хвост", body, "tail", new Vector3(dog ? -.34f : -.62f, .06f, 0)); tail.rot.z = 1.9f;
            for (int i = 0; i < 4; i++) { bool f = i < 2; float z = i % 2 == 0 ? -1 : 1; legs[i] = N("Нога" + i, body, "leg", new Vector3(dog ? f ? .27f : -.28f : f ? .38f : -.4f, dog ? -.05f : -.16f, z * (dog ? .075f : .17f))); shins[i] = N("Голень" + i, legs[i], "shin", new Vector3(0, -.235f, 0)); }
            all = new[] { tilt, body, head, jaw, tail }.Concat(legs).Concat(shins).ToArray();
        }
        public override void Update(float dt, in Pose s)
        {
            t += dt; step = -1; Place(s, 1);
            if (s.dead) { dead = Mathf.Min(1, dead + dt * 3); tilt.rot.x = dead * 1.45f; tilt.pos.y = dead * (dog ? .1f : .22f); body.pos.y = Lerp(h, .06f, dead); jaw.rot.z = -.3f; Flush(); return; }
            float v = (float)s.speed, run = Mathf.Clamp01((v - 2) / 4), go = Mathf.Clamp01(v), A = go * Lerp(.4f, .85f, run), was = phase; phase += v * dt * Lerp(4.2f, 2.6f, run) * (dog ? 1 : .8f); if (go > .5f && Mathf.FloorToInt(phase / Mathf.PI) != Mathf.FloorToInt(was / Mathf.PI)) step = 0;
            for (int i = 0; i < 4; i++) { bool f = i < 2; float q = phase + (run > .4f ? (f ? 0 : 2.4f) + i % 2 * .5f : i == 0 || i == 3 ? 0 : Mathf.PI); legs[i].rot.z = Mathf.Sin(q) * A + (f ? .05f : .2f); shins[i].rot.z = -(Mathf.Max(0, Mathf.Cos(q)) * A * .9f + (f ? .1f : .42f)); }
            float w = s.wind > 0 ? 1 : 0, bite = Mathf.Max(0, 1 - s.meleeT / .25f); body.pos.y = h + Mathf.Sin(phase * 2) * .03f * go - w * .08f; body.rot.z = Mathf.Sin(phase) * .08f * run + bite * .12f - w * .1f;
            head.rot = new Vector3(0, go < .3f ? Mathf.Sin(t * .6f) * .4f : 0, (go > .3f ? -.05f : -.3f + Mathf.Sin(t * .8f) * .12f) + w * .35f - bite * .3f); jaw.rot.z = -(.08f + run * .2f + w * .5f + bite * .2f); tail.rot.x = Mathf.Sin(t * 5) * .25f; Flush();
        }
    }

    public sealed class Humanoid : Rig
    {

        const float HIP = .95f, L1 = .28f, L2 = .25f, SCALE = 1, GS = .0108f, TAU = Mathf.PI * 2; static readonly Vector3 SH = new Vector3(0, .45f, .205f);
        readonly Node tilt, hips, upper, lower, pelvis, torso, head, gun, gunMesh, pack; readonly Node[] uarm = new Node[2], farm = new Node[2], hand = new Node[2], thigh = new Node[2], shin = new Node[2], foot = new Node[2];
        /// <summary>Ход шага в полных циклах: к нему привязано покачивание камеры.</summary>
        public float Stride => phase / TAU;
        float phase, size, hy = HIP, avg = HIP, bank, dead, legYaw, time, backOff, pSprint, pCrouch, pReload, pRun, pTuck; double? yaw0; string outfitKey, gunKey = ""; int packTier; readonly float[][] sole = { new float[6], new float[6] };

        public Humanoid(Lib lib, Material mat, Transform parent, string kind = "bare", int tier = 1, int v = 0, float scale = 1) : base(lib, mat, parent, "Фигура", SCALE * scale)
        {
            size = SCALE * scale; phase = UnityEngine.Random.value * 6; time = UnityEngine.Random.value * 9;
            tilt = new Node("Наклон", root); hips = new Node("Таз", tilt.t); upper = new Node("Верх", hips.t); lower = new Node("Низ", hips.t); pelvis = new Node("pelvis", lower.t, mat); torso = new Node("torso", upper.t, mat); head = new Node("head", upper.t, mat) { pos = new Vector3(.01f, .53f, 0) };
            for (int i = 0; i < 2; i++)
            {
                float z = i == 1 ? 1 : -1; uarm[i] = new Node("uarm" + i, upper.t, mat) { pos = new Vector3(SH.x, SH.y, SH.z * z) }; farm[i] = new Node("farm" + i, upper.t, mat); hand[i] = new Node("hand" + i, upper.t, mat);
                thigh[i] = new Node("thigh" + i, lower.t, mat) { pos = new Vector3(0, -.02f, .095f * z) }; shin[i] = new Node("shin" + i, thigh[i].t, mat) { pos = new Vector3(0, -.44f, 0) }; foot[i] = new Node("foot" + i, shin[i].t, mat) { pos = new Vector3(0, -.42f, 0) };
            }
            gun = new Node("Оружие", upper.t); gunMesh = new Node("Модель", gun.t, mat); gunMesh.t.localScale = Vector3.one * GS; gunMesh.mr.enabled = false; pack = new Node("Рюкзак", upper.t, mat) { pos = new Vector3(-.15f, .2f, 0) }; pack.mr.enabled = false;
            all = new[] { tilt, hips, upper, lower, pelvis, torso, head, gun, gunMesh, pack }.Concat(uarm).Concat(farm).Concat(hand).Concat(thigh).Concat(shin).Concat(foot).ToArray(); SetOutfit(kind, tier, v);
        }
        public void SetOutfit(string kind, int tier = 1, int v = 0)
        {
            string k = $"{kind}|{tier}|{v}"; if (outfitKey == k) return; outfitKey = k; Mesh M(string n) => lib.actors.Get(k + "|" + n); pelvis.mf.sharedMesh = M("pelvis"); torso.mf.sharedMesh = M("torso"); head.mf.sharedMesh = M("head");
            for (int i = 0; i < 2; i++) { uarm[i].mf.sharedMesh = M("uarm" + i); farm[i].mf.sharedMesh = M("farm" + i); hand[i].mf.sharedMesh = M("hand" + i); thigh[i].mf.sharedMesh = M("thigh" + i); shin[i].mf.sharedMesh = M("shin" + i); foot[i].mf.sharedMesh = M("foot" + i); }
            backOff = kind == "combat" && tier == 5 ? -.17f : kind == "combat" && tier == 4 ? -.06f : kind == "science" && tier >= 4 ? -.14f : kind == "science" && tier == 3 ? -.1f : 0;
        }
        public void SetPack(int tier) { if (packTier == tier) return; packTier = tier; pack.mr.enabled = tier > 0; if (tier > 0) pack.mf.sharedMesh = lib.actors.Get("pack|" + tier); }
        public void SetGun(string b, int tier)
        {
            string k = b != null ? b + "|" + tier : ""; if (gunKey == k) return; gunKey = k; gunMesh.mr.enabled = b != null; meta = null; if (b == null) return;
            gunMesh.mf.sharedMesh = lib.actors.Get("gun|" + k); meta = new GunMeta(lib.actors.meta["guns"][k]); gunMesh.pos = new Vector3(-meta.grip.x * GS, -meta.grip.y * GS, 0); // рукоять модели совмещается с началом группы оружия
        }
        public bool GunShown => gunMesh.mr.enabled;
        /// <summary>Мировая точка модели оружия, координаты в сантиметрах модели.</summary>
        public Vector3 GunPoint(Vector3 p) => gunMesh.t.TransformPoint(new Vector3(p.x, p.y, -p.z));
        public Vector3 HeadPos => head.t.position;
        void Arm(int i, Vector3 t, float poleY = -.5f, float poleZ = .4f, float poleX = -1)
        {
            float z = i == 1 ? 1 : -1; Bend(uarm[i], farm[i], hand[i], new Vector3(SH.x, SH.y, SH.z * z), t, new Vector3(poleX, poleY, poleZ * z), L1, L2);
        }
        /// <summary>Мах согнутой рукой. sw: −1 рука сзади, +1 спереди; e: 0 шаг, 1 спринт. Возвращает точку кисти и наклон предплечья.</summary>
        static (Vector3 p, float fore) Pump(int i, float sw, float e)
        {
            float al = sw * Lerp(.36f, .78f, e) - .1f * e, be = al + Lerp(.4f, 1.7f, e) + sw * .28f * e, z = i == 1 ? 1 : -1; return (new Vector3(L1 * Mathf.Sin(al) + L2 * Mathf.Sin(be), SH.y - L1 * Mathf.Cos(al) - L2 * Mathf.Cos(be), z * (.235f - .09f * Mathf.Max(0, sw) * e)), be - Mathf.PI / 2);
        }
        /// <summary>Точки низа стопы относительно таза в плоскости шага: x пятки, y пятки, x носка, y носка, x колена, y колена.</summary>
        float[] Sole(int i)
        {
            float t = thigh[i].rot.z, k = t + shin[i].rot.z, f = k + foot[i].rot.z, kx = .44f * Mathf.Sin(t), ky = -.02f - .44f * Mathf.Cos(t), ax = kx + .42f * Mathf.Sin(k), ay = ky - .42f * Mathf.Cos(k), c = Mathf.Cos(f), n = Mathf.Sin(f); var o = sole[i];
            o[0] = ax - .09f * c + .073f * n; o[1] = ay - .09f * n - .073f * c; o[2] = ax + .18f * c + .073f * n; o[3] = ay + .18f * n - .073f * c; o[4] = kx; o[5] = ky; return o;
        }

        public override void Update(float dt, in Pose s)
        {
            time += dt; step = -1; Place(s, s.dead ? 1 : 0); if (s.dead) { Die(dt, s); Flush(); return; } if (dead > 0) { dead = 0; tilt.rot = tilt.pos = Vector3.zero; }
            float k = Mathf.Min(1, dt * 12), fast = Mathf.Min(1, dt * 24), v = (float)s.speed, w = Mathf.Clamp01((v - 1.6f) / 2.2f), run = Mathf.Clamp01((v - 4.8f) / 1.8f), go = Mathf.Clamp01(v / .9f); bool rolling = s.roll >= 0; float tuck = rolling ? Gait.RollTuck(s.roll) : 0;
            pSprint += ((s.sprint ? 1 : 0) - pSprint) * k; pReload += ((s.reload >= 0 ? 1 : 0) - pReload) * k; pCrouch += ((s.crawl ? 1 : 0) - pCrouch) * k; float cr = s.crouch; pRun += (run - pRun) * k; pTuck = tuck;
            // Ноги идут туда, куда движется тело; при движении назад шаг разворачивается
            float mv = v > .3f ? (float)U.AngDiff(s.yaw, Math.Atan2(s.vy, s.vx)) : 0, back = 1; if (Mathf.Abs(mv) > 1.75f) { back = -1; mv = (float)U.AngDiff(Math.PI, mv); }
            legYaw = Lerp(legYaw, rolling ? 0 : Mathf.Clamp(mv, -1.1f, 1.1f), Mathf.Min(1, dt * 9));
            float before = phase / TAU; phase += v * dt * Gait.Cadence(w, run) / size * back * (1 - tuck); float f = phase / TAU, c = Mathf.Cos((f - .86f) * TAU) * go; if (Mathf.FloorToInt(f * 2) != Mathf.FloorToInt(before * 2) && go > .5f) step = ((Mathf.FloorToInt(f * 2) % 2) + 2) % 2;
            // Поворот на бегу валит корпус внутрь дуги
            float dy = dt > 0 ? (float)U.AngDiff(yaw0 ?? s.yaw, s.yaw) / Mathf.Max(dt, .008f) : 0; yaw0 = s.yaw; bank += (Mathf.Clamp(dy * .035f, -.2f, .2f) * pSprint - bank) * Mathf.Min(1, dt * 7);
            lower.rot.y = -legYaw - c * .14f * pRun; float low = 9;
            for (int i = 0; i < 2; i++)
            {
                float z = i == 1 ? 1 : -1, st = 1 - go; var q = Gait.Leg(f + i * .5f, w, pRun, go); float hip = q.hip * (1 - cr * .35f) + st * (i == 1 ? -.13f : .2f) + pCrouch * .6f + cr * (i == 1 ? .75f : 1.35f), knee = Mathf.Max(.02f, q.knee * (1 - cr * .35f) + st * (i == 1 ? .16f : .2f) + pCrouch * .9f + cr * (i == 1 ? 1.95f : 1.8f)), ft = Mathf.Clamp(q.foot - hip + knee, -1, .65f);
                if (tuck > 0) { hip = Lerp(hip, i == 1 ? 1.62f : 2, tuck); knee = Lerp(knee, i == 1 ? 1.95f : 2.35f, tuck); ft = Lerp(ft, -.4f, tuck); }
                if (s.sit) { hip = 1.5f; knee = 1.45f; ft = 0; }
                thigh[i].rot = new Vector3(-.035f * z * (1 - pRun), 0, hip); shin[i].rot = new Vector3(0, 0, -knee); foot[i].rot = new Vector3(0, 0, ft); var o = Sole(i); low = Mathf.Min(low, Mathf.Min(o[1], o[3]));
            }
            // Таз опускается ровно настолько, чтобы опорная стопа стояла на земле
            float h = -low + Gait.Flight(f, w, pRun) * go; if (s.sit) h = HIP - .45f; hy = rolling || s.sit ? h : Lerp(hy, h, fast); avg = Lerp(avg, hy, Mathf.Min(1, dt * 4)); hips.pos.y = hy;
            float breathe = Mathf.Sin(time * 1.8f) * .008f, kick = Mathf.Max(0, 1 - s.fireT / .09f), hurt = Mathf.Max(0, 1 - s.hurtT / .22f); bool hasGun = meta != null && !meta.knife; float lean = (s.hunch + pCrouch * .95f) * .75f + cr * .22f + pSprint * .36f + pRun * (1 - pSprint) * .12f + w * .05f;
            upper.rot = new Vector3(Mathf.Sin(f * TAU) * .035f * go, c * Lerp(hasGun ? .045f : .12f, hasGun && !meta.pistol ? .2f : .3f, pSprint), Lerp(-lean - .03f + hurt * .12f, -.95f, tuck)); upper.pos.y = breathe; pelvis.rot.z = -lean * .3f * (1 - tuck);
            head.rot = new Vector3(s.headTilt, -upper.rot.y * .8f - s.look * .7f, Lerp(lean * .8f, -.65f, tuck));
            if (hasGun && meta.optic) PoseOptic(c); else if (hasGun) PoseGun(s, kick, c, f); else PoseHands(s, c);
            if (rolling) Somersault(s.roll, tuck); else { tilt.rot = new Vector3(bank + s.lean * .5f, 0, 0); tilt.pos *= 1 - fast; }
            pack.pos.x = -.15f + backOff; Flush();
        }


        /// <summary>Кувырок: тело вращается вокруг своей середины, а нижняя его точка всё время лежит на земле.</summary>
        void Somersault(float r, float tuck)
        {
            float a = Gait.RollTurn(r), C = Mathf.Cos(a), S = Mathf.Sin(a), u = upper.rot.z, cu = Mathf.Cos(u), su = Mathf.Sin(u), h = u + head.rot.z, ch = Mathf.Cos(h), sh = Mathf.Sin(h), H = hy, low = 9, hx = .01f * cu - .53f * su, hh = .01f * su + .53f * cu;
            void Pt(float x, float y) { float q = -x * S + (y + H) * C; if (q < low) low = q; } void Up(float x, float y) => Pt(x * cu - y * su, x * su + y * cu); void Head(float x, float y) => Pt(hx + x * ch - y * sh, hh + x * sh + y * ch);
            float b = -.15f + backOff - (packTier > 0 ? .16f : 0); Up(b, .08f); Up(b, .46f); Up(.13f, .49f); Head(-.14f, .31f); Head(.14f, .31f); Head(-.14f, .08f); Pt(-.13f, -.15f); Pt(.12f, -.15f); foreach (var o in sole) { Pt(o[0], o[1]); Pt(o[2], o[3]); Pt(o[4] + .07f, o[5]); }
            // Середина тела остаётся над точкой, которую ведёт симуляция
            float mx = (.2f - su * .2f) * tuck, my = H + .16f; tilt.rot = new Vector3(Mathf.Sin(r * Mathf.PI) * .2f, 0, -a); tilt.pos = new Vector3(-(mx * C + my * S), -low + (r < .24f ? Mathf.Sin(r / .24f * Mathf.PI) * .07f : 0), 0);
        }
        void PoseGun(in Pose s, float kick, float c, float f)
        {
            bool ps = meta.pistol; float low = pSprint, rl = pReload, rt = Mathf.Max(0, s.reload), tk = pTuck, bob = (hy - avg) * .7f * (1 - low); var Ur = upper.rot;
            // Готовность к стрельбе: оружие у плеча параллельно земле. В спринте длинное оружие прижато к груди наискось, пистолет идёт вместе с рукой
            float x = (ps ? .42f : .2f) - kick * .035f, y = (ps ? .42f : .33f) - rl * .05f - bob, z = ps ? .06f : .12f, rx = -rl * .35f, ry = -Ur.y * (1 - low), rz = -Ur.z + kick * .03f + rl * .3f; Vector3 L = default;
            if (ps) { var R = Pump(1, c, 1); L = Pump(0, -c, 1).p; x = Lerp(x, R.p.x, low); y = Lerp(y, R.p.y, low); z = Lerp(z, R.p.z, low); rz = Lerp(rz, R.fore - .25f, low); }
            else { x = Lerp(x, .2f, low); y = Lerp(y, .17f + Mathf.Sin(f * TAU * 2) * .018f, low); z = Lerp(z, .13f + c * .03f, low); rx -= low * .12f; ry += low * (1.02f + c * .1f); rz = Lerp(rz, -.42f - c * .05f, low); }
            if (tk > 0) { x = Lerp(x, .2f, tk); y = Lerp(y, .2f, tk); z = Lerp(z, ps ? .08f : .13f, tk); rx *= 1 - tk; ry = Lerp(ry, 1.35f, tk); rz = Lerp(rz, .1f, tk); }
            rz += s.pitch * (1 - low) * (1 - tk); gun.pos = new Vector3(x, y + s.pitch * .1f, z); gun.rot = new Vector3(rx, ry, rz); var q = Euler(gun.rot); var gp = gun.pos; var g = meta.grip; Vector3 To(Vector2 p) => gp + q * new Vector3((p.x - g.x) * GS, (p.y - g.y) * GS, 0);
            var T = To(meta.grip); Arm(1, new Vector3(T.x - .02f, T.y + .03f, T.z + .01f), -.9f, .5f, -.45f);
            if (rl > .3f && !ps) { float a = rt < .5f ? rt * 2 : 2 - rt * 2; T = To(meta.mag); Arm(0, new Vector3(Lerp(T.x, .05f, a * .8f), Lerp(T.y + .05f, .02f, a), Lerp(T.z - .02f, -.16f, a)), -.9f, .5f, -.3f); return; }
            T = To(meta.fore); var h = new Vector3(T.x - .01f, T.y - (ps ? 0 : .01f), T.z - .03f); if (ps) { h = Vector3.Lerp(h, L, low); h = Vector3.Lerp(h, new Vector3(.32f, .06f, -.14f), tk); } Arm(0, h, -.9f, .5f, -.3f);
        }
        /// <summary>Бинокль у глаз, на бегу и в кувырке прижат к груди.</summary>
        void PoseOptic(float c)
        {
            float low = Mathf.Max(pSprint, pTuck), u = upper.rot.z, ex = .235f, ey = .7f; gun.pos = Vector3.Lerp(new Vector3(ex - Mathf.Sin(head.rot.z) * .1f, ey, 0), new Vector3(.2f, .2f + c * .02f, 0), low); gun.rot = new Vector3(0, -upper.rot.y * (1 - low), Lerp(-u, -.9f, low));
            for (int i = 0; i < 2; i++) { float z = i == 1 ? 1 : -1; Arm(i, gun.pos + new Vector3(.02f, -.045f, z * .1f), -.8f, .7f, -.3f); }
        }
        void PoseHands(in Pose s, float c)
        {
            if (s.sit) { Arm(0, new Vector3(.3f, .12f, -.14f)); Arm(1, new Vector3(.3f, .12f, .14f)); return; }
            float k = Mathf.Clamp01(1 - s.meleeT / .32f), sl = k > 0 ? Mathf.Sin((1 - k) * Mathf.PI) : 0, w = s.wind > 0 ? 1 : 0, be = s.beast ? 1 : 0; bool knife = meta != null && meta.knife; gun.rot = Vector3.zero;
            float e = s.beast ? pRun * .5f : Mathf.Max(pSprint, pRun * .7f), sw = s.beast ? c * .6f : c, up = 1 - e; var (R, fore) = Pump(1, sw, e); var (L, _) = Pump(0, -sw, e);
            // Удар и замах поверх маха руками
            R.x += be * .14f + sl * .36f; R.y += be * .1f + w * .62f + sl * .35f; R.z -= sl * .24f; L.x += be * (.14f + sl * .32f); L.y += be * (.1f + w * .55f + sl * .3f);
            if (knife && !s.using_) { R.x += .14f * up; R.y += .2f * up; L.x += .06f * up; L.y += .1f * up; } if (s.using_) R = new Vector3(.26f, .42f, .05f);
            if (pTuck > 0) { R = Vector3.Lerp(R, new Vector3(.34f, .05f, .15f), pTuck); L = Vector3.Lerp(L, new Vector3(.34f, .05f, -.15f), pTuck); }
            float px = s.beast && w > 0 ? .2f : -1; Arm(1, R, -.4f, .4f, px); Arm(0, L, -.4f, .4f, px);
            if (knife) { gun.pos = hand[1].pos + new Vector3(.02f, -.03f, 0); gun.rot = new Vector3(0, sl * 1.2f, Lerp(-upper.rot.z + .25f, fore + .35f, e) * (1 - pTuck) - sl * .4f); }
        }
        void Die(float dt, in Pose s)
        {
            dead = Mathf.Min(1, dead + dt * 2.6f); float a = dead * dead * (3 - 2 * dead), side = s.fall != 0 ? s.fall : 1; tilt.rot = new Vector3(0, 0, a * 1.52f * side); tilt.pos = new Vector3(0, a * .16f, 0); hy = avg = HIP; hips.pos.y = HIP - a * .05f; pelvis.rot.z = 0; upper.rot = new Vector3(.12f * a, .25f * a, .08f * a); lower.rot.y = 0;
            for (int i = 0; i < 2; i++) { thigh[i].rot = new Vector3(0, (i == 1 ? .3f : -.2f) * a, (i == 1 ? .5f : .12f) * a * -side); shin[i].rot = new Vector3(0, 0, -(i == 1 ? .7f : .2f) * a); foot[i].rot = new Vector3(0, 0, -.3f * a); }
            Arm(0, new Vector3(.12f * a, .45f + .24f * a, -.55f)); Arm(1, new Vector3(.05f, .1f, .5f)); if (a > .3f) gunMesh.mr.enabled = false;
        }
    }
}
