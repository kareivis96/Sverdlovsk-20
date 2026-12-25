// Комната: общая логика бара и рейда. Хранит сущности, двигает их шагами фиксированной длины и складывает события в очередь.
// Комната ничего не знает о графике. Клиент читает состояние, а меняет его только командами.
using System;
using System.Collections.Generic;

namespace S20.Sim
{
    /// <summary>Событие для клиента: звук, вспышка, сообщение. Заполнены только поля, нужные этому виду.</summary>
    public sealed class Ev
    {
        public string t, who, type, cls, @base, cat, kind, id, name, icon, text, title, rig, zone; public double x, y, yaw, dx, dy, dmg, dur, fx, fy, r; public bool hasFrom, silent, npc, player, byPlayer, blood, big, siren;
        /// <summary>by: чья это пуля или удар. spread, luck: разброс и случайное число выстрела, по ним копия комнаты повторяет те же пули.</summary>
        public string by; public double spread; public uint luck;
        /// <summary>Высота события. Не число, если оно на земле.</summary>
        public double z = double.NaN, pitch, dz, nx, ny, nz = 1; /// <summary>Подброс прицела после выстрела игрока, радианы.</summary>
        public double kickP, kickY;
        public int tier, i, prog, n; public Up up; public Summary summary;
    }
    public sealed class Summary { public string result, exit, by; public double time, gain; public int kills, notes; }
    /// <summary>pitch: вверх больше нуля. lean: −1 влево, 1 вправо.</summary>
    public sealed class PlayerInput { public double mx, my, yaw, pitch, lean; public bool sprint, fire, aim, jump, crouch; }
    /// <summary>Присед и спринт спорят за одну стойку: побеждает клавиша, нажатая последней.</summary>
    public sealed class Stance
    {
        bool on, up;
        /// <summary>down, held: клавиша приседа нажата в этом кадре, удерживается. run: в этом кадре нажат спринт. toggle: присед переключается нажатием.</summary>
        public bool Step(bool down, bool held, bool run, bool toggle)
        {
            if (run) { on = false; up = true; } if (down) { on = !on; up = false; } if (!held) up = false;
            // При удержании переключатель идёт следом за клавишей, чтобы смена режима в настройках не сажала игрока сама
            return toggle ? on : on = held && !up;
        }
        public bool On => on; public void Stand() => on = false;
    }

    /// <summary>Игрок перелезает через препятствие: откуда, куда, верх препятствия, направление и место его ближнего края. over: переваливается на ту сторону, иначе встаёт сверху.</summary>
    public sealed class ClimbState { public double t, T, x0, y0, z0, x1, y1, top, dx, dy, ex, ey; public bool over; }
    public sealed class ReloadState { public double t, total; public string ammo; }
    /// <summary>it: какую именно стопку тратим и из какой сетки g, cont: ящик или тело, если сетка там. Без них берётся любая такая вещь из карманов и рюкзака.</summary>
    public sealed class UseState { public double t, total; public string id; public Item it; public Grid g; public Cont cont; }
    public sealed class HealState { public double t, rate; }
    public sealed class RunStats { public int kills, notes; public double dealt; }
    /// <summary>Окно, в круге которого стоит игрок. on: игрок нажал кнопку, идёт отсчёт.</summary>
    public sealed class ExitState { public Exit e; public string block; public double t; public bool on; }

    public abstract class Ent : Pt
    {
        public string id, faction; public double vx, vy, yaw, face, hp = 100, maxhp = 100, speed, fireT = 9, meleeT = 9, hurtT = 9, deadT, r = Room.PLAYER_R; public bool dead, sprint;
        /// <summary>Состояние прошлого шага: клиент плавно ведёт фигуру между двумя шагами.</summary>
        public double px, py, pface;
        /// <summary>Высота ступней, наклон взгляда, присед от 0 до 1.</summary>
        public double z, pz, pitch, crouch, pcrouch;
        /// <summary>Где сущность была в последние доли секунды. Ведётся только на сервере: по ней проверяются выстрелы игроков.</summary>
        internal Past[] past; internal int pastN;
        public abstract double Prot { get; }
        public virtual double Tall => U.Lerp(Room.TALL, Room.TALL_LOW, crouch);
        /// <summary>Точка между головой и поясом, в неё целятся.</summary>
        public virtual double Chest => z + Tall * 0.72;
        public virtual double Top => z + Tall - 0.16;
    }
    /// <summary>Положение сущности в прошлый момент времени t.</summary>
    struct Past { public double t, x, y, z, yaw, crouch, lean, vx, vy; }
    public sealed class Player : Ent
    {
        /// <summary>nick: имя над головой. squad: отряд, свои друг друга не ранят. num: короткий номер в комнате. mate: из отряда того, кто смотрит.</summary>
        public string nick; public int squad = 1, num; public bool mate, online = true;
        /// <summary>shots: счётчик выстрелов, от него зависит разлёт пуль. back: на сколько секунд отстаёт картина мира у этого игрока.</summary>
        public uint shots; public double back; /// <summary>Из какого времени игрок видит остальных; сколько ещё считается, что он упирается в другого.</summary>
        public double view, lead, touch;
        /// <summary>Сдвиг фигуры на экране после поправки сервера. Плавно уходит в ноль, на правила не влияет.</summary>
        public double ox, oy, oz;
        /// <summary>vz: скорость по высоте. ads: насколько оружие поднято к глазам. low: сколько ещё оно опущено после бега. lean: сдвиг головы вбок, метры. cone: текущий разброс, радианы.</summary>
        public double vz, ads, pads, low, lean, plean, cone, fell, stepT; public bool air, held, queued, jumped, hop, wet;
        public Profile p; public Cheat cheat; public PlayerInput input = new PlayerInput(); public Derived st; public double stam = 100, stamWait, cd, bloom, burn, dryT, slow, infect, entryValue, enterT; public string active = "w1", anomaly;
        /// <summary>strike: сколько осталось до мига, когда лезвие дойдёт до цели.</summary>
        public double strike; public ClimbState climb;
        public ReloadState reload; public UseState use; public HealState heal; public List<Buff> buffs = new List<Buff>(); public Cont open; public Area area; public ExitState exit; public bool gone; public Summary summary; public bool saved; public RunStats run = new RunStats();
        public override double Prot => p.Derive(buffs).prot;
        /// <summary>Глаза игрока. Отсюда смотрит камера и летят пули.</summary>
        public (double x, double y, double z) Eye => (x - Math.Sin(yaw) * lean, y + Math.Cos(yaw) * lean, z + U.Lerp(Room.EYE, Room.EYE_LOW, crouch) - Math.Abs(lean) * 0.12);
    }
    public sealed class Npc : Ent
    {
        public int nid; public string type, gunId, state = "idle", area, windKind; public EnemyDef d; public ItemDef gun; public int mag, burst, pi; public LostKit kit; public Pt home, last, dest, pd; public double roam; public Ent target; public List<Pt> path; public double? loopA;
        /// <summary>errP: ошибка наводки по высоте. focus: насколько стрелок пристрелялся по цели.</summary>
        public double errP, focus;
        public double aware, lostT, react, err, errT, cd, reload, strafe = 1, strafeT, wait, pathT, think, wind, special, cloak = 1, revealT, alertT, stuck; public (double dx, double dy, double v, double t)? charge; public bool queue, hunt, vis, hitOnce, side;
        public override double Prot => d.prot;
        public bool Beast => d.rig == "dog" || d.rig == "hog";
        public override double Tall => (d.rig == "dog" ? 0.85 : d.rig == "hog" ? 1.15 : d.crawl ? 1.35 : U.Lerp(1.8, 1.25, crouch)) * (Beast ? 1 : d.scale);
        public double EyeZ => z + (d.rig == "dog" ? 0.7 : d.rig == "hog" ? 0.85 : Tall - 0.18);
    }
    public sealed class Cont : Pt { public int id, tier, stamp, note = -1; public string type, name, area, body; public double rot, revT, born; public Grid grid; public bool searched, opened; /// <summary>Высота, если вещь лежит не на земле.</summary>
        public double? z; }
    public sealed class Mark : Pt { public int id; public string quest, item, area, who; }
    public sealed class Near { public string kind, label; public Cont cont; public Mark mark; public Act act; public bool empty; public Pt At => cont != null ? cont : mark != null ? mark : act; }
    public sealed class Bullet { public double x, y, z, x0, y0, z0, dx, dy, dz, v, d, max, eff, dmg, pen; public Ent src; public int id, tier; public bool dead; public string cls; /// <summary>На сколько секунд назад смотреть, где были цели.</summary>
        public double back; }
    public struct Hurt { public string kind, zone; public Ent src; public double pen, x, y, z, dx, dy; public bool at; }

    public abstract class Room
    {
        /// <summary>Насколько можно отойти от ящика, пока применяешь вещь из него, метры.</summary>
        public const double USE_REACH = 3.2;
        public const double PLAYER_R = 0.42, WALK = 4.2, SPRINT = 6.9, SPRINT_COST = 13, STAM_REGEN = 17;
        /// <summary>Тело от первого лица: рост, глаза, ширина плеч, высота шага, прыжок.</summary>
        public const double TALL = 1.8, TALL_LOW = 1.05, EYE = 1.66, EYE_LOW = 0.93, BODY_R = 0.34, STEP = 0.42, GRAVITY = 15, JUMP_V = 5.3, JUMP_COST = 9, LEAN = 0.38;
        /// <summary>Перелезание: какой высоты препятствие поддаётся, с какого расстояния, насколько толстое можно перевалить за раз, сколько это стоит сил.</summary>
        public const double CLIMB_MIN = 0.45, CLIMB_MAX = 1.45, CLIMB_REACH = 0.95, CLIMB_THICK = 1.25, CLIMB_COST = 12;
        /// <summary>Через сколько после замаха нож достаёт до цели.</summary>
        public const double STRIKE = 0.09;
        public readonly MapData map; public readonly Space space; public double t; public readonly Rng rng; public string kind => map.kind;
        public readonly Dictionary<string, Player> players = new Dictionary<string, Player>(); public List<Npc> npcs = new List<Npc>(); public List<Bullet> bullets = new List<Bullet>(); public List<Cont> conts = new List<Cont>(); public List<Ev> events = new List<Ev>();
        protected int ids = 1; int shotIds;
        /// <summary>multi: комната на сервере, в ней несколько игроков. mirror: копия серверной комнаты у клиента, она ничего не решает: урон, патроны в сумке и лечение приходят с сервера.</summary>
        public bool multi, mirror; public bool Net => multi || mirror;
        /// <summary>Шаги уже показаны: при повторе событий быть не должно.</summary>
        internal bool mute;
        /// <summary>Как двигать игрока за один такт. Не задано: ровно один шаг по его текущему вводу.</summary>
        internal Action<Player, double> drive;

        protected Room(MapData map) { this.map = map; space = map.space; rng = new Rng(unchecked((uint)((long)map.seed * 7919))); }
        public void Emit(Ev e) { if (!mute) events.Add(e); }
        /// <summary>Свои: игроки одного отряда или враги одной стороны.</summary>
        public static bool Same(Ent a, Ent b) => a is Player p && b is Player q ? p.squad == q.squad : a.faction == b.faction;
        public double Ground(double x, double y) => map.land.At(x, y);
        public double ZOf(Cont c) => c.z ?? Ground(c.x, c.y);
        /// <summary>Ставит сущность на землю в новой точке. Нужен проверкам и возвращению в рейд.</summary>
        public void Drop(Ent e) { e.px = e.x; e.py = e.y; e.z = e.pz = Ground(e.x, e.y); if (e is Player p) { p.vz = 0; p.air = false; } }
        public int Id() => ids++;
        /// <summary>Отодвигает номера: то, что копия комнаты создаёт сама, не совпадёт с номерами сервера.</summary>
        internal void Apart() => ids = 1 << 30;

        public Player AddPlayer(string id, Profile p, Pt at = null)
        {
            var s = at ?? map.start; var pl = new Player { id = id, faction = "player", p = p, x = s.x, y = s.y, yaw = map.startYaw ?? Math.Atan2(map.size / 2 - s.y, map.size / 2 - s.x), active = p.Armed("w1") ? "w1" : p.Armed("w2") ? "w2" : p.equip["knife"] != null ? "knife" : p.equip["w1"] != null ? "w1" : "w2" };
            pl.input.yaw = pl.face = pl.pface = pl.yaw; Drop(pl); players[id] = pl; return pl;
        }
        public Item Weapon(Player pl) => pl.p.equip[pl.active];

        /* ---------- Команды игрока ---------- */
        public void SelectSlot(Player pl, string slot)
        {
            var to = pl.p.equip[slot]; if (pl.dead || to == null || pl.active == slot) return;
            pl.active = slot; pl.reload = null; CancelUse(pl); pl.strike = 0; pl.ads = 0; pl.queued = false; pl.cd = Math.Max(pl.cd, DrawTime(to)); Emit(new Ev { t = "swap", who = pl.id, x = pl.x, y = pl.y });
        }

        /// <summary>За сколько секунд предмет оказывается в руках после выбора слота.</summary>
        public static double DrawTime(Item it) => it.d.cat == "weapon" ? it.gun.draw : 0.4;

        /// <summary>Перезарядка. id: какие патроны выбрал игрок; выбор меняет тип и при полном магазине. Без него тип подбирается сам.</summary>
        public void StartReload(Player pl, string id = null)
        {
            var it = Weapon(pl); if (pl.dead || it == null || it.d.cat != "weapon" || pl.climb != null) return; bool full = it.mag >= it.gun.mag; string best = id;
            if (id == null) { if (pl.reload != null || full) return; best = PickAmmo(pl, it); }
            // Выбрали то, чем магазин уже полон: начатая замена отменяется
            else if (full && it.magId == id) { pl.reload = null; return; } else if (pl.reload?.ammo == id || Inv.Count(pl.p.Bags(), o => o.id == id) == 0) return;
            if (best == null) { if (pl.dryT <= 0) { Emit(new Ev { t = "noammo", who = pl.id }); pl.dryT = 1.2; } return; }
            pl.reload = new ReloadState { total = it.gun.reload, ammo = best }; CancelUse(pl); Emit(new Ev { t = "reload", who = pl.id, x = pl.x, y = pl.y, dur = it.gun.reload });
        }
        /// <summary>Из чего игрок может выбрать: типы патронов в сумках и тот, что заряжен. По возрастанию ранга, n считает только сумки.</summary>
        public static List<(string id, int n)> AmmoFor(Player pl)
        {
            var list = new List<(string, int)>(); var it = pl.p.equip[pl.active]; if (it == null || it.d.cat != "weapon") return list; var g = pl.p.Bags();
            for (int t = 1; t <= 5; t++) { string id = "ammo" + it.d.cal + "_" + t; int n = Inv.Count(g, o => o.id == id); if (n > 0 || it.mag > 0 && it.magId == id) list.Add((id, n)); } return list;
        }
        /// <summary>Тип, который заряжали последним, пока он есть в сумке; иначе лучший из имеющихся.</summary>
        static string PickAmmo(Player pl, Item it)
        {
            var g = pl.p.Bags(); if (it.magId != null && Inv.Count(g, o => o.id == it.magId) > 0) return it.magId;
            for (int t = 5; t > 0; t--) { string id = "ammo" + it.d.cal + "_" + t; if (Inv.Count(g, o => o.id == id) > 0) return id; }
            return null;
        }
        void FinishReload(Player pl)
        {
            var it = Weapon(pl); var g = pl.p.Bags(); string id = pl.reload.ammo; if (Inv.Count(g, o => o.id == id) == 0) { pl.reload = null; return; } // патроны успели выложить
            if (mirror) { int was = it.magId == id ? it.mag : 0; it.mag = Math.Min(it.gun.mag, was + Inv.Count(g, o => o.id == id)); it.magId = id; pl.reload = null; return; } // сумку пересчитает сервер
            string old = it.magId; int back = old != id ? it.mag : 0; it.mag -= back; int need = it.gun.mag - it.mag, left = Inv.Consume(g, id, need); it.mag += need - left; it.magId = id; pl.reload = null;
            if (back > 0 && (back = Inv.Give(g, old, back)) > 0) Spill(pl, old, back);
        }
        /// <summary>Прежние патроны не поместились в сумки: в рейде они падают рядом, в баре уходят в схрон, а если и там тесно, возвращаются деньгами.</summary>
        void Spill(Player pl, string id, int n)
        {
            var d = Data.items[id]; if (kind == "bar") pl.p.money += Inv.Give(pl.p.stash, id, n) * d.price; else for (int left = n; left > 0; left -= d.stack) DropNear(pl, new Item(id, Math.Min(d.stack, left)));
            Emit(new Ev { t = "spill", who = pl.id, id = id, n = n, x = pl.x, y = pl.y });
        }
        public void UseQuick(Player pl, int i) { if (pl.dead || i < 0 || i >= pl.p.Derive(pl.buffs).quick || i >= pl.p.quick.Length) return; if (pl.p.quick[i] != null) UseItem(pl, pl.p.quick[i]); }
        /// <summary>Начинает применять вещь. it и cont заданы, когда игрок выбрал стопку в сетке: своей, ящика или тела.</summary>
        public bool UseItem(Player pl, string id, Item it = null, Grid g = null, Cont cont = null)
        {
            if (!Data.items.TryGetValue(id, out var d) || (d.cat != "med" && d.cat != "food") || pl.dead || pl.use != null || pl.climb != null || (it == null && Inv.Count(pl.p.Bags(), o => o.id == id) == 0)) return false;
            pl.use = new UseState { id = id, total = d.use, it = it, g = g, cont = cont }; pl.reload = null; Emit(new Ev { t = "use", who = pl.id, cat = d.cat, id = id, x = pl.x, y = pl.y }); return true;
        }
        /// <summary>Бросает применять вещь. Она остаётся целой.</summary>
        public void CancelUse(Player pl) { if (pl.use == null) return; pl.use = null; Emit(new Ev { t = "unuse", who = pl.id, x = pl.x, y = pl.y }); }
        static bool Spend(Grid g, Item it) { if (g == null || !g.items.Contains(it)) return false; if (--it.n <= 0) g.Take(it.uid); return true; }
        void FinishUse(Player pl)
        {
            var u = pl.use; var d = Data.items[u.id]; pl.use = null; bool ok = false; if (mirror) return;
            if (u.it != null) { ok = Spend(u.g, u.it); if (ok && u.cont != null) u.cont.stamp++; if (!ok) foreach (var g in pl.p.Bags()) if (Spend(g, u.it)) { ok = true; break; } }
            if (!ok && Inv.Consume(pl.p.Bags(), d.id, 1) > 0) return;
            if (d.cat == "med") { pl.heal = new HealState { rate = d.heal / d.dur, t = d.dur }; pl.burn = 0; }
            else { pl.buffs.RemoveAll(b => b.id == d.id); pl.buffs.Add(new Buff { id = d.id, buff = d.buff, t = d.dur, dur = d.dur }); }
        }

        /* ---------- Шаг симуляции ---------- */
        public void Step(double dt)
        {
            t += dt;
            foreach (var pl in players.Values) Prev(pl);
            foreach (var n in npcs) { n.px = n.x; n.py = n.y; n.pz = n.z; n.pcrouch = n.crouch; n.pface = n.yaw; }
            foreach (var pl in players.Values) if (!pl.dead && !pl.gone) { if (drive != null) drive(pl, dt); else StepPlayer(pl, dt); }
            Update(dt); StepBullets(dt); if (multi) Remember();
        }
        /// <summary>Запоминает состояние до шага.</summary>
        internal static void Prev(Player pl) { pl.px = pl.x; pl.py = pl.y; pl.pz = pl.z; pl.pface = pl.face; pl.pcrouch = pl.crouch; pl.plean = pl.lean; pl.pads = pl.ads; }

        /* ---------- Столкновения игроков ---------- */
        internal delegate bool Seen(Player o, double view, out Past s); /// <summary>У клиента: где чужая фигура была в указанный миг.</summary>
        internal Seen seen;
        /// <summary>Наименьшее расстояние между двумя игроками и скорость, с которой расходятся оказавшиеся друг в друге.</summary>
        public const double SIDE = 0.62; const double PART = 2;
        /// <summary>
        /// Игроки в рейде не проходят друг сквозь друга. Сдвигается тот, чей шаг считается, остальные стоят там, где он их видел: сервер и клиент получают одно и то же.
        /// Идущий навстречу на самом деле уже ближе, чем на экране, поэтому к месту, где он сейчас должен быть, подойти тоже нельзя. В баре столкновений нет. x0, y0: место до шага.
        /// </summary>
        void Shoulder(Player pl, double x0, double y0, double dt)
        {
            pl.touch = Math.Max(0, pl.touch - dt); if (kind == "bar" || players.Count < 2) return;
            foreach (var o in players.Values)
            {
                if (o == pl || o.dead || o.gone || Math.Abs(o.x - pl.x) > 4 || Math.Abs(o.y - pl.y) > 4) continue; double x = o.x, y = o.y, z = o.z, tall = o.Tall, vx = 0, vy = 0;
                if (seen != null) { if (seen(o, pl.view, out var s)) { x = s.x; y = s.y; z = s.z; vx = s.vx; vy = s.vy; tall = U.Lerp(TALL, TALL_LOW, s.crouch); } } else if (Rewind(o, pl.back, out var now)) { x = o.x; y = o.y; z = o.z; vx = o.vx; vy = o.vy; tall = o.Tall; Put(o, now); }
                if (pl.z > z + tall - 0.1 || pl.z + pl.Tall < z + 0.1) continue;
                // Предсказанное место дальше самого игрока не уходит: встречный тоже в него упрётся
                double v = U.Hypot(vx, vy); if (v > 0.2 && pl.lead > 0) { double ux = vx / v, uy = vy / v, L = v * pl.lead, wx = x - x0, wy = y - y0, b = wx * ux + wy * uy, c = wx * wx + wy * wy - SIDE * SIDE, q = b * b - c; if (c <= 0) L = 0; else if (b < 0 && q > 0) L = Math.Min(L, -b - Math.Sqrt(q)); Part(pl, o, x + ux * L, y + uy * L, x0, y0, 0); }
                Part(pl, o, x, y, x0, y0, PART * dt);
            }
        }

        /// <summary>Не подпускает игрока к точке ближе SIDE. Кто уже внутри, выходит не рывком, за шаг не больше чем на free.</summary>
        static void Part(Player pl, Player o, double x, double y, double x0, double y0, double free)
        {
            double dx = pl.x - x, dy = pl.y - y, d = U.Hypot(dx, dy); if (d >= SIDE) return; pl.touch = 0.25; double to = Math.Min(SIDE, U.Hypot(x0 - x, y0 - y) + free); if (to <= d) return;
            if (d < 1e-3) { dx = string.CompareOrdinal(pl.id, o.id) < 0 ? -1 : 1; dy = 0; d = 1; } pl.x = x + dx / d * to; pl.y = y + dy / d * to;
        }

        /* ---------- Поправка на задержку ---------- */
        const int PAST = 32;
        void Remember() { foreach (var n in npcs) if (!n.dead) Remember(n, 0); foreach (var p in players.Values) if (!p.dead) Remember(p, p.lean); }
        void Remember(Ent e, double lean) { e.past ??= new Past[PAST]; e.past[e.pastN++ % PAST] = new Past { t = t, x = e.x, y = e.y, z = e.z, yaw = e.yaw, crouch = e.crouch, lean = lean, vx = e.vx, vy = e.vy }; }
        /// <summary>Ставит сущность туда, где она была back секунд назад: стрелок видел её именно там. now: что вернуть на место.</summary>
        bool Rewind(Ent e, double back, out Past now)
        {
            var pl = e as Player; now = new Past { x = e.x, y = e.y, z = e.z, yaw = e.yaw, crouch = e.crouch, lean = pl?.lean ?? 0, vx = e.vx, vy = e.vy }; if (back <= 0 || e.past == null || e.pastN == 0) return false; double at = t - back;
            int have = Math.Min(e.pastN, PAST); Past b = e.past[(e.pastN - 1) % PAST]; if (at >= b.t) return false;
            for (int i = 2; i <= have; i++)
            {
                var a = e.past[(e.pastN - i) % PAST]; if (a.t > at && i < have) { b = a; continue; }
                double k = b.t > a.t ? U.Clamp((at - a.t) / (b.t - a.t), 0, 1) : 0; Put(e, new Past { x = U.Lerp(a.x, b.x, k), y = U.Lerp(a.y, b.y, k), z = U.Lerp(a.z, b.z, k), yaw = a.yaw + U.AngDiff(a.yaw, b.yaw) * k, crouch = U.Lerp(a.crouch, b.crouch, k), lean = U.Lerp(a.lean, b.lean, k), vx = U.Lerp(a.vx, b.vx, k), vy = U.Lerp(a.vy, b.vy, k) }); return true;
            }
            return false;
        }
        static void Put(Ent e, Past s) { e.x = s.x; e.y = s.y; e.z = s.z; e.yaw = s.yaw; e.crouch = s.crouch; e.vx = s.vx; e.vy = s.vy; if (e is Player p) p.lean = s.lean; }
        /// <summary>Поле аномалии, которое тянет или тормозит. Часть шага игрока, чтобы клиент считал её так же, как сервер.</summary>
        protected virtual void Drag(Player p, double dt) { }
        protected virtual void Update(double dt) { }
        public virtual void Noise(double x, double y, double R, Ent src) { }
        /// <summary>Шаги и приземление. Слышны вблизи, на карте не отмечаются.</summary>
        protected virtual void Footfall(Player p, double R) { }
        protected virtual void OnNpcHurt(Npc n, Hurt o) { }
        protected virtual void OnNpcDeath(Npc n, Hurt o) { }
        public virtual void OnPlayerDeath(Player p, Hurt o) { }
        public abstract Near Nearest(Player p);
        /// <summary>Насколько взгляд отклонён от предмета, радианы. Бесконечность, если до него не достать или он в стороне. size: радиус предмета, wide: наибольшее расстояние.</summary>
        protected double Gaze(Player p, Pt o, double z, double size, double far = 2.9)
        {
            var e = p.Eye; double dx = o.x - e.x, dy = o.y - e.y, dz = z - e.z, flat = U.Hypot(dx, dy), d = Math.Sqrt(flat * flat + dz * dz); if (flat > far || Math.Abs(dz) > 2.6) return double.PositiveInfinity;
            double yaw = p.input.yaw, pitch = p.input.pitch, c = Math.Cos(pitch), dot = (dx * Math.Cos(yaw) * c + dy * Math.Sin(yaw) * c + dz * Math.Sin(pitch)) / Math.Max(0.01, d), a = Math.Acos(U.Clamp(dot, -1, 1)) - Math.Atan2(size, d);
            // У самых ног смотреть точно не нужно
            return a < 0.42 ? a : flat < 1.5 && Math.Abs(U.AngDiff(yaw, Math.Atan2(dy, dx))) < 0.6 ? 0.42 + a * 0.1 : double.PositiveInfinity;
        }

        internal void StepPlayer(Player pl, double dt)
        {
            var i = pl.input; var st = pl.p.Derive(pl.buffs); var knife = pl.active == "knife" ? pl.p.equip["knife"]?.d : null;
            pl.st = st; pl.yaw = i.yaw; pl.pitch = U.Clamp(i.pitch, -1.5, 1.5); pl.fireT += dt; pl.meleeT += dt; pl.hurtT += dt; pl.dryT -= dt; pl.cd -= dt; pl.low -= dt; pl.bloom = Math.Max(0, pl.bloom - dt * 0.09); pl.slow = Math.Max(0, pl.slow - dt);
            if (pl.p.equip[pl.active] == null) { foreach (var k in new[] { "w1", "w2", "knife" }) if (pl.p.equip[k] != null) { pl.active = k; break; } pl.reload = null; }
            if (i.fire) pl.sprint = false; double fx = Math.Cos(pl.yaw), fy = Math.Sin(pl.yaw);
            // Присед. Встать нельзя, пока над головой низко. Через препятствие перебираются пригнувшись
            bool tuck = i.crouch || pl.climb != null || (pl.crouch > 0.05 && space.Ceiling(pl.x, pl.y, 0.24, pl.z) < pl.z + TALL + 0.02); pl.crouch = U.Clamp(pl.crouch + (tuck ? dt : -dt) * 6.5, 0, 1);
            double L = U.Hypot(i.mx, i.my), dx = 0, dy = 0, water = map.land.Water(pl.x, pl.y); pl.wet = water > 0.12 && pl.z < Ground(pl.x, pl.y) + 0.1;
            // Спринт только вперёд, с небольшим отклонением в стороны
            pl.sprint = i.sprint && i.my > 0.3 && !i.fire && !i.aim && !tuck && pl.climb == null && pl.crouch < 0.5 && !(pl.wet && water > 0.35) && pl.use == null && st.over < 0.25 && (pl.sprint ? pl.stam > 0 : pl.stam > 12);
            double mx = pl.sprint ? i.mx * 0.45 : i.mx; if (L > 0.01) { double q = U.Hypot(mx, i.my), k = 1 / Math.Max(1, q); dx = (fx * i.my - fy * mx) * k; dy = (fy * i.my + fx * mx) * k; L = Math.Min(1, L); }
            double v = (pl.sprint ? SPRINT : WALK) * st.speed * (knife != null ? 1 + knife.move : 1) * U.Lerp(1, 0.48, pl.crouch) * (i.my < -0.1 ? 0.8 : 1);
            if (i.aim && !pl.sprint) v *= 0.62; if (pl.use != null) v *= 0.6; if (pl.slow > 0) v *= 0.4; if (pl.wet) v *= U.Lerp(0.85, 0.55, U.Smooth(0.1, 0.8, water));
            if (!pl.air && L > 0.01) { var (gx, gy) = map.land.Slope(pl.x, pl.y); v *= 1 - U.Clamp((gx * dx + gy * dy) * 0.5, -0.06, 0.36); }
            double pull = 1 - Math.Exp(-dt * (pl.air ? 2.2 : 13)); pl.vx += (dx * v - pl.vx) * pull; pl.vy += (dy * v - pl.vy) * pull; pl.face = U.TurnTo(pl.face, pl.sprint ? Math.Atan2(dy, dx) : pl.yaw, (pl.sprint ? 12 : 20) * dt);
            if (pl.sprint) { pl.stam -= SPRINT_COST * dt; pl.stamWait = 0.5; } else if ((pl.stamWait -= dt) <= 0) pl.stam += STAM_REGEN * st.stam * dt * (L != 0 ? 0.75 : 1);
            pl.stam = (pl.cheat & Cheat.Stamina) != 0 ? 100 : U.Clamp(pl.stam, 0, 100);
            if (pl.climb != null) StepClimb(pl, dt);
            else
            {
                double x0 = pl.x, y0 = pl.y; pl.x += pl.vx * dt; pl.y += pl.vy * dt; double ox = pl.x, oy = pl.y; Shoulder(pl, x0, y0, dt); space.Slide(pl, BODY_R, pl.z, pl.z + pl.Tall, pl.air ? 0.26 : STEP); Vertical(pl, i, dt);
                // Упёрся в стену или в человека: скорость гаснет в их сторону
                ox = pl.x - ox; oy = pl.y - oy; double push = U.Hypot(ox, oy); if (push > 1e-6) { ox /= push; oy /= push; double into = pl.vx * ox + pl.vy * oy; if (into < 0) { pl.vx -= ox * into; pl.vy -= oy * into; } }
            }
            pl.speed = pl.climb != null ? 0 : U.Hypot(pl.vx, pl.vy); if (pl.sprint || pl.climb != null) pl.low = 0.2; Lean(pl, i, dt);
            if (!pl.air && pl.speed > 0.8 && (pl.stepT -= dt * pl.speed) < 0) { pl.stepT = 2.4; Step(pl, pl.sprint ? 15 : pl.crouch > 0.5 ? 2 : 6.5); }
            Drag(pl, dt);

            if (pl.reload != null && (pl.reload.t += dt) >= pl.reload.total) FinishReload(pl);
            if (pl.use?.cont != null && U.Dist(pl.use.cont, pl) > USE_REACH) CancelUse(pl); // отошёл от ящика, из которого лечился
            if (pl.use != null && (pl.use.t += dt) >= pl.use.total) FinishUse(pl);
            if (pl.heal != null) { pl.hp = Math.Min(100, pl.hp + pl.heal.rate * dt); if ((pl.heal.t -= dt) <= 0) pl.heal = null; }
            if (st.regen != 0) pl.hp = Math.Min(100, pl.hp + st.regen * dt);
            foreach (var b in pl.buffs) b.t -= dt; pl.buffs.RemoveAll(b => b.t <= 0);
            if (pl.burn > 0) { pl.burn -= dt; Damage(pl, 5 * dt, new Hurt { kind = "burn" }); }
            var held = Weapon(pl)?.gun; bool raise = i.aim && held != null && held.cat != "knife" && !pl.sprint && pl.climb == null && pl.use == null && pl.cd < 0.4 + (pl.fireT < 2 ? 9 : 0) && pl.reload == null && kind != "bar";
            pl.ads = U.Clamp(pl.ads + (raise ? dt : -dt) / AdsTime(held), 0, 1); pl.cone = Cone(pl, st); if (i.fire && !pl.held) pl.queued = true; if (!i.fire && pl.cd > 0.16) pl.queued = false;
            if ((i.fire || pl.queued) && kind != "bar") Attack(pl, st); pl.held = i.fire; if (pl.strike > 0 && (pl.strike -= dt) <= 0) Stab(pl);
            if (pl.open != null && U.Dist(pl, pl.open) > 3.4) { pl.open = null; Emit(new Ev { t = "closeloot", who = pl.id }); }
        }
        /// <summary>Прыжок, падение, ступеньки. Опорой служит земля и верх любого предмета.</summary>
        void Vertical(Player pl, PlayerInput i, double dt)
        {
            // Прыжок, зажатый до самого препятствия, переходит в перелезание: ловить момент нажатия не нужно
            if (!i.jump) pl.jumped = pl.hop = false; else if ((!pl.jumped || pl.hop && pl.air) && Climb(pl, i)) return;
            if (i.jump && !pl.jumped && !pl.air && pl.stam >= JUMP_COST && pl.slow <= 0) { pl.jumped = pl.hop = true; pl.air = true; pl.vz = JUMP_V * (pl.wet ? 0.7 : 1); pl.fell = 0; pl.stam -= JUMP_COST; pl.stamWait = 0.6; Emit(new Ev { t = "jump", who = pl.id, x = pl.x, y = pl.y, z = pl.z }); }
            if (!pl.air)
            {
                double s = space.Support(pl.x, pl.y, BODY_R * 0.7, pl.z, STEP); if (s < pl.z - 0.55) { pl.air = true; pl.vz = 0; pl.fell = 0; }
                else { double top = Math.Max(2.5, pl.speed * 1.3) * dt; pl.z = s > pl.z ? Math.Min(s, pl.z + Math.Max(top, (s - pl.z) * 0.35)) : Math.Max(s, pl.z - Math.Max(top, (pl.z - s) * 0.35)); return; }
            }
            pl.vz -= GRAVITY * dt; double roof = space.Ceiling(pl.x, pl.y, 0.24, pl.z); pl.z += pl.vz * dt; if (pl.vz > 0 && pl.z + pl.Tall > roof - 0.04) { pl.z = Math.Max(pl.pz, roof - 0.04 - pl.Tall); pl.vz = 0; }
            double b = space.Support(pl.x, pl.y, BODY_R * 0.7, pl.z, pl.vz <= 0 ? 0.26 : 0.02); if (pl.vz > 0 || pl.z > b) { if (pl.vz > 0 && pl.z < b) pl.z = b; return; }
            double hit = -pl.vz; pl.z = b; pl.vz = 0; pl.air = false; Emit(new Ev { t = "land", who = pl.id, x = pl.x, y = pl.y, z = pl.z, r = hit }); Step(pl, 4 + hit); if (hit > 9.5) Damage(pl, (hit - 9.5) * 11, new Hurt { kind = "fall" });
        }
        void Step(Player pl, double R) { if (!mirror) Footfall(pl, R); }
        /// <summary>
        /// Прыжок на ходу перед препятствием не выше груди: игрок опирается рукой и перелезает. Тонкое переваливает на ту сторону,
        /// на широкое встаёт. Если наверху тесно или за препятствием некуда приземлиться, получается обычный прыжок.
        /// </summary>
        bool Climb(Player pl, PlayerInput i)
        {
            if (i.my < 0.3 || pl.stam < CLIMB_COST || pl.slow > 0) return false;
            // Высота считается от опоры: из прыжка нельзя дотянуться выше, чем с места
            double foot = pl.air ? space.Support(pl.x, pl.y, BODY_R * 0.7, pl.z, 0.02) : pl.z, fx = Math.Cos(pl.yaw), fy = Math.Sin(pl.yaw), nx = 0, ny = 0, near = double.PositiveInfinity; if (pl.z - foot > JUMP_V * JUMP_V / GRAVITY / 2 + 0.1) return false;
            foreach (double side in new[] { 0, -0.2, 0.2 })
            {
                double d = space.Cast(pl.x - fy * side, pl.y + fx * side, foot + CLIMB_MIN - 0.02, fx, fy, 0, CLIMB_REACH); if (space.hitCol == null || d >= CLIMB_REACH || d > near - 0.01) continue; double q = U.Hypot(space.hitX, space.hitY); if (q < 0.5 || -(space.hitX * fx + space.hitY * fy) / q < 0.55) continue; near = d; nx = -space.hitX / q; ny = -space.hitY / q;
            }
            if (nx == 0 && ny == 0) return false;
            foreach (double side in new[] { 0, 0.15, -0.15, 0.3, -0.3, 0.45, -0.45 }) if (Climb(pl, foot, nx, ny, side)) return true;
            return false;
        }
        /// <summary>Проверяет один путь вдоль (dx, dy) со сдвигом side в сторону и начинает движение, если он свободен.</summary>
        bool Climb(Player pl, double foot, double dx, double dy, double side)
        {
            const double S = 0.04; double bx = pl.x - dy * side, by = pl.y + dx * side; double High(double s) => space.Support(bx + dx * s, by + dy * s, 0.03, foot, CLIMB_MAX);
            double a = 0; while (a < CLIMB_REACH && High(a) < foot + CLIMB_MIN) a += S; if (a >= CLIMB_REACH) return false;
            double top = High(a + S), end = a; while (end < a + CLIMB_THICK + S && High(end) > foot + CLIMB_MIN - 0.1) { top = Math.Max(top, High(end)); end += S; }
            if (top <= pl.z + STEP || space.Ceiling(pl.x, pl.y, 0.24, pl.z) < top + TALL_LOW) return false; bool Open(double s0, double s1, double r, double z) { for (double s = s0; s < s1 + 0.1; s += 0.1) if (space.Blocked(bx + dx * Math.Min(s, s1), by + dy * Math.Min(s, s1), r, z + 0.05, z + TALL_LOW)) return false; return true; }
            double land = end + BODY_R + 0.05, stand = a + Math.Min(0.36, (end - a) / 2); bool over = end - a <= CLIMB_THICK;
            if (over) { double x = bx + dx * land, y = by + dy * land, low = space.Support(x, y, BODY_R * 0.7, top, 0.05); over = top - low < 2.8 && top - low > 0.3 && !space.Blocked(x, y, BODY_R * 0.95, low + STEP, low + TALL_LOW) && Open(0, land, 0.27, top); }
            if (!over && (end - a < 0.25 || !Open(0, stand, 0.27, top))) return false; double to = over ? land : stand, run = Math.Min(1, U.Hypot(pl.vx, pl.vy) / SPRINT);
            pl.climb = new ClimbState { T = (0.36 + 0.2 * (top - pl.z) + 0.1 * to) * (1 - 0.18 * run) * (pl.st != null && pl.st.over > 0 ? 1.25 : 1), x0 = pl.x, y0 = pl.y, z0 = pl.z, x1 = bx + dx * to, y1 = by + dy * to, top = top, dx = dx, dy = dy, ex = bx + dx * a, ey = by + dy * a, over = over };
            pl.jumped = true; pl.hop = pl.air = false; pl.vz = 0; pl.vx = pl.vy = 0; pl.sprint = false; pl.reload = null; CancelUse(pl); pl.strike = 0; pl.queued = false; pl.stam -= CLIMB_COST; pl.stamWait = 0.8; Emit(new Ev { t = "climb", who = pl.id, x = pl.x, y = pl.y, z = pl.z, r = top - pl.z }); Step(pl, 7); return true;
        }
        /// <summary>Сначала тело поднимается, потом переносится через край. Вниз на ту сторону игрок уже падает.</summary>
        void StepClimb(Player pl, double dt)
        {
            var c = pl.climb; double was = Way(c.t / c.T); c.t += dt; double u = Math.Min(1, c.t / c.T), k = Way(u); pl.x = U.Lerp(c.x0, c.x1, k); pl.y = U.Lerp(c.y0, c.y1, k); pl.z = U.Lerp(c.z0, c.top, U.Smooth(0, 0.55, u)); pl.face = U.TurnTo(pl.face, pl.yaw, 20 * dt);
            if (u < 1) return; double v = Math.Min(4.4, (k - was) * U.Hypot(c.x1 - c.x0, c.y1 - c.y0) / dt); pl.climb = null; pl.vx = c.dx * v * (c.over ? 1 : 0.5); pl.vy = c.dy * v * (c.over ? 1 : 0.5); if (c.over) { pl.air = true; pl.vz = -0.6; }
        }
        static double Way(double u) { double w = U.Clamp((u - 0.12) / 0.88, 0, 1); return w * w * (1.7 - 0.7 * w); }
        /// <summary>Наклон в сторону. Стена рядом не даёт вынести голову.</summary>
        void Lean(Player pl, PlayerInput i, double dt)
        {
            double want = pl.sprint || pl.climb != null || pl.air ? 0 : U.Clamp(i.lean, -1, 1) * LEAN, side = Math.Sign(want != 0 ? want : pl.lean);
            if (side != 0) { double free = space.Cast(pl.x, pl.y, pl.z + U.Lerp(EYE, EYE_LOW, pl.crouch) - 0.1, -Math.Sin(pl.yaw) * side, Math.Cos(pl.yaw) * side, 0, LEAN + 0.2) - 0.2; want = side * Math.Min(Math.Abs(want), Math.Max(0, free)); if (Math.Abs(pl.lean) > Math.Max(0, free)) pl.lean = side * Math.Max(0, free); }
            double st = dt * LEAN * 6; pl.lean += U.Clamp(want - pl.lean, -st, st);
        }
        static double AdsTime(ItemDef d) => d == null ? 0.2 : d.ads > 0 ? d.ads : 0.25;
        /// <summary>Огонь очередями. Остальное оружие стреляет один раз на нажатие.</summary>
        public static bool Auto(ItemDef d) => d.cls == "smg" || d.cls == "assault" || d.id == "glock_5";
        /// <summary>Разброс в эту секунду. От бедра зависит от движения и стойки, через прицел остаётся малая часть.</summary>
        double Cone(Player pl, Derived st)
        {
            var it = Weapon(pl); if (it == null || it.d.cat != "weapon") return 0; var w = it.gun; string c = w.cls; double s = w.spread, move = 1 + Math.Min(1.4, pl.speed / WALK) * 0.75 + (pl.air ? 1.2 : 0), hip = s * (c == "sniper" ? 5 : 1) * move * U.Lerp(1, 0.8, pl.crouch), sight = s * w.aim * (c == "shotgun" ? 0.85 : c == "sniper" ? 0.09 : 0.15) * (1 + (move - 1) * 0.6);
            return (U.Lerp(hip, sight, U.Smooth(0.35, 1, pl.ads)) + pl.bloom * U.Lerp(1, 0.35, pl.ads)) * (1 - st.aim);
        }
        static double Bloom(string cls) => cls == "assault" ? 0.0045 : cls == "smg" ? 0.0035 : cls == "pistol" ? 0.007 : cls == "shotgun" ? 0.012 : 0.02;
        void Attack(Player pl, Derived st)
        {
            if (pl.cd > 0 || pl.low > 0 || pl.climb != null || pl.use != null || pl.reload != null) return;
            var it = Weapon(pl); if (it == null) return;
            if (pl.active == "knife")
            {
                pl.queued = false; pl.cd = it.d.rate; pl.meleeT = 0; pl.strike = STRIKE; Emit(new Ev { t = "slash", who = pl.id, x = pl.x, y = pl.y }); return;
            }
            if (!Auto(it.d) && !pl.queued) return; pl.queued = false;
            bool free = (pl.cheat & Cheat.Ammo) != 0; if (free && it.mag <= 0) { it.mag = it.gun.mag; it.magId = "ammo" + it.d.cal + "_" + it.d.tier; }
            if (it.mag <= 0) { StartReload(pl); if (pl.reload == null && pl.dryT < 0.9) { Emit(new Ev { t = "dry", who = pl.id, x = pl.x, y = pl.y }); pl.cd = 0.4; } return; }
            var w = it.gun; Data.items.TryGetValue(it.magId ?? "", out var a); double mul = a?.dmgMul ?? 1, pen = a?.pen ?? 0;
            if (!free) it.mag--; pl.cd = 60 / w.rpm; pl.fireT = 0; uint luck = Net ? Luck(pl) : 0; var rng = Net ? new Rng(luck ^ 0x9e3779b9u) : this.rng;
            // Отдача: прицел уходит вверх и немного вбок. Присед, прицел и навык её уменьшают
            double kick = w.recoil * Math.PI / 180 * U.Lerp(1, 0.82, pl.crouch) * U.Lerp(1.1, 0.9, pl.ads) * (1 - st.aim * 0.5) * rng.Range(0.88, 1.12), side = kick * 0.42 * (rng.F() + rng.F() - 1 + Math.Sin(it.mag * 0.7) * 0.45); var eye = pl.Eye;
            Shoot(pl, w, eye.x, eye.y, eye.z, pl.yaw, pl.pitch, pl.cone, w.dmg * mul, pen, kick, side, luck); pl.bloom = Math.Min(0.035, pl.bloom + Bloom(w.cls)); if (!mirror) Noise(pl.x, pl.y, w.noise, pl);
        }
        /// <summary>Случайное число выстрела. Клиент и сервер получают одно и то же, поэтому пули у обоих летят одинаково.</summary>
        uint Luck(Player pl) { unchecked { uint h = (uint)map.seed * 2654435761u + (uint)pl.num * 40503u + ++pl.shots * 2246822519u; h ^= h >> 15; h *= 3266489917u; h ^= h >> 13; return h | 1; } }
        /// <summary>Лезвие дошло до цели: достаётся всем, кто стоит перед игроком на расстоянии вытянутой руки.</summary>
        void Stab(Player pl)
        {
            var it = Weapon(pl); if (pl.active != "knife" || it == null || mirror) return;
            void Cut(Ent n)
            {
                if (n == pl || n.dead || Math.Abs(n.x - pl.x) > 8 || Math.Abs(n.y - pl.y) > 8) return; bool moved = Rewind(n, pl.back, out var now), hit = U.Dist(n, pl) < 1.7 + n.r && n.z < pl.z + 1.9 && n.z + n.Tall > pl.z - 0.6 && Math.Abs(U.AngDiff(pl.yaw, Math.Atan2(n.y - pl.y, n.x - pl.x))) < 0.7; if (moved) Put(n, now);
                if (hit) Damage(n, it.d.dmg, new Hurt { kind = "melee", src = pl, pen = 0.4, at = true, x = n.x, y = n.y, z = n.Chest, dx = fx(pl), dy = fy(pl) });
            }
            for (int q = 0, c = npcs.Count; q < c; q++) Cut(npcs[q]); if (players.Count > 1) foreach (var p in new List<Player>(players.Values)) if (!p.gone && !Same(p, pl)) Cut(p);
        }
        static double fx(Ent e) => Math.Cos(e.yaw); static double fy(Ent e) => Math.Sin(e.yaw);
        /// <summary>Выстрел из точки в сторону взгляда. Пули расходятся конусом.</summary>
        public virtual void Shoot(Ent e, ItemDef w, double x, double y, double z, double yaw, double pitch, double spread, double dmg, double pen, double kickP = 0, double kickY = 0, uint luck = 0)
        {
            if (mute) return; if (luck == 0 && multi) luck = (uint)(rng.F() * 4294967295.0) | 1; Bullets(e, w, x, y, z, yaw, pitch, spread, dmg, pen, luck != 0 ? new Rng(luck) : rng);
            Emit(new Ev { t = "shot", who = e.id, x = x, y = y, z = z, yaw = yaw, pitch = pitch, cls = w.cls, silent = w.silent, @base = w.@base, npc = e is Npc, kickP = kickP, kickY = kickY, id = w.id, spread = spread, luck = luck });
        }
        internal void Bullets(Ent e, ItemDef w, double x, double y, double z, double yaw, double pitch, double spread, double dmg, double pen, Rng rng)
        {
            for (int i = 0; i < w.pellets; i++)
            {
                double a = yaw + (rng.F() + rng.F() - 1) * spread, b = pitch + (rng.F() + rng.F() - 1) * spread, h = Math.Cos(b);
                bullets.Add(new Bullet { id = ++shotIds, x = x, y = y, z = z, x0 = x, y0 = y, z0 = z, dx = Math.Cos(a) * h, dy = Math.Sin(a) * h, dz = Math.Sin(b), v = w.speed * rng.Range(0.95, 1.05), max = w.range * 2.2, eff = w.range, dmg = dmg, pen = pen, src = e, tier = w.tier, cls = w.cls, back = (e as Player)?.back ?? 0 });
            }
        }

        /// <summary>Расстояние вдоль пули до вертикального цилиндра с высотами lo и hi. Бесконечность, если мимо.</summary>
        static double Pillar(Bullet b, double cx, double cy, double r, double lo, double hi)
        {
            const double INF = double.PositiveInfinity; double ox = b.x - cx, oy = b.y - cy, A = b.dx * b.dx + b.dy * b.dy, q = ox * ox + oy * oy - r * r, t0 = 0, t1 = INF;
            if (A < 1e-9) { if (q > 0) return INF; } else { double k = ox * b.dx + oy * b.dy, D = k * k - q * A; if (D < 0) return INF; D = Math.Sqrt(D); t1 = (-k + D) / A; if (t1 < 0) return INF; t0 = Math.Max(0, (-k - D) / A); }
            double a = lo - b.z, c = hi - b.z; if (Math.Abs(b.dz) < 1e-9) return a <= 0 && c >= 0 ? t0 : INF; double u = a / b.dz, v = c / b.dz; if (u > v) (u, v) = (v, u); t0 = Math.Max(t0, u); t1 = Math.Min(t1, v); return t0 <= t1 ? t0 : INF;
        }
        /// <summary>Куда попала пуля: голова, корпус или ноги.</summary>
        static double Target(Bullet b, Ent e, out string zone)
        {
            zone = null; double best = double.PositiveInfinity; double far = U.Hypot(e.x - b.x, e.y - b.y); if (far > b.v / 20 + 3) return best; string z = null; double bt = best;
            void Part(string name, double x, double y, double r, double lo, double hi) { double t = Pillar(b, x, y, r, e.z + lo, e.z + hi); if (t < bt) { bt = t; z = name; } }
            if (e is Npc n && n.Beast) { double c = Math.Cos(e.yaw), s = Math.Sin(e.yaw); bool dog = n.d.rig == "dog"; double r = dog ? 0.25 : 0.36, h = dog ? 0.78 : 1.12, f = dog ? 0.62 : 0.95; Part("body", e.x + c * f * 0.35, e.y + s * f * 0.35, r, 0.12, h); Part("body", e.x - c * f * 0.45, e.y - s * f * 0.45, r, 0.12, h); Part("head", e.x + c * f, e.y + s * f, dog ? 0.17 : 0.25, h * 0.55, h * 1.12); }
            else { double T = e.Tall, k = T / 1.8, w = e is Npc q ? q.d.scale : 1, lx = 0, ly = 0; if (e is Player p) { lx = -Math.Sin(p.yaw) * p.lean; ly = Math.Cos(p.yaw) * p.lean; } Part("head", e.x + lx, e.y + ly, 0.17 * w, T - 0.32 * w, T + 0.02); Part("body", e.x + lx * 0.5, e.y + ly * 0.5, 0.29 * w, 0.86 * k, T - 0.3 * w); Part("legs", e.x, e.y, 0.23 * w, 0, 0.88 * k); }
            zone = z; return bt;
        }
        /// <summary>Что лежит на линии взгляда: расстояние и тот, в кого она упирается. Нужно лучу ЛЦУ и подсказкам, правила этим не пользуются.</summary>
        public double Trace(Ent src, double x, double y, double z, double dx, double dy, double dz, double max, out Ent hit)
        {
            hit = null; double best = space.Cast(x, y, z, dx, dy, dz, max); var b = new Bullet { x = x, y = y, z = z, dx = dx, dy = dy, dz = dz, v = max * 20 };
            foreach (var n in npcs) if (n != src && !n.dead) { double h = Target(b, n, out _); if (h < best) { best = h; hit = n; } } foreach (var p in players.Values) if (p != src && !p.dead && !p.gone) { double h = Target(b, p, out _); if (h < best) { best = h; hit = p; } } return best;
        }
        internal void StepBullets(double dt)
        {
            for (int q = 0, cnt = bullets.Count; q < cnt; q++)
            {
                var b = bullets[q]; double len = Math.Min(b.v * dt, b.max - b.d + 0.01), best = space.Cast(b.x, b.y, b.z, b.dx, b.dy, b.dz, len); Ent hit = null; string zone = null; bool wall = best < len - 1e-6; var col = space.hitCol; double nx = space.hitX, ny = space.hitY, nz = space.hitZ;
                void Test(Ent e)
                {
                    if (e == b.src || e.dead || Same(e, b.src)) return; double reach = b.v / 20 + 8; if (Math.Abs(e.x - b.x) > reach || Math.Abs(e.y - b.y) > reach) return;
                    bool moved = Rewind(e, b.back, out var now); double h = Target(b, e, out string z); if (moved) Put(e, now); if (h < best) { best = h; hit = e; zone = z; }
                }
                foreach (var n in npcs) Test(n); foreach (var p in players.Values) if (!p.gone) Test(p);
                b.x += b.dx * best; b.y += b.dy * best; b.z += b.dz * best; b.d += best;
                if (hit != null)
                {
                    double fall = b.d > b.eff ? Math.Max(0.35, 1 - (b.d - b.eff) / b.eff) : 1, part = zone == "head" ? (b.src is Npc || hit is Player ? 1.5 : 2.2) : zone == "legs" ? 0.7 : 1;
                    Damage(hit, b.dmg * fall * part * (b.src is Npc ? (hit is Npc ? 0.4 : 0.6) : hit is Player ? 0.6 : 1), new Hurt { kind = "bullet", zone = zone, src = b.src, pen = b.pen, at = true, x = b.x, y = b.y, z = b.z, dx = b.dx, dy = b.dy }); b.dead = true;
                }
                else if (wall) { Emit(new Ev { t = "impact", x = b.x, y = b.y, z = b.z, dx = b.dx, dy = b.dy, dz = b.dz, nx = nx, ny = ny, nz = nz, kind = col == null ? "ground" : col.tag, who = b.src.id }); b.dead = true; }
                else if (b.d >= b.max) b.dead = true;
            }
            bullets.RemoveAll(b => b.dead);
        }

        /// <summary>Весь урон проходит здесь. kind: bullet, melee, burn, anom, infect, fall.</summary>
        public void Damage(Ent e, double amount, Hurt o)
        {
            if (e.dead || kind == "bar" || mirror) return;
            var pl = e as Player; if (pl != null && (pl.cheat & Cheat.God) != 0) return; bool direct = o.kind == "bullet" || o.kind == "melee";

            double prot = direct ? e.Prot * (1 - o.pen) : o.kind == "anom" && pl != null ? pl.p.Derive(pl.buffs).anom : 0, dmg = amount * (1 - prot);
            e.hp -= dmg; if (o.kind != "burn" && o.kind != "infect") e.hurtT = 0;
            if (direct)
            {
                Emit(new Ev { t = "hit", who = e.id, player = pl != null, x = o.at ? o.x : e.x, y = o.at ? o.y : e.y, z = o.at ? o.z : e.Chest, zone = o.zone, dx = o.dx, dy = o.dy, dmg = dmg, byPlayer = o.src is Player, by = o.src?.id, hasFrom = o.src != null, fx = o.src?.x ?? 0, fy = o.src?.y ?? 0, blood = (e as Npc)?.d.outfit != "welder" });
                if (o.src is Player s) s.run.dealt += dmg;
            }
            if (e is Npc n) OnNpcHurt(n, o);
            if (e.hp <= 0) { e.hp = 0; e.dead = true; e.deadT = t; if (pl != null) OnPlayerDeath(pl, o); else OnNpcDeath((Npc)e, o); }
        }

        /// <summary>Бросает предмет рядом с игроком: в существующую кучу или в новую.</summary>
        public Cont DropNear(Player pl, Item it)
        {
            Cont c = null; foreach (var k in conts) if (k.type == "ground" && U.Dist(k, pl) < 1.6 && k.grid.HasSpot(it)) { c = k; break; }
            if (c == null) { c = new Cont { id = Id(), type = "ground", name = "Вещи на земле", x = pl.x + Math.Cos(pl.yaw) * 0.8, y = pl.y + Math.Sin(pl.yaw) * 0.8, rot = pl.yaw, grid = new Grid(8, 8) }; space.Slide(c, 0.3, pl.z, pl.z + 1, STEP); Rest(c, pl); conts.Add(c); }
            c.grid.Add(it); c.stamp++; Emit(new Ev { t = "drop", who = pl.id, x = c.x, y = c.y }); return c;
        }
        /// <summary>Вещь, брошенная с кузова или ящика, остаётся на нём.</summary>
        void Rest(Cont c, Player pl) { double z = space.Support(c.x, c.y, 0.15, pl.z, STEP); if (z > Ground(c.x, c.y) + 0.12) c.z = z; }
        /// <summary>Рюкзак сбрасывается вместе с содержимым.</summary>
        public bool DropPack(Player pl)
        {
            var pk = pl.p.equip["pack"]; if (pk == null) return false; var d = pk.d; var g = new Grid(Math.Max(d.gw, d.w), d.gh + d.h);
            foreach (var o in pk.grid.items) g.Place(o, o.x, o.y, o.r); g.Place(new Item(pk.id), 0, d.gh, 0); pl.p.equip["pack"] = null;
            var k = new Cont { id = Id(), type = "packdrop", tier = d.tier, name = d.name + " на земле", x = pl.x + Math.Cos(pl.yaw) * 0.5, y = pl.y + Math.Sin(pl.yaw) * 0.5, rot = pl.yaw, grid = g, searched = true }; space.Slide(k, 0.25, pl.z, pl.z + 1, STEP); Rest(k, pl); conts.Add(k); Emit(new Ev { t = "drop", who = pl.id, x = pl.x, y = pl.y }); return true;
        }
    }
}
