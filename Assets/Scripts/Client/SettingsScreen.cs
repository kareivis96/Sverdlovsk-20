// Окно настроек: игра, видео, звук, управление. Всё применяется сразу, кроме режима окна и разрешения.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;

namespace S20.Client
{
    public sealed partial class Screens
    {
        string tabSet = "game"; (Bind b, int i)? capture; float capT = -9; bool reset;
        static readonly (string t, FullScreenMode m)[] MODES = { ("На весь экран, без рамки", FullScreenMode.FullScreenWindow), ("Полноэкранный", FullScreenMode.ExclusiveFullScreen), ("В окне", FullScreenMode.Windowed) }; int mode = -1, res; List<(int w, int h)> sizes;

        VisualElement Options()
        {
            void Go(string t) { tabSet = t; capture = null; reset = false; mode = -1; Draw(); } var x = Tap(Div("x", H("×")), app.CloseUi);
            var body = tabSet == "game" ? SetGame() : tabSet == "video" ? SetVideo() : tabSet == "sound" ? SetSound() : tabSet == "mouse" ? SetMouse() : tabSet == "cross" ? SetCross() : SetKeys(); var w = Div("win options", Div("head", Plate("Настройки"), Div("help"), Tabs(("Игра", tabSet == "game", () => Go("game")), ("Видео", tabSet == "video", () => Go("video")), ("Звук", tabSet == "sound", () => Go("sound")), ("Управление", tabSet == "keys", () => Go("keys")), ("Мышь", tabSet == "mouse", () => Go("mouse")), ("Перекрестие", tabSet == "cross", () => Go("cross"))), x), body, Div("row foot-s", Btn("Назад", Back))); return w;
        }

        /* ---------- Элементы ---------- */
        VisualElement Slide(string t, float a, float b, Func<float> get, Action<float> set, Func<float, string> show, float step = .05f, string hint = null)
        {
            var kn = Div("kn"); var val = H("", "val"); var s = new VisualElement().Cls("sl").Add(Div("rail"), kn); void Show() { kn.style.left = Length.Percent((get() - a) / (b - a) * 100); val.text = show(get()); } Show();
            void To(Vector2 p) { float v = Mathf.Lerp(a, b, Mathf.Clamp01((p.x - s.worldBound.x) / s.worldBound.width)); v = Mathf.Clamp(Mathf.Round(v / step) * step, a, b); if (Mathf.Approximately(v, get())) return; set(v); app.Apply(); Show(); }
            s.RegisterCallback<PointerDownEvent>(e => { s.CapturePointer(e.pointerId); To(e.position); }); s.RegisterCallback<PointerMoveEvent>(e => { if (s.HasPointerCapture(e.pointerId)) To(e.position); }); s.RegisterCallback<PointerUpEvent>(e => s.ReleasePointer(e.pointerId)); return Div("opt", Div("tx", T(t), hint != null ? T(hint, "note") : null), Div("ctl", s, val));
        }
        VisualElement Check(string t, Func<bool> get, Action<bool> set, string hint = null) { var ck = Div("ck", get() ? Glyph("check") : null); return Tap(Div("opt", Div("tx", T(t), hint != null ? T(hint, "note") : null), Div("ctl", ck)), () => { set(!get()); app.Apply(); Draw(); }); }
        VisualElement Choose(string t, string[] list, int at, Action<int> set, string hint = null) { void By(int k) { set((at + k + list.Length) % list.Length); Draw(); } return Div("opt", Div("tx", T(t), hint != null ? T(hint, "note") : null), Div("ctl", Tap(Div("ar", H("‹")), () => By(-1)), H(at >= 0 && at < list.Length ? list[at] : "", "pick"), Tap(Div("ar", H("›")), () => By(1)))); }
        static string Pct(float v) => Mathf.RoundToInt(v * 100) + "%";

        /* ---------- Разделы ---------- */
        VisualElement SetGame()
        {
            var s = app.set; return Div("opts", Check("Тряска камеры", () => s.shake, v => s.shake = v, "От выстрелов, попаданий и прыжков."), Slide("Покачивание при ходьбе", 0, 1, () => s.bob, v => s.bob = v, Pct), Check("Луч ЛЦУ на своём оружии", () => s.laser, v => s.laser = v, $"Показывает, куда смотрит ствол от бедра. В рейде переключается клавишей {In.Name(Bind.Laser)}."), Check("Отметка попадания", () => s.hitmark, v => s.hitmark = v, "Белая в тело, оранжевая в голову, красная при убийстве."), Check("Числа урона", () => s.dmg, v => s.dmg = v), Check("Полоски здоровья врагов", () => s.names, v => s.names = v, "Полоска видна у того, в кого попали или на кого вы смотрите."),
                Choose("Миникарта", new[] { "вращается с вами", "север сверху" }, s.north ? 1 : 0, i => { s.north = i == 1; app.Apply(); }), Slide("Размер интерфейса", .7f, 1.2f, () => s.ui, v => s.ui = v, Pct), Check("Показывать кадры в секунду", () => s.fps, v => s.fps = v));
        }
        VisualElement SetVideo()
        {
            var s = app.set; if (mode < 0)
            {
                mode = Math.Max(0, Array.FindIndex(MODES, q => q.m == Screen.fullScreenMode)); sizes = Screen.resolutions.Select(r => (r.width, r.height)).Where(r => r.width >= 1024).Distinct().OrderBy(r => r.width).ThenBy(r => r.height).ToList(); var now = (Screen.width, Screen.height); if (!sizes.Contains(now)) sizes.Add(now); res = sizes.IndexOf(now);
            }
            int[] limits = { 0, 60, 90, 120, 144, 165, 240 }, aa = { 1, 2, 4 }; bool same = MODES[mode].m == Screen.fullScreenMode && sizes[res] == (Screen.width, Screen.height); var apply = Btn("Применить режим и разрешение", () => { var r = sizes[res]; Screen.SetResolution(r.w, r.h, MODES[mode].m); app.StartCoroutine(Later()); }, "red sm", !same);
            return Div("opts", Choose("Режим окна", MODES.Select(q => q.t).ToArray(), mode, i => mode = i), Choose("Разрешение", sizes.Select(q => $"{q.w} × {q.h}").ToArray(), res, i => res = i), Div("opt", Div("tx"), Div("ctl", apply)),
                Check("Вертикальная синхронизация", () => s.vsync, v => s.vsync = v), s.vsync ? null : Choose("Предел кадров в секунду", limits.Select(q => q == 0 ? "без предела" : q + "").ToArray(), Math.Max(0, Array.IndexOf(limits, s.limit)), i => { s.limit = limits[i]; app.Apply(); }),
                Slide("Угол обзора", 70, 110, () => s.fov, v => s.fov = v, v => Mathf.RoundToInt(v) + "°", 1, "По горизонтали, для экрана 16:9."), Slide("Дальность травы", 0, 70, () => s.grass, v => s.grass = v, v => v < 1 ? "нет" : Mathf.RoundToInt(v) + " м", 7, "Сильнее всего влияет на скорость в лесу."), Check("Подробная листва", () => s.leaves, v => s.leaves = v, "Без неё кроны гладкие, зато кадров в лесу больше."), Slide("Масштаб картинки", .5f, 1, () => s.scale, v => s.scale = v, Pct, .05f, "Меньше: быстрее, но мыльнее."), Choose("Тени", new[] { "выключены", "только солнце", "все источники" }, s.shadows, i => { s.shadows = i; app.Apply(); }), Choose("Сглаживание краёв", new[] { "только SMAA", "SMAA и MSAA 2×", "SMAA и MSAA 4×" }, Math.Max(0, Array.IndexOf(aa, s.msaa)), i => { s.msaa = aa[i]; app.Apply(); }),
                Check("Затенение в углах", () => s.ao, v => s.ao = v), Slide("Яркость", -1, 1, () => s.bright, v => s.bright = v, v => (v > 0 ? "+" : v < 0 ? "−" : "") + Mathf.RoundToInt(Mathf.Abs(v) * 100), .1f));
        }
        System.Collections.IEnumerator Later() { yield return null; yield return null; yield return null; mode = -1; if (name == "settings") Draw(); }
        VisualElement SetSound()
        {
            var s = app.set; return Div("opts", Slide("Общая громкость", 0, 1, () => s.vol, v => s.vol = v, Pct), Slide("Выстрелы, шаги, голоса", 0, 1, () => s.fx, v => s.fx = v, Pct), Slide("Фон", 0, 1, () => s.amb, v => s.amb = v, Pct, .05f, "Ветер, дождь, гул ламп и приёмник в баре."), Slide("Интерфейс", 0, 1, () => s.uiv, v => s.uiv = v, Pct));
        }
        VisualElement SetKeys()
        {
            var s = app.set; VisualElement Cell(Bind b, int i) { bool on = capture == (b, i); var k = s.keys[b][i]; return Tap(Div("kb" + (on ? " on" : "") + (k == KeyCode.None ? " none" : ""), H(on ? "нажмите…" : In.Name(k))), () => { if (Time.unscaledTime - capT < .25f) return; capture = (b, i); Draw(); }); }
            VisualElement Group(int g) { var e = Div(null, H(Settings.GROUPS[g].title, "h3")); foreach (var (b, n) in Settings.GROUPS[g].list) e.Add(Div("krow", T(n, "nm"), Cell(b, 0), Cell(b, 1))); return e; }
            var l = Div("col keycol", Group(0), Group(2)); var r = Div("col last keycol", Group(1), Group(3)); l[1].style.marginTop = r[1].style.marginTop = 14;
            return Div("opts wide", T(capture != null ? "Нажмите клавишу или кнопку мыши. Esc отменяет, Delete снимает назначение." : "Щёлкните по клавише, чтобы сменить её. Вторая колонка запасная. Если клавиша занята, действия поменяются местами.", "note wide keyhint"), Div("cols", l, r),
                reset ? Div("row foot-k", T("Вернуть клавиши по умолчанию?"), T("", "gap"), Btn("Да", () => { s.ResetKeys(); reset = false; app.Apply(); Draw(); }, "red sm"), T("", "gap"), Btn("Нет", () => { reset = false; Draw(); }, "sm")) : Div("row foot-k", Btn("Вернуть клавиши по умолчанию", () => { reset = true; Draw(); }, "sm")));
        }
        VisualElement SetMouse()
        {
            var s = app.set; string[] how = { "удерживать", "нажать ещё раз" }; VisualElement Way(string t, bool now, Action<bool> set, string hint = null) => Choose(t, how, now ? 1 : 0, i => { set(i == 1); app.Apply(); }, hint);
            return Div("opts", Slide("Чувствительность", .1f, 4, () => s.sens, v => s.sens = v, v => Num(v, 2)), Slide("В прицеле", .2f, 2, () => s.sensAds, v => s.sensAds = v, v => Num(v, 2), .05f, "Мышь и так замедляется вместе с увеличением. Здесь можно добавить или убавить."), Slide("По вертикали", .3f, 1.5f, () => s.sensY, v => s.sensY = v, v => Num(v, 2)), Check("Перевернуть вертикаль", () => s.invY, v => s.invY = v, "Мышь от себя опускает взгляд."),
                Way("Прицел", s.togAim, v => s.togAim = v), Way("Присед", s.togCrouch, v => s.togCrouch = v), Way("Спринт", s.togSprint, v => s.togSprint = v), Way("Выглядывание", s.togLean, v => s.togLean = v));
        }
        /// <summary>Перекрестие собирается из деталей, образец меняется сразу.</summary>
        VisualElement SetCross()
        {
            var s = app.set; string Px(float v) => Num(v, 1); var look = Div("cr-look", Div("cr-a", new Crosshair(s)), Div("cr-b", new Crosshair(s)), Div("cr-c", new Crosshair(s))); void On() => look.Query<Crosshair>().ForEach(c => c.Redraw()); Action<float> F(Action<float> f) => v => { f(v); On(); };
            var sw = Div("cr-sw"); foreach (int c in Crosshair.COLORS) { int k = c; var e = Div("cr-c1" + (s.crossColor == c ? " on" : "")); e.style.backgroundColor = V3.Hex(c); sw.Add(Tap(e, () => { s.crossColor = k; app.Apply(); Draw(); })); }
            VisualElement Rgb(string t, int sh) => Slide(t, 0, 255, () => (s.crossColor >> sh) & 255, F(v => s.crossColor = s.crossColor & ~(255 << sh) | Mathf.RoundToInt(v) << sh), v => Mathf.RoundToInt(v) + "", 5);
            var l = Div("col cr-l", look, sw, Rgb("Красный", 16), Rgb("Зелёный", 8), Rgb("Синий", 0), Slide("Непрозрачность", .1f, 1, () => s.crossA, F(v => s.crossA = v), Pct));
            var r = Div("col last cr-r", Choose("Вид", Crosshair.SHAPES, s.cross, i => { s.cross = i; app.Apply(); }), Slide("Длина линий", 0, 30, () => s.crossLen, F(v => s.crossLen = v), Px, 1), Slide("Толщина", 1, 8, () => s.crossW, F(v => s.crossW = v), Px, .5f), Slide("Просвет в середине", 0, 24, () => s.crossGap, F(v => s.crossGap = v), Px, 1), Slide("Точка в середине", 0, 10, () => s.crossDot, F(v => s.crossDot = v), v => v < .5f ? "нет" : Px(v), 1), Slide("Тёмная обводка", 0, 3, () => s.crossLine, F(v => s.crossLine = v), v => v < .25f ? "нет" : Px(v), .5f),
                Check("Расходится от разброса", () => s.crossDyn, v => s.crossDyn = v, "Линии показывают, куда может уйти пуля."), Check("Оставлять в прицеле", () => s.crossAds, v => s.crossAds = v), Div("opt", Div("tx"), Div("ctl", Btn("Вернуть исходное", () => { s.ResetCross(); app.Apply(); Draw(); }, "sm")))); return Div("opts wide cr", Div("cols", l, r));
        }
        /// <summary>Окно ждёт новую клавишу: забирает первое нажатие. true, если кадр занят этим.</summary>
        public bool Capture()
        {
            if (capture == null) { if (name == "settings" && In.MouseHeld && Time.unscaledTime - capT < .25f) capT = Time.unscaledTime; return false; }
            var k = In.Any(); if (k == KeyCode.None) return true; var (b, i) = capture.Value; capture = null; capT = Time.unscaledTime; if (k == KeyCode.Escape) { Draw(); return true; }
            if (k == KeyCode.Delete) { if (b == Bind.Pause || app.set.keys[b][1 - i] == KeyCode.None && (b == Bind.Fire || b == Bind.Use)) app.Say("Хотя бы одна клавиша здесь нужна"); else app.set.Assign(b, i, KeyCode.None); }
            else { var o = app.set.Assign(b, i, k); app.sfx.Ui("tap"); if (o != null) app.Say($"«{Settings.NameOf(o.Value)}» теперь: {In.Name(o.Value)}", false); }
            app.Apply(); Draw(); return true;
        }
    }
}