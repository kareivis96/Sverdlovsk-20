// Меню разработчика: послабления игрока, выдача вещей, враги, время, погода и перенос по карте.
// Все команды выполняют правила (Sim/Dev.cs), здесь только кнопки и строка состояния.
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
        string devTab = "me", devCat = "weapon", devSeed = ""; int devLvl; Label devCount;
        static readonly (string k, string name)[] SKIES = { ("overcast", "пасмурно"), ("fog", "туман"), ("rain", "дождь"), ("sunset", "закат"), ("night", "ночь") };
        bool DevOn => app.net == null || app.net.dev;
        void Dev(string a, int i = 0, string id = null, int tier = 0, string say = null) => app.Ask(new Cmd { t = "dev", a = a, i = i, id = id, tier = tier }, r => { if (!r.ok) return; app.sfx.Ui("move"); if (say != null) app.Say(say, false); if (name == "dev") Draw(); });

        VisualElement DevMenu()
        {
            devCount = null; void Go(string t) { devTab = t; Draw(); } var x = Tap(Div("x", H("×")), app.CloseUi); if (!DevOn) devTab = "me";
            VisualElement body = devTab == "items" ? DevItems() : devTab == "foes" ? DevFoes() : devTab == "raid" ? DevRaid() : DevMe();
            return Div("win options dev", Div("head", Plate("Меню разработчика"), Div("help"), DevOn ? Tabs(("Игрок", devTab == "me", () => Go("me")), ("Вещи", devTab == "items", () => Go("items")), ("Враги", devTab == "foes", () => Go("foes")), ("Рейд", devTab == "raid", () => Go("raid"))) : null, x), body);
        }
        static VisualElement DevRow(string t, string hint, params VisualElement[] ctl) => Div("opt", Div("tx", T(t), hint != null ? T(hint, "note") : null), Div("ctl", ctl));
        VisualElement DevMe()
        {
            var me = app.Me; var e = Div("opts"); void Flip(string t, Cheat c, string hint) { bool on = (me.cheat & c) != 0; e.Add(Tap(DevRow(t, hint, Div("ck", on ? Glyph("check") : null)), () => Dev("cheat", (int)(me.cheat ^ c)))); }
            if (!DevOn) e.Add(T("На этом сервере команды разработчика выключены. Их включает ключ --dev или переменная S20_DEV=1 при запуске сервера.", "note wide"));
            else
            {
                Flip("Неуязвимость", Cheat.God, "Урон не проходит. В конце рейда Повтор всё равно убивает."); Flip("Бесконечные патроны", Cheat.Ammo, "Магазин не пустеет, пустое оружие заряжается само."); Flip("Бесконечные силы", Cheat.Stamina, null); Flip("Враги не замечают", Cheat.Ghost, "Не видят, не слышат и не отвечают на выстрелы.");
                e.Add(DevRow("Здоровье и силы", null, Btn("Восстановить", () => Dev("heal"), "sm")));
                e.Add(DevRow("Деньги", "Сейчас " + Money(P.money), Btn("Обнулить", () => Dev("money", -1000000000), "sm"), Btn("+10 000", () => Dev("money", 10000), "sm"), Btn("+100 000", () => Dev("money", 100000), "sm")));
                e.Add(DevRow("Ремесло", "Все узлы, верстак последнего уровня, полная энергия.", Btn("Открыть всё", () => Dev("craft", say: "Ремесло открыто"), "sm")));
            }
            e.Add(Check("Строка состояния", () => app.set.devLine, v => app.set.devLine = v, "Кадры, координаты, номер карты, враги, связь с сервером. Видна в игре слева.")); return e;
        }
        VisualElement DevItems()
        {
            VisualElement Chip(bool on, string text, Action f, int tier = 0) { var q = Tap(Div("chip" + (on ? " on" : ""), H(text)), () => { f(); scrolls.Remove("dev"); Draw(); }); if (tier > 0) q.style.borderBottomColor = Tier(tier); return q; }
            var cats = Div("chips"); foreach (var c in Data.cats) { string k = c.Key; cats.Add(Chip(devCat == k, c.Value, () => devCat = k)); } var tiers = Div("chips", Chip(devLvl == 0, "Любой уровень", () => devLvl = 0)); for (int i = 1; i <= 5; i++) { int k = i; tiers.Add(Chip(devLvl == k, Data.tiers[k].name, () => devLvl = k, k)); }
            var list = Data.itemList.Where(d => d.cat == devCat && (devLvl == 0 || d.tier == devLvl)).Select(d => (d.id, d.cat == "ammo" ? d.stack : 1)).ToList();
            grids.mode = new DealMode { buy = (it, k) => { if (k > 0) Dev("give", it.n * k, it.id, say: $"{it.d.FullName}{(it.n * k > 1 ? ", " + it.n * k + " шт." : "")}"); }, pick = _ => { }, price = (it, c) => null };
            var goods = Shelf("dev" + devCat + devLvl, list, 18); return Div("col last", cats, tiers, Scroll("dev", 560, grids.Grid("shop", goods)), T(app.InBar ? "Щелчок кладёт вещь в схрон, с Shift сразу пять." : "Щелчок кладёт вещь в карманы или рюкзак, с Shift сразу пять. Что не поместилось, ложится рядом на землю.", "note wide"));
        }
        VisualElement DevFoes()
        {
            var r = app.Raid; if (r == null) return Div("opts", T("Врагов можно ставить только в рейде.", "note wide")); devCount = H("", "val"); DevTick();
            var e = Div("opts", Tap(DevRow("Враги стоят на месте", "Не ходят и не стреляют.", Div("ck", r.calm ? Glyph("check") : null)), () => Dev("calm", r.calm ? 0 : 1)), DevRow("Живых на карте", null, devCount, Btn("Убить ближе 50 м", () => Dev("kill", 50), "sm"), Btn("Убить всех", () => Dev("kill"), "sm")));
            var list = Div("foes"); foreach (var q in Data.enemies.OrderBy(q => q.Value.tier)) { string id = q.Key; var l = Div("ln", T(q.Value.name, "nm"), Btn("1", () => Dev("spawn", 1, id), "sm"), Btn("5", () => Dev("spawn", 5, id), "sm")); l.style.borderLeftColor = Tier(q.Value.tier); list.Add(l); }
            e.Add(T("Появятся перед вами в 10–16 метрах.", "note wide")); e.Add(list); return e;
        }
        VisualElement DevRaid()
        {
            var r = app.Raid; var e = Div("opts");
            if (r == null)
            {
                bool Seed(out int n) { if (int.TryParse(devSeed.Trim(), out n) && n > 0) return true; app.Say("Номер карты: число от 1 до 2147483647"); return false; }
                e.Add(DevRow("Номер карты", "По одному номеру всегда собирается одна и та же карта. Номер текущей виден в строке состояния.", Field("", devSeed, 10, "seed", v => devSeed = v), Btn(app.Online ? "Взять для следующего рейда" : "Начать рейд", () => { if (!Seed(out int n)) return; if (app.Online) Dev("seed", n, say: $"Следующий рейд пойдёт на карте {n}"); else app.ToRaid(n); }, "sm"))); return e;
            }
            int sky = Math.Max(0, Array.FindIndex(SKIES, q => q.k == r.map.weather));
            e.Add(DevRow("Карта", null, H(r.map.seed.ToString(), "val wide"))); e.Add(DevRow("Время рейда", "Окна открываются через 5 минут, Повтор наступает через 25.", Btn("+1 минута", () => Dev("skip", 60), "sm"), Btn("+5 минут", () => Dev("skip", 300), "sm")));
            e.Add(DevRow("Окна", null, Btn(r.exitsOpen ? "Уже открыты" : "Открыть все", () => Dev("exits"), "sm", !r.exitsOpen))); e.Add(DevRow("Грузовой зонд", null, Btn("Сбросить", () => Dev("probe"), "sm")));
            e.Add(Choose("Погода", SKIES.Select(q => q.name).ToArray(), sky, i => Dev("weather", 0, SKIES[i].k)));
            VisualElement To(string text, string id, int i = 0, bool on = true) => Tap(Div("chip" + (on ? "" : " shut"), H(text)), () => { if (!on) return; app.CloseUi(); Dev("goto", i, id); });
            var go = Div("chips", To("Начало", "start")); for (int i = 0; i < r.map.areas.Count; i++) go.Add(To(Data.areas[r.map.areas[i].key].name, "area", i)); for (int i = 0; i < r.exits.Count; i++) go.Add(To(r.exits[i].name, "exit", i)); if (r.marks.Any(m => m.who == app.Me.id)) go.Add(To("Место наряда", "mark")); if (r.probe != null) go.Add(To("Зонд", "probe")); go.Add(Tap(Div("chip", H("Выбрать на карте")), () => app.OpenUi("map", "goto")));
            e.Add(H("Перенестись", "h3 sp")); e.Add(go); return e;
        }
        /// <summary>Счётчик живых врагов меняется сам, без перерисовки окна.</summary>
        void DevTick() { if (devCount == null || app.Raid == null) return; string s = app.Raid.Living.ToString(); if (devCount.text != s) devCount.text = s; }
        /// <summary>Щелчок по карте переносит туда игрока.</summary>
        void DevMap(VisualElement sheet, float m, float k)
        {
            sheet.pickingMode = PickingMode.Position; sheet.RegisterCallback<PointerUpEvent>(ev => { if (ev.button != 0) return; ev.StopPropagation(); Vector2 q = sheet.WorldToLocal(ev.position); app.CloseUi(); Dev("goto", Mathf.RoundToInt((q.x - m) / k), "map", Mathf.RoundToInt((q.y - m) / k)); });
        }
    }
}
