// Правила для одиночной игры: принимает команды по идентификатору игрока, сам меняет профиль и комнату, наружу отдаёт события.
// Живёт в одном процессе с клиентом. Общий сервер на нескольких игроков лежит в Net/Lobby.cs и берёт команды отсюда же.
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
        /// <summary>Послабления из меню разработчика. Хранятся здесь, потому что игрок в комнате каждый раз новый.</summary>
        public Cheat cheat;
    }
    public sealed class Cmd
    {
        public string t, a, slot, id, trader, dest = "pack", key, @base; public int i, tier; public int? seed; public Loc from, to;
        public List<(string id, int n)> buy = new List<(string, int)>(); public List<(string c, string uid, int n)> sell = new List<(string, string, int)>(); public List<string> order;
    }

    /// <summary>Команды игрока, общие для одиночной игры и общего сервера. Переходы между баром и рейдом каждый делает по-своему.</summary>
    public abstract class Rules
    {
        /// <summary>Работает ли меню разработчика.</summary>
        public bool dev;
        protected abstract void Save(Session s);
        /// <summary>Уйти в рейд, вернуться в бар и всё, что меняет комнату. null, если такой команды нет.</summary>
        protected abstract Res Travel(Session s, Cmd c);
        /// <summary>Все изменения состояния проходят здесь.</summary>
        public Res Run(Session s, Cmd c)
        {
            var p = s.profile; var room = s.room; var me = s.me; bool bar = room.kind == "bar"; var loot = me.open;
            Res Saved(Res r) { if (bar && r.ok) Save(s); return r; } void Touch() { if (loot != null) loot.stamp++; }
            if (me.dead && c.t != "leave") return Res.Err("Вы мертвы"); if (me.gone && c.t != "leave") return Res.Err("Вы уже вышли"); if (s.raid != null && c.t != "resume" && c.t != "abandon" && c.t != "reset") return Res.Err("Сначала решите, что делать с прерванным рейдом");
            switch (c.t)
            {
                case "action": Act(room, me, c.a, c.slot, c.i); return Res.Ok();
                case "interact": return room is RaidRoom rr ? c.a != null ? rr.Interact(me, c.a, c.i) : rr.Interact(me) : new Res { ok = true, act = room.Nearest(me) };
                case "close": me.open = null; return Res.Ok();
                case "move":
                    {
                        if (c.from == null || c.to == null) return Res.Err("Предмета уже нет"); if (loot != null && c.from.c == "loot" && loot.grid.Find(c.from.uid)?.hid == true) return Res.Err("Сначала осмотрите");
                        var r = p.Move(c.from, c.to, loot, !bar);
                        if (r.ok) { Touch(); if (c.from.slot == me.active || c.to.slot == me.active) { me.reload = null; me.cd = 0.3; } Cleanup(room); }
                        return Saved(r);
                    }
                case "split": { var r = p.Split(c.from, loot); if (r.ok) Touch(); return Saved(r); }
                case "unload": { var it = c.from.c == "equip" ? p.equip[c.from.slot] : p.GridOf(c.from.c, loot)?.Find(c.from.uid); if (it == null) return Res.Err("Предмета уже нет"); if (it.hid) return Res.Err("Сначала осмотрите"); me.reload = null; Touch(); return Saved(p.Unload(it)); }
                case "drop":
                    {
                        if (bar) return Res.Err("В баре мусорить нельзя, Люба следит");
                        if (c.from.c == "equip") { if (c.from.slot == "pack") return room.DropPack(me) ? Res.Ok() : Res.Err("Рюкзака нет"); var q = p.equip[c.from.slot]; if (q == null) return Res.Err("Слот пуст"); p.equip[c.from.slot] = null; q.r = 0; room.DropNear(me, q); return Res.Ok(); }
                        var g = p.GridOf(c.from.c, loot); var it = g?.Find(c.from.uid); if (it == null || it.hid) return Res.Err("Предмета уже нет"); g.Take(it.uid); Touch(); room.DropNear(me, it); Cleanup(room); return Res.Ok();
                    }
                case "use":
                    {
                        // Применить можно и то, что лежит в открытом ящике или у тела: перекладывать к себе не нужно
                        var g = p.GridOf(c.from.c, loot); var it = g?.Find(c.from.uid); if (it == null) return Res.Err("Предмета уже нет"); if (it.hid) return Res.Err("Сначала осмотрите");
                        return room.UseItem(me, it.id, it, g, c.from.c == "loot" ? loot : null) ? Res.Ok() : Res.Err("Сейчас не применить");
                    }
                case "fold": { var r = p.Fold(c.from, loot); if (r.ok) Touch(); return Saved(r); }
                case "mod":
                case "unmod":
                    {
                        var at = c.t == "mod" ? c.to : c.from; var r = c.t == "mod" ? p.Attach(c.from, c.to, loot, !bar) : p.Detach(c.from, c.slot, loot, !bar);
                        if (r.ok) { Touch(); if (at.c == "equip" && at.slot == me.active) { me.reload = null; me.cd = Math.Max(me.cd, 0.3); } Cleanup(room); } return Saved(r);
                    }
                case "dev": if (!dev) return Res.Err("Меню разработчика на этом сервере выключено"); if (c.a == "seed") break; return Saved(Dev.Run(room, s, c));
                case "bind": if (c.i < 0 || c.i >= p.quick.Length) return Res.Err("Нет такого слота"); p.quick[c.i] = c.id != null && Data.items.TryGetValue(c.id, out var bd) && (bd.cat == "med" || bd.cat == "food") ? c.id : null; return Saved(Res.Ok());
            }
            var go = Travel(s, c); if (go != null) return go;
            if (!bar) return Res.Err("Это можно сделать только в баре");
            switch (c.t)
            {
                case "trade": return Saved(p.Trade(c.trader, c.buy, c.sell, c.dest));
                case "sort": return Saved(p.SortStash(c.order));
                case "charity": return Saved(p.Charity());
                case "craft": return Saved(p.Craft(c.key, c.tier, c.@base));
                case "bench": return Saved(p.UpgradeBench());
                case "set.save": return Saved(p.SaveSet(c.i, c.id));
                case "set.name": return Saved(p.NameSet(c.i, c.id));
                case "set.drop": return Saved(p.DropSet(c.i));
                case "set.wear": { var r = p.WearSet(c.i); if (r.ok) { me.reload = null; me.use = null; me.cd = Math.Max(me.cd, 0.3); } return Saved(r); }
                case "quest.take": return Saved(p.TakeQuest(c.id));
                case "quest.done": return Saved(p.TurnIn(c.id));
                case "quest.drop": return Saved(p.DropQuest(c.id));
            }
            return Res.Err("Неизвестная команда " + c.t);
        }
        /// <summary>Нажатие кнопки: перезарядка, выбор патронов по рангу, смена оружия, быстрый слот, отмена.</summary>
        internal static void Act(Room room, Player me, string a, string slot, int i) { if (a == "reload") room.StartReload(me); else if (a == "ammo") { if (room.Weapon(me) is { } w && w.d.cat == "weapon" && i > 0) room.StartReload(me, "ammo" + w.d.cal + "_" + i); } else if (a == "slot") room.SelectSlot(me, slot); else if (a == "quick") room.UseQuick(me, i); else if (a == "cancel") room.CancelUse(me); }
        /// <summary>Убирает пустые кучи. Кто в них копался, видит, что там ничего не осталось.</summary>
        static void Cleanup(Room room)
        {
            for (int i = room.conts.Count - 1; i >= 0; i--)
            {
                var c = room.conts[i]; if (c.type != "ground" && c.type != "packdrop" || c.grid.items.Count > 0) continue; room.conts.RemoveAt(i);
                foreach (var p in room.players.Values) if (p.open == c) { p.open = null; room.Emit(new Ev { t = "closeloot", who = p.id }); }
            }
        }
    }

    public sealed class GameServer : Rules
    {
        public const double TICK = 1.0 / 60, RAID_SAVE = 5;
        readonly IStore store; readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>(); static readonly Random rnd = new Random();
        /// <summary>Какую карту собирать для рейда. По умолчанию полная карта на четыре области.</summary>
        public Func<int, MapData> raidMap = MapGen.GenerateRaid;
        public GameServer(IStore store) { this.store = store; dev = true; }

        public Session Join(string id) { var s = new Session { id = id }; sessions[id] = s; Back(s, store.LoadRaid(id)); return s; }
        protected override void Save(Session s) => store.Save(s.id, s.profile);
        /// <summary>Игрок в баре с последним записанным профилем. Если рейд прерван, сессия ждёт решения.</summary>
        void Back(Session s, string raid)
        {
            s.profile = store.Load(s.id) ?? Profile.Create(); s.raid = null; s.snap = null; s.notice = null; bool bad = false;
            // Счётчик рейдов в записи больше, чем в профиле, только пока рейд не закончен. Запись законченного рейда не воскреснет
            if (raid != null) try { var j = J.Parse(raid); var q = RaidRoom.Peek(j); bad = q == null; if (!bad && q.Value.p.raids > s.profile.raids) { s.raid = q.Value.info; s.snap = j; } } catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException || e is ArgumentException || e is NullReferenceException) { bad = true; }
            if (bad) s.notice = "Запись прерванного рейда не прочиталась. Снаряжение вернулось к вам."; if (raid != null && s.raid == null) store.SaveRaid(s.id, null); ToBar(s, false);
        }
        void ToBar(Session s, bool keep = true) { s.room = new BarRoom(); s.me = s.room.AddPlayer(s.id, s.profile); s.me.cheat = s.cheat; if (keep) { Save(s); store.SaveRaid(s.id, null); } }
        void ToRaid(Session s, int seed) { var r = new RaidRoom(raidMap(seed)); s.room = r; s.me = r.AddPlayer(s.id, s.profile); s.me.cheat = s.cheat; r.Enter(s.me); SaveRaid(s); }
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

        public Res Command(string id, Cmd c) => Run(sessions[id], c);
        protected override Res Travel(Session s, Cmd c)
        {
            var p = s.profile; var me = s.me; bool bar = s.room.kind == "bar";
            switch (c.t)
            {
                case "leave": if (me.summary == null && !bar) { me.dead = true; me.hp = 0; s.room.OnPlayerDeath(me, new Hurt { kind = "repeat" }); } ToBar(s); return Res.Ok();
                case "suspend": if (!Alive(s)) return Res.Err("Вы не в рейде"); Back(s, SaveRaid(s)); return Res.Ok();
            }
            if (!bar) return null;
            switch (c.t)
            {
                case "raid": if ((me.st?.over ?? 0) > 0.6) return Res.Err("С таким весом вы не дойдёте"); Save(s); ToRaid(s, c.seed ?? rnd.Next()); return Res.Ok();
                case "reset": s.raid = null; s.snap = null; s.profile = Profile.Create(); ToBar(s); return Res.Ok();
                case "resume":
                    {
                        if (s.raid == null) return Res.Err("Прерванного рейда нет"); var j = s.snap; var q = SaveFormat.FromJson(j["profile"]); s.raid = null; s.snap = null; RaidRoom r = null; Player pl = null;
                        try { r = RaidRoom.Restore(j, raidMap, s.id, q, out pl); } catch (Exception e) when (e is NullReferenceException || e is ArgumentException || e is InvalidOperationException) { }
                        if (r == null) { ToBar(s); return new Res { ok = true, msg = "Этот рейд не подходит к новой версии игры. Снаряжение вернулось к вам." }; }
                        s.profile = q; s.room = r; s.me = pl; pl.cheat = s.cheat; s.savedT = r.t; s.savedHp = pl.hp; return Res.Ok();
                    }
                case "abandon":
                    {
                        if (s.raid == null) return Res.Err("Прерванного рейда нет"); var j = s.snap; s.profile = SaveFormat.FromJson(j["profile"]); s.raid = null; s.snap = null;
                        RaidRoom.Strip(s.profile); s.profile.RollOffers(new Rng((uint)j.N("rng"))); ToBar(s); return Res.Ok();
                    }
            }
            return null;
        }
    }
}
