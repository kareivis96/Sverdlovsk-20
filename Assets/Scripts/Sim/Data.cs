// Игровые таблицы. Источник: Assets/Resources/data.json, его собирает Tools/export-data.mjs из браузерной версии.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    public sealed class TierDef { public int id; public string name, color; public int hex; }

    public sealed class ItemDef
    {
        public string id, @base, cat, slot, cls, name, desc, cal, grade;
        public int tier, w, h, stack, pellets, mag, quick, gw, gh, index;
        public double rpm, dmg, reload, spread, range, noise, speed, weight, price, dmgMul, pen, heal, dur, use, prot, anom, carry, rate, move;
        /// <summary>Подброс ствола за выстрел, градусы.</summary>
        public double recoil;
        public bool silent, seal;
        /// <summary>Оружие: время прицеливания и доставания в секундах, множитель разброса через прицел, кратность оптики (0, если её нет).</summary>
        public double ads, draw, aim = 1, zoom;
        /// <summary>Обвес: вид, типы оружия, на которые он ставится, и на какую долю меняет показатели.</summary>
        public string kind; public string[] fits; public Dictionary<string, double> fx;
        internal ItemDef Copy() => (ItemDef)MemberwiseClone();
        public Dictionary<string, double> buff;
        public string FullName => grade != null ? name + ", " + grade : name;
    }

    public sealed class AtkDef { public double dmg, range, wind, cd, charge, burn; }

    public sealed class EnemyDef
    {
        public string key, name, faction, outfit, loot, rig;
        public int tier;
        public double hp, prot, speed, aim, react, turn, sense, r, scale;
        public string[] guns;
        public bool boss, loop, crawl, cloak;
        public AtkDef atk;
    }

    public sealed class ContDef { public string name; public List<(string k, double w)> cats; public int n0, n1, w, h; public double boost, note; }
    public sealed class BodyDef { public double tier, gun, armor, pack; public List<(string k, double w)> cats; public int n0, n1; }
    public sealed class AreaDef { public string key, name, @short, desc; public double lootTier; }
    public sealed class Garrison { public string name; public List<(string type, int n)> groups = new List<(string, int)>(); }
    public sealed class TraderDef { public string id, name, role, hello; public string[] buys; public double buyRate; public List<(string id, int n)> stock = new List<(string, int)>(); }
    public sealed class QuestDef { public string id, title, type, target, faction, area, item, text; public int n, money; public List<(string id, int n)> items = new List<(string, int)>(); }
    public sealed class RecipeDef { public List<(string @base, int need)> inputs = new List<(string, int)>(); public string[][] @out = new string[6][]; }
    public sealed class BenchDef { public int money; public List<(string id, int n)> items = new List<(string, int)>(); }
    /// <summary>Габариты: круг (r) или прямоугольник (hx, hy), высота h.</summary>
    public sealed class PropSpec { public bool round; public double r, hx, hy, h, ox, oy; }

    public static class Data
    {
        public static TierDef[] tiers;
        public static readonly Dictionary<string, ItemDef> items = new Dictionary<string, ItemDef>();
        public static readonly List<ItemDef> itemList = new List<ItemDef>();
        public static readonly Dictionary<string, int[]> weaponTiers = new Dictionary<string, int[]>();
        public static readonly Dictionary<string, string> classes = new Dictionary<string, string>(), calibers = new Dictionary<string, string>(), cats = new Dictionary<string, string>();
        public static readonly Dictionary<string, EnemyDef> enemies = new Dictionary<string, EnemyDef>();
        public static readonly Dictionary<string, AreaDef> areas = new Dictionary<string, AreaDef>();
        public static readonly List<string> areaKeys = new List<string>();
        public static readonly Dictionary<string, List<Garrison>> garrisons = new Dictionary<string, List<Garrison>>();
        public static readonly Dictionary<string, TraderDef> traders = new Dictionary<string, TraderDef>();
        public static readonly Dictionary<string, QuestDef> quests = new Dictionary<string, QuestDef>();
        public static readonly List<string> questKeys = new List<string>();
        public static readonly List<(string t, string x)> notes = new List<(string, string)>();
        public static readonly List<string> tips = new List<string>();
        public static readonly List<(string name, string[] says)> patrons = new List<(string, string[])>();
        public static readonly Dictionary<string, RecipeDef> recipes = new Dictionary<string, RecipeDef>();
        public static readonly Dictionary<int, BenchDef> bench = new Dictionary<int, BenchDef>();
        public static readonly Dictionary<string, ContDef> containers = new Dictionary<string, ContDef>();
        public static readonly Dictionary<string, BodyDef> bodies = new Dictionary<string, BodyDef>();
        public static readonly Dictionary<string, PropSpec> props = new Dictionary<string, PropSpec>();
        public static readonly Dictionary<string, double[]> contSize = new Dictionary<string, double[]>();
        public static double[] craftEnergy;
        public static double energyMax, energyRegenS, noteChance;
        static readonly Dictionary<string, List<ItemDef>[]> byCat = new Dictionary<string, List<ItemDef>[]>(); static readonly Dictionary<string, double> modLoot = new Dictionary<string, double>(); static readonly List<string> modKinds = new List<string>();
        /// <summary>Какие гнёзда есть у типа оружия: имя гнезда и типа подряд.</summary>
        internal static readonly HashSet<string> modSlots = new HashSet<string>();
        public static bool Ready { get; private set; }

        public static List<(string k, double w)> Weights(J j) { var o = new List<(string, double)>(); if (j != null) foreach (var e in j.obj) o.Add((e.k, e.v.num)); return o; }
        static List<(string, int)> Pairs(J j) { var o = new List<(string, int)>(); foreach (var e in j.arr) o.Add((e[0].str, (int)e[1].num)); return o; }

        /// <summary>Таблицы оружия составлены для вида сверху. От первого лица бой идёт дальше и точнее, поэтому дальность, скорость пули и кучность пересчитываются.</summary>
        static void FirstPerson(ItemDef d)
        {
            string c = d.cls; d.range = Math.Round(d.range * (c == "assault" ? 2.1 : c == "smg" ? 1.9 : c == "sniper" ? 2.6 : c == "shotgun" ? 1.3 : 1.7)); d.speed *= c == "sniper" ? 3 : 3.4; d.spread *= c == "shotgun" ? 0.62 : 0.6; d.noise *= 1.7;
            double k = c == "assault" ? 0.95 : c == "smg" ? 0.6 : c == "pistol" ? 1.9 : c == "shotgun" ? 4.2 : d.rpm > 100 ? 2.4 : 5; string b = d.@base; k *= b == "aks74u" ? 1.12 : b == "m4" ? 0.84 : b == "ppsh" ? 1.05 : b == "mp5" ? 0.8 : b == "glock" ? 0.82 : b == "saiga" ? 0.9 : 1; d.recoil = Math.Round(k * (1.07 - d.tier * 0.07), 2);
            d.ads = c == "pistol" ? 0.15 : c == "smg" ? 0.19 : c == "sniper" ? 0.34 : 0.25; d.draw = c == "pistol" ? 0.36 : c == "smg" ? 0.42 : c == "sniper" ? 0.58 : 0.48;
        }
        /// <summary>Отпечаток таблиц. У клиента и сервера он должен совпадать.</summary>
        public static uint Hash { get; private set; }
        public static void Load(string json)
        {
            if (Ready) return; Hash = 2166136261; foreach (char c in json) if (c != '\r') unchecked { Hash = (Hash ^ c) * 16777619; }
            var r = J.Parse(json);
            tiers = new TierDef[6];
            for (int i = 1; i < 6; i++) { var t = r["TIERS"][i]; tiers[i] = new TierDef { id = i, name = t.S("name"), color = t.S("color"), hex = t.I("hex") }; }
            foreach (var e in r["CLASSES"].obj) classes[e.k] = e.v.str;
            foreach (var e in r["CALIBERS"].obj) calibers[e.k] = e.v.str;
            foreach (var e in r["CATS"].obj) cats[e.k] = e.v.str;
            foreach (var e in r["ITEMS"].obj)
            {
                var v = e.v; var d = new ItemDef
                {
                    id = e.k, @base = v.S("base"), cat = v.S("cat"), slot = v.S("slot"), cls = v.S("cls"), name = v.S("name"), desc = v.S("desc"), cal = v.S("cal"), grade = v.S("grade"),
                    tier = v.I("tier"), w = v.I("w", 1), h = v.I("h", 1), stack = v.I("stack", 1), pellets = v.I("pellets", 1), mag = v.I("mag"), quick = v.I("quick"), gw = v.I("gw"), gh = v.I("gh"),
                    rpm = v.N("rpm"), dmg = v.N("dmg"), reload = v.N("reload"), spread = v.N("spread"), range = v.N("range"), noise = v.N("noise"), speed = v.N("speed"), weight = v.N("weight"), price = v.N("price"),
                    dmgMul = v.N("dmgMul", 1), pen = v.N("pen"), heal = v.N("heal"), dur = v.N("dur"), use = v.N("use"), prot = v.N("prot"), anom = v.N("anom"), carry = v.N("carry"), rate = v.N("rate"), move = v.N("move"),
                    silent = v.B("silent"), seal = v.B("seal"),
                };
                if (v.Has("buff")) { d.buff = new Dictionary<string, double>(); foreach (var b in v["buff"].obj) d.buff[b.k] = b.v.num; }
                if (d.cat == "mod") { d.kind = v.S("kind"); d.fits = v.Strings("fits"); d.fx = new Dictionary<string, double>(); foreach (var b in v["fx"].obj) d.fx[b.k] = b.v.num; d.zoom = d.fx.TryGetValue("zoom", out double z) ? z : 0; foreach (var c in d.fits) modSlots.Add(d.slot + c); if (!modKinds.Contains(d.kind)) modKinds.Add(d.kind); }
                if (d.cat == "weapon") FirstPerson(d); d.index = itemList.Count; items[d.id] = d; itemList.Add(d);
                if (!byCat.TryGetValue(d.cat, out var pool)) byCat[d.cat] = pool = new List<ItemDef>[7];
                (pool[d.tier] ??= new List<ItemDef>()).Add(d);
            }
            foreach (var e in r["WEAPON_TIERS"].obj) { var a = new int[e.v.Count]; for (int i = 0; i < a.Length; i++) a[i] = (int)e.v[i].num; weaponTiers[e.k] = a; }
            foreach (var e in r["ENEMIES"].obj)
            {
                var v = e.v; var a = v["atk"];
                enemies[e.k] = new EnemyDef
                {
                    key = e.k, name = v.S("name"), faction = v.S("faction"), outfit = v.S("outfit"), loot = v.S("loot"), rig = v.S("rig"), tier = v.I("tier"), hp = v.N("hp"), prot = v.N("prot"), speed = v.N("speed"),
                    aim = v.N("aim"), react = v.N("react", 0.3), turn = v.N("turn"), sense = v.N("sense", 27), r = v.N("r"), scale = v.N("scale", 1), guns = v.Strings("guns"),
                    boss = v.B("boss"), loop = v.B("loop"), crawl = v.B("crawl"), cloak = v.B("cloak"),
                    atk = a == null ? null : new AtkDef { dmg = a.N("dmg"), range = a.N("range"), wind = a.N("wind"), cd = a.N("cd"), charge = a.N("charge"), burn = a.N("burn") },
                };
            }
            foreach (var e in r["AREAS"].obj) { areaKeys.Add(e.k); areas[e.k] = new AreaDef { key = e.k, name = e.v.S("name"), @short = e.v.S("short"), desc = e.v.S("desc"), lootTier = e.v.N("lootTier") }; }
            foreach (var e in r["GARRISONS"].obj) { var l = garrisons[e.k] = new List<Garrison>(); foreach (var g in e.v.arr) l.Add(new Garrison { name = g.S("name"), groups = Pairs(g["groups"]) }); }
            foreach (var e in r["TRADERS"].obj) traders[e.k] = new TraderDef { id = e.k, name = e.v.S("name"), role = e.v.S("role"), hello = e.v.S("hello"), buys = e.v.Strings("buys"), buyRate = e.v.N("buyRate"), stock = Pairs(e.v["stock"]) };
            foreach (var e in r["QUESTS"].obj)
            {
                var v = e.v; questKeys.Add(e.k);
                quests[e.k] = new QuestDef { id = e.k, title = v.S("title"), type = v.S("type"), target = v.S("target"), faction = v.S("faction"), area = v.S("area"), item = v.S("item"), text = v.S("text"), n = v.I("n"), money = v.I("money"), items = Pairs(v["items"]) };
            }
            foreach (var e in r["NOTES"].arr) notes.Add((e.S("t"), e.S("x")));
            foreach (var e in r["TIPS"].arr) tips.Add(e.str);
            if (r.Has("PATRONS")) foreach (var e in r["PATRONS"].arr) { var l = new string[e[1].Count]; for (int i = 0; i < l.Length; i++) l[i] = e[1][i].str; patrons.Add((e[0].str, l)); }
            foreach (var e in r["RECIPES"].obj) { var d = recipes[e.k] = new RecipeDef { inputs = Pairs(e.v["inputs"]) }; for (int t = 1; t < 6; t++) d.@out[t] = e.v["out"].Strings(t.ToString()); }
            foreach (var e in r["BENCH_UPGRADES"].obj) bench[int.Parse(e.k)] = new BenchDef { money = e.v.I("money"), items = Pairs(e.v["items"]) };
            craftEnergy = r.Nums("CRAFT_ENERGY"); energyMax = r.N("ENERGY_MAX"); energyRegenS = r.N("ENERGY_REGEN_S"); noteChance = r.N("NOTE_CHANCE");
            foreach (var e in r["CONTAINERS"].obj) containers[e.k] = new ContDef { name = e.v.S("name"), cats = Weights(e.v["cats"]), n0 = (int)e.v["n"][0].num, n1 = (int)e.v["n"][1].num, w = e.v.I("w"), h = e.v.I("h"), boost = e.v.N("boost"), note = e.v.N("note", -1) };
            foreach (var e in r["BODY_LOOT"].obj) bodies[e.k] = new BodyDef { tier = e.v.N("tier"), gun = e.v.N("gun"), armor = e.v.N("armor"), pack = e.v.N("pack"), cats = Weights(e.v["cats"]), n0 = (int)e.v["n"][0].num, n1 = (int)e.v["n"][1].num };
            foreach (var e in r["PROPS"].obj)
            {
                if (e.v.IsNull) { props[e.k] = null; continue; }
                var c = e.v.Nums("c"); var b = e.v.Nums("b"); var off = e.v.Nums("off");
                props[e.k] = c != null ? new PropSpec { round = true, r = c[0], h = c[1] } : new PropSpec { hx = b[0], hy = b[1], h = b[2], ox = off?[0] ?? 0, oy = off?[1] ?? 0 };
            }
            if (r.Has("MOD_LOOT")) foreach (var e in r["MOD_LOOT"].obj) modLoot[e.k] = e.v.num;
            foreach (var e in r["CONT_SIZE"].obj) contSize[e.k] = new[] { e.v[0].num, e.v[1].num, e.v[2].num };
            Ready = true;
        }

        /* ---------- Добыча ---------- */
        static readonly double[] FALL = { 0.5, 0.31, 0.14, 0.05 }; // шанс отклониться от уровня области
        public static int RollTier(Rng rng, double b)
        {
            int lo = (int)Math.Floor(b), t0 = rng.Chance(b - lo) ? lo + 1 : lo;
            double v = rng.F(); int d = 0;
            while (d < FALL.Length - 1 && v > FALL[d]) { v -= FALL[d]; d++; }
            return Math.Max(1, Math.Min(5, t0 + (rng.Chance(0.68) ? -d : d)));
        }
        public static Roll RollCat(Rng rng, string cat, int tier)
        {
            if (!byCat.TryGetValue(cat, out var pool)) return null;
            // Ближайший непустой тир не выше заданного, иначе ближайший выше
            int t = tier;
            while (t > 0 && pool[t] == null) t--;
            if (t == 0) { t = tier; while (t < 6 && pool[t] == null) t++; }
            if (pool[t] == null) return null;
            var d = rng.Pick(pool[t]); int n = 1;
            if (d.cat == "ammo") n = rng.Int((int)Math.Ceiling(d.stack * 0.25), (int)Math.Ceiling(d.stack * 0.75));
            else if (d.cat == "res") n = rng.Int(1, 3);
            else if (d.stack > 1) n = rng.Int(1, 2);
            return new Roll { id = d.id, n = n };
        }
        public static List<Roll> RollContainer(Rng rng, string type, double areaTier)
        {
            var c = containers[type]; var o = new List<Roll>(); int count = rng.Int(c.n0, c.n1);
            for (int i = 0; i < count; i++) { string cat = rng.Weighted(c.cats); var it = RollCat(rng, cat, RollTier(rng, areaTier + c.boost * 0.6)); if (it != null) o.Add(it); }
            if (rng.Chance(c.note >= 0 ? c.note : noteChance)) o.Add(new Roll { note = rng.Int(0, notes.Count - 1) });
            return o;
        }
        /// <summary>Обвесы в ящике или на теле. Бросаются отдельно от остальной добычи: та сверяется с браузерной версией, где обвесов нет.</summary>
        public static IEnumerable<Roll> RollMods(Rng rng, string key, double tier)
        {
            if (!modLoot.TryGetValue(key, out double p)) yield break; if (containers.TryGetValue(key, out var c)) tier += c.boost * 0.6;
            for (; rng.Chance(p); p *= 0.5) { int t = Math.Max(2, RollTier(rng, tier)); string kind = rng.Pick(modKinds); yield return new Roll { id = rng.Pick(byCat["mod"][t].FindAll(d => d.kind == kind)).id }; }
        }
        public static List<Roll> RollBody(Rng rng, string key)
        {
            var b = bodies[key]; var o = new List<Roll>(); int n = rng.Int(b.n0, b.n1);
            for (int i = 0; i < n; i++) { string cat = rng.Weighted(b.cats); var it = RollCat(rng, cat, RollTier(rng, b.tier)); if (it != null) o.Add(it); }
            return o;
        }
    }

    public sealed class Roll { public string id; public int n = 1, note = -1; }
}
