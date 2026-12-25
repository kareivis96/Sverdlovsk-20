// Запись идущего рейда. Карту полностью задаёт seed, поэтому хранится только то, что успело измениться: время, враги, контейнеры, игрок.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    /// <summary>Прерванный рейд, как его видит меню.</summary>
    public sealed class RaidInfo { public double t, hp; public string area; public int kills; }

    public sealed partial class RaidRoom
    {
        public const int SNAP = 2;
        /// <summary>Отпечаток карты. Если после обновления игры seed даёт другую карту, старая запись к ней не подойдёт.</summary>
        static string Print(MapData m) => $"{m.props.Count}.{m.walls.Count}.{m.conts.Count}.{m.spawns.Count}.{Math.Round(m.start.x * 100)}.{Math.Round(m.start.y * 100)}";
        static double R(double v) => Math.Round(v, 3);

        public string Snapshot(Player me)
        {
            var cl = me.climb; var w = new SaveFormat.W(); w.Open('{').Key("v").Num(SNAP).Key("seed").Num(map.seed).Key("map").Str(Print(map)).Key("t").Num(R(t)).Key("ids").Num(ids).Key("rng").Num(rng.State).Key("warned").Num(warned).Key("probeT").Num(R(probeT)).Key("hootT").Num(R(hootT)).Key("probe").Num(probe?.id ?? -1).Key("opened").Num(exitsOpen ? 1 : 0).Key("weather").Str(map.weather);
            w.Key("profile").Raw(SaveFormat.ToJson(me.p));
            w.Key("me").Open('{').Key("x").Num(R(cl?.x0 ?? me.x)).Key("y").Num(R(cl?.y0 ?? me.y)).Key("z").Num(R(cl?.z0 ?? me.z)).Key("yaw").Num(R(me.yaw)).Key("pitch").Num(R(me.pitch)).Key("crouch").Num(R(me.crouch)).Key("hp").Num(R(me.hp)).Key("stam").Num(R(me.stam)).Key("burn").Num(R(me.burn)).Key("infect").Num(R(me.infect)).Key("active").Str(me.active).Key("area").Str(me.area?.key).Key("value").Num(R(me.entryValue)).Key("enterT").Num(R(me.enterT));
            if (me.heal != null) w.Key("healT").Num(R(me.heal.t)).Key("healR").Num(R(me.heal.rate));
            w.Key("buffs").Open('['); foreach (var b in me.buffs) w.Open('{').Key("id").Str(b.id).Key("t").Num(R(b.t)).Close('}'); w.Close(']');
            w.Key("kills").Num(me.run.kills).Key("notes").Num(me.run.notes).Key("dealt").Num(R(me.run.dealt));
            w.Close('}');
            w.Key("npcs").Open('['); foreach (var n in npcs) Write(w, n); w.Close(']'); w.Key("conts").Open('['); foreach (var c in conts) Write(w, c); w.Close(']');
            w.Key("marks").Open('['); foreach (var m in marks) w.Open('{').Key("id").Num(m.id).Key("quest").Str(m.quest).Key("item").Str(m.item).Key("area").Str(m.area).Key("x").Num(R(m.x)).Key("y").Num(R(m.y)).Close('}'); w.Close(']');
            return w.Close('}').ToString();
        }
        internal static void Write(SaveFormat.W w, Npc n)
        {
            void P(string k, Pt p) { if (p != null) w.Key(k).Open('[').Num(R(p.x)).Num(R(p.y)).Close(']'); } void F(string k, bool v) { if (v) w.Key(k).Num(1); } void N(string k, double v, double def = 0) { if (R(v) != def) w.Key(k).Num(R(v)); }
            w.Open('{').Key("id").Num(n.nid).Key("type").Str(n.type).Key("x").Num(R(n.x)).Key("y").Num(R(n.y)).Key("yaw").Num(R(n.yaw)); P("home", n.home); N("roam", n.roam); if (n.area != null) w.Key("area").Str(n.area); if (n.gunId != null) w.Key("gun").Str(n.gunId);
            if (n.kit != null) w.Key("kit").Open('{').Key("gun").Str(n.kit.gun).Key("armor").Str(n.kit.armor).Key("pack").Str(n.kit.pack).Close('}');
            if (n.dead) { w.Key("dead").Num(R(n.deadT)).Close('}'); return; }
            // Бой с другими врагами не записывается: он начнётся сам, как только они снова увидят друг друга
            w.Key("hp").Num(R(n.hp)); N("mag", n.mag); N("reload", Math.Max(0, n.reload)); w.Key("state").Str(n.target != null && !(n.target is Player) ? "return" : n.state); F("tgt", n.target is Player); P("last", n.last); P("dest", n.dest); N("aware", n.aware); N("alertT", n.alertT); N("lostT", n.lostT); N("cloak", n.cloak, 1); N("wait", n.wait); F("queue", n.queue); F("hunt", n.hunt); F("side", n.side); if (n.loopA != null) w.Key("loopA").Num(R(n.loopA.Value)); w.Close('}');
        }
        internal static void Write(SaveFormat.W w, Cont c)
        {
            w.Open('{').Key("id").Num(c.id).Key("type").Str(c.type).Key("name").Str(c.name).Key("x").Num(R(c.x)).Key("y").Num(R(c.y)).Key("rot").Num(R(c.rot)); if (c.tier != 0) w.Key("tier").Num(c.tier); if (c.area != null) w.Key("area").Str(c.area); if (c.body != null) w.Key("body").Str(c.body); if (c.born != 0) w.Key("born").Num(R(c.born)); if (c.z != null) w.Key("z").Num(R(c.z.Value));
            if (c.note >= 0) w.Key("note").Num(c.note); if (c.searched) w.Key("searched").Num(1); if (c.opened) w.Key("opened").Num(1); w.Key("w").Num(c.grid.w).Key("h").Num(c.grid.h).Key("items"); SaveFormat.Write(w, c.grid); w.Close('}');
        }

        /// <summary>Читает запись, не собирая карту. null, если она испорчена или от другой версии.</summary>
        public static (RaidInfo info, Profile p)? Peek(J j)
        {
            var m = j?["me"]; if (m?.obj == null || j.I("v") != SNAP || !(m.N("hp") > 0) || j["npcs"]?.arr == null || j["conts"]?.arr == null || !j.Has("map")) return null;
            return (new RaidInfo { t = j.N("t"), hp = m.N("hp"), area = m.S("area"), kills = m.I("kills") }, SaveFormat.FromJson(j["profile"]));
        }
        /// <summary>Восстанавливает рейд. null, если карта с этим seed теперь другая.</summary>
        public static RaidRoom Restore(J j, Func<int, MapData> gen, string who, Profile p, out Player me)
        {
            me = null; var map = gen((int)j.N("seed")); if (Print(map) != j.S("map")) return null; var r = new RaidRoom(map); var m = j["me"];
            r.t = j.N("t"); r.exitsOpen = r.t >= EXIT_OPEN || j.I("opened") != 0; if (j.S("weather") is { } sky && sky != map.weather) { map.weather = sky; r.sight = Sight(sky); } r.warned = j.I("warned"); r.probeT = j.N("probeT"); r.hootT = j.N("hootT");
            me = r.AddPlayer(who, p); me.x = me.px = m.N("x"); me.y = me.py = m.N("y"); me.z = me.pz = m.N("z"); me.yaw = me.face = me.pface = me.input.yaw = m.N("yaw"); me.pitch = me.input.pitch = m.N("pitch"); me.crouch = me.pcrouch = m.N("crouch"); me.input.crouch = me.crouch > 0.5; me.hp = Math.Min(100, m.N("hp")); me.stam = U.Clamp(m.N("stam"), 0, 100); me.burn = m.N("burn"); me.infect = m.N("infect"); me.entryValue = m.N("value"); me.enterT = m.N("enterT");
            string act = m.S("active"); if (act != null && p.equip.TryGetValue(act, out var held) && held != null) me.active = act; string ar = m.S("area"); me.area = map.areas.Find(a => a.key == ar);
            if (m.Has("healT")) me.heal = new HealState { t = m.N("healT"), rate = m.N("healR") }; foreach (var b in m["buffs"].arr) if (Data.items.TryGetValue(b.S("id") ?? "", out var d) && d.buff != null) me.buffs.Add(new Buff { id = d.id, buff = d.buff, t = b.N("t"), dur = d.dur });
            me.run = new RunStats { kills = m.I("kills"), notes = m.I("notes"), dealt = m.N("dealt") };

            r.npcs.Clear(); foreach (var o in j["npcs"].arr) { var n = ReadNpc(r, o, me); if (n != null) r.npcs.Add(n); }
            r.conts.Clear(); foreach (var o in j["conts"].arr) r.conts.Add(ReadCont(o));
            int pr = j.I("probe", -1); r.probe = r.conts.Find(c => c.id == pr);
            foreach (var o in j["marks"].arr) if (Data.items.ContainsKey(o.S("item") ?? "")) r.marks.Add(new Mark { id = o.I("id"), quest = o.S("quest"), item = o.S("item"), area = o.S("area"), who = who, x = o.N("x"), y = o.N("y") });
            me.st = p.Derive(me.buffs); r.ids = j.I("ids"); r.rng.State = (uint)j.N("rng"); r.events.Clear(); return r;
        }
        internal static Cont ReadCont(J o)
        {
            var c = new Cont { id = o.I("id"), type = o.S("type"), name = o.S("name"), x = o.N("x"), y = o.N("y"), rot = o.N("rot"), tier = o.I("tier"), area = o.S("area"), body = o.S("body"), born = o.N("born"), note = o.I("note", -1), searched = o.I("searched") != 0, opened = o.I("opened") != 0, grid = new Grid(o.I("w", 8), o.I("h", 8)) };
            if (o.Has("z")) c.z = o.N("z"); if (c.note >= Data.notes.Count) c.note = -1; SaveFormat.ReadGrid(c.grid, o["items"]); return c;
        }
        internal static Npc ReadNpc(RaidRoom r, J o, Player me)
        {
            string type = o.S("type"), gun = o.S("gun"); if (type == null || !Data.enemies.ContainsKey(type) || (gun != null && !Data.items.ContainsKey(gun))) return null; Pt P(string k) { var a = o[k]?.arr; return a != null && a.Count == 2 ? new Pt(a[0].num, a[1].num) : null; } var k0 = o["kit"];
            var n = Ai.Make(r, new Spawn { type = type, x = o.N("x"), y = o.N("y"), face = o.N("yaw"), roam = o.N("roam"), area = o.S("area"), gun = gun, queue = o.I("queue") != 0, hunt = o.I("hunt") != 0, kit = k0?.obj != null ? new LostKit { gun = k0.S("gun"), armor = k0.S("armor"), pack = k0.S("pack") } : null });
            n.nid = o.I("id"); n.id = n.nid.ToString(); n.home = P("home") ?? n.home; if (o.Has("dead")) { n.dead = true; n.hp = 0; n.deadT = o.N("dead"); return n; }
            n.hp = o.N("hp", n.maxhp); n.mag = o.I("mag"); n.reload = o.N("reload"); n.state = o.S("state") ?? "idle"; n.last = P("last"); n.dest = P("dest"); n.aware = o.N("aware"); n.alertT = o.N("alertT"); n.lostT = o.N("lostT"); n.cloak = o.N("cloak", 1); n.wait = o.N("wait"); n.side = o.I("side") != 0; if (o.Has("loopA")) n.loopA = o.N("loopA");
            // Кто дрался с игроком, продолжит драться, но даст ему секунду осмотреться
            if (o.I("tgt") != 0) { n.target = me; n.react = Math.Max(1, n.d.react); n.cd = Math.Max(n.cd, 1); } return n;
        }
        /// <summary>Смерть в Периметре: всё, что было с собой, потеряно. В другом рейде эти вещи может носить Дублёр.</summary>
        public static void Strip(Profile pr)
        {
            var w = pr.Armed("w1") ? pr.equip["w1"] : pr.Armed("w2") ? pr.equip["w2"] : null;
            if (w != null || pr.equip["armor"] != null) pr.lost = new LostKit { gun = w?.id ?? "pm_1", armor = pr.equip["armor"]?.id, pack = pr.equip["pack"]?.id };
            foreach (var s in Profile.SLOTS) pr.equip[s] = null; pr.pockets.items.Clear(); pr.deaths++;
        }
    }
}