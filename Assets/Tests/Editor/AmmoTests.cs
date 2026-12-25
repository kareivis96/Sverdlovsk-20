// Проверки выбора патронов: смена типа, возврат прежних, нехватка места, память о выборе.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using S20.Sim;

namespace S20.Tests
{
    public partial class SimTests
    {
        const string A1 = "ammo545_1", A3 = "ammo545_3", A5 = "ammo545_5";
        static int Has(Player me, string id) => Inv.Count(me.p.Bags(), o => o.id == id);
        static void Bare(Player me) { me.active = "w1"; foreach (var g in me.p.Bags()) g.items.Clear(); }
        static void Stuff(Player me) { while (Inv.Give(me.p.Bags(), "nails") == 0) { } while (Inv.Give(me.p.Bags(), "bread") == 0) { } }

        [Test] public void T40_Тип_патронов_выбирает_игрок()
        {
            var (room, me) = Field(null, "ak74_3"); Bare(me); var w = me.p.equip["w1"]; int full = w.gun.mag; double wait = w.gun.reload + .1; Inv.Give(me.p.Bags(), A1, 60); Inv.Give(me.p.Bags(), A3, full + 10);
            Assert.AreEqual(new[] { (A1, 60), (A3, full + 10) }, Room.AmmoFor(me)); room.StartReload(me); Assert.IsNull(me.reload, "полный магазин сам не перезаряжается");
            // Полный магазин меняется на другой тип, прежние патроны возвращаются в сумку
            room.StartReload(me, A3); Assert.AreEqual(A3, me.reload.ammo); Run(room, wait); Assert.IsNull(me.reload); Assert.AreEqual((full, A3), (w.mag, w.magId)); Assert.AreEqual((60 + full, 10), (Has(me, A1), Has(me, A3)));
            // Выбор держится и после пустого магазина, а когда таких патронов нет, берётся лучший из оставшихся
            w.mag = 0; room.StartReload(me); Assert.AreEqual(A3, me.reload.ammo); Run(room, wait); Assert.AreEqual((10, A3), (w.mag, w.magId)); w.mag = 0; room.StartReload(me); Assert.AreEqual(A1, me.reload.ammo); Run(room, wait); Assert.AreEqual((full, A1), (w.mag, w.magId));
            // Чего нет в сумке, то не зарядить
            room.StartReload(me, A5); Assert.IsNull(me.reload); room.StartReload(me, "ammo9mm_9"); Assert.IsNull(me.reload);
            // Передумал во время замены: она отменяется, магазин остаётся прежним
            Inv.Give(me.p.Bags(), A3, 40); Inv.Give(me.p.Bags(), A5, 40); room.StartReload(me, A3); Run(room, .3); room.StartReload(me, A5); Assert.AreEqual(A5, me.reload.ammo); Assert.Less(me.reload.t, .05); room.StartReload(me, A1); Assert.IsNull(me.reload); Assert.AreEqual((full, A1), (w.mag, w.magId));
            // Патроны выложили, пока шла замена: магазин не пустеет
            room.StartReload(me, A5); Inv.Consume(me.p.Bags(), A5, 40); Run(room, wait); Assert.IsNull(me.reload); Assert.AreEqual((full, A1), (w.mag, w.magId));
            // Заряженный тип виден в списке, даже если в сумке его нет
            Inv.Consume(me.p.Bags(), A1, 999); Assert.AreEqual(new[] { (A1, 0), (A3, 40) }, Room.AmmoFor(me)); me.active = "knife"; Assert.AreEqual(0, Room.AmmoFor(me).Count);
            var g = Village(5, out var s, out var r); Bare(s.me); s.me.p.equip["w1"] = new Item("ak74_3") { mag = 30, magId = A1 }; Inv.Give(s.me.p.Bags(), A3, 30); foreach (int i in new[] { 0, 5, 9, -1 }) { g.Command("a", new Cmd { t = "action", a = "ammo", i = i }); Assert.IsNull(s.me.reload); } g.Command("a", new Cmd { t = "action", a = "ammo", i = 3 }); Assert.AreEqual(A3, s.me.reload.ammo);
        }
        [Test] public void T41_Прежние_патроны_не_пропадают_без_места()
        {
            var (room, me) = Field(null, "ak74_3"); Bare(me); var w = me.p.equip["w1"]; int full = w.gun.mag; double wait = w.gun.reload + .1; Inv.Give(me.p.Bags(), A3, full + 5); Stuff(me);
            room.StartReload(me, A3); Run(room, wait); Assert.AreEqual((full, A3), (w.mag, w.magId)); Assert.AreEqual((0, 5), (Has(me, A1), Has(me, A3))); Assert.AreEqual(full, room.conts.Where(c => c.type == "ground").Sum(c => c.grid.items.Where(o => o.id == A1).Sum(o => o.n))); var e = room.events.Single(q => q.t == "spill"); Assert.AreEqual((A1, full, me.id), (e.id, e.n, e.who));
            // В баре прежние патроны уходят в схрон, а если забит и он, возвращаются деньгами
            var bar = new BarRoom(); var p = Profile.Create(); p.equip["w1"] = new Item("ak74_3") { mag = full, magId = A1 }; var b = bar.AddPlayer("b", p); Bare(b); Inv.Give(p.Bags(), A3, full + 5); Stuff(b); int was = Inv.Count(new[] { p.stash }, o => o.id == A1); double cash = p.money;
            bar.StartReload(b, A3); Run(bar, wait); Assert.AreEqual(was + full, Inv.Count(new[] { p.stash }, o => o.id == A1)); Assert.AreEqual(cash, p.money, 1e-9);
            foreach (var g in p.Bags()) g.items.Clear(); Inv.Give(p.Bags(), A5, full + 5); Stuff(b); p.stash.items.Clear(); while (Inv.Give(p.stash, "nails") == 0) { } bar.StartReload(b, A5); Run(bar, wait); Assert.AreEqual((full, A5), (p.equip["w1"].mag, p.equip["w1"].magId)); Assert.AreEqual(cash + full * Data.items[A3].price, p.money, 1e-6);
        }
        [Test] public void T42_Выбор_патронов_переживает_сохранение()
        {
            var p = Profile.Create(); p.equip["w1"] = new Item("ak74_3") { mag = 0, magId = A3 }; p.equip["w2"] = new Item("pm_1"); var q = SaveFormat.FromJson(SaveFormat.ToJson(p)); Assert.AreEqual((0, A3), (q.equip["w1"].mag, q.equip["w1"].magId)); Assert.IsNull(q.equip["w2"].magId); Assert.AreEqual(SaveFormat.ToJson(p), SaveFormat.ToJson(q)); Assert.AreEqual(Inv.Value(new Item("ak74_3")), Inv.Value(q.equip["w1"]), 1e-9);
        }
    }
}
