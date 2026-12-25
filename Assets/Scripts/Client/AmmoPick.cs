// Выбор патронов: клавиша перезарядки удерживается, рядом с прицелом появляется список, отпущенная клавиша заряжает выбранное.
using System;
using System.Collections.Generic;
using System.Linq;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;
using static S20.Client.Ui;

namespace S20.Client
{
    public sealed class AmmoPick
    {
        /// <summary>Сколько секунд держать клавишу, чтобы это было уже не короткое нажатие.</summary>
        const float HOLD = .22f;
        readonly Game app; readonly VisualElement root = Div("rounds sh"); float held = -1; Item gun; string sel, shown; public bool Open { get; private set; }
        public string Choice => Open ? sel : null;
        public AmmoPick(Game app) { this.app = app; app.hud.root.Add(root); root.Show(false); }
        public void Close() { held = -1; gun = null; shown = null; if (!Open) return; Open = false; root.Show(false); }
        /// <summary>true, пока список открыт: колесо и цифры в это время выбирают патроны, а не оружие.</summary>
        public bool Tick(float dt)
        {
            var me = app.Me; var it = me.p.equip[me.active]; if (me.dead || held >= 0 && it != gun) Close(); if (me.dead) return false;
            if (In.Down(Bind.Reload))
            {
                // Выбирать не из чего: перезарядка начинается сразу по нажатию
                if (Room.AmmoFor(me).Count < 2) { app.Act("reload"); return false; } gun = it; held = 0; return false;
            }
            if (held < 0) return false; bool down = In.Get(Bind.Reload); if (!down && !Open) { Close(); app.Act("reload"); return false; }
            if (!down) { int tier = Data.items[sel].tier; Close(); app.Act("ammo", null, tier); return false; }
            held += dt; if (held < HOLD) return false; var list = Room.AmmoFor(me); if (list.Count == 0) { Close(); return false; }
            if (!Open) { Open = true; sel = null; app.sfx.Ui("open"); root.Show(true); } int at = list.FindIndex(o => o.id == sel);
            // Сначала отмечено то, что зарядило бы короткое нажатие
            if (at < 0) { at = list.FindIndex(o => o.id == it.magId); if (at < 0) at = list.Count - 1; }
            int was = at; if (In.Wheel != 0) at = (at + (In.Wheel < 0 ? 1 : -1) + list.Count) % list.Count; for (int i = 0; i < list.Count; i++) if (In.Down(KeyCode.Alpha1 + i) || In.Down(KeyCode.Keypad1 + i)) at = i;
            if (at != was) app.sfx.Ui("tap"); sel = list[at].id; Draw(list, it); return true;
        }
        void Draw(List<(string id, int n)> list, Item it)
        {
            string now = sel + it.mag + it.magId + string.Join(",", list); if (now == shown) return; shown = now; root.Clear(); root.Add(H("Патроны " + Data.calibers[it.d.cal], "t"));
            for (int i = 0; i < list.Count; i++)
            {
                var (id, n) = list[i]; var d = Data.items[id]; bool mag = it.mag > 0 && it.magId == id; var e = Div("i" + (id == sel ? " on" : ""), Key(i + 1 + ""), Img(Icon(id), "img"), Div("tx", H(d.name), T($"пробитие {Math.Round(d.pen * 100)}%" + (d.dmgMul > 1 ? $", урон +{Math.Round((d.dmgMul - 1) * 100)}%" : "") + (mag ? $", в магазине {it.mag}" : ""), "small")), H(n + "", "n")); e.style.borderLeftColor = Tier(d.tier); root.Add(e);
            }
            root.Add(Div("f", Key("Колесо"), T("выбрать"), Key(In.Name(Bind.Reload)), T("отпустить: зарядить")));
        }
    }
}
