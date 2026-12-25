// Обвесы и гардероб: что куда ставится, что меняется, как собирается комплект.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using S20.Sim;

namespace S20.Tests
{
    public partial class SimTests
    {
        static Item Put(Profile p, string id, int n = 1) { var it = new Item(id, n); Assert.IsTrue(p.stash.Add(it), id); return it; }
        static Loc Eq(string slot) => new Loc { c = "equip", slot = slot };
        static Item Armed(string id, params string[] mods) { var it = new Item(id); foreach (var m in mods) it.mods = Mods.With(it.mods, Mods.Slot(Data.items[m].slot), m); it.mag = it.gun.mag; it.magId = "ammo" + it.d.cal + "_1"; return it; }

        [Test] public void T30_Оружие_чистое_а_обвесы_есть_всех_уровней()
        {
            foreach (var d in Data.itemList.Where(d => d.cat == "weapon")) { Assert.IsFalse(d.silent, d.id); Assert.AreEqual(d.tier > 1, Mods.Any(d), d.id); if (d.tier > 2) { var a = Data.items[d.@base + "_" + (d.tier - 1)]; Assert.AreEqual(a.mag, d.mag); Assert.AreEqual(a.noise, d.noise); Assert.Greater(d.dmg, a.dmg); Assert.Less(d.recoil, a.recoil); } }
            foreach (var kind in new[] { "supp", "comp", "angled", "rk", "emag", "xmag", "dot", "holo", "optic" }) for (int t = 2; t < 6; t++) Assert.IsTrue(Data.itemList.Any(d => d.cat == "mod" && d.kind == kind && d.tier == t), kind + t);
            Assert.IsFalse(Data.itemList.Any(d => d.cat == "mod" && d.tier < 2));
            // Крепления по типам оружия
            string Slots(string id) => string.Join(" ", Mods.SLOTS.Where(s => Mods.Has(Data.items[id], s)));
            Assert.AreEqual("muzzle grip mag sight", Slots("ak74_2")); Assert.AreEqual("muzzle grip mag sight", Slots("mp5_3")); Assert.AreEqual("muzzle grip mag sight", Slots("saiga_5")); Assert.AreEqual("muzzle mag sight", Slots("glock_2")); Assert.AreEqual("muzzle mag sight", Slots("sv98_4")); Assert.AreEqual("", Slots("aks74u_1"));
            foreach (var (gun, optic) in new[] { ("m4_2", true), ("sv98_2", true), ("vityaz_5", false), ("saiga_3", false), ("glock_4", false) }) { Assert.AreEqual(optic, Mods.Why(Data.items[gun], Data.items["optic_3"]) == null, gun); Assert.IsNull(Mods.Why(Data.items[gun], Data.items["dot_3"])); Assert.IsNull(Mods.Why(Data.items[gun], Data.items["holo_3"])); }
            Assert.IsNotNull(Mods.Why(Data.items["ak74_2"], Data.items["supp_smg_2"])); Assert.IsNotNull(Mods.Why(Data.items["glock_2"], Data.items["rk_2"])); Assert.IsNotNull(Mods.Why(Data.items["sv98_2"], Data.items["angled_2"])); Assert.IsNotNull(Mods.Why(Data.items["pm_1"], Data.items["dot_2"]));
        }
        [Test] public void T31_Обвесы_меняют_показатели()
        {
            ItemDef G(params string[] m) => Armed("ak74_3", m).gun; var a = G(); Assert.AreSame(Data.items["ak74_3"], new Item("ak74_3").gun);
            for (int t = 2; t < 6; t++)
            {
                var s = G("supp_assault_" + t); Assert.IsTrue(s.silent); Assert.Less(s.noise, a.noise * 0.51); Assert.Less(s.spread, a.spread); Assert.Greater(s.ads, a.ads); Assert.Greater(s.draw, a.draw); Assert.AreEqual(a.recoil, s.recoil);
                var c = G("comp_assault_" + t); Assert.Less(c.recoil, a.recoil); Assert.AreEqual((a.ads, a.draw, a.spread, a.reload, a.noise), (c.ads, c.draw, c.spread, c.reload, c.noise));
                var g = G("angled_" + t); Assert.IsTrue(g.recoil < a.recoil && g.ads < a.ads && g.draw < a.draw && g.reload < a.reload); var r = G("rk_" + t); Assert.IsTrue(r.recoil < g.recoil && r.spread < a.spread && r.ads > a.ads && r.draw > a.draw); Assert.AreEqual(t < 4 ? "Рукоятка РК-1" : "Рукоятка РК-2", Data.items["rk_" + t].name);
                Assert.Less(G("emag_assault_" + t).reload, a.reload * 0.87); var x = G("xmag_assault_" + t); Assert.AreEqual(new[] { 40, 45, 50, 60 }[t - 2], x.mag); Assert.IsTrue(x.reload > a.reload && x.reload < a.reload * 1.11); Assert.AreEqual((t - 1) * 2, G("optic_" + t).zoom);
                if (t > 2) { Assert.Less(s.noise, G("supp_assault_" + (t - 1)).noise); Assert.Less(c.recoil, G("comp_assault_" + (t - 1)).recoil); Assert.Less(s.ads, G("supp_assault_" + (t - 1)).ads); }
            }
            var all = G("supp_assault_5", "rk_5", "xmag_assault_5", "dot_5"); Assert.AreEqual(60, all.mag); Assert.AreEqual(a.spread * 0.85 * 0.8, all.spread, 1e-9); Assert.AreEqual(a.mag, Data.items["ak74_3"].mag, "таблица не портится");
        }
        [Test] public void T32_Обвес_ставится_меняется_и_снимается()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); var p = s.profile; p.stash.items.Clear(); Res Do(string t, Loc from, Loc to = null, string slot = null) => g.Command("a", new Cmd { t = t, from = from, to = to, slot = slot });
            p.equip["w1"] = Armed("ak74_3"); var x2 = Put(p, "xmag_assault_2"); var x4 = Put(p, "xmag_assault_4"); var e = Put(p, "emag_assault_3"); var bad = Put(p, "supp_pistol_3"); double w0 = Inv.Weight(p.equip["w1"]), v0 = Inv.Value(p.equip["w1"]);
            Assert.IsFalse(Do("mod", L("stash", bad), Eq("w1")).ok); Assert.IsFalse(Do("mod", L("stash", x2), Eq("w2")).ok, "ПМ новичковый"); Assert.IsTrue(Do("mod", L("stash", x2), Eq("w1")).ok); var w = p.equip["w1"]; Assert.AreEqual(40, w.gun.mag); Assert.IsNull(p.stash.Find(x2.uid)); Assert.Greater(Inv.Weight(w), w0); Assert.AreEqual(v0 + Data.items["xmag_assault_2"].price, Inv.Value(w)); Assert.AreEqual(Math.Floor(w.d.price / 2) + Math.Floor(Data.items["xmag_assault_2"].price / 2), Profile.SellPrice("raya", w));
            Assert.IsTrue(Do("mod", L("stash", x4), Eq("w1")).ok); Assert.AreEqual(50, w.gun.mag); Assert.AreEqual(1, p.stash.items.Count(o => o.id == "xmag_assault_2")); w.mag = 50;
            // В маленький магазин влезает меньше: остаток возвращается патронами
            int Rounds() => w.mag + Inv.Count(p.Bags().Append(p.stash).ToList(), o => o.id == w.magId); int all = Rounds(); Assert.IsTrue(Do("mod", L("stash", e), Eq("w1")).ok); Assert.AreEqual(30, w.mag); Assert.AreEqual(all, Rounds()); Assert.IsTrue(Do("unmod", Eq("w1"), null, "mag").ok); Assert.IsNull(w.mods); Assert.IsFalse(Do("unmod", Eq("w1"), null, "mag").ok); Assert.AreEqual(30, w.gun.mag);
            // Места нет: ничего не меняется
            var q = new Item("ak74_5") { mods = Mods.With(null, 2, "xmag_assault_5"), mag = 60, magId = "ammo545_1" }; p.stash.items.Clear(); p.stash.Place(q, 0, 0); while (Inv.Give(p.stash, "nails") == 0) { } foreach (var b in p.Bags()) while (Inv.Give(b, "nails") == 0) { } var r = Do("unmod", L("stash", q), null, "mag"); Assert.IsFalse(r.ok); Assert.AreEqual(60, q.mag); Assert.AreEqual("xmag_assault_5", q.mods[2]);
            // Копия вещи не меняется вместе с оригиналом
            var copy = q.Clone(); copy.mods = Mods.With(copy.mods, 3, "dot_2"); Assert.IsNull(q.mods[3]);
        }
        [Test] public void T33_Обвесы_сохраняются_и_старые_записи_открываются()
        {
            var p = Profile.Create(); p.equip["w1"] = Armed("m4_4", "supp_assault_4", "angled_3", "xmag_assault_5", "optic_3"); Inv.Give(p.stash, "holo_4"); p.SaveSet(-1, "  Лес   и\nполе "); p.SaveSet(-1, null); string text = SaveFormat.ToJson(p); var q = SaveFormat.FromJson(text); Assert.AreEqual(text, SaveFormat.ToJson(q)); Assert.AreEqual(60, q.equip["w1"].mag); Assert.AreEqual("supp_assault_4", q.equip["w1"].mods[0]);
            Assert.AreEqual("Лес и поле", q.sets[0].name); Assert.AreEqual("Комплект 2", q.sets[1].name); Assert.AreEqual("optic_3", q.sets[0].equip["w1"].mods[3]);
            // Обвес, который на это оружие не ставится, из записи пропадает и ничего не ломает
            Assert.IsNull(SaveFormat.FromJson(text.Replace("supp_assault_4", "supp_smg_4")).equip["w1"].mods[0]);
            // В прошлой версии в АК-74М пятого ранга было 60 патронов: лишние 30 возвращаются деньгами один раз
            var o = Profile.Create(); o.equip["w1"] = new Item("ak74_5") { mag = 60, magId = "ammo545_2" }; string old = SaveFormat.ToJson(o); old = old.Substring(0, old.IndexOf(",\"sets\"")) + "}"; var n = SaveFormat.FromJson(old); Assert.AreEqual(30, n.equip["w1"].mag); Assert.AreEqual(o.money + 30 * Data.items["ammo545_2"].price, n.money, 1e-6); Assert.AreEqual(0, n.sets.Count); Assert.AreEqual(n.money, SaveFormat.FromJson(SaveFormat.ToJson(n)).money);
        }
        [Test] public void T34_Обвесы_продаются_собираются_и_находятся()
        {
            var p = Profile.Create(); p.money = 1e6; Assert.IsTrue(p.Trade("raya", new List<(string, int)> { ("dot_2", 1), ("rk_2", 1) }, NoSell, "stash").ok); Assert.IsFalse(p.Trade("raya", new List<(string, int)> { ("dot_3", 1) }, NoSell, "stash").ok);
            // Ветки обвесов начинаются с опытного уровня: первого у них нет
            foreach (var key in new[] { "muzzle", "grip", "magazine", "sight" }) { Assert.AreEqual(2, Profile.First(key)); Assert.IsTrue(p.Node(key, 2).open); Assert.IsFalse(p.Node(key, 3).open); foreach (var (b, k) in Data.recipes[key].inputs) Inv.Give(p.stash, b + "_2", k); }
            Assert.AreEqual(1, Profile.First("pistol")); p.bench = 2; foreach (var (key, b) in new[] { ("muzzle", "supp_smg"), ("grip", "rk"), ("magazine", "xmag_pistol"), ("sight", "holo") }) { var r = p.Craft(key, 2, b); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual(b + "_2", r.id); }
            foreach (var d in Data.itemList.Where(d => d.cat == "mod")) { var rec = Data.recipes[d.slot == "mag" ? "magazine" : d.slot]; Assert.Contains(d.@base, rec.@out[d.tier]); Assert.Less(rec.inputs.Sum(i => Data.items[i.@base + "_" + d.tier].price * i.need), d.price * 1.02, d.id + " собрать не дороже, чем купить"); }
            var found = new HashSet<string>(); int n = 0; for (int seed = 1; seed < 9; seed++) foreach (var c in new RaidRoom(seed * 31).conts) foreach (var it in c.grid.items) if (it.d.cat == "mod") { n++; found.Add(it.d.kind); } Assert.Greater(n, 40); Assert.Less(n, 400); Assert.GreaterOrEqual(found.Count, 8);
        }
        [Test] public void T35_Гардероб_собирает_комплект()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); var p = s.profile; p.stash.items.Clear(); p.money = 200000; Res Do(string t, int i = 0, string name = null) => g.Command("a", new Cmd { t = t, i = i, id = name });
            p.equip["w1"] = Armed("ak74_2", "comp_assault_2", "dot_3"); p.equip["w2"] = null; var pk = p.equip["pack"].grid; pk.items.Clear(); pk.Place(new Item("ammo545_1", 60), 2, 3); pk.Place(new Item("nails", 3), 0, 0); p.pockets.items.Clear(); p.pockets.Place(new Item("med_1", 3), 3, 1); p.quick = new[] { "med_1", null, null, null, null, null };
            Assert.IsTrue(Do("set.save", -1, "Лес").ok); var set = p.sets[0]; Assert.IsFalse(set.equip["pack"].grid.items.Any(o => o.id == "nails"), "находки в комплект не входят"); var gun = p.equip["w1"];
            // Надетое поверх того же самого: вещи остаются теми же, гвозди уходят в схрон
            var r = Do("set.wear"); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual(200000, p.money); Assert.AreEqual(gun.uid, p.equip["w1"].uid); Assert.AreEqual(30, p.equip["w1"].mag); Assert.AreEqual(60, p.equip["pack"].grid.At(2, 3).n); Assert.AreEqual(3, p.pockets.At(3, 1).n); Assert.AreEqual(1, p.stash.items.Count); Assert.AreEqual("nails", p.stash.items[0].id);
            // Погиб. В схроне есть ствол с чужим прицелом и рюкзак, остального нет
            RaidRoom.Strip(p); p.stash.items.Clear(); var spare = Armed("ak74_2", "holo_2"); Assert.IsTrue(p.stash.Add(spare)); var plain = Armed("ak74_2"); Assert.IsTrue(p.stash.Add(plain)); Put(p, "pack_1"); Put(p, "dot_3"); Put(p, "med_1", 1); foreach (var (b, n) in Data.recipes["combat"].inputs) Put(p, b + "_1", n); double money = p.money;
            var plan = p.PlanSet(0); Assert.IsTrue(plan.Full); Assert.IsNull(plan.error); Assert.AreEqual(money, p.money); Assert.AreEqual(5, p.stash.items.Count(o => o.d.cat != "res"), "план ничего не трогает"); Need R(string id) => plan.rows.Single(x => x.id == id);
            Assert.AreEqual((1, 0, 0), (R("ak74_2").have, R("ak74_2").made, R("ak74_2").bought)); Assert.AreEqual((0, 1, 0), (R("combat_1").have, R("combat_1").made, R("combat_1").bought)); Assert.AreEqual((1, 0, 2), (R("med_1").have, R("med_1").made, R("med_1").bought)); Assert.AreEqual(1, R("dot_3").have); Assert.AreEqual((30, 60), (R("ammo545_1").have, R("ammo545_1").bought), "из чужого магазина патроны не вынимаются"); Assert.AreEqual(1, R("comp_assault_2").Got); Assert.AreEqual(0, R("combat_1").cost);
            r = Do("set.wear"); Assert.IsTrue(r.ok, r.msg); Assert.AreEqual(plan.cost, money - p.money, 1e-6); Assert.AreEqual("comp_assault_2", p.equip["w1"].mods[0]); Assert.AreEqual("dot_3", p.equip["w1"].mods[3]); Assert.AreEqual(30, p.equip["w1"].mag); Assert.AreEqual("combat_1", p.equip["armor"].id); Assert.AreEqual(60, p.equip["pack"].grid.At(2, 3).n); Assert.AreEqual(3, p.pockets.At(3, 1).n); Assert.AreEqual(1, p.stash.items.Count(o => o.id == "ak74_2")); Assert.IsFalse(p.stash.items.Any(o => o.d.cat == "ammo" || o.d.cat == "res"));
        }
        [Test] public void T36_Гардероб_говорит_чего_не_хватает()
        {
            var p = Profile.Create(); p.equip["w1"] = Armed("ak74_4", "supp_assault_5"); p.stash.items.Clear(); Assert.IsTrue(p.SaveSet(-1, null).ok); RaidRoom.Strip(p); p.money = 5000;
            // Денег мало, верстак первый: ствол взять негде, остальное собирается, сколько выходит
            var plan = p.PlanSet(0); Assert.IsNull(plan.error); Assert.IsFalse(plan.Full); var gun = plan.rows.Single(x => x.id == "ak74_4"); Assert.AreEqual(0, gun.Got); StringAssert.Contains("верстак", gun.why); Assert.LessOrEqual(plan.cost, 5000); Assert.IsTrue(plan.rows.Any(x => x.why == "не хватает денег")); var r = p.WearSet(0); Assert.IsTrue(r.ok); StringAssert.Contains("Не хватает", r.msg); Assert.IsNull(p.equip["w1"]); Assert.GreaterOrEqual(p.money, 0);
            Assert.IsFalse(p.WearSet(3).ok); Assert.IsFalse(p.DropSet(-1).ok); Assert.IsFalse(p.NameSet(0, "  ").ok); Assert.IsTrue(p.NameSet(0, "Дальний").ok); for (int i = 1; i < Profile.SETS_MAX; i++) { p.equip["knife"] = new Item("knife_1"); Assert.IsTrue(p.SaveSet(-1, null).ok); } Assert.IsFalse(p.SaveSet(-1, null).ok); Assert.AreEqual(Profile.SETS_MAX, p.sets.Select(x => x.name).Distinct().Count()); Assert.IsTrue(p.DropSet(0).ok); Assert.IsFalse(p.sets.Any(x => x.name == "Дальний"));
        }
        [Test] public void T37_Схрон_забит_и_комплект_не_надевается()
        {
            var g = new GameServer(new MemoryStore()); var s = g.Join("a"); var p = s.profile; p.stash.items.Clear(); p.equip["w2"] = null; Assert.IsTrue(p.SaveSet(-1, "Пистолет").ok); p.equip["w2"] = Armed("sv98_2"); p.money = 1e6; while (Inv.Give(p.stash, "nails") == 0) { }
            string before = SaveFormat.ToJson(p); var r = g.Command("a", new Cmd { t = "set.wear", i = 0 }); Assert.IsFalse(r.ok); StringAssert.Contains("не помещаются в схрон", r.msg); Assert.AreEqual(before, SaveFormat.ToJson(p)); Assert.AreEqual(r.msg, p.PlanSet(0).error);
            // Освободилось ровно место под винтовку
            for (int y = 0; y < 2; y++) for (int x = 0; x < 5; x++) p.stash.Take(p.stash.At(x, y).uid); r = g.Command("a", new Cmd { t = "set.wear", i = 0 }); Assert.IsTrue(r.ok, r.msg); Assert.IsNull(p.equip["w2"]); Assert.AreEqual("sv98_2", p.stash.At(0, 0).id); foreach (var o in p.stash.items) Assert.IsTrue(p.stash.Fits(o, o.x, o.y, o.r) && o.y + o.H <= p.stash.h);
            // В рейде гардероба нет
            Assert.IsTrue(g.Command("a", new Cmd { t = "raid", seed = 3 }).ok); Assert.IsFalse(g.Command("a", new Cmd { t = "set.wear", i = 0 }).ok);
        }
        [Test] public void T38_Сбор_ничего_не_теряет()
        {
            var r = new Rng(5); var gear = Data.itemList.Where(d => Preset.Keeps(d) && d.cat != "pack").Select(d => d.id).ToList();
            for (int k = 0; k < 40; k++)
            {
                var p = Profile.Create(); p.stash.items.Clear(); p.bench = 5; p.money = r.Int(0, 400000); foreach (var id in new[] { "pack_4", "combat_3", "ak74_3", "glock_4" }) Put(p, id); for (int i = 0; i < 20; i++) { var it = new Item(r.Pick(gear)); if (it.d.stack > 1) it.n = r.Int(1, it.d.stack); p.stash.Add(it); }
                p.equip["pack"] = new Item("pack_3"); for (int i = 0; i < 8; i++) { var it = new Item(r.Pick(gear)); if (it.d.cat == "weapon") { it.mag = r.Int(1, it.d.mag); it.magId = "ammo" + it.d.cal + "_2"; } p.equip["pack"].grid.Add(it); } p.SaveSet(-1, null); p.SaveSet(-1, null); if (r.Chance(0.5)) p.equip["w1"] = Armed("m4_3", "supp_assault_3", "xmag_assault_4"); if (r.Chance(0.5)) p.equip["pack"] = null;
                Dictionary<string, int> All() { var o = new Dictionary<string, int>(); void Add(string id, int n) { if (id == null || n == 0) return; o.TryGetValue(id, out int v); o[id] = v + n; } void One(Item it) { Add(it.id, it.n); Add(it.magId, it.mag); if (it.mods != null) foreach (var m in it.mods) Add(m, 1); if (it.grid != null) foreach (var q in it.grid.items) One(q); } foreach (var it in p.stash.items.Concat(p.pockets.items).Concat(p.equip.Values.Where(x => x != null))) One(it); return o; }
                var before = All(); var plan = p.PlanSet(0); double m = p.money; var res = p.WearSet(0, -1, () => 1); Assert.AreEqual(plan.error == null, res.ok); if (!res.ok) { CollectionAssert.AreEquivalent(before, All()); continue; } var after = All(); foreach (var row in plan.rows) { before.TryGetValue(row.id, out int v); before[row.id] = v + row.made + row.bought; if (before[row.id] == 0) before.Remove(row.id); }
                foreach (var e in before.Where(e => Data.items[e.Key].cat != "res")) { after.TryGetValue(e.Key, out int v); Assert.AreEqual(e.Value, v, e.Key); } Assert.AreEqual(plan.cost, m - p.money, 1e-6); foreach (var q in new[] { p.stash, p.pockets, p.equip["pack"]?.grid }) if (q != null) foreach (var o in q.items) Assert.IsTrue(q.Fits(o, o.x, o.y, o.r), "наложение");
            }
        }
    }
}
