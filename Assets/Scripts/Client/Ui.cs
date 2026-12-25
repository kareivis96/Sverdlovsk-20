// Кирпичики интерфейса: надписи, знаки, клавиши, таблички, кнопки и карточка предмета.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace S20.Client
{
    public static class Ui
    {
        public static FontAsset body, head;
        static readonly Dictionary<string, Texture2D> tex = new Dictionary<string, Texture2D>(); internal static readonly NumberFormatInfo RU = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00a0" };
        static FontAsset Font(params (string f, string s)[] list) { foreach (var (f, s) in list) { var a = FontAsset.CreateFontAsset(f, s, 72); if (a) { a.name = f + " " + s; Debug.Log("S20: шрифт " + a.name); return a; } } return null; }
        /// <summary>Узкое полужирное начертание Bahnschrift: в файле оно лежит четырнадцатым вариантом, по имени его Unity не находит.</summary>
        const string ALL = " −‹›&'!\"%()+,-./0123456789:;?×–—«»…№₽°абвгдежзийклмнопрстуфхцчшщъыьэюяёАБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯЁABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        static FontAsset Condensed()
        {
            try { var f = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "bahnschrift.ttf"); if (!System.IO.File.Exists(f)) return null; var a = FontAsset.CreateFontAsset(f, 14 << 16, 72, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024); if (!a) return null; bool all = a.TryAddCharacters(ALL, out string miss); Debug.Log($"S20: шрифт {a.faceInfo.familyName} {a.faceInfo.styleName}, букв {a.characterTable.Count}, не нашлось {miss?.Length ?? 0}"); if (!all && a.characterTable.Count < 100) return null; a.name = "Bahnschrift SemiBold Condensed"; return a; }
            catch (Exception e) { Debug.Log("S20: узкий шрифт не открылся: " + e.Message); return null; }
        }
        public static void Fonts()
        {
            if (body) return; head = Condensed(); body = Font(("Segoe UI", "Regular"), ("Tahoma", "Regular"), ("Arial", "Regular")); if (!head) head = Font(("Bahnschrift", "SemiBold Condensed"), ("Bahnschrift", "Bold Condensed"), ("Bahnschrift", "Condensed"), ("Bahnschrift", "Regular"), ("Arial Narrow", "Bold"), ("Franklin Gothic Medium", "Regular"));
        }
        static Texture2D Load(string path) { if (!tex.TryGetValue(path, out var t)) tex[path] = t = Resources.Load<Texture2D>(path); return t; }
        public static Texture2D Icon(string id) => Load("Icons/" + id); /// <summary>Отличает предмет от такого же с другими обвесами.</summary>
        public static string Sig(Item it) => it == null ? "" : it.mods == null ? it.id : it.id + "+" + string.Join("+", it.mods);
        public static Texture2D Icon(Item it) => it.mods != null ? GunIcons.Get(it.d, it.mods) : Icon(it.id); public static Texture2D Portrait(string id) => Load("Portraits/" + id);

        /* ---------- Разметка ---------- */
        public static T Cls<T>(this T e, string cls) where T : VisualElement { if (cls != null) foreach (var c in cls.Split(' ')) if (c.Length > 0) e.AddToClassList(c); return e; }
        public static T Add<T>(this T e, params VisualElement[] kids) where T : VisualElement { foreach (var k in kids) if (k != null) e.hierarchy.Add(k); return e; }
        public static VisualElement Div(string cls, params VisualElement[] kids) => new VisualElement { pickingMode = PickingMode.Ignore }.Cls(cls).Add(kids);
        public static VisualElement Div(string cls, IEnumerable<VisualElement> kids) => Div(cls, kids.ToArray());
        /// <summary>Обычный текст.</summary>
        public static Label T(string text, string cls = null) { var l = new Label(text) { pickingMode = PickingMode.Ignore }; l.enableRichText = false; return l.Cls(cls); }
        /// <summary>Текст узким плакатным шрифтом. Генератор обычный: «продвинутый» не умеет брать начертание из середины файла шрифта.</summary>
        public static Label H(string text, string cls = null) { var l = T(text, cls); l.style.unityTextGenerator = TextGeneratorType.Standard; if (head) l.style.unityFontDefinition = new StyleFontDefinition(head); return l; }
        public static VisualElement Img(Texture2D t, string cls) { var e = Div(cls); e.style.backgroundImage = new StyleBackground(t); return e; }
        public static VisualElement Glyph(string k, string color = null, string cls = null) { var e = Img(Load("Glyphs/" + k) ?? Load("Glyphs/note"), "gl"); if (color != null) e.style.unityBackgroundImageTintColor = V3.Hex(color); return e.Cls(cls); }
        public static VisualElement Key(string k) => Div("key", H(k));
        public static VisualElement Plate(string text) => Div("plate", Div("scr"), H(text), Div("scr"));
        public static VisualElement Btn(string text, Action fn, string cls = null, bool on = true) { var e = Div("btn", H(text)).Cls(cls); e.pickingMode = PickingMode.Position; if (on) e.RegisterCallback<PointerUpEvent>(ev => { if (ev.button == 0) { ev.StopPropagation(); fn(); } }); else e.AddToClassList("off"); return e; }
        public static VisualElement Sign(string k, string bg, float s) { var e = Div("sign", Glyph(k)); e.style.width = e.style.height = s; e.style.backgroundColor = V3.Hex(bg); return e; }
        public static void Show(this VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        public static void Pct(this VisualElement e, double k) => e.style.width = Length.Percent(Mathf.Clamp((float)k * 100, 0, 100));
        public static void Put(this VisualElement e, float x, float y) { e.style.left = x; e.style.top = y; }
        public static Color Tier(int t) => V3.Hex(Data.tiers[t].hex);

        /* ---------- Числа ---------- */
        public static string Money(double n) => Math.Round(n).ToString("#,0", RU) + "\u00a0₽";
        public static string Num(double n, int d = 1) => Math.Round(n, d).ToString("0." + new string('#', d), RU);
        public static string Clock(double s) { int q = Math.Max(0, (int)Math.Ceiling(s)); return $"{q / 60}:{q % 60:00}"; }
        static string Pc(double v) => Math.Round(v * 100) + "%"; static string Sg(double v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Round(Math.Abs(v) * 100) + "%";
        static readonly Dictionary<string, (string t, bool pc)> BUFF = new Dictionary<string, (string, bool)> { ["speed"] = ("Скорость", true), ["stam"] = ("Восстановление сил", true), ["prot"] = ("Защита от пуль и ударов", true), ["anom"] = ("Защита от аномалий", true), ["aim"] = ("Кучность", true), ["regen"] = ("Здоровье в секунду", false), ["carry"] = ("Грузоподъёмность, кг", false) };
        public static IEnumerable<string> BuffText(Dictionary<string, double> b) => b.Select(e => $"{BUFF[e.Key].t} {(e.Value > 0 ? "+" : "−")}{(BUFF[e.Key].pc ? Math.Round(Math.Abs(e.Value) * 100) + "%" : Num(Math.Abs(e.Value)))}");

        /* ---------- Карточка предмета ---------- */
        /// <summary>Строки характеристик: подпись, значение, число для сравнения, знак (1, если больше лучше; −1, если меньше лучше; 0 без сравнения).</summary>
        internal static List<(string k, string v, double n, int s)> Stats(ItemDef d)
        {
            var o = new List<(string, string, double, int)>(); void A(string k, string v, double n = 0, int s = 0) => o.Add((k, v, n, s));
            switch (d.cat)
            {
                case "weapon": A("Урон", d.pellets > 1 ? $"{Num(d.dmg)} × {d.pellets}" : Num(d.dmg), d.dmg * Math.Max(1, d.pellets), 1); A("Выстрелов в минуту", Num(d.rpm), d.rpm, 1); A("Магазин", d.mag + "", d.mag, 1); A("Перезарядка, с", Num(d.reload), d.reload, -1); A("Разброс", Num(d.spread * 57.3, 2) + "°", d.spread, -1); A("Отдача", Num(d.recoil, 2) + "°", d.recoil, -1); A("Прицеливание, с", Num(d.ads, 2), d.ads, -1); A("Доставание, с", Num(d.draw, 2), d.draw, -1); if (d.aim < 1) A("Разброс в прицеле", Sg(d.aim - 1), d.aim, -1); if (d.zoom > 0) A("Кратность", Num(d.zoom) + "×"); A("Дальность, м", Num(d.range), d.range, 1); A("Слышно на, м", Num(d.noise), d.noise, -1); A("Калибр", Data.calibers[d.cal]); break;
                case "armor": A("Защита от пуль и ударов", Pc(d.prot), d.prot, 1); A("Защита от аномалий", Pc(d.anom), d.anom, 1); A("Заражение", d.seal ? "держит" : "пропускает", d.seal ? 1 : 0, 1); A("Быстрые слоты", d.quick + "", d.quick, 1); A("Скорость", Sg(d.speed), d.speed, 1); if (d.carry > 0) A("Грузоподъёмность, кг", "+" + Num(d.carry), d.carry, 1); break;
                case "pack": A("Клетки", $"{d.gw} × {d.gh}", d.gw * d.gh, 1); A("Грузоподъёмность, кг", "+" + Num(d.carry), d.carry, 1); A("Пустой сворачивается в", "1 × 2"); break;
                case "knife": A("Урон", Num(d.dmg), d.dmg, 1); A("Скорость бега", Sg(d.move), d.move, 1); break;
                case "ammo": A("Пробитие брони", Pc(d.pen)); A("Урон", Sg(d.dmgMul - 1)); break;
                case "med": A("Лечит", $"{Num(d.heal)} за {Num(d.dur)} с"); A("Применение, с", Num(d.use)); break;
                case "mod": foreach (var f in Effects(d)) A(f.k, f.v, 0, f.good ? 2 : -2); break;
                case "food": foreach (var t in BuffText(d.buff)) A(t, ""); A("Действует", Clock(d.dur)); break;
            }
            return o;
        }
        static readonly (string k, string t)[] FX = { ("noise", "Громкость выстрела"), ("spread", "Разброс"), ("recoil", "Отдача"), ("ads", "Время прицеливания"), ("draw", "Время доставания"), ("reload", "Время перезарядки"), ("aim", "Разброс в прицеле") };
        /// <summary>Что меняет обвес. good: в пользу стрелка.</summary>
        internal static IEnumerable<(string k, string v, bool good)> Effects(ItemDef m)
        {
            if (m.fx.TryGetValue("zoom", out double z)) yield return ("Кратность", Num(z) + "×", true); if (m.fx.TryGetValue("cap", out double c)) yield return ("Патронов в магазине", "+" + Num(c), true); foreach (var (k, t) in FX) if (m.fx.TryGetValue(k, out double v)) yield return (t, Sg(v), v < 0);
        }
        public static VisualElement Card(Item it, Item cmp = null, string extra = null, string price = null)
        {
            var d = it.d; var T0 = Data.tiers[d.tier]; bool vs = cmp != null && Sig(cmp) != Sig(it) && cmp.d.cat == d.cat; var other = vs ? Stats(cmp.gun) : null; var tier = T(T0.name, "tier"); tier.style.color = V3.Hex(T0.hex);
            var e = Div("card", Div("r", H(d.name, "nm"), tier), T((d.cat == "mod" ? Data.classes[d.slot == "mag" ? "magazine" : d.slot] : d.cls != null && d.cls != "pack" ? Data.classes[d.cls] : Data.cats[d.cat]) + (d.grade != null ? ", " + d.grade : ""), "c")); e.style.borderTopColor = V3.Hex(T0.hex);
            foreach (var (k, v, n, s) in Stats(it.gun)) { double df = 0; if (Math.Abs(s) > 1) { e.Add(Div("r", T(k), T(v, s > 0 ? "v good" : "v worse"))); continue; } if (vs && s != 0) { int i = other.FindIndex(q => q.k == k); if (i >= 0) df = (n - other[i].n) * s; } e.Add(Div("r", T(k), T(v + (df > 1e-9 ? " ▲" : df < -1e-9 ? " ▼" : ""), "v" + (df > 1e-9 ? " good" : df < -1e-9 ? " worse" : "")))); }
            if (d.cat == "weapon") e.Add(T(it.mag > 0 && it.magId != null ? $"В магазине {it.mag}: {Data.items[it.magId].name}" : "Магазин пуст", "mg")); if (d.cat == "mod") e.Add(T("Ставится на " + string.Join(", ", d.fits.Select(c => Data.classes[c].ToLower())), "mg wrap")); if (d.cat == "weapon") { if (it.mods != null) for (int i = 0; i < it.mods.Length; i++) { if (it.mods[i] == null) continue; var m = Data.items[it.mods[i]]; var l = T(m.name, "v part"); l.style.color = Tier(m.tier); e.Add(Div("r", T(Mods.NAMES[i]), l)); } else e.Add(T(Mods.Any(d) ? "Крепления: " + string.Join(", ", Mods.SLOTS.Select((s, i) => (s, i)).Where(q => Mods.Has(d, q.s)).Select(q => Mods.NAMES[q.i].ToLower())) : "Обвесы не ставятся", "mg")); } if (!string.IsNullOrEmpty(d.desc)) e.Add(T(d.desc, "desc"));
            e.Add(Div("f", T(Num(d.weight * it.n, 2) + " кг"), T(price ?? (d.price > 0 ? Money(d.price * it.n) : "не продаётся")))); if (extra != null) e.Add(T(extra, "warn")); if (vs) e.Add(T("Сравнение с надетым: " + cmp.d.name, "mg")); return e;
        }
    }
}
