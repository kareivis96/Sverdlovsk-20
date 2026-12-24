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
        public float line, zoom, eye; /// <summary>Коллиматор с красной точкой; оптика, которая закрывает экран.</summary>
        public bool dot, scope; /// <summary>Отверстия, которых нет в исходной модели: прорезь целика, окно коллиматора.</summary>
        public Vector4 a0, a1, b0, b1; /// <summary>Мушка, если в модели её нет: x, низ, верх.</summary>
        public Vector3? post;

        static Sight Iron(float line, float zoom = 1.3f, float eye = .17f) => new Sight { line = line, zoom = zoom, eye = eye };
        /// <summary>Прорезь: от x0 до x1, всё выше y0, полуширина w.</summary>
        Sight Notch(float x0, float x1, float y0, float w) { a0 = new Vector4(x0, x1, y0 + 3, w); a1 = new Vector4(3, 0, 0, 0); return this; }
        static Sight Tube(float x, float y) => new Sight { line = y + 2.6f, zoom = 1.4f, eye = .15f, dot = true, a0 = new Vector4(x - 4, x + 4, y + 2.6f, 1.5f), a1 = new Vector4(0, 1, 0, 0) };
        static Sight Window(float x, float y) => new Sight { line = y + 3.85f, zoom = 1.4f, eye = .15f, dot = true, a0 = new Vector4(x - .9f, x + 4.4f, y + 3.85f, 1.25f), a1 = new Vector4(1.5f, 0, 0, 0) };
        /// <summary>Трубка увеличителя перед коллиматором убирается: сквозь неё всё равно не видно.</summary>
        Sight Without(float x0, float x1, float y, float r) { b0 = new Vector4(x0, x1, y, r); b1 = new Vector4(0, 1, 0, 0); return this; }
        static Sight Scope(float zoom) => new Sight { line = 7.6f, zoom = zoom, eye = .12f, scope = true };

        public static Sight Of(string b, int t)
        {
            switch (b)
            {
                case "ak74": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(10, 4.2f) : t == 4 ? Window(12, 4.2f) : Scope(2.6f);
                case "aks74u": { var s = Iron(4.5f).Notch(22.4f, 23.6f, 3.95f, .42f); s.post = new Vector3(41.8f, 3, 4.45f); return s; }
                case "m4": return t == 2 ? Iron(6.25f).Notch(2.5f, 12.5f, 5.3f, .45f).Rim(1.15f) : t == 3 ? Tube(9, 4.4f) : t == 4 ? Window(12, 4.4f) : Scope(2.6f);
                case "mp5": return t == 2 ? Iron(5.6f) : t == 3 ? Tube(13, 3.8f) : t == 4 ? Window(14, 3.8f) : Window(17, 3.8f).Without(3, 10.4f, 6.4f, 1.8f);
                case "vityaz": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(11, 4.1f) : t == 4 ? Window(11, 4.1f) : Window(15, 4.1f).Without(.6f, 8.4f, 6.8f, 1.8f);
                case "saiga": return t == 2 ? Iron(4.05f).Notch(22.4f, 28.2f, 3.62f, .42f) : t == 3 ? Tube(10, 4.1f) : Window(12, 4.1f);
                case "ppsh": return Iron(5.02f);
                case "sks": { var s = Iron(4.45f, 1.9f); s.post = new Vector3(72.5f, 2, 4.4f); return s; }
                case "sv98": return Scope(3.2f + t * .7f);
                case "mr133": return Iron(3.5f, 1.2f);
                case "pm": return Iron(3.48f, 1.2f, .5f);
                case "glock": return t < 3 ? Iron(4.02f, 1.2f, .5f).Notch(-.8f, .8f, 3.55f, .32f) : new Sight { line = 5.45f, zoom = 1.25f, eye = .48f, dot = true, a0 = new Vector4(.8f, 5, 5.45f, .85f), a1 = new Vector4(.95f, 0, 0, 0) };
                case "binoc": return new Sight { zoom = 5.5f, eye = .1f, scope = true };
                default: return Iron(4);
            }
        }
        /// <summary>Закрывает прорезь сверху: получается диоптр.</summary>
        Sight Rim(float half) { a0.z += half - a1.x; a1.x = half; return this; }
    }

    public sealed class Hands : Rig
    {
        const float GS = .0105f, L1 = .3f, L2 = .25f, FOV = 50, TAU = Mathf.PI * 2; static readonly Vector4 NONE = new Vector4(1, 0, 0, 0);
        readonly Node gun, body, mag, post, item; readonly Node[] uarm = new Node[2], farm = new Node[2], hand = new Node[2]; readonly Material gunMat, magMat; readonly Camera cam; readonly Dictionary<string, Mesh> goods = new Dictionary<string, Mesh>();
        string dress = "", gunKey = ""; public Sight sight; public ItemDef def; float raise, sprint, tuck, push, use, reload, time, kx, kv, kr, kw, bobbed, air; Vector2 sway; double lastYaw, lastPitch;
        /// <summary>Насколько оружие у глаз: 0 от бедра, 1 прицел на оси взгляда.</summary>
        public float ads { get; private set; }

        public Hands(Lib lib, Camera cam) : base(lib, Lib.New("Hand"), cam.transform, "Руки", 1)
        {
            this.cam = cam; root.localRotation = Quaternion.Euler(0, -90, 0); gunMat = Lib.New("Hand"); magMat = Lib.New("Hand"); foreach (var m in new[] { mat, gunMat, magMat }) { m.SetVector("_H0", NONE); m.SetVector("_H2", NONE); }
            for (int i = 0; i < 2; i++) { uarm[i] = new Node("uarm" + i, root, mat); farm[i] = new Node("farm" + i, root, mat); hand[i] = new Node("hand" + i, root, mat); uarm[i].t.localScale = farm[i].t.localScale = new Vector3(.8f, 1, .8f); }
            gun = new Node("Оружие", root); body = new Node("Модель", gun.t, gunMat); post = new Node("Мушка", gun.t, mat); mag = new Node("Магазин", root, magMat); item = new Node("Предмет", root, mat); body.t.localScale = mag.t.localScale = post.t.localScale = Vector3.one * GS;
            all = new[] { gun, body, post, mag, item }.Concat(uarm).Concat(farm).Concat(hand).ToArray(); foreach (var n in all) if (n.mr) n.mr.shadowCastingMode = ShadowCastingMode.Off;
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
        static readonly Vector3 GRIP = new Vector3(-.072f, -.029f, .025f), HOLD = new Vector3(-.066f, -.047f, -.02f); Mesh fistR, fistL, palmL;
        public void Dim(float v) { foreach (var m in new[] { mat, gunMat, magMat }) m.SetFloat("_Dim", v); }
        public void Drop() { UnityEngine.Object.Destroy(gunMat); UnityEngine.Object.Destroy(magMat); UnityEngine.Object.Destroy(mat); Destroy(); }
        static void Wide(Node n) { if (n.mr && n.mf.sharedMesh) n.mr.localBounds = new Bounds(Vector3.zero, Vector3.one * 400); }

        void Dress(Player p)
        {
            var q = p.p.equip; var a = q["armor"]?.d; string k = a != null ? $"{a.@base}|{a.tier}|0" : "bare|1|0"; if (dress != k) { dress = k; for (int i = 0; i < 2; i++) foreach (var (n, m) in new[] { (uarm[i], "uarm"), (farm[i], "farm") }) { n.mf.sharedMesh = lib.actors.Get(k + "|" + m + i); Wide(n); }
                var (c, mm) = lib.actors.Tint(k + "|hand1"); foreach (var o in new[] { fistR, fistL, palmL }) if (o) UnityEngine.Object.Destroy(o); hand[1].mf.sharedMesh = fistR = Palm(false, false, c, mm); fistL = Palm(false, true, c, mm); palmL = Palm(true, true, c, mm); }
            def = q[p.active]?.d; k = def != null ? def.@base + "|" + def.tier : ""; if (gunKey == k) return; gunKey = k; raise = 1; body.mr.enabled = def != null; post.mr.enabled = false; mag.mr.enabled = false; meta = null; if (def == null) return;
            var mesh = lib.actors.Get("gun|" + k); body.mf.sharedMesh = mag.mf.sharedMesh = mesh; Wide(body); Wide(mag); meta = new GunMeta(lib.actors.meta["guns"][k]); body.pos = new Vector3(-meta.grip.x * GS, -meta.grip.y * GS, 0); sight = Sight.Of(def.@base, def.tier);
            gunMat.SetVector("_H0", sight.a0 == default ? NONE : sight.a0); gunMat.SetVector("_H1", sight.a1); gunMat.SetVector("_H2", sight.b0 == default ? NONE : sight.b0); gunMat.SetVector("_H3", sight.b1);
            if (sight.post is Vector3 u) { var s = new VMesh(); s.Bar(new Vector3(u.x, u.y, 0), new Vector3(u.x, u.z, 0), .2f, V3.Hex("#26282b"), VMesh.Mat(.5f, .7f), 6); post.mf.sharedMesh = s.Build("Мушка"); post.pos = body.pos; post.mr.enabled = true; Wide(post); }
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
            time += dt; Dress(me); bool show = !me.dead; if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show); if (!show) return;
            float K(float v) => 1 - Mathf.Exp(-dt * v); ads = (float)U.Lerp(me.pads, me.ads, al); float aim = ads * ads * (3 - 2 * ads), go = Mathf.Clamp01((float)me.speed / 4.2f); bool rl = me.reload != null, us = me.use != null, knife = meta != null && meta.knife, ps = meta != null && meta.pistol, optic = meta != null && meta.optic;
            raise = Mathf.Max(0, raise - dt * 2.8f); sprint += ((me.sprint ? 1 : 0) - sprint) * K(9); tuck += ((me.roll != null ? 1 : 0) - tuck) * K(18); reload += ((rl ? 1 : 0) - reload) * K(10); use += ((us ? 1 : 0) - use) * K(9); air += ((me.air ? Mathf.Clamp((float)me.vz * .012f, -.05f, .05f) : 0) - air) * K(8);
            // Оружие отстаёт от взгляда и догоняет его
            float ry0 = Mathf.Clamp((float)U.AngDiff(lastYaw, yaw), -.2f, .2f), rp0 = Mathf.Clamp((float)(pitch - lastPitch), -.2f, .2f); lastYaw = yaw; lastPitch = pitch; sway = Vector2.ClampMagnitude(sway + new Vector2(ry0, rp0) * .55f, .09f) * Mathf.Exp(-dt * 9);
            // Отдача: пружина толкает оружие назад и задирает ствол
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f) { float h = Mathf.Min(left, .008f); kv += (-kx * 420 - kv * 26) * h; kx += kv * h; kw += (-kr * 380 - kw * 24) * h; kr += kw * h; }

            float f = stride, amp = go * bob * (1 - aim * .86f) * (me.air ? .2f : 1) * Lerp(1, .6f, (float)me.crouch), run = Mathf.Lerp(1, 2.1f, sprint); bobbed = Mathf.Sin(f * TAU); float bx = bobbed * .011f * amp * run, by = -Mathf.Abs(Mathf.Cos(f * TAU)) * .013f * amp * run, br = Mathf.Sin(time * 1.5f) * .0022f * (1 - aim * .7f);
            var P = ps ? new Vector3(.44f, -.165f, .105f) : optic ? new Vector3(.34f, -.2f, .02f) : knife ? new Vector3(.36f, -.2f, .17f) : new Vector3(.3f, -.2f, .125f); float rx = 0, ry = ps ? .015f : .03f, rz = .02f; if (meta != null && def.cls == "sniper") P += new Vector3(-.02f, -.015f, 0); if (bar && !knife) { P += new Vector3(-.03f, -.05f, 0); rz -= .35f; ry += .35f; }
            // Прицеливание: линия целик-мушка ложится точно на ось взгляда
            if (meta != null && aim > 0) { var A = optic ? new Vector3(.14f, -.02f, 0) : new Vector3(meta.grip.x * GS + sight.eye, -(sight.line - meta.grip.y) * GS, 0); P = Vector3.Lerp(P, A, aim); rx *= 1 - aim; ry *= 1 - aim; rz *= 1 - aim; }
            float free = 1 - aim; P += new Vector3(0, by + br + air, bx); P.z -= sway.x * Lerp(.5f, .1f, aim); P.y -= sway.y * Lerp(.4f, .08f, aim); ry += sway.x * Lerp(1.1f, .12f, aim); rz -= sway.y * Lerp(.9f, .1f, aim); rx += sway.x * .8f * free + (float)me.lean * -.25f;
            P.x += Mathf.Max(-.09f, kx) * Lerp(1, .55f, aim); rz += kr * Lerp(1, .16f, aim); P.y += kr * .02f * free;
            // Бег: длинное оружие прижато наискось, пистолет и нож опущены
            if (sprint > .01f) { var R = knife ? new Vector3(.36f, -.2f, .18f) : ps ? new Vector3(.42f, -.18f, .13f) : new Vector3(.3f, -.18f, .1f); P = Vector3.Lerp(P, R + new Vector3(0, by * 1.4f, bx * 1.8f), sprint); ry = Lerp(ry, ps || knife ? .1f : .72f + bobbed * .05f, sprint); rz = Lerp(rz, ps ? -.38f : knife ? .5f : -.14f, sprint); rx = Lerp(rx, ps || knife ? 0 : -.25f, sprint); }
            if (tuck > .01f) { P += new Vector3(-.05f, -.12f, 0) * tuck; ry += .5f * tuck; rx -= .3f * tuck; }
            float len = meta?.muzzle is Vector3 mz ? P.x + (mz.x - meta.grip.x) * GS : .5f; push += ((aim > .5f ? 0 : Mathf.Clamp01((len + .04f - ahead) / .45f)) - push) * K(10); if (push > .01f && !knife) { rz += push * .75f; P.x -= push * .1f; P.y -= push * .07f; }
            float drop = Mathf.Max(raise * raise * 1.1f, use); P.y -= drop * .34f; rz -= drop * .7f;

            /* ---------- Перезарядка ---------- */
            float rt = rl ? Mathf.Clamp01((float)(me.reload.t / me.reload.total)) : 0, off = 0, bolt = 0; var box = meta != null && def.cat == "weapon" ? Magazine(def.@base, def.tier) : null; bool shells = def != null && (def.@base == "mr133" || def.@base == "sks");
            if (reload > .01f) { rx += reload * (ps ? -.35f : -.38f); rz += reload * (ps ? .35f : .24f); P.y -= reload * (ps ? -.015f : .02f); P.x -= reload * .02f; if (rl) { off = shells ? .5f - .5f * Mathf.Cos(rt * TAU * 4) : Smooth(.14f, .36f, rt) - Smooth(.46f, .7f, rt); bolt = ps ? 0 : Smooth(.76f, .84f, rt) - Smooth(.9f, .96f, rt); if (rt > .69f && rt < .76f) P.y += .012f * reload; } }
            bool away = box != null && rl && rt > .15f && rt < .7f; if (box is (Vector4 ma, Vector4 mb)) { if (sight.b0 == default) { gunMat.SetVector("_H2", away ? ma : NONE); gunMat.SetVector("_H3", mb); } else if (away) { gunMat.SetVector("_H2", ma); gunMat.SetVector("_H3", mb); } else { gunMat.SetVector("_H2", sight.b0); gunMat.SetVector("_H3", sight.b1); } mag.mr.enabled = away && off < .97f; magMat.SetVector("_H2", ma); magMat.SetVector("_H3", mb); }

            /* ---------- Удар ножом ---------- */
            float sl = 0; if (knife) { float k = Mathf.Clamp01((float)me.meleeT / .34f); sl = k < 1 ? Mathf.Sin(k * Mathf.PI) : 0; P += new Vector3(sl * .2f, sl * .1f, -Mathf.Sin(Mathf.Min(1, k * 1.3f) * Mathf.PI) * .3f * (k < 1 ? 1 : 0)); ry += sl * 1.25f; rx -= sl * .7f; rz += .35f * (1 - sprint) - sl * .5f; }
            gun.pos = P; gun.rot = new Vector3(rx, ry, rz); var q = Euler(gun.rot); Vector3 To(Vector2 p, float z = 0) => P + q * new Vector3((p.x - meta.grip.x) * GS, (p.y - meta.grip.y) * GS, z);

            /* ---------- Кисти ---------- */
            var Rr = new Vector3(.34f, -.34f, .2f); var Ll = new Vector3(.34f, -.36f, -.18f); var down = new Vector3(.12f, -.52f, -.16f); bool hold = meta != null && !ps && !optic && !knife; Quaternion Rq = meta != null ? q : Quaternion.identity, Lq = meta != null && !knife ? q : Quaternion.identity;
            if (meta != null && !optic) Rr = To(meta.grip);
            if (optic) { Rr = P + q * new Vector3(.01f, -.01f, .085f); Ll = P + q * new Vector3(.01f, -.01f, -.085f); }
            else if (knife) Ll = new Vector3(.3f, -.3f + by, -.16f + bx) + new Vector3(-.05f, -.06f, 0) * sprint;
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
            if (mag.mr.enabled) { mag.pos = P + q * body.pos + (Vector3.Lerp(Vector3.zero, down - To(meta.mag), off)); mag.rot = gun.rot; }

            /* ---------- Еда и аптечка ---------- */
            item.mr.enabled = us && use > .3f; if (use > .01f)
            {
                string cat = us ? Data.items[me.use.id].cat : null; if (cat != null) { item.mf.sharedMesh = Good(cat == "med" ? me.use.id == "med_1" ? "bandage" : "med" : cat = Array.IndexOf(DRINKS, me.use.id) >= 0 ? "drink" : "food"); item.t.localScale = Vector3.one * .82f; Wide(item); } float t = us ? (float)(me.use.t / me.use.total) : 1, up = cat == "med" ? 0 : Smooth(.2f, .45f, t) - Smooth(.8f, 1, t), rub = Mathf.Sin(time * 9) * .012f;
                var h = Vector3.Lerp(new Vector3(.46f, -.2f, .07f), new Vector3(.27f, -.13f, .03f), up); h.y -= (1 - use) * .3f; item.pos = h + new Vector3(.02f, .045f, -.02f); item.rot = new Vector3(0, .3f, up * (cat == "drink" ? 1.25f : .6f)); Rr = Vector3.Lerp(Rr, h, use); Ll = Vector3.Lerp(Ll, cat == "med" ? h + new Vector3(.01f + rub, .05f + rub, -.13f) : new Vector3(.3f, -.34f, -.16f), use); Rq = Quaternion.Slerp(Rq, Quaternion.identity, use); Lq = Quaternion.Slerp(Lq, Quaternion.identity, use); if (use > .5f) hold = false;
            }
            hand[0].mf.sharedMesh = hold ? palmL : fistL; Wide(hand[0]); Wide(hand[1]); Reach(1, Rr, Rq, GRIP, new Vector3(-.5f, -1, .55f)); Reach(0, Ll, Lq, hold ? HOLD : new Vector3(GRIP.x, GRIP.y, -GRIP.z), new Vector3(-.4f, -1, -.5f)); Flush();
            // У глаз остаётся только картинка в окуляре
            bool clear = sight.scope && ads > .82f && def != null; foreach (var n in all) if (n.mr) n.mr.forceRenderingOff = clear;
        }
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        /// <summary>Рука тянется к точке. Плечо сдвигается следом, если длины не хватает: его всё равно не видно.</summary>
        void Reach(int i, Vector3 at, Quaternion turn, Vector3 wrist, Vector3 pole) { float z = i == 1 ? 1 : -1; var t = at + turn * wrist; var s = new Vector3(-.08f, -.27f, .19f * z); var d = t - s; float max = (L1 + L2) * .97f; if (d.magnitude > max) s = t - d.normalized * max; Bend(uarm[i], farm[i], hand[i], s, t, pole, L1, L2); hand[i].pos = at; hand[i].Turn(turn); }

        /// <summary>Передаёт шейдеру соотношение углов обзора рук и камеры.</summary>
        public float Lens(float fov) { float k = Mathf.Tan(fov * Mathf.Deg2Rad / 2) / Mathf.Tan(Mathf.Lerp(FOV, 40, ads) * Mathf.Deg2Rad / 2); Shader.SetGlobalVector("_S20Hand", new Vector4(k, 0, 0, 0)); return lens = k; }
        float lens = 1;
        /// <summary>Место точки модели в мире с учётом того, что руки показаны под своим углом обзора.</summary>
        public Vector3 Point(Vector3 p) { var v = cam.transform.InverseTransformPoint(body.t.TransformPoint(new Vector3(p.x, p.y, -p.z))); v.x *= lens; v.y *= lens; return cam.transform.TransformPoint(v); }
        public Vector3 Muzzle => meta?.muzzle is Vector3 m ? Point(m) : cam.transform.TransformPoint(new Vector3(.1f, -.12f, .5f));
        public Vector3? Laser => meta?.laser is Vector3 m && body.mr.enabled ? Point(m) : (Vector3?)null;
        /// <summary>Окно выброса гильз.</summary>
        public Vector3 Port => Point(new Vector3(meta != null && meta.pistol ? 7 : 13, 2, 2));
    }
}
