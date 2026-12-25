// Сохранение в файлы. Профиль пишется в баре после каждого действия и в конце рейда, идущий рейд лежит в отдельном файле.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace S20.Sim
{
    public static class SaveFormat
    {
        public const int VERSION = 1;

        /* ---------- Запись ---------- */
        internal sealed class W
        {
            readonly StringBuilder b = new StringBuilder(); bool first = true;
            /// <summary>uids: писать номера предметов, они нужны только в сети. noMag: не писать патроны в магазине.</summary>
            public bool uids, noMag;
            W Sep() { if (!first) b.Append(','); first = false; return this; }
            public W Key(string k) { Sep(); Text(k); b.Append(':'); first = true; return this; }
            public W Open(char c) { Sep(); b.Append(c); first = true; return this; }
            public W Close(char c) { b.Append(c); first = false; return this; }
            public W Num(double v) { Sep(); b.Append(v.ToString("R", CultureInfo.InvariantCulture)); return this; }
            /// <summary>Вставляет готовый JSON.</summary>
            public W Raw(string json) { Sep(); b.Append(json); return this; }
            public W Str(string s) { Sep(); if (s == null) b.Append("null"); else Text(s); return this; }
            void Text(string s)
            {
                b.Append('"');
                foreach (char c in s) { if (c == '"' || c == '\\') b.Append('\\').Append(c); else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); }
                b.Append('"');
            }
            public override string ToString() => b.ToString();
        }
        internal static void Write(W w, Item it)
        {
            if (it == null) { w.Str(null); return; }
            w.Open('{').Key("id").Str(it.id).Key("n").Num(it.n).Key("x").Num(it.x).Key("y").Num(it.y).Key("r").Num(it.r);
            if (w.uids) w.Key("u").Str(it.uid); if (it.magId != null && !w.noMag) { if (it.mag > 0) w.Key("mag").Num(it.mag); w.Key("magId").Str(it.magId); } if (it.hid) w.Key("hid").Num(1); if (it.fold) w.Key("fold").Num(1); if (it.mods != null) { w.Key("mods"); Write(w, it.mods); }
            if (it.grid != null) { w.Key("items"); Write(w, it.grid); }
            w.Close('}');
        }
        internal static void Write(W w, Grid g) { w.Open('['); foreach (var o in g.items) Write(w, o); w.Close(']'); }
        internal static void Write(W w, string[] list) { w.Open('['); foreach (var s in list) w.Str(s); w.Close(']'); }
        static void Write(W w, Dictionary<string, double> d) { w.Open('{'); foreach (var e in d) w.Key(e.Key).Num(e.Value); w.Close('}'); }

        public static string ToJson(Profile p)
        {
            var w = new W(); w.Open('{').Key("v").Num(VERSION); w.Key("stash"); Write(w, p.stash); Bags(w, p); Stats(w, p); w.Key("sets"); Sets(w, p); return w.Close('}').ToString();
        }
        /// <summary>То, что на игроке: снаряжение, карманы, быстрые слоты.</summary>
        internal static void Bags(W w, Profile p)
        {
            Worn(w, p.pockets, p.equip, p.quick);
        }
        static void Worn(W w, Grid pockets, Dictionary<string, Item> equip, string[] quick)
        {
            w.Key("pockets"); Write(w, pockets); w.Key("equip").Open('{'); foreach (var s in Profile.SLOTS) { w.Key(s); Write(w, equip[s]); } w.Close('}'); w.Key("quick"); Write(w, quick);
        }
        /// <summary>Комплекты из гардероба. Записаны так же, как вещи на игроке.</summary>
        internal static void Sets(W w, Profile p) { w.Open('['); foreach (var s in p.sets) { w.Open('{').Key("name").Str(s.name); Worn(w, s.pockets, s.equip, s.quick); w.Close('}'); } w.Close(']'); }
        internal static void ReadSets(Profile p, J j)
        {
            p.sets = new List<Preset>(); if (j?.arr == null) return; var q = new Profile();
            foreach (var e in j.arr) if (e.obj != null && p.sets.Count < Profile.SETS_MAX) { ReadBags(q, e); p.sets.Add(new Preset { name = Preset.Clean(e.S("name")) ?? "Комплект " + (p.sets.Count + 1), pockets = q.pockets, equip = new Dictionary<string, Item>(q.equip), quick = q.quick }); }
        }
        /// <summary>Деньги, ремесло, наряды, счётчики.</summary>
        internal static void Stats(W w, Profile p)
        {
            w.Key("money").Num(p.money).Key("energy").Num(Math.Round(p.energy, 3)).Key("energyAt").Num(Math.Round(p.energyAt)).Key("bench").Num(p.bench);
            w.Key("craft"); Write(w, p.craft);
            w.Key("notes").Open('['); foreach (int i in p.notes) w.Num(i); w.Close(']');
            if (p.lost != null) w.Key("lost").Open('{').Key("gun").Str(p.lost.gun).Key("armor").Str(p.lost.armor).Key("pack").Str(p.lost.pack).Close('}');
            w.Key("active").Open('['); foreach (var a in p.active) w.Open('{').Key("id").Str(a.id).Key("prog").Num(a.prog).Close('}'); w.Close(']');
            w.Key("done").Open('{'); foreach (var d in p.done) w.Key(d.Key).Num(d.Value); w.Close('}');
            w.Key("offer").Open('['); foreach (var o in p.offer) w.Str(o); w.Close(']');
            w.Key("raids").Num(p.raids).Key("outs").Num(p.outs).Key("deaths").Num(p.deaths).Key("kills").Num(p.kills).Key("earned").Num(p.earned);
        }

        /* ---------- Чтение: незнакомые предметы пропускаются, остальное ложится как лежало ---------- */
        /// <summary>Вещи, которых в игре больше нет, и их цена. За них из старой записи возвращаются деньги.</summary>
        static readonly Dictionary<string, double> GONE = new Dictionary<string, double> { ["binoc_1"] = 2800 };
        static double Refund(J j)
        {
            if (j?.arr != null) { double s = 0; foreach (var e in j.arr) s += Refund(e); return s; } if (j?.obj == null) return 0;
            string id = j.S("id") ?? ""; double back = GONE.TryGetValue(id, out double v) ? v * j.I("n", 1) : 0;
            // Раньше магазин у старших рангов был больше. Патроны, которые в чистое оружие уже не лезут, возвращаются деньгами
            if (Data.items.TryGetValue(id, out var d) && d.cat == "weapon" && Data.items.TryGetValue(j.S("magId") ?? "", out var a)) back += Math.Max(0, j.I("mag") - Mods.Cap(d, Mods.Read(d, j["mods"]))) * a.price; return back + Refund(j["items"]);
        }
        internal static Item ReadItem(J j)
        {
            string id = j?.S("id"); if (id == null || !Data.items.TryGetValue(id, out var d)) return null;
            var it = new Item(id, U.Clamp(j.I("n", 1), 1, d.stack)) { x = j.I("x"), y = j.I("y"), r = j.I("r") != 0 ? 1 : 0, hid = j.I("hid") != 0 }; string m = j.S("magId");
            if (d.cat == "weapon") it.mods = Mods.Read(d, j["mods"]); if (m != null && Data.items.ContainsKey(m) && d.mag > 0) { it.mag = U.Clamp(j.I("mag"), 0, it.gun.mag); it.magId = m; }
            if (it.grid != null) { ReadGrid(it.grid, j["items"]); it.fold = j.I("fold") != 0 && it.CanFold; }
            it.uid = j.S("u") ?? it.uid; return it;
        }
        internal static void ReadGrid(Grid g, J j)
        {
            if (j?.arr == null) return; var loose = new List<Item>();
            foreach (var e in j.arr) { var it = ReadItem(e); if (it == null) continue; if (g.Fits(it, it.x, it.y, it.r)) g.Place(it, it.x, it.y, it.r); else loose.Add(it); }
            foreach (var it in loose) g.Add(it);
        }
        static void ReadMap(Dictionary<string, double> d, J j) { if (j?.obj != null) foreach (var e in j.obj) if (e.v.isNum) d[e.k] = e.v.num; }

        public static Profile FromJson(string text) => FromJson(J.Parse(text));
        public static Profile FromJson(J j)
        {
            if (j?.obj == null || !j.Has("equip") || !j.Has("stash")) throw new FormatException("это не профиль игры");
            var p = new Profile(); ReadStats(p, j); p.money += Refund(j["stash"]) + Refund(j["pockets"]); foreach (var s in Profile.SLOTS) p.money += Refund(j["equip"][s]);
            ReadGrid(p.stash, j["stash"]); ReadBags(p, j); ReadSets(p, j["sets"]); return p;
        }
        /// <summary>Кладёт прочитанное в новые сетки, прежние вещи на игроке заменяются целиком.</summary>
        internal static void ReadBags(Profile p, J j)
        {
            p.pockets = new Grid(p.pockets.w, p.pockets.h); ReadGrid(p.pockets, j["pockets"]);
            foreach (var s in Profile.SLOTS) { var it = ReadItem(j["equip"]?[s]); if (it != null) { it.x = it.y = it.r = 0; it.fold = false; } p.equip[s] = it; }
            p.quick = new string[Profile.QUICK_MAX]; var q = j["quick"]; for (int i = 0; q?.arr != null && i < Math.Min(p.quick.Length, q.Count); i++) if (q[i].str != null && Data.items.ContainsKey(q[i].str)) p.quick[i] = q[i].str;
        }
        internal static void ReadStats(Profile p, J j)
        {
            p.money = j.N("money"); p.energy = j.N("energy"); p.energyAt = Math.Min(j.N("energyAt"), U.Now()); p.bench = U.Clamp(j.I("bench", 1), 1, 5); p.raids = j.I("raids"); p.outs = j.I("outs"); p.deaths = j.I("deaths"); p.kills = j.I("kills"); p.earned = j.N("earned");
            p.craft.Clear(); p.active.Clear(); p.done.Clear(); p.lost = null; ReadMap(p.craft, j["craft"]); // «wear» из старых записей больше не нужен: ветки ношения нет
            p.notes.Clear(); if (j.Has("notes")) foreach (var e in j["notes"].arr) if (e.num >= 0 && e.num < Data.notes.Count && !p.notes.Contains((int)e.num)) p.notes.Add((int)e.num);
            var l = j["lost"]; if (l?.obj != null) p.lost = new LostKit { gun = Known(l.S("gun")) ?? "pm_1", armor = Known(l.S("armor")), pack = Known(l.S("pack")) };
            if (j.Has("active")) foreach (var e in j["active"].arr) if (Data.quests.ContainsKey(e.S("id") ?? "")) p.active.Add(new QuestState { id = e.S("id"), prog = e.I("prog") });
            if (j.Has("done")) foreach (var e in j["done"].obj) if (Data.quests.ContainsKey(e.k)) p.done[e.k] = (int)e.v.num;
            p.offer.Clear(); if (j.Has("offer")) foreach (var e in j["offer"].arr) if (e.str != null && Data.quests.ContainsKey(e.str)) p.offer.Add(e.str);
        }
        static string Known(string id) => id != null && Data.items.ContainsKey(id) ? id : null;
    }

    /// <summary>Один файл на профиль. Сначала пишется временный файл, прошлая запись остаётся рядом как .bak.</summary>
    public sealed class FileStore : IStore
    {
        readonly string dir; public string Error { get; private set; }
        /// <summary>Писать профили в стороне от игры. Нужно общему серверу: диск не должен задерживать рейд.</summary>
        public bool background;
        public FileStore(string dir) { this.dir = dir; }
        string Path(string id) => System.IO.Path.Combine(dir, id + ".json");
        public bool Has(string id) => File.Exists(Path(id)) || File.Exists(Path(id) + ".bak");

        /* ---------- Идущий рейд ---------- */
        Task queue = Task.CompletedTask; string RaidPath(string id) => System.IO.Path.Combine(dir, id + ".raid.json");
        /// <summary>Ждёт, пока на диск ляжет всё отданное на запись.</summary>
        public void Flush() => queue.Wait();
        public string LoadRaid(string id) { Flush(); try { return File.Exists(RaidPath(id)) ? File.ReadAllText(RaidPath(id)) : null; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Error = "Файл рейда не читается: " + e.Message; return null; } }
        /// <summary>Пишет в стороне от игры, чтобы диск не задерживал кадр. null удаляет запись.</summary>
        public void SaveRaid(string id, string json)
        {
            string f = RaidPath(id), tmp = f + ".tmp"; queue = queue.ContinueWith(_ =>
            {
                try
                {
                    if (json == null) { File.Delete(f); return; }
                    Directory.CreateDirectory(dir); File.WriteAllText(tmp, json); if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Error = "Не удалось записать рейд: " + e.Message; }
            }, TaskScheduler.Default);
        }

        public Profile Load(string id)
        {
            if (background) Flush(); string f = Path(id);
            foreach (var path in new[] { f, f + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try { return SaveFormat.FromJson(File.ReadAllText(path)); }
                catch (Exception e) { Error = "Файл сохранения не читается: " + e.Message; try { File.Copy(path, path + ".broken", true); } catch (IOException) { } }
            }
            return null;
        }
        public void Save(string id, Profile p) { string text = SaveFormat.ToJson(p); if (background) queue = queue.ContinueWith(_ => Save(id, text), TaskScheduler.Default); else Save(id, text); }
        void Save(string id, string text)
        {
            string f = Path(id), tmp = f + ".tmp";
            try
            {
                Directory.CreateDirectory(dir); File.WriteAllText(tmp, text);
                if (File.Exists(f)) File.Replace(tmp, f, f + ".bak"); else File.Move(tmp, f);
                Error = null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Error = "Не удалось записать сохранение: " + e.Message; }
        }
    }
}
