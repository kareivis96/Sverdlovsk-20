// Проверочный прогон без человека: Sverdlovsk-20.exe -bot <сценарий> -out <папка> [-seed N] [-weather night]
// Ведёт игрока теми же командами, что и клавиатура, сохраняет снимки экрана и журнал.
// Сценарии: look (области), zoo (враги, аномалии, артефакты), play, ui, exit, menu, keys, bar (окна бара), deal (торговля, верстак, наряды), kit (обвесы и гардероб), ammo (выбор патронов и клавиши быстрых слотов; seed 2 в баре), settings, save, optic, melee (удары ножом и перелезание), blink (мерцание прицелов, seed 1..6 выбирает стволы), sound (громкость звуков).
// net: общий сервер. Ключи -connect адрес, -nick ник, -squad отряд, -play секунд в рейде; seed выбирает, чем всё кончится: 1 бросить рейд, 2 отключиться и вернуться через меню, 3 обрыв связи, 4 умереть, 5 ходить за товарищем и снимать его.
// Прерванный рейд проверяют три запуска подряд: cut обрывает игру посреди рейда, back возвращается и закрывает игру, drop возвращается и отказывается.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace S20.Client
{
    public sealed class Bot
    {
        readonly Game g; readonly string outDir, mode; readonly List<(double t, Action a)> plan = new List<(double, Action)>();
        double t, turn, tilt; int shot, fpsN, errors; float fpsT, worst; double worstAt; bool started; public int? seed; public string weather; int fpsCap; public bool freeze; bool god; public bool human => mode == "keys" || mode == "ammo" || mode == "dev" || mode == "settings" || mode == "net" && seed == 6; public bool wantsMenu => mode == "menu" || mode == "settings" || mode == "back" || mode == "drop" || mode == "net"; public bool wantsBar => mode == "bar" || mode == "deal" || mode == "kit" || mode == "save" || mode == "ammo" && seed == 2;
        Player Me => g.Me; RaidRoom Room => g.Raid; PlayerInput I => g.Me.input; public IStore Store() => mode == "cut" || mode == "back" || mode == "drop" ? CutStore() : mode == "save" ? (IStore)new FileStore(Path.Combine(outDir, "save")) : new MemoryStore();
        string CutDir => Path.Combine(outDir, "..", "cut-save"); IStore CutStore() { if (mode == "cut" && Directory.Exists(CutDir)) Directory.Delete(CutDir, true); return new FileStore(CutDir); }
        /// <summary>Возвращает частоту кадров прогона после смены настроек.</summary>
        public void Pace() { if (fpsCap > 0) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = fpsCap; } }

        Bot(Game g, string mode, string dir)
        {
            this.g = g; this.mode = mode; outDir = dir; Directory.CreateDirectory(dir); File.Delete(Path.Combine(dir, mode + ".log"));
            Application.logMessageReceived += (m, s, k) => { if (k == LogType.Exception || k == LogType.Error || k == LogType.Assert) { if (++errors <= 3) Log("ОШИБКА " + m + "\n" + s); if (errors == 3) Application.Quit(); } };
        }
        public static Bot FromArgs(Game g)
        {
            var a = Environment.GetCommandLineArgs(); string V(string k) { int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; } var m = V("-bot"); if (m == null) return null;
            var b = new Bot(g, m, V("-out") ?? "."); if (V("-seed") != null) b.seed = int.Parse(V("-seed")); b.weather = V("-weather"); if (V("-fps") != null) b.fpsCap = int.Parse(V("-fps")); b.Script(); return b;
        }
        void At(double t, Action a) => plan.Add((t, a));
        void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"{mode}-{++shot:00}-{name}.png"));
        void Log(string s) => File.AppendAllText(Path.Combine(outDir, mode + ".log"), $"{t:0.00} {s}\n");
        void Check(string what, bool ok) => Log((ok ? "верно   " : "НЕВЕРНО ") + what);
        void End() { Log($"кадров в секунду {fpsN / Mathf.Max(.01f, fpsT):0}, самый долгий кадр {worst * 1000:0.0} мс на {worstAt:0.0} с, звуков {g.sfx.played}"); g.set.Forget(); Application.Quit(); }
        /// <summary>Переносит игрока. Только для снимков и проверки окон: в сценарии play бот ходит сам.</summary>
        void Teleport(double x, double y, double face, double up = 0) { int c = Room.space.NearestFree(x, y, 12); if (c >= 0) { var p = Room.space.CellPt(c); Put(p); } turn = g.yaw = face; tilt = g.pitch = up; }
        void Put(Pt p) { Me.x = p.x; Me.y = p.y; Me.vx = Me.vy = 0; g.Room.Drop(Me); }
        /// <summary>Поворачивает взгляд на точку: h метров над землёй.</summary>
        void Look(double x, double y, double h) { double z = g.Room.Ground(x, y) + h - Me.z - S20.Sim.Room.EYE; turn = g.yaw = Math.Atan2(y - Me.y, x - Me.x); tilt = g.pitch = Math.Atan2(z, Math.Max(.3, U.Dist(x, y, Me.x, Me.y))); }
        void Stop() { I.mx = I.my = I.lean = 0; I.sprint = I.fire = I.aim = I.jump = I.crouch = false; }

        void Script() { if (mode == "net") At(1.2, () => g.StartCoroutine(Net())); else if (mode == "cut") Cut(); else if (mode == "back") Return(); else if (mode == "drop") Refuse(); else if (mode == "zoo") Zoo(); else if (mode == "bar") Bar(); else if (mode == "deal") Deal(); else if (mode == "kit") Kit(); else if (mode == "settings") Options(); else if (mode == "save") Save(); else if (mode == "optic") Optic(); else if (mode == "melee") Melee(); else if (mode == "blink") Blink(); else if (mode == "guns") Guns(); else if (mode == "perf") Perf(); else if (mode == "hills") Hills(); else if (mode == "sound") Sounds(); else if (mode == "look") Look(); else if (mode == "ui") Windows(); else if (mode == "exit") Exit(); else if (mode == "menu") Menus(); else if (mode == "dev") Develop(); else if (mode == "ammo") Rounds(); else if (human) Keyboard(); }

        /* ---------- Меню разработчика ---------- */
        void Develop()
        {
            var K = In.fake = new HashSet<KeyCode>(); void Tap(double at, KeyCode k) { At(at, () => K.Add(k)); At(at + .1, () => K.Remove(k)); } int n0 = 0; double x = 0, y = 0, t0 = 0, m0 = 0; bool On(Cheat c) => (Me.cheat & c) != 0; int Bag(string id) => Inv.Count(Me.p.Bags(), o => o.id == id) + Room.conts.Where(c => c.type == "ground").Sum(c => c.grid.items.Count(o => o.id == id));
            // Игрок
            Tap(.8, KeyCode.F1); At(1.2, () => { Check("F1 открывает меню разработчика", g.screens.name == "dev"); Click(Text("Неуязвимость")); }); At(1.4, () => Click(Text("Бесконечные патроны"))); At(1.6, () => Click(Text("Бесконечные силы"))); At(1.8, () => Click(Text("Строка состояния"))); At(2, () => { m0 = Me.p.money; Me.hp = 40; Click(Text("+100 000")); }); At(2.2, () => Click(Text("Восстановить")));
            At(2.5, () => { Check($"включены неуязвимость, патроны, силы; здоровье {Me.hp:0}, денег прибавилось {Me.p.money - m0}", On(Cheat.God) && On(Cheat.Ammo) && On(Cheat.Stamina) && !On(Cheat.Ghost) && Me.hp == 100 && Me.p.money == m0 + 100000 && g.set.devLine); Shot("me"); });
            // Вещи
            At(2.7, () => Click(Text("Вещи"))); At(3, () => { Shot("items"); n0 = Bag("sv98_4"); Click(Of("sv98_4")); }); At(3.2, () => Click(Text("Патроны"))); At(3.4, () => { Shot("ammo"); Check($"СВ-98 выдана: было {n0}, стало {Bag("sv98_4")}", Bag("sv98_4") == n0 + 1); n0 = Inv.Count(Me.p.Bags(), o => o.id == "ammo9mm_5"); Click(Of("ammo9mm_5")); }); At(3.6, () => { int now = Inv.Count(Me.p.Bags(), o => o.id == "ammo9mm_5"); Check($"патронов стало больше на {now - n0}", now > n0 || Bag("ammo9mm_5") > 0); });
            // Враги
            At(3.8, () => Click(Text("Враги"))); At(4.1, () => { Click(Text("Убить всех")); }); At(4.4, () => { Check($"убиты все, живых {Room.Living}", Room.Living == 0); Click(Text("Враги стоят на месте")); }); At(4.6, () => { var foes = Root.Q(className: "foes"); Click(foes.Query<VisualElement>(className: "btn").ToList()[1].worldBound.center); }); At(4.9, () => { Check($"поставлено пять врагов, живых {Room.Living}, стоят: {Room.calm}", Room.Living == 5 && Room.calm); Shot("foes"); });
            Tap(5.1, KeyCode.F1); At(5.4, () => { Check("F1 закрывает меню", g.screens.name == null); var n = Room.npcs.Where(q => !q.dead).OrderBy(q => U.Dist(q, Me)).First(); Me.hp = 100; Look(n.x, n.y, 1.1); foreach (var q in Room.npcs) if (!q.dead) { q.hp *= .6; q.hurtT = 0; } }); At(5.75, () => Shot("bars"));
            // Рейд
            Tap(5.9, KeyCode.F1); At(6.2, () => Click(Text("Рейд"))); At(6.5, () => { Shot("raid"); t0 = Room.t; Click(Text("+5 минут")); }); At(6.8, () => { Check($"время ушло вперёд на {Room.t - t0:0} с, Окна открыты: {Room.exitsOpen}", Room.t - t0 > 299 && Room.exitsOpen); Click(Text("Сбросить")); }); At(7, () => { Check("зонд сброшен", Room.probe != null); Shot("raid-after"); });
            double at = 7.2; foreach (var w in Dev.WEATHER) { string k = w; At(at, () => { if (Room.map.weather == k) Log("погода уже " + k); g.Ask(new Cmd { t = "dev", a = "weather", id = k }, null); }); At(at + .3, () => { g.CloseUi(); Check("погода " + k, Room.map.weather == k); }); At(at + 1.1, () => Shot("weather-" + k)); at += 1.3; }
            At(at, () => { g.Ask(new Cmd { t = "dev", a = "weather", id = "overcast" }, null); g.OpenUi("dev"); }); At(at + .3, () => { x = Me.x; y = Me.y; Click(Text(Room.exits[1].name)); }); At(at + .7, () => { Check($"перенос к Окну: {Room.exits.Min(e => U.Dist(e, Me)):0.0} м до ближайшего, окно меню закрыто", Room.exits.Min(e => U.Dist(e, Me)) < 6 && g.screens.name == null); g.OpenUi("dev"); }); At(at + 1, () => Click(Text("Выбрать на карте"))); At(at + 1.3, () => Shot("map-goto")); At(at + 1.45, () => Click(El("sheet")));
            At(at + 1.7, () => { double c = Room.map.size / 2; Check($"щелчок в середину карты: теперь {Me.x:0}, {Me.y:0}, середина {c:0}", U.Dist(Me.x, Me.y, c, c) < 16 && g.screens.name == null); Shot("moved"); });
            // Бар: ремесло и рейд по номеру карты
            double b = at + 2; At(b, () => g.ToBar()); At(b + 3, () => { Check("в баре послабления остались", g.InBar && On(Cheat.God)); g.OpenUi("dev"); }); At(b + 3.3, () => { Shot("bar-raid"); var f = Root.Q<TextField>(); f.value = "777"; }); At(b + 3.5, () => Click(Text("Начать рейд"))); At(b + 12, () => { Check($"рейд на карте {Room?.map.seed}", Room?.map.seed == 777 && !g.busy); Shot("seed"); }); At(b + 12.4, End);
        }

        /* ---------- Виды всех областей ---------- */
        void Look()
        {
            god = true; double at = 1.5; At(at, () => Shot("start")); foreach (var key in new[] { "village", "industrial", "military", "lab" })
            {
                var k = key; Area A() => Room.map.areas.Find(a => a.key == k); at += .3; At(at, () => { Room.npcs.Clear(); var a = A(); var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .75).OrderBy(q => U.Dist(q, a)).FirstOrDefault() ?? new Pt(a.x + a.r, a.y); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x)); }); at += 1.2; At(at, () => Shot(k)); At(at + .1, () => { var a = A(); Teleport(a.x, a.y, .6); }); at += .9; At(at, () => Shot(k + "2"));
                At(at + .1, () => { var a = A(); var b = Room.map.buildings.Where(q => U.Dist(q.x, q.y, a.x, a.y) < a.r).OrderByDescending(q => q.w * q.d).First(); Teleport(b.x + 1.5, b.y + 1.5, b.rot + 2.4); }); at += 1.2; At(at, () => Shot(k + "-in")); At(at + .1, () => { var a = A(); var s = a.spots[a.spots.Count / 2]; Teleport(s.x, s.y, 4); }); at += 1.1; At(at, () => Shot(k + "3"));
            }
            At(at + .2, () => g.OpenUi("map")); At(at + .8, () => { Shot("map"); }); At(at + 1.1, g.CloseUi); At(at + 1.3, () => { var x = Room.exits.Find(e => e.rule == null); Teleport(x.x + 5, x.y + 5, 3.9); Look(x.x, x.y, .6); }); At(at + 2.3, () => Shot("window-closed")); At(at + 2.4, () => { var x = Room.exits.Find(e => e.rule == "nopack"); Teleport(x.x + 5, x.y + 5, 3.9); Look(x.x, x.y, .6); }); At(at + 3.4, () => Shot("window-open")); At(at + 4, End);
        }
        /* ---------- Враги, звери, аномалии, артефакты ---------- */
        void Zoo()
        {
            god = true; double at = 1; Pt C = null; At(.5, () => { Room.npcs.Clear(); var a = Room.map.areas.Find(q => !q.infected && q.key != "lab"); var road = Room.map.roads.SelectMany(r => r.pts).Where(p => p.x > 40 && p.y > 40 && p.x < Room.map.size - 40 && p.y < Room.map.size - 40 && Room.map.areas.All(q => U.Dist(q, p) > q.r + 8)).First(); Teleport(road.x, road.y, -Math.PI / 2); C = new Pt(Me.x, Me.y); });
            for (int i = 0; i < 20; i += 5) { int k = i; At(at - .15, () => { Room.npcs.Clear(); }); At(at, () => { var keys = Data.enemies.Keys.ToList(); freeze = false; Room.npcs.Clear(); for (int j = 0; j < 5 && k + j < keys.Count; j++) { var n = Ai.Make(Room, new Spawn { type = keys[k + j], x = C.x - 4 + j * 2, y = C.y - 4.4 - (j % 2) * .8, roam = 1 }); n.yaw = n.face = n.pface = Math.PI / 2 + (j - 2) * .25; n.cloak = 1; Room.Drop(n); Room.npcs.Add(n); } Log("враги: " + string.Join(", ", keys.Skip(k).Take(5))); freeze = true; }); At(at + 1.35, () => Shot("npc" + k / 5)); at += 1.7; }
            foreach (var kind in new[] { "steam", "volt", "plumb", "groove" }) { var k = kind; At(at, () => { freeze = false; Room.npcs.Clear(); var a = Room.anoms.Find(q => q.kind == k); if (a == null) { Log("нет аномалии " + k); return; } Teleport(a.x + a.r + 2.4, a.y + 1, Math.Atan2(-1, -a.r - 2.4)); Look(a.x, a.y, .3); }); At(at + 1.3, () => Shot("anom-" + k)); at += 1.6; }
            At(at, () => { var c = Room.conts.Find(q => q.type == "art"); if (c != null) { Teleport(c.x + 1.8, c.y + .7, 0); Look(c.x, c.y, .7); } }); At(at + 1.3, () => Shot("artifact")); At(at + 1.6, () => { var c = Room.conts.Find(q => q.type == "art"); if (c == null) return; int n = Me.p.Bags().Sum(b => b.items.Count(o => o.d.cat == "artifact")); Put(new Pt(c.x + .9, c.y)); Look(c.x, c.y, .7); I.yaw = turn; I.pitch = tilt; g.Interact(); Check("артефакт поднят", Me.p.Bags().Sum(b => b.items.Count(o => o.d.cat == "artifact")) == n + 1); });
            At(at + 2, () => { Room.t = 262; var h = Room.map.roads[0].pts[1]; }); At(at + 3, () => { if (Room.probe != null) { Teleport(Room.probe.x + 5, Room.probe.y + 1, 0); Look(Room.probe.x, Room.probe.y, .6); } else Log("зонд ещё не сброшен"); }); At(at + 4.2, () => Shot("probe")); At(at + 4.6, End);
        }
        /* ---------- Оптика снайперской винтовки ---------- */
        void Optic()
        {
            god = true; float h = 0; At(.6, () => { Room.npcs.Clear(); var a = Room.map.areas.Find(q => q.key == "industrial"); var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .9).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x), .03); }); At(2, () => { h = g.view.fov; Shot("eyes"); Me.p.equip["w2"] = Rigged("sv98_3", "optic_4"); g.Act("slot", "w2"); });
            At(3, () => { Shot("sniper"); I.aim = true; }); At(4, () => { Check($"оптика СВ-98 приближает в линзе: угол {g.view.scope.fieldOfView:0.0}, вокруг {g.view.fov:0.0}, линза {g.view.hands.size:0.00} высоты экрана, от середины {g.view.hands.at.magnitude:0.000}", g.view.scope.enabled && g.view.scope.fieldOfView < h / 5 && g.view.fov > h * .8f && Math.Abs(g.view.hands.size - .66f) < .05f && g.view.hands.at.magnitude < .02f); Shot("scope"); I.fire = true; }); At(4.05, () => Shot("scope-shot")); At(4.4, () => { Stop(); g.Act("slot", "w1"); }); At(5.4, () => Check($"с автоматом угол прежний: {g.view.fov:0.0}, вторая камера выключена", Math.Abs(g.view.fov - h) < .5 && !g.view.scope.enabled));
            // Все прицелы по очереди, враг в линзе: полоска здоровья должна стоять там, где его показывает линза
            Npc foe = null; double at = 5.6; float Ms(ref int n0, ref float t0) { float v = (Time.realtimeSinceStartup - t0) * 1000 / Math.Max(1, Time.frameCount - n0); return v; } int f0 = 0; float s0 = 0, open = 0;
            At(at, () => { foe = Ai.Make(Room, new Spawn { type = "scrapper", x = Me.x + Math.Cos(g.yaw) * 45, y = Me.y + Math.Sin(g.yaw) * 45, roam = 1 }); foe.yaw = foe.face = foe.pface = g.yaw + Math.PI; foe.cloak = 1; Room.Drop(foe); Room.npcs.Add(foe); foe.hp *= .5; f0 = Time.frameCount; s0 = Time.realtimeSinceStartup; }); At(at + .7, () => open = Ms(ref f0, ref s0)); at += .8;
            foreach (var (id, glass) in new[] { ("ak74_5", "optic_2"), ("m4_4", "optic_3"), ("sv98_2", "optic_4"), ("sv98_5", "optic_5") })
            {
                string k = id, o = glass; At(at, () => { I.aim = false; Me.p.equip["w2"] = Rigged(k, o); g.Act("slot", "w2"); Look(foe.x, foe.y, 1.2); }); At(at + .7, () => I.aim = true); At(at + 1.7, () => { foe.hp = foe.d.hp * .6; foe.hurtT = 0; Look(foe.x, foe.y, 1.2); f0 = Time.frameCount; s0 = Time.realtimeSinceStartup; });
                At(at + 2.26, () => Look(foe.x, foe.y, 1.2)); At(at + 2.3, () => { float ms = Ms(ref f0, ref s0); var q = g.view.Project(foe.x, foe.y, foe.z + 1.2); float dx = (q.x - .5f) * g.view.cam.aspect, dy = q.y - .5f; Check($"{k}: линза {g.view.hands.size:0.00}, враг в ней от середины на {Math.Sqrt(dx * dx + dy * dy):0.000}, кадр {ms:0.0} мс против {open:0.0} мс без прицела", g.view.scope.enabled && Math.Abs(g.view.hands.size - .66f) < .05f && Math.Sqrt(dx * dx + dy * dy) < .05); Shot("lens-" + k); }); at += 2.4;
            }
            At(at, () => { I.mx = 1; turn += .12; }); At(at + .12, () => Shot("lens-turn")); At(at + .3, () => { Stop(); }); At(at + .42, () => Shot("lens-lower")); At(at + 1, End);
        }
        /// <summary>Заряженное оружие с обвесами.</summary>
        static Item Rigged(string id, params string[] mods) { var it = new Item(id); foreach (var m in mods) it.mods = Mods.With(it.mods, Mods.Slot(Data.items[m].slot), m); it.mag = it.gun.mag; it.magId = "ammo" + it.d.cal + "_1"; return it; }
        /* ---------- Мерцание прицелов: подряд идущие кадры сравниваются попиксельно ---------- */
        void Blink()
        {
            god = true; Time.captureFramerate = 144; At(.4, () => { Room.npcs.Clear(); var a = Room.map.areas.Find(q => q.key == "industrial"); var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .9).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x), .02); g.set.grass = 0; g.set.crossAds = false; Sights(); });
        }
        void Sights()
        {
            double at = 1; foreach (var s0 in new[] { "dot_2", "dot_4", "holo_2", "holo_5" })
            {
                string b = new[] { "ak74", "m4", "vityaz", "mp5", "saiga", "glock" }[(seed ?? 0) % 6], sight = s0; var w = Data.items[b + "_" + (2 + at % 4 - at % 1)]; At(at, () => { Me.p.equip["w1"] = Rigged(w.id, sight); Me.active = "w1"; Me.cd = 0; Stop(); });
                foreach (var (name, aim, my, spin) in new[] { ("hip", false, 0, 0f), ("hipwalk", false, 1, 0f), ("ads", true, 0, 0f), ("adswalk", true, 1, 0f), ("adsturn", true, 0, .5f) })
                {
                    double s = at + .5; at += 1; At(s, () => { I.aim = aim; I.my = my; yawV = spin; }); At(s + .45, () => g.StartCoroutine(Film(w.id + "-" + sight + "-" + name, 14)));
                }
                at += .6;
            }
            At(at, End);
        }
        float yawV;
        System.Collections.IEnumerator Film(string name, int n)
        {
            const int S = 640; var fr = new List<Color32[]>(); for (int i = 0; i < n; i++) { yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); int x0 = (t.width - S) / 2, y0 = (t.height - S) / 2; var all = t.GetPixels32(); var c = new Color32[S * S]; for (int y = 0; y < S; y++) Array.Copy(all, (y + y0) * t.width + x0, c, y * S, S); fr.Add(c); UnityEngine.Object.Destroy(t); }
            int D(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b); var map = new Color32[S * S]; long sum = 0; int most = 0, bad = 0, at = 1; var by = new long[n]; for (int p = 0; p < S * S; p++) { int m = 0; for (int i = 1; i < n - 1; i++) { int q = Math.Min(D(fr[i][p], fr[i - 1][p]), D(fr[i][p], fr[i + 1][p])) - D(fr[i - 1][p], fr[i + 1][p]); if (q > 24) { by[i] += q; if (q > m) m = q; } } sum += m; if (m > 60) bad++; most = Math.Max(most, m); map[p] = new Color32((byte)Math.Min(255, m), (byte)Math.Min(255, m), (byte)Math.Min(255, m), 255); }
            for (int i = 1; i < n - 1; i++) if (by[i] > by[at]) at = i; var o = new Texture2D(S * 4, S, TextureFormat.RGBA32, false); for (int k = 0; k < 3; k++) o.SetPixels32(k * S, 0, S, S, fr[at - 1 + k]); o.SetPixels32(3 * S, 0, S, S, map); File.WriteAllBytes(Path.Combine(outDir, $"blink-{name}.png"), o.EncodeToPNG()); UnityEngine.Object.Destroy(o); Log($"{name}: мигающих точек {bad}, самая сильная {most}, всего {sum}");
        }
        /* ---------- Удары ножом по фазам и перелезание, время замедлено ради снимков ---------- */
        void Melee()
        {
            god = true; double last = 9; int cut = -1, ph = 0; var PH = new[] { .03, .06, .09, .12, .16, .22, .32 }; bool film = false, go = false; ClimbState was = null; int cph = 0; var CP = new[] { .1, .3, .5, .7, .9 }; Pt C = null;
            At(.4, () => { Room.npcs.Clear(); var a = Room.map.areas.Find(q => q.key == "industrial"); var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .9).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x), .02); C = new Pt(Me.x, Me.y); });
            sample = () =>
            {
                if (film && Me.active == "knife") { if (Me.meleeT < last) { cut++; ph = 0; } last = Me.meleeT; if (cut >= 0 && ph < PH.Length && last >= PH[ph]) { if (cut < 4) Shot($"cut{cut}-{PH[ph] * 100:00}"); ph++; } }
                if (go) { I.jump = was == null && Room.space.Cast(Me.x, Me.y, Me.z + .47, Math.Cos(Me.yaw), Math.Sin(Me.yaw), 0, 1) < .7; Time.timeScale = Me.climb != null ? .2f : 1; }
                if (Me.climb != null) { if (was != Me.climb) { was = Me.climb; cph = 0; Log($"перелезает: высота {was.top - was.z0:0.00} м, {(was.over ? "на ту сторону" : "наверх")}, {was.T:0.00} с"); } if (cph < CP.Length && was.t / was.T >= CP[cph]) Shot($"climb-{CP[cph++] * 100:00}"); }
            };
            double at = 1; foreach (var id in new[] { "knife_1", "knife_3" }) { var k = id; At(at, () => { Me.p.equip["armor"] = new Item(k == "knife_1" ? "combat_1" : "science_3"); Me.p.equip["knife"] = new Item(k); g.Act("slot", "knife"); }); At(at + .7, () => { Shot(k + "-idle"); Time.timeScale = .15f; cut = -1; last = 9; I.fire = true; }); At(at + .72, () => film = true); At(at + 2.2, () => { I.fire = false; }); At(at + 2.6, () => { film = false; Time.timeScale = 1; }); At(at + 2.7, () => { I.my = 1; I.sprint = true; }); At(at + 3.3, () => Shot(k + "-run1")); At(at + 3.5, () => Shot(k + "-run2")); At(at + 3.6, () => { Stop(); Put(C); }); at += 4; }
            // Перелезает через низкое на карте: с ножом, с автоматом, с пистолетом
            Col low = null; var used = new List<Col>(); foreach (var slot in new[] { "knife", "w1", "w2" })
            {
                var sl = slot; At(at, () => { g.Act("slot", sl); var S = Room.space; double by = 0; low = null; foreach (var c in S.cols.Where(c => c.h >= .8 && c.h <= 1.2 && c.lo < .2 && !used.Contains(c) && Math.Max(c.Ex, c.Ey) > .5).OrderBy(c => U.Dist(c.x, c.y, C.x, C.y))) { for (double a = 0; a < 6.2 && low == null; a += .4) { double R = Math.Max(c.Ex, c.Ey) + 2.5, x = c.x + Math.Cos(a) * R, y = c.y + Math.Sin(a) * R; if (!S.Free(x, y, .5)) continue; double d = S.Cast(x, y, Room.Ground(x, y) + .47, -Math.Cos(a), -Math.Sin(a), 0, R + 1); if (S.hitCol == c && d > 1 && -(S.hitX * -Math.Cos(a) + S.hitY * -Math.Sin(a)) > .85 * U.Hypot(S.hitX, S.hitY)) { low = c; by = a + Math.PI; Put(new Pt(x, y)); } } if (low != null) break; } used.Add(low); turn = g.yaw = by; tilt = g.pitch = -.15; Log($"препятствие {low?.tag}, высота {low?.h:0.00} м; рядом: {string.Join(", ", Room.npcs.Where(n => U.Dist(n, Me) < 25).Select(n => n.type))}"); });
                At(at + .8, () => { Shot(sl + "-before"); I.my = 1; }); At(at + .85, () => go = true); At(at + 3, () => { go = false; Check($"перелез, {sl}: теперь на высоте {Me.z - Room.Ground(Me.x, Me.y):0.00} м", was != null && Me.climb == null); Shot(sl + "-after"); Stop(); was = null; Time.timeScale = 1; }); at += 3.2;
            }
            At(at, End);
        }
        /* ---------- Всё оружие в руках: от бедра, в прицеле, перезарядка ---------- */
        void Guns()
        {
            god = true; double at = 1; At(.4, () => { Room.npcs.Clear(); var a = Room.map.areas.Find(q => q.key == "industrial"); var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .9).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x), .02); g.set.laser = false; Armoury(); });
        }
        /// <summary>seed выбирает, что смотреть: 1 новичок и опытный, 2 остальные, 3 всё, кроме стволов, 4 и 5 стволы с обвесами.</summary>
        void Rigs()
        {
            double at = 1; int i = 0; foreach (var b in new[] { "ak74", "m4", "sv98", "vityaz", "mp5", "saiga", "glock" }) for (int t = 2; t < 6; t++)
            {
                var d = Data.items[b + "_" + t]; string c = d.cls; bool far = c == "assault" || c == "sniper", odd = i++ % 2 == 1; if ((seed == 4) != (b == "ak74" || b == "m4" || b == "sv98")) continue;
                var set = new List<string> { (odd ? "comp_" : "supp_") + c + "_" + t, (odd ? "xmag_" : "emag_") + c + "_" + t, (far && t != 3 ? "optic_" : odd ? "holo_" : "dot_") + t }; if (Mods.Has(d, "grip")) set.Add((odd ? "rk_" : "angled_") + t); string n = $"{b}{t}";
                At(at, () => { var it = Me.p.equip["w1"] = Rigged(d.id, set.ToArray()); Me.active = "w1"; Me.cd = 0; }); At(at + .7, () => { Shot(n + "-hip"); I.aim = true; }); At(at + 1.3, () => { Shot(n + "-ads"); I.fire = true; }); At(at + 1.36, () => Shot(n + "-fire")); At(at + 1.42, () => I.fire = I.aim = false);
                At(at + 1.7, () => { var it = Me.p.equip["w1"]; it.mag = 1; Inv.Give(Me.p.Bags(), it.magId, 60); Me.cd = 0; g.Act("reload"); }); double rel = d.reload; At(at + 1.7 + rel * .4, () => Shot(n + "-mag")); at += 1.9 + rel * .45;
            }
            At(at, End);
        }
        void Armoury()
        {
            double at = 1; if (seed > 3) { Rigs(); return; } if (seed < 3) foreach (var d in Data.itemList.Where(q => (q.cat == "weapon" || q.cat == "knife") && (seed == 1 ? q.tier <= 2 : q.tier > 2 && q.cat != "knife")))
            {
                var w = d; bool kn = w.cat == "knife"; At(at, () => { string s = kn ? "knife" : "w1"; Me.p.equip["armor"] = new Item((w.tier % 2 == 0 ? "science_" : "combat_") + w.tier); var it = Me.p.equip[s] = new Item(w.id); if (!kn) { it.mag = w.mag; it.magId = "ammo" + w.cal + "_1"; } Me.active = s; Me.cd = 0; });
                At(at + .6, () => { Shot(w.id + "-hip"); if (kn) I.fire = true; else I.aim = true; }); if (kn) { At(at + .87, () => { Shot(w.id + "-cut"); I.fire = false; }); at += 1.2; continue; }
                At(at + 1.2, () => { Shot(w.id + "-ads"); }); At(at + 1.25, () => { I.fire = true; }); At(at + 1.3, () => Shot(w.id + "-fire")); At(at + 1.35, () => { I.fire = I.aim = false; }); if (w.tier <= 2) { At(at + 1.7, () => { Me.p.equip["w1"].mag = 1; Inv.Give(Me.p.Bags(), "ammo" + w.cal + "_1", 60); Me.cd = 0; g.Act("reload"); }); At(at + 1.7 + w.reload * .42, () => Shot(w.id + "-mag")); at += .5 + w.reload * .55; } at += 1.45;
            }
            if (seed < 3) { At(at, End); return; }
            At(at, () => { Me.active = "w1"; I.my = 1; I.sprint = true; }); At(at + .8, () => Shot("run")); At(at + .9, () => { Stop(); Me.hp = 50; Inv.Give(Me.p.Bags(), "med_1", 1); Me.p.quick[0] = "med_1"; g.Act("quick", null, 0); }); At(at + 1.7, () => Shot("med")); At(at + 6, () => { Me.p.quick[0] = "stew"; Inv.Give(Me.p.Bags(), "stew", 1); g.Act("quick", null, 0); }); At(at + 7.1, () => Shot("food")); At(at + 9, End);
        }
        /* ---------- Скорость: что сколько стоит в разных местах ---------- */
        void Perf()
        {
            god = true; At(.3, () => Room.npcs.Clear()); double at = 1; var rec = new Dictionary<string, Unity.Profiling.ProfilerRecorder>(); foreach (var k in new[] { "Main Thread", "Render Thread" }) rec[k] = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Internal, k, 30); foreach (var k in new[] { "Draw Calls Count", "Triangles Count", "SetPass Calls Count" }) rec[k] = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, k);
            int n0 = 0; float t0 = 0; var ft = new FrameTiming[1]; double cpu = 0, gpu = 0, rt = 0; int nf = 0; sample = () => { FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { cpu += ft[0].cpuMainThreadFrameTime; rt += ft[0].cpuRenderThreadFrameTime; gpu += ft[0].gpuFrameTime; nf++; } };
            void Measure(string what) { At(at + .35, () => { n0 = Time.frameCount; t0 = Time.realtimeSinceStartup; cpu = gpu = rt = 0; nf = 0; }); At(at + 1.1, () => { int n = Time.frameCount - n0; Log($"{what}: {n / (Time.realtimeSinceStartup - t0):0} к/с, счёт {cpu / Math.Max(1, nf):0.0} мс, отрисовка {rt / Math.Max(1, nf):0.0} мс, видеокарта {gpu / Math.Max(1, nf):0.0} мс, вызовов {rec["Draw Calls Count"].LastValue}, треугольников {rec["Triangles Count"].LastValue / 1000}k, материалов {rec["SetPass Calls Count"].LastValue}"); }); at += 1.15; }
            if (seed == 7)
            { // сравнение по очереди: чужая нагрузка на видеокарту сбивает числа, снятые в разное время
                foreach (var key in new[] { "village", "" })
                {
                    var k = key; At(at, () => { var a = Room.map.areas.Find(q => q.key == k); if (a != null) { var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .8).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x)); } else Teleport(Room.map.size * .5, Room.map.size * .08, Math.PI / 2); }); at += 1.5;
                    var sum = new double[3]; for (int i = 0; i < 15; i++) { int m = i % 3; At(at, () => { g.set.leaves = m != 1; g.set.grass = m == 2 ? 0 : 42; }); At(at + .25, () => { n0 = Time.frameCount; t0 = Time.realtimeSinceStartup; }); At(at + .8, () => sum[m] += (Time.realtimeSinceStartup - t0) * 1000 / Math.Max(1, Time.frameCount - n0) / 5); at += .85; }
                    At(at, () => Log($"{(k == "" ? "лес" : k)}, мс на кадр: всё включено {sum[0]:0.0}, без листвы {sum[1]:0.0}, без травы {sum[2]:0.0}")); at += .1;
                }
                At(at + .1, End); return;
            }
            if (seed == 8)
            { // Цена прицела с отдельной картинкой: от бедра, коллиматор, оптика по очереди
                string[] guns = { "ak74_3", "ak74_3", "sv98_5" }; foreach (var key in new[] { "village", "" })
                {
                    var k = key; At(at, () => { var a = Room.map.areas.Find(q => q.key == k); if (a != null) { var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .8).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x)); } else Teleport(Room.map.size * .5, Room.map.size * .08, Math.PI / 2); }); at += 1.5;
                    var sum = new double[3]; for (int i = 0; i < 12; i++) { int m = i % 3; At(at, () => { var it = new Item(guns[m]); it.mag = 5; it.magId = "ammo" + it.d.cal + "_1"; Me.p.equip["w1"] = it; g.Act("slot", "w1"); I.aim = m > 0; }); At(at + 1, () => { n0 = Time.frameCount; t0 = Time.realtimeSinceStartup; if (m == 2 && !g.view.hands.Scoped) Log("прицел не поднят"); }); At(at + 1.6, () => { sum[m] += (Time.realtimeSinceStartup - t0) * 1000 / Math.Max(1, Time.frameCount - n0) / 4; }); at += 1.65; }
                    At(at, () => Log($"{(k == "" ? "лес" : k)}, мс на кадр: от бедра {sum[0]:0.0}, коллиматор {sum[1]:0.0}, оптика {sum[2]:0.0}")); at += .1;
                }
                At(at + .1, End); return;
            }
            foreach (var key in new[] { "village", "industrial", "" })
            {
                var k = key; At(at, () => { var a = Room.map.areas.Find(q => q.key == k); if (a != null) { var o = Room.map.roads.SelectMany(r => r.pts).Where(q => U.Dist(q, a) > a.r * .8).OrderBy(q => U.Dist(q, a)).First(); Teleport(o.x, o.y, Math.Atan2(a.y - o.y, a.x - o.x)); } else Teleport(Room.map.size * .5, Room.map.size * .08, Math.PI / 2); }); string nm = k == "" ? "лес" : k; Measure(nm);
                At(at, () => { g.set.grass = 0; }); Measure(nm + " без травы"); At(at, () => { g.set.shadows = 0; g.Apply(); Pace(); }); Measure(nm + " и без теней"); At(at, () => { g.set.scale = .5f; g.Apply(); Pace(); }); Measure(nm + " и вполовину мельче"); At(at, () => { g.set.grass = 42; g.set.shadows = 2; g.set.scale = 1; g.Apply(); Pace(); });
            }
            At(at + .1, End);
        }
        Action sample;
        /* ---------- Рельеф: склоны, пруды, подъём и спуск ---------- */
        void Hills()
        {
            god = true; At(.5, () => Room.npcs.Clear()); double at = 1; var r = new Rng(5); for (int i = 0; i < 6; i++) { int k = i; At(at, () => { Pt best = null; double bs = -1; for (int q = 0; q < 300; q++) { double x = r.Range(30, Room.map.size - 30), y = r.Range(30, Room.map.size - 30); if (!Room.space.Free(x, y, 1)) continue; double z = Room.Ground(x, y), low = 0; for (double a = 0; a < 6; a += .5) low = Math.Max(low, z - Room.Ground(x + Math.Cos(a) * 45, y + Math.Sin(a) * 45)); if (low > bs) { bs = low; best = new Pt(x, y); } } double to = 0, ds = -1; for (double a = 0; a < 6.2; a += .3) { double dz = Me.z - 0; dz = Room.Ground(best.x, best.y) - Room.Ground(best.x + Math.Cos(a) * 45, best.y + Math.Sin(a) * 45); if (dz > ds) { ds = dz; to = a; } } Teleport(best.x, best.y, to, -.08); Log($"высота {Me.z:0.0} м, перепад на 45 м {ds:0.0} м"); }); At(at + 1, () => Shot("hill" + k)); at += 1.2; }
            At(at, () => { var p = Room.map.land.pools.FirstOrDefault(); if (p != null) { Teleport(p.x + p.r + 5, p.y, Math.PI); Look(p.x, p.y, 0); } }); At(at + 1, () => Shot("pond")); At(at + 1.1, () => { I.my = 1; I.crouch = true; }); At(at + 2, () => { Shot("crouch"); I.crouch = false; }); At(at + 3.4, () => { Log($"вода по пояс: {Me.wet}"); Shot("wade"); }); At(at + 3.8, End);
        }
        /* ---------- Управление: нажатия идут через тот же разбор клавиш, что и у человека ---------- */
        void Keyboard()
        {
            var K = In.fake = new HashSet<KeyCode>(); double x = 0, y = 0, v = 0, y0 = 0; int mag = 0; void Tap(double at, KeyCode k) { At(at, () => K.Add(k)); At(at + .1, () => K.Remove(k)); }
            double Along(double a) => (Me.x - x) * Math.Cos(a) + (Me.y - y) * Math.Sin(a); void Mark() { x = Me.x; y = Me.y; } string Hand() => Me.active;
            At(.8, () => { Room.npcs.Clear(); var h = Room.map.hub; Teleport(h.x + 3, h.y + 3, 0); Mark(); });
            At(1, () => K.Add(KeyCode.W)); At(1.8, () => { v = U.Hypot(Me.vx, Me.vy); Check($"W: вперёд на {Along(g.yaw):0.0} м, скорость {v:0.0}", Along(g.yaw) > 1.5); });
            At(1.9, () => K.Add(KeyCode.LeftShift)); At(2.7, () => { double q = U.Hypot(Me.vx, Me.vy); Check($"Shift: спринт, скорость {q:0.0}, силы {Me.stam:0}", Me.sprint && q > v * 1.3 && Me.stam < 100); }); At(2.8, () => K.Remove(KeyCode.LeftShift));
            At(2.9, () => { K.Add(KeyCode.LeftAlt); y0 = g.yaw; }); At(2.95, () => { In.fakeTurn = 72; In.fakeLook = -6; }); At(3.1, () => { Check($"Alt: голова повёрнута на {g.view.head.x:0.00}, взгляд туловища на {U.AngDiff(y0, g.yaw):0.00}, скорость {U.Hypot(Me.vx, Me.vy):0.0}", g.view.head.x > .8 && Math.Abs(U.AngDiff(y0, g.yaw)) < .001 && U.Hypot(Me.vx, Me.vy) > 3); Shot("head"); }); At(3.2, () => K.Remove(KeyCode.LeftAlt)); At(3.47, () => Check($"Alt отпущена: голова вернулась, осталось {g.view.head.x:0.000}", Math.Abs(g.view.head.x) < .04 && Math.Abs(U.AngDiff(y0, g.yaw)) < .001)); double z0 = 0; At(3.48, () => z0 = Me.z); Tap(3.5, KeyCode.Space); At(3.75, () => { Check($"пробел: прыжок на {Me.z - z0:0.00} м", Me.air && Me.z > z0 + .3); Shot("jump"); }); At(3.9, () => { K.Remove(KeyCode.W); }); At(4.4, () => { Mark(); K.Add(KeyCode.D); }); At(5, () => { Check($"D: вправо на {Along(g.yaw + Math.PI / 2):0.0} м", Along(g.yaw + Math.PI / 2) > .8); K.Remove(KeyCode.D); });
            At(5.2, () => { y0 = g.yaw; In.fakeTurn = 40; In.fakeLook = 10; }); double p0 = 0; At(5.4, () => { Check($"мышь вправо и вверх: поворот на {U.AngDiff(y0, g.yaw):0.00}, наклон {g.pitch:0.00}", U.AngDiff(y0, g.yaw) > .3 && g.pitch > .05); p0 = g.pitch; }); At(5.5, () => { mag = Me.p.equip["w1"].mag; K.Add(KeyCode.Mouse0); }); At(6, () => { Check($"отдача подняла прицел на {(g.pitch - p0) * 57.3:0.0}°", g.pitch > p0 + .008); K.Remove(KeyCode.Mouse0); Check($"ЛКМ: из магазина ушло {mag - Me.p.equip["w1"].mag}", Me.p.equip["w1"].mag < mag - 2); }); At(6.3, () => { mag = Me.p.equip["w1"].mag; }); At(6.5, () => { Check("отпущенная кнопка прекращает огонь", Me.p.equip["w1"].mag == mag); Check($"прицел вернулся, осталось {(g.pitch - p0) * 57.3:0.0}°", g.pitch < p0 + .06); });
            At(6.55, () => K.Add(KeyCode.Mouse0)); At(6.6, () => K.Remove(KeyCode.Mouse0)); At(6.9, () => Check($"короткий щелчок: выстрелов {mag - Me.p.equip["w1"].mag}", Me.p.equip["w1"].mag < mag)); Tap(7, KeyCode.R); At(7.2, () => Check("R: перезарядка", Me.reload != null)); At(10.4, () => Check($"магазин полон: {Me.p.equip["w1"].mag}", Me.reload == null && Me.p.equip["w1"].mag == 35));
            Tap(10.5, KeyCode.Alpha2); At(11, () => Check("2: второе оружие", Hand() == "w2")); Tap(11.1, KeyCode.Alpha3); At(11.6, () => Check("3: нож", Hand() == "knife")); At(11.7, () => In.fakeWheel = -1); At(12.2, () => Check("колесо: следующее оружие", Hand() == "w1")); At(12.3, () => Me.hp = 40); Tap(12.4, KeyCode.Alpha4); At(12.7, () => { Check("4: бинт применяется", Me.use != null); K.Add(KeyCode.Mouse1); }); At(12.78, () => { Check("ПКМ: лечение отменено, прицел не поднят", Me.use == null && Me.heal == null && Me.ads < .05); K.Remove(KeyCode.Mouse1); });
            Tap(12.8, KeyCode.Tab); At(13.1, () => Check("Tab: вещи", g.screens.name == "inv")); Tap(13.2, KeyCode.M); At(13.5, () => Check("M: карта", g.screens.name == "map")); Tap(13.6, KeyCode.M); At(13.9, () => Check("M ещё раз: закрыта", g.screens.name == null)); Tap(14, KeyCode.Escape); At(14.3, () => Check("Esc: пауза", g.screens.name == "pause")); Tap(14.4, KeyCode.Escape); At(14.7, () => Check("Esc ещё раз: игра", g.screens.name == null));
            Cont box = null; At(14.8, () => { box = Room.conts.First(c => c.grid.items.Count > 0 && c.type != "art" && Room.map.areas.All(q => !q.infected || U.Dist(q, c) > q.r + 5)); Put(new Pt(box.x + .9, box.y + .9)); }); At(15.1, () => Look(box.x, box.y, .4)); Tap(15.2, KeyCode.F); At(15.6, () => Check("F: обыск", Me.open != null && g.screens.name == "inv")); Tap(19, KeyCode.F); At(19.3, () => { var left = Me.open?.grid.items ?? new List<Item>(); Check($"F: забрать всё, осталось {left.Count}: " + string.Join(", ", left.Select(o => $"{o.d.name} {o.d.w}×{o.d.h}{(o.hid ? " не осмотрено" : "")}")), Me.open != null && left.All(o => !o.hid && !Me.p.Bags().Any(b => b.HasSpot(o)))); }); Tap(19.4, KeyCode.Tab); At(19.7, () => { Check("Tab: закрыть", g.screens.name == null && Me.open == null); var h = Room.map.hub; Teleport(h.x + 3, h.y + 3, 0); });
            At(19.8, () => K.Add(KeyCode.C)); At(20.3, () => { Check($"C: присед, глаза на {Me.Eye.z - Me.z:0.00} м", Me.crouch > .9); Shot("crouch"); K.Remove(KeyCode.C); }); At(20.7, () => { Check("C отпущена: встал", Me.crouch < .1); K.Add(KeyCode.Q); }); At(21.1, () => { Check($"Q: наклон {Me.lean:0.00} м", Me.lean < -.2); Shot("lean"); K.Remove(KeyCode.Q); K.Add(KeyCode.E); }); At(21.6, () => { Check($"E: наклон {Me.lean:0.00} м", Me.lean > .2); K.Remove(KeyCode.E); }); bool lit = false; At(21.7, () => lit = g.view.TorchOn); Tap(21.8, KeyCode.T); At(22.3, () => Check("T: фонарь", g.view.TorchOn != lit)); bool beam = false; At(22.31, () => beam = g.set.laser); Tap(22.32, KeyCode.V); At(22.6, () => { Check("V: ЛЦУ переключён", g.set.laser != beam); g.set.laser = beam; });
            At(22.4, () => { g.Act("slot", "w1"); K.Add(KeyCode.Mouse1); }); At(23.4, () => { Check($"ПКМ: прицел, угол {g.view.fov:0.0}", Me.ads > .95 && g.view.zoom > 1.2f); Shot("ads"); K.Remove(KeyCode.Mouse1); }); At(23.5, () => g.set.togAim = g.set.togCrouch = true); Tap(23.6, KeyCode.Mouse1); Tap(23.8, KeyCode.C); At(24.4, () => { Check($"режим «нажать ещё раз»: прицел и присед держатся ({Me.ads:0.00}, {Me.crouch:0.00}, {Me.active}, сил {Me.stam:0})", Me.ads > .95 && Me.crouch > .9); }); Tap(24.5, KeyCode.Mouse1); Tap(24.6, KeyCode.Space); At(25.3, () => { Check("повторное нажатие убирает прицел, прыжок поднимает из приседа", Me.ads < .05 && Me.crouch < .1); g.set.togAim = g.set.togCrouch = false; });
            // Спринт поднимает из приседа при удержании и при переключении
            At(25.4, () => { K.Add(KeyCode.C); K.Add(KeyCode.W); }); At(25.8, () => { Check("присел на ходу", Me.crouch > .9); K.Add(KeyCode.LeftShift); }); At(26.4, () => { Check($"Shift поднял из приседа, C всё ещё зажата: скорость {U.Hypot(Me.vx, Me.vy):0.0}", Me.crouch < .1 && Me.sprint); K.Clear(); }); At(26.6, () => { g.set.togCrouch = true; var h = Room.map.hub; Teleport(h.x + 3, h.y + 3, 0); }); Tap(26.7, KeyCode.C); At(27.1, () => { Check("переключатель: присел", Me.crouch > .9); K.Add(KeyCode.W); K.Add(KeyCode.LeftShift); }); At(27.7, () => { Check("переключатель: Shift поднял", Me.crouch < .1 && Me.sprint); K.Clear(); g.set.togCrouch = false; });
            // Перелезание с клавиш
            double side = 0; At(27.9, () => { var S = Room.space; bool ok = false; var h = Room.map.hub; foreach (var c in S.cols.Where(c => c.h >= .8 && c.h <= 1.2 && c.lo < .2 && Math.Max(c.Ex, c.Ey) > .5).OrderBy(c => U.Dist(c.x, c.y, h.x, h.y))) { for (double a = 0; a < 6.2 && !ok; a += .4) { double R = Math.Max(c.Ex, c.Ey) + 2, X = c.x + Math.Cos(a) * R, Y = c.y + Math.Sin(a) * R; if (!S.Free(X, Y, .5)) continue; double d = S.Cast(X, Y, Room.Ground(X, Y) + .47, -Math.Cos(a), -Math.Sin(a), 0, R + 1); if (S.hitCol != c || d < .8 || S.hitX * Math.Cos(a) + S.hitY * Math.Sin(a) < .85 * U.Hypot(S.hitX, S.hitY)) continue; ok = true; Put(new Pt(X - Math.Cos(a) * (d - .5), Y - Math.Sin(a) * (d - .5))); turn = g.yaw = a + Math.PI; g.pitch = 0; } if (ok) break; } side = Me.stam; Mark(); }); At(28.3, () => K.Add(KeyCode.W)); Tap(28.4, KeyCode.Space); At(28.5, () => { Check("пробел у препятствия: перелезает", Me.climb != null); Shot("climb"); }); At(29.5, () => { K.Clear(); Check($"препятствие позади или под ногами, прошёл {Along(g.yaw):0.0} м", Me.climb == null && Along(g.yaw) > .6); End(); });
        }
        /* ---------- Выбор патронов на удержание и быстрые слоты с клавиш ---------- */
        void Rounds()
        {
            var K = In.fake = new HashSet<KeyCode>(); double at = .8; void Do(double dt, Action a) { At(at, a); at += dt; } void Tap(KeyCode k) { Do(.1, () => K.Add(k)); Do(.15, () => K.Remove(k)); } void Wheel(float v) => Do(.1, () => In.fakeWheel = v); void Over(string id) => Do(.15, () => Send(EventType.MouseMove, Of(id)));
            const string A1 = "ammo545_1", A3 = "ammo545_3", A5 = "ammo545_5"; Profile p = null; Item w = null; int n0 = 0; int Has(string id) => Inv.Count(p.Bags(), o => o.id == id); string Now() => $"{w.mag} {w.magId}, выбрано {g.ammo.Choice ?? "нет"}"; string Q() => string.Join(" ", p.quick.Select(o => o ?? "-"));
            Do(.4, () => { p = Me.p; if (Room != null) { Room.npcs.Clear(); var h = Room.map.hub; Teleport(h.x + 3, h.y + 3, 0); } p.equip["armor"] = new Item("combat_3"); p.equip["pack"] = new Item("pack_2"); w = p.equip["w1"] = new Item("ak74_3") { mag = 12, magId = A1 }; Me.active = "w1"; Me.cd = 0; foreach (var b in p.Bags()) b.items.Clear(); Inv.Give(p.Bags(), A1, 90); Inv.Give(p.Bags(), A3, 45); Inv.Give(p.Bags(), A5, 20); foreach (var id in new[] { "med_1", "stew", "tea" }) Inv.Give(p.Bags(), id, 2); for (int i = 0; i < p.quick.Length; i++) p.quick[i] = null; });
            Tap(KeyCode.R); Do(.1, () => { Check($"короткое нажатие: обычная перезарядка, {Me.reload?.ammo}", Me.reload?.ammo == A1 && !g.ammo.Open); Me.reload = null; w.mag = 30; });
            Do(.12, () => K.Add(KeyCode.R)); Do(.25, () => Check("список появляется не сразу", !g.ammo.Open && Me.reload == null)); Do(.1, () => { Check("удержание: список открыт, отмечен заряженный тип. " + Now(), g.ammo.Open && g.ammo.Choice == A1); Shot("open"); });
            Wheel(-1); Do(.1, () => { Check("колесо вниз: следующий тип, оружие то же. " + Now(), g.ammo.Choice == A3 && Me.active == "w1"); Shot("wheel"); }); Wheel(1); Wheel(1); Do(.1, () => Check("колесо вверх по кругу. " + Now(), g.ammo.Choice == A5)); Tap(KeyCode.Alpha2); Do(.1, () => Check("цифра 2: второй тип, оружие то же. " + Now(), g.ammo.Choice == A3 && Me.active == "w1"));
            Do(.1, () => K.Remove(KeyCode.R)); Do(.2, () => { Check($"отпущена: заряжается {Me.reload?.ammo}", !g.ammo.Open && Me.reload?.ammo == A3); Shot("reload"); }); Do(.2, () => { if (Me.reload != null) Me.reload.t = Me.reload.total; }); Do(.2, () => { Check($"магазин с новым типом, прежние в сумке: {Now()}, {Has(A1)} и {Has(A3)}", w.mag == 30 && w.magId == A3 && Has(A1) == 120 && Has(A3) == 15); Shot("done"); });
            // Клавиша берётся из настроек
            Do(.1, () => { g.set.keys[Bind.Reload][0] = KeyCode.G; g.hud.Refresh(); K.Add(KeyCode.R); }); Do(.1, () => { }); Do(.4, () => { }); Do(.1, () => { Check("перезарядка на G: R ничего не открывает", !g.ammo.Open && Me.reload == null); K.Remove(KeyCode.R); K.Add(KeyCode.G); }); Do(.4, () => { }); Do(.1, () => { Check("G открывает список", g.ammo.Open); Shot("rebound"); });
            // Окно закрывает список, ничего не зарядив
            Do(.1, () => K.Add(KeyCode.Tab)); Do(.2, () => K.Remove(KeyCode.Tab)); Do(.1, () => { Check("открытое окно убирает список", g.screens.name == "inv" && !g.ammo.Open); K.Remove(KeyCode.G); }); Do(.1, () => { Check("и ничего не заряжает", Me.reload == null && w.magId == A3); g.set.keys[Bind.Reload][0] = KeyCode.R; });
            // Быстрые слоты: наведение и клавиша
            Over("med_1"); Do(.1, () => Shot("hover")); Tap(KeyCode.Alpha5); Do(.1, () => Check("5 над бинтом: второй слот. " + Q(), p.quick[1] == "med_1")); Tap(KeyCode.Alpha6); Do(.1, () => Check("6 без движения мыши: третий слот. " + Q(), p.quick[2] == "med_1")); Over("stew"); Tap(KeyCode.Alpha4); Do(.1, () => { Check("4 над тушёнкой: первый слот. " + Q(), p.quick[0] == "stew"); Shot("quick"); });
            Over("tea"); Tap(KeyCode.Alpha9); Do(.1, () => { Check("9 с курткой на четыре слота: не кладётся. " + Q(), p.quick[5] == null); Shot("closed"); }); Over("ak74_3"); Tap(KeyCode.Alpha4); Do(.1, () => { Check("4 над автоматом: слот прежний, автомат на месте. " + Q(), p.quick[0] == "stew" && p.equip["w1"] == w && Me.active == "w1"); Shot("gun"); });
            Do(.1, () => g.set.keys[Bind.Quick1][0] = KeyCode.Z); Over("tea"); Tap(KeyCode.Z); Do(.1, () => { Check("слот 1 на Z: чай в первом слоте. " + Q(), p.quick[0] == "tea"); g.set.keys[Bind.Quick1][0] = KeyCode.Alpha4; });
            if (seed == 2) { Do(.2, () => { p.stash.Add(new Item("med_3")); g.screens.Draw(); }); Over("med_3"); Tap(KeyCode.Alpha7); Do(.1, () => { Check($"7 над аптечкой в схроне: она в сумке ({Has("med_3")}). " + Q(), p.quick[3] == "med_3" && Has("med_3") == 1 && p.stash.items.All(o => o.id != "med_3")); Shot("stash"); }); Do(.2, () => { g.CloseUi(); g.OpenUi("trade", "luba"); }); Do(.1, () => { var own = Root.Query<VisualElement>(className: "it").ToList().Find(e => e.userData is Grids.Ref r && r.from.c != "shop" && r.it.id == "stew"); Send(EventType.MouseMove, own.worldBound.center); }); Tap(KeyCode.Alpha5); Do(.1, () => { Check("5 над своей тушёнкой у торговца. " + Q(), p.quick[1] == "stew"); Shot("trade"); }); Over("bread"); }
            else
            {
                Cont box = null; Do(.2, () => { box = Room.DropNear(Me, new Item("med_3")); Me.open = box; g.screens.Draw(); }); Over("med_3"); Tap(KeyCode.Alpha7); Do(.1, () => { Check($"7 над аптечкой в куче: она в сумке ({Has("med_3")}). " + Q(), p.quick[3] == "med_3" && Has("med_3") == 1 && box.grid.items.Count == 0); Shot("loot"); });
                Do(.2, () => { while (Inv.Give(p.Bags(), "nails") == 0) { } box = Room.DropNear(Me, new Item("med_4")); Me.open = box; g.screens.Draw(); }); Over("med_4"); Tap(KeyCode.Alpha7); Do(.1, () => { Check("сумки полны: вещь на месте, слот прежний. " + Q(), p.quick[3] == "med_3" && box.grid.items.Count == 1); Shot("full"); Inv.Consume(p.Bags(), "nails", 9999); });
            }
            Do(.2, g.CloseUi); Do(.1, () => n0 = Has("tea")); Tap(KeyCode.Alpha4); Do(.2, () => { Check($"4 в игре: пьёт чай из слота ({Me.use?.id})", Me.use?.id == "tea"); g.Act("cancel"); });
            // Одного типа выбирать не из чего: перезарядка сразу по нажатию
            Do(.1, () => { Inv.Consume(p.Bags(), A1, 999); Inv.Consume(p.Bags(), A5, 999); w.mag = 3; }); Do(.1, () => K.Add(KeyCode.R)); Do(.4, () => Check($"один тип: перезарядка сразу, {Me.reload?.ammo}", Me.reload?.ammo == A3)); Do(.1, () => { Check("и список не мешает", !g.ammo.Open); K.Clear(); }); Do(.2, () => Shot("last")); Do(.1, End);
        }
        void Menus()
        {
            double q = 0; At(2, () => Shot("menu")); At(2.4, () => g.Play()); At(2.45, () => Shot("loading")); At(6, () => { Check("«Начать» открывает бар", g.InBar && !g.inMenu && !g.busy); Shot("bar"); }); At(6.3, g.ToRaid); At(6.35, () => Shot("loading2")); At(14, () => { Check("из бара начался рейд", Room != null && !g.busy); Shot("hello"); });
            At(14.5, () => g.screens.Open("pause")); At(14.9, () => q = Room.t); At(15.3, () => Shot("pause")); At(15.6, () => Check($"на паузе время стоит ({q:0.00} и {Room.t:0.00})", Math.Abs(q - Room.t) < 1e-9)); At(15.7, g.CloseUi); At(16.2, () => Check("после паузы время идёт", Room.t > q));
            At(16.4, () => g.screens.Open("pause", "leave")); At(16.8, () => Shot("leave")); At(17, g.ToBar); At(20, () => { Check("после ухода из рейда снаряжение пропало, игрок в баре", g.InBar && Me.p.equip["armor"] == null && Me.p.equip["w1"] == null); }); At(20.2, g.ToMenu); At(21.2, () => { Check("возврат в главное меню", g.inMenu && g.screens.name == "menu"); Shot("menu2"); }); At(21.6, End);
        }

        /* ---------- Звук: громкость каждого события на выходе игры ---------- */
        /// <summary>Снимает общий звук перед динамиками и глушит его: прогоны проверок идут молча.</summary>
        sealed class Meter : MonoBehaviour
        {
            double sum, all; int n, total; float peak; double top;
            void OnAudioFilterRead(float[] d, int ch) { lock (this) { foreach (float v in d) { sum += v * v; all += v * v; total++; if (Mathf.Abs(v) > peak) peak = Mathf.Abs(v); if (++n >= 9600) { top = Math.Max(top, sum / n); sum = 0; n = 0; } } } Array.Clear(d, 0, d.Length); }
            public void Zero() { lock (this) { sum = all = top = 0; n = total = 0; peak = 0; } }
            /// <summary>Громче всего за 100 мс, в среднем, дБ, и пик.</summary>
            public (double top, double mean, float peak) Read() { lock (this) return (10 * Math.Log10(Math.Max(1e-12, Math.Max(top, n > 4000 ? sum / n : 0))), 10 * Math.Log10(Math.Max(1e-12, all / Math.Max(1, total))), peak); }
        }
        Meter meter; Meter Ear { get { if (!meter) { var l = UnityEngine.Object.FindAnyObjectByType<AudioListener>(); if (l) meter = l.gameObject.AddComponent<Meter>(); } return meter; } }
        void Sounds()
        {
            double t0 = 0; float worstPeak = 0; double bed = 0; void Take(string name, double dur, Action a) { At(t0, () => { Ear.Zero(); a?.Invoke(); }); At(t0 + dur - .05, () => { var (top, mean, peak) = Ear.Read(); worstPeak = Mathf.Max(worstPeak, peak); Log($"{name,-26} громче всего {top,6:0.0}  в среднем {mean,6:0.0}  пик {peak:0.00}{(bed < 0 && top < bed ? "  ТИШЕ ФОНА" : "")}"); }); t0 += dur; }
            void Make(string name, double dur, double d, Action<Ev> set) => Take(name + (d > 0 ? $", {d} м" : ""), dur, () => { var e = new Ev { who = d > 0 ? "кто-то" : Me.id, x = Me.x + Math.Cos(g.yaw) * d, y = Me.y + Math.Sin(g.yaw) * d }; set(e); g.sfx.Event(e, Me); });
            At(0, () => { Room.npcs.Clear(); god = true; Me.p.money = 0; }); t0 = 2; Take("фон снаружи", 4, null); At(t0, () => bed = Ear.Read().mean); Take("шаги", 2, () => I.my = 1); Take("спринт", 2, () => I.sprint = true); At(t0, Stop); t0 += .4; if (weather != "overcast") { Take("фон под крышей", 5, () => g.sfx.Indoors = () => true); At(t0, End); return; }
            foreach (var c in new[] { "pistol", "smg", "assault", "sniper", "shotgun" }) { Make("выстрел " + c, 1.2, 0, e => { e.t = "shot"; e.cls = c; }); if (c == "assault") Make("выстрел " + c, 1.6, 60, e => { e.t = "shot"; e.cls = c; }); } Make("выстрел assault", 1.8, 160, e => { e.t = "shot"; e.cls = "assault"; });
            Take("очередь ППШ", 1.2, () => { for (int i = 0; i < 12; i++) At(t + i * .066, () => g.sfx.Event(new Ev { t = "shot", who = Me.id, cls = "smg", x = Me.x, y = Me.y }, Me)); }); Make("глушитель", .8, 0, e => { e.t = "shot"; e.silent = true; }); Make("перезарядка", 2.4, 0, e => { e.t = "reload"; e.dur = 2; }); Make("щелчок пустого", .6, 0, e => e.t = "dry"); Make("попадание по нам", .9, 0, e => { e.t = "hit"; e.player = true; }); Make("попадание", .6, 15, e => { e.t = "hit"; e.byPlayer = true; }); Make("тело упало", 1.4, 10, e => e.t = "death"); Make("окрик", 1.2, 15, e => { e.t = "spotted"; e.rig = "gun"; });
            foreach (var k in new[] { "dog", "hog", "neighbor", "welder", "draft", "duty" }) Make("рык " + k, 1.1, 8, e => { e.t = "growl"; e.type = k; }); foreach (var id in new[] { "med_1", "med_2", "bread", "vodka" }) Make("применить " + id, 1.3, 0, e => { e.t = "use"; e.id = id; e.cat = Data.items[id].cat; });
            Make("ящик", 1.2, 0, e => e.t = "open"); Make("находка", .6, 0, e => { e.t = "reveal"; e.tier = 1; }); Make("редкая находка", 1.6, 0, e => { e.t = "reveal"; e.tier = 4; }); Make("записка", 1.1, 0, e => e.t = "note"); Make("разряд", 1, 6, e => e.t = "zap"); Make("пар", 1.1, 6, e => { e.t = "burnin"; e.kind = "steam"; }); Make("новости", 2.5, 0, e => e.t = "news"); Make("зонд", 3, 40, e => e.t = "probe"); foreach (var k in new[] { "tap", "open", "move", "no", "up", "cash", "craft" }) { var q = k; Take("окно: " + k, .6, () => g.sfx.Ui(q)); }
            Take("фон под крышей", 5, () => g.sfx.Indoors = () => true); At(t0, () => { Check($"ни один звук не упёрся в предел, пик {worstPeak:0.00}", worstPeak < 1); End(); });
        }

        /* ---------- Окна: настоящие события указателя ---------- */
        VisualElement Root => g.screens.root; Vector2 spot;
        void Send(EventType k, Vector2 p, int button = 0, int clicks = 1, EventModifiers m = EventModifiers.None)
        {
            var e = new Event { type = k, mousePosition = p, button = button, clickCount = clicks, modifiers = m }; var target = Root.panel.Pick(p) ?? Root;
            if (k == EventType.MouseDown) { using var v = PointerDownEvent.GetPooled(e); v.target = target; target.SendEvent(v); }
            else if (k == EventType.MouseUp) { using var v = PointerUpEvent.GetPooled(e); v.target = target; target.SendEvent(v); }
            else { using var v = PointerMoveEvent.GetPooled(e); v.target = target; target.SendEvent(v); }
        }
        Vector2 Of(string id) { var f = Root.Query<VisualElement>(className: "it").ToList().Find(e => e.userData is Grids.Ref r && r.it.id == id); return f != null ? f.worldBound.center : Vector2.zero; }
        Vector2 El(string cls, int n = 0) { var l = Root.Query<VisualElement>(className: cls).ToList(); return n < l.Count ? l[n].worldBound.center : Vector2.zero; }
        Item Pm() => Me.p.Bags().SelectMany(q => q.items).First(o => o.id == "pm_1");
        void Windows()
        {
            Profile p = null; Cont box = null; At(0, () => { p = Me.p; Room.npcs.Clear(); Room.anoms.Clear(); });
            At(.5, () =>
            {
                box = Room.conts.Where(c => Room.map.areas.All(q => !q.infected || U.Dist(q, c) > q.r + 5)).OrderByDescending(c => c.grid.w * c.grid.h).First(); { int c = Room.space.NearestFree(box.x + Math.Sin(-box.rot) * -1.3, box.y + Math.Cos(box.rot) * 1.3, 6); Put(c >= 0 ? Room.space.CellPt(c) : new Pt(box.x + .9, box.y + .9)); Look(box.x, box.y, .8); } box.grid.items.Clear(); Inv.Give(box.grid, "aks74u_1"); Inv.Give(box.grid, "med_1", 2); Inv.Give(box.grid, "stew"); foreach (var o in box.grid.items) o.hid = true; box.searched = false;
            });
            At(1.2, () => Shot("prompt")); At(1.4, g.Interact); At(1.7, () => { Check("окно обыска открылось", g.screens.name == "inv" && Me.open == box); Shot("search"); });
            // Лечение прямо из ящика: двойной щелчок только перекладывает, применяет меню, правая кнопка отменяет
            At(3, () => { Me.hp = 40; Me.p.Bags().ForEach(b => b.items.RemoveAll(o => o.id == "med_2")); var m = new Item("med_2", 2); box.grid.Add(m); box.stamp++; g.screens.Draw(); }); At(3.1, () => Send(EventType.MouseDown, Of("med_2"), 0, 2)); At(3.2, () => { Check("двойной щелчок не лечит, аптечка легла в карманы", Me.use == null && p.pockets.items.Any(o => o.id == "med_2") && !box.grid.items.Any(o => o.id == "med_2")); p.pockets.items.RemoveAll(o => o.id == "med_2"); box.grid.Add(new Item("med_2", 2)); box.stamp++; g.screens.Draw(); });
            At(3.3, () => Send(EventType.MouseDown, Of("med_2"), 1)); At(3.4, () => Click(Row("Применить"))); At(3.55, () => { Check("аптечка применяется прямо из ящика", Me.use?.cont == box); Shot("use-box"); }); At(3.65, () => Send(EventType.MouseDown, Of("stew"), 1)); At(3.75, () => Check("правая кнопка в окне отменила лечение и не открыла меню", Me.use == null && Root.Q(className: "menu") == null && box.grid.items.Any(o => o.id == "med_2" && o.n == 2)));
            At(3.8, () => { Check("всё осмотрено", box.grid.items.All(o => !o.hid)); Send(EventType.MouseMove, Of("aks74u_1")); }); At(4.05, () => Shot("card"));
            At(4.1, () => Send(EventType.MouseDown, Of("aks74u_1"), 0, 1, EventModifiers.Control)); At(4.3, () => { Send(EventType.MouseUp, Of("aks74u_1")); Check("Ctrl и щелчок переложили АКС в рюкзак", p.equip["pack"].grid.items.Any(o => o.id == "aks74u_1")); });
            // Перетаскивание из рюкзака в слот второго оружия
            At(4.5, () => Send(EventType.MouseDown, Of("aks74u_1"))); At(4.6, () => Send(EventType.MouseMove, Of("aks74u_1") + new Vector2(20, 5))); At(4.7, () => Send(EventType.MouseMove, El("eq", 1))); At(4.9, () => Shot("drag")); At(5.1, () => Send(EventType.MouseUp, El("eq", 1)));
            At(5.3, () => Check("АКС встал во второй слот, ПМ ушёл в сумки", p.equip["w2"]?.id == "aks74u_1" && p.Bags().Any(b => b.items.Any(o => o.id == "pm_1"))));
            At(5.4, () => { int med = Inv.Count(p.Bags(), o => o.id == "med_1"); g.screens.TakeAll(); Check("«Забрать всё» забрало аптечки и тушёнку", Inv.Count(p.Bags(), o => o.id == "med_1") == med + 2 && box.grid.items.Count == 0); Check("аптечки легли в начатую стопку", p.Bags().Sum(b => b.items.Count(o => o.id == "med_1")) == 1); Check("тушёнка и аптечка в карманах", p.pockets.items.Any(o => o.id == "stew") && p.pockets.items.Any(o => o.id == "med_2")); });
            At(5.6, () => Send(EventType.MouseDown, Of("stew"), 1)); At(5.62, () => box.stamp++); At(5.9, () => { Check("меню правой кнопки открыто и пережило обновление окна", Root.Q(className: "menu") != null); Shot("menu"); }); At(6, () => { Send(EventType.MouseDown, El("plate")); Check("меню закрылось щелчком мимо", Root.Q(className: "menu") == null); });
            // Поворот и укладка на новое место
            At(6.1, () => Send(EventType.MouseDown, Of("pm_1"))); At(6.2, () => Send(EventType.MouseMove, Of("pm_1") + new Vector2(12, 12)));
            At(6.3, () =>
            {
                g.screens.grids.Rotate(); var gr = p.equip["pack"].grid; var b = Root.Query<VisualElement>(className: "grid").ToList()[1].worldBound; var pm = Pm(); int r = pm.r == 0 ? 1 : 0, w = r == 0 ? pm.d.w : pm.d.h, h = r == 0 ? pm.d.h : pm.d.w;
                for (int y = 0; y < gr.h; y++) for (int x = 0; x < gr.w; x++) if (gr.Fits(pm, x, y, r)) spot = b.position + new Vector2((x + w / 2f) * Grids.C, (y + h / 2f) * Grids.C); Send(EventType.MouseMove, spot);
            });
            At(6.5, () => Shot("rotate")); At(6.6, () => { int r0 = Pm().r; Send(EventType.MouseUp, spot); Check("ПМ повёрнут и уложен", Pm().r != r0); });
            At(6.8, () => { g.CloseUi(); g.OpenUi("map"); }); At(7.2, () => Shot("map")); At(7.4, () => { g.CloseUi(); g.OpenUi("inv"); });
            // Вещь, вынесенная за край окна, падает на землю
            At(7.45, () => { spot = Of("stew"); Send(EventType.MouseDown, spot); }); At(7.5, () => Send(EventType.MouseMove, spot + new Vector2(14, 0))); At(7.55, () => { var w = Root.Q(className: "win").worldBound; spot = new Vector2(w.xMin > 60 ? w.xMin / 2 : w.center.x, w.xMin > 60 ? w.center.y : w.yMin / 2); Send(EventType.MouseMove, spot); }); At(7.6, () => Shot("throw")); At(7.65, () => { int n = Inv.Count(p.Bags(), o => o.id == "stew"); Send(EventType.MouseUp, spot); Check($"тушёнка выброшена за край окна, было {n}", n > 0 && Inv.Count(p.Bags(), o => o.id == "stew") == 0 && Room.conts.Any(c => c.type == "ground" && c.grid.items.Any(o => o.id == "stew"))); });
            // Сброс рюкзака и обыск сброшенного
            At(7.7, () => Send(EventType.MouseDown, Of("pack_1"))); At(7.8, () => Send(EventType.MouseMove, Of("pack_1") + new Vector2(14, 0))); At(7.9, () => Send(EventType.MouseMove, El("ground"))); At(8, () => { Send(EventType.MouseUp, El("ground")); Check("рюкзак сброшен на землю", p.equip["pack"] == null && Room.conts.Any(c => c.type == "packdrop")); });
            At(8.3, () => Shot("nopack")); At(8.5, g.CloseUi); At(8.9, () => { var c = Room.conts.Find(q => q.type == "packdrop"); Look(c.x, c.y, .1); }); At(9.2, () => Shot("dropped")); At(9.4, g.Interact); At(9.9, () => { Check("сброшенный рюкзак можно открыть", Me.open?.type == "packdrop"); Shot("packdrop"); });
            // Обмен: вещь 2 на 2 против четырёх мелких
            Item a = null; At(10.1, () => { g.CloseUi(); p.equip["pack"] = new Item("pack_3"); var gr = p.equip["pack"].grid; a = new Item(Data.itemList.Find(d => d.w == 2 && d.h == 2 && d.stack == 1 && d.cat != "pack").id); gr.Place(a, 0, 0); var small = Data.itemList.Where(d => d.w == 1 && d.h == 1).Take(4).ToList(); for (int i = 0; i < 4; i++) gr.Place(new Item(small[i].id), 3 + i % 2, 1 + i / 2); Log("обмен: " + a.d.name + " на " + string.Join(", ", small.Select(d => d.name))); g.OpenUi("inv"); });
            At(10.4, () => { spot = Of(a.id); Send(EventType.MouseDown, spot); }); At(10.5, () => Send(EventType.MouseMove, spot + new Vector2(20, 5))); At(10.6, () => { spot = Root.Query<VisualElement>(className: "grid").ToList()[1].worldBound.position + new Vector2(4 * Grids.C, 2 * Grids.C); Send(EventType.MouseMove, spot); }); At(10.9, () => { Check("рамка обмена зелёная", Root.Q(className: "foot")?.ClassListContains("ok") == true); Shot("swap"); }); At(11.1, () => { Send(EventType.MouseUp, spot); var gr = p.equip["pack"].grid; Check("вещь 2 на 2 поменялась местами с четырьмя мелкими", a.x == 3 && a.y == 1 && gr.items.Count(o => o != a && o.x < 2 && o.y < 2) == 4); }); At(11.4, () => Shot("swapped"));
            // Пустой рюкзак: свернуть и развернуть из меню
            Item bag = null; At(11.6, () => { var gr = p.equip["pack"].grid; gr.items.Clear(); bag = new Item("pack_2"); gr.Place(bag, 0, 0); gr.Place(new Item("pack_4") { fold = true }, 4, 0); g.screens.Draw(); }); At(11.9, () => Send(EventType.MouseDown, Of("pack_2"), 1)); At(12.1, () => Shot("fold-menu")); At(12.2, () => Click(Row("Свернуть"))); At(12.5, () => { Check("рюкзак свёрнут в 1 на 2", bag.fold && bag.W == 1 && bag.H == 2); Shot("folded"); });
            At(12.8, () => Send(EventType.MouseDown, Of("pack_2"), 1)); At(13, () => Click(Row("Развернуть"))); At(13.3, () => { Check("рюкзак развёрнут", !bag.fold); Shot("unfolded"); }); At(13.7, End);
        }

        /* ---------- Бар: места и окна ---------- */
        Act Place(string kind, string id = null, int i = 0) => g.Room.map.act.Find(a => a.kind == kind && (id == null || a.id == id) && a.i == i);
        void Stand(Act a) { var s = g.Room.map.start; double k = Math.Atan2(s.y - a.y, s.x - a.x); int c = g.Room.space.NearestFree(a.x + Math.Cos(k) * .3, a.y + Math.Sin(k) * .3, 6); if (c >= 0) Put(g.Room.space.CellPt(c)); if (a.npc != null) Look(a.npc.x, a.npc.y, a.npc.sit ? 1.1 : 1.5); else { var o = a.look ?? a; Look(o.x, o.y, 1.1); } }
        void Bar()
        {
            At(10.5, () => Ear.Zero()); At(11.05, () => { var (top, mean, peak) = Ear.Read(); Log($"у приёмника: громче всего {top:0.0}, в среднем {mean:0.0}, пик {peak:0.00}"); }); double at = 1.5; At(at, () => Shot("start")); void Visit(string kind, string id, int i, string win) { At(at + .2, () => Stand(Place(kind, id, i))); string n = kind + id + (i > 0 ? i + "" : ""); At(at + 1.1, () => Shot(n)); At(at + 1.2, g.Interact); At(at + 1.6, () => { Check($"{n}: окно {g.screens.name}", g.screens.name == win); Shot(n + "-win"); }); At(at + 1.7, g.CloseUi); at += 1.7; }
            Visit("trader", "luba", 0, "trade"); Visit("trader", "raya", 0, "trade"); Visit("trader", "zavhoz", 0, "trade"); Visit("bench", null, 0, "craft"); Visit("stash", null, 0, "inv"); Visit("wardrobe", null, 0, "wardrobe"); Visit("radio", null, 0, "radio"); Visit("exit", null, 0, "exit"); for (int i = 0; i < 3; i++) Visit("patron", null, i, "patron");
            foreach (var n in new[] { "skills", "journal", "pause" }) { var k = n; At(at + .1, () => g.OpenUi(k)); At(at + .5, () => Shot(k)); At(at + .6, g.CloseUi); at += .6; } At(at + .3, End);
        }
        /* ---------- Сделка, верстак, наряд настоящими щелчками ---------- */
        void Click(Vector2 p, EventModifiers m = EventModifiers.None) { Send(EventType.MouseDown, p, 0, 1, m); Send(EventType.MouseUp, p, 0, 1, m); }
        /// <summary>Находит щёлкающий элемент по надписи.</summary>
        Vector2 Row(string s) { var e = Root.Q(className: "menu")?.Query<Label>().ToList().Find(q => q.text.StartsWith(s)); return e != null ? e.worldBound.center : Vector2.zero; }
        Vector2 Text(string s) { var l = Root.Query<Label>().ToList().Find(q => q.text.StartsWith(s)); for (VisualElement e = l; e != null; e = e.parent) if (e.ClassListContains("btn") || e.ClassListContains("tap")) return e.worldBound.center; return Vector2.zero; }
        /* ---------- Обвесы и гардероб настоящими щелчками ---------- */
        Vector2 Btn(string row, string text) { foreach (var e in Root.Query<VisualElement>(className: "tap").ToList().Concat(Root.Query<VisualElement>(className: "fit").ToList())) if (e.Query<Label>().ToList().Any(l => l.text.StartsWith(row))) { var b = e.Query<VisualElement>(className: "btn").ToList().Find(q => q.Q<Label>().text.StartsWith(text)); if (b != null) return b.worldBound.center; } return Vector2.zero; }
        void Kit()
        {
            Profile p = null; double at = .5; void Do(double dt, Action a) { At(at, a); at += dt; } Item W() => p.equip["w1"]; string M(int k) => W()?.mods?[k]; double money = 0; Vector2 q = Vector2.zero; string was = null; int cells = 0;
            Do(.3, () => { p = Me.p; p.money = 90000; var w = p.equip["w1"] = new Item("ak74_3"); w.mag = 30; w.magId = "ammo545_2"; foreach (var id in new[] { "supp_assault_3", "comp_assault_4", "rk_4", "angled_2", "xmag_assault_5", "optic_3", "holo_5", "dot_2", "supp_smg_2", "vityaz_4" }) p.stash.Add(new Item(id)); g.OpenUi("inv"); });
            VisualElement pair = null; Do(.3, () => { pair = new VisualElement(); pair.style.flexDirection = FlexDirection.Row; pair.style.flexWrap = Wrap.Wrap; pair.style.position = Position.Absolute; pair.style.width = 1000; pair.style.backgroundColor = V3.Hex("#33433c"); foreach (var id in new[] { "ak74_2", "m4_3", "mp5_5", "sv98_4", "saiga_2", "vityaz_4" }) foreach (var t in new[] { Ui.Icon(id), GunIcons.Get(Data.items[id], new string[4]) }) { var e = new VisualElement(); e.style.backgroundImage = t; e.style.width = 480; e.style.height = 192; pair.Add(e); } Root.Add(pair); });
            Do(.3, () => Shot("icons")); Do(.1, () => pair.RemoveFromHierarchy()); Do(.4, () => Shot("inv")); Do(.4, () => Click(Text("обвесы"))); Do(.3, () => { Check("щелчок по «обвесы» открывает окно оружия", g.screens.name == "gun"); Shot("gun-empty"); });
            Do(.3, () => Click(Btn("Автоматный глушитель", "Поставить"))); Do(.3, () => { Check("глушитель стоит: " + M(0), M(0) == "supp_assault_3"); Click(Text("Рукоятка")); }); Do(.3, () => Click(Btn("Рукоятка РК", "Поставить"))); Do(.3, () => { Check("рукоятка стоит: " + M(1), M(1) == "rk_4"); Click(Text("Магазин")); });
            Do(.3, () => Click(Btn("Увеличенный", "Поставить"))); Do(.3, () => { Check($"магазин стоит: {M(2)}, вмещает {W().gun.mag}", M(2) == "xmag_assault_5" && W().gun.mag == 60); Click(Text("Прицел")); }); Do(.4, () => { q = Btn("Оптический", "Поставить"); Click(q); }); Do(.4, () => { Check("прицел стоит: " + M(3), M(3) == "optic_3"); Send(EventType.MouseMove, q + new Vector2(-260, 0)); }); Do(.3, () => Shot("gun-full"));
            Do(.3, () => Click(Btn("Дуло", "Снять"))); Do(.3, () => { Check("глушитель снят и лежит в сумке или схроне", M(0) == null && p.Bags().Append(p.stash).Any(b => b.items.Any(o => o.id == "supp_assault_3"))); Click(Text("К вещам")); });
            // Перетаскивание обвеса на оружие в слоте и на оружие в схроне
            Do(.4, () => { q = Of("comp_assault_4"); Send(EventType.MouseDown, q); }); Do(.1, () => Send(EventType.MouseMove, q + new Vector2(12, 5))); Do(.2, () => Send(EventType.MouseMove, Of("ak74_3"))); Do(.1, () => Shot("drag")); Do(.3, () => { Send(EventType.MouseUp, Of("ak74_3")); Check("компенсатор перетащили на автомат: " + M(0), M(0) == "comp_assault_4"); });
            Do(.2, () => { q = Of("supp_assault_3"); Send(EventType.MouseDown, q); }); Do(.1, () => Send(EventType.MouseMove, q + new Vector2(12, 5))); Do(.2, () => Send(EventType.MouseMove, Of("vityaz_4"))); Do(.3, () => { Send(EventType.MouseUp, Of("vityaz_4")); Check("автоматный глушитель на «Витязь» не встаёт", p.stash.items.Find(o => o.id == "vityaz_4").mods == null); }); Do(.4, () => { q = Of("ak74_3"); Send(EventType.MouseMove, q); }); Do(.2, () => Shot("card")); Do(.3, g.CloseUi); Do(.2, () => Shot("hands"));
            // Витрина, верстак, доска ремесла
            Do(.3, () => g.OpenUi("trade", "raya")); Do(.3, () => Click(Text("Обвесы"))); Do(.3, () => Send(EventType.MouseMove, Of("rk_2"))); Do(.3, () => Shot("shop")); Do(.2, g.CloseUi); Do(.3, () => g.OpenUi("craft")); Do(.3, () => Click(Text("Надульники"))); Do(.3, () => Shot("bench-muzzle")); Do(.3, () => Click(Text("Прицелы"))); Do(.3, () => Shot("bench-sight")); Do(.3, () => Click(Text("Рюкзаки"))); Do(.3, () => Shot("bench-pack")); Do(.2, () => g.OpenUi("skills")); Do(.3, () => Shot("skills")); Do(.3, g.CloseUi);
            // Гардероб: сохранить, раздеться, надеть
            Do(.8, () => { var a = Place("wardrobe"); Stand(a); int c = g.Room.space.NearestFree(a.x + 2.6, a.y + .4, 6); Put(g.Room.space.CellPt(c)); Look(a.look.x, a.look.y, 1.1); }); Do(.3, () => Shot("far")); Do(.5, () => Stand(Place("wardrobe"))); Do(.1, () => Shot("place")); Do(.4, g.Interact); Do(.3, () => { Check("у гардероба открылось его окно", g.screens.name == "wardrobe"); Shot("wardrobe-empty"); }); Do(.3, () => Click(Text("Сохранить то"))); Do(.3, () => { Check("комплект сохранён: " + p.sets.FirstOrDefault()?.name, p.sets.Count == 1); was = string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(p.equip[s]))); cells = p.pockets.items.Sum(o => o.n); Shot("wardrobe-saved"); });
            Do(.3, () => { var w = p.equip["w1"]; foreach (var id in w.mods) if (id != null) p.stash.Add(new Item(id)); foreach (var s in new[] { "w1", "armor", "knife" }) p.equip[s] = null; p.pockets.items.Clear(); p.equip["w2"] = new Item("glock_4"); var a = p.stash; a.items.RemoveAll(o => o.id == "ak74_3"); a.Add(new Item("ak74_3")); money = p.money; g.screens.Draw(); }); Do(.3, () => Shot("wardrobe-plan")); Do(.4, () => Click(Text("Надеть")));
            Do(.4, () => { string now = string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(p.equip[s]))); Check($"комплект надет, потрачено {money - p.money:0}: {now}", now == was && p.pockets.items.Sum(o => o.n) == cells && p.stash.items.Any(o => o.id == "glock_4")); Shot("wardrobe-worn"); });
            // Полный схрон: не надевается, на игроке всё остаётся
            Do(.3, () => { was = string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(p.equip[s]))); for (int i = 0; i < 900 && p.stash.Add(new Item("dot_2")); i++) { } p.equip["w2"] = new Item("sv98_2"); was = string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(p.equip[s]))); g.screens.Draw(); }); Do(.3, () => { Click(Text("Надеть")); Shot("wardrobe-full"); }); Do(.3, () => Check("схрон полон: комплект не надет, вещи на месте", string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(p.equip[s]))) == was));
            Do(.3, () => Click(Text("Удалить"))); Do(.3, () => Click(Text("Да"))); Do(.3, () => Check("комплект удалён", p.sets.Count == 0)); Do(.1, End);
        }
        void Deal()
        {
            Profile p = null; double m0 = 0; int n0 = 0; int Has(string id) => Inv.Count(p.Bags().Append(p.stash).ToList(), o => o.id == id);
            At(.5, () => { p = Me.p; g.OpenUi("trade", "luba"); }); At(.9, () => { m0 = p.money; n0 = Has("med_1"); Click(Of("med_1")); }); At(1.1, () => Click(Of("med_1"), EventModifiers.Shift)); At(1.3, () => { Shot("buy"); var own = Root.Query<VisualElement>(className: "it").ToList().Find(e => e.userData is Grids.Ref r && r.from.c == "pockets" && r.it.id == "bread"); Click(own.worldBound.center); }); At(1.6, () => Shot("sell"));
            At(1.8, () => Click(Text("Оформить"))); At(2.1, () => { Check($"сделка: аптечек стало на {Has("med_1") - n0} больше, денег {m0} и {p.money}", Has("med_1") == n0 + 6 && p.money < m0 && Has("bread") == 0); Shot("done"); });
            // Перетаскивание товара в середину
            Vector2 q = Vector2.zero; At(2.3, () => { n0 = Has("tea"); q = Of("tea"); Log($"чай на витрине: {q}"); Send(EventType.MouseDown, q); }); At(2.4, () => Send(EventType.MouseMove, q + new Vector2(15, 9))); At(2.5, () => Send(EventType.MouseMove, El("deal"))); At(2.7, () => Shot("drag")); At(2.8, () => Send(EventType.MouseUp, El("deal"))); At(3, () => Click(Text("Оформить"))); At(3.3, () => { Check("чай куплен и лежит в карманах", Has("tea") == n0 + 1 && p.pockets.items.Any(o => o.id == "tea")); g.CloseUi(); g.OpenUi("trade", "raya"); }); At(3.7, () => Click(Text("Схрон"))); At(3.9, () => Click(Of("aks74u_1") is var v && v != Vector2.zero ? v : El("it"))); At(4.2, () => Shot("raya-stash")); At(4.4, g.CloseUi);
            // В баре земли нет: вещь, вынесенная за край окна, остаётся на месте
            At(4.5, () => g.OpenUi("inv")); At(4.8, () => { q = Of("tea"); Send(EventType.MouseDown, q); }); At(4.9, () => Send(EventType.MouseMove, q + new Vector2(15, 5))); At(5, () => { var w = Root.Q(className: "win").worldBound; q = new Vector2(w.xMin > 60 ? w.xMin / 2 : w.center.x, w.xMin > 60 ? w.center.y : w.yMin / 2); Send(EventType.MouseMove, q); }); At(5.2, () => { Send(EventType.MouseUp, q); Check("в баре за край окна ничего не выбросить", p.pockets.items.Any(o => o.id == "tea")); }); At(5.6, () => { int n = p.stash.items.Count; Click(Text("Разложить")); Check("схрон разложен, вещи целы", p.stash.items.Count <= n && p.stash.items.Count > 0); }); At(5.9, () => Shot("sorted"));
            // Верстак
            At(6, () => { g.CloseUi(); g.OpenUi("craft"); }); At(6.3, () => { n0 = Has("combat_1"); m0 = p.EnergyNow(U.Now()); Click(Text("Собрать") is var c && c != Vector2.zero ? c : Text("Докупить")); }); At(6.6, () => { if (Has("combat_1") == n0) Click(Text("Собрать")); }); At(6.9, () => { Check($"верстак: куртка собрана, энергии {m0:0} и {p.EnergyNow(U.Now()):0}", Has("combat_1") == n0 + 1 && p.EnergyNow(U.Now()) < m0); Shot("crafted"); });
            At(7, () => { p.money += 1e6; foreach (var (id, n) in Data.bench[2].items) Inv.Give(p.stash, id, n); g.screens.Draw(); }); At(7.3, () => Click(Text("Улучшить верстак"))); At(7.6, () => { Check("верстак улучшен до второго уровня", p.bench == 2); }); At(7.7, () => Click(Text("Опытный"))); At(8, () => Shot("tier2"));
            // Наряд
            At(8.1, () => { g.CloseUi(); g.OpenUi("radio"); }); At(8.4, () => { n0 = p.active.Count; Click(Text("Взять наряд")); }); At(8.7, () => { Check("наряд взят", p.active.Count == n0 + 1); Shot("taken"); foreach (var a in p.active) { var w = Data.quests[a.id]; a.prog = w.n; if (w.item != null) Inv.Give(p.stash, w.item, w.n); } m0 = p.money; g.screens.Draw(); }); At(9, () => Click(Text("Сдать"))); At(9.3, () => { Check($"наряд сдан, выплачено {p.money - m0}", p.active.Count == 0 && p.money > m0); Shot("paid"); }); At(9.5, () => { g.CloseUi(); g.OpenUi("journal"); }); At(9.7, () => Click(Text("Архив"))); At(10, () => Shot("notes")); At(10.1, () => Click(Text("Ремесло"))); At(10.4, () => { Check("переход по вкладке в ремесло", g.screens.name == "skills"); p.craft["combat:1"] = 120 + 48 * 3; p.craft["smg:1"] = 90; p.craft["combat:2"] = 200; g.screens.Draw(); }); At(10.7, () => Shot("skills")); At(11.2, End);
        }
        /* ---------- Настройки и переназначение клавиш ---------- */
        void Options()
        {
            var K = In.fake = new HashSet<KeyCode>(); void Tap(double at, KeyCode k) { At(at, () => K.Add(k)); At(at + .1, () => K.Remove(k)); } Vector2 Cell(Bind b, int i) { var l = Root.Query<Label>(className: "nm").ToList().Find(q => q.text == Settings.NameOf(b)); return l.parent.Query<VisualElement>(className: "kb").ToList()[i].worldBound.center; }
            At(1.2, () => Click(Text("Настройки"))); At(1.6, () => { Check("настройки открылись из меню", g.screens.name == "settings"); Shot("game"); }); At(1.7, () => Click(Text("Видео"))); At(2.1, () => Shot("video")); At(2.2, () => Click(Text("Звук"))); At(2.6, () => Shot("sound")); At(2.7, () => { var s = Root.Q(className: "sl").worldBound; Send(EventType.MouseDown, new Vector2(s.x + s.width * .25f, s.center.y)); Send(EventType.MouseUp, new Vector2(s.x + s.width * .25f, s.center.y)); Check($"ползунок громкости: {g.set.vol:0.00}", Math.Abs(g.set.vol - .25f) < .03f); });
            At(2.9, () => Click(Text("Управление"))); At(3.3, () => Shot("keys")); At(3.5, () => Click(Cell(Bind.Look, 0))); At(3.7, () => Shot("wait")); Tap(3.9, KeyCode.G); At(4.2, () => Check($"осмотр теперь на {In.Name(Bind.Look)}", g.set.keys[Bind.Look][0] == KeyCode.G));
            At(4.4, () => Click(Cell(Bind.Reload, 0))); Tap(4.6, KeyCode.T); At(4.9, () => { Check($"занятая клавиша: перезарядка {In.Name(Bind.Reload)}, фонарь {In.Name(Bind.Torch)}", g.set.keys[Bind.Reload][0] == KeyCode.T && g.set.keys[Bind.Torch][0] == KeyCode.R); Shot("swapped"); }); At(5.1, () => Click(Cell(Bind.Aim, 1))); At(5.4, () => K.Add(KeyCode.Mouse3)); At(5.5, () => K.Remove(KeyCode.Mouse3)); At(5.8, () => Check($"боковая кнопка мыши: {In.Name(g.set.keys[Bind.Aim][1])}", g.set.keys[Bind.Aim][1] == KeyCode.Mouse3));
            At(5.9, () => Click(Cell(Bind.Knife, 0))); Tap(6.1, KeyCode.Escape); At(6.4, () => Check("Esc отменяет назначение", g.screens.name == "settings" && g.set.keys[Bind.Knife][0] == KeyCode.Alpha3)); At(6.5, () => { var s = new Settings("test."); Check("раскладка и громкость пережили перезапуск", s.keys[Bind.Look][0] == KeyCode.G && s.keys[Bind.Reload][0] == KeyCode.T && Math.Abs(s.vol - g.set.vol) < .001f); });
            Tap(6.6, KeyCode.Escape); At(6.9, () => Check("Esc возвращает в меню", g.screens.name == "menu")); At(6.95, () => Click(Text("Одиночная игра"))); Tap(7.1, KeyCode.Return); At(10, () => { Check("Enter в меню открывает бар", g.InBar && !g.inMenu && !g.busy); K.Add(KeyCode.W); }); At(10.15, () => K.Add(KeyCode.G)); At(10.2, () => In.fakeTurn = 40); At(10.4, () => { Check("осмотр по новой клавише", g.view.head.x > .3); K.Remove(KeyCode.G); K.Remove(KeyCode.W); }); At(11, () => K.Add(KeyCode.LeftAlt)); At(11.1, () => In.fakeTurn = 40); At(11.3, () => { Check("старая клавиша больше не работает", g.view.head.x == 0); K.Remove(KeyCode.LeftAlt); });
            At(11.5, () => Stand(Place("trader", "luba"))); At(12, () => Shot("prompt")); Tap(12.1, KeyCode.F); At(12.5, () => Check("разговор на F", g.screens.name == "trade")); Tap(12.7, KeyCode.Escape); At(13, () => { Check("Esc закрывает торговлю", g.screens.name == null); g.screens.Open("settings"); }); At(13.4, () => Click(Text("Вернуть клавиши"))); At(13.6, () => Click(Text("Да"))); At(13.9, () => { Check("сброс вернул клавиши", g.set.keys[Bind.Look][0] == KeyCode.LeftAlt && g.set.keys[Bind.Reload][0] == KeyCode.R); Shot("reset"); g.CloseUi(); g.set.ui = 1.2f; g.Apply(); }); foreach (var (t, n, a) in new[] { (14.2, "skills", (string)null), (14.8, "trade", "raya"), (15.4, "inv", null), (16, "craft", null) }) { At(t, () => g.OpenUi(n, a)); At(t + .4, () => { var w = Root.Q(className: "win").worldBound; var r = Root.panel.visualTree.worldBound; Check($"крупный интерфейс, окно {n}: {w.width:0}×{w.height:0} на экране {r.width:0}×{r.height:0}", w.xMin >= -1 && w.yMin >= -1 && w.xMax <= r.width + 1 && w.yMax <= r.height + 1); }); At(t + .5, g.CloseUi); } At(16.8, () => Shot("big-hud")); At(17, () => { g.set.ui = 1; g.Apply(); g.screens.Open("settings"); }); At(17.4, () => Click(Text("Мышь"))); At(17.8, () => { Shot("mouse"); Click(Text("Видео")); }); At(18.2, () => { Shot("video2"); Click(Text("Перекрестие")); }); At(18.6, () => { Shot("cross"); Click(El("cr-c1", 1)); }); At(18.8, () => { Check($"цвет перекрестия {g.set.crossColor:X6}", g.set.crossColor == Crosshair.COLORS[1]); var s = Root.Query<VisualElement>(className: "sl").ToList()[4].worldBound; var q = new Vector2(s.x + s.width * .8f, s.center.y); Send(EventType.MouseDown, q); Send(EventType.MouseUp, q); }); At(19.1, () => { Check($"длина линий {g.set.crossLen:0}", g.set.crossLen > 20); Shot("cross2"); Click(Text("Вернуть исходное")); }); At(19.4, () => { Check("исходное перекрестие вернулось", g.set.crossLen < 12 && g.set.crossColor == Crosshair.COLORS[0]); }); At(19.6, End);
        }
        /* ---------- Сохранение на диск ---------- */
        void Save()
        {
            string dir = Path.Combine(outDir, "save"); double money = 0; At(.5, () => { Check("нового файла ещё нет", !g.HasSave); g.Do(new Cmd { t = "trade", trader = "luba", buy = new List<(string, int)> { ("med_1", 2), ("tarhun", 1) }, dest = "stash" }); money = Me.p.money; Check("после покупки файл записан", g.HasSave); });
            At(1, () => { var s = new GameServer(new FileStore(dir)).Join(Game.ME); Check($"новый запуск: денег {s.profile.money}, тархун в схроне", s.profile.money == money && s.profile.stash.items.Any(o => o.id == "tarhun")); }); At(1.2, g.ToRaid);
            At(9, () => { Check("начался рейд", Room != null); Room.npcs.Clear(); god = true; var e = Room.exits.Find(x => x.rule == "nopack"); g.Do(new Cmd { t = "drop", from = new Loc { c = "equip", slot = "pack" } }); Put(e); }); At(9.6, () => { I.pitch = tilt = .5; }); At(10, () => { Check("узкое Окно открыто сразу и пускает без рюкзака", Me.exit != null && Me.exit.block == null && !Me.exit.on && Room.t < 60); Shot("exit"); g.Interact(); Check("отсчёт пошёл по кнопке", Me.exit.on); });
            At(17.5, () => { Check("вышли на первой минуте", Me.summary?.result == "out"); var s = new GameServer(new FileStore(dir)).Join(Game.ME); Check($"итог рейда записан: выходов {s.profile.outs}, рюкзака нет", s.profile.outs == 1 && s.profile.equip["pack"] == null && s.profile.equip["w1"] != null); Shot("summary"); }); At(18, g.ToBar); At(21, () => { Check("снова в баре с вынесенным", g.InBar && Me.p.equip["w1"] != null); End(); });
        }

        /* ---------- Прерванный рейд: три запуска подряд ---------- */
        string StateFile => Path.Combine(CutDir, "state.txt"); int Items() => Me.p.Bags().Sum(q => q.items.Sum(o => o.n));
        void Note() => File.WriteAllText(StateFile, string.Join("|", new[] { Room.t, Me.x, Me.y, Me.hp, Room.npcs.Count(n => n.dead), Room.npcs.Count, Items(), Me.p.stash.items.Count, Me.p.money }.Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
        double[] Noted() => File.ReadAllText(StateFile).Split('|').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        string Hud() => g.hud.root.Q(className: "bl").Query<Label>().First()?.text;
        void Same(double late) { var s = Noted(); Check($"время {Room.t:0.0} из {s[0]:0.0} с", Room.t <= s[0] + .1 && Room.t >= s[0] - late); Check($"место: сдвиг {U.Dist(Me.x, Me.y, s[1], s[2]):0.00} м", U.Dist(Me.x, Me.y, s[1], s[2]) < .1); Check($"здоровье {Me.hp:0} и {s[3]:0}", Math.Abs(Me.hp - s[3]) < 1); Check($"тел {Room.npcs.Count(n => n.dead)}, врагов {Room.npcs.Count}", Room.npcs.Count(n => n.dead) == s[4] && Room.npcs.Count == s[5]); Check($"предметов при себе {Items()}", Items() == s[6]); }
        void Cut()
        {
            Npc V = null; At(.5, () => { var a = Room.map.areas.Find(q => !q.infected); V = Room.npcs.First(n => n.area == a.key && n.gun != null); foreach (var n in Room.npcs.ToList()) if (U.Dist(n, V) < 70) Room.Damage(n, 9999, new Hurt { kind = "bullet", src = Me, dx = 1 }); Teleport(V.x + 1.6, V.y, Math.PI); Look(V.x, V.y, .2); Me.hp = 63; });
            At(2, g.Interact); At(8, () => { Check("тело обыскано", Me.open != null && Me.open.searched); Shot("loot"); g.screens.TakeAll(); g.CloseUi(); }); At(9, () => { var w = System.Diagnostics.Stopwatch.StartNew(); var text = Room.Snapshot(Me); Log($"запись рейда: {text.Length / 1024} КБ, {w.Elapsed.TotalMilliseconds:0.0} мс"); Shot("before"); }); At(10, () => worst = 0);
            At(19, () => { Log($"самый долгий кадр за 9 секунд с двумя записями рейда {worst * 1000:0.0} мс"); Note(); g.set.Forget(); System.Diagnostics.Process.GetCurrentProcess().Kill(); });
        }
        void Return()
        {
            At(1.5, () => { Check("меню предлагает вернуться", g.inMenu && g.Broken != null); Shot("menu"); }); At(1.7, () => Click(Text("Одиночная игра"))); At(1.9, () => Shot("solo")); At(2, () => Click(Text("Вернуться в рейд"))); At(9, () => { Check("рейд на паузе", Room != null && !g.busy && g.screens.name == "pause"); Same(5.2); double v = 0; Check($"на экране здоровье {Hud()}", double.TryParse(Hud(), out v) && Math.Abs(v - Me.hp) < 1); Shot("paused"); }); At(9.4, () => Click(Text("Продолжить")));
            At(9.9, () => { Check("пауза снята", g.screens.name == null); Shot("resumed"); I.my = 1; }); At(11.5, () => { Stop(); var s = Noted(); Check($"игрок идёт дальше, прошёл {U.Dist(Me.x, Me.y, s[1], s[2]):0.0} м", U.Dist(Me.x, Me.y, s[1], s[2]) > 1); }); At(12.3, () => { Shot("moved"); }); At(12.8, () => { Note(); End(); });
        }
        void Refuse()
        {
            At(1.5, () => { Check("меню снова предлагает вернуться", g.Broken != null); g.screens.Open("menu", "solo"); g.screens.Enter(); }); At(8, () => { Check("Enter возвращает в рейд", Room != null); Same(.2); Click(Text("В главное меню")); }); At(9.5, () => { Check("выход в меню сохраняет рейд", g.inMenu && g.Broken != null && Math.Abs(g.Broken.t - Noted()[0]) < .2); Click(Text("Отказаться и умереть")); }); At(10, () => Shot("confirm")); At(10.4, () => Click(Text("Назад"))); At(10.8, () => { Check("можно передумать", g.Broken != null && g.screens.name == "menu"); Click(Text("Отказаться и умереть")); }); At(11.2, () => Click(Text("Отказаться и умереть")));
            At(15, () => { var s = Noted(); Check("игрок в баре без вещей", g.InBar && !g.inMenu && Profile.SLOTS.All(k => Me.p.equip[k] == null) && Me.p.pockets.items.Count == 0); Check($"схрон {Me.p.stash.items.Count}, деньги {Me.p.money}", Me.p.stash.items.Count == s[7] && Me.p.money == s[8]); Check($"смертей {Me.p.deaths}", Me.p.deaths == 1); Shot("bar"); }); At(15.5, () => g.OpenUi("inv")); At(16, () => Shot("inv"));
            At(16.3, () => { g.CloseUi(); g.ToMenu(); }); At(17, () => { Check("меню больше не предлагает рейд", g.Broken == null && !File.Exists(Path.Combine(CutDir, Game.ME + ".raid.json"))); Shot("menu"); }); At(17.5, End);
        }

        /* ---------- Общий сервер ---------- */
        static string Arg(string k, string no) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : no; }
        bool playing;
        System.Collections.IEnumerator Net()
        {
            bool ok = false; System.Collections.IEnumerator Until(Func<bool> f, float sec) { float a = Time.realtimeSinceStartup; while (!(ok = f()) && Time.realtimeSinceStartup - a < sec) yield return null; } var S = new Func<float, WaitForSecondsRealtime>(q => new WaitForSecondsRealtime(q));
            string nick = Arg("-nick", "Проверка"), host = Arg("-connect", "127.0.0.1"); int squad = int.Parse(Arg("-squad", "1")); float play = float.Parse(Arg("-play", "25"), System.Globalization.CultureInfo.InvariantCulture);
            Shot("menu"); yield return S(.3f); Check("главное меню с полями", g.inMenu && Root.Query<TextField>().ToList().Count == 2);
            if (seed == 6) { var tf = Root.Query<TextField>().First(); tf.value = ""; tf.Focus(); string was = null; float a = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - a < 9 && !g.busy) { if (g.set.nick != was) Log($"ник «{was = g.set.nick}»"); yield return null; } Check("с клавиатуры набран ник, Enter начал подключение", g.busy && g.net.nick == "Тест_1"); Shot("typed"); yield return Until(() => !g.busy, 8); Check("причина в меню: " + g.netWhy, ok && g.inMenu && g.netWhy != null); End(); yield break; }
            if (seed == 1) { g.Connect(nick, "127.0.0.1:1"); Check("идёт подключение", g.busy && g.Online); yield return S(.2f); Shot("connecting"); yield return Until(() => !g.busy, 8); Check("нет сервера: снова меню с причиной «" + g.netWhy + "»", ok && g.inMenu && g.netWhy != null); yield return S(.3f); Shot("refused"); g.Connect("!", host); Check("негодный ник: " + g.netWhy, !g.busy && !g.Online); g.Connect(nick, "где-то там"); Check("негодный адрес: " + g.netWhy, !g.busy && !g.Online); }
            var f = Root.Query<TextField>().ToList(); f[0].value = nick; f[1].value = host; yield return S(.2f); Check("поля запомнили набранное", g.set.nick == nick && g.set.host == host); Shot("filled"); yield return S(.2f); Click(Text("Подключиться")); yield return Until(() => g.Online && !g.busy, 25); Check($"в общем баре под ником {g.net?.nick}", ok && g.InBar && !g.inMenu); if (!ok) { Log("причина: " + g.netWhy); End(); yield break; }
            yield return S(1); Shot("bar"); if (seed == 10) { yield return Kits(); g.ToMenu(); yield return S(.6f); End(); yield break; } yield return Shop();
            I.my = 1; yield return S(1.2f); Stop(); { var q = g.Room.players.Values.FirstOrDefault(o => o != Me && !o.gone); if (q != null) { g.yaw = Math.Atan2(q.y - Me.y, q.x - Me.x); g.pitch = -.1; } else g.yaw += 2.4; } yield return S(.6f); Shot("bar2"); Log($"в баре {string.Join(", ", g.Room.players.Values.Select(p => p.nick))}"); yield return S(.5f);
            { // Меню разработчика работает, только если сервер запущен с ключом
                double m = Me.p.money; Res r = null; g.OpenUi("dev"); yield return S(.4f); Shot("dev"); yield return S(.1f); g.Ask(new Cmd { t = "dev", a = "money", i = 1000 }, q => r = q, true); yield return Until(() => r != null, 3); yield return S(.3f); Check($"меню разработчика {(g.net.dev ? "разрешено" : "выключено: " + r?.msg)}, денег {m} и {Me.p.money}", ok && r.ok == g.net.dev && Me.p.money == m + (g.net.dev ? 1000 : 0)); g.CloseUi(); yield return S(.2f);
            }
            g.OpenUi("exit"); yield return S(.5f); Click(Text("Отряд " + squad)); yield return S(.5f); Check($"отряд {g.net.queue.squad}", g.net.queue.squad == squad); yield return Until(() => Text("Записаться в рейд").x > 1, 2); Click(Text("Записаться в рейд")); yield return S(.6f); Check("записан в очередь", g.net.queue.me || g.busy || g.Raid != null); Shot("queue"); yield return S(.1f); if (!g.busy && g.screens.IsOpen) g.CloseUi(); yield return S(.6f); if (!g.busy) Shot("wait");
            yield return Until(() => g.Raid != null && !g.busy, 90); Check($"рейд начался, карта {g.Raid?.map.seed}, людей {g.Room.players.Count}", ok); if (!ok) { End(); yield break; } yield return S(.3f); Shot("raid"); yield return Until(() => g.net.world.run, 50); { var q = g.Room.players.Values.FirstOrDefault(o => o != Me && !o.gone); if (q != null) { turn = g.yaw = Math.Atan2(q.y - Me.y, q.x - Me.x); g.pitch = -.1; } } yield return S(1.5f); Shot("raid2"); g.OpenUi("map"); yield return S(.5f); Shot("map"); yield return S(.1f); g.CloseUi();
            if (seed == 7 && g.net.dev)
            {
                System.Collections.IEnumerator Go(string c, int i = 0, string id = null) { Res r = null; g.Ask(new Cmd { t = "dev", a = c, i = i, id = id }, q => r = q); yield return Until(() => r != null, 3); ok &= r != null && r.ok; yield return S(.35f); }
                yield return Go("cheat", 15); Check("послабления включены", ok && (int)Me.cheat == 15); yield return Go("calm", 1); int n0 = Room.Living; yield return Go("spawn", 5, "scrapper"); Check($"врагов {n0} и {Room.Living}", ok && Room.Living == n0 + 5 && Room.calm); int fix = g.net.world.fixes; double m0 = Me.p.equip["w1"]?.mag ?? 0; g.set.devLine = true; g.Apply(); for (float a = Time.realtimeSinceStartup; Time.realtimeSinceStartup - a < 2.5f;) { I.fire = true; yield return null; } Stop(); yield return S(.5f); Check($"стрельба без расхода: в магазине {m0} и {Me.p.equip["w1"]?.mag}, поправок {g.net.world.fixes - fix}", Me.p.equip["w1"]?.mag == m0 && g.net.world.fixes - fix < 4); Shot("dev-foes");
                foreach (var k in new[] { "fog", "night", "sunset" }) { yield return Go("weather", 0, k); Check("погода " + k, ok && Room.map.weather == k); yield return S(.6f); Shot("dev-" + k); } yield return Go("skip", 300); Check($"время {Room.t:0} с, Окна открыты: {Room.exitsOpen}", ok && Room.exitsOpen); yield return Go("goto", 1, "exit"); Check($"до Окна {U.Dist(Me, Room.exits[1]):0.0} м, сдвиг картинки {U.Hypot(Me.ox, Me.oy):0.00}", ok && U.Dist(Me, Room.exits[1]) < 6); Shot("dev-exit"); yield return Go("calm"); yield return Go("cheat", 0);
            }
            if (seed == 5) { yield return Watch(play); yield break; } if (seed is 8 or 9) { yield return Last(seed == 8); yield break; }
            float from = Time.realtimeSinceStartup; playing = true; god = false; bool cut = false, back = false; double x = 0, y = 0;
            while (Time.realtimeSinceStartup - from < play && !Me.dead && g.Raid != null && Me.summary == null)
            {
                float a = Time.realtimeSinceStartup - from; if (seed == 3 && !cut && a > play * .4f) { cut = true; Log("обрываю соединение"); x = Me.x; y = Me.y; g.line.Close(); yield return S(.25f); Check("связь потеряна, мир стоит", g.Frozen); Shot("lost"); yield return Until(() => !g.Frozen && !g.busy && g.Online, 30); Check($"вернулся сам, сдвиг {U.Dist(x, y, Me.x, Me.y):0.0} м", ok && g.Raid != null && U.Dist(x, y, Me.x, Me.y) < 4); Shot("again"); }
                if (seed == 2 && !back && a > play * .4f)
                {
                    back = true; playing = false; Stop(); yield return S(.5f); x = Me.x; y = Me.y; double hp = Me.hp; int things = Me.p.Bags().Sum(b => b.items.Count); g.screens.Open("pause"); yield return S(.4f); Shot("pause"); yield return S(.1f); Click(Text("Отключиться")); yield return S(1.5f); Check("отключился в меню", g.inMenu && !g.Online); Shot("menu2"); Click(Text("Подключиться")); yield return Until(() => g.Online && !g.busy, 25); yield return S(.3f);
                    Check($"вернулся в тот же рейд, сдвиг {U.Dist(x, y, Me.x, Me.y):0.0} м, здоровье {hp:0} и {Me.hp:0}, вещей {things} и {Me.p.Bags().Sum(b => b.items.Count)}", ok && g.Raid != null && (Me.dead || U.Dist(x, y, Me.x, Me.y) < 4 && things == Me.p.Bags().Sum(b => b.items.Count))); Shot("back"); playing = true;
                }
                yield return null;
            }
            playing = false; Stop(); var w = g.net?.world; Log($"в рейде {Time.realtimeSinceStartup - from:0} с, обыскано {looted}, убито рядом {kills}, ответ {g.net?.Ping * 1000:0} мс, поправок {w?.fixes}, наибольшая {w?.drift:0.00} м, последняя {w?.lastFix}"); Shot("play");
            if (seed == 4 && !Me.dead) { yield return Until(() => Me.dead, 60); }
            if (!Me.dead) { g.screens.Open("pause", "leave"); yield return S(.4f); Click(Text("Да, остаться")); } else { yield return Until(() => g.screens.name == "summary", 6); Check("итог рейда показан", ok); Shot("summary"); yield return S(.5f); g.ToBar(); }
            yield return Until(() => g.InBar && !g.busy, 20); yield return S(.6f); Check($"снова в баре, без снаряжения, схрон {Me.p.stash.items.Count}", ok && Profile.SLOTS.All(k => Me.p.equip[k] == null)); Shot("bar3"); g.ToMenu(); yield return S(1); Check("меню после выхода", g.inMenu && !g.Online); End();
        }
        /// <summary>Конец рейда по-настоящему: бот сам добегает до открытого Окна или идёт к врагам и не стреляет.</summary>
        System.Collections.IEnumerator Last(bool leave)
        {
            float a = Time.realtimeSinceStartup; float T() => Time.realtimeSinceStartup - a; double worth = 0; Exit x = null; int bag = 0; if (leave && g.net.dev) g.Ask(new Cmd { t = "dev", a = "cheat", i = (int)(Cheat.God | Cheat.Stamina) }, q => Check("бот неуязвим, проверяется сам выход", q.ok));
            if (leave)
            {
                x = g.Raid.exits.Where(e => e.rule == "nopack" && !e.infected).FirstOrDefault(); if (x == null) { Log("НЕВЕРНО нет чистого Окна без рюкзака, нужен другой рейд"); g.ToMenu(); yield return new WaitForSecondsRealtime(1); End(); yield break; }
                g.OpenUi("inv"); yield return new WaitForSecondsRealtime(.4f); Click(Text("Сбросить рюкзак")); yield return new WaitForSecondsRealtime(.6f); g.CloseUi(); Check("рюкзак сброшен", Me.p.equip["pack"] == null); Log($"до Окна {U.Dist(x.x, x.y, Me.x, Me.y):0} м");
            }
            Area area = Room.map.areas.OrderBy(q => U.Dist(q.x, q.y, Me.x, Me.y)).First(); float asked = -9; bool shown = false;
            while (T() < 130 && !Me.dead && Me.summary == null && g.Raid != null)
            {
                double tx, ty; if (leave) { tx = x.x; ty = x.y; } else { var n = Room.npcs.Where(q => !q.dead).OrderBy(q => U.Dist(q.x, q.y, Me.x, Me.y)).FirstOrDefault(); tx = n?.x ?? area.x; ty = n?.y ?? area.y; }
                double D = U.Dist(tx, ty, Me.x, Me.y); if (D > (leave ? 1.2 : 2)) { Go(tx, ty, Me.stam > 12); g.yaw = U.TurnTo(g.yaw, Math.Atan2(I.my != 0 || I.mx != 0 ? Me.vy : ty - Me.y, I.my != 0 || I.mx != 0 ? Me.vx : tx - Me.x), 5 * Time.deltaTime); }
                else { Stop(); if (leave && T() - asked > 8) { asked = T(); yield return new WaitForSecondsRealtime(.3f); bag = Me.p.Bags().Sum(b => b.items.Count); g.Interact(); Log("прошу Окно открыть проход"); } if (leave && !shown && T() - asked > 3) { shown = true; Shot("leaving"); } }
                yield return null;
            }
            Stop(); Log($"прошло {T():0} с, здоровье {Me.hp:0}, поправок {g.net.world.fixes}, наибольшая {g.net.world.drift:0.00} м"); Check(leave ? "вышел через Окно" : "погиб от врага", leave ? Me.summary?.result == "out" : Me.dead); for (float q = T(); g.screens.name != "summary" && T() - q < 6;) yield return null;
            Check("итог рейда показан: " + Me.summary?.result + ", " + (Me.summary?.by ?? Me.summary?.exit), g.screens.name == "summary"); yield return new WaitForSecondsRealtime(.4f); Shot("summary"); yield return new WaitForSecondsRealtime(.2f); Click(Text("В бар")); for (float q = T(); !(g.InBar && !g.busy) && T() - q < 20;) yield return null; yield return new WaitForSecondsRealtime(.6f);
            worth = Me.p.Bags().Sum(b => b.items.Count); Check($"в баре, оружие {Me.p.equip["w1"]?.id}, вещей {worth}, перед Окном было {bag}, рейдов {Me.p.raids}, выходов {Me.p.outs}", g.InBar && (leave ? Me.p.equip["w1"] != null && worth == bag : Me.p.equip["w1"] == null)); Shot("bar3"); yield return new WaitForSecondsRealtime(.2f); g.ToMenu(); yield return new WaitForSecondsRealtime(1); End();
        }
        System.Collections.IEnumerator Watch(float play)
        {
            Player q = null; float a = Time.realtimeSinceStartup, next = 0; bool seen = false; double deadAt = 0;
            while ((q = g.Room.players.Values.FirstOrDefault(o => o != Me && !o.gone)) == null && Time.realtimeSinceStartup - a < 5) yield return null; if (q == null) { Log("НЕВЕРНО товарища не видно"); End(); yield break; }
            while (Time.realtimeSinceStartup - a < play + 14 && !Me.dead)
            {
                float t0 = Time.realtimeSinceStartup - a; double D = U.Dist(q.x, q.y, Me.x, Me.y), dx = q.x - Me.x, dy = q.y - Me.y; turn = Math.Atan2(dy, dx); if (D > (q.dead ? 1.4 : 3.6)) Go(q.x, q.y, D > 9); else Stop(); g.yaw = U.TurnTo(g.yaw, Math.Atan2(dy, dx), 7 * Time.deltaTime); g.pitch = U.Clamp(Math.Atan2(q.z + (q.dead ? .2 : 1.1) - Me.z - S20.Sim.Room.EYE, Math.Max(.5, D)), -1.2, 1.2);
                if (t0 > next) { next = t0 + 1.3f; Shot((q.dead ? "dead" : "mate") + (int)D); } if (q.dead && !seen) { seen = true; deadAt = t0; next = t0 + .35f; }
                if (seen && t0 > deadAt + 4) { Stop(); yield return null; g.Interact(); yield return new WaitForSecondsRealtime(4.5f); Check($"тело товарища обыскивается: {Me.open?.name}, вещей {Me.open?.grid.items.Count}", Me.open != null && Me.open.grid.items.Count > 0); Shot("corpse"); yield return new WaitForSecondsRealtime(.2f); int n = Me.p.Bags().Sum(b => b.items.Count); g.screens.TakeAll(); yield return new WaitForSecondsRealtime(.6f); Check($"вещей в сумках {n} и {Me.p.Bags().Sum(b => b.items.Count)}, в теле {Me.open?.grid.items.Count}", Me.p.Bags().Sum(b => b.items.Count) > n); Shot("taken"); break; }
                yield return null;
            }
            Check("смерть товарища видна", seen); Log($"поправок {g.net.world.fixes}, наибольшая {g.net.world.drift:0.00} м"); yield return new WaitForSecondsRealtime(.3f); g.ToMenu(); yield return new WaitForSecondsRealtime(.8f); End();
        }
        /// <summary>Торговля и верстак на общем сервере: то, что клиент угадал, сервер должен подтвердить.</summary>
        /// <summary>Обвесы и гардероб через окна клиента, пока профиль живёт на сервере. Нужен сервер с ключом --dev и второй такой же клиент.</summary>
        System.Collections.IEnumerator Kits()
        {
            var S = new Func<float, WaitForSecondsRealtime>(q => new WaitForSecondsRealtime(q)); var p = Me.p; string Worn() => string.Join(" ", Profile.SLOTS.Select(s => Ui.Sig(Me.p.equip[s]))); string Mods() => string.Join("+", Me.p.equip["w1"]?.mods ?? new string[0]); string gun = Me.p.equip["w1"]?.id;
            System.Collections.IEnumerator Drag(string a, string b) { var q = Of(a); Send(EventType.MouseDown, q); yield return S(.1f); Send(EventType.MouseMove, q + new Vector2(12, 5)); yield return S(.1f); Send(EventType.MouseMove, Of(b)); yield return S(.1f); Send(EventType.MouseUp, Of(b)); yield return S(.6f); }
            foreach (var id in new[] { "ak74_3", "supp_assault_3", "rk_4", "xmag_assault_5", "holo_5" }) { g.Ask(new Cmd { t = "dev", a = "give", id = id, i = 1 }, q => { if (!q.ok) Log("НЕВЕРНО не выдано " + id + ": " + q.msg); }); yield return S(.25f); }
            yield return S(.4f); int v0 = g.net.world.version; g.OpenUi("inv"); yield return S(.5f); if (gun != null) yield return Drag("ak74_3", gun); Check("автомат в руках: " + Me.p.equip["w1"]?.id, Me.p.equip["w1"]?.id == "ak74_3"); Click(Text("обвесы")); yield return S(.4f);
            foreach (var (slot, name) in new[] { ("Дуло", "Автоматный глушитель"), ("Рукоятка", "Рукоятка РК"), ("Магазин", "Увеличенный"), ("Прицел", "Голографический") }) { Click(Text(slot)); yield return S(.35f); Click(Btn(name, "Поставить")); yield return S(.6f); }
            Check($"обвесы стоят: {Mods()}, расхождений {g.net.world.version - v0} {(g.net.world.version > v0 ? g.net.world.odd : "")}", Mods() == "supp_assault_3+rk_4+xmag_assault_5+holo_5" && g.net.world.version == v0); Shot("kit-gun"); yield return S(.2f); g.CloseUi();
            Player O() => g.Room.players.Values.FirstOrDefault(o => o != Me && !o.gone && !o.nick.StartsWith("Бот")); for (float a = Time.realtimeSinceStartup; Time.realtimeSinceStartup - a < 6 && O()?.p.equip["w1"]?.mods == null;) yield return null; { var o = O(); if (o != null) { g.yaw = Math.Atan2(o.y - Me.y, o.x - Me.x); g.pitch = -.1; } yield return S(.5f); Check($"у соседа видно: {o?.p.equip["w1"]?.id} {string.Join("+", o?.p.equip["w1"]?.mods ?? new string[0])}", o?.p.equip["w1"]?.mods?[0] == "supp_assault_3"); Shot("kit-mate"); yield return S(2); }
            g.OpenUi("wardrobe"); yield return S(.4f); Click(Text("Сохранить то")); yield return S(.7f); Check($"комплектов на сервере {Me.p.sets.Count}", Me.p.sets.Count == 1); string was = Worn(); Shot("kit-saved"); yield return S(.2f); g.OpenUi("inv"); yield return S(.4f); if (gun != null) yield return Drag(gun, "ak74_3"); Check("переоделся: " + Me.p.equip["w1"]?.id, Me.p.equip["w1"]?.id == gun);
            g.OpenUi("wardrobe"); yield return S(.5f); Shot("kit-plan"); yield return S(.2f); Click(Text("Надеть")); yield return S(1); Check($"комплект надет: {Worn()}", Worn() == was); Shot("kit-worn"); yield return S(.2f); g.CloseUi();
        }
        System.Collections.IEnumerator Shop()
        {
            int Has(string id) => Inv.Count(Me.p.Bags().Append(Me.p.stash).ToList(), o => o.id == id); int v0 = g.net.world.version, n0 = Has("med_1"); double m0 = Me.p.money; g.OpenUi("trade", "luba"); yield return new WaitForSecondsRealtime(.4f); Click(Of("med_1")); yield return new WaitForSecondsRealtime(.2f); Shot("trade"); yield return new WaitForSecondsRealtime(.1f); Click(Text("Оформить")); yield return new WaitForSecondsRealtime(.05f); int n1 = Has("med_1"); yield return new WaitForSecondsRealtime(.7f);
            Check($"сделка: аптечек {n0}, сразу {n1}, после ответа {Has("med_1")}; денег {m0} и {Me.p.money}, расхождений {g.net.world.version - v0} {(g.net.world.version > v0 ? g.net.world.odd : "")}", Has("med_1") == n0 + 1 && n1 == n0 + 1 && Me.p.money < m0 && g.net.world.version == v0); g.OpenUi("craft"); yield return new WaitForSecondsRealtime(.4f); if (Text("Собрать") == Vector2.zero) { Click(Text("Докупить")); yield return new WaitForSecondsRealtime(.5f); }
            int c0 = Has("combat_1"); Click(Text("Собрать")); yield return new WaitForSecondsRealtime(.8f); Check($"верстак: курток {c0} и {Has("combat_1")}", Has("combat_1") == c0 + 1); Shot("craft"); yield return new WaitForSecondsRealtime(.1f); g.OpenUi("inv"); yield return new WaitForSecondsRealtime(.4f); Shot("inv"); yield return new WaitForSecondsRealtime(.1f); g.CloseUi();
        }

        /* ---------- Выход через Окно ---------- */
        void Exit()
        {
            god = true; At(0, () => Room.npcs.Clear()); Pt W(string rule) => Room.exits.Find(q => q.rule == rule);
            At(.2, () => Put(W(null))); At(.5, () => Check("обычное Окно до пяти минут закрыто", Me.exit?.block == "closed" && Room.t < 60)); At(1, () => Shot("closed")); At(1.1, () => Put(W("nopack"))); At(1.6, () => { Check("узкое Окно открыто с начала, но с рюкзаком не пускает", Me.exit?.block == "nopack" && !Room.exitsOpen); Shot("nopack"); });
            At(2, () => Put(W("noarmor"))); At(2.6, () => { Check("второе Окно открыто с начала, но в броне не пускает", Me.exit?.block == "noarmor" && !Room.exitsOpen); Shot("noarmor"); Room.t = 299.5; }); At(3.4, () => Check("через пять минут открылись все", Room.exitsOpen));
            At(3.5, () => Put(W(null))); At(3.8, () => { tilt = .5; }); At(4.4, () => { Check("в открытом круге отсчёт сам не идёт", Me.exit != null && Me.exit.block == null && !Me.exit.on && Me.exit.t == 0); Shot("ready"); }); At(4.6, () => { g.Interact(); }); At(6.8, () => { Check("после кнопки идёт отсчёт", Me.exit != null && Me.exit.on && Me.exit.t > 2); Shot("open"); });
            At(11.5, () => { Check("рейд закончен выходом", Me.summary?.result == "out" && g.screens.name == "summary"); Shot("summary"); });
            string gun = null; At(12, () => { gun = Me.p.equip["w1"]?.id; g.ToBar(); }); At(14.5, () => { Check("в баре с теми же вещами", g.InBar && Me.p.equip["w1"]?.id == gun && gun != null); g.ToRaid(); }); At(21, () => { Check("второй рейд начался", Room != null && Me.summary == null); Shot("again"); });
            At(21.3, () => { god = false; Me.hp = 1; Room.Damage(Me, 500, new Hurt { kind = "anom" }); }); At(22.1, () => Shot("death")); At(24.2, () => { Check("после смерти показан итог", g.screens.name == "summary" && Me.summary.result == "dead"); Shot("dead"); });
            At(24.6, g.ToBar); At(27, () => { Check("после смерти снаряжение пропало, схрон цел", g.InBar && Me.p.equip["w1"] == null && Me.p.stash.items.Count > 0); Shot("bar"); }); At(27.4, End);
        }

        /* ---------- Игра по правилам: бот сам ходит, стреляет и обыскивает ---------- */
        const double LIMIT = 45; List<Pt> path; double pathT, stuck, lastX, lastY; int kills, looted; Cont goal; double hopT; bool ran, shotFire, fought, done; readonly HashSet<int> skip = new HashSet<int>();
        void Soon(double d, string n) => plan.Add((t + d, () => Shot(n)));
        void Go(double x, double y, bool sprint)
        {
            if ((pathT -= Time.deltaTime) < 0 || path == null) { path = Room.space.Path(Me.x, Me.y, x, y); pathT = .7; }
            while (path != null && path.Count > 0 && U.Dist(path[0], Me) < .8) path.RemoveAt(0);
            var q = path != null && path.Count > 0 ? path[0] : new Pt(x, y); double a = Math.Atan2(q.y - Me.y, q.x - Me.x), c = Math.Cos(g.yaw), s = Math.Sin(g.yaw), dx = Math.Cos(a), dy = Math.Sin(a);
            I.mx = c * dy - s * dx; I.my = s * dy + c * dx; I.sprint = sprint; I.jump = t < hopT; turn = a;
            stuck += Time.deltaTime; if (stuck < 3) return; if (U.Dist(lastX, lastY, Me.x, Me.y) < .5) { Log("застрял, прыжок"); if (goal != null) skip.Add(goal.id); goal = null; path = null; hopT = t + .3; } stuck = 0; lastX = Me.x; lastY = Me.y;
        }
        void Finish(string why) { done = true; Stop(); Log($"{why}; убито {kills}, обыскано {looted}, спринт {(ran ? "был" : "не был")}, здоровье {Me.hp:0}"); Shot("last"); At(t + 2.5, End); }
        double askT; int asked;
        void Fight()
        {
            bool net = mode == "net"; if (net) { if (Me.dead) { Stop(); return; } } else { if (Me.dead) { Finish("бот погиб"); return; } if (t > LIMIT) { Finish("время вышло"); return; } }
            int k = Room.npcs.Count(n => n.dead); if (k > kills) { kills = k; Log($"убит враг, здоровье {Me.hp:0}, в магазине {Me.p.equip["w1"]?.mag}"); if (k == 1) { Soon(.15, "kill"); Soon(1.2, "body"); } }
            if (Me.open != null)
            {
                Stop(); if (!Me.open.searched) return; var c = Me.open; if (looted == 0) Shot("loot"); int n = c.grid.items.Count; g.screens.TakeAll(); looted++; Log($"обыск: {c.name}, вещей {n}, осталось {c.grid.items.Count}"); skip.Add(c.id); if (goal != null) skip.Add(goal.id); goal = null; g.CloseUi(); return;
            }
            if (Me.hp < 55 && Me.use == null && Me.heal == null) g.Act("quick", null, 0);
            var eye = Me.Eye; var e = Room.npcs.Where(n => !n.dead && U.Dist(n, Me) < 45 && Room.space.Clear(eye.x, eye.y, eye.z, n.x, n.y, n.Chest)).OrderBy(n => U.Dist(n, Me)).FirstOrDefault(); fought = e != null; I.fire = false;
            if (e != null)
            {
                double D = U.Dist(e, Me); turn = Math.Atan2(e.y - eye.y, e.x - eye.x); tilt = Math.Atan2(e.Chest - eye.z, D); bool on = Math.Abs(U.AngDiff(g.yaw, turn)) * D < .35 && Math.Abs(g.pitch - tilt) * D < .4; I.fire = on && D < 40 && Me.reload == null && t % .5 < .3; I.aim = D > 9; I.sprint = false; I.my = D > 14 ? 1 : D < 6 ? -1 : 0; I.mx = Math.Sin(t * 1.7) > 0 ? 1 : -1; path = null; goal = null;
                if (Me.p.equip["w1"]?.mag == 0 && Me.reload == null) g.Act("reload"); if (!shotFire && I.fire) { shotFire = true; Soon(.12, "shooting"); } return;
            }
            I.aim = false; tilt = 0; if (goal == null || skip.Contains(goal.id)) { goal = Room.conts.Where(c => !skip.Contains(c.id) && c.type == "body" && U.Dist(c, Me) < 40).OrderBy(c => U.Dist(c, Me)).FirstOrDefault(); path = null; }
            if (goal != null) { if (U.Dist(goal, Me) < 1.6) { Stop(); Look(goal.x, goal.y, .2); I.yaw = turn; I.pitch = tilt; if (net) { if (t - askT > .7) { askT = t; g.Interact(); if (++asked > 3) { skip.Add(goal.id); asked = 0; } } } else { g.Interact(); if (Me.open == null) skip.Add(goal.id); } } else Go(goal.x, goal.y, false); return; }
            var f = Room.npcs.Where(n => !n.dead).OrderBy(n => U.Dist(n, Me)).FirstOrDefault(); if (f == null) { if (net) Stop(); else Finish("врагов не осталось"); return; }
            Go(f.x, f.y, Me.stam > 40 || Me.sprint && Me.stam > 5); if (!ran && Me.sprint && U.Hypot(Me.vx, Me.vy) > 5.5) { ran = true; Soon(.4, "sprint"); }
        }
        public void Think(float dt)
        {
            if (!started) { started = true; turn = g.yaw; } t += dt; if (t > 1) { float u = Time.unscaledDeltaTime; fpsT += u; fpsN++; if (t > 2 && u > worst) { worst = u; worstAt = t; } }
            if (!Ear) return; int i = plan.FindIndex(q => q.t <= t); if (i >= 0) { var a = plan[i].a; plan.RemoveAt(i); a(); }
            if (yawV != 0) g.yaw += yawV * dt; sample?.Invoke(); if (god && !Me.dead) Me.hp = Me.stam = 100; if (human) return; if (mode == "look" || mode == "zoo" || mode == "bar" || mode == "hills") { g.yaw = turn; g.pitch = tilt; } else if (mode == "net") { if (playing && !g.busy && g.Raid != null && !g.Frozen && !g.inMenu) { Fight(); g.yaw = U.TurnTo(g.yaw, turn, (fought ? 7 : 4) * dt); g.pitch += U.Clamp(tilt - g.pitch, -4 * dt, 4 * dt); } } else if (mode == "play") { if (!done) Fight(); g.yaw = U.TurnTo(g.yaw, turn, (fought ? 7 : 4) * dt); g.pitch += U.Clamp(tilt - g.pitch, -4 * dt, 4 * dt); }
        }
    }
}
