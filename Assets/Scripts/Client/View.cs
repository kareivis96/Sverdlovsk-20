// Сцена: камера, свет, погода, фигуры, контейнеры. Читает состояние комнаты и ничего в нём не меняет.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace S20.Client
{
    /// <summary>Сцена главного меню: дорога, стела с названием города, лес на закате.</summary>
    public sealed class MenuRoom : Room
    {
        public MenuRoom() : base(Make()) { }
        public override Near Nearest(Player p) => null;
        static MapData Make()
        {
            const double S = 96; var r = new Rng(2041979); var ps = new List<Prop>(); void Put(string t, double x, double y, double rot = 0, double s = 1, int v = 0, string text = null) => ps.Add(new Prop { t = t, x = x, y = y, rot = rot, s = s, v = v, text = text });
            Put("stele", 50.5, 44.5, .16, 1, 0, "СВЕРДЛОВСК-20");
            for (int i = 0; i < 230; i++) { double x = r.Range(2, S - 2), y = r.Range(2, S - 2); if (y > 46 && y < 64) continue; if (Math.Abs(x - 50) < 11 && y > 36 && y < 60) continue; if (y >= 64 && y < 72 && x > 34 && x < 66) continue; Put(r.Chance(.45) ? "birch" : r.Chance(.6) ? "spruce" : "pine", x, y, r.F() * 6, r.Range(.85, 1.25), r.Int(0, 2)); }
            for (int i = 0; i < 60; i++) { double x = r.Range(26, 74), y = r.Chance(.6) ? r.Range(37, 47) : r.Range(61, 66); if (Math.Abs(x - 50) < 5 && y > 41) continue; Put(r.PickOf("bush", "fern", "rock", "dead"), x, y, r.F() * 6, r.Range(.6, 1.1), r.Int(0, 2)); }
            for (int i = 0; i < 4; i++) Put("polewire", 14 + i * 24, 47.5); Put("lada", 61, 50.5, 2.7, 1, 1); Put("sign", 40, 48, Math.PI / 2 + .1, 1, 0, "Стой! Стреляют"); Put("hedgehog", 66.5, 54, .4); Put("hedgehog", 68, 57.5, 1.3); Put("barrel", 64.5, 52.5);
            return new MapData { kind = "menu", seed = 77, size = S, weather = "sunset", start = new Pt(50, 50), areas = new List<Area>(), props = ps, walls = new List<WallSeg>(), buildings = new List<Building>(), paint = new List<Paint>(), conts = new List<ContSpec>(), lights = new List<LightSpec>(), roads = new List<Road> { new Road { pts = new List<Pt> { new Pt(-30, 56), new Pt(20, 55), new Pt(60, 55.5), new Pt(130, 58) }, w = 6.5, mat = "asphalt" } }, act = new List<Act> { new Act { kind = "", npc = new Folk { x = 50.2, y = 52.2, face = -1.75, outfit = "combat", tier = 2, pack = 2, gun = "ak74", gunTier = 2 } } } };
        }
    }

    public sealed class View
    {
        /// <summary>Погода: солнце (цвет, сила, направление), небо (верх, низ, сила), туман (цвет, плотность), ветер, мокрость.</summary>
        sealed class Weather { public string sun, sky, grd, fog; public float sunI, skyI, fogD, wind, wet; public Vector3 dir; }
        static readonly Dictionary<string, Weather> WEATHER = new Dictionary<string, Weather>
        {
            ["overcast"] = new Weather { sun = "#fff0d8", sunI = 1.55f, dir = new Vector3(.62f, .8f, .4f), sky = "#c3d0d2", grd = "#6a6048", skyI = 1.0f, fog = "#8f9a94", fogD = .008f, wind = 1 },
            ["fog"] = new Weather { sun = "#f0ead8", sunI = .6f, dir = new Vector3(.4f, 1, .3f), sky = "#cfd6d2", grd = "#77705c", skyI = 1.25f, fog = "#a3aaa2", fogD = .024f, wind = .45f, wet = .35f },
            ["rain"] = new Weather { sun = "#d8e2e6", sunI = .5f, dir = new Vector3(.35f, 1, .45f), sky = "#a9bbc2", grd = "#57534a", skyI = 1.3f, fog = "#717e80", fogD = .014f, wind = 1.8f, wet = 1 },
            ["sunset"] = new Weather { sun = "#ffb070", sunI = 2.3f, dir = new Vector3(.95f, .56f, .3f), sky = "#a7b4c4", grd = "#6b5040", skyI = .78f, fog = "#b58f6c", fogD = .009f, wind = .8f },
            ["night"] = new Weather { sun = "#8fb2de", sunI = .6f, dir = new Vector3(-.5f, 1, .4f), sky = "#4a627e", grd = "#2b2f27", skyI = 1.0f, fog = "#131b21", fogD = .02f, wind = .7f, wet = .2f },
            ["bar"] = new Weather { sun = "#000000", sunI = 0, dir = new Vector3(0, 1, .01f), sky = "#9a7f5e", grd = "#4a3826", skyI = 1.15f, fog = "#0c0b0a", fogD = .004f },
        };
        const float CAM_H = 11.8f, BACK = 8, AHEAD = 3.7f, FOV = 44, LASER_Y = 1.32f; const int NL = 7, VIS_N = 720;
        sealed class Actor { public Rig rig; public Humanoid man => rig as Humanoid; public Material mat; public float vis, seen, fall = 1; public bool los, lp; public Pose s; public string dress; }
        sealed class Lamp { public LightSpec l; public Vector3 c; public float ph, f; public double d; }
        sealed class PLight { public Light l; public Lamp src; public float k; }
        sealed class Box { public GameObject g; public MeshFilter f; public bool open; public Vector3 c; }
        /// <summary>Человек, который стоит или сидит на месте: торговец, посетитель, сталкер на заставке.</summary>
        sealed class Still { public Folk n; public Actor a; public float t, look; }

        readonly Lib lib; readonly Transform root; public readonly Camera cam; readonly Light sun, torch, boom, near; readonly PLight[] pts = new PLight[NL]; public readonly Fx fx; readonly Texture2D visTex; readonly float[] vis = new float[VIS_N];
        public World world; Room room; Weather wx; readonly List<Still> folk = new List<Still>(); readonly Dictionary<int, GameObject> marks = new Dictionary<int, GameObject>(); bool bar; readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>(); readonly Dictionary<int, Box> boxes = new Dictionary<int, Box>(); readonly List<(double t, double x, double y, float s, Npc n)> later = new List<(double, double, double, float, Npc)>(); List<Lamp> lamps = new List<Lamp>(); readonly List<Prop> fires = new List<Prop>();
        float zoom = 1, shake, kick, dark, torchK, cutA = .34f, cutB = .2f; int frame; bool night; double time; public double px, py; public bool calm; /// <summary>Заставка меню: низкая камера у обочины, игрока нет.</summary>
        public bool title => room is MenuRoom; public Room Shown => room;
        /// <summary>Наклон фигуры игрока для звука шагов.</summary>
        public int playerStep = -1;

        public View(Lib lib, Transform parent)
        {
            this.lib = lib; root = new GameObject("Сцена").transform; root.SetParent(parent, false); var c = new GameObject("Камера"); c.transform.SetParent(root, false); cam = c.AddComponent<Camera>(); cam.fieldOfView = FOV; cam.nearClipPlane = .5f; cam.farClipPlane = 130; cam.clearFlags = CameraClearFlags.SolidColor; cam.allowHDR = true; c.AddComponent<AudioListener>();
            var a = cam.GetUniversalAdditionalCameraData(); a.renderPostProcessing = true; a.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; a.antialiasingQuality = AntialiasingQuality.High; a.dithering = true; a.requiresDepthTexture = true;
            var vol = new GameObject("Картинка").AddComponent<Volume>(); vol.transform.SetParent(root, false); vol.isGlobal = true; vol.sharedProfile = Resources.Load<VolumeProfile>("Look"); if (vol.profile.TryGet(out adj)) expo = adj.postExposure.value;
            Light L(string n, LightType t, LightShadows s) { var g = new GameObject(n); g.transform.SetParent(root, false); var l = g.AddComponent<Light>(); l.type = t; l.shadows = s; if (s != LightShadows.None) casters.Add(l); l.intensity = 0; g.AddComponent<UniversalAdditionalLightData>(); return l; }
            sun = L("Солнце", LightType.Directional, LightShadows.Soft); sun.shadowStrength = 1; RenderSettings.sun = sun; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black; RenderSettings.fog = false; RenderSettings.skybox = null; RenderSettings.reflectionIntensity = 0;
            torch = L("Фонарь", LightType.Spot, LightShadows.Soft); torch.range = 28; torch.spotAngle = 70; torch.innerSpotAngle = 20; torch.color = V3.Hex("#fff1d6"); torch.shadowNearPlane = .3f; boom = L("Вспышка", LightType.Point, LightShadows.None); boom.range = 11; boom.color = V3.Hex("#ffb060"); near = L("Отсвет фонаря", LightType.Point, LightShadows.None); near.range = 9; near.color = V3.Hex("#ffe6bd");
            for (int i = 0; i < NL; i++) { var l = L("Лампа " + i, LightType.Point, i < 4 ? LightShadows.Soft : LightShadows.None); l.shadowNearPlane = .25f; pts[i] = new PLight { l = l }; }
            fx = new Fx(lib, root); visTex = new Texture2D(VIS_N, 1, TextureFormat.RFloat, false, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear }; Shader.SetGlobalTexture("_S20Vis", visTex);
        }

        ColorAdjustments adj; float expo; /// <summary>Яркость из настроек, от −1 до 1.</summary>
        public void Bright(float v) { if (adj) adj.postExposure.value = expo + v; }
        readonly List<Light> casters = new List<Light>();
        /// <summary>Качество теней из настроек: 0 без теней, 1 только солнце и фонарь, 2 все лампы.</summary>
        public void Shadows(int q) { foreach (var l in casters) l.shadows = q == 0 || (q == 1 && l.type == LightType.Point) ? LightShadows.None : LightShadows.Soft; }

        public void Load(Room r)
        {
            Clear(); room = r; bar = r.kind == "bar"; { var inf = r.map.areas?.Find(a => a.infected); Shader.SetGlobalVector("_S20Inf", inf != null ? new Vector4((float)inf.x, -(float)inf.y, (float)inf.r, 1) : Vector4.zero); }
            if (r.map.act != null) foreach (var a in r.map.act) if (a.npc != null) { var n = a.npc; var m = Lib.New("Actor"); var h = new Humanoid(lib, m, root, n.outfit, Math.Max(1, n.tier)); if (n.pack > 0) h.SetPack(n.pack); if (n.gun != null) h.SetGun(n.gun, n.gunTier); folk.Add(new Still { n = n, a = new Actor { rig = h, mat = m, vis = 1 }, t = UnityEngine.Random.value * 9 }); } wx = WEATHER.TryGetValue(r.map.weather, out var w) ? w : WEATHER["overcast"]; world = new World(r.map, lib, root); night = r.map.weather == "night"; sun.color = V3.Hex(wx.sun); sun.intensity = wx.sunI; sun.transform.rotation = Quaternion.LookRotation(-new Vector3(wx.dir.x, wx.dir.y, -wx.dir.z));
            var f = V3.Hex(wx.fog).linear; cam.backgroundColor = V3.Hex(wx.fog) * .8f; float fk = night ? .6f : .62f; Shader.SetGlobalVector("_S20Fog", new Vector4(f.r * fk, f.g * fk, f.b * fk, wx.fogD)); fx.Reset(r.map, r); zoom = 1; dark = 0; torchK = 0; frame = 0; later.Clear(); foreach (var n in r.npcs) if (n.dead) later.Add((time + .1, n.x + .3, n.y + .2, 1.9f, n)); // после возврата в рейд
            lamps = r.map.lights.Select(l => new Lamp { l = l, c = Fx.Lin(V3.Hex(l.color)), ph = UnityEngine.Random.value * 9 }).ToList(); fires.Clear(); fires.AddRange(r.map.props.Where(p => p.t == "fire"));
        }
        public void Clear() { world?.Dispose(); world = null; foreach (var a in actors.Values) Free(a); actors.Clear(); foreach (var f in folk) Free(f.a); folk.Clear(); foreach (var m in marks.Values) UnityEngine.Object.Destroy(m); marks.Clear(); foreach (var b in boxes.Values) UnityEngine.Object.Destroy(b.g); boxes.Clear(); foreach (var p in pts) { p.src = null; p.k = 0; p.l.intensity = 0; } room = null; }
        void Free(Actor a) { a.rig.Destroy(); UnityEngine.Object.Destroy(a.mat); }

        /* ---------- Фигуры ---------- */
        Actor Get(Ent e)
        {
            if (actors.TryGetValue(e.id, out var a)) return a; var m = Lib.New("Actor"); var n = e as Npc; a = new Actor { mat = m, vis = e is Player ? 1 : 0 }; float k = n != null && n.d.scale > 0 ? (float)n.d.scale : 1;
            if (n == null) a.rig = new Humanoid(lib, m, root);
            else if (n.d.rig == "dog" || n.d.rig == "hog") a.rig = new Quadruped(lib, m, root, n.d.rig);
            else if (n.d.outfit == "double") { var ar = n.kit?.armor != null ? Data.items[n.kit.armor] : Data.items["combat_5"]; var h = new Humanoid(lib, m, root, ar.@base, ar.tier, 0, k); if (n.kit?.pack != null) h.SetPack(Data.items[n.kit.pack].tier); a.rig = h; } // Дублёр одет в то, что вы потеряли
            else a.rig = new Humanoid(lib, m, root, n.d.outfit, n.d.tier, n.nid % 3, k);
            if (n?.gun != null) a.man?.SetGun(n.gun.@base, n.gun.tier); actors[e.id] = a; return a;
        }
        static void Dress(Actor a, Player e)
        {
            var q = e.p.equip; string k = e.active + q["armor"]?.id + q["pack"]?.id + q[e.active]?.id; if (a.dress == k) return; a.dress = k; var ar = q["armor"]?.d; var g = q[e.active]?.d; var h = a.man; if (ar != null) h.SetOutfit(ar.@base, ar.tier); else h.SetOutfit("bare"); h.SetPack(q["pack"]?.d.tier ?? 0); h.SetGun(g?.@base, g?.tier ?? 0);
        }
        void PoseOf(Actor a, Ent e, float dt, double al)
        {
            var p = e as Player; var n = e as Npc; double f = p != null ? p.face : e.yaw, x = U.Lerp(e.px, e.x, al), y = U.Lerp(e.py, e.y, al), v = U.Hypot(e.vx, e.vy); bool beast = n != null && n.gun == null;
            a.s = new Pose { x = x, y = y, yaw = e.pface + U.AngDiff(e.pface, f) * al, vx = e.vx, vy = e.vy, speed = v, sprint = p != null ? p.sprint : n.gun != null && v > 4.6, roll = p?.roll != null ? Mathf.Clamp01((float)(U.Lerp(Math.Min(e.proll, p.roll.t), p.roll.t, al) / p.roll.T)) : -1, reload = p != null ? p.reload != null ? (float)(p.reload.t / p.reload.total) : -1 : n.reload > 0 ? .5f : -1, fireT = (float)e.fireT, meleeT = (float)e.meleeT, hurtT = (float)e.hurtT, wind = n != null ? (float)n.wind : 0, dead = e.dead, beast = beast, crawl = n != null && n.d.crawl, hunch = beast ? .25f : 0, using_ = p?.use != null, fall = a.fall };
            a.rig.Update(dt, a.s); if (a.s.sprint && a.rig.step >= 0 && a.vis > .5f && world.at == null) fx.Dust(x, y, 1, .55f); float cl = n != null && n.d.cloak && !e.dead ? Mathf.Clamp((float)n.cloak, .06f, 1) : 1; if (n != null && n.d.cloak) a.rig.SetShadow(cl > .5f); a.mat.SetFloat("_Fade", a.vis * cl); a.mat.SetFloat("_Flash", e.dead ? 0 : Mathf.Max(0, 1 - (float)e.hurtT / .14f)); bool on = a.vis > .01f; if (a.rig.root.gameObject.activeSelf != on) a.rig.root.gameObject.SetActive(on);
        }

        /* ---------- Кадр ---------- */
        public void Render(float dt, Player me, double yaw, double al)
        {
            time += dt; frame++; Shader.SetGlobalFloat("_S20Time", (float)time); fx.Begin(); var A = Get(me); Dress(A, me); PoseOf(A, me, dt, al); playerStep = A.rig.step; px = A.s.x; py = A.s.y; world.Update(dt, px, py); Camera(dt, me, yaw); var B = world.at; if (!bar) Sight();
            // Освещение зависит от помещения
            float dk = B != null ? B.dark ? 1 : .45f : 0; dark += (dk - dark) * Mathf.Min(1, dt * 3); float si = wx.skyI * (1 - dark * .5f); var sky = V3.Hex(wx.sky).linear * si; var grd = V3.Hex(wx.grd).linear * si; Shader.SetGlobalVector("_S20Sky", sky); Shader.SetGlobalVector("_S20Grd", grd); float q = wx.sunI * .45f * (1 - dark); var sc = V3.Hex(wx.sun).linear; fx.amb = new Vector3(sky.r + sc.r * q, sky.g + sc.g * q, sky.b + sc.b * q);
            float need = me.dead || bar ? 0 : Mathf.Max(night ? 1 : 0, dark > .6f ? .8f : 0); torchK += (need - torchK) * Mathf.Min(1, dt * 4); torch.enabled = torchK > .02f; torch.intensity = torchK * 260; double f = A.s.yaw; torch.transform.position = V3.At(px + Math.Cos(f) * .45, py + Math.Sin(f) * .45, 1.65); torch.transform.LookAt(V3.At(px + Math.Cos(f) * 12, py + Math.Sin(f) * 12, .3)); near.enabled = torch.enabled; near.intensity = torchK * 5; near.transform.position = V3.At(px + Math.Cos(f) * 1.2, py + Math.Sin(f) * 1.2, 2.6);
            Lamps(dt); boom.intensity = Mathf.Max(0, boom.intensity - dt * 260); boom.enabled = boom.intensity > 0; People(me, dt, al); Folk(dt); Things(dt); if (!me.dead && !bar) Lasers(me, A);
            foreach (var b in room.bullets) { double L = Math.Min(b.d, 2.8), h = b.low && b.d > 2.5 ? .95 : LASER_Y; fx.Tracer(V3.At(b.x - b.dx * L, b.y - b.dy * L, h), V3.At(b.x, b.y, h)); }
            for (int i = later.Count - 1; i >= 0; i--) if (time > later[i].t) { fx.Stain(later[i].x, later[i].y, later[i].s); later.RemoveAt(i); }
            fx.Update(dt, room, px, py, B == null);
        }
        /// <summary>Главное меню: низкая камера у обочины медленно идёт вдоль дороги.</summary>
        public void Title(float dt)
        {
            time += dt; frame++; Shader.SetGlobalFloat("_S20Time", (float)time); fx.Begin(); px = py = 50; world.Update(dt, px, py); Folk(dt); torch.enabled = near.enabled = boom.enabled = false; foreach (var p in pts) p.l.enabled = false;
            var sky = V3.Hex(wx.sky).linear * wx.skyI; var grd = V3.Hex(wx.grd).linear * wx.skyI; Shader.SetGlobalVector("_S20Sky", sky); Shader.SetGlobalVector("_S20Grd", grd); fx.amb = new Vector3(.62f, .55f, .48f);
            float k = calm ? 0 : Mathf.Sin((float)time * .07f); cam.fieldOfView = 40; cam.transform.position = V3.At(46 + k * 1.6, 62.5, 1.75); cam.transform.LookAt(V3.At(45.5 + k * .8, 44, 3.3)); Shader.SetGlobalMatrix("_S20VP", cam.projectionMatrix * cam.worldToCameraMatrix);
            Shader.SetGlobalVector("_S20P", V3.At(px, py, 1)); Shader.SetGlobalVector("_S20S0", new Vector4(0, -9, 0, 0)); Shader.SetGlobalVector("_S20S1", new Vector4(0, -9, 0, 0)); Shader.SetGlobalVector("_S20Cut", new Vector4(.001f, .001f, .001f, .001f)); Shader.SetGlobalVector("_S20Env", new Vector4(cam.aspect, 0, wx.wet, wx.wind)); fx.Update(dt, room, px, py, true);
        }
        void Camera(float dt, Player me, double yaw)
        {
            cam.fieldOfView = FOV; var g = me.p.equip[me.active]?.d; bool sn = g != null && (g.cls == "sniper" || g.cat == "optic") && !me.sprint; zoom += ((sn ? 1.2f : 1) * (bar ? .84f : 1) - zoom) * Mathf.Min(1, dt * 5); float z = zoom; double c = Math.Cos(yaw), s = Math.Sin(yaw);
            shake = Mathf.Max(0, shake - dt * 2.6f); kick = Mathf.Max(0, kick - dt * 6); float q = calm ? 0 : shake * shake * .35f, sx = (UnityEngine.Random.value - .5f) * q, sy = (UnityEngine.Random.value - .5f) * q, ah = AHEAD * (sn ? 1.7f : 1), back = BACK * z + (calm ? 0 : kick * .12f);
            cam.transform.position = V3.At(px - c * back + sx, py - s * back + sx, CAM_H * z + sy); cam.transform.LookAt(V3.At(px + c * ah + sx, py + s * ah + sy, .6)); var vp = cam.projectionMatrix * cam.worldToCameraMatrix; Shader.SetGlobalMatrix("_S20VP", vp); float asp = cam.aspect;
            Vector4 P(Vector3 w) { var h = vp * new Vector4(w.x, w.y, w.z, 1); return new Vector4(h.x / h.w * asp, h.y / h.w, h.w, 0); } bool inn = world.at != null || bar; float R = inn ? 5 : 10, k = Mathf.Min(1, dt * 6); cutA += ((inn ? .62f : .34f) - cutA) * k; cutB += ((inn ? .42f : .2f) - cutB) * k;
            Shader.SetGlobalVector("_S20S0", P(V3.At(px, py, 1.1))); { float far = bar ? 1.2f : R; Shader.SetGlobalVector("_S20S1", P(V3.At(px + c * far, py + s * far, .9))); } Shader.SetGlobalVector("_S20P", V3.At(px, py, 1)); Shader.SetGlobalVector("_S20Cut", new Vector4(cutA, cutB, cutA, inn ? cutB : 0)); Shader.SetGlobalVector("_S20Env", new Vector4(asp, bar ? 0 : 1, wx.wet, wx.wind));
        }
        void Folk(float dt)
        {
            foreach (var f in folk) { f.t += dt; var n = f.n; float to = !title && U.Dist(px, py, n.x, n.y) < 3.4 ? Mathf.Clamp((float)U.AngDiff(n.face, Math.Atan2(py - n.y, px - n.x)), -.9f, .9f) : Mathf.Sin(f.t * .4f) * .25f; f.look += (to - f.look) * Mathf.Min(1, dt * 4); f.a.rig.Update(dt, new Pose { x = n.x, y = n.y, yaw = n.face + f.look * (n.sit ? .15f : .5f), sit = n.sit, look = f.look, roll = -1, reload = -1, fireT = 9, meleeT = 9, hurtT = 9 }); }
        }
        /// <summary>Веер лучей от игрока: что не видно, затеняется шейдером.</summary>
        void Sight() { var sp = room.space; for (int i = 0; i < VIS_N; i++) { double a = (i + .5) / VIS_N * U.TAU - Math.PI; vis[i] = (float)sp.Ray(px, py, Math.Cos(a), Math.Sin(a), 40, 1.75, .6); } visTex.SetPixelData(vis, 0); visTex.Apply(false); }
        public bool Visible(double x, double y) { double dx = x - px, dy = y - py; int i = (int)Math.Floor((Math.Atan2(dy, dx) + Math.PI) / U.TAU * VIS_N) % VIS_N; return U.Hypot(dx, dy) < vis[i] + 1; }

        void Lamps(float dt)
        {
            float t = (float)time; var best = new List<Lamp>();
            foreach (var p in lamps) { p.d = U.Dist(p.l.x, p.l.y, px, py); if (p.d < 32) best.Add(p); float k = (float)p.l.flick; p.f = k == 0 ? 1 : k > .5f ? (Mathf.Sin(t * 23 + p.ph) + Mathf.Sin(t * 37 + p.ph * 2) + Mathf.Sin(t * 5.3f + p.ph) > 1.4f - k ? .12f : 1) : 1 - k * (.5f + .5f * Mathf.Sin(t * 11 + p.ph) * Mathf.Sin(t * 7.3f + p.ph)); }
            best.Sort((a, b) => a.d.CompareTo(b.d)); var top = best.Take(NL).ToList(); foreach (var p in pts) if (p.src != null && !top.Contains(p.src)) { p.k -= dt * 5; if (p.k <= 0) { p.src = null; p.k = 0; } }
            foreach (var l in top) if (!pts.Any(p => p.src == l)) { var p = pts.FirstOrDefault(q => q.src == null); if (p != null) { p.src = l; p.k = 0; p.l.color = V3.Hex(l.l.color); p.l.range = (float)l.l.r * 1.25f; p.l.transform.position = V3.At(l.l.x, l.l.y, l.l.h + (l.l.h < 1.2 ? .35 : bar ? .55 : -.08)); } }
            foreach (var p in pts) { if (p.src != null && top.Contains(p.src)) p.k = Mathf.Min(1, p.k + dt * 5); p.l.intensity = p.src != null ? p.k * (float)p.src.l.i * p.src.f * (bar ? 9 : night ? 9 : 8) : 0; p.l.enabled = p.l.intensity > .01f; }
            foreach (var p in best) fx.Glow(p.l.x, p.l.h, p.l.y, .8f * (float)p.l.i, p.c * 1.3f, .42f * p.f * Mathf.Clamp((float)(p.d - 1.2) / 2.5f, .05f, 1)); foreach (var p in fires) if (U.Dist(p.x, p.y, px, py) < 34) fx.Fire(p.x, p.y, dt);
        }
        void People(Player me, float dt, double al)
        {
            foreach (var n in room.npcs)
            {
                double D = U.Dist(n.x, n.y, px, py); if (D > 58 && !actors.ContainsKey(n.id)) continue; bool lying = n.dead && !actors.ContainsKey(n.id); var a = Get(n); if (D > 58) { a.vis = 0; a.rig.root.gameObject.SetActive(false); if (D > 90 && !n.dead) { Free(a); actors.Remove(n.id); } continue; }
                if ((frame + n.nid) % 3 == 0 || !a.lp) { a.lp = true; a.los = D < 2.4 || room.space.Sees(px, py, n.x, n.y, 1.75) || (n.dead && a.vis > .5f); } bool see = a.los && D < (night ? 26 : 44); a.seen = see ? .35f : a.seen - dt; a.vis = Mathf.Clamp01(a.vis + (a.seen > 0 ? dt * 7 : -dt * 5)); PoseOf(a, n, lying ? 1 : dt, al);
            }
            foreach (var p in room.players.Values) if (p != me) { var a = Get(p); Dress(a, p); a.vis = room.space.Sees(px, py, p.x, p.y, 1.75) ? 1 : 0; PoseOf(a, p, dt, al); }
        }
        /// <summary>Контейнеры, вещи на земле и метки над неосмотренным.</summary>
        void Things(float dt)
        {
            float t = (float)time;
            foreach (var c in room.conts)
            {
                double D = U.Dist(c.x, c.y, px, py); bool body = c.type == "body";
                if (c.type == "art")
                { // артефакт висит над землёй и медленно вращается
                    if (!boxes.TryGetValue(c.id, out var b)) { if (D > 50 || c.grid.items.Count == 0) continue; b = new Box { g = Thing(c.grid.items[0].id, .2f), c = Fx.Lin(Tier(c.tier)) }; boxes[c.id] = b; } bool on = D < 50; if (b.g.activeSelf != on) b.g.SetActive(on); if (!on) continue;
                    float hh = .6f + Mathf.Sin(t * 1.7f + (float)c.x) * .1f; b.g.transform.SetPositionAndRotation(V3.At(c.x, c.y, hh), Quaternion.Euler(t * 23, t * 40, 0)); fx.Glow(c.x, hh, c.y, 1.5f + Mathf.Sin(t * 3) * .2f, b.c, .8f); continue;
                }
                if (!body)
                {
                    if (!boxes.TryGetValue(c.id, out var b))
                    {
                        if (D > 60) continue; var m = lib.props.Get(c.type == "packdrop" ? "packdrop|" + c.tier : $"cont|{c.type}|{(c.opened ? 1 : 0)}"); var g = new GameObject(c.type); g.transform.SetParent(root, false); b = new Box { g = g, f = g.AddComponent<MeshFilter>(), open = c.opened }; b.f.sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = lib.Prop; bool pk = c.type == "packdrop"; g.transform.SetPositionAndRotation(V3.At(c.x, c.y, pk ? .16 : 0), V3.Yaw(c.rot) * (pk ? Quaternion.Euler(0, 0, 77) : Quaternion.identity)); boxes[c.id] = b;
                    }
                    if (b.open != c.opened && c.type != "packdrop" && c.type != "ground") { b.open = c.opened; b.f.sharedMesh = lib.props.Get($"cont|{c.type}|{(c.opened ? 1 : 0)}"); }
                }
                if (!bar && D < 11 && (!c.searched || c.grid.items.Count > 0) && Visible(c.x, c.y)) { float k = Mathf.Min(1, (11 - (float)D) / 3), p = .55f + .45f * Mathf.Sin(t * 3 + (float)c.x); fx.Glow(c.x, body ? .7 : c.type == "ground" ? .35 : 1.1, c.y, .32f, c.searched ? new Vector3(.7f, .75f, .7f) : new Vector3(1.6f, 1.35f, .7f), k * p * .75f); }
            }
            if (room is RaidRoom rr)
            {
                foreach (var q in rr.marks) { double D = U.Dist(q.x, q.y, px, py); if (!marks.TryGetValue(q.id, out var g)) { if (D > 50) continue; marks[q.id] = g = Thing(q.item, .3f); g.transform.position = V3.At(q.x, q.y, .3); } bool on = D < 50; if (g.activeSelf != on) g.SetActive(on); if (!on) continue; fx.Glow(q.x, .4, q.y, 1.3f, new Vector3(1.6f, .5f, .25f), .5f + .3f * Mathf.Sin(t * 4)); fx.Beacon(q.x, q.y); }
                if (frame % 30 == 0) foreach (var id in marks.Keys.Where(k => !rr.marks.Any(q => q.id == k)).ToList()) { UnityEngine.Object.Destroy(marks[id]); marks.Remove(id); }
            }
            if (frame % 30 == 0) foreach (var id in boxes.Keys.Where(k => !room.conts.Any(c => c.id == k)).ToList()) { UnityEngine.Object.Destroy(boxes[id].g); boxes.Remove(id); }
        }
        static Color Tier(int t) => V3.Hex(Data.tiers[t].hex);
        /// <summary>Предмет в мире, подогнанный по размеру: r — радиус в метрах.</summary>
        GameObject Thing(string id, float r) { var m = lib.actors.Get("item|" + id); var g = new GameObject(id); g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = lib.Item; if (m) g.transform.localScale = Vector3.one * (r / Mathf.Max(.001f, m.bounds.extents.magnitude * .85f)); return g; }
        /// <summary>ЛЦУ всех вооружённых. Луч врага виден и тогда, когда сам враг скрыт, если игрок видит часть луча.</summary>
        void Lasers(Player me, Actor A)
        {
            void One(Ent e, Actor a, ItemDef gun, float k)
            {
                double yaw = a.s.yaw, cx = Math.Cos(yaw), cy = Math.Sin(yaw), max = Math.Min(gun.range * 1.2, 34), L = room.space.Ray(a.s.x, a.s.y, cx, cy, max, 1.2);
                void Test(Ent o) { if (o == e || o.dead) return; double x = o.x - a.s.x, y = o.y - a.s.y, t = x * cx + y * cy; if (t < .4 || t > L) return; if (Math.Abs(x * cy - y * cx) < o.r) L = Math.Max(.5, t - .3); } foreach (var n in room.npcs) Test(n); foreach (var p in room.players.Values) Test(p);
                if (e != me && a.vis < .4f) { bool ok = false; for (int i = 1; i <= 5 && !ok; i++) ok = Visible(a.s.x + cx * L * i / 5, a.s.y + cy * L * i / 5); if (!ok) return; }
                var m = a.rig.meta; var from = V3.At(a.s.x + cx * .8, a.s.y + cy * .8, LASER_Y); if (m != null && a.rig.root.gameObject.activeSelf && (m.laser ?? m.muzzle) is Vector3 q) from = a.man.GunPoint(q); if (L < 1) return; fx.Laser(from, V3.At(a.s.x + cx * L, a.s.y + cy * L, LASER_Y - Math.Min(.25, L * .01)), Fx.Lin(V3.Hex(Data.tiers[gun.tier].hex)), k);
            }
            var d = me.p.equip[me.active]?.d; if (d?.cat == "weapon" && !me.sprint && me.roll == null && me.use == null && me.reload == null) One(me, A, d, 1);
            foreach (var n in room.npcs) if (n.gun != null && !n.dead && !(n.reload > 0) && actors.TryGetValue(n.id, out var a) && U.Dist(n.x, n.y, px, py) < 45) One(n, a, n.gun, n.target != null ? 1 : .6f);
        }
        /// <summary>Место точки мира на экране: 0..1 слева направо и сверху вниз; z меньше нуля, если точка за камерой.</summary>
        public float VisOf(string id) => actors.TryGetValue(id, out var a) ? a.vis : 0;
        public Vector3 Project(double x, double y, double h) { var v = cam.WorldToViewportPoint(V3.At(x, y, h)); return new Vector3(v.x, 1 - v.y, v.z); }

        /* ---------- События комнаты ---------- */
        public void Event(Ev e, Player me)
        {
            if (e.t != "shot" && e.t != "impact" && e.t != "hit" && e.t != "death" && e.t != "roll" && e.t != "drop" && e.t != "probe" && e.t != "playerdeath" && e.t != "zap") return; if (U.Dist(e.x, e.y, px, py) > 46) return;
            switch (e.t)
            {
                case "shot":
                    {
                        var p = V3.At(e.x, e.y, LASER_Y); if (actors.TryGetValue(e.who, out var a) && a.rig.meta?.muzzle is Vector3 m && a.vis > .3f && a.man.GunShown) p = a.man.GunPoint(m); fx.Shot(p.x, p.y, -p.z, e.yaw, e.cls, e.silent); if (!e.silent) { boom.transform.position = p + Vector3.up * .3f; boom.intensity = 20; }
                        if (e.who == me.id) { shake = Mathf.Min(1, shake + (e.cls == "shotgun" ? .55f : e.cls == "sniper" ? .6f : e.cls == "pistol" ? .22f : .2f)); kick = Mathf.Min(1.5f, kick + .5f); } break;
                    }
                case "zap": fx.Zap(e.x, e.y, e.r); break;
                case "impact": fx.Impact(e.x, UnityEngine.Random.Range(.8f, 1.5f), e.y, e.dx, e.dy); break;
                case "hit": fx.Hit(e.x, 1.15, e.y, e.dx, e.dy, e.blood, e.dmg > 40); if (e.player && e.who == me.id) shake = Mathf.Min(1, shake + .5f); break;
                case "death": { var n = room.npcs.Find(q => q.id == e.who); if (n != null && actors.TryGetValue(e.who, out var a)) a.fall = e.dx * Math.Cos(n.yaw) + e.dy * Math.Sin(n.yaw) > 0 ? -1 : 1; fx.Stain(e.x, e.y, 1.5f); later.Add((time + .5, e.x + .3, e.y + .2, 1.9f, n)); break; }
                case "roll": fx.Dust(e.x, e.y, 7, .9f); break; case "drop": fx.Dust(e.x, e.y, 3, .5f); break; case "probe": for (int i = 0; i < 3; i++) fx.Dust(e.x, e.y, 9, 2.4f); break;
                case "playerdeath": fx.Stain(e.x, e.y, 1.8f); shake = 1; break;
            }
        }
    }
}
