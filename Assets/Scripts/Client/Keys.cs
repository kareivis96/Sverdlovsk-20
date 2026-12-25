// Настройки игрока и раскладка: какие действия есть, на каких клавишах они лежат, как клавиши называются по-русски.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace S20.Client
{
    /// <summary>Все действия, которые можно переназначить.</summary>
    public enum Bind { Forward, Back, Left, Right, Sprint, Jump, Crouch, LeanL, LeanR, Look, Fire, Aim, Reload, Gun1, Gun2, Knife, Next, Prev, Quick1, Quick2, Quick3, Quick4, Quick5, Quick6, Use, Torch, Laser, TakeAll, Rotate, Inv, Map, Skills, Journal, Pause, Dev }

    public sealed class Settings
    {
        // Игра
        public float ui = 1, bob = 1; public bool shake = true, dmg = true, names = true, north, fps, devLine, laser = true, hitmark = true;
        // Перекрестие: вид, цвет, размеры в точках экрана высотой 1080
        public int cross, crossColor = 0xE8F0E0; public float crossLen = 8, crossW = 2, crossGap = 4, crossDot = 2, crossLine = 1, crossA = .9f; public bool crossDyn = true, crossAds;
        // Видео
        public int limit, msaa = 4, shadows = 2; public bool vsync = true, ao = true, leaves = true; public float scale = 1, bright, fov = 90, grass = 42;
        // Звук
        public float vol = .8f, fx = 1, amb = 1, uiv = 1;
        // Управление
        public float sens = 1, sensAds = 1, sensY = 1; public bool invY, togAim, togCrouch, togSprint, togLean;
        /// <summary>Версия раскладки: у старых сохранённых клавиш меняются только те, что стояли по умолчанию.</summary>
        public int keysV;
        // Общий сервер: ник, адрес и метка этой машины. По метке сервер узнаёт, что вернулся тот же игрок
        public string nick = "", host = "127.0.0.1", client = "";
        public readonly Dictionary<Bind, KeyCode[]> keys = new Dictionary<Bind, KeyCode[]>();

        /// <summary>Порядок и подписи в разделе «Управление».</summary>
        public static readonly (string title, (Bind b, string name)[] list)[] GROUPS =
        {
            ("Движение", new[] { (Bind.Forward, "Вперёд"), (Bind.Back, "Назад"), (Bind.Left, "Влево"), (Bind.Right, "Вправо"), (Bind.Sprint, "Спринт"), (Bind.Jump, "Прыжок, перелезть"), (Bind.Crouch, "Присесть"), (Bind.LeanL, "Выглянуть влево"), (Bind.LeanR, "Выглянуть вправо"), (Bind.Look, "Осмотреться, удерживать") }),
            ("Оружие", new[] { (Bind.Fire, "Огонь"), (Bind.Aim, "Целиться"), (Bind.Reload, "Перезарядка, патроны"), (Bind.Gun1, "Оружие 1"), (Bind.Gun2, "Оружие 2"), (Bind.Knife, "Нож"), (Bind.Next, "Следующее оружие"), (Bind.Prev, "Предыдущее оружие"), (Bind.Torch, "Фонарь"), (Bind.Laser, "ЛЦУ") }),
            ("Быстрые слоты", new[] { (Bind.Quick1, "Слот 1"), (Bind.Quick2, "Слот 2"), (Bind.Quick3, "Слот 3"), (Bind.Quick4, "Слот 4"), (Bind.Quick5, "Слот 5"), (Bind.Quick6, "Слот 6") }),
            ("Вещи и окна", new[] { (Bind.Use, "Обыскать, взять, говорить, выйти"), (Bind.TakeAll, "Забрать всё при обыске"), (Bind.Rotate, "Повернуть вещь в сетке"), (Bind.Inv, "Вещи"), (Bind.Map, "Карта"), (Bind.Skills, "Ремесло"), (Bind.Journal, "Журнал"), (Bind.Pause, "Пауза"), (Bind.Dev, "Меню разработчика") }),
        };
        public static string NameOf(Bind b) => GROUPS.SelectMany(g => g.list).First(q => q.b == b).name;
        static KeyCode[] Def(Bind b)
        {
            const KeyCode N = KeyCode.None; KeyCode[] K(KeyCode a, KeyCode c = N) => new[] { a, c };
            switch (b)
            {
                case Bind.Forward: return K(KeyCode.W, KeyCode.UpArrow); case Bind.Back: return K(KeyCode.S, KeyCode.DownArrow); case Bind.Left: return K(KeyCode.A, KeyCode.LeftArrow); case Bind.Right: return K(KeyCode.D, KeyCode.RightArrow);
                case Bind.Sprint: return K(KeyCode.LeftShift, KeyCode.RightShift); case Bind.Look: return K(KeyCode.LeftAlt); case Bind.Jump: return K(KeyCode.Space); case Bind.Crouch: return K(KeyCode.LeftControl, KeyCode.C); case Bind.LeanL: return K(KeyCode.Q); case Bind.LeanR: return K(KeyCode.E); case Bind.Torch: return K(KeyCode.T); case Bind.Laser: return K(KeyCode.V); case Bind.Fire: return K(KeyCode.Mouse0); case Bind.Aim: return K(KeyCode.Mouse1); case Bind.Reload: return K(KeyCode.R);
                case Bind.Gun1: return K(KeyCode.Alpha1); case Bind.Gun2: return K(KeyCode.Alpha2); case Bind.Knife: return K(KeyCode.Alpha3); case Bind.Next: return K(KeyCode.WheelDown); case Bind.Prev: return K(KeyCode.WheelUp);
                case Bind.Use: return K(KeyCode.F); case Bind.TakeAll: return K(KeyCode.F); case Bind.Rotate: return K(KeyCode.R); case Bind.Inv: return K(KeyCode.Tab, KeyCode.I); case Bind.Map: return K(KeyCode.M); case Bind.Skills: return K(KeyCode.K); case Bind.Journal: return K(KeyCode.J); case Bind.Pause: return K(KeyCode.Escape); case Bind.Dev: return K(KeyCode.F1);
                default: return K(KeyCode.Alpha4 + (b - Bind.Quick1));
            }
        }
        /// <summary>Где действие слышит клавишу: 1 в игре, 2 в окнах, 3 везде. Одна клавиша может работать в игре и в окне по-разному.</summary>
        static int Scope(Bind b) => b == Bind.TakeAll || b == Bind.Rotate ? 2 : b >= Bind.Inv || b >= Bind.Quick1 && b <= Bind.Quick6 ? 3 : 1;
        public void ResetCross() { var d = new Settings(null, true); foreach (var f in Fields) if (f.Name.StartsWith("cross")) f.SetValue(this, f.GetValue(d)); }
        /// <summary>Исходные значения без чтения сохранённых.</summary>
        Settings(string pre, bool blank) { this.pre = pre; }
        public void ResetKeys() { foreach (Bind b in Enum.GetValues(typeof(Bind))) keys[b] = Def(b); }
        /// <summary>Назначает клавишу. Если она занята, прежнее действие получает освободившуюся. Возвращает это действие.</summary>
        public Bind? Assign(Bind b, int i, KeyCode k)
        {
            var old = keys[b][i]; if (old == k) return null; Bind? other = null; if (keys[b][1 - i] == k) { keys[b][1 - i] = old; keys[b][i] = k; Save(); return null; }
            if (k != KeyCode.None) foreach (var o in keys) for (int j = 0; j < 2; j++) if (o.Key != b && o.Value[j] == k && (Scope(o.Key) & Scope(b)) != 0) { bool free = old != KeyCode.None && !keys.Any(q => q.Key != b && q.Key != o.Key && q.Value.Contains(old) && (Scope(q.Key) & Scope(o.Key)) != 0); o.Value[j] = free ? old : KeyCode.None; old = KeyCode.None; other = o.Key; }
            keys[b][i] = k; Save(); return other;
        }

        /* ---------- Хранение ---------- */
        readonly string pre; static IEnumerable<FieldInfo> Fields => typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool) || f.FieldType == typeof(string));
        /// <summary>pre отделяет настройки проверочных прогонов от настроек игрока.</summary>
        public Settings(string pre = "")
        {
            this.pre = pre; ResetKeys(); foreach (var f in Fields) { string k = pre + f.Name; if (!PlayerPrefs.HasKey(k)) continue; if (f.FieldType == typeof(float)) f.SetValue(this, PlayerPrefs.GetFloat(k)); else if (f.FieldType == typeof(int)) f.SetValue(this, PlayerPrefs.GetInt(k)); else if (f.FieldType == typeof(string)) f.SetValue(this, PlayerPrefs.GetString(k)); else f.SetValue(this, PlayerPrefs.GetInt(k) == 1); }
            foreach (Bind b in Enum.GetValues(typeof(Bind))) { var s = PlayerPrefs.GetString(pre + "key." + b, "").Split(' '); for (int i = 0; i < 2 && s.Length == 2; i++) if (Enum.TryParse(s[i], out KeyCode c)) keys[b][i] = c; }
            // Прежняя версия игры пишет старые клавиши поверх новых, поэтому совпадения проверяются при каждом запуске
            bool old = keysV < 2 || keys[Bind.Use][0] == KeyCode.E && keys[Bind.LeanR][0] == KeyCode.E; if (old || keysV < 3) { keysV = 3; Migrate(old); }
        }
        /// <summary>Свои назначения игрока остаются, а действие, которого раньше не было, не занимает чужую клавишу. old: раскладка от вида сверху, в ней действие лежало на E.</summary>
        void Migrate(bool old)
        {
            PlayerPrefs.DeleteKey(pre + "key.Roll"); if (old && keys[Bind.Use][0] == KeyCode.E) keys[Bind.Use][0] = KeyCode.F; var added = new[] { Bind.Look, Bind.Laser, Bind.Dev };
            foreach (var b in old ? new[] { Bind.Use, Bind.Jump, Bind.Crouch, Bind.LeanL, Bind.LeanR, Bind.Torch }.Concat(added) : added) for (int i = 0; i < 2; i++) { var k = keys[b][i]; if (k != KeyCode.None && keys.Any(q => q.Key != b && q.Value.Contains(k) && (Scope(q.Key) & Scope(b)) != 0)) keys[b][i] = KeyCode.None; }
        }
        public void Save()
        {
            foreach (var f in Fields) { string k = pre + f.Name; var v = f.GetValue(this); if (v is float x) PlayerPrefs.SetFloat(k, x); else if (v is string s) PlayerPrefs.SetString(k, s); else PlayerPrefs.SetInt(k, v is bool b ? b ? 1 : 0 : (int)v); }
            foreach (var e in keys) PlayerPrefs.SetString(pre + "key." + e.Key, e.Value[0] + " " + e.Value[1]); PlayerPrefs.Save();
        }
        public void Forget() { foreach (var f in Fields) PlayerPrefs.DeleteKey(pre + f.Name); foreach (var e in keys) PlayerPrefs.DeleteKey(pre + "key." + e.Key); PlayerPrefs.Save(); }

        /// <summary>Передаёт движку то, что относится к картинке. Режим окна и разрешение меняются отдельной кнопкой.</summary>
        public void Video(View view)
        {
            QualitySettings.vSyncCount = vsync ? 1 : 0; Application.targetFrameRate = vsync || limit <= 0 ? -1 : limit;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset a) { a.renderScale = Mathf.Clamp(scale, .5f, 1); a.msaaSampleCount = Mathf.Max(1, msaa); foreach (var d in a.rendererDataList) if (d != null) foreach (var f in d.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) f.SetActive(ao); }
            view.Shadows(shadows); view.Bright(bright);
        }
    }

    /// <summary>Клавиши и мышь. Проверочный бот подставляет сюда свои нажатия.</summary>
    public static class In
    {
        public static Settings set; public static HashSet<KeyCode> fake; public static float fakeTurn, fakeLook, fakeWheel; static readonly HashSet<KeyCode> was = new HashSet<KeyCode>(); static readonly KeyCode[] ALL = ((KeyCode[])Enum.GetValues(typeof(KeyCode))).Where(k => k != KeyCode.None && k < KeyCode.JoystickButton0 && k != KeyCode.WheelUp && k != KeyCode.WheelDown).Distinct().ToArray();
        static bool IsWheel(KeyCode k) => k == KeyCode.WheelUp || k == KeyCode.WheelDown;
        public static bool Get(KeyCode k) => k != KeyCode.None && (IsWheel(k) ? Down(k) : fake != null ? fake.Contains(k) : Input.GetKey(k));
        public static bool Down(KeyCode k) => k != KeyCode.None && (IsWheel(k) ? (k == KeyCode.WheelUp ? Wheel > 0 : Wheel < 0) : fake != null ? fake.Contains(k) && !was.Contains(k) : Input.GetKeyDown(k));
        public static bool Get(Bind b) { var k = set.keys[b]; return Get(k[0]) || Get(k[1]); }
        public static bool Down(Bind b) { var k = set.keys[b]; return Down(k[0]) || Down(k[1]); }
        public static float Turn => fake != null ? fakeTurn : Input.GetAxisRaw("Mouse X"); public static float Look => fake != null ? fakeLook : Input.GetAxisRaw("Mouse Y"); public static float Wheel => fake != null ? fakeWheel : Input.mouseScrollDelta.y;
        public static void EndFrame() { if (fake == null) return; was.Clear(); was.UnionWith(fake); fakeTurn = fakeLook = fakeWheel = 0; }
        /// <summary>Что нажали в этом кадре: нужно окну, которое ждёт новую клавишу.</summary>
        public static KeyCode Any() { if (Wheel != 0) return Wheel > 0 ? KeyCode.WheelUp : KeyCode.WheelDown; if (fake == null && !Input.anyKeyDown) return KeyCode.None; foreach (var k in ALL) if (Down(k)) return k; return KeyCode.None; }
        public static bool MouseHeld => fake != null ? fake.Any(k => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) : Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);

        static readonly Dictionary<KeyCode, string> NAME = new Dictionary<KeyCode, string>
        {
            [KeyCode.None] = "нет", [KeyCode.LeftShift] = "Shift", [KeyCode.RightShift] = "Пр. Shift", [KeyCode.LeftControl] = "Ctrl", [KeyCode.RightControl] = "Пр. Ctrl", [KeyCode.LeftAlt] = "Alt", [KeyCode.RightAlt] = "Пр. Alt", [KeyCode.Space] = "Пробел", [KeyCode.Return] = "Enter", [KeyCode.KeypadEnter] = "Num Enter", [KeyCode.Escape] = "Esc", [KeyCode.CapsLock] = "Caps",
            [KeyCode.UpArrow] = "Вверх", [KeyCode.DownArrow] = "Вниз", [KeyCode.LeftArrow] = "Влево", [KeyCode.RightArrow] = "Вправо", [KeyCode.Mouse0] = "ЛКМ", [KeyCode.Mouse1] = "ПКМ", [KeyCode.Mouse2] = "СКМ", [KeyCode.Mouse3] = "Мышь 4", [KeyCode.Mouse4] = "Мышь 5", [KeyCode.Mouse5] = "Мышь 6", [KeyCode.Mouse6] = "Мышь 7", [KeyCode.WheelUp] = "Колесо вверх", [KeyCode.WheelDown] = "Колесо вниз",
            [KeyCode.Comma] = ",", [KeyCode.Period] = ".", [KeyCode.Slash] = "/", [KeyCode.Semicolon] = ";", [KeyCode.Quote] = "Э", [KeyCode.LeftBracket] = "Х", [KeyCode.RightBracket] = "Ъ", [KeyCode.Backslash] = "Слеш", [KeyCode.Minus] = "-", [KeyCode.Equals] = "=", [KeyCode.BackQuote] = "Ё", [KeyCode.PageUp] = "PgUp", [KeyCode.PageDown] = "PgDn", [KeyCode.Insert] = "Ins", [KeyCode.Delete] = "Del",
        };
        public static string Name(KeyCode k) => NAME.TryGetValue(k, out var s) ? s : k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9 ? (k - KeyCode.Alpha0) + "" : k >= KeyCode.Keypad0 && k <= KeyCode.Keypad9 ? "Num " + (k - KeyCode.Keypad0) : k.ToString();
        /// <summary>Подпись действия для подсказок: основная клавиша, а если её сняли, то запасная.</summary>
        /// <summary>Клавиши быстрых слотов одной подписью: «4–9», а если их переназначили, то через пробел.</summary>
        public static string QuickKeys() { var q = Enumerable.Range(0, S20.Sim.Profile.QUICK_MAX).Select(i => Bind.Quick1 + i).ToList(); return q.Select((b, i) => set.keys[b][0] == set.keys[q[0]][0] + i).All(o => o) ? Name(q[0]) + "–" + Name(q[q.Count - 1]) : string.Join(" ", q.Select(Name)); }
        public static string Name(Bind b) { var k = set.keys[b]; return Name(k[0] != KeyCode.None ? k[0] : k[1]); }
    }
}
