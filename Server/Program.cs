// Общий сервер Свердловска-20: консольная программа для Windows, Linux и Docker.
// Вся игра лежит в Lobby, здесь только запуск, часы и остановка.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using S20.Sim;
using S20.Sim.Net;

namespace S20.Server
{
    static class Program
    {
        const string HELP = @"Сервер Свердловска-20

  --port N       порт, TCP и UDP (по умолчанию 7979, переменная S20_PORT)
  --saves ПАПКА  где хранить игроков (по умолчанию saves рядом с программой, переменная S20_SAVES)
  --dev          разрешить всем игрокам меню разработчика (F1), то же делает S20_DEV=1
  --check        проверить, отвечает ли сервер на этой машине, и выйти
  --help         эта справка

Остановить сервер: Ctrl+C. Игроки сохранятся.";
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        static void Log(string s) => Console.WriteLine($"{DateTime.Now:dd.MM HH:mm:ss}  {s}");

        static int Main(string[] a)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
            string Env(string k) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrWhiteSpace(v) ? null : v; }
            string port = Env("S20_PORT"), saves = Env("S20_SAVES"); bool check = false, dev = Env("S20_DEV") is { } on && on != "0" && on != "false";
            for (int i = 0; i < a.Length; i++)
                if (a[i] == "--port" && i + 1 < a.Length) port = a[++i]; else if (a[i] == "--saves" && i + 1 < a.Length) saves = a[++i]; else if (a[i] == "--check") check = true; else if (a[i] == "--dev") dev = true;
                else { Console.WriteLine(HELP); return a[i] == "--help" || a[i] == "-h" ? 0 : 2; }
            int num = Net.PORT; if (port != null && (!int.TryParse(port, out num) || num < 1 || num > 65535)) { Console.Error.WriteLine($"Порт «{port}» не годится: нужно число от 1 до 65535."); return 2; }
            return check ? Check(num) : Serve(num, Path.GetFullPath(saves ?? Path.Combine(AppContext.BaseDirectory, "saves")), dev);
        }
        /// <summary>Для Docker: отвечает ли сервер, запущенный на этой же машине.</summary>
        static int Check(int port)
        {
            try { var l = new SockLink("127.0.0.1", port, 3); for (int i = 0; i < 60 && l.Open && l.Ping == 0; i++) Thread.Sleep(50); bool ok = l.Ping > 0; l.Close(); Console.WriteLine(ok ? "Сервер отвечает." : "Сервер не отвечает."); return ok ? 0 : 1; } catch (Exception e) { Console.WriteLine(e.Message); return 1; }
        }
        static int Serve(int port, string saves, bool dev)
        {
            string data = Path.Combine(AppContext.BaseDirectory, "data.json"); if (!File.Exists(data)) { Console.Error.WriteLine($"Нет файла {data}. Он должен лежать рядом с программой."); return 1; } Data.Load(File.ReadAllText(data));
            try { Directory.CreateDirectory(saves); string t = Path.Combine(saves, ".check"); File.WriteAllText(t, ""); File.Delete(t); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Console.Error.WriteLine($"В папку {saves} нельзя писать: {e.Message}"); return 1; }
            Listener net; try { net = new Listener(port); } catch (SocketException e) { Console.Error.WriteLine(e.SocketErrorCode == SocketError.AddressAlreadyInUse || e.SocketErrorCode == SocketError.AccessDenied ? $"Порт {port} занят. Возможно, сервер уже запущен. Другой порт: --port 7980" : $"Не удалось открыть порт {port}: {e.Message}"); return 1; }
            var store = new FileStore(saves) { background = true }; var lobby = new Lobby(store) { log = Log, dev = dev }; bool stop = false; using var done = new ManualResetEventSlim();
            // Закрытие окна даёт программе несколько секунд: за это время успеваем записать игроков
            void Halt(PosixSignalContext c) { c.Cancel = true; Volatile.Write(ref stop, true); if (c.Signal == PosixSignal.SIGHUP || c.Signal == PosixSignal.SIGTERM) done.Wait(4000); }
            using var s1 = PosixSignalRegistration.Create(PosixSignal.SIGINT, Halt); using var s2 = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Halt); using var s3 = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Halt);
            if (OperatingSystem.IsWindows()) timeBeginPeriod(1); // иначе пауза в одну миллисекунду длится пятнадцать
            Log($"Сервер запущен. Порт {net.Port}, TCP и UDP. Игроки хранятся в {saves}"); if (Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER") != "true") { var ips = Addresses(); if (ips.Length > 0) Log($"Адрес для друзей в этой сети: {string.Join(" или ", ips.Select(ip => net.Port == Net.PORT ? ip : ip + ":" + net.Port))}"); } if (dev) Log("Меню разработчика включено: любой игрок может выдать себе вещи, ставить врагов и менять погоду"); Log("Остановить: Ctrl+C");

            var clock = Stopwatch.StartNew(); double next = 0, worst = 0, spent = 0, report = 60; int ticks = 0, late = 0; string error = null, last = null; var work = new Stopwatch();
            while (!Volatile.Read(ref stop))
            {
                net.Pump(lobby); double now = clock.Elapsed.TotalSeconds; if (now - next > 0.5) { late++; next = now; } // машина уснула или не успевает: догонять не нужно
                for (int n = 0; now >= next && n < 6; n++) { work.Restart(); lobby.Step(GameServer.TICK); double ms = work.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms); spent += ms; ticks++; next += GameServer.TICK; net.Pump(lobby); }
                if (store.Error != error) { error = store.Error; if (error != null) Log(error); }
                if (now > report)
                { // Раз в минуту, если что-то поменялось или серверу тяжело
                    string state = lobby.Describe(); bool hard = spent / Math.Max(1, ticks) > 8 || late > 0; if (state != last || hard) Log($"{state}; такт {spent / Math.Max(1, ticks):0.0} мс, самый долгий {worst:0} мс{(late > 0 ? $", отставаний {late}" : "")}"); last = state; worst = spent = 0; ticks = late = 0; report = now + 60;
                }
                double left = next - clock.Elapsed.TotalSeconds; if (left > 0.0015) Thread.Sleep(Math.Min(5, (int)(left * 1000 - 0.5))); else if (left > 0) Thread.Yield();
            }
            Log("Останавливаюсь, сохраняю игроков"); lobby.Shutdown(); net.Stop(); store.Flush(); if (store.Error != null) Log(store.Error); Log("Сервер остановлен"); done.Set(); return 0;
        }
        /// <summary>Адреса этой машины в локальной сети и в VPN. 169.254 бывает у неподключённых карт, 198.18 у прокси-программ: по ним друзья не подключатся.</summary>
        static string[] Addresses()
        {
            try { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback).SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address).Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !ip.ToString().StartsWith("169.254.") && !ip.ToString().StartsWith("198.18.")).Select(ip => ip.ToString()).Distinct().ToArray(); }
            catch (NetworkInformationException) { return new string[0]; }
        }
    }
}
