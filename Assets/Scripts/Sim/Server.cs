// Сервер игры: принимает команды по идентификатору игрока, сам меняет профиль и комнату, наружу отдаёт события.
// Сейчас живёт в одном процессе с клиентом. Для сетевой версии этот же класс запускается отдельной программой.
using System;
using System.Collections.Generic;
using System.Linq;

namespace S20.Sim
{
    public interface IStore
    {
        Profile Load(string id); void Save(string id, Profile p);
        /// <summary>Запись идущего рейда. null значит, что её нет.</summary>
        string LoadRaid(string id); void SaveRaid(string id, string json); void Flush();
    }
    /// <summary>Хранит профили в памяти до закрытия игры.</summary>
    public sealed class MemoryStore : IStore
    {
        readonly Dictionary<string, Profile> m = new Dictionary<string, Profile>();
        public Profile Load(string id) => m.TryGetValue(id, out var p) ? p.Clone() : null;
        public void Save(string id, Profile p) => m[id] = p.Clone();
        readonly Dictionary<string, string> raids = new Dictionary<string, string>(); public void Flush() { }
        public string LoadRaid(string id) => raids.TryGetValue(id, out var s) ? s : null;
        public void SaveRaid(string id, string json) { if (json == null) raids.Remove(id); else raids[id] = json; }
    }
    public sealed class Session
    {
        public string id; public Profile profile; public Room room; public Player me;
        /// <summary>Прерванный рейд. Пока игрок не вернулся в него и не отказался, другие команды не принимаются.</summary>
        public RaidInfo raid; internal J snap; internal double savedT, savedHp;
        /// <summary>Что сказать игроку при входе, если запись рейда не прочиталась.</summary>
        public string notice;
    }
    public sealed class Cmd
    {
        public string t, a, slot, id, trader, dest = "pack", key, @base; public int i, tier; public int? seed; public Loc from, to;
        public List<(string id, int n)> buy = new List<(string, int)>(); public List<(string c, string uid, int n)> sell = new List<(string, string, int)>(); public List<string> order;
    }

    public sealed class GameServer
    {
        public const double TICK = 1.0 / 60, RAID_SAVE = 5;
        readonly IStore store; readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>(); static readonly Random rnd = new Random();
        /// <summary>Какую карту собирать для рейда. По умолчанию полная карта на четыре области.</summary>
        public Func<int, MapData> raidMap = MapGen.GenerateRaid;
        public GameServer(IStore store) { this.store = store; }

        public Session Join(string id) { var s = new Session { id = id }; sessions[id] = s; Back(s, store.LoadRaid(id)); return s; }
        void Save(Session s) => store.Save(s.id, s.profile);
        /// <summary>Игрок в баре с последним записанным профилем. Если рейд прерван, сессия ждёт решения.</summary>
        void Back(Session s, string raid)
        {
            s.profile = store.Load(s.id) ?? Profile.Create(); s.raid = null; s.snap = null; s.notice = null; bool bad = false;
            // Счётчик рейдов в записи больше, чем в профиле, только пока рейд не закончен. Запись законченного рейда не воскреснет
            if (raid != null) try { var j = J.Parse(raid); var q = RaidRoom.Peek(j); bad = q == null; if (!bad && q.Value.p.raids > s.profile.raids) { s.raid = q.Value.info; s.snap = j; } } catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException || e is ArgumentException || e is NullReferenceException) { bad = true; }
            if (bad) s.notice = "Запись прерванного рейда не прочиталась. Снаряжение вернулось к вам."; if (raid != null && s.raid == null) store.SaveRaid(s.id, null); ToBar(s, false);
        }
        void ToBar(Session s, bool keep = true) { s.room = new BarRoom(); s.me = s.room.AddPlayer(s.id, s.profile); if (keep) { Save(s); store.SaveRaid(s.id, null); } }
        void ToRaid(Session s, int seed) { var r = new RaidRoom(raidMap(seed)); s.room = r; s.me = r.AddPlayer(s.id, s.profile); r.Enter(s.me); SaveRaid(s); }
        string SaveRaid(Session s) { var text = ((RaidRoom)s.room).Snapshot(s.me); s.savedT = s.room.t; s.savedHp = s.me.hp; store.SaveRaid(s.id, text); return text; }
        static bool Alive(Session s) => s.room is RaidRoom && s.me.summary == null && !s.me.dead;
        public void Tick(double dt)
        {
            foreach (var r in sessions.Values.Select(s => s.room).Distinct().ToList()) r.Step(dt);
            foreach (var s in sessions.Values)
            {
                if (s.me.summary != null && !s.me.saved) { s.me.saved = true; Save(s); store.SaveRaid(s.id, null); }
                // Раз в несколько секунд, а под огнём чаще: закрыв игру, рану не отменить
                else if (Alive(s) && (s.room.t - s.savedT >= RAID_SAVE || (s.me.hp < s.savedHp - 0.5 && s.room.t - s.savedT >= 1))) SaveRaid(s);
            }
        }
        /// <summary>Перед закрытием игры: записывает идущие рейды и дожидается диска.</summary>
        public void Shutdown() { foreach (var s in sessions.Values) if (Alive(s)) SaveRaid(s); store.Flush(); }
        public PlayerInput Input(string id) => sessions[id].me.input;

        /// <summary>Все изменения состояния проходят здесь.</summary>
        public Res Command(string id, Cmd c)
        {
            var s = sessions[id]; var p = s.profile; var room = s.room; var me = s.me; bool bar = room.kind == "bar"; var loot = me.open;
            Res Saved(Res r) { if (bar && r.ok) Save(s); return r; }
            if (me.dead && c.t != "leave") return Res.Err("Вы мертвы"); if (s.raid != null && c.t != "resume" && c.t != "abandon" && c.t != "reset") return Res.Err("Сначала решите, что делать с прерванным рейдом");
            switch (c.t)
            {
                case "action": if (c.a == "roll") room.StartRoll(me); else if (c.a == "reload") room.StartReload(me); else if (c.a == "slot") room.SelectSlot(me, c.slot); else if (c.a == "quick") room.UseQuick(me, c.i); else if (c.a == "cancel") room.CancelUse(me); return Res.Ok();
                case "interact": return room is RaidRoom rr ? rr.Interact(me) : new Res { ok = true, act = room.Nearest(me) };
                case "close": me.open = null; return Res.Ok();
                case "move":
                    {
                        if (loot != null && c.from.c == "loot" && loot.grid.Find(c.from.uid)?.hid == true) return Res.Err("Сначала осмотрите");
                        var r = p.Move(c.from, c.to, loot, !bar);
                        if (r.ok) { if (loot != null) loot.stamp++; if (c.from.slot == me.active || c.to.slot == me.active) { me.reload = null; me.cd = 0.3; } Cleanup(room); }
                        return Saved(r);
                    }
                case "split": return Saved(p.Split(c.from, loot));
                case "unload": { var it = c.from.c == "equip" ? p.equip[c.from.slot] : p.GridOf(c.from.c, loot)?.Find(c.from.uid); if (it == null) return Res.Err("Предмета уже нет"); me.reload = null; return Saved(p.Unload(it)); }
                case "drop":
                    {
                        if (bar) return Res.Err("В баре мусорить нельзя, Люба следит");
                        if (c.from.c == "equip") { if (c.from.slot == "pack") return room.DropPack(me) ? Res.Ok() : Res.Err("Рюкзака нет"); var q = p.equip[c.from.slot]; if (q == null) return Res.Err("Слот пуст"); p.equip[c.from.slot] = null; q.r = 0; room.DropNear(me, q); return Res.Ok(); }
                        var g = p.GridOf(c.from.c, loot); var it = g?.Find(c.from.uid); if (it == null || it.hid) return Res.Err("Предмета уже нет"); g.Take(it.uid); room.DropNear(me, it); return Res.Ok();
                    }
                case "use":
                    {
                        // Применить можно и то, что лежит в открытом ящике или у тела: перекладывать к себе не нужно
                        var g = p.GridOf(c.from.c, loot); var it = g?.Find(c.from.uid); if (it == null) return Res.Err("Предмета уже нет"); if (it.hid) return Res.Err("Сначала осмотрите");
                        return room.UseItem(me, it.id, it, g, c.from.c == "loot" ? loot : null) ? Res.Ok() : Res.Err("Сейчас не применить");
                    }
                case "fold": { var r = p.Fold(c.from, loot); if (r.ok && loot != null) loot.stamp++; return Saved(r); }
                case "bind": p.quick[c.i] = c.id != null && Data.items.TryGetValue(c.id, out var bd) && (bd.cat == "med" || bd.cat == "food") ? c.id : null; return Saved(Res.Ok());
                case "leave": if (me.summary == null && !bar) { me.dead = true; me.hp = 0; room.OnPlayerDeath(me, new Hurt { kind = "repeat" }); } ToBar(s); return Res.Ok();
                case "suspend": if (!Alive(s)) return Res.Err("Вы не в рейде"); Back(s, SaveRaid(s)); return Res.Ok();
            }
            if (!bar) return Res.Err("Это можно сделать только в баре");
            switch (c.t)
            {
                case "raid": if ((me.st?.over ?? 0) > 0.6) return Res.Err("С таким весом вы не дойдёте"); Save(s); ToRaid(s, c.seed ?? rnd.Next()); return Res.Ok();
                case "trade": return Saved(p.Trade(c.trader, c.buy, c.sell, c.dest));
                case "sort": return Saved(p.SortStash(c.order));
                case "charity": return Saved(p.Charity());
                case "craft": return Saved(p.Craft(c.key, c.tier, c.@base));
                case "bench": return Saved(p.UpgradeBench());
                case "quest.take": return Saved(p.TakeQuest(c.id));
                case "quest.done": return Saved(p.TurnIn(c.id));
                case "quest.drop": return Saved(p.DropQuest(c.id));
                case "reset": s.raid = null; s.snap = null; s.profile = Profile.Create(); ToBar(s); return Res.Ok();
                case "resume":
                    {
                        if (s.raid == null) return Res.Err("Прерванного рейда нет"); var j = s.snap; var q = SaveFormat.FromJson(j["profile"]); s.raid = null; s.snap = null; RaidRoom r = null; Player pl = null;
                        try { r = RaidRoom.Restore(j, raidMap, s.id, q, out pl); } catch (Exception e) when (e is NullReferenceException || e is ArgumentException || e is InvalidOperationException) { }
                        if (r == null) { ToBar(s); return new Res { ok = true, msg = "Этот рейд не подходит к новой версии игры. Снаряжение вернулось к вам." }; }
                        s.profile = q; s.room = r; s.me = pl; s.savedT = r.t; s.savedHp = pl.hp; return Res.Ok();
                    }
                case "abandon":
                    {
                        if (s.raid == null) return Res.Err("Прерванного рейда нет"); var j = s.snap; s.profile = SaveFormat.FromJson(j["profile"]); s.raid = null; s.snap = null;
                        RaidRoom.Strip(s.profile); s.profile.RollOffers(new Rng((uint)j.N("rng"))); ToBar(s); return Res.Ok();
                    }
            }
            return Res.Err("Неизвестная команда " + c.t);
        }
        static void Cleanup(Room room) => room.conts.RemoveAll(c => (c.type == "ground" || c.type == "packdrop") && c.grid.items.Count == 0);
    }
}
