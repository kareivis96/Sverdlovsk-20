// Точка входа: собирает сервер, сцену, звук и интерфейс, каждый кадр читает ввод и отправляет команды.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using S20.Sim;
using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace S20.Client
{
    public sealed class Game : MonoBehaviour
    {
        public const string ME = "p1";
        public GameServer server; public IStore store; public Session ses; public View view; public Hud hud; public Screens screens; public Sfx sfx; public Settings set; public Bot bot; public UIDocument doc;
        public double yaw; public bool inMenu, busy; Lib lib; double acc; bool tap; string stamp = "", warned; int tick; float finishT; Summary finish; float settle; VisualElement load; Label tip; PanelSettings panel;
        public Room Room => ses.room; public RaidRoom Raid => ses.room as RaidRoom; public bool InBar => ses.room.kind == "bar"; public Player Me => ses.me; bool Auto => bot != null && !bot.human; bool Focus => Application.isFocused || bot != null;
        public static string SaveDir => Path.Combine(Application.persistentDataPath, "save");
        /// <summary>Есть ли начатая игра.</summary>
        public bool HasSave => store is FileStore f && f.Has(ME);

        void Start()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); bot = Bot.FromArgs(this);
            Data.Load(Resources.Load<TextAsset>("data").text); In.set = set = new Settings(bot != null ? "test." : ""); lib = new Lib();
            store = bot != null ? bot.Store() : new FileStore(SaveDir); server = new GameServer(store); ses = server.Join(ME);
            sfx = new Sfx(transform) { set = set }; view = new View(lib, transform); MakeUi(); Apply();
            if (bot == null || bot.wantsMenu) ToMenu(); else { if (!bot.wantsBar) server.Command(ME, new Cmd { t = "raid", seed = bot.seed }); Enter(); }
            Debug.Log($"S20: запуск за {sw.ElapsedMilliseconds} мс");
        }
        void MakeUi()
        {
            Ui.Fonts(); doc = gameObject.AddComponent<UIDocument>(); doc.panelSettings = panel = Instantiate(Resources.Load<PanelSettings>("UI/Panel"));
            var r = doc.rootVisualElement; r.styleSheets.Add(Resources.Load<StyleSheet>("UI/Game")); r.pickingMode = PickingMode.Ignore;
            r.style.position = Position.Absolute; r.style.left = r.style.right = r.style.top = r.style.bottom = 0; if (Ui.body) r.style.unityFontDefinition = new StyleFontDefinition(Ui.body);
            hud = new Hud(r) { set = set }; screens = new Screens(this, r); tip = Ui.T("", "tip"); load = Ui.Div("load", Ui.Plate("Собираем город по памяти"), tip); load.Show(false); r.Add(load); r.Q(className: "toasts").BringToFront();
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
        /// <summary>Главное меню. Из рейда можно выйти в любой момент: он останавливается и ждёт в меню.</summary>
        public void ToMenu()
        {
            if (Raid != null) server.Command(ME, new Cmd { t = Me.summary != null ? "leave" : "suspend" });
            inMenu = true; view.Load(new MenuRoom()); sfx.Ambient("menu"); hud.root.Show(false); screens.Open("menu"); if (ses.notice != null) { Say(ses.notice); ses.notice = null; }
        }
        /// <summary>Прерванный рейд, который ждёт решения игрока.</summary>
        public RaidInfo Broken => ses.raid;
        /// <summary>Возвращает в прерванный рейд. Он стоит на паузе, пока игрок не нажмёт «Продолжить».</summary>
        public void Resume() { if (!busy) StartCoroutine(Go("Возвращаемся в рейд", () => Send("resume"), () => { if (Raid == null) return; hud.Say("window", Raid.exitsOpen ? "Вы снова в рейде. Все Окна открыты." : "Вы снова в рейде.", 8); settle = 1; screens.Open("pause"); })); }
        /// <summary>Отказ от прерванного рейда: смерть в Периметре и бар без вещей.</summary>
        public void Abandon() { if (!busy) StartCoroutine(Go("Открываем бар", () => Send("abandon"), () => hud.Say("siren", "Из рейда вы не вернулись. Снаряжение и добыча пропали, схрон цел.", 10, "bad"))); }
        void OnApplicationQuit() { if (server == null) return; if (busy) store.Flush(); else server.Shutdown(); }
        void Warn() { if (store is FileStore f && f.Error != null && f.Error != warned) { warned = f.Error; Say(f.Error); } }
        /// <summary>Показывает комнату, в которой сейчас игрок.</summary>
        void Enter()
        {
            inMenu = false; if (bot?.weather != null && Raid != null) Room.map.weather = bot.weather;
            view.Load(Room); hud.Load(Room); sfx.Ambient(Room.map.weather); hud.root.Show(true); yaw = Me.yaw; acc = 0; finish = null; tap = false;
        }
        IEnumerator Go(string title, Func<Res> fn, Action after = null)
        {
            busy = true; screens.Close(); hud.root.Show(false); tip.text = Data.tips[UnityEngine.Random.Range(0, Data.tips.Count)]; load.Q<Label>().text = title; load.Show(true); yield return null; yield return null;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var job = Task.Run(fn); while (!job.IsCompleted) yield return null; if (job.IsFaulted) Debug.LogException(job.Exception.InnerException ?? job.Exception); long ms = sw.ElapsedMilliseconds;
            bool ok = !job.IsFaulted && job.Result.ok; if (ok) { Enter(); yield return null; Debug.Log($"S20: {title}: карта {ms} мс, сцена {sw.ElapsedMilliseconds - ms} мс"); } else { hud.root.Show(true); Say(job.IsFaulted ? "Не удалось собрать карту" : job.Result.msg); }
            load.Show(false); busy = false; if (ok) { if (job.Result.msg != null) Say(job.Result.msg); after?.Invoke(); }
        }
        Res Send(string t) => server.Command(ME, new Cmd { t = t, seed = bot?.seed });
        public void Play(bool fresh = false) { if (!busy) StartCoroutine(Go("Открываем бар", () => fresh ? Send("reset") : Res.Ok(), Welcome)); }
        void Welcome() { if (Me.p.raids == 0) hud.Say("window", "Это бар «Дублёр». Торговцы у стен, гермодверь в рейд за вашей спиной.", 9); }
        public void ToRaid() { if (!busy) StartCoroutine(Go("Собираем город по памяти", () => Send("raid"), Hello)); }
        public void ToBar() { if (!busy) StartCoroutine(Go("Возвращаемся в бар", () => Send("leave"))); }
        void Hello()
        {
            var m = Room.map; if (Raid.marks.Count > 0) hud.Say("quest", "Место наряда отмечено на карте.", 10); hud.Say("window", "Окна без рюкзака и без брони открыты сразу. Остальные откроются через пять минут.", 10);
            if (m.infected != null) hud.Say("bio", $"Заражена область: {Data.areas[m.infected].name}.", 10); string w = m.weather; hud.Say("window", "Вы в Периметре. " + (w == "fog" ? "Туман, дальше двадцати метров не видно." : w == "rain" ? "Дождь, шаги слышно хуже." : w == "sunset" ? "Закат." : w == "night" ? "Ночь, фонарь включён." : "Пасмурно."), 10);
        }

        /* ---------- Команды ---------- */
        public Res Do(Cmd c, bool quiet = false)
        {
            var r = server.Command(ME, c);
            if (r.ok) { if (c.t == "move" || c.t == "drop" || c.t == "bind" || c.t == "split" || c.t == "unload") sfx.Ui("move"); } else if (!quiet && r.msg != null) Say(r.msg);
            Warn(); if (screens.IsOpen) screens.Draw(); return r;
        }
        public void Say(string t, bool bad = true) { hud.Msg(t, bad); if (bad) sfx.Ui("no"); }
        public void CloseUi()
        {
            var n = screens.name; if (n == "summary" || n == "menu") return; if (n == "settings") { screens.Back(); return; }
            if (Me.open != null) server.Command(ME, new Cmd { t = "close" }); screens.Close();
        }
        public void OpenUi(string n, object arg = null) { if (n != "inv" && Me.open != null) server.Command(ME, new Cmd { t = "close" }); screens.Open(n, arg); }
        public void Act(string a, string slot = null, int i = 0) => server.Command(ME, new Cmd { t = "action", a = a, slot = slot, i = i });
        public void Interact()
        {
            var r = server.Command(ME, new Cmd { t = "interact" }); if (r.msg != null) { Say(r.msg); return; } if (r.open) { screens.Open("inv"); return; }
            var a = r.act?.act; if (a == null) return; if (a.kind == "trader") screens.Open("trade", a.id); else if (a.kind == "patron") screens.Open("patron", a.i); else screens.Open(a.kind == "bench" ? "craft" : a.kind == "stash" ? "inv" : a.kind);
        }

        /* ---------- Кадр ---------- */
        void Update()
        {
            float dt = Mathf.Min(.1f, Time.deltaTime); bot?.Think(dt); if (!Auto && !busy) Keys(); Fit(); Mouse();
            if (busy) { hud.Toasts(dt); In.EndFrame(); return; }
            var me = Me; if (inMenu) { view.Title(dt); sfx.Update(dt, me, yaw, view.Shown, true); hud.Toasts(dt); In.EndFrame(); return; }
            var i = me.input; bool ui = screens.IsOpen, still = screens.name == "pause" || screens.name == "settings";
            if (!Auto) Read(i, ui); i.yaw = yaw; if (!still) Step(dt, me, i, ui); if (Me != me) { In.EndFrame(); return; }
            if (finish != null && screens.name != "summary" && (finishT -= dt) <= 0) screens.Open("summary", finish);
            // После возврата в рейд правила стоят на паузе, но камера, крыши и показания успевают занять свои места
            bool calm = still && settle <= 0; settle -= dt; view.Render(calm ? .0001f : dt, me, yaw, still ? 1 : acc / GameServer.TICK); sfx.Update(dt, me, yaw, Room, still);
            hud.Frame(me, yaw, view, calm ? 0 : dt); hud.Toasts(dt); screens.MapTick();
            // Окна следят за тем, что меняется без участия игрока
            if (++tick % 12 == 0) { Warn(); var s = screens.name == "inv" ? $"{me.open?.id}|{me.open?.stamp}|{me.use?.id}|{Math.Round((me.st?.weight ?? 0) * 10)}|{string.Join(",", me.p.equip.Values.Select(q => q?.uid))}" : screens.name == "craft" ? "e" + Math.Floor(me.p.EnergyNow(U.Now())) : ""; if (s != stamp) { stamp = s; if (s != "") screens.Draw(); } }
            In.EndFrame();
        }
        void Mouse()
        {
            var want = bot != null || screens.IsOpen || inMenu || busy || !Focus ? CursorLockMode.None : CursorLockMode.Locked; if (Cursor.lockState != want) Cursor.lockState = want;
            bool show = want == CursorLockMode.None && !busy; if (Cursor.visible != show) Cursor.visible = show;
        }
        /// <summary>Шаги правил по 1/60 секунды и разбор событий.</summary>
        void Step(float dt, Player me, PlayerInput i, bool ui)
        {
            if (bot != null && bot.freeze) return; acc += dt; int n = 0;
            while (acc >= GameServer.TICK && n++ < 6) { server.Tick(GameServer.TICK); acc -= GameServer.TICK; tap = false; if (!Auto) i.fire = !ui && In.Get(Bind.Fire); }
            if (n >= 6) acc = 0;
            foreach (var e in Room.events.ToArray())
            {
                view.Event(e, me); sfx.Event(e, me); hud.Event(e, me); if (e.t == "reveal" || e.t == "note") screens.Draw();
                if (e.t == "finish" && e.who == me.id) { finish = e.summary; finishT = finish.result == "out" ? .5f : 1.7f; screens.Close(); }
            }
            Room.events.Clear();
        }
        void Read(PlayerInput i, bool ui)
        {
            if (ui) { i.mx = i.my = 0; i.sprint = i.fire = i.aim = false; tap = false; return; }
            int A(Bind a, Bind b) => (In.Get(a) ? 1 : 0) - (In.Get(b) ? 1 : 0);
            yaw = U.AngDiff(0, yaw + In.Turn * .052 * set.sens); i.mx = A(Bind.Right, Bind.Left); i.my = A(Bind.Forward, Bind.Back);
            i.sprint = In.Get(Bind.Sprint); tap |= In.Down(Bind.Fire); i.fire = In.Get(Bind.Fire) || tap; i.aim = In.Get(Bind.Aim);
        }
        void Keys()
        {
            if (screens.Capture()) return; bool K(Bind b) => In.Down(b); var n = screens.name; bool esc = In.Down(KeyCode.Escape) || K(Bind.Pause);
            if (inMenu) { if (n == "menu") { if (In.Down(KeyCode.Return) || In.Down(KeyCode.KeypadEnter)) screens.Enter(); else if (esc) screens.Open("menu"); } else if (esc) screens.Back(); return; }
            if (n == "summary") { if (In.Down(KeyCode.Return) || In.Down(KeyCode.KeypadEnter)) ToBar(); return; }
            if (esc) { if (n != null) CloseUi(); else screens.Open("pause"); return; }
            if (n == "pause" || n == "settings") return; if (n == null && !Focus && !Me.dead) { screens.Open("pause"); return; }
            foreach (var (k, p) in new[] { (Bind.Inv, "inv"), (Bind.Map, "map"), (Bind.Skills, "skills"), (Bind.Journal, "journal") }) if (K(k) && (p != "map" || Raid != null)) { if (n == p) CloseUi(); else if (!Me.dead) OpenUi(p); return; }
            if (n != null) { if (K(Bind.Rotate) && screens.grids.Dragging) screens.grids.Rotate(); else if (K(Bind.TakeAll) && n == "inv" && Me.open != null) screens.TakeAll(); else if (K(Bind.Use)) CloseUi(); return; }
            if (K(Bind.Roll)) { Read(Me.input, false); Me.input.yaw = yaw; Act("roll"); }
            if (K(Bind.Reload)) Act("reload"); if (K(Bind.Use)) { Interact(); return; }
            if (K(Bind.Gun1)) Act("slot", "w1"); if (K(Bind.Gun2)) Act("slot", "w2"); if (K(Bind.Knife)) Act("slot", "knife");
            for (int q = 0; q < Profile.QUICK_MAX; q++) if (K(Bind.Quick1 + q)) Act("quick", null, q);
            int w = (K(Bind.Next) ? 1 : 0) - (K(Bind.Prev) ? 1 : 0); if (w == 0) return;
            var o = new[] { "w1", "w2", "knife" }.Where(s => Me.p.equip[s] != null).ToList(); int at = o.IndexOf(Me.active); if (o.Count > 0) Act("slot", o[(at + w + o.Count) % o.Count]);
        }
    }
}