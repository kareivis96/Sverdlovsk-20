// Руки и оружие от первого лица. Модель висит перед камерой, у неё свой угол обзора, и в стены она не проваливается.
// Координаты как у фигур: x вперёд, y вверх, z вправо, метры от глаз. Мушка и целик при прицеливании встают на ось взгляда, по ней же летят пули.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace S20.Client
{
    /// <summary>Прицельное приспособление модели. Числа в сантиметрах модели.</summary>
    public struct Sight
    {
        /// <summary>Высота линии прицеливания, увеличение, расстояние от глаза до начала ствольной коробки в метрах.</summary>
        public float line, zoom, eye; /// <summary>Коллиматор с красной точкой; оптика с увеличением.</summary>
        public bool dot, scope; /// <summary>Отверстия, которых нет в исходной модели: прорезь целика, окно коллиматора.</summary>
        public Vector4 a0, a1, b0, b1; /// <summary>Мушка, если в модели её нет: x, низ, верх.</summary>
        public Vector3? post; /// <summary>Окуляр оптики: где кончается труба и радиус линзы.</summary>
        public float rear, lens; /// <summary>Какую долю высоты экрана занимает линза у глаза.</summary>
        public const float SIZE = .66f;

        static Sight Iron(float line, float zoom = 1.3f, float eye = .17f) => new Sight { line = line, zoom = zoom, eye = eye };
        /// <summary>Прорезь: от x0 до x1, всё выше y0, полуширина w.</summary>
        Sight Notch(float x0, float x1, float y0, float w) { a0 = new Vector4(x0, x1, y0 + 3, w); a1 = new Vector4(3, 0, 0, 0); return this; }
        static Sight Tube(float x, float y) => new Sight { line = y + 2.6f, zoom = 1.4f, eye = .15f, dot = true, a0 = new Vector4(x - 4, x + 4, y + 2.6f, 1.6f), a1 = new Vector4(0, 1, 0, 0) };
        static Sight Window(float x, float y) => new Sight { line = y + 3.85f, zoom = 1.4f, eye = .15f, dot = true, a0 = new Vector4(x - .9f, x + 4.4f, y + 3.85f, 1.25f), a1 = new Vector4(1.5f, 0, 0, 0) };
        /// <summary>Трубка увеличителя перед коллиматором убирается: сквозь неё всё равно не видно.</summary>
        Sight Without(float x0, float x1, float y, float r) { b0 = new Vector4(x0, x1, y, r); b1 = new Vector4(0, 1, 0, 0); return this; }
        /// <summary>x, y, len и bell такие же, как у прицела в модели. Глаз стоит так, чтобы линза заняла на экране SIZE.</summary>
        static Sight Scope(float zoom, float x, float y, float len, float bell) { float r = bell * .78f, end = x - len / 2 - .1f; return new Sight { line = y, zoom = zoom, scope = true, rear = end, lens = r, eye = r * Hands.GS / (SIZE * Mathf.Tan(Hands.ADS * Mathf.Deg2Rad / 2)) - end * Hands.GS }; }
        /// <summary>Запасная мушка на трубе прицела стояла бы прямо перед глазом.</summary>
        Sight Bare(float x0, float x1, float y, float h, float w) { b0 = new Vector4(x0, x1, y, w); b1 = new Vector4(h, 0, 0, 0); return this; }

        public static Sight Of(string b, int t)
        {
            switch (b)
            {
                case "ak74": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(10, 4.2f) : t == 4 ? Window(12, 4.2f) : Scope(2.6f, 9, 7.6f, 21, 2.5f);
                case "aks74u": { var s = Iron(4.5f).Notch(22.4f, 23.6f, 3.95f, .42f); s.post = new Vector3(41.8f, 3, 4.45f); return s; }
                case "m4": return t == 2 ? Iron(6.25f).Notch(2.5f, 12.5f, 5.3f, .45f).Rim(1.15f) : t == 3 ? Tube(9, 4.4f) : t == 4 ? Window(12, 4.4f) : Scope(2.6f, 9, 8.2f, 20, 2.4f).Bare(-.2f, 4.2f, 11.2f, .85f, 1.2f);
                case "mp5": return t == 2 ? Iron(5.6f) : t == 3 ? Tube(13, 3.8f) : t == 4 ? Window(14, 3.8f) : Window(17, 3.8f).Without(3, 10.4f, 6.4f, 1.8f);
                case "vityaz": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(11, 4.1f) : t == 4 ? Window(11, 4.1f) : Window(15, 4.1f).Without(.6f, 8.4f, 6.8f, 1.8f);
                case "saiga": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(10, 4.1f) : Window(12, 4.1f);
                case "ppsh": return Iron(5.02f);
                case "sks": { var s = Iron(4.45f, 1.9f); s.post = new Vector3(72.5f, 2, 4.4f); return s; }
                case "sv98": return Scope(3.2f + t * .7f, 11, 7, t == 2 ? 26 : t == 5 ? 34 : 30, t == 5 ? 3.3f : 2.8f);
                case "mr133": return Iron(3.5f, 1.2f);
                case "pm": return Iron(3.48f, 1.2f, .5f);
                case "glock": return t < 3 ? Iron(4.02f, 1.2f, .5f).Notch(-.8f, .8f, 3.55f, .32f) : new Sight { line = 5.45f, zoom = 1.25f, eye = .48f, dot = true, a0 = new Vector4(.8f, 5, 5.45f, .85f), a1 = new Vector4(.95f, 0, 0, 0) };
                default: return Iron(4);
            }
        }
        /// <summary>Закрывает прорезь сверху: получается диоптр.</summary>
        Sight Rim(float half) { a0.z += half - a1.x; a1.x = half; return this; }
    }

    public sealed class Hands : Rig
    {
        /// <summary>Масштаб моделей оружия и угол обзора рук при прицеливании.</summary>
        public const float GS = .0105f, ADS = 40; const float L1 = .3f, L2 = .25f, FOV = 50, TAU = Mathf.PI * 2; public const int LAYER = 11; static readonly Vector4 NONE = new Vector4(1, 0, 0, 0);
        readonly Node gun, body, mag, post, item, glass, cup; readonly Material lensMat; readonly Node[] uarm = new Node[2], farm = new Node[2], hand = new Node[2]; readonly Material gunMat, magMat; readonly Camera cam; readonly Dictionary<string, Mesh> goods = new Dictionary<string, Mesh>();
        string dress = "", gunKey = ""; public Sight sight; public ItemDef def; float raise, sprint, push, use, reload, climb, plant, time, kx, kv, kr, kw, bobbed, air; Vector2 sway; double lastYaw, lastPitch;
        /// <summary>Насколько оружие у глаз: 0 от бедра, 1 прицел на оси взгляда.</summary>
        public float ads { get; private set; }

        public Hands(Lib lib, Camera cam) : base(lib, Lib.New("Hand"), cam.transform, "Руки", 1)
        {
            this.cam = cam; root.localRotation = SIDE; gunMat = Lib.New("Hand"); magMat = Lib.New("Hand"); foreach (var m in new[] { mat, gunMat, magMat }) { m.SetVector("_H0", NONE); m.SetVector("_H2", NONE); }
            for (int i = 0; i < 2; i++) { uarm[i] = new Node("uarm" + i, root, mat); farm[i] = new Node("farm" + i, root, mat); hand[i] = new Node("hand" + i, root, mat); uarm[i].t.localScale = farm[i].t.localScale = new Vector3(.8f, 1, .8f); }
            gun = new Node("Оружие", root); body = new Node("Модель", gun.t, gunMat); post = new Node("Мушка", gun.t, mat); mag = new Node("Магазин", root, magMat); item = new Node("Предмет", root, mat); body.t.localScale = mag.t.localScale = post.t.localScale = Vector3.one * GS;
            lensMat = Lib.New("Lens"); glass = new Node("Линза", gun.t, lensMat); cup = new Node("Наглазник", gun.t, mat); glass.t.localScale = cup.t.localScale = Vector3.one * GS; glass.mr.enabled = cup.mr.enabled = false;
            all = new[] { gun, body, post, mag, item, glass, cup }.Concat(uarm).Concat(farm).Concat(hand).ToArray(); foreach (var n in all) { n.t.gameObject.layer = LAYER; if (n.mr) n.mr.shadowCastingMode = ShadowCastingMode.Off; }
            // Отверстие второго слота у магазина работает наоборот: видно только то, что внутри
            magMat.SetFloat("_Paint", 1);
        }
        /* ---------- Кисти ---------- */
        /// <summary>Кисть в перчатке или без. hold: ладонь снизу держит цевьё; иначе пальцы обхватывают рукоять. left отражает её. Начало координат в точке хвата, x вперёд.</summary>
        static Mesh Palm(bool hold, bool left, Color32 c, Color32 m)
        {
            var s = new VMesh(); float z = left && !hold ? -1 : 1; Color32 K(float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255); Vector3 V(float x, float y, float w) => new Vector3(x, y, w * z);
            void Seg(Vector3 a, Vector3 b, float w, float h, float k = 1) { var d = b - a; s.Box((a + b) / 2, new Vector3(w, h, d.magnitude), K(k), m, Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > .9f ? Vector3.right : Vector3.up)); } void Cube(float x, float y, float w, float a, float b, float d, float k = 1, float tilt = 0) => s.Box(V(x, y, w), new Vector3(a, b, d), K(k), m, Quaternion.AngleAxis(tilt, Vector3.forward));
            if (hold)
            {
                Cube(0, -.016f, 0, .084f, .028f, .064f); Cube(-.004f, -.033f, -.002f, .06f, .014f, .046f, .92f); for (int i = 0; i < 4; i++) { float x = .032f - i * .0218f, h = i == 3 ? .8f : 1, k = i % 2 == 0 ? 1 : .94f; Cube(x, .004f * h, .036f, .0195f, .044f * h, .017f, k); Cube(x, .029f * h, .027f, .0185f, .017f, .026f, k * .95f); }
                Seg(V(-.022f, -.012f, -.034f), V(.012f, .012f, -.039f), .023f, .025f); Seg(V(.012f, .012f, -.039f), V(.04f, .019f, -.036f), .02f, .021f, .95f); Seg(V(-.026f, -.02f, -.004f), V(-.074f, -.052f, -.022f), .056f, .044f, .96f);
            }
            else
            {
                Cube(-.03f, -.004f, .013f, .032f, .088f, .05f, 1, 10); Cube(-.004f, -.004f, .031f, .06f, .082f, .02f, .98f, 10);
                for (int i = 0; i < 3; i++) { float y = .016f - i * .0238f, x = -i * .004f, k = i == 1 ? .94f : 1; Cube(.031f + x, y, .029f, .024f, .0215f, .019f, k); Cube(.038f + x, y, .006f, .019f, .021f, .05f, k); Cube(.014f + x, y, -.023f, .04f, .0205f, .017f, k * .95f); }
                Seg(V(.016f, .041f, .031f), V(.052f, .046f, .024f), .019f, .02f); Seg(V(.052f, .046f, .024f), V(.074f, .041f, .008f), .017f, .018f, .95f); Seg(V(-.034f, .036f, .004f), V(-.004f, .048f, -.022f), .023f, .024f); Seg(V(-.004f, .048f, -.022f), V(.028f, .042f, -.027f), .019f, .02f, .95f);
                Seg(V(-.03f, -.006f, .016f), V(-.08f, -.033f, .026f), .054f, .05f, .96f);
            }
            return s.Build(hold ? "Ладонь" : "Кисть");
        }
        /// <summary>Кулак на рукояти ножа. Рукоять идёт вдоль x лезвием вперёд, режущая кромка внизу: пальцы обхватывают её снизу, большой ложится сверху.</summary>
        static Mesh Fist(bool left, Color32 c, Color32 m)
        {
            var s = new VMesh(); float z = left ? -1 : 1; Color32 K(float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255); Vector3 V(float x, float y, float w) => new Vector3(x, y, w * z);
            void Seg(Vector3 a, Vector3 b, float w, float h, float k = 1) { var d = b - a; s.Box((a + b) / 2, new Vector3(w, h, d.magnitude), K(k), m, Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > .9f ? Vector3.right : Vector3.up)); } void Cube(float x, float y, float w, float a, float b, float d, float k = 1) => s.Box(V(x, y, w), new Vector3(a, b, d), K(k), m);
            Cube(-.002f, .009f, .03f, .088f, .06f, .026f); Cube(-.02f, .032f, .02f, .05f, .022f, .034f, .97f);
            for (int i = 0; i < 4; i++) { float x = .032f - i * .0216f, r = i == 3 ? .9f : 1, k = i % 2 == 0 ? 1 : .94f; Cube(x, -.022f * r, .026f, .0198f, .03f, .025f, k); Cube(x, -.029f * r, .001f, .0194f, .019f, .046f, k); Cube(x, -.009f * r, -.021f, .019f, .034f, .017f, k * .95f); }
            Seg(V(-.018f, .033f, .024f), V(.02f, .031f, .004f), .025f, .024f); Seg(V(.02f, .031f, .004f), V(.037f, .015f, -.022f), .021f, .02f, .95f); Seg(V(-.016f, .016f, .028f), V(-.076f, .052f, .032f), .05f, .054f, .96f); return s.Build("Кулак");
        }
        /// <summary>Раскрытая ладонь, которой опираются о край. Пальцы вперёд, ладонь вниз.</summary>
        static Mesh Flat(Color32 c, Color32 m)
        {
            var s = new VMesh(); Color32 K(float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255); s.Box(new Vector3(-.004f, .015f, 0), new Vector3(.088f, .028f, .084f), K(1), m);
            for (int i = 0; i < 4; i++) { float z = .031f - i * .0208f, l = i == 0 ? .05f : i == 3 ? .044f : .056f, k = i % 2 == 0 ? 1 : .94f; s.Box(new Vector3(.038f + l * .28f, .016f, z), new Vector3(l * .56f, .021f, .0186f), K(k), m, Quaternion.AngleAxis(-6, Vector3.forward)); s.Box(new Vector3(.038f + l * .76f, .009f, z), new Vector3(l * .5f, .018f, .0176f), K(k * .95f), m, Quaternion.AngleAxis(-24, Vector3.forward)); }
            s.Box(new Vector3(.012f, .01f, .054f), new Vector3(.052f, .021f, .021f), K(.96f), m, Quaternion.AngleAxis(-34, Vector3.up)); s.Box(new Vector3(-.058f, .026f, 0), new Vector3(.05f, .044f, .056f), K(.96f), m, Quaternion.AngleAxis(-22, Vector3.forward)); return s.Build("Опора");
        }
        static readonly Vector3 GRIP = new Vector3(-.072f, -.029f, .025f), HOLD = new Vector3(-.066f, -.047f, -.02f), HILT = new Vector3(-.076f, .052f, .032f), REST = new Vector3(-.074f, .034f, 0); Mesh fistR, fistL, palmL, hiltR, hiltL, flatL;

        /* ---------- Нож ---------- */
        /// <summary>Поза руки с ножом в момент t: p место кулака, b куда смотрит лезвие, e куда смотрит режущая кромка.</summary>
        struct Cut
        {
            public float t; public Vector3 p, b, e;
            public Cut(float t, float px, float py, float pz, float bx, float by, float bz, float ex, float ey, float ez) { this.t = t; p = new Vector3(px, py, pz); b = new Vector3(bx, by, bz); e = new Vector3(ex, ey, ez); }
            public static Cut Mix(Cut a, Cut c, float k) => new Cut { t = a.t, p = Vector3.Lerp(a.p, c.p, k), b = Vector3.Lerp(a.b.normalized, c.b.normalized, k), e = Vector3.Lerp(a.e.normalized, c.e.normalized, k) };
            /// <summary>Поворот, при котором ось x смотрит вдоль лезвия, а кромка направлена к e.</summary>
            public Quaternion Turn { get { var x = b.normalized; var y = -(e - x * Vector3.Dot(e, x)).normalized; return Quaternion.LookRotation(Vector3.Cross(x, y), y); } }
        }
        static readonly Cut IDLE = new Cut(0, .44f, -.155f, .175f, .56f, .7f, -.45f, .55f, -.15f, -.82f), RUN = new Cut(0, .41f, -.17f, .2f, .62f, .74f, -.26f, .66f, -.55f, -.5f);
        /// <summary>Удар справа налево, обратный слева направо, укол. Клинок проходит через середину экрана на Room.STRIKE.</summary>
        static readonly Cut[][] CUTS =
        {
            new[] { new Cut(.045f, .41f, -.07f, .27f, .34f, .8f, .5f, .55f, -.25f, -.8f), new Cut(.09f, .5f, -.06f, .1f, .78f, .6f, .14f, .1f, -.25f, -.96f), new Cut(.13f, .5f, -.1f, -.06f, .8f, .24f, -.55f, -.45f, -.25f, -.85f), new Cut(.19f, .43f, -.155f, -.2f, .46f, .02f, -.88f, -.8f, -.4f, -.4f), new Cut(.31f, .41f, -.17f, -.14f, .5f, .4f, -.76f, -.1f, -.95f, -.25f), new Cut(.6f, 0, 0, 0, 0, 0, 0, 0, 0, 0) },
            new[] { new Cut(.045f, .39f, -.13f, -.19f, .36f, .22f, -.9f, .7f, -.65f, .3f), new Cut(.09f, .5f, -.1f, -.02f, .86f, .42f, -.28f, .25f, -.45f, .86f), new Cut(.13f, .49f, -.085f, .15f, .8f, .46f, .4f, -.3f, -.35f, .88f), new Cut(.19f, .42f, -.1f, .27f, .44f, .58f, .7f, -.6f, -.45f, .6f), new Cut(.31f, .42f, -.145f, .235f, .46f, .74f, .46f, .3f, -.75f, .5f), new Cut(.58f, 0, 0, 0, 0, 0, 0, 0, 0, 0) },
            new[] { new Cut(.045f, .34f, -.16f, .21f, .86f, .42f, -.3f, .3f, -.75f, -.6f), new Cut(.09f, .5f, -.13f, .13f, .9f, .36f, -.27f, .3f, -.8f, -.5f), new Cut(.13f, .62f, -.115f, .1f, .92f, .32f, -.25f, .28f, -.8f, -.5f), new Cut(.19f, .6f, -.12f, .105f, .91f, .33f, -.26f, .28f, -.8f, -.5f), new Cut(.33f, .46f, -.15f, .15f, .76f, .52f, -.38f, .42f, -.55f, -.72f), new Cut(.54f, 0, 0, 0, 0, 0, 0, 0, 0, 0) },
        };
        Cut knifeAt = IDLE, knifeFrom = IDLE; int swing = -1; float swingT = 9; double melee = 9;
        /// <summary>Каким будет следующий удар: 0 справа налево, 1 обратный, 2 укол. Событие об ударе приходит раньше, чем рука двинется.</summary>
        public int NextSwing => melee > 1.1 ? 0 : (swing + 1) % CUTS.Length;
        /// <summary>Ведёт нож по ключевым позам без остановок в них. Новый удар начинается с той позы, в которой застал руку.</summary>
        Cut Knife(double meleeT, float dt)
        {
            if (meleeT < melee) { swing = NextSwing; knifeFrom = knifeAt; swingT = (float)meleeT; } else swingT += dt; melee = meleeT;
            if (swing < 0 || swingT >= CUTS[swing][CUTS[swing].Length - 1].t) return knifeAt = IDLE;
            var k = CUTS[swing]; int n = k.Length; Cut At(int i) => i < 0 ? knifeFrom : i >= n - 1 ? new Cut { t = k[n - 1].t, p = IDLE.p, b = IDLE.b, e = IDLE.e } : k[i]; int a = -1; while (swingT > k[a + 1].t) a++;
            var c0 = At(a - 1); var c1 = At(a); var c2 = At(a + 1); var c3 = At(a + 2); float t1 = a < 0 ? 0 : c1.t, t0 = a < 1 ? 0 : c0.t, h = c2.t - t1, u = (swingT - t1) / h, u2 = u * u, u3 = u2 * u; bool first = a < 0, last = a + 2 >= n;
            Vector3 S(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3) { var m1 = first ? Vector3.zero : (v2 - v0) / (c2.t - t0); var m2 = last ? Vector3.zero : (v3 - v1) / (c3.t - t1); return v1 * (2 * u3 - 3 * u2 + 1) + m1 * (h * (u3 - 2 * u2 + u)) + v2 * (3 * u2 - 2 * u3) + m2 * (h * (u3 - u2)); }
            return knifeAt = new Cut { p = S(c0.p, c1.p, c2.p, c3.p), b = S(c0.b.normalized, c1.b.normalized, c2.b.normalized, c3.b.normalized), e = S(c0.e.normalized, c1.e.normalized, c2.e.normalized, c3.e.normalized) };
        }
        static readonly Quaternion SIDE = Quaternion.Euler(0, -90, 0); Quaternion face = Quaternion.identity;
        /// <summary>Куда смотрит туловище. Пока голова повёрнута, руки остаются при нём, а камера уходит в сторону.</summary>
        public void Face(Quaternion body, bool turned) { face = body; if (turned) root.rotation = body * SIDE; else root.localRotation = SIDE; }
        public void Dim(float v) { foreach (var m in new[] { mat, gunMat, magMat }) m.SetFloat("_Dim", v); }
        public void Drop() { UnityEngine.Object.Destroy(lensMat); UnityEngine.Object.Destroy(gunMat); UnityEngine.Object.Destroy(magMat); UnityEngine.Object.Destroy(mat); Destroy(); }
        static void Wide(Node n) { if (n.mr && n.mf.sharedMesh) n.mr.localBounds = new Bounds(Vector3.zero, Vector3.one * 400); }

        void Dress(Player p)
        {
            var q = p.p.equip; var a = q["armor"]?.d; string k = a != null ? $"{a.@base}|{a.tier}|0" : "bare|1|0"; if (dress != k) { dress = k; for (int i = 0; i < 2; i++) foreach (var (n, m) in new[] { (uarm[i], "uarm"), (farm[i], "farm") }) { n.mf.sharedMesh = lib.actors.Get(k + "|" + m + i); Wide(n); }
                var (c, mm) = lib.actors.Tint(k + "|hand1"); foreach (var o in new[] { fistR, fistL, palmL, hiltR, hiltL, flatL }) if (o) UnityEngine.Object.Destroy(o); fistR = Palm(false, false, c, mm); fistL = Palm(false, true, c, mm); palmL = Palm(true, true, c, mm); hiltR = Fist(false, c, mm); hiltL = Fist(true, c, mm); flatL = Flat(c, mm); }
            def = q[p.active]?.d; k = def != null ? def.@base + "|" + def.tier : ""; if (gunKey == k) return; gunKey = k; raise = 1; body.mr.enabled = def != null; post.mr.enabled = false; mag.mr.enabled = false; meta = null; if (def == null) return;
            var mesh = lib.actors.Get("gun|" + k); body.mf.sharedMesh = mag.mf.sharedMesh = mesh; Wide(body); Wide(mag); meta = new GunMeta(lib.actors.meta["guns"][k]); body.pos = new Vector3(-meta.grip.x * GS, -meta.grip.y * GS, 0); sight = Sight.Of(def.@base, def.tier);
            gunMat.SetVector("_H0", sight.a0 == default ? NONE : sight.a0); gunMat.SetVector("_H1", sight.a1); gunMat.SetVector("_H2", sight.b0 == default ? NONE : sight.b0); gunMat.SetVector("_H3", sight.b1);
            glass.mr.enabled = cup.mr.enabled = sight.scope; if (sight.scope) { glass.mf.sharedMesh = Disc(sight.rear, sight.line, sight.lens); cup.mf.sharedMesh = Cup(sight.rear, sight.line, sight.lens); glass.pos = cup.pos = body.pos; Wide(glass); Wide(cup); }
            if (sight.post is Vector3 u) { var s = new VMesh(); s.Bar(new Vector3(u.x, u.y, 0), new Vector3(u.x, u.z, 0), .2f, V3.Hex("#26282b"), VMesh.Mat(.5f, .7f), 6); post.mf.sharedMesh = s.Build("Мушка"); post.pos = body.pos; post.mr.enabled = true; Wide(post); }
        }
        readonly Dictionary<string, Mesh> eyes = new Dictionary<string, Mesh>();
        /// <summary>Круг линзы. В uv лежит место на ней: x вправо, y вверх, единица на краю.</summary>
        Mesh Disc(float x, float y, float r)
        {
            string k = $"d{x}|{y}|{r}"; if (eyes.TryGetValue(k, out var m)) return m; const int N = 64; var v = new Vector3[N + 1]; var q = new Vector2[N + 1]; var ix = new int[N * 3]; v[0] = new Vector3(x, y, 0);
            for (int i = 0; i < N; i++) { float a = i * TAU / N; q[i + 1] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); v[i + 1] = new Vector3(x, y + q[i + 1].y * r, -q[i + 1].x * r); ix[i * 3] = 0; ix[i * 3 + 1] = i + 1; ix[i * 3 + 2] = (i + 1) % N + 1; }
            m = new Mesh { name = "Линза", vertices = v, uv = q, triangles = ix }; m.RecalculateBounds(); return eyes[k] = m;
        }
        /// <summary>Резиновый наглазник вокруг линзы.</summary>
        Mesh Cup(float x, float y, float r)
        {
            string k = $"c{x}|{y}|{r}"; if (eyes.TryGetValue(k, out var m)) return m; var s = new VMesh(); Color32 c = V3.Hex("#17181a"), d = V3.Hex("#0b0c0d"), g = VMesh.Mat(.82f); void Ring(float x0, float r0, float x1, float r1, Color32 col) => s.Ring(x + x0, r0 * r, x + x1, r1 * r, y, col, g);
            Ring(-.35f, 1.03f, 0, .995f, d); Ring(-.42f, 1.06f, -.35f, 1.03f, c); Ring(-.42f, 1.06f, -.3f, 1.1f, c); Ring(-.3f, 1.1f, 1.4f, 1.13f, c); Ring(1.4f, 1.13f, 1.5f, 1.15f, c); Ring(1.5f, 1.15f, 2.3f, 1.15f, c); Ring(2.3f, 1.15f, 2.5f, 1.09f, c); return eyes[k] = s.Build("Наглазник");
        }
        /// <summary>Коробка, в которой лежит отъёмный магазин модели. Пусто, если магазин не снимается.</summary>
        static (Vector4 a, Vector4 b)? Magazine(string b, int t)
        {
            float x0, x1, top; switch (b) { case "ak74": case "aks74u": case "saiga": (x0, x1, top) = (11.5f, 33.5f, -5.2f); break; case "vityaz": (x0, x1, top) = (14, 27, -8.1f); break; case "m4": (x0, x1, top) = (15, 33, -8.7f); break; case "mp5": (x0, x1, top) = (16.4f, 32, -5.8f); break; case "ppsh": (x0, x1, top) = (16, 28, -6.5f); break; case "sv98": (x0, x1, top) = (12.8f, 21.5f, -5.6f); break; default: return null; }
            return (new Vector4(x0, x1, top - 20, 9), new Vector4(20, 0, 0, 0));
        }
        public static readonly string[] DRINKS = { "coffee", "kvass", "tarhun", "tea", "vodka" };
        Mesh Good(string cat)
        {
            if (goods.TryGetValue(cat, out var m)) return m; var s = new VMesh(); Color32 tin = VMesh.Mat(.35f, .7f), dull = VMesh.Mat(.8f);
            if (cat == "bandage") { var c = V3.Hex("#d6d1c0"); s.Bar(new Vector3(0, 0, -.036f), new Vector3(0, 0, .036f), .034f, c, dull, 14); for (int i = 0; i < 3; i++) s.Bar(new Vector3(0, 0, -.024f + i * .024f), new Vector3(0, 0, -.021f + i * .024f), .0348f, V3.Hex("#b9b3a0"), dull, 14); s.Bar(new Vector3(0, 0, -.0365f), new Vector3(0, 0, .0365f), .011f, V3.Hex("#8f8a7a"), dull, 10); s.Box(new Vector3(.012f, -.052f, 0), new Vector3(.003f, .06f, .07f), c, dull, Quaternion.Euler(0, 0, 12)); }
            else if (cat == "med") { s.Box(Vector3.zero, new Vector3(.05f, .1f, .15f), V3.Hex("#c9c6b6"), dull); s.Box(new Vector3(-.026f, 0, 0), new Vector3(.004f, .06f, .02f), V3.Hex("#a3291f"), dull); s.Box(new Vector3(-.026f, 0, 0), new Vector3(.004f, .02f, .06f), V3.Hex("#a3291f"), dull); s.Box(new Vector3(0, .052f, 0), new Vector3(.03f, .006f, .05f), V3.Hex("#4a4a44"), dull); }
            else if (cat == "drink") { s.Bar(new Vector3(0, -.09f, 0), new Vector3(0, .05f, 0), .034f, V3.Hex("#3f5a3a"), VMesh.Mat(.15f), 12); s.Bar(new Vector3(0, .05f, 0), new Vector3(0, .09f, 0), .034f, V3.Hex("#3f5a3a"), VMesh.Mat(.15f), 12, .013f); s.Bar(new Vector3(0, .09f, 0), new Vector3(0, .13f, 0), .013f, V3.Hex("#8a8a80"), tin, 10); s.Bar(new Vector3(0, -.05f, 0), new Vector3(0, .02f, 0), .0348f, V3.Hex("#b8ae8c"), dull, 12); }
            else { s.Bar(new Vector3(0, -.05f, 0), new Vector3(0, .05f, 0), .042f, V3.Hex("#8f9390"), tin, 14); s.Bar(new Vector3(0, -.036f, 0), new Vector3(0, .036f, 0), .0428f, V3.Hex("#7a5a34"), dull, 14); s.Bar(new Vector3(0, .049f, 0), new Vector3(0, .051f, 0), .038f, V3.Hex("#6a4a30"), dull, 14, 0); }
            return goods[cat] = s.Build("Расходник");
        }

        /* ---------- Анимация ---------- */
        /// <summary>Рывок оружия от выстрела.</summary>
        public void Kick(string cls) { float k = cls == "shotgun" ? 1.9f : cls == "sniper" ? 2.1f : cls == "pistol" ? 1.25f : cls == "smg" ? .6f : .85f; kv -= k * 1.1f; kw += k * (cls == "pistol" ? 5.5f : 2.6f); }
        public override void Update(float dt, in Pose s) { }
        /// <summary>stride: ход шага, look: взгляд игрока, ahead: сколько места перед глазами, bob: сила покачивания из настроек.</summary>
        public void Update(float dt, Player me, double al, float stride, double yaw, double pitch, float ahead, float bob, bool bar)
        {
            time += dt; Dress(me); bool show = !me.dead; if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show); if (!show) { ads = 0; return; }
            float K(float v) => 1 - Mathf.Exp(-dt * v); ads = (float)U.Lerp(me.pads, me.ads, al); float aim = ads * ads * (3 - 2 * ads), go = Mathf.Clamp01((float)me.speed / 4.2f); bool rl = me.reload != null, us = me.use != null, knife = meta != null && meta.knife, ps = meta != null && meta.pistol;
            raise = Mathf.Max(0, raise - dt * 2.8f); sprint += ((me.sprint ? 1 : 0) - sprint) * K(9); reload += ((rl ? 1 : 0) - reload) * K(10); use += ((us ? 1 : 0) - use) * K(9); climb += ((me.climb != null ? 1 : 0) - climb) * K(me.climb != null ? 16 : 9); air += ((me.air ? Mathf.Clamp((float)me.vz * .012f, -.05f, .05f) : 0) - air) * K(8);
            // Оружие отстаёт от взгляда и догоняет его
            float ry0 = Mathf.Clamp((float)U.AngDiff(lastYaw, yaw), -.2f, .2f), rp0 = Mathf.Clamp((float)(pitch - lastPitch), -.2f, .2f); lastYaw = yaw; lastPitch = pitch; sway = Vector2.ClampMagnitude(sway + new Vector2(ry0, rp0) * .55f, .09f) * Mathf.Exp(-dt * 9);
            // Отдача: пружина толкает оружие назад и задирает ствол
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f) { float h = Mathf.Min(left, .008f); kv += (-kx * 420 - kv * 26) * h; kx += kv * h; kw += (-kr * 380 - kw * 24) * h; kr += kw * h; }

            float f = stride, amp = go * bob * (1 - aim * .86f) * (me.air ? .2f : 1) * Lerp(1, .6f, (float)me.crouch), run = Mathf.Lerp(1, 2.1f, sprint); bobbed = Mathf.Sin(f * TAU); float bx = bobbed * .011f * amp * run, by = -Mathf.Abs(Mathf.Cos(f * TAU)) * .013f * amp * run, br = Mathf.Sin(time * 1.5f) * .0022f * (1 - aim * .7f);
            var P = ps ? new Vector3(.44f, -.165f, .105f) : new Vector3(.3f, -.2f, .125f); float rx = 0, ry = ps ? .015f : .03f, rz = .02f; float pump = bobbed * .055f * sprint * Mathf.Max(.3f, bob); var cut = IDLE;
            if (knife) { cut = Cut.Mix(Knife(me.meleeT, dt), RUN, sprint * Mathf.Clamp01((swingT - .2f) / .25f)); P = cut.p + new Vector3(pump, Mathf.Abs(pump) * .35f, -pump * .3f); rx = ry = rz = 0; rz += pump * 1.6f; } else { melee = me.meleeT; swingT = 9; } if (meta != null && def.cls == "sniper") P += new Vector3(-.02f, -.015f, 0); if (bar && !knife) { P += new Vector3(-.03f, -.05f, 0); rz -= .35f; ry += .35f; }
            // Прицеливание: линия целик-мушка ложится точно на ось взгляда
            if (meta != null && aim > 0) { var A = new Vector3(meta.grip.x * GS + sight.eye, -(sight.line - meta.grip.y) * GS, 0); P = Vector3.Lerp(P, A, aim); rx *= 1 - aim; ry *= 1 - aim; rz *= 1 - aim; }
            float free = 1 - aim; P += new Vector3(0, by + br + air, bx); P.z -= sway.x * Lerp(.5f, .1f, aim); P.y -= sway.y * Lerp(.4f, .08f, aim); ry += sway.x * Lerp(1.1f, .12f, aim); rz -= sway.y * Lerp(.9f, .1f, aim); rx += sway.x * .8f * free + (float)me.lean * -.25f;
            P.x += Mathf.Max(-.09f, kx) * Lerp(1, sight.scope ? .2f : .55f, aim); rz += kr * Lerp(1, .16f, aim); P.y += kr * .02f * free;
            // Бег: длинное оружие прижато наискось, пистолет опущен
            if (sprint > .01f && !knife) { var R = ps ? new Vector3(.42f, -.18f, .13f) : new Vector3(.3f, -.18f, .1f); P = Vector3.Lerp(P, R + new Vector3(0, by * 1.4f, bx * 1.8f), sprint); ry = Lerp(ry, ps ? .1f : .72f + bobbed * .05f, sprint); rz = Lerp(rz, ps ? -.38f : -.14f, sprint); rx = Lerp(rx, ps ? 0 : -.25f, sprint); }

            // Перелезает: правая рука с оружием поджата, левая опирается о край
            if (climb > .01f) { P += (knife ? new Vector3(-.05f, -.05f, .05f) : new Vector3(-.05f, -.1f, .05f)) * climb; if (!knife) { rz += (ps ? .7f : .45f) * climb; ry += .3f * climb; } rx -= .25f * climb; }
            float len = meta?.muzzle is Vector3 mz ? P.x + (mz.x - meta.grip.x) * GS : .5f; push += ((aim > .5f ? 0 : Mathf.Clamp01((len + .04f - ahead) / .45f)) - push) * K(10); if (push > .01f && !knife) { rz += push * .75f; P.x -= push * .1f; P.y -= push * .07f; }
            float drop = Mathf.Max(raise * raise * 1.1f, use); P.y -= drop * .34f; rz -= drop * .7f;

            /* ---------- Перезарядка ---------- */
            float rt = rl ? Mathf.Clamp01((float)(me.reload.t / me.reload.total)) : 0, off = 0, bolt = 0; var box = meta != null && def.cat == "weapon" ? Magazine(def.@base, def.tier) : null; bool shells = def != null && (def.@base == "mr133" || def.@base == "sks");
            if (reload > .01f) { rx += reload * (ps ? -.35f : -.38f); rz += reload * (ps ? .35f : .24f); P.y -= reload * (ps ? -.015f : .02f); P.x -= reload * .02f; if (rl) { off = shells ? .5f - .5f * Mathf.Cos(rt * TAU * 4) : Smooth(.14f, .36f, rt) - Smooth(.46f, .7f, rt); bolt = ps ? 0 : Smooth(.76f, .84f, rt) - Smooth(.9f, .96f, rt); if (rt > .69f && rt < .76f) P.y += .012f * reload; } }
            bool away = box != null && rl && rt > .15f && rt < .7f; if (box is (Vector4 ma, Vector4 mb)) { if (sight.b0 == default) { gunMat.SetVector("_H2", away ? ma : NONE); gunMat.SetVector("_H3", mb); } else if (away) { gunMat.SetVector("_H2", ma); gunMat.SetVector("_H3", mb); } else { gunMat.SetVector("_H2", sight.b0); gunMat.SetVector("_H3", sight.b1); } mag.mr.enabled = away && off < .97f; magMat.SetVector("_H2", ma); magMat.SetVector("_H3", mb); }

            var q = Euler(new Vector3(rx, ry, rz)); if (knife) q *= cut.Turn; gun.pos = P; gun.Turn(q); Vector3 To(Vector2 p, float z = 0) => P + q * new Vector3((p.x - meta.grip.x) * GS, (p.y - meta.grip.y) * GS, z);

            /* ---------- Кисти ---------- */
            var Rr = new Vector3(.34f, -.34f, .2f); var Ll = new Vector3(.34f, -.36f, -.18f); var down = new Vector3(.12f, -.52f, -.16f); bool hold = meta != null && !ps && !knife; Quaternion Rq = meta != null ? q : Quaternion.identity, Lq = meta != null && !knife ? q : Quaternion.identity;
            if (meta != null) Rr = To(meta.grip);
            if (knife)
            { // свободная рука согнута перед грудью, на ударе уходит назад, на бегу качается навстречу правой
                float wind = swingT < .3f ? Mathf.Sin(swingT / .3f * Mathf.PI) : 0; Ll = new Vector3(.41f, -.205f + by * .8f, -.2f + bx) + new Vector3(-.06f, -.05f, -.03f) * wind - new Vector3(pump, -Mathf.Abs(pump) * .35f, pump * .3f) + new Vector3(0, .03f, 0) * sprint;
                Lq = new Cut(0, 0, 0, 0, .3f, .85f, .42f, .85f, -.35f, .3f).Turn;
            }
            else if (meta != null)
            {
                Ll = ps ? To(meta.grip) + q * new Vector3(.01f, -.014f, -.01f) : To(meta.fore) + q * new Vector3(0, -.004f, 0); if (ps && sprint > .01f) Ll = Vector3.Lerp(Ll, new Vector3(.34f, -.3f + bx * 2, -.18f), sprint);
                if (reload > .01f)
                {
                    var at = To(ps ? new Vector2(meta.grip.x, meta.grip.y - 6) : shells ? new Vector2(def.@base == "sks" ? 14 : 12, -3) : meta.mag) + q * new Vector3(0, ps ? -.02f : 0, -.02f); var h = Vector3.Lerp(at, down, off);
                    if (bolt > 0 || rt > .76f && !ps && !shells) { var b0 = To(new Vector2(17, 2.5f)) + q * new Vector3(0, .02f, -.03f); h = Vector3.Lerp(Vector3.Lerp(at, b0, Smooth(.7f, .78f, rt)) + q * new Vector3(-.07f * bolt, 0, 0), Ll, Smooth(.93f, 1, rt)); }
                    Ll = Vector3.Lerp(Ll, h, reload); Lq = Quaternion.Slerp(Lq, Quaternion.identity, off * reload);
                }
            }
            if (mag.mr.enabled) { mag.pos = P + q * body.pos + (Vector3.Lerp(Vector3.zero, down - To(meta.mag), off)); mag.Turn(q); }

            /* ---------- Еда и аптечка ---------- */
            item.mr.enabled = us && use > .3f; if (use > .01f)
            {
                string cat = us ? Data.items[me.use.id].cat : null; if (cat != null) { item.mf.sharedMesh = Good(cat == "med" ? me.use.id == "med_1" ? "bandage" : "med" : cat = Array.IndexOf(DRINKS, me.use.id) >= 0 ? "drink" : "food"); item.t.localScale = Vector3.one * .82f; Wide(item); } float t = us ? (float)(me.use.t / me.use.total) : 1, up = cat == "med" ? 0 : Smooth(.2f, .45f, t) - Smooth(.8f, 1, t), rub = Mathf.Sin(time * 9) * .012f;
                var h = Vector3.Lerp(new Vector3(.46f, -.2f, .07f), new Vector3(.27f, -.13f, .03f), up); h.y -= (1 - use) * .3f; item.pos = h + new Vector3(.02f, .045f, -.02f); item.rot = new Vector3(0, .3f, up * (cat == "drink" ? 1.25f : .6f)); Rr = Vector3.Lerp(Rr, h, use); Ll = Vector3.Lerp(Ll, cat == "med" ? h + new Vector3(.01f + rub, .05f + rub, -.13f) : new Vector3(.3f, -.34f, -.16f), use); Rq = Quaternion.Slerp(Rq, Quaternion.identity, use); Lq = Quaternion.Slerp(Lq, Quaternion.identity, use); if (use > .5f) hold = false;
            }
            // Ладонь ложится на край препятствия и остаётся на нём, пока край не уйдёт за спину
            bool lay = false; if (me.climb is ClimbState cl)
            {
                var T = Quaternion.Inverse(face); var v = T * (V3.At(cl.ex + cl.dx * .06 + cl.dy * .2, cl.ey + cl.dy * .06 - cl.dx * .2, cl.top + .01) - cam.transform.position); float u = (float)(cl.t / cl.T); lay = u < .62f;
                // Настоящий край у самых ног в кадр не попадает, поэтому ладонь держится не ниже нижнего угла экрана и уходит вниз, когда тело поднялось
                if (v.z > .1f || u < .1f) { Vector3 D(Vector3 w) { w = T * w; return new Vector3(w.z, w.y, w.x); } float x = Mathf.Clamp(v.z, .4f, .62f); ledge = new Vector3(x, Mathf.Max(v.y / lens, -x * .4f) - .16f * Mathf.SmoothStep(0, 1, (u - .32f) / .4f), Mathf.Clamp(v.x / lens, -.26f, -.12f)); var X = D(V3.At(cl.dx, cl.dy)); var Y = D(Vector3.up); ledgeQ = Quaternion.LookRotation(Vector3.Cross(X, Y), Y); }
            }
            plant += ((lay ? 1 : 0) - plant) * K(lay ? 20 : 11); bool flat = plant > .35f, hilt = knife && use < .5f; if (plant > .01f) { Ll = Vector3.Lerp(Ll, ledge, plant); Lq = Quaternion.Slerp(Lq, ledgeQ, plant); }
            hand[0].mf.sharedMesh = flat ? flatL : hilt ? hiltL : hold ? palmL : fistL; hand[1].mf.sharedMesh = hilt ? hiltR : fistR; Wide(hand[0]); Wide(hand[1]); Reach(1, Rr, Rq, hilt ? HILT : GRIP, new Vector3(-.5f, -1, .55f)); Reach(0, Ll, Lq, flat ? REST : hilt ? new Vector3(HILT.x, HILT.y, -HILT.z) : hold ? HOLD : new Vector3(GRIP.x, GRIP.y, -GRIP.z), new Vector3(-.4f, -1, -.5f)); Flush();
            if (Scoped) Eye();
        }
        /// <summary>Оптика поднята к глазу настолько, что в линзе видно картинку.</summary>
        public bool Scoped => sight.scope && def != null && meta != null && ads > .35f; /// <summary>Середина линзы от середины экрана и её диаметр, в высотах экрана.</summary>
        public Vector2 at; public float size;
        void Eye()
        {
            var v = cam.transform.InverseTransformPoint(glass.t.TransformPoint(new Vector3(sight.rear, sight.line, 0))); float r = sight.lens * GS, k = .5f * lens / (Mathf.Max(.03f, v.z) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2)); at = new Vector2(v.x, v.y) * k; size = 2 * r * k;
            lensMat.SetVector("_Eye", Vector2.ClampMagnitude(new Vector2(v.x, v.y) / r * .55f, 2)); lensMat.SetFloat("_On", Smooth(.4f, .8f, ads)); lensMat.SetFloat("_Px", .8f / Mathf.Max(50, size * .5f * Screen.height));
        }
        /// <summary>Что видно в линзе. Без картинки стекло тёмное.</summary>
        public void Picture(Texture t, bool lit) { lensMat.SetTexture("_MainTex", t); lensMat.SetFloat("_Glow", lit ? 1 : 0); if (!Scoped) lensMat.SetFloat("_On", 0); }
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        /// <summary>Рука тянется к точке. Плечо сдвигается следом, если длины не хватает: его всё равно не видно.</summary>
        void Reach(int i, Vector3 at, Quaternion turn, Vector3 wrist, Vector3 pole) { float z = i == 1 ? 1 : -1; var t = at + turn * wrist; var s = new Vector3(-.08f, -.27f, .19f * z); var d = t - s; float max = (L1 + L2) * .97f; if (d.magnitude > max) s = t - d.normalized * max; Bend(uarm[i], farm[i], hand[i], s, t, pole, L1, L2); hand[i].pos = at; hand[i].Turn(turn); }

        /// <summary>Передаёт шейдеру соотношение углов обзора рук и камеры.</summary>
        public float Lens(float fov) { float k = Mathf.Tan(fov * Mathf.Deg2Rad / 2) / Mathf.Tan(Mathf.Lerp(FOV, ADS, ads) * Mathf.Deg2Rad / 2); Shader.SetGlobalVector("_S20Hand", new Vector4(k, 0, 0, 0)); return lens = k; }
        float lens = 1; Vector3 ledge; Quaternion ledgeQ = Quaternion.identity;
        /// <summary>Место точки модели в мире с учётом того, что руки показаны под своим углом обзора.</summary>
        public Vector3 Point(Vector3 p) { var v = cam.transform.InverseTransformPoint(body.t.TransformPoint(new Vector3(p.x, p.y, -p.z))); v.x *= lens; v.y *= lens; return cam.transform.TransformPoint(v); }
        public Vector3 Muzzle => meta?.muzzle is Vector3 m ? Point(m) : cam.transform.TransformPoint(new Vector3(.1f, -.12f, .5f));
        public Vector3? Laser => meta?.laser is Vector3 m && body.mr.enabled ? Point(m) : (Vector3?)null;
        /// <summary>Окно выброса гильз.</summary>
        public Vector3 Port => Point(new Vector3(meta != null && meta.pistol ? 7 : 13, 2, 2));
    }
}
