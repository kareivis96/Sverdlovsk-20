// Индикаторы в игре: компас, миникарта, полосы, патроны, быстрые слоты, сообщения, подсказка действия.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using S20.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;

namespace S20.Client
{
    public sealed class Hud
    {
        sealed class Arc : VisualElement
        {
            public float left = 1; public double x, y;
            public Arc() { pickingMode = PickingMode.Ignore; this.Cls("arc"); generateVisualContent += c => { var p = c.painter2D; p.strokeColor = V3.Hex("#d33a1d"); p.lineWidth = 9; p.lineCap = LineCap.Round; p.BeginPath(); p.Arc(new Vector2(200, 200), 185, Angle.Degrees(-108), Angle.Degrees(-72)); p.Stroke(); }; }
        }
        sealed class News { public VisualElement e; public float left; public bool out_; }
        sealed class Dmg { public string who; public double x, y, z, v; public float t; public Label e; }
        const float CW = 480, SPAN = 150, MINI = 200;
        public readonly VisualElement root; readonly Pointer meIcon; readonly VisualElement cmpB, mini, sheet, timer, news, banner, buffs, hp, st, wt, slots, ammo, prompt, prog, progK, progBar, exit, flo, arcs, toasts, vig, top, quests, zone, fps, link, dev; float devT, devMax; int devN; readonly Label hpn, progT; readonly List<(VisualElement e, float b)> marks = new List<(VisualElement, float)>(); readonly Dictionary<string, Label> areaLb = new Dictionary<string, Label>(); public Settings set; float fpsT; int fpsN; readonly Signs miniSigns, cmpSigns;
        readonly Dictionary<string, object> cache = new Dictionary<string, object>(); readonly List<News> list = new List<News>(), tl = new List<News>(); readonly Dictionary<string, (VisualElement e, VisualElement bar)> plates = new Dictionary<string, (VisualElement, VisualElement)>(); readonly Dictionary<string, (VisualElement e, Label nm, Label far)> tags = new Dictionary<string, (VisualElement, Label, Label)>(); readonly List<Dmg> dmg = new List<Dmg>(); readonly List<Arc> hits = new List<Arc>(); float banT; public TopoMap topo; RaidRoom room; Room any;

        readonly Crosshair cross; readonly HitMark mark; readonly Reticle glass; float sprintA;
        public Hud(VisualElement host, Settings set)
        {
            var strip = Div("cmp"); for (int b = 0; b < 360; b += 5) { bool big = b % 45 == 0, mid = b % 15 == 0; var t = Div("tick"); t.style.width = big ? 2 : 1; t.style.height = big ? 9 : mid ? 7 : 4; strip.Add(t); marks.Add((t, b)); if (mid) { var l = H(big ? new[] { "С", "СВ", "В", "ЮВ", "Ю", "ЮЗ", "З", "СЗ" }[b / 45] : b + "", big ? b == 0 ? "big north" : "big" : null); strip.Add(l); marks.Add((l, b)); } }
            strip.Add(Div("needle")); cmpB = Div("cmp-b"); foreach (var k in Data.areaKeys) { var l = H(Data.areas[k].@short, "lb"); areaLb[k] = l; cmpB.Add(l); } zone = Div("zone"); quests = Div("quests sh"); fps = H("", "fps sh"); dev = H("", "devline sh"); top = Div("top", strip, cmpB, zone); cmpSigns = new Signs(cmpB, 18); sheet = Div(null); sheet.style.position = Position.Absolute; meIcon = new Pointer(TopoMap.ME, 36); var inn = Div("mini-in", sheet); mini = Div("mini", inn); miniSigns = new Signs(inn, 20); inn.Add(meIcon); meIcon.Put(MINI / 2, MINI * .6f);
            link = Div("link"); link.Show(false); hp = Div("hp"); st = Div("st"); hpn = H("100"); wt = Div("wt sh"); buffs = Div(null); vig = Div("fill"); vig.style.backgroundImage = new StyleBackground(Vignette()); vig.style.opacity = 0; progT = H(""); progBar = Div(null); var pb = Div("pb", progBar); progK = Div("row"); prog = Div("prog sh", progT, pb, progK); exit = Div("egress"); slots = Div("slots sh"); timer = Div("timer"); news = Div("news"); banner = Div("banner sh"); ammo = Div("ammo sh"); prompt = Div("prompt"); flo = Div("fill sh"); arcs = Div("fill"); toasts = Div("toasts"); this.set = set; cross = new Crosshair(set); mark = new HitMark(); glass = new Reticle();
            root = Div("fill", glass, cross, mark, vig, flo, top, link, fps, dev, Div("right", mini, timer, quests), news, banner, arcs, Div("bl sh", buffs, Div("bar", Glyph("hp"), Div("track", hp), hpn), Div("bar", Glyph("stam"), Div("track thin", st), Div(null)), wt), Div("bc", exit, prog, slots), ammo, prompt); host.Add(root, toasts); root.Q(className: "bar").style.marginTop = 10;
        }
        static Texture2D Vignette() { const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp }; var c = new Color[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float u = (x + .5f) / n * 2 - 1, v = (y + .5f) / n * 2 - 1, d = Mathf.Sqrt(u * u + v * v) / 1.414f; c[y * n + x] = new Color(.43f, .08f, .03f, Mathf.Clamp01((d - .45f) / .55f) * .75f); } t.SetPixels(c); t.Apply(); return t; }

        /// <summary>После смены клавиш или настроек всё перерисовывается заново.</summary>
        public void Refresh() { cache.Clear(); fps.Show(set.fps); dev.Show(set.devLine); cross.Redraw(); }
        public void Load(Room r)
        {
            any = r; room = r as RaidRoom; if (topo != null) UnityEngine.Object.Destroy(topo.tex); topo = null; top.Show(room != null); mini.Show(room != null); timer.Show(room != null); zone.Clear(); if (room != null) { topo = new TopoMap(r.map); float s = (float)r.map.size * MINI / 104f; sheet.style.width = sheet.style.height = s; sheet.style.backgroundImage = new StyleBackground(topo.tex); }
            cache.Clear(); link.Show(false); foreach (var q in tags.Values) q.e.RemoveFromHierarchy(); tags.Clear(); foreach (var p in plates.Values) p.e.RemoveFromHierarchy(); plates.Clear(); foreach (var d in dmg) d.e.RemoveFromHierarchy(); dmg.Clear(); arcs.Clear(); hits.Clear(); news.Clear(); list.Clear(); banner.RemoveFromClassList("on"); lastArea = null; exit.Show(false); prompt.Show(false); prog.Show(false);
        }
        bool Diff(string k, object v) { if (cache.TryGetValue(k, out var o) && Equals(o, v)) return false; cache[k] = v; return true; }
        string lastArea;

        public void Frame(Player me, double yaw, View view, float dt)
        {
            var p = me.p; var d = me.st; if (d == null) return; float W = root.resolvedStyle.width, Hh = root.resolvedStyle.height; Vector2 At(double x, double y, double h, out bool ok) { var q = view.Project(x, y, h); ok = q.z > 0; return new Vector2(q.x * W, q.y * Hh); }
            double look = yaw + view.head.x; if (room != null) { Compass(me, look); Mini(me, look, yaw); } if (set.fps) { fpsN++; if ((fpsT += Time.unscaledDeltaTime) > .5f) { ((Label)fps).text = Mathf.RoundToInt(fpsN / fpsT) + " к/с" + (ping != null ? $", {ping}" : ""); fpsT = 0; fpsN = 0; } }
            if (Diff("hp", (int)Math.Ceiling(me.hp))) { int v = (int)Math.Ceiling(Math.Max(0, me.hp)); hp.Pct(v / 100.0); hpn.text = v + ""; hp.EnableInClassList("low", v < 30); vig.style.opacity = v < 45 ? (45 - v) / 45f : 0; } if (Diff("st", (int)me.stam)) st.Pct(me.stam / 100);
            if (Diff("wt", Num(d.weight) + Num(d.cap))) { wt.Clear(); wt.Add(Glyph("weight"), T($"{Num(d.weight)} / {Num(d.cap)} кг")); wt.EnableInClassList("bad", d.over > 0); }
            if (Diff("buffs", string.Join("|", me.buffs.Select(b => b.id + Math.Ceiling(b.t))) + (me.heal != null) + (me.burn > 0))) { buffs.Clear(); if (me.heal != null) buffs.Add(Div("buff", Glyph("hp"), T("лечение"))); if (me.burn > 0) buffs.Add(Div("buff bad", Glyph("siren"), T("горите, перевяжитесь"))); foreach (var b in me.buffs) buffs.Add(Div("buff", Img(Icon(b.id), "gl"), T(string.Join(", ", BuffText(b.buff)) + "  " + Clock(b.t)))); }
            Slots(me, p, d); Weapon(me, p); Aim(me, view, dt, Hh);
            var near = me.dead || me.open != null ? null : any.Nearest(me); busyF = near != null; string act = near == null ? "" : near.act != null ? near.label : (near.kind == "mark" || near.cont.type == "art" ? "Взять: " + near.label : (near.empty ? "Пусто: " : near.cont.searched ? "Открыть: " : "Обыскать: ") + Low(near.label));
            if (Diff("near", act)) { prompt.Show(near != null); if (near != null) { prompt.Clear(); prompt.Add(Key(In.Name(Bind.Use)), H(act)); } } if (near != null) prompt.Put(W / 2, Hh * .6f);
            bool use = me.reload != null || me.use != null; if (Diff("prog", use)) prog.Show(use); if (use) { if (Diff("progK", me.reload == null ? In.Name(Bind.Aim) : "")) { progK.Clear(); if (me.reload == null) { progK.Add(Key(In.Name(Bind.Aim))); progK.Add(T("отмена")); } } progT.text = me.reload != null ? "Перезарядка" : Data.items[me.use.id].name; progBar.Pct(me.reload != null ? me.reload.t / me.reload.total : me.use.t / me.use.total); }
            if (Diff("quests", string.Join(",", p.active.Select(a => a.id + p.QuestProgress(a))))) { quests.Clear(); foreach (var a in p.active) { var q = Data.quests[a.id]; int n = p.QuestProgress(a); quests.Add(Div(n >= q.n ? "done" : null, H($"{n}/{q.n}", "k"), H(q.title))); } }
            if (room != null) Raid(me); Marks(me, look, view, dt, At);
            for (int i = list.Count - 1; i >= 0; i--) { var n = list[i]; n.left -= dt; if (n.left <= 0 && !n.out_) { n.out_ = true; n.e.AddToClassList("out"); } if (n.left < -.4f) { n.e.RemoveFromHierarchy(); list.RemoveAt(i); } } if (banT > 0 && (banT -= dt) <= 0) banner.RemoveFromClassList("on");
        }
        string ping; float quiet;
        /// <summary>Строка о связи и сборе в рейд. В одиночной игре её нет.</summary>
        public void Net(NetClient net, Room r, float dt)
        {
            string text = null; bool bad = false; ping = net != null ? $"{Math.Max(1, Math.Round(net.Ping * 1000))} мс" : null; quiet = net != null && net.world.Stalled ? quiet + dt : 0;
            if (net == null) { } else if (net.Lost) { text = "Связь с сервером потеряна, подключаемся снова"; bad = true; } else if (quiet > .3f) { text = "Сервер не отвечает"; bad = true; }
            else if (r is RaidRoom) { if (!net.world.run) text = "Ждём остальных"; }
            else if (net.queue.until >= 0)
            {
                var q = net.queue; string left = Clock(Math.Max(0, q.until - Time.realtimeSinceStartupAsDouble)); int at = q.list.FindIndex(o => o.nick == net.nick);
                text = q.me ? at >= Sim.Net.Net.SEATS ? $"Рейд уходит через {left}, но мест в нём уже нет. Вы в следующем" : $"Рейд уходит через {left}, записано {Math.Min(q.list.Count, Sim.Net.Net.SEATS)} из {Sim.Net.Net.SEATS}" : $"Собираются в рейд: {string.Join(", ", q.list.Select(o => o.nick))}. Уходят через {left}, запись у гермодвери";
            }
            if (!Diff("link", text)) return; link.Show(text != null); link.Clear(); if (text != null) link.Add(H(text)); link.EnableInClassList("bad", bad); link.EnableInClassList("hall", !(r is RaidRoom));
        }
        /// <summary>Строка разработчика: кадры, место, карта, враги, связь. Обновляется четыре раза в секунду.</summary>
        public void Dev(Player me, Room r, NetClient net, double yaw)
        {
            if (!set.devLine) return; float f = Time.unscaledDeltaTime; devN++; devT += f; devMax = Mathf.Max(devMax, f); if (devT < .25f) return; string F(double v, int d = 1) => v.ToString("F" + d, RU);
            double deg = (yaw * 180 / Math.PI % 360 + 450) % 360; var s = $"{Mathf.RoundToInt(devN / devT)} к/с, самый долгий кадр {F(devMax * 1000)} мс\nx {F(me.x)}  y {F(me.y)}  z {F(me.z)}  азимут {deg:0}°  скорость {F(me.speed)} м/с"; devN = 0; devT = devMax = 0;
            if (r is RaidRoom q) s += $"\nкарта {q.map.seed}, прошло {Clock(q.t)}, живых врагов {q.Living} из {q.npcs.Count}{(q.calm ? ", стоят" : "")}"; if (net != null) s += $"\nсеть {Math.Round(net.Ping * 1000)} мс, поправок {net.world.fixes}{(net.world.fixes > 0 ? ", последняя: " + net.world.lastFix : "")}";
            var c = new List<string>(); if ((me.cheat & Cheat.God) != 0) c.Add("неуязвимость"); if ((me.cheat & Cheat.Ammo) != 0) c.Add("бесконечные патроны"); if ((me.cheat & Cheat.Stamina) != 0) c.Add("бесконечные силы"); if ((me.cheat & Cheat.Ghost) != 0) c.Add("враги не замечают"); if (c.Count > 0) s += "\n" + string.Join(", ", c); ((Label)dev).text = s;
        }
        /// <summary>Имена: в баре у всех, кто рядом и на виду, в рейде только у своего отряда, зато сквозь стены.</summary>
        void Tags(Player me, View view, Place At)
        {
            foreach (var p in any.players.Values)
            {
                bool on = p != me && !p.gone && p.nick != null; double D = 0; Vector2 q = default; if (on) { D = U.Dist(p, me); on = room != null ? p.mate : D < 22 && view.Sees(p.id); } if (on) { q = At(p.x, p.y, p.z + (p.dead ? .7 : U.Lerp(2.02, 1.5, p.crouch)), out bool front); on = front; }
                bool have = tags.TryGetValue(p.id, out var g); if (!on) { if (have) g.e.Show(false); continue; } if (!have) { var nm = H("", "nm"); var far = H("", "far"); g = (Div("tag2", nm, far), nm, far); tags[p.id] = g; flo.Add(g.e); }
                string text = p.nick + (p.dead ? ", погиб" : p.online ? "" : ", нет связи"), d = room != null && D > 12 ? Math.Round(D) + " м" : ""; if (g.nm.text != text) g.nm.text = text; if (g.far.text != d) g.far.text = d; g.e.Show(true); g.e.EnableInClassList("mate", room != null && !p.dead && p.online); g.e.Put(q.x, q.y);
            }
            foreach (var id in tags.Keys.Where(k => !any.players.ContainsKey(k)).ToList()) { tags[id].e.RemoveFromHierarchy(); tags.Remove(id); }
        }
        /// <summary>Подсказки живут и под открытым окном.</summary>
        public void Toasts(float dt) { for (int i = tl.Count - 1; i >= 0; i--) { tl[i].left -= dt; if (tl[i].left <= 0) { tl[i].e.RemoveFromHierarchy(); tl.RemoveAt(i); } } }
        static string Low(string s) => s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) ? char.ToLower(s[0]) + s.Substring(1) : s;

        void Compass(Player me, double yaw)
        {
            float head = (float)(yaw * 57.29578 + 90), k = CW / SPAN; float X(float b) => CW / 2 + Mathf.DeltaAngle(head, b) * k; foreach (var (e, b) in marks) { float d = Mathf.DeltaAngle(head, b); bool on = Mathf.Abs(d) < SPAN / 2 + 4; e.style.visibility = on ? Visibility.Visible : Visibility.Hidden; if (on) e.style.translate = new Translate(CW / 2 + d * k, 0); }
            float To(double x, double y) => Mathf.Clamp(X((float)(Math.Atan2(y - me.y, x - me.x) * 57.29578 + 90)), 10, CW - 10); foreach (var (key, l) in areaLb) { var A = room.map.areas.Find(q => q.key == key); float b = A == null ? 0 : (float)(Math.Atan2(A.y - me.y, A.x - me.x) * 57.29578 + 90), d = Mathf.DeltaAngle(head, b); bool on = A != null && me.area != A && Mathf.Abs(d) < SPAN / 2 - 6; l.Show(on); if (on) { l.style.left = CW / 2 + d * k; if (Diff("cmp" + key, A.infected)) l.EnableInClassList("inf", A.infected); } }
            cmpSigns.Begin(); foreach (var m in TopoMap.Marks(room)) if (m.text != null) cmpSigns.Put(m.id, m.glyph, m.bg, To(m.x, m.y), 32, 1, -Mathf.PI / 2); cmpSigns.End();
        }
        /// <summary>Миникарта повёрнута по взгляду, а стрелка игрока по туловищу: при осмотре они расходятся.</summary>
        void Mini(Player me, double yaw, double body)
        {
            float z = MINI / 104f, a = set.north ? 0 : -(float)(yaw + Math.PI / 2), ca = Mathf.Cos(a), sa = Mathf.Sin(a), cx = MINI / 2, cy = MINI * (set.north ? .5f : .6f), mx = (float)me.x * z, my = (float)me.y * z; sheet.Put(cx - mx, cy - my); sheet.style.transformOrigin = new TransformOrigin(mx, my, 0); sheet.style.rotate = new Rotate(new Angle(a * 57.29578f, AngleUnit.Degree));
            miniSigns.Begin(); foreach (var m in TopoMap.Marks(room)) { float dx = (float)(m.x - me.x) * z, dy = (float)(m.y - me.y) * z, X = dx * ca - dy * sa, Y = dx * sa + dy * ca, q = 12; float f = Mathf.Min(1, Mathf.Min((X > 0 ? MINI - q - cx : cx - q) / Mathf.Max(.001f, Mathf.Abs(X)), (Y > 0 ? MINI - q - cy : cy - q) / Mathf.Max(.001f, Mathf.Abs(Y)))); miniSigns.Put(m.id, m.glyph, m.bg, cx + X * f, cy + Y * f, f < 1 ? .85f : 1, m.yaw + a); } miniSigns.End(); meIcon.Put(cx, cy); meIcon.Turn((float)body + a); meIcon.BringToFront();
        }
        void Slots(Player me, Profile p, Derived d)
        {
            var bags = p.Bags(); var n = p.quick.Select(id => id != null ? Inv.Count(bags, o => o.id == id) : 0).ToArray(); if (!Diff("slots", string.Join("|", Profile.SLOTS.Select(s => Sig(p.equip[s]))) + me.active + string.Join(",", p.quick) + string.Join(",", n) + d.quick)) return; slots.Clear();
            foreach (var (s, k) in new[] { ("w1", In.Name(Bind.Gun1)), ("w2", In.Name(Bind.Gun2)), ("knife", In.Name(Bind.Knife)) }) { var it = p.equip[s]; var e = Div("slot" + (s == "knife" ? " sm" : "") + (me.active == s ? " act" : ""), it != null ? Img(Icon(it), "img") : null, Key(k)); if (it != null) e.style.borderBottomColor = Tier(it.d.tier); slots.Add(e); }
            for (int i = 0; i < Math.Min(d.quick, Profile.QUICK_MAX); i++) { var id = p.quick[i]; var e = Div("slot sm" + (i == 0 ? " gap" : "") + (id != null && n[i] == 0 ? " none" : ""), id != null ? Img(Icon(id), "img") : null, Key(In.Name(Bind.Quick1 + i)), id != null ? H(n[i] + "", "n") : null); if (id != null) e.style.borderBottomColor = Tier(Data.items[id].tier); slots.Add(e); }
        }
        void Weapon(Player me, Profile p)
        {
            var it = p.equip[me.active]; bool gun = it?.d.cat == "weapon"; int left = gun ? Inv.Count(p.Bags(), o => o.d.cat == "ammo" && o.d.cal == it.d.cal) : 0; if (!Diff("ammo", it == null ? "" : $"{Sig(it)}|{it.mag}|{left}|{it.magId}")) return; ammo.Clear(); if (it == null) return;
            var las = Div("las"); las.style.backgroundColor = Tier(it.d.tier); ammo.Add(Div("row", las, H(it.d.name, "gn"))); if (gun) ammo.Add(Div("cnt" + (it.mag <= it.gun.mag * .25 ? " low" : ""), H(it.mag + "", "m"), H(left + "", "l")), T(it.mag > 0 && it.magId != null ? Data.items[it.magId].name : Data.calibers[it.d.cal] + (left > 0 ? "" : ": патронов нет"), "cal")); else ammo.Add(T($"скорость бега +{Math.Round(it.d.move * 100)}%", "cal"));
        }
        /// <summary>Перекрестие расходится ровно на текущий разброс. В прицеле, на бегу и при осмотре его нет, с ножом и в баре остаётся точка.</summary>
        void Aim(Player me, View view, float dt, float H)
        {
            mark.Tick(dt); glass.Set(me.dead ? null : view.hands); var it = me.p.equip[me.active]; bool gun = it?.d.cat == "weapon" && room != null; float ads = view.hands.ads; sprintA = Mathf.MoveTowards(sprintA, me.sprint ? 0 : 1, dt * 7);
            float a = me.dead || me.open != null ? 0 : gun ? set.crossAds && !view.hands.sight.scope ? 1 : Mathf.Clamp01(1 - ads * 2.2f) : .8f; if (gun && me.reload != null) a *= .45f; if (gun) a *= sprintA; a *= Mathf.Clamp01(1 - view.head.magnitude * 8); cross.Set(gun && set.crossDyn ? (float)me.cone * view.PerRad * H : 0, a, !gun);
        }
        /// <summary>Перед игроком что-то лежит, и кнопка взаимодействия сейчас относится к этой вещи.</summary>
        bool busyF;
        void Raid(Player me)
        {
            bool open = room.exitsOpen; double left = open ? RaidRoom.RAID_TIME - room.t : RaidRoom.EXIT_OPEN - room.t; if (Diff("time", Clock(left) + open)) { timer.Clear(); timer.Add(H(open ? "До Повтора" : "Все Окна через"), H(Clock(left), "v")); timer.EnableInClassList("bad", open && left < 300); }
            var A = me.area; bool inf = A != null && A.infected, seal = me.st.seal; if (Diff("zone", (inf ? 1 : 0) + (seal ? 2 : 0))) { zone.Clear(); if (inf) zone.Add(Div("inf" + (seal ? "" : " bad"), Glyph("bio"), H(seal ? "Заражение. Костюм держит" : "Заражение. Уходите или наденьте научный костюм"))); }
            if (Diff("anom", me.anomaly) && me.anomaly != null) Say("siren", $"Рядом аномалия «{RaidRoom.AnomalyName(me.anomaly)}»", 3);
            if (A?.key != lastArea) { lastArea = A?.key; if (A != null) { banner.Clear(); banner.Add(Plate(Data.areas[A.key].name), H(Data.areas[A.key].desc + (A.infected ? ", заражено" : ""))); banner.AddToClassList("on"); banT = 3; } }
            var e = me.summary != null ? null : me.exit; if (!Diff("exit", e == null ? "" : e.block + e.on + busyF + In.Name(Bind.Use) + Math.Ceiling((RaidRoom.EXIT_HOLD - e.t) * 10) + (e.block == "closed" ? Clock(left) : ""))) return; exit.Show(e != null); if (e == null) return; exit.Clear(); exit.Add(Plate(e.e.name));
            if (e.block == "closed") exit.Add(H(RaidRoom.ExitWhy(e.block, RaidRoom.EXIT_OPEN - room.t))); else if (e.block != null) exit.Add(H(RaidRoom.ExitWhy(e.block, 0), "bad"), Div("row", Key(In.Name(Bind.Inv)), H(e.block == "nopack" ? "сбросить рюкзак" : "снять броню")));
            else if (!e.on) { if (busyF) exit.Add(H("Окно открыто")); else exit.Add(Div("row", Key(In.Name(Bind.Use)), H("выйти из рейда"))); }
            else { var b = Div(null); b.Pct(e.t / RaidRoom.EXIT_HOLD); exit.Add(H($"Не выходите из круга: {Num(RaidRoom.EXIT_HOLD - e.t)} с"), Div("pb", b)); if (!busyF) exit.Add(Div("row", Key(In.Name(Bind.Use)), H("остаться"))); }
        }
        delegate Vector2 Place(double x, double y, double h, out bool ok);
        /// <summary>Полоски здоровья над врагами, в которых попали или на которых смотрит игрок; числа урона; дуги в сторону стрелявшего.</summary>
        void Marks(Player me, double yaw, View view, float dt, Place At)
        {
            Tags(me, view, At); var live = new HashSet<string>(); if (!me.dead && room != null && set.names) foreach (var n in room.npcs)
                { if (n.dead || n.cloak < .4 || !view.Sees(n.id)) continue; double D = U.Dist(n, me); bool aim = view.aimed == n && D < 60 * view.zoom; if (!(n.hurtT < 3) && !aim) continue; var q = At(n.x, n.y, n.z + n.Tall + .28, out bool ok); if (!ok) continue; live.Add(n.id); if (!plates.TryGetValue(n.id, out var g)) { var bar = Div(null); g = (Div("np", bar), bar); plates[n.id] = g; flo.Add(g.e); } g.e.Put(q.x, q.y); g.bar.Pct(n.hp / n.d.hp); }
            foreach (var id in plates.Keys.Where(k => !live.Contains(k)).ToList()) { plates[id].e.RemoveFromHierarchy(); plates.Remove(id); }
            for (int i = dmg.Count - 1; i >= 0; i--) { var d = dmg[i]; d.t += dt; if (d.t > .9f) { d.e.RemoveFromHierarchy(); dmg.RemoveAt(i); continue; } var q = At(d.x, d.y, d.z + .25 + d.t * .7, out bool ok); d.e.Put(q.x, q.y); d.e.style.opacity = ok ? Mathf.Min(1, 2.4f - d.t * 2.6f) : 0; }
            for (int i = hits.Count - 1; i >= 0; i--) { var a = hits[i]; a.left -= dt; if (a.left <= 0) { a.RemoveFromHierarchy(); hits.RemoveAt(i); continue; } a.style.opacity = Mathf.Min(1, a.left * 1.6f); a.style.rotate = new Rotate(new Angle((float)(U.AngDiff(yaw, Math.Atan2(a.y - me.y, a.x - me.x)) * 57.29578))); }
        }

        /* ---------- Сообщения ---------- */
        public void Event(Ev e, Player me)
        {
            switch (e.t)
            {
                case "news": Say(e.icon == "exit" ? "window" : e.icon, e.text, e.big ? 9 : 6, e.siren ? "bad" : null); break;
                case "hit":
                    if (e.byPlayer) { if (set.hitmark) mark.Show(e.zone == "head", false); if (!set.dmg) break; var l = dmg.Find(q => q.who == e.who && q.t < .16f); if (l == null) { l = new Dmg { who = e.who, x = e.x + UnityEngine.Random.Range(-.2f, .2f), y = e.y, z = e.z, e = H("", "dn") }; flo.Add(l.e); dmg.Add(l); } l.v += e.dmg; l.e.text = Math.Max(1, Math.Round(l.v)) + ""; }
                    else if (e.player && e.who == me.id && e.hasFrom) { var a = new Arc { x = e.fx, y = e.fy }; if (hits.Count > 5) { hits[0].RemoveFromHierarchy(); hits.RemoveAt(0); } hits.Add(a); arcs.Add(a); } break;
                case "kill": if (set.hitmark) mark.Show(false, true); break;
                case "pickup": Say("bag", "Взято: " + Data.items[e.id].name, 4, null, Data.tiers[Data.items[e.id].tier].color); break; case "note": Say("note", $"В архив: «{e.title}»", 6); break; case "noammo": Say("siren", "Нет патронов этого калибра", 2.5f, "bad"); break; case "spill": Say("bag", $"{Data.items[e.id].name}, {e.n} шт.: в сумках нет места, " + (room == null ? "убраны в схрон" : "лежат рядом"), 5); break;
                case "quest": { var q = Data.quests[e.id]; Say("quest", e.prog >= e.n ? $"«{q.title}» выполнен, сдайте по радиоточке" : $"«{q.title}»: {e.prog} из {e.n}", 5); break; }

            }
        }
        /// <summary>Открыт новый узел или выросло мастерство.</summary>
        public void Up(Up u) { var t = Data.tiers[u.tier]; var h = H(u.kind == "open" ? $"Открыт узел «{t.name}»" : $"Мастерство {u.level}", "h"); h.style.color = V3.Hex(t.hex); Tell(Div("toast", Glyph("up", t.color), Div(null, h, T(Data.classes[u.key] + ", ремесло" + (u.kind == "open" ? "" : ": " + t.name.ToLower())))), 6); }
        public void Say(string icon, string text, float sec = 5, string cls = null, string color = null) { var e = Div(cls, Glyph(icon, color), T(text)); news.Insert(0, e); list.Add(new News { e = e, left = sec }); while (list.Count > 5) { list[0].e.RemoveFromHierarchy(); list.RemoveAt(0); } }
        void Tell(VisualElement e, float sec) { toasts.Add(e); tl.Add(new News { e = e, left = sec }); while (tl.Count > 3) { tl[0].e.RemoveFromHierarchy(); tl.RemoveAt(0); } }
        /// <summary>Короткий ответ сервера: ошибка или подтверждение.</summary>
        public void Msg(string text, bool bad = true) => Tell(Div("toast" + (bad ? " bad" : ""), T(text)), 3);
    }
}
