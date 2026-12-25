// Точка входа: собирает правила, сцену, звук и интерфейс, каждый кадр читает ввод и отправляет команды.
// Одиночная игра идёт через GameServer в этом же процессе, общая через NetClient. Остальной клиент разницы почти не видит.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using S20.Sim;
using S20.Sim.Net;
using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace S20.Client
{
    public sealed class Game : MonoBehaviour
    {
        public const string ME = "p1";
        public GameServer server; public IStore store; public Session ses; public View view; public Hud hud; public AmmoPick ammo; public Screens screens; public Sfx sfx; public Settings set; public Bot bot; public UIDocument doc;
        public double yaw, pitch; public bool inMenu, busy; Lib lib; double acc; bool tap, hop, aimOn, runOn, skipAim; readonly Stance stance = new Stance(); int leanOn;
        /// <summary>Отдача: сколько ещё осталось дать прицелу, на сколько он уже ушёл и должен вернуться, сколько прошло с выстрела. sway: дрожание рук в прицеле.</summary>
        double kickP, kickY, climbP, climbY, calmT; 
        /// <summary>Осмотр: насколько голова повёрнута от туловища, радианы. looking: клавиша осмотра держится.</summary>
        double headY, headP; bool looking; const double NECK = 1.75;
        Vector2 sway; float swayT; public const float MOUSE = .0125f;
        string stamp = "", warned; int tick; float finishT; Summary finish; float settle; VisualElement load; Label tip; PanelSettings panel;
        /// <summary>Связь с общим сервером. null: одиночная игра.</summary>
        public NetClient net; public bool Online => net != null; Session local; int hold; bool first; VisualElement stop;
        /// <summary>Почему закончилась игра по сети. Меню показывает это, пока игрок не подключится снова.</summary>
        public string netWhy;
        /// <summary>Картинка стоит: связь оборвалась, и клиент ждёт сервер.</summary>
        public bool Frozen => net != null && net.Lost;
        public Room Room => ses.room; public RaidRoom Raid => ses.room as RaidRoom; public bool InBar => ses.room.kind == "bar"; public Player Me => ses.me; bool Auto => bot != null && !bot.human; bool Focus => Application.isFocused || bot != null;
        /// <summary>Папка сохранений. Ключ запуска -save задаёт другую: так проверочный запуск не трогает игру пользователя.</summary>
        public static string SaveDir => Other ?? Path.Combine(Application.persistentDataPath, "save");
        static string Other { get { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-save"); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; } }
        /// <summary>Есть ли начатая игра.</summary>
        public bool HasSave => store is FileStore f && f.Has(ME);

        void Start()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); bot = Bot.FromArgs(this);
            Data.Load(Resources.Load<TextAsset>("data").text); In.set = set = new Settings(bot != null || Other != null ? "test." : ""); lib = new Lib();
            store = bot != null ? bot.Store() : new FileStore(SaveDir); server = new GameServer(store); ses = local = server.Join(ME);
            sfx = new Sfx(transform) { set = set }; view = new View(lib, transform) { set = set }; sfx.Indoors = () => view.world?.at != null; MakeUi(); Apply();
            if (bot == null || bot.wantsMenu) ToMenu(); else { if (!bot.wantsBar) server.Command(ME, new Cmd { t = "raid", seed = bot.seed }); Enter(); }
            Debug.Log($"S20: запуск за {sw.ElapsedMilliseconds} мс");
        }
        void MakeUi()
        {
            Ui.Fonts(); doc = gameObject.AddComponent<UIDocument>(); doc.panelSettings = panel = Instantiate(Resources.Load<PanelSettings>("UI/Panel"));
            var r = doc.rootVisualElement; r.styleSheets.Add(Resources.Load<StyleSheet>("UI/Game")); r.pickingMode = PickingMode.Ignore;
            r.style.position = Position.Absolute; r.style.left = r.style.right = r.style.top = r.style.bottom = 0; if (Ui.body) r.style.unityFontDefinition = new StyleFontDefinition(Ui.body);
            hud = new Hud(r, set); ammo = new AmmoPick(this); screens = new Screens(this, r); tip = Ui.T("", "tip"); stop = Ui.Btn("Отмена", () => { if (net != null) ToMenu(); }, "sm"); load = Ui.Div("load", Ui.Plate("Собираем город по памяти"), tip, stop); load.Show(false); r.Add(load); r.Q(className: "toasts").BringToFront();
        }
        /// <summary>Применяет и сохраняет настройки.</summary>
        (int w, int h, bool win) fit;
        /// <summary>Размер интерфейса под экран. Открытое окно всегда помещается целиком, даже на 5:4 и при крупном интерфейсе.</summary>
        void Fit()
        {
            var now = (Screen.width, Screen.height, screens.name != null); if (now == fit || Screen.height < 1) return; fit = now; float a = (float)Screen.width / Screen.height, h = Mathf.Max(1080 / (now.Item3 ? Mathf.Min(set.ui, 1) : set.ui), (now.Item3 ? 1470 : 1150) / a);
            panel.referenceResolution = new Vector2Int(Mathf.RoundToInt(h * a), Mathf.RoundToInt(h));
        }
        public void Apply() { view.calm = !set.shake; set.Video(view); fit = default; Fit(); hud.Refresh(); set.Save(); if (bot != null) bot.Pace(); }

        /* ---------- Переходы между меню, баром и рейдом ---------- */
        /// <summary>Главное меню. Из одиночного рейда можно выйти в любой момент: он останавливается и ждёт в меню. Общий рейд продолжается, тело остаётся в нём.</summary>
        public void ToMenu()
        {
            if (net != null) { var n = net; n.Quit(); Offline(null); return; }
            if (Raid != null) server.Command(ME, new Cmd { t = Me.summary != null ? "leave" : "suspend" }); Title(played ? "solo" : null);
        }
        /// <summary>После одиночной игры меню открывается на её странице.</summary>
        bool played;
        void Title(string page)
        {
            inMenu = true; finish = null; if (!(view.Shown is MenuRoom)) { view.Load(new MenuRoom()); sfx.Ambient("menu"); } hud.root.Show(false); screens.Open("menu", page); if (ses.notice != null) { Say(ses.notice); ses.notice = null; }
        }

        /* ---------- Общий сервер ---------- */
        /// <summary>Подключается к серверу. Ник и адрес запоминаются.</summary>
        public void Connect(string nick, string address)
        {
            if (busy || net != null) return; netWhy = null; var name = Net.Nick(nick); if (name == null) netWhy = $"Ник: от {Net.NICK_MIN} до {Net.NICK_MAX} букв и цифр."; else if (!Net.Address(address, out _, out _)) netWhy = "Адрес сервера записывают так: 192.168.0.5 или 192.168.0.5:7979.";
            if (netWhy != null) { sfx.Ui("no"); screens.Draw(); return; } Net.Address(address, out var host, out int port); set.nick = name; set.host = address.Trim(); if (string.IsNullOrEmpty(set.client)) set.client = Guid.NewGuid().ToString("N"); set.Save();
            net = new NetClient(name, set.client + (Alias ?? ""), () => line = new SockLink(host, port)) { say = (t, bad) => Say(t, bad) }; first = true; hold = 0; Wait($"Подключаемся к {set.host}");
        }
        /// <summary>Последнее соединение. Нужно проверкам: они обрывают его нарочно.</summary>
        public ILink line;
        /// <summary>Приставка к метке машины: так на одном компьютере проверяют сразу нескольких игроков.</summary>
        static string Alias { get { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-nick"); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; } }
        void Wait(string title) { busy = true; screens.Close(); hud.root.Show(false); tip.text = Data.tips[UnityEngine.Random.Range(0, Data.tips.Count)]; load.Q<Label>().text = title; stop.Show(net != null); load.Show(true); }
        /// <summary>Каждый кадр: разбирает почту сервера и ведёт клиента из комнаты в комнату.</summary>
        void NetFrame()
        {
            net.Update(Time.realtimeSinceStartupAsDouble); switch (net.phase)
            {
                case NetClient.Phase.Off: Offline(net.why); return;
                case NetClient.Phase.Load: case NetClient.Phase.Show:
                    string title = net.Lost ? "Связь потеряна, подключаемся снова" : net.kind == "bar" ? "Открываем бар" : "Собираем город по памяти"; if (hold == 0) { Wait(title); hold = 1; return; } if (net.Lost) load.Q<Label>().text = title;
                    // Экран загрузки успевает появиться до того, как сцена займёт поток
                    if (net.phase == NetClient.Phase.Show && ++hold > 3) { ses = net.world.ses; view.Load(Room); net.Shown(); hold = 0; } break;
                case NetClient.Phase.Play: if (busy && !net.Lost) { load.Show(false); busy = false; Begin(); Arrived(); } break;
            }
        }
        void Arrived()
        {
            if (InBar) { if (first) Welcome(); } else if (net.world.now - Me.enterT < 12) Hello(); else hud.Say("window", Raid.exitsOpen ? "Вы снова в рейде. Все Окна открыты." : "Вы снова в рейде.", 8); first = false;
        }
        /// <summary>Игра по сети закончилась: дальше меню.</summary>
        void Offline(string why) { net = null; hold = 0; busy = false; load.Show(false); ses = local; netWhy = why; Title(null); if (why != null) sfx.Ui("no"); }
        /// <summary>Прерванный рейд, который ждёт решения игрока.</summary>
        public RaidInfo Broken => ses.raid;
        /// <summary>Возвращает в прерванный рейд. Он стоит на паузе, пока игрок не нажмёт «Продолжить».</summary>
        public void Resume() { if (!busy) StartCoroutine(Go("Возвращаемся в рейд", () => Send("resume"), () => { if (Raid == null) return; hud.Say("window", Raid.exitsOpen ? "Вы снова в рейде. Все Окна открыты." : "Вы снова в рейде.", 8); settle = 1; screens.Open("pause"); })); }
        /// <summary>Отказ от прерванного рейда: смерть в Периметре и бар без вещей.</summary>
        public void Abandon() { if (!busy) StartCoroutine(Go("Открываем бар", () => Send("abandon"), () => hud.Say("siren", "Из рейда вы не вернулись. Снаряжение и добыча пропали, схрон цел.", 10, "bad"))); }
        void OnApplicationQuit()
        {
            if (server == null) return; bool own = busy && net == null; if (net != null) { net.Quit(); System.Threading.Thread.Sleep(150); } // прощание успевает уйти, и сервер не ждёт пропавшего
            if (own) store.Flush(); else server.Shutdown();
        }
        void Warn() { if (store is FileStore f && f.Error != null && f.Error != warned) { warned = f.Error; Say(f.Error); } }
        /// <summary>Показывает комнату, в которой сейчас игрок.</summary>
        void Enter() { if (bot?.weather != null && Raid != null) Room.map.weather = bot.weather; view.Load(Room); Begin(); }
        void Begin()
        {
            inMenu = false; played = net == null; hud.Load(Room); sfx.Ambient(Room.map.weather); hud.root.Show(true); yaw = Me.yaw; pitch = U.Clamp(Me.pitch, -1.48, 1.48); acc = 0; finish = null; tap = hop = aimOn = runOn = skipAim = false; stance.Stand(); leanOn = 0; kickP = kickY = climbP = climbY = headY = headP = 0; looking = false; sway = default;
        }
        IEnumerator Go(string title, Func<Res> fn, Action after = null)
        {
            Wait(title); yield return null; yield return null;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var job = Task.Run(fn); while (!job.IsCompleted) yield return null; if (job.IsFaulted) Debug.LogException(job.Exception.InnerException ?? job.Exception); long ms = sw.ElapsedMilliseconds;
            bool ok = !job.IsFaulted && job.Result.ok; if (ok) { Enter(); yield return null; Debug.Log($"S20: {title}: карта {ms} мс, сцена {sw.ElapsedMilliseconds - ms} мс"); } else { hud.root.Show(true); Say(job.IsFaulted ? "Не удалось собрать карту" : job.Result.msg); }
            load.Show(false); busy = false; if (ok) { if (job.Result.msg != null) Say(job.Result.msg); after?.Invoke(); }
        }
        Res Send(string t, int? seed = null) => server.Command(ME, new Cmd { t = t, seed = seed ?? bot?.seed });
        public void Play(bool fresh = false) { if (!busy) StartCoroutine(Go("Открываем бар", () => fresh ? Send("reset") : Res.Ok(), Welcome)); }
        void Welcome() { if (Me.p.raids == 0) hud.Say("window", "Это бар «Дублёр». Торговцы у стен, гермодверь в рейд за вашей спиной.", 9); }
        /// <summary>В рейд. seed: номер карты из меню разработчика, без него карта случайная.</summary>
        public void ToRaid() => ToRaid(null);
        public void ToRaid(int? seed) { if (!busy) StartCoroutine(Go("Собираем город по памяти", () => Send("raid", seed), Hello)); }
        public void ToBar() { if (net != null) Ask(new Cmd { t = "leave" }, null); else if (!busy) StartCoroutine(Go("Возвращаемся в бар", () => Send("leave"))); }
        void Hello()
        {
            var m = Room.map; if (Raid.marks.Count > 0) hud.Say("quest", "Место наряда отмечено на карте.", 10); hud.Say("window", "Окна без рюкзака и без брони открыты сразу. Остальные откроются через пять минут.", 10);
            if (m.infected != null) hud.Say("bio", $"Заражена область: {Data.areas[m.infected].name}.", 10); string w = m.weather; hud.Say("window", "Вы в Периметре. " + (w == "fog" ? "Туман, дальше полусотни метров не видно." : w == "rain" ? "Дождь, шаги слышно хуже." : w == "sunset" ? "Закат." : w == "night" ? $"Ночь, фонарь включён. Выключить: {In.Name(Bind.Torch)}." : "Пасмурно."), 10);
        }

        /* ---------- Команды ---------- */
        public Res Do(Cmd c, bool quiet = false)
        {
            var r = net != null ? net.Do(c) : server.Command(ME, c);
            if (r.ok) { if (c.t == "move" || c.t == "drop" || c.t == "bind" || c.t == "split" || c.t == "unload" || c.t == "mod" || c.t == "unmod") sfx.Ui("move"); } else if (!quiet && r.msg != null) Say(r.msg);
            Warn(); if (screens.IsOpen) screens.Draw(); return r;
        }
        /// <summary>Команда, исход которой решает сервер: крафт, запись в рейд. В одиночной игре ответ приходит сразу, в общей через время пути.</summary>
        public void Ask(Cmd c, Action<Res> f, bool quiet = false)
        {
            if (net == null) { var q = Do(c, quiet); f?.Invoke(q); return; }
            net.Ask(c, r => { if (!r.ok && !quiet && r.msg != null) Say(r.msg); if (screens.IsOpen) screens.Draw(); f?.Invoke(r); });
        }
        public void Say(string t, bool bad = true) { hud.Msg(t, bad); if (bad) sfx.Ui("no"); }
        public void CloseUi()
        {
            var n = screens.name; if (n == "summary" || n == "menu") return; if (n == "settings") { screens.Back(); return; }
            Shut(); screens.Close();
        }
        void Shut() { if (Me.open == null) return; var c = new Cmd { t = "close" }; if (net != null) net.Do(c); else server.Command(ME, c); }
        public void OpenUi(string n, object arg = null) { if (n != "inv") Shut(); screens.Open(n, arg); }
        public void Act(string a, string slot = null, int i = 0) { if (net != null) net.Act(a, slot, i); else server.Command(ME, new Cmd { t = "action", a = a, slot = slot, i = i }); }
        public void Interact() { if (net != null) net.Interact(Used); else Used(server.Command(ME, new Cmd { t = "interact" })); }
        void Used(Res r)
        {
            if (r.msg != null) { Say(r.msg); return; } if (r.open) { if (screens.name == null || screens.name == "inv") screens.Open("inv"); else Shut(); return; } if (screens.IsOpen) return;
            var a = r.act?.act; if (a == null) return; if (a.kind == "trader") screens.Open("trade", a.id); else if (a.kind == "patron") screens.Open("patron", a.i); else screens.Open(a.kind == "bench" ? "craft" : a.kind == "stash" ? "inv" : a.kind);
        }

        /* ---------- Кадр ---------- */
        void Update()
        {
            float dt = Mathf.Min(.1f, Time.deltaTime); if (net != null) NetFrame(); bot?.Think(dt); if (!busy) { if (!Auto) Keys(); } else if (net != null && In.Down(KeyCode.Escape)) ToMenu(); if (busy || inMenu || screens.IsOpen) ammo.Close(); Fit(); Mouse();
            if (busy) { hud.Toasts(dt); In.EndFrame(); return; }
            var me = Me; if (inMenu) { view.Title(dt); sfx.Update(dt, me, yaw, view.Shown, true); hud.Toasts(dt); In.EndFrame(); return; }
            var i = me.input; bool ui = screens.IsOpen, still = net == null && (screens.name == "pause" || screens.name == "settings"); // общий рейд на паузу не встаёт
            looking = false; if (!Auto) Read(i, ui, dt); Head(dt, me); Recoil(still ? 0 : dt, me); i.yaw = yaw + sway.x; i.pitch = U.Clamp(pitch + sway.y, -1.5, 1.5); if (!still) Step(dt, me, i, ui); if (Me != me) { In.EndFrame(); return; }
            if (finish != null && screens.name != "summary" && (finishT -= dt) <= 0) screens.Open("summary", finish);
            // После возврата в рейд правила стоят на паузе, но камера, крыши и показания успевают занять свои места
            bool calm = still && settle <= 0; settle -= dt; view.Render(calm ? .0001f : dt, me, i.yaw, i.pitch, still || Frozen ? 1 : acc / GameServer.TICK); sfx.Update(dt, me, yaw + headY, Room, still, view.playerStep >= 0);
            hud.Frame(me, yaw, view, calm ? 0 : dt); hud.Net(net, Room, dt); hud.Dev(me, Room, net, yaw); hud.Toasts(dt); screens.MapTick();
            // Окна следят за тем, что меняется без участия игрока
            if (++tick % 12 == 0) { Warn(); var s = screens.name == "inv" || screens.name == "gun" ? $"{me.open?.id}|{me.open?.stamp}|{me.use?.id}|{Math.Round((me.st?.weight ?? 0) * 10)}|{string.Join(",", me.p.equip.Values.Select(q => q?.uid))}" : screens.name == "craft" ? "e" + Math.Floor(me.p.EnergyNow(U.Now())) : screens.name == "dev" ? $"{me.cheat}|{me.p.money}|{Raid?.calm}|{Raid?.exitsOpen}|{Raid?.map.weather}|{Raid?.probe?.id}" : ""; if (net != null && ui) s += $"|{net.world.version}|{(screens.name == "exit" ? net.queue.at : 0)}"; if (s != stamp) { stamp = s; if (s != "") screens.Draw(); } }
            In.EndFrame();
        }
        void Mouse()
        {
            var want = bot != null || screens.IsOpen || inMenu || busy || !Focus ? CursorLockMode.None : CursorLockMode.Locked; if (Cursor.lockState != want) Cursor.lockState = want;
            bool show = want == CursorLockMode.None && (!busy || net != null); if (Cursor.visible != show) Cursor.visible = show;
        }
        /// <summary>Шаги правил по 1/60 секунды и разбор событий.</summary>
        void Step(float dt, Player me, PlayerInput i, bool ui)
        {
            if (bot != null && bot.freeze || Frozen) { acc = 0; return; } acc += dt; int n = 0; double clock = Time.realtimeSinceStartupAsDouble;
            while (acc >= GameServer.TICK && n++ < 6) { if (net != null) net.Tick(clock); else server.Tick(GameServer.TICK); acc -= GameServer.TICK; tap = hop = false; if (!Auto) { i.fire = !ui && In.Get(Bind.Fire); i.jump = !ui && In.Get(Bind.Jump); } }
            if (n >= 6) acc = 0;
            foreach (var e in Room.events.ToArray())
            {
                if (e.t == "shot" && e.who == me.id) { kickP += e.kickP; kickY += e.kickY; calmT = 0; } view.Event(e, me); sfx.Event(e, me); hud.Event(e, me); if (e.t == "weather") { view.SetWeather(); sfx.Ambient(e.kind); } if (e.t == "reveal" || e.t == "note") screens.Draw();
                if (e.t == "finish" && e.who == me.id) { finish = e.summary; finishT = finish.result == "out" ? .5f : 1.7f; screens.Close(); }
            }
            Room.events.Clear();
        }
        /// <summary>Клавиши движения и мышь. В прицеле мышь замедляется вместе с углом обзора.</summary>
        void Read(PlayerInput i, bool ui, float dt)
        {
            if (ui) { i.mx = i.my = i.lean = 0; i.sprint = i.fire = i.aim = i.jump = false; tap = hop = aimOn = runOn = false; leanOn = 0; i.crouch = set.togCrouch ? stance.On : In.Get(Bind.Crouch) && Me.crouch > .5; return; }
            int A(Bind a, Bind b) => (In.Get(a) ? 1 : 0) - (In.Get(b) ? 1 : 0); bool Hold(Bind b, bool toggle, ref bool on) { if (!toggle) return on = In.Get(b); if (In.Down(b)) on = !on; return on; }
            float m = MOUSE * set.sens * (view.zoom > 1.01f ? set.sensAds / view.zoom : 1); double dx = In.Turn * m, dy = In.Look * m * set.sensY * (set.invY ? -1 : 1);
            // Осмотр: мышь поворачивает одну голову. Прицеливание сразу возвращает её к оружию
            if (In.Get(Bind.Look) && !i.aim && Me.ads <= 0 && !Me.dead) { looking = true; headY = U.Clamp(headY + dx, -NECK, NECK); headP = U.Clamp(pitch + headP + dy, -1.2, 1.2) - pitch; dx = dy = 0; }
            // Если игрок сам тянет ствол вниз, возвращать его обратно уже не нужно
            if (dy < 0) climbP = Math.Max(0, climbP + dy); if (climbY * dx < 0) climbY = Math.Abs(dx) > Math.Abs(climbY) ? 0 : climbY + dx; yaw = U.AngDiff(0, yaw + dx); pitch = U.Clamp(pitch + dy, -1.48, 1.48);
            i.mx = A(Bind.Right, Bind.Left); i.my = A(Bind.Forward, Bind.Back); if (set.togSprint && (i.my <= 0 || In.Down(Bind.Crouch))) runOn = false; i.sprint = Hold(Bind.Sprint, set.togSprint, ref runOn); tap |= In.Down(Bind.Fire); i.fire = In.Get(Bind.Fire) || tap; hop |= In.Down(Bind.Jump); i.jump = In.Get(Bind.Jump) || hop;
            // Прицеливание во время лечения или еды отменяет их. Прицел от того же нажатия не поднимается
            if (Me.use != null && In.Down(Bind.Aim)) { Act("cancel"); aimOn = false; skipAim = true; }
            i.aim = !skipAim && Hold(Bind.Aim, set.togAim, ref aimOn); if (!In.Get(Bind.Aim)) skipAim = false; if (set.togAim && (In.Down(Bind.Sprint) || Me.reload != null)) i.aim = aimOn = false; if (In.Down(Bind.Jump) && set.togCrouch && stance.On) { stance.Stand(); hop = false; i.jump = false; } i.crouch = stance.Step(In.Down(Bind.Crouch), In.Get(Bind.Crouch), In.Down(Bind.Sprint), set.togCrouch);
            if (set.togLean) { if (In.Down(Bind.LeanL)) leanOn = leanOn == -1 ? 0 : -1; if (In.Down(Bind.LeanR)) leanOn = leanOn == 1 ? 0 : 1; if (i.sprint) leanOn = 0; i.lean = leanOn; } else i.lean = A(Bind.LeanR, Bind.LeanL);
        }
        /// <summary>Клавишу отпустили: голова за долю секунды возвращается туда, куда смотрит оружие.</summary>
        void Head(float dt, Player me)
        {
            if (!looking && (headY != 0 || headP != 0)) { double k = Math.Exp(-dt * (me.ads > 0 ? 30 : 13)); headY *= k; headP *= k; if (Math.Abs(headY) + Math.Abs(headP) < .002) headY = headP = 0; }
            view.head = new Vector2((float)headY, (float)headP);
        }
        /// <summary>Отдача уводит прицел за несколько сотых секунды. После очереди он возвращается примерно на две трети. В прицеле руки слегка гуляют, сильнее без сил.</summary>
        void Recoil(float dt, Player me)
        {
            if (dt <= 0) return; double k = 1 - Math.Exp(-dt * 30), p = kickP * k, y = kickY * k; kickP -= p; kickY -= y; double was = pitch; pitch = U.Clamp(pitch + p, -1.48, 1.48); yaw = U.AngDiff(0, yaw + y); climbP += (pitch - was) * .66; climbY += y * .66; calmT += dt;
            if (calmT > .11) { double b = 1 - Math.Exp(-dt * 7.5), q = climbP * b, w = climbY * b; climbP -= q; climbY -= w; pitch -= q; yaw = U.AngDiff(0, yaw - w); }
            var g = me.p.equip[me.active]?.d; swayT += dt * (me.stam < 25 ? 1.7f : 1); float a = me.ads < .3 || g == null ? 0 : (g.cls == "sniper" ? .0021f : g.cls == "pistol" ? .0021f : .0014f) * Mathf.Lerp(1, .55f, (float)me.crouch) * (me.stam < 25 ? 2.2f : 1) * (1 + Mathf.Min(1, (float)me.speed / 3)) * (float)me.ads;
            var to = new Vector2(Mathf.Sin(swayT * .83f) + .45f * Mathf.Sin(swayT * 2.1f + 1), Mathf.Sin(swayT * 1.31f + 2) * .8f + .4f * Mathf.Sin(swayT * 2.7f)) * a; sway = Vector2.Lerp(sway, to, 1 - Mathf.Exp(-dt * 8));
        }
        void Keys()
        {
            if (screens.Capture()) return; bool K(Bind b) => In.Down(b); var n = screens.name; bool esc = In.Down(KeyCode.Escape) || !screens.Typing && K(Bind.Pause);
            if (inMenu) { if (n == "menu") { if (In.Down(KeyCode.Return) || In.Down(KeyCode.KeypadEnter)) screens.Enter(); else if (esc) screens.Back(); } else if (esc) screens.Back(); return; }
            if (n == "summary") { if (In.Down(KeyCode.Return) || In.Down(KeyCode.KeypadEnter)) ToBar(); return; }
            if (esc) { if (n != null) CloseUi(); else screens.Open("pause"); return; }
            if (n == "pause" || n == "settings") return; if (n == null && !Focus && !Me.dead) { screens.Open("pause"); return; }
            foreach (var (k, p) in new[] { (Bind.Inv, "inv"), (Bind.Map, "map"), (Bind.Skills, "skills"), (Bind.Journal, "journal"), (Bind.Dev, "dev") }) if (K(k) && !screens.Typing && (p != "map" || Raid != null)) { if (n == p) CloseUi(); else if (!Me.dead) OpenUi(p); return; }
            if (n != null) { if (screens.Typing) return; if (K(Bind.Rotate) && screens.grids.Dragging) screens.grids.Rotate(); else if (K(Bind.TakeAll) && n == "inv" && Me.open != null && Me.open.grid.items.Count > 0) screens.TakeAll(); else if (Enumerable.Range(0, Profile.QUICK_MAX).Any(q => K(Bind.Quick1 + q) && screens.grids.ToQuick(q))) { } else if (K(Bind.Use)) CloseUi(); return; }
            if (K(Bind.Torch) && Raid != null && !Me.dead) { view.torchWant = !view.TorchOn; sfx.Ui("tap"); } if (K(Bind.Laser) && Raid != null && !Me.dead) { set.laser = !set.laser; set.Save(); sfx.Ui("tap"); }
            bool picking = ammo.Tick(Time.deltaTime); if (K(Bind.Use)) { Interact(); return; } if (picking) return;
            if (K(Bind.Gun1)) Act("slot", "w1"); if (K(Bind.Gun2)) Act("slot", "w2"); if (K(Bind.Knife)) Act("slot", "knife");
            for (int q = 0; q < Profile.QUICK_MAX; q++) if (K(Bind.Quick1 + q)) Act("quick", null, q);
            int w = (K(Bind.Next) ? 1 : 0) - (K(Bind.Prev) ? 1 : 0); if (w == 0) return;
            var o = new[] { "w1", "w2", "knife" }.Where(s => Me.p.equip[s] != null).ToList(); int at = o.IndexOf(Me.active); if (o.Count > 0) Act("slot", o[(at + w + o.Count) % o.Count]);
        }
    }
}