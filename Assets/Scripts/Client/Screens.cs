// Окна: вещи и обыск, карта, пауза, меню и итог рейда. Окна бара лежат в BarScreens.cs, настройки в SettingsScreen.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;
using Grid = S20.Sim.Grid;

namespace S20.Client
{
    public sealed partial class Screens
    {
        static readonly Dictionary<string, string> WEATHER = new Dictionary<string, string> { ["overcast"] = "пасмурно", ["fog"] = "туман", ["rain"] = "дождь", ["sunset"] = "закат", ["night"] = "ночь, включён фонарь" };
        readonly Game app; public readonly VisualElement root; public readonly Grids grids; public string name; object arg; public bool IsOpen => name != null; Signs mapSigns; Pointer mapMe; bool dirty; readonly Dictionary<string, float> scrolls = new Dictionary<string, float>(); string backTo;
        Profile P => app.Me.p;

        public Screens(Game app, VisualElement host) { this.app = app; root = new VisualElement().Cls("screen"); host.Add(root); grids = new Grids(app, root); root.Show(false); root.RegisterCallback<PointerDownEvent>(e => { for (var t = e.target as VisualElement; t != null; t = t.parent) if (t.ClassListContains("btn") || t.ClassListContains("tap")) { app.sfx.Ui("tap"); break; } }); }
        public void Open(string n, object a = null)
        {
            if (n == "settings" && name != "settings") backTo = name; bool same = name == n; name = n; arg = a; grids.Cancel(); grids.CloseMenu(); if (!same) scrolls.Clear(); capture = null; if (n == "trade") { buy.Clear(); sell.Clear(); cat = "all"; lvl = 0; shelf = null; } if (n == "patron") talk = UnityEngine.Random.Range(0, 97); Draw(); root.Show(true);
            root.style.backgroundColor = n == "menu" || (app.inMenu && n == "settings") ? new Color(.03f, .045f, .035f, .45f) : StyleKeyword.Null; app.sfx.Ui("open");
        }
        public void Close() { grids.Cancel(); grids.CloseMenu(); grids.mode = null; capture = null; name = null; root.Show(false); root.Clear(); }
        /// <summary>Из настроек назад: в меню или на паузу.</summary>
        public void Back() { if (name != "settings") { if (app.inMenu) Open("menu", (string)arg == "new" || (string)arg == "drop" ? "solo" : null); return; } Open(backTo ?? (app.inMenu ? "menu" : "pause")); }
        /// <summary>Enter в главном меню: подключиться, а на странице одиночной игры продолжить её.</summary>
        public void Enter() { if (name != "menu") return; if (arg == null) app.Connect(app.set.nick, app.set.host); else if ((string)arg != "solo") return; else if (app.Broken != null) app.Resume(); else app.Play(); }
        /// <summary>Перерисовывает окно. Пока вещь в руке или открыто меню, ждёт: обновит MapTick.</summary>
        public void Draw() { if (name == null) return; if (dirty = grids.Busy) return; grids.Reset(); grids.mode = null; root.Clear(); root.Add(Body()); }
        VisualElement Body()
        {
            switch (name)
            {
                case "inv": return Inv(); case "gun": return Gun(); case "wardrobe": return Wardrobe(); case "map": return Map(); case "pause": return Pause(); case "summary": return Summary((Summary)arg); case "settings": return Options(); case "trade": return Trade((string)arg); case "craft": return Craft(); case "skills": return Skills();
                case "radio": return Radio(); case "journal": return Journal(); case "exit": return Exit(); case "patron": return Patron((int)arg); case "dev": return DevMenu(); default: return Menu(arg as string);
            }
        }

        /* ---------- Общие части ---------- */
        /// <summary>Щёлкающий элемент: вкладка, метка отбора, строка списка.</summary>
        static VisualElement Tap(VisualElement e, Action fn) { e.pickingMode = PickingMode.Position; e.AddToClassList("tap"); e.RegisterCallback<PointerUpEvent>(ev => { if (ev.button != 0) return; ev.StopPropagation(); fn(); }); return e; }
        VisualElement Frame(string title, VisualElement body, params VisualElement[] help)
        {
            var x = Tap(Div("x", H("×")), app.CloseUi); VisualElement Tab(string n, string t, Bind k) => Tap(Div(name == n ? "on" : null, H(t), Key(In.Name(k))), () => { if (name != n) app.OpenUi(n); });
            return Div("win", Div("head", Plate(title), Div("help", help), Div("nav", Tab("inv", "Вещи", Bind.Inv), Tab("skills", "Ремесло", Bind.Skills), Tab("journal", "Журнал", Bind.Journal), app.Raid != null ? Tab("map", "Карта", Bind.Map) : null), x), body);
        }
        static VisualElement Row(string a, string b, string cls = null) => Div(cls, T(a, "a"), H(b, "b"));
        static VisualElement Tabs(params (string text, bool on, Action fn)[] list) => Div("tabs", list.Select(q => Tap(Div(q.on ? "on" : null, H(q.text)), q.fn)));
        VisualElement Purse() { var e = H(Money(P.money), "purse"); return e; }
        /// <summary>Прокрутка, которая помнит место между перерисовками.</summary>
        VisualElement Scroll(string key, float h, params VisualElement[] kids)
        {
            var s = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, verticalScrollerVisibility = ScrollerVisibility.Auto, mouseWheelScrollSize = 60, elasticity = 0 }; s.AddToClassList("sv"); if (h > 0) s.style.maxHeight = h; foreach (var k in kids) if (k != null) s.contentContainer.Add(k);
            if (scrolls.TryGetValue(key, out float v) && v > 0) { EventCallback<GeometryChangedEvent> f = null; f = _ => { s.contentContainer.UnregisterCallback(f); s.scrollOffset = new Vector2(0, v); }; s.contentContainer.RegisterCallback(f); } s.verticalScroller.valueChanged += q => { if (s.panel != null) scrolls[key] = q; }; return s;
        }
        static Color Mix(int t, float k = .15f) => Color.Lerp(V3.Hex("#33433c"), Tier(t), k);

        /* ---------- Вещи ---------- */
        VisualElement Bags(GridLook look = null)
        {
            var p = P; var pk = p.equip["pack"]; return Div("col", H("Карманы", "h3"), grids.Grid("pockets", p.pockets, look), Div("row", H(pk != null ? pk.d.name : "Рюкзака нет", "h3"), pk != null ? T($"{pk.d.gw} × {pk.d.gh}", "small") : null), pk != null ? grids.Grid("pack", pk.grid, look) : T(name == "trade" ? "Без рюкзака покупки лягут в карманы и схрон." : "Наденьте рюкзак: перетащите его в слот слева.", "note"),
                pk != null && !app.InBar ? Btn("Сбросить рюкзак", () => app.Do(new Cmd { t = "drop", from = new Loc { c = "equip", slot = "pack" } }), "sm") : null);
        }
        VisualElement Inv()
        {
            var me = app.Me; var p = me.p; var st = me.st ?? p.Derive(me.buffs); const float C = Grids.C; float w = C * 3.1f, w2 = C * 3.7f; var bags = p.Bags(); bool bar = app.InBar;
            var qr = Div("row"); for (int i = 0; i < Profile.QUICK_MAX; i++) { var id = p.quick[i]; qr.Add(grids.Quick(i, id, i < st.quick, id != null ? S20.Sim.Inv.Count(bags, o => o.id == id) : 0)); }
            var gear = Div("col", Div("row", grids.Slot("w1", w2, C * 2.1f), grids.Slot("w2", w, C * 2.1f)), Div("row", grids.Slot("armor", C * 2.7f, C * 3.2f), grids.Slot("pack", C * 2.5f, C * 3.2f), grids.Slot("knife", C * 1.32f, C * 3.2f)), H("Быстрые слоты", "h3"), qr,
                Div("sum", Row("Защита от пуль и ударов", $"{Math.Round(st.prot * 100)}%"), Row("Защита от аномалий", $"{Math.Round(st.anom * 100)}%"), Row("Заражение", st.seal ? "держит" : "не держит", st.seal ? "ok" : null), Row("Вес", $"{Num(st.weight)} из {Num(st.cap)} кг", st.over > 0 ? "bad" : null)), st.over > .25 ? T("Перегруз: спринт недоступен", "warn") : null); qr.style.marginTop = 6;
            VisualElement right; var c = me.open;
            if (bar) right = Div("col last", Div("row", H("Схрон", "h3"), T(Many(p.stash.items.Count, "предмет", "предмета", "предметов"), "small"), Btn("Разложить", SortStash, "sm end")), Scroll("stash", 800, grids.Grid("stash", p.stash)));
            else if (c != null) { bool hid = c.grid.items.Any(o => o.hid); right = Div("col last", Div("row", H(c.name, "h3"), T(hid ? "осматриваете…" : c.grid.items.Count > 0 ? "" : "пусто", "small")), Scroll("loot", 700, grids.Grid("loot", c.grid)), Div("row", Btn("Забрать всё", TakeAll, "red", c.grid.items.Any(o => !o.hid)), T("", "gap"), Key(In.Name(Bind.TakeAll)))); }
            else { right = Div("ground", Glyph("bag"), T("Чтобы бросить на землю, перетащите сюда или за край окна")); grids.Ground(right); }
            return Frame(bar ? "Схрон и снаряжение" : c != null ? "Обыск" : "Снаряжение", Div("cols", gear, Bags(), right), Key("Ctrl"), T("+ клик: переложить"), Key(In.Name(Bind.Rotate)), T("повернуть"), Key(In.QuickKeys()), T("в быстрый слот"), bar ? Purse() : null);
        }
        public static string Many(int n, string a, string b, string c) { int q = n % 100, k = n % 10; return n + " " + (q > 10 && q < 20 ? c : k == 1 ? a : k > 1 && k < 5 ? b : c); }
        public void SortStash() { var ord = Data.cats.Keys.ToList(); app.Do(new Cmd { t = "sort", order = P.stash.items.OrderBy(o => ord.IndexOf(o.d.cat)).ThenByDescending(o => o.W * o.H).ThenBy(o => o.id, StringComparer.Ordinal).Select(o => o.uid).ToList() }); app.sfx.Ui("move"); }
        public void TakeAll()
        {
            var c = app.Me.open; if (c == null) return;
            foreach (var it in c.grid.items.Where(o => !o.hid).OrderByDescending(S20.Sim.Inv.Value).ToList()) app.Do(new Cmd { t = "move", from = new Loc { c = "loot", uid = it.uid }, to = new Loc { c = "bags" } }, true);
            if (c.grid.items.Any(o => !o.hid)) app.Say("Остальное не помещается"); Draw();
        }

        /* ---------- Карта ---------- */
        VisualElement Map()
        {
            const float W = 860, m = 34; var r = app.Raid; float S = (float)r.map.size, k = (W - m * 2) / S; var sheet = Div("sheet"); var b = Img(app.hud.topo.tex, "base"); b.Put(m, m); b.style.width = b.style.height = W - m * 2; sheet.Add(b); int n = (int)Math.Ceiling(S / 40);
            void At(VisualElement e, float x, float y) { e.Put(x, y); sheet.Add(e); } for (int i = 0; i < n; i++) { float q = m + (i * 40 + 20) * k; if (q > W - m) break; foreach (float y in new[] { m / 2, W - m / 2 }) { At(H("АБВГДЕЖЗИКЛМНОП"[i] + "", "gn"), q, y); At(H(i + 1 + "", "gn"), y, q); } if (i > 0) { var v = Div("gl2"); v.style.width = 1; v.style.height = W - m * 2; At(v, m + i * 40 * k, m); var h = Div("gl2"); h.style.height = 1; h.style.width = W - m * 2; At(h, m, m + i * 40 * k); } }
            foreach (var s in r.map.sites) if (!s.small && s.name != null) { var d = Div("dot"); At(d, m + (float)s.x * k, m + (float)s.y * k); At(T(s.name, "nm site"), m + (float)s.x * k, m + (float)s.y * k + 15); }
            foreach (var a in r.map.areas) { float y = Mathf.Max(m + 20, m + (float)(a.y - a.r * (a.key == "village" ? 1.02 : .84)) * k - 26); At(H(Data.areas[a.key].name, "nm area"), m + (float)a.x * k, y); At(T(a.infected ? "заражено, вход в ОЗК или «Заре»" : Data.areas[a.key].desc, "nm desc" + (a.infected ? " inf" : "")), m + (float)a.x * k, y + 22); }
            if ((string)arg == "goto") DevMap(sheet, m, k); mapSigns = new Signs(sheet, 28); mapMe = new Pointer(TopoMap.ME, 46); sheet.Add(mapMe); MapTick();
            VisualElement Li(string g, string c, string t) => Div("li", g == "arrow" ? Div("ptr", new Pointer(c, 38)) : Sign(g, c, 28), T(t));
            return Frame((string)arg == "goto" ? "Щёлкните, куда перенестись" : "Карта", Div("cols", Div("col", sheet), Div("legend", H("Условные знаки", "h3"), Li("arrow", TopoMap.ME, "Вы"), app.Online ? Li("arrow", TopoMap.MATE, "Ваш отряд") : null, Li("window", r.exitsOpen ? "#2f6d4a" : "#6f6a60", r.exitsOpen ? "Окно, открыто" : "Окно, откроется позже"), Li("nopack", "#c0651d", "Только без рюкзака"), Li("noarmor", "#c0651d", "Только без брони"), Li("quest", "#b5341c", "Место наряда"), Li("probe", "#2b5f86", "Грузовой зонд"), T($"Погода: {WEATHER[r.map.weather]}.", "note"), r.map.infected != null ? T($"Заражена область: {Data.areas[r.map.infected].name}.", "note") : null, T(r.exitsOpen ? "Все Окна открыты." : "Окна без рюкзака и без брони открыты сразу. Остальные откроются через пять минут после начала рейда.", "note"))));
        }
        /// <summary>Двигает отметки на открытой карте.</summary>
        public void MapTick() { if (dirty && !grids.Busy) Draw(); grids.Tick(); CrewTick(); DevTick(); if (name != "map" || mapSigns == null) return; var me = app.Me; var r = app.Raid; if (r == null) return; const float m = 34; float k = (860 - m * 2) / (float)r.map.size; mapSigns.Begin(); foreach (var q in TopoMap.Marks(r)) mapSigns.Put(q.id, q.glyph, q.bg, m + (float)q.x * k, m + (float)q.y * k, 1, q.yaw); mapSigns.End(); mapMe.Put(m + (float)me.x * k, m + (float)me.y * k); mapMe.Turn((float)app.yaw); mapMe.BringToFront(); }

        /* ---------- Пауза, меню, итог ---------- */
        /// <summary>Памятка по управлению с теми клавишами, которые назначены сейчас.</summary>
        static VisualElement Controls()
        {
            VisualElement R(string t, params Bind[] b) => Div("kr", Div("ks", b.Select(q => Key(In.Name(q)))), T(t)); return Div(null, R("идти", Bind.Forward, Bind.Left, Bind.Back, Bind.Right), Div("kr", Div("ks", Key("Мышь")), T("смотреть")), R("огонь", Bind.Fire), R("смотреть в прицел", Bind.Aim), R("спринт, тратит силы", Bind.Sprint), R("прыжок, тратит силы", Bind.Jump), R("присесть", Bind.Crouch), R("выглянуть", Bind.LeanL, Bind.LeanR), R("осмотреться: голова поворачивается, оружие нет", Bind.Look), R("фонарь", Bind.Torch), R("включить и выключить ЛЦУ", Bind.Laser), R("перезарядка, удерживать: выбрать патроны", Bind.Reload), R("оружие и нож, с ножом бегают быстрее", Bind.Gun1, Bind.Gun2, Bind.Knife), R("быстрые слоты, над вещью в окне: положить в слот", Bind.Quick1, Bind.Quick2, Bind.Quick3), R("обыскать, взять, говорить, выйти через Окно", Bind.Use), R("вещи", Bind.Inv), R("карта", Bind.Map), R("ремесло", Bind.Skills), R("наряды и архив", Bind.Journal), R("пауза", Bind.Pause));
        }
        VisualElement Pause()
        {
            string ask = arg as string; bool raid = app.Raid != null, net = app.Online; var left = Div("col", Btn("Продолжить", app.CloseUi, "red big")); void A(VisualElement e, float m = 12) { e.style.marginTop = m; left.Add(e); }
            if (ask != null) { A(T("Вы погибнете: всё, что при вас, пропадёт. Уйти?", "note"), 16); A(Btn("Да, остаться в Периметре", app.ToBar, "red")); A(Btn("Нет", () => Open("pause"))); }
            else { A(Btn("Настройки", () => Open("settings"))); if (raid) A(Btn("Бросить рейд", () => Open("pause", "leave"))); A(Btn(net ? "Отключиться от сервера" : "В главное меню", app.ToMenu)); A(Btn("Выйти из игры", Application.Quit)); if (raid) A(T(net ? "Общий рейд на паузу не встаёт. Если отключиться, тело останется на месте, и его могут убить. Вернуться в рейд можно под тем же ником." : "Если выйти, рейд остановится. Вернуться в него можно будет из главного меню.", "note")); }
            left.style.width = 300; return Div("win", Div("head", Plate(net ? "Меню" : "Пауза")), Div("cols", left, Div("col last", H("Управление", "h3"), Controls())));
        }
        VisualElement Summary(Summary s)
        {
            bool ok = s.result == "out"; var e = Div("win summary" + (ok ? "" : " dead"), Plate(ok ? "Вы вышли" : "Вы остались в Периметре"), T(ok ? $"{s.exit}. Всё, что вынесли, при вас." : $"Причина: {s.by}. Снаряжение и добыча пропали. Утром вы проснулись у гермодвери бара.", "lead"));
            var sum = Div("sum", Row("Время", Clock(s.time)), Row("Убито", s.kills + ""), Row(!ok ? "Потеряно на" : s.gain < 0 ? "Убыток" : "Прибыток", (ok && s.gain > 0 ? "+" : "") + Money(Math.Abs(s.gain)))); if (s.notes > 0) sum.Add(Row("Записок в архив", s.notes + "")); e.Add(sum);
            e.Add(Div("btns", Btn("В бар", app.ToBar, "red big"))); return e;
        }
        /// <summary>Набирают текст. Буквы в это время не считаются назначенными клавишами.</summary>
        public bool Typing => root.panel?.focusController.focusedElement is VisualElement e && (e is TextField || e.GetFirstAncestorOfType<TextField>() != null);
        /// <summary>Поле ввода с подписью. Набранное запоминается сразу, поэтому перерисовка окна его не стирает.</summary>
        static VisualElement Field(string label, string value, int max, string cls, Action<string> set)
        {
            var f = new TextField { value = value ?? "", maxLength = max, isDelayed = false }; f.RegisterValueChangedCallback(e => set(e.newValue)); f.RegisterCallback<PointerUpEvent>(e => e.StopPropagation()); return Div(("field " + cls).Trim(), T(label), f);
        }
        VisualElement Menu(string view)
        {
            if (view == null)
            {
                var m = Div("start", Div("title", Div("a", H("Свердловск")), Div("b", H("20"))), T("В 1979 году город-дублёр повторил чужую аварию. С тех пор он повторяет её каждую ночь, в 4:12, и каждый раз немного ошибается.", "lead sh"));
                m.Add(Div("fields", Field("Ник", app.set.nick, S20.Sim.Net.Net.NICK_MAX, "nick", v => app.set.nick = v), Field("Адрес сервера", app.set.host, 80, "host", v => app.set.host = v))); m.Add(app.netWhy != null ? T(app.netWhy, "warn wide") : T("Адрес компьютера, на котором запущен сервер. Если это ваш компьютер, то 127.0.0.1.", "note"));
                m.Add(Btn("Подключиться", () => app.Connect(app.set.nick, app.set.host), "red big")); m.Add(Btn(app.Broken != null ? "Одиночная игра, рейд прерван" : "Одиночная игра", () => Open("menu", "solo"))); m.Add(Btn("Настройки", () => Open("settings"))); m.Add(Btn("Управление", () => { tabSet = "keys"; Open("settings"); })); m.Add(Btn("Выйти из игры", Application.Quit)); return m;
            }
            var e = Div("start", Div("title", Div("a", H("Свердловск")), Div("b", H("20")))); bool save = app.HasSave;
            var cut = app.Broken; if (view == "drop" && cut != null) { e.Add(H("Отказаться от рейда?", "h2 sh")); e.Add(T("Вы погибнете: снаряжение и добыча пропадут. Очнётесь в баре без вещей. Схрон, деньги и узлы ремесла останутся.", "lead sh")); e.Add(Btn("Отказаться и умереть", app.Abandon, "red big")); e.Add(Btn("Назад", () => Open("menu", "solo"))); return e; }
            if (view == "new") { e.Add(H("Начать заново?", "h2 sh")); e.Add(T(cut != null ? "Схрон, деньги, открытые узлы и прерванный рейд сотрутся." : "Схрон, деньги и открытые узлы сотрутся.", "lead sh")); e.Add(Btn("Стереть и начать", () => app.Play(true), "red big")); e.Add(Btn("Назад", () => Open("menu", "solo"))); return e; }
            if (cut != null)
            {
                e.Add(H("Рейд прерван", "h2 sh")); e.Add(T($"Прошло {Clock(cut.t)} из {Clock(RaidRoom.RAID_TIME)}, здоровье {Math.Ceiling(cut.hp)}." + (cut.area != null ? $" Место: {Data.areas[cut.area].name}." : "") + (cut.kills > 0 ? $" Убито: {cut.kills}." : ""), "lead sh"));
                e.Add(Btn("Вернуться в рейд", app.Resume, "red big")); e.Add(Btn("Отказаться и умереть", () => Open("menu", "drop")));
            }
            else { e.Add(H("Одиночная игра", "h2 sh")); e.Add(T("Идёт на этом компьютере, сервер не нужен. Схрон и деньги у неё свои.", "lead sh")); e.Add(Btn(save ? "Продолжить" : "Начать", () => app.Play(), "red big")); }
            if (save) e.Add(Btn("Новая игра", () => Open("menu", "new"))); e.Add(Btn("Назад", () => Open("menu"))); return e;
        }
    }
}