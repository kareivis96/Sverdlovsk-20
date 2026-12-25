// Гардероб в баре: сохранённые комплекты и быстрый сбор.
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
        int setSel; string setName = "", setAsk; Preset setOf;
        void SetDo(string t, Action<Res> f = null, string id = null, int i = -2) => app.Ask(new Cmd { t = t, i = i == -2 ? setSel : i, id = id }, r => { if (r.ok) { setAsk = null; f?.Invoke(r); if (name == "wardrobe") Draw(); } });
        VisualElement Wardrobe()
        {
            var p = P; var sets = p.sets; setSel = Mathf.Clamp(setSel, 0, Math.Max(0, sets.Count - 1)); var s = sets.Count > 0 ? sets[setSel] : null; if (setOf != s) { setOf = s; setName = s?.name ?? ""; setAsk = null; }
            var list = Div("col sets", H($"Комплекты, {sets.Count} из {Profile.SETS_MAX}", "h3")); for (int i = 0; i < sets.Count; i++)
            {
                int k = i; var q = sets[i]; var pics = Div("pics"); foreach (var n in new[] { "w1", "w2", "armor", "pack" }) if (q.equip.TryGetValue(n, out var it) && it != null) { var c = Img(Icon(it), "pic" + (n[0] == 'w' ? " wide" : "")); c.style.borderBottomColor = Tier(it.d.tier); pics.Add(c); } list.Add(Tap(Div("set" + (i == setSel ? " on" : ""), H(q.name, "nm2"), pics), () => { setSel = k; Draw(); }));
            }
            list.Add(sets.Count < Profile.SETS_MAX ? Btn("Сохранить то, что на мне", () => { int n = sets.Count; SetDo("set.save", r => { setSel = n; app.sfx.Ui("craft"); app.Say("Сохранено: " + P.sets[Math.Min(n, P.sets.Count - 1)].name, false); }, null, -1); }, "red fill-w") : T("Места больше нет. Удалите или перезапишите один из комплектов.", "note"));
            list.Add(T("Запоминается всё надетое: оружие с обвесами, костюм, рюкзак, расходники и патроны. Находки и ресурсы в комплект не входят.", "note"));
            if (s == null) return Frame("Гардероб", Div("cols", list, Div("col last void", H("Комплектов пока нет", "h2"), T("Оденьтесь так, как ходите в рейд, и нажмите «Сохранить то, что на мне». Потом комплект надевается одной кнопкой: вещи берутся из схрона, недостающее собирается на верстаке или докупается у торговцев.", "txt"))), Div("grow"), Purse());

            const float C = Grids.C; VisualElement Slot(string n, float w, float h) { s.equip.TryGetValue(n, out var it); var e = Div("eq", T(Grids.SLOT[n], "cap"), it != null ? grids.Still(it, true) : null, it != null ? H(it.d.name, "nm") : null); e.style.width = w; e.style.height = h; if (it != null) e.style.borderBottomColor = Tier(it.d.tier); return e; }
            var pack = s.equip.TryGetValue("pack", out var pk) ? pk : null; var fast = Div("row"); for (int i = 0; i < s.quick.Length; i++) if (s.quick[i] is { } id) { var q = Div("q", Img(Icon(id), "img"), Key(In.Name(Bind.Quick1 + i))); q.style.borderBottomColor = Tier(Data.items[id].tier); fast.Add(grids.Tip(q, id)); }
            var name = Div("row nameit", Field("Название", setName, 24, "", v => setName = v), Btn("Переименовать", () => SetDo("set.name", null, setName), "sm"));
            var mid = Div("col setview", name, Div("row", Slot("w1", C * 3.5f, C * 2.1f), Slot("w2", C * 3.5f, C * 2.1f)), Div("row", Slot("armor", C * 2.7f, C * 3), Slot("pack", C * 2.6f, C * 3), Slot("knife", C * 1.6f, C * 3)), Div("row bags", Div(null, H("Карманы", "h3"), grids.Still(s.pockets), fast.childCount > 0 ? H("Быстрые слоты", "h3") : null, fast), pack?.grid != null ? Div("inpack", H(pack.d.name, "h3"), Scroll("setpack", 330, grids.Still(pack.grid))) : null));
            VisualElement Sure(string key, string text, string ask, Action f) => setAsk == key ? Div("row", T(ask, "small"), Btn("Да", f, "red sm"), T("", "gap"), Btn("Нет", () => { setAsk = null; Draw(); }, "sm")) : Btn(text, () => { setAsk = key; Draw(); }, "sm");
            mid.Add(Div("row acts", Sure("over", "Перезаписать тем, что на мне", "Заменить этот комплект?", () => SetDo("set.save", r => app.Say("Комплект перезаписан", false))), T("", "gap"), Sure("drop", "Удалить", "Удалить комплект?", () => SetDo("set.drop"))));

            var o = p.PlanSet(setSel); var rows = new List<VisualElement>(); foreach (var r in o.rows.OrderBy(r => r.Got >= r.need ? r.bought > 0 ? 1 : r.made > 0 ? 2 : 3 : 0))
            {
                var d = Data.items[r.id]; var from = new List<string>(); if (r.have > 0) from.Add(r.need > 1 ? $"есть {r.have}" : "есть"); if (r.made > 0) from.Add(r.need > 1 ? $"собрать {r.made}" : "собрать на верстаке"); if (r.bought > 0) from.Add(r.need > 1 ? $"купить {r.bought}" : "купить"); int no = r.need - r.Got; if (no > 0) from.Add((r.need > 1 ? $"не хватает {no}" : "не хватает") + (r.why != null ? ": " + r.why : ""));
                var e = Div("ln", Ico(d.id), Div("who", T(d.name + (r.need > 1 ? " × " + r.need : "")), T(string.Join(", ", from), "src " + (no > 0 ? "bad" : r.bought + r.made > 0 ? "pay" : "ok"))), r.cost > 0 ? H(Money(r.cost), "sm") : null); e.style.borderLeftColor = Tier(d.tier); rows.Add(grids.Tip(e, d.id));
            }
            var sum = Div("sum", Row("Докупить на", Money(o.cost)), o.energy > 0 ? Row("Энергии на верстак", Num(o.energy)) : null, Row("Останется денег", Money(p.money - o.cost)));
            var right = Div("col last plan", H("Откуда возьмутся вещи", "h3"), Scroll("plan", 470, rows.ToArray()), sum, o.error != null ? T(o.error, "warn") : !o.Full ? T("Чего не хватает, того на вас не будет. Остальное наденется.", "note wide") : T("То, что на вас сейчас, переедет в схрон.", "note wide"),
                Btn(o.Full || o.error != null ? "Надеть" : "Надеть без недостающего", () => SetDo("set.wear", r => { app.sfx.Ui(r.sum < 0 ? "cash" : "move"); if (r.up != null) { app.hud.Up(r.up); app.sfx.Ui("up"); } app.Say(r.msg, false); }), "red big fill-w", o.error == null));
            return Frame("Гардероб", Div("cols", list, mid, right), Div("grow"), Purse());
        }
    }
}
