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
        /// <summary>Погода: солнце (цвет, сила, направление), свет неба (верх, низ, сила), туман (цвет, плотность), само небо (зенит, облака; порог облачности, плотность, звёзды, диск), ветер, мокрость.</summary>
        sealed class Weather { public string sun, sky, grd, fog, zen, cloud; public float sunI, skyI, fogD, wind, wet; public Vector3 dir; public Vector4 cover; }
        static readonly Dictionary<string, Weather> WEATHER = new Dictionary<string, Weather>
        {
            ["overcast"] = new Weather { sun = "#fff0d8", sunI = 1.55f, dir = new Vector3(.62f, .8f, .4f), sky = "#c3d0d2", grd = "#6a6048", skyI = 1.0f, fog = "#8f9a94", fogD = .0062f, zen = "#75878f", cloud = "#a9aea8", cover = new Vector4(.36f, .9f, 0, .25f), wind = 1 },
            ["fog"] = new Weather { sun = "#f0ead8", sunI = .6f, dir = new Vector3(.4f, 1, .3f), sky = "#cfd6d2", grd = "#77705c", skyI = 1.25f, fog = "#a3aaa2", fogD = .026f, zen = "#99a19b", cloud = "#a8aea6", cover = new Vector4(.4f, .25f, 0, 0), wind = .45f, wet = .35f },
            ["rain"] = new Weather { sun = "#d8e2e6", sunI = .5f, dir = new Vector3(.35f, 1, .45f), sky = "#a9bbc2", grd = "#57534a", skyI = 1.3f, fog = "#717e80", fogD = .0115f, zen = "#4f5b60", cloud = "#737f81", cover = new Vector4(.3f, .95f, 0, 0), wind = 1.8f, wet = 1 },
            ["sunset"] = new Weather { sun = "#ffb070", sunI = 2.3f, dir = new Vector3(.95f, .42f, .3f), sky = "#a7b4c4", grd = "#6b5040", skyI = .78f, fog = "#b58f6c", fogD = .0065f, zen = "#4f6787", cloud = "#c79a80", cover = new Vector4(.47f, .85f, 0, 1.6f), wind = .8f },
            ["night"] = new Weather { sun = "#8fb2de", sunI = .5f, dir = new Vector3(-.5f, .9f, .4f), sky = "#4a627e", grd = "#2b2f27", skyI = .8f, fog = "#131b21", fogD = .014f, zen = "#070c12", cloud = "#161f27", cover = new Vector4(.48f, .8f, 1, 1.1f), wind = .7f, wet = .2f },
            ["bar"] = new Weather { sun = "#000000", sunI = 0, dir = new Vector3(0, 1, .01f), sky = "#9a7f5e", grd = "#5c4731", skyI = 1.35f, fog = "#0c0b0a", fogD = .004f, zen = "#000000", cloud = "#000000", wind = 0 },
        };
        const int NL = 14, NSH = 4; const float FAR = 420;
        sealed class Actor { public Rig rig; public Humanoid man => rig as Humanoid; public Material mat; public float fall = 1, dim, wait; public bool los, on = true; public Pose s; public string dress; }
        sealed class Lamp { public LightSpec l; public Vector3 c; public float ph, f; public double d; }
        sealed class PLight { public Light l; public Lamp src; public float k; }
        sealed class Box { public GameObject g; public MeshFilter f; public bool open; public Vector3 c; }
        /// <summary>Человек, который стоит или сидит на месте: торговец, посетитель, сталкер на заставке.</summary>
        sealed class Still { public Folk n; public Actor a; public float t, look; }

        readonly Lib lib; readonly Transform root; public readonly Camera cam; readonly Light sun, torch, boom, near; readonly PLight[] pts = new PLight[NL]; public readonly Fx fx; readonly Material sky;
        public World world; Room room; Weather wx; readonly List<Still> folk = new List<Still>(); readonly Dictionary<int, GameObject> marks = new Dictionary<int, GameObject>(); bool bar; readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>(); readonly Dictionary<int, Box> boxes = new Dictionary<int, Box>(); readonly List<(double t, double x, double y, float s, Npc n)> later = new List<(double, double, double, float, Npc)>(); List<Lamp> lamps = new List<Lamp>(); readonly List<Prop> fires = new List<Prop>();
        /// <summary>Откуда трассер выходит на самом деле: сдвиг дула относительно линии пули.</summary>
        Dictionary<int, Vector3> offs = new Dictionary<int, Vector3>(), offs2 = new Dictionary<int, Vector3>();
        float shake, dark, torchK, dip, dipV, roll, flash, deadT, trav; int frame; bool night; double time; public double px, py, pz; public bool calm; Vector2 flinch;
        public Settings set; public Hands hands { get; private set; }
        /// <summary>Фонарь: null, если он включается сам.</summary>
        public bool? torchWant; public bool TorchOn => torchK > .3f;
        /// <summary>На что смотрит перекрестие: расстояние и живая цель.</summary>
        public double aimDist = 200; public Ent aimed; Vector3 aimDir, eye;
        /// <summary>Поворот головы от туловища вправо и вверх, радианы. Оружие и пули остаются там, куда смотрит туловище: aimDir и body. Камера смотрит вдоль look.</summary>
        public Vector2 head; Vector3 look; Quaternion body = Quaternion.identity;
        /// <summary>Вертикальный угол обзора в этом кадре, градусы.</summary>
        public float fov = 58; public bool title => room is MenuRoom; public Room Shown => room;
        /// <summary>Нога игрока, которая коснулась земли в этом кадре, или −1.</summary>
        public int playerStep = -1;

        public View(Lib lib, Transform parent)
        {
            this.lib = lib; root = new GameObject("Сцена").transform; root.SetParent(parent, false); var c = new GameObject("Камера"); c.transform.SetParent(root, false); cam = c.AddComponent<Camera>(); cam.nearClipPlane = .04f; cam.farClipPlane = FAR; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true; c.AddComponent<AudioListener>(); World.Cull(cam, 1);
            var a = cam.GetUniversalAdditionalCameraData(); a.renderPostProcessing = true; a.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; a.antialiasingQuality = AntialiasingQuality.High; a.dithering = true; a.requiresDepthTexture = true;
            var vol = new GameObject("Картинка").AddComponent<Volume>(); vol.transform.SetParent(root, false); vol.isGlobal = true; vol.sharedProfile = Resources.Load<VolumeProfile>("Look"); if (vol.profile.TryGet(out adj)) expo = adj.postExposure.value;
            Light L(string n, LightType t, LightShadows s) { var g = new GameObject(n); g.transform.SetParent(root, false); var l = g.AddComponent<Light>(); l.type = t; l.shadows = s; if (s != LightShadows.None) casters.Add(l); l.intensity = 0; g.AddComponent<UniversalAdditionalLightData>(); return l; }
            sky = Lib.New("Sky"); sun = L("Солнце", LightType.Directional, LightShadows.Soft); sun.shadowStrength = 1; RenderSettings.sun = sun; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = Color.black; RenderSettings.fog = false; RenderSettings.skybox = sky; RenderSettings.reflectionIntensity = 0;
            // Фонарь стоит в шести метрах за спиной: вблизи он не выжигает картинку. Тени спрятаны за предметами и не считаются
            torch = L("Фонарь", LightType.Spot, LightShadows.None); torch.range = 64; torch.spotAngle = 42; torch.innerSpotAngle = 10; torch.color = V3.Hex("#fff1d6"); boom = L("Вспышка", LightType.Point, LightShadows.None); boom.range = 13; boom.color = V3.Hex("#ffb060"); near = L("Отсвет фонаря", LightType.Point, LightShadows.None); near.range = 6; near.color = V3.Hex("#ffe6bd");
            for (int i = 0; i < NL; i++) { var l = L("Лампа " + i, LightType.Point, i < NSH ? LightShadows.Soft : LightShadows.None); l.shadowNearPlane = .25f; pts[i] = new PLight { l = l }; }
            fx = new Fx(lib, root); hands = new Hands(lib, cam);
            // Вторая камера снимает картинку для оптики. Обработку кадра она не делает: линза попадает в основной кадр и обрабатывается вместе с ним
            var o = new GameObject("Оптика"); o.transform.SetParent(c.transform, false); scope = o.AddComponent<Camera>(); scope.enabled = false; scope.nearClipPlane = .06f; scope.farClipPlane = FAR; scope.allowHDR = true; scope.depth = cam.depth - 1; scope.cullingMask = ~(1 << Hands.LAYER); scope.aspect = 1; World.Cull(scope, 1); Shader.SetGlobalFloat("_S20Lens", 1e6f);
            var b = scope.GetUniversalAdditionalCameraData(); b.renderPostProcessing = false; b.antialiasing = AntialiasingMode.None; b.requiresDepthTexture = true;
        }
        /// <summary>Камера оптики. Включена, только пока игрок смотрит в прицел.</summary>
        public readonly Camera scope; RenderTexture pic; int warm;
        void Scope(float v)
        {
            bool on = hands.Scoped || warm > 0; if (warm > 0) warm--; world.lens = on ? scope : null; if (scope.enabled != on) { scope.enabled = on; if (!on) Shader.SetGlobalFloat("_S20Lens", 1e6f); } if (!on) { hands.Picture(pic, false); return; }
            int n = Mathf.Clamp(Mathf.RoundToInt(Screen.height * Sight.SIZE * 1.2f), 256, 1536); if (!pic || pic.width != n) { if (pic) { scope.targetTexture = null; pic.Release(); UnityEngine.Object.Destroy(pic); } pic = new RenderTexture(n, n, 24, RenderTextureFormat.DefaultHDR) { name = "Картинка в прицеле", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; }
            scope.targetTexture = pic; scope.aspect = 1; scope.clearFlags = cam.clearFlags; scope.backgroundColor = cam.backgroundColor; float z = hands.Scoped ? hands.sight.zoom : 4, t = Mathf.Tan(v * Mathf.Deg2Rad / 2) * Sight.SIZE / z; scope.fieldOfView = 2 * Mathf.Atan(t) * Mathf.Rad2Deg; World.Cull(scope, z);
            Shader.SetGlobalFloat("_S20Lens", .5f / t + .5f / Mathf.Tan(fov * Mathf.Deg2Rad / 2)); hands.Picture(pic, hands.sight.lit || night || dark > .5f);
        }

        ColorAdjustments adj; float expo, bright; /// <summary>Яркость из настроек, от −1 до 1.</summary>
        public void Bright(float v) => bright = v;
        readonly List<Light> casters = new List<Light>();
        /// <summary>Качество теней из настроек: 0 без теней, 1 только солнце, 2 все лампы.</summary>
        public void Shadows(int q) { foreach (var l in casters) l.shadows = q == 0 || (q == 1 && l.type == LightType.Point) ? LightShadows.None : LightShadows.Soft; }

        public void Load(Room r)
        {
            Clear(); room = r; V3.land = r.map.land; bar = r.kind == "bar"; { var inf = r.map.areas?.Find(a => a.infected); Shader.SetGlobalVector("_S20Inf", inf != null ? new Vector4((float)inf.x, -(float)inf.y, (float)inf.r, 1) : Vector4.zero); }
            if (r.map.act != null) foreach (var a in r.map.act) if (a.npc != null) { var n = a.npc; var m = Lib.New("Actor"); var h = new Humanoid(lib, m, root, n.outfit, Math.Max(1, n.tier)); if (n.pack > 0) h.SetPack(n.pack); if (n.gun != null) h.SetGun(Data.items[n.gun + "_" + n.gunTier]); folk.Add(new Still { n = n, a = new Actor { rig = h, mat = m }, t = UnityEngine.Random.value * 9 }); }
            world = new World(r.map, lib, root); SetWeather(); World.Cull(cam, 1); warm = r.kind == "bar" ? 0 : 3;
            frame = 0; shake = dip = dipV = roll = flash = deadT = 0; flinch = default; later.Clear(); foreach (var n in r.npcs) if (n.dead) later.Add((time + .1, n.x + .3, n.y + .2, 1.9f, n)); // после возврата в рейд
            lamps = r.map.lights.Select(l => new Lamp { l = l, c = Fx.Lin(V3.Hex(l.color)), ph = UnityEngine.Random.value * 9 }).ToList(); fires.Clear(); fires.AddRange(r.map.props.Where(p => p.t == "fire")); hands.root.gameObject.SetActive(!title);
        }
        /// <summary>Свет, туман, небо и осадки. Меню разработчика меняет погоду на ходу, поэтому это отдельно от постройки сцены.</summary>
        public void SetWeather()
        {
            var r = room; wx = WEATHER.TryGetValue(r.map.weather, out var w) ? w : WEATHER["overcast"]; night = r.map.weather == "night"; Shader.SetGlobalVector("_S20Env", new Vector4(28, 42, wx.wet, wx.wind)); sun.color = V3.Hex(wx.sun); sun.intensity = wx.sunI; var sd = new Vector3(wx.dir.x, wx.dir.y, -wx.dir.z).normalized; sun.transform.rotation = Quaternion.LookRotation(-sd);
            const float fk = .62f; var f = V3.Hex(wx.fog).linear * fk; Shader.SetGlobalVector("_S20Fog", new Vector4(f.r, f.g, f.b, wx.fogD)); Color Sky(string k) { var o = V3.Hex(k).linear * fk; o.a = 1; return o.gamma; } sky.SetColor("_Zen", Sky(wx.zen)); sky.SetColor("_Cloud", Sky(wx.cloud)); sky.SetColor("_Sun", V3.Hex(wx.sun)); sky.SetVector("_Dir", sd); sky.SetVector("_Cover", wx.cover); cam.clearFlags = bar ? CameraClearFlags.SolidColor : CameraClearFlags.Skybox; cam.backgroundColor = Color.black;
            fx.Reset(r.map, r); dark = -1; torchK = 0; torchWant = null;
        }
        public void Clear() { world?.Dispose(); world = null; foreach (var a in actors.Values) Free(a); actors.Clear(); foreach (var f in folk) Free(f.a); folk.Clear(); foreach (var m in marks.Values) UnityEngine.Object.Destroy(m); marks.Clear(); foreach (var b in boxes.Values) UnityEngine.Object.Destroy(b.g); boxes.Clear(); offs.Clear(); aimed = null; foreach (var p in pts) { p.src = null; p.k = 0; p.l.intensity = 0; } room = null; }
        void Free(Actor a) { a.rig.Destroy(); UnityEngine.Object.Destroy(a.mat); }

        /* ---------- Фигуры ---------- */
        Actor Get(Ent e)
        {
            if (actors.TryGetValue(e.id, out var a)) return a; var m = Lib.New("Actor"); var n = e as Npc; a = new Actor { mat = m }; float k = n != null && n.d.scale > 0 ? (float)n.d.scale : 1;
            if (n == null) a.rig = new Humanoid(lib, m, root);
            else if (n.d.rig == "dog" || n.d.rig == "hog") a.rig = new Quadruped(lib, m, root, n.d.rig);
            else if (n.d.outfit == "double") { var ar = n.kit?.armor != null ? Data.items[n.kit.armor] : Data.items["combat_5"]; var h = new Humanoid(lib, m, root, ar.@base, ar.tier, 0, k); if (n.kit?.pack != null) h.SetPack(Data.items[n.kit.pack].tier); a.rig = h; } // Дублёр одет в то, что вы потеряли
            else a.rig = new Humanoid(lib, m, root, n.d.outfit, n.d.tier, n.nid % 3, k);
            if (n?.gun != null) a.man?.SetGun(n.gun); actors[e.id] = a; return a;
        }
        static void Dress(Actor a, Player e)
        {
            var q = e.p.equip; string k = e.active + q["armor"]?.id + q["pack"]?.id + q[e.active]?.id + string.Join("+", q[e.active]?.mods ?? Array.Empty<string>()); if (a.dress == k) return; a.dress = k; var ar = q["armor"]?.d; var h = a.man; if (ar != null) h.SetOutfit(ar.@base, ar.tier); else h.SetOutfit("bare"); h.SetPack(q["pack"]?.d.tier ?? 0); h.SetGun(q[e.active]?.d, q[e.active]?.mods);
        }
        void PoseOf(Actor a, Ent e, float dt, double al)
        {
            var p = e as Player; var n = e as Npc; double f = p != null ? p.face : e.yaw, x = U.Lerp(e.px, e.x, al), y = U.Lerp(e.py, e.y, al), v = U.Hypot(e.vx, e.vy); bool beast = n != null && n.gun == null;
            if (p != null) { x += p.ox; y += p.oy; } // поправка сервера расходится за несколько кадров, без рывка
            a.s = new Pose { x = x, y = y, z = U.Lerp(e.pz, e.z, al) + (p?.oz ?? 0), yaw = e.pface + U.AngDiff(e.pface, f) * al, pitch = (float)e.pitch, crouch = (float)U.Lerp(e.pcrouch, e.crouch, al), lean = p != null ? (float)(p.lean / Room.LEAN) : 0, vx = e.vx, vy = e.vy, speed = p != null && p.air ? 0 : v, sprint = p != null ? p.sprint : n.gun != null && v > 4.6, reload = p != null ? p.reload != null ? (float)(p.reload.t / p.reload.total) : -1 : n.reload > 0 ? .5f : -1, fireT = (float)e.fireT, meleeT = (float)e.meleeT, hurtT = (float)e.hurtT, wind = n != null ? (float)n.wind : 0, dead = e.dead, beast = beast, crawl = n != null && n.d.crawl, hunch = beast ? .25f : 0, using_ = p?.use != null, fall = a.fall };
            a.rig.Update(dt, a.s); if ((frame + (n?.nid ?? 0)) % 10 == 0) { float d = World.Dim(world.Inside(x, y)); if (d != a.dim) a.mat.SetFloat("_Dim", a.dim = d); } if (n != null && n.d.cloak) { float cl = !e.dead ? Mathf.Clamp((float)n.cloak, .06f, 1) : 1; a.rig.SetShadow(cl > .5f); a.mat.SetFloat("_Fade", cl); } a.mat.SetFloat("_Flash", e.dead ? 0 : Mathf.Max(0, 1 - (float)e.hurtT / .14f));
        }
        void Show(Actor a, bool on) { if (a.on == on) return; a.on = on; a.rig.root.gameObject.SetActive(on); }

        /* ---------- Кадр ---------- */
        public void Render(float dt, Player me, double yaw, double pitch, double al)
        {
            time += dt; frame++; Shader.SetGlobalFloat("_S20Time", (float)time); fx.Begin(); var A = Get(me); if (!A.on) Show(A, true); Dress(A, me); PoseOf(A, me, dt, al); if (A.man != null && frame % 20 == 1) A.rig.Cast(ShadowCastingMode.ShadowsOnly); playerStep = me.air || me.climb != null ? -1 : A.rig.step; px = A.s.x; py = A.s.y; pz = A.s.z;
            Shader.SetGlobalVector("_S20P", V3.At(px, py, pz)); Shader.SetGlobalVector("_S20Ey", cam.transform.position); Shader.SetGlobalFloat("_S20Bare", set.leaves ? 0 : 1); world.grassR = set.grass; world.Update(eye, px, py); var B = world.at; float dk = World.Dim(B); dark = dark < 0 ? dk : dark + (dk - dark) * Mathf.Min(1, dt * 3); Camera(dt, me, A, yaw, pitch, al);
            // Свет неба один на всех, сколько его доходит в помещение, знают сами материалы. Глаза привыкают к темноте
            var s = V3.Hex(wx.sky).linear * wx.skyI; var g = V3.Hex(wx.grd).linear * wx.skyI; Shader.SetGlobalVector("_S20Sky", s); Shader.SetGlobalVector("_S20Grd", g); float q = wx.sunI * .45f * (1 - dark), am = 1 - dark * .8f; var sc = V3.Hex(wx.sun).linear; fx.amb = new Vector3(s.r * am + sc.r * q, s.g * am + sc.g * q, s.b * am + sc.b * q); if (adj) adj.postExposure.value = expo + bright + Mathf.Min(.45f, dark * .8f);
            bool lamp = torchWant ?? (night || dark > .62f); torchK += ((me.dead || bar || !lamp ? 0 : 1) - torchK) * Mathf.Min(1, dt * 10); torch.enabled = near.enabled = torchK > .02f; torch.intensity = torchK * Mathf.Lerp(270, 105, dark / .82f); near.intensity = torchK * .9f; var ct = cam.transform; { var tq = Quaternion.Slerp(torch.transform.rotation, Quaternion.LookRotation(aimDir), 1 - Mathf.Exp(-dt * 26)); torch.transform.SetPositionAndRotation(ct.position + body * new Vector3(.1f, -.08f, 0) - tq * Vector3.forward * 6, tq); } near.transform.position = ct.position + body * new Vector3(0, .35f, .7f);
            Lamps(dt); boom.intensity = Mathf.Max(0, boom.intensity - dt * 300); boom.enabled = boom.intensity > 0; People(me, dt, al); Folk(dt); Things(dt); if (!me.dead && !bar) Lasers(me); Tracers(me);
            if (flash > 0) { flash -= dt; fx.Muzzle(hands.Muzzle, aimDir, me.p.equip[me.active]?.d.cls, (.7f + UnityEngine.Random.value * .5f) * (hands.Scoped ? .5f : 1)); }
            for (int i = later.Count - 1; i >= 0; i--) if (time > later[i].t) { fx.Stain(later[i].x, later[i].y, later[i].s); later.RemoveAt(i); }
            fx.Update(dt, room, px, py, eye, B == null);
        }
        /// <summary>Главное меню: низкая камера у обочины медленно идёт вдоль дороги.</summary>
        public void Title(float dt)
        {
            time += dt; frame++; Shader.SetGlobalFloat("_S20Time", (float)time); fx.Begin(); px = py = 50; pz = 0; world.grassR = 42; Folk(dt); torch.enabled = near.enabled = boom.enabled = false; foreach (var p in pts) p.l.enabled = false;
            var s = V3.Hex(wx.sky).linear * wx.skyI; var g = V3.Hex(wx.grd).linear * wx.skyI; Shader.SetGlobalVector("_S20Sky", s); Shader.SetGlobalVector("_S20Grd", g); fx.amb = new Vector3(.62f, .55f, .48f); if (adj) adj.postExposure.value = expo + bright;
            float k = calm ? 0 : Mathf.Sin((float)time * .07f); cam.fieldOfView = fov = 40; cam.transform.position = eye = V3.At(46 + k * 1.6, 62.5, 1.75); cam.transform.LookAt(V3.At(45.5 + k * .8, 44, 3.3)); World.Cull(cam, 1.5f); world.zoom = world.wide = 1.5f; world.lens = null; scope.enabled = false; world.Update(eye, px, py); Shader.SetGlobalVector("_S20P", V3.At(px, py, 0)); fx.Update(dt, room, px, py, eye, true);
        }
        /// <summary>Угол по вертикали для заданного угла по горизонтали на экране 16:9.</summary>
        public static float Vertical(float h) => 2 * Mathf.Atan(Mathf.Tan(h * Mathf.Deg2Rad / 2) * 9 / 16) * Mathf.Rad2Deg;
        /// <summary>Во сколько раз прицел приближает прямо сейчас.</summary>
        public float zoom = 1;
        void Camera(float dt, Player me, Actor A, double yaw, double pitch, double al)
        {
            double cr = U.Lerp(me.pcrouch, me.crouch, al), ln = U.Lerp(me.plean, me.lean, al), h = U.Lerp(Room.EYE, Room.EYE_LOW, cr) - Math.Abs(ln) * .12, sn = Math.Sin(yaw), cs = Math.Cos(yaw); var T = cam.transform; float bob = calm ? 0 : set.bob, go = me.air ? 0 : Mathf.Clamp01((float)me.speed / 4.2f), ads = hands.ads, amp = go * bob * (1 - ads * .85f) * Mathf.Lerp(1, 1.8f, me.sprint ? 1 : 0), st = A.man?.Stride ?? 0;
            trav += (amp - trav) * Mathf.Min(1, dt * 9); float bx = Mathf.Sin(st * Mathf.PI * 2) * .016f * trav, by = -Mathf.Abs(Mathf.Cos(st * Mathf.PI * 2)) * .026f * trav;
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .01f) { float q = Mathf.Min(left, .01f); dipV += (-dip * 190 - dipV * 20) * q; dip += dipV * q; }
            // Наклон головы: выглядывание, перелезание, поворот на бегу
            float want = -(float)(ln / Room.LEAN) * 11 + (me.climb != null && !calm ? 5 * set.bob * Mathf.Sin((float)(me.climb.t / me.climb.T) * Mathf.PI) : 0) - (calm ? 0 : (float)(me.vx * -sn + me.vy * cs) * .22f); roll += (want - roll) * Mathf.Min(1, dt * 12); flinch *= Mathf.Exp(-dt * 9); shake = Mathf.Max(0, shake - dt * 2.4f); float sh = calm ? 0 : shake * shake * 1.5f, t = (float)time;
            var p = V3.At(px - sn * (ln + bx), py + cs * (ln + bx), pz + h + by + dip); float extra = 0; if (me.dead) { deadT += dt; float k = Mathf.Clamp01(deadT / .75f); k = k * k; p.y = Mathf.Lerp(p.y, Mathf.Max((float)pz, V3.Ground(px, py)) + .24f, k); extra = 62 * k; } else deadT = 0;
            var jolt = Quaternion.Euler(sh * (Mathf.PerlinNoise(t * 21, 0) - .5f) * 2 + flinch.y, sh * (Mathf.PerlinNoise(0, t * 21) - .5f) * 2 + flinch.x, roll + extra + sh * (Mathf.PerlinNoise(t * 17, 9) - .5f) * 2);
            eye = p; look = aimDir = V3.Dir(yaw, pitch); body = Quaternion.LookRotation(aimDir) * jolt; bool turned = head != default; if (turned) look = V3.Dir(yaw + head.x, pitch + head.y); T.SetPositionAndRotation(p, turned ? Quaternion.LookRotation(look) * jolt : body); hands.Face(body, turned);
            // Оптика увеличивает только в линзе, остальной кадр почти не меняется
            float aim = ads * ads * (3 - 2 * ads); zoom = hands.def != null && ads > 0 ? Mathf.Pow(hands.sight.zoom, aim) : 1; float all = hands.def != null && hands.sight.scope ? Mathf.Pow(1.12f, aim) : zoom, v = Vertical(set.fov); fov = 2 * Mathf.Atan(Mathf.Tan(v * Mathf.Deg2Rad / 2) / all) * Mathf.Rad2Deg; cam.fieldOfView = fov; world.zoom = zoom; if (Mathf.Abs(all - world.wide) > .02f) { world.wide = all; World.Cull(cam, all); }
            if (!me.dead) aimDist = room.Trace(me, p.x, -p.z, p.y, aimDir.x, -aimDir.z, aimDir.y, 220, out aimed); else aimed = null; if (aimed is Npc n && n.cloak < .4) aimed = null;
            hands.Lens(fov); hands.Dim(dark); hands.Update(dt, me, al, st, yaw, pitch, (float)aimDist, bob, bar); Scope(v);
        }
        void Folk(float dt)
        {
            foreach (var f in folk) { f.t += dt; var n = f.n; float to = !title && U.Dist(px, py, n.x, n.y) < 3.4 ? Mathf.Clamp((float)U.AngDiff(n.face, Math.Atan2(py - n.y, px - n.x)), -.9f, .9f) : Mathf.Sin(f.t * .4f) * .25f; f.look += (to - f.look) * Mathf.Min(1, dt * 4); f.a.rig.Update(dt, new Pose { x = n.x, y = n.y, z = V3.Ground(n.x, n.y), yaw = n.face + f.look * (n.sit ? .15f : .5f), sit = n.sit, look = f.look, reload = -1, fireT = 9, meleeT = 9, hurtT = 9 }); }
        }

        void Lamps(float dt)
        {
            float t = (float)time; var best = new List<Lamp>(); double lx = look.x, ly = -look.z;
            foreach (var p in lamps) { double dx = p.l.x - px, dy = p.l.y - py, d = U.Hypot(dx, dy); if (d > 60) continue; p.d = d * (dx * lx + dy * ly < -2 ? 1.8 : 1); best.Add(p); float k = (float)p.l.flick; p.f = k == 0 ? 1 : k > .5f ? (Mathf.Sin(t * 23 + p.ph) + Mathf.Sin(t * 37 + p.ph * 2) + Mathf.Sin(t * 5.3f + p.ph) > 1.4f - k ? .12f : 1) : 1 - k * (.5f + .5f * Mathf.Sin(t * 11 + p.ph) * Mathf.Sin(t * 7.3f + p.ph)); }
            best.Sort((a, b) => a.d.CompareTo(b.d)); var top = best.Take(NL).ToList(); foreach (var p in pts) if (p.src != null && !top.Contains(p.src)) { p.k -= dt * 5; if (p.k <= 0) { p.src = null; p.k = 0; } }
            foreach (var l in top) if (!pts.Any(p => p.src == l)) { var p = pts.FirstOrDefault(q => q.src == null); if (p != null) { p.src = l; p.k = 0; p.l.color = V3.Hex(l.l.color); p.l.range = (float)l.l.r * 1.25f; p.l.transform.position = V3.On(l.l.x, l.l.y, l.l.h + (l.l.h < 1.2 ? .35 : -.08)); } }
            foreach (var p in pts) { if (p.src != null && top.Contains(p.src)) p.k = Mathf.Min(1, p.k + dt * 5); p.l.intensity = p.src != null ? p.k * (float)p.src.l.i * p.src.f * (night ? 9 : 8) : 0; p.l.enabled = p.l.intensity > .01f; }
            foreach (var p in best) { double d = U.Dist(p.l.x, p.l.y, px, py); fx.Glow(p.l.x, V3.Ground(p.l.x, p.l.y) + p.l.h, p.l.y, .55f * (float)p.l.i, p.c * 1.3f, .42f * p.f * Mathf.Clamp((float)(d - .8) / 2.5f, .05f, 1)); } foreach (var p in fires) if (U.Dist(p.x, p.y, px, py) < 50) fx.Fire(p.x, p.y, dt);
        }
        /// <summary>Дальше тумана людей не видно, вдали фигуры двигаются реже.</summary>
        void People(Player me, float dt, double al)
        {
            double far = Math.Min(190, 2.1 / Math.Max(.004, wx.fogD) * Math.Max(1, Math.Sqrt(zoom)));
            foreach (var n in room.npcs)
            {
                double dx = n.x - px, dy = n.y - py, D = U.Hypot(dx, dy); if (D > far && !actors.ContainsKey(n.id)) continue; bool lying = n.dead && !actors.ContainsKey(n.id); var a = Get(n); if (D > far) { Show(a, false); if (D > far + 30 && !n.dead) { Free(a); actors.Remove(n.id); } continue; } Show(a, true);
                if ((frame + n.nid) % 6 == 0) { var e = me.Eye; a.los = !n.dead && room.space.Clear(e.x, e.y, e.z, n.x, n.y, n.Top); } a.wait += dt; bool back = dx * look.x - dy * look.z < -3; int skip = D > 110 || back && D > 25 ? 3 : D > 60 || n.dead && D > 12 ? 2 : 1; if (!lying && (frame + n.nid) % skip != 0) continue; PoseOf(a, n, lying ? 1 : a.wait, al); a.wait = 0;
            }
            foreach (var p in room.players.Values)
            {
                if (p == me) continue; bool known = actors.TryGetValue(p.id, out var a); if (p.gone) { if (known) Show(a, false); continue; } double D = U.Dist(p.x, p.y, px, py); if (D > far) { if (known) Show(a, false); continue; }
                a = Get(p); Show(a, true); if ((frame + p.num) % 6 == 0) { var e = me.Eye; a.los = room.space.Clear(e.x, e.y, e.z, p.x, p.y, p.dead ? p.z + .4 : p.Top); } Dress(a, p); PoseOf(a, p, dt, al);
            }
            // Игрок отключился или ушёл из бара
            if (frame % 20 == 0) foreach (var id in actors.Keys.Where(k => k[0] == '@' && !room.players.ContainsKey(k)).ToList()) { Free(actors[id]); actors.Remove(id); }
        }
        /// <summary>Контейнеры, вещи на земле и метки над неосмотренным.</summary>
        void Things(float dt)
        {
            float t = (float)time;
            foreach (var c in room.conts)
            {
                double D = U.Dist(c.x, c.y, px, py); bool body = c.type == "body"; if (D > 135) continue; double z = room.ZOf(c);
                if (c.type == "art")
                { // артефакт висит над землёй и медленно вращается
                    if (!boxes.TryGetValue(c.id, out var b)) { if (D > 70 || c.grid.items.Count == 0) continue; b = new Box { g = Thing(c.grid.items[0].id, .14f), c = Fx.Lin(Tier(c.tier)) }; boxes[c.id] = b; } bool on = D < 70; if (b.g.activeSelf != on) b.g.SetActive(on); if (!on) continue;
                    double hh = z + .7f + Mathf.Sin(t * 1.7f + (float)c.x) * .1f; b.g.transform.SetPositionAndRotation(V3.At(c.x, c.y, hh), Quaternion.Euler(t * 23, t * 40, 0)); fx.Glow(c.x, hh, c.y, 1.1f + Mathf.Sin(t * 3) * .15f, b.c, .7f); continue;
                }
                if (!body)
                {
                    if (!boxes.TryGetValue(c.id, out var b))
                    {
                        if (D > 120) continue; var m = lib.props.Get(c.type == "packdrop" ? "packdrop|" + c.tier : $"cont|{c.type}|{(c.opened ? 1 : 0)}"); var g = new GameObject(c.type); g.transform.SetParent(root, false); b = new Box { g = g, f = g.AddComponent<MeshFilter>(), open = c.opened }; b.f.sharedMesh = m; var r = g.AddComponent<MeshRenderer>(); var In = world.Inside(c.x, c.y); r.sharedMaterial = lib.PropIn(World.Dim(In)); bool pk = c.type == "packdrop"; g.transform.SetPositionAndRotation(V3.At(c.x, c.y, z + (pk ? .16 : 0)), (In != null || c.z != null ? V3.Yaw(c.rot) : V3.Lay(c.x, c.y, c.rot)) * (pk ? Quaternion.Euler(0, 0, 77) : Quaternion.identity)); boxes[c.id] = b;
                    }
                    if (b.open != c.opened && c.type != "packdrop" && c.type != "ground") { b.open = c.opened; b.f.sharedMesh = lib.props.Get($"cont|{c.type}|{(c.opened ? 1 : 0)}"); }
                }
                if (!bar && D < 9 && (!c.searched || c.grid.items.Count > 0)) { float k = Mathf.Min(1, (9 - (float)D) / 3), p = .55f + .45f * Mathf.Sin(t * 3 + (float)c.x); fx.Glow(c.x, z + (body ? .55 : c.type == "ground" ? .3 : c.type == "cabinet" || c.type == "locker" || c.type == "science" ? 2 : 1), c.y, .11f, c.searched ? new Vector3(.7f, .75f, .7f) : new Vector3(1.6f, 1.35f, .7f), k * p * .6f); }
            }
            if (room is RaidRoom rr)
            {
                foreach (var q in rr.marks) { double D = U.Dist(q.x, q.y, px, py); if (!marks.TryGetValue(q.id, out var g)) { if (D > 70) continue; marks[q.id] = g = Thing(q.item, .2f); g.transform.position = V3.On(q.x, q.y, .22); } bool on = D < 70; if (g.activeSelf != on) g.SetActive(on); if (!on) continue; fx.Glow(q.x, V3.Ground(q.x, q.y) + .4, q.y, .8f, new Vector3(1.6f, .5f, .25f), .4f + .25f * Mathf.Sin(t * 4)); if (D > 4) fx.Beacon(q.x, q.y); }
                if (frame % 30 == 0) foreach (var id in marks.Keys.Where(k => !rr.marks.Any(q => q.id == k)).ToList()) { UnityEngine.Object.Destroy(marks[id]); marks.Remove(id); }
            }
            if (frame % 30 == 0) foreach (var id in boxes.Keys.Where(k => !room.conts.Any(c => c.id == k)).ToList()) { UnityEngine.Object.Destroy(boxes[id].g); boxes.Remove(id); }
        }
        static Color Tier(int t) => V3.Hex(Data.tiers[t].hex);
        /// <summary>Предмет в мире, подогнанный по размеру: r — радиус в метрах.</summary>
        GameObject Thing(string id, float r) { var m = lib.actors.Get("item|" + id); var g = new GameObject(id); g.transform.SetParent(root, false); g.AddComponent<MeshFilter>().sharedMesh = m; g.AddComponent<MeshRenderer>().sharedMaterial = lib.Item; if (m) g.transform.localScale = Vector3.one * (r / Mathf.Max(.001f, m.bounds.extents.magnitude * .85f)); return g; }
        /// <summary>ЛЦУ игрока. Луч выходит из прибора на оружии и упирается туда, куда полетит пуля.</summary>
        void Lasers(Player me)
        {
            var g = me.p.equip[me.active]?.d; if (set.laser && g?.cat == "weapon" && !me.sprint && me.climb == null && me.use == null && me.reload == null && me.pads < .95 && hands.Laser is Vector3 from && aimDist > .7) fx.Laser(from, eye + aimDir * (float)Math.Min(aimDist, 160), eye, 1 - hands.ads * .6f, aimDist < 160);
        }
        /// <summary>Пуля летит из глаз, а трассер выходит из дула и сходится с ней метров через двадцать.</summary>
        void Tracers(Player me)
        {
            offs2.Clear(); foreach (var b in room.bullets)
            {
                var p0 = V3.At(b.x0, b.y0, b.z0); if (!offs.TryGetValue(b.id, out var o)) o = b.src == me ? hands.Muzzle - p0 : actors.TryGetValue(b.src.id, out var a) && a.on && a.rig.meta?.muzzle is Vector3 m ? a.man.GunPoint(m) - p0 : Vector3.zero; offs2[b.id] = o; var d = V3.At(b.dx, b.dy, b.dz); float D = (float)b.d, L = Mathf.Min(D, 5);
                Vector3 At(float s) => p0 + d * s + o * Mathf.Clamp01(1 - s / 22); if (D > 1) fx.Tracer(At(D - L), At(D), b.src == me);
            } (offs, offs2) = (offs2, offs);
        }
        /// <summary>Видно ли врага: между глазами и его головой нет преград.</summary>
        public bool Sees(string id) => actors.TryGetValue(id, out var a) && a.los && a.on;
        /// <summary>Место точки мира на экране: 0..1 слева направо и сверху вниз; z меньше нуля, если точка за камерой.</summary>
        public Vector3 Project(double x, double y, double h)
        {
            var w = V3.At(x, y, h); var v = cam.WorldToViewportPoint(w); if (!hands.Scoped || v.z <= 0) return new Vector3(v.x, 1 - v.y, v.z);
            // Что попало в линзу, видно там, где его показывает линза. Что она закрыла собой, не видно
            var s = scope.WorldToViewportPoint(w); var o = new Vector2(s.x - .5f, s.y - .5f); float asp = cam.aspect; if (o.magnitude < .46f) return new Vector3(.5f + (hands.at.x + o.x * hands.size) / asp, .5f - hands.at.y - o.y * hands.size, v.z);
            return (new Vector2((v.x - .5f) * asp, v.y - .5f) - hands.at).magnitude < hands.size * .62f ? new Vector3(0, 0, -1) : new Vector3(v.x, 1 - v.y, v.z);
        }
        /// <summary>Сколько высот экрана занимает один радиан в середине кадра.</summary>
        public float PerRad => .5f / Mathf.Tan(fov * Mathf.Deg2Rad / 2);

        /* ---------- События комнаты ---------- */
        public void Event(Ev e, Player me)
        {
            bool mine = e.who == me.id; if (e.t != "shot" && e.t != "impact" && e.t != "hit" && e.t != "death" && e.t != "land" && e.t != "drop" && e.t != "probe" && e.t != "playerdeath" && e.t != "zap" && e.t != "jump" && e.t != "climb" && e.t != "slash") return; if (U.Dist(e.x, e.y, px, py) > 170) return; double z = double.IsNaN(e.z) ? V3.Ground(e.x, e.y) : e.z;
            switch (e.t)
            {
                case "shot":
                    if (mine) { hands.Kick(e.cls); fx.Shot(hands.Muzzle, aimDir, hands.Port, body * Vector3.right, e.cls, e.silent, true); if (!e.silent) { flash = .045f; boom.transform.position = eye + aimDir * 1.1f; boom.intensity = 9; } shake = Mathf.Min(1, shake + (e.cls == "shotgun" ? .5f : e.cls == "sniper" ? .55f : e.cls == "pistol" ? .2f : .16f)); break; }
                    { var d = V3.Dir(e.yaw, e.pitch); var p = V3.At(e.x, e.y, z) + d * .6f; if (actors.TryGetValue(e.who, out var a) && a.on && a.rig.meta?.muzzle is Vector3 m && a.man.GunShown) p = a.man.GunPoint(m); fx.Shot(p, d, p - d * .5f, new Vector3(-d.z, 0, d.x) * -1, e.cls, e.silent, false); if (!e.silent && boom.intensity < 6) { boom.transform.position = p + Vector3.up * .3f; boom.intensity = 18; } break; }
                case "zap": fx.Zap(e.x, e.y, e.r); break;
                case "impact": fx.Impact(V3.At(e.x, e.y, z), V3.At(e.dx, e.dy, e.dz), V3.At(e.nx, e.ny, e.nz).normalized, e.kind); break;
                case "hit":
                    fx.Hit(V3.At(e.x, e.y, z), V3.At(e.dx, e.dy), e.blood, e.dmg > 40); if (e.player && mine) { shake = Mathf.Min(1, shake + .35f); if (!calm && e.hasFrom) { double a = Math.Atan2(e.fy - me.y, e.fx - me.x) - me.yaw; flinch += new Vector2((float)Math.Sin(a), -(float)Math.Cos(a)) * Mathf.Min(3, .6f + (float)e.dmg * .05f); } } break;
                case "death": { var n = room.npcs.Find(q => q.id == e.who); if (n != null && actors.TryGetValue(e.who, out var a)) a.fall = e.dx * Math.Cos(n.yaw) + e.dy * Math.Sin(n.yaw) > 0 ? -1 : 1; fx.Stain(e.x, e.y, 1.1f); later.Add((time + .5, e.x + .3, e.y + .2, 1.6f, n)); break; }
                // Голова слегка идёт за рукой с ножом
                case "slash": if (mine && !calm) { int s = hands.NextSwing; flinch += new Vector2(s == 0 ? -1.1f : s == 1 ? 1 : 0, s == 2 ? -.9f : .35f) * set.bob; } break;
                case "climb": if (mine) dipV -= .5f; fx.Dust(e.x, e.y, 2, .4f); break;
                case "jump": if (mine) dipV -= .35f; break; case "land": if (mine) dipV -= Mathf.Min(2.6f, (float)e.r * .3f); if (e.r > 5) fx.Dust(e.x, e.y, 5, .6f); break;
                case "drop": fx.Dust(e.x, e.y, 3, .5f); break; case "probe": for (int i = 0; i < 3; i++) fx.Dust(e.x, e.y, 9, 2.4f); break;
                case "playerdeath":
                    if (mine) { fx.Stain(e.x, e.y, 1.5f); shake = 1; break; }
                    if (room.players.TryGetValue(e.who, out var q) && actors.TryGetValue(e.who, out var b)) b.fall = e.dx * Math.Cos(q.yaw) + e.dy * Math.Sin(q.yaw) > 0 ? -1 : 1; fx.Stain(e.x, e.y, 1.1f); later.Add((time + .5, e.x + .3, e.y + .2, 1.6f, null)); break;
            }
        }
    }
}
