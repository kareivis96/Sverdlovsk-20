// Сокеты. По TCP идёт всё, что нельзя потерять, по UDP ввод игроков и снимки мира. Если UDP не проходит, те же пакеты идут по TCP.
// Пакет UDP: ключ соединения (8 байт), признаки (1 байт), содержимое. Ключ сервер выдаёт по TCP сразу после подключения.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;

namespace S20.Sim.Net
{
    /// <summary>Одно соединение, общее для клиента и сервера: поток TCP с очередью на отправку.</summary>
    abstract class Wire
    {
        internal const int KEY = 4, HEAD = 9, HEARD = 1; internal const double DEAD = 10, FRESH = 1.5; static readonly double Hz = Stopwatch.Frequency; internal static double Clock => Stopwatch.GetTimestamp() / Hz;
        protected readonly Socket tcp; readonly Queue<byte[]> queue = new Queue<byte[]>(); int bytes; bool closing, closed; readonly bool pack; readonly int most; long heardAt; protected long udpAt; public string why; internal ulong token;
        protected Wire(Socket s, bool pack, int most) { tcp = s; this.pack = pack; this.most = most; tcp.NoDelay = true; try { tcp.SendTimeout = 15000; } catch (SocketException) { } heardAt = Stopwatch.GetTimestamp(); }
        public int Backlog { get { lock (queue) return bytes; } } public double Silence => (Stopwatch.GetTimestamp() - Interlocked.Read(ref heardAt)) / Hz; public bool Open { get { lock (queue) return !closed && !closing; } }
        /// <summary>Эта сторона сама решила закрыть соединение и больше ничего не принимает.</summary>
        internal bool Shut { get { lock (queue) return closing; } }
        /// <summary>Приходит ли от другой стороны UDP прямо сейчас.</summary>
        protected bool Hears { get { long t = Interlocked.Read(ref udpAt); return t != 0 && (Stopwatch.GetTimestamp() - t) / Hz < FRESH; } }
        protected void Run(string name) { new Thread(Read) { IsBackground = true, Name = name + " чтение" }.Start(); new Thread(Write) { IsBackground = true, Name = name + " отправка" }.Start(); }
        protected void Put(int kind, byte[] body) { var f = Frame.Make(kind, body, pack && kind != (int)Msg.Fast); lock (queue) { if (closing || closed) return; queue.Enqueue(f); bytes += f.Length; Monitor.Pulse(queue); } }
        /// <summary>Закрывает соединение, но сначала досылает всё, что уже в очереди.</summary>
        public void Close() { lock (queue) { closing = true; Monitor.Pulse(queue); } }
        void Kill(string text) { lock (queue) { if (closed) return; closed = true; why ??= text; Monitor.PulseAll(queue); } try { tcp.Shutdown(SocketShutdown.Both); } catch (SocketException) { } catch (ObjectDisposedException) { } tcp.Close(); Gone(); }
        /// <summary>Соединения больше нет. Вызывается один раз из любого потока.</summary>
        protected virtual void Gone() { }
        protected abstract void Got(int kind, byte[] body);
        /// <summary>Раз в секунду, пока соединение открыто.</summary>
        protected virtual void Beat() { }

        void Write()
        {
            double beat = Clock; try
            {
                while (true)
                {
                    byte[] f = null; bool end = false; lock (queue)
                    {
                        if (queue.Count == 0 && !closing && !closed) Monitor.Wait(queue, 250); if (closed) return; if (queue.Count > 0) { f = queue.Dequeue(); bytes -= f.Length; } else end = closing;
                    }
                    if (f != null) { int at = 0; while (at < f.Length) at += tcp.Send(f, at, f.Length - at, SocketFlags.None); }
                    if (end) { tcp.Shutdown(SocketShutdown.Send); for (int i = 0; i < 40; i++) { lock (queue) if (closed) return; Thread.Sleep(50); } Kill("соединение закрыто"); return; }
                    double now = Clock; if (now - beat >= 1) { beat = now; if (Silence > DEAD) { Kill("Сервер не отвечает."); return; } Beat(); }
                }
            }
            catch (SocketException) { Kill("Соединение прервалось."); } catch (ObjectDisposedException) { Kill("Соединение прервалось."); }
        }
        bool Fill(byte[] b, int n) { int at = 0; while (at < n) { int k = tcp.Receive(b, at, n - at, SocketFlags.None); if (k <= 0) return false; at += k; Interlocked.Exchange(ref heardAt, Stopwatch.GetTimestamp()); } return true; }
        void Read()
        {
            var head = new byte[Frame.HEAD]; try
            {
                while (Fill(head, Frame.HEAD))
                {
                    int n = Frame.Size(head); if (n < 0 || n > most) { Kill("Неверное сообщение."); return; } var body = new byte[n]; if (!Fill(body, n)) break; var (kind, data) = Frame.Open(head[4], body, most);
                    if (kind == (int)Msg.Ping) Put((int)Msg.Pong, data); else Got(kind, data);
                }
                Kill("Соединение закрыто.");
            }
            catch (WireException) { Kill("Неверное сообщение."); } catch (SocketException) { Kill("Соединение прервалось."); } catch (ObjectDisposedException) { Kill("Соединение прервалось."); }
        }
        /// <summary>Windows отвечает ошибкой на приём, если прошлый пакет до кого-то не дошёл. Для нас это не ошибка.</summary>
        internal static void Quiet(Socket udp) { try { udp.IOControl(-1744830452, new byte[] { 0, 0, 0, 0 }, null); } catch (Exception e) when (e is SocketException || e is PlatformNotSupportedException || e is NotSupportedException || e is NotImplementedException || e is InvalidOperationException) { } }
        internal static byte[] Packet(ulong key, bool heard, byte[] body) { var o = new byte[HEAD + body.Length]; for (int i = 0; i < 8; i++) o[i] = (byte)(key >> i * 8); o[8] = (byte)(heard ? HEARD : 0); Buffer.BlockCopy(body, 0, o, HEAD, body.Length); return o; }
        internal static ulong Key(byte[] b) { ulong k = 0; for (int i = 0; i < 8; i++) k |= (ulong)b[i] << i * 8; return k; }
        internal static byte[] Cut(byte[] b, int from, int n) { var o = new byte[n]; Buffer.BlockCopy(b, from, o, 0, n); return o; }
    }

    /// <summary>Связь клиента с сервером. Конструктор ждёт соединения, поэтому вызывается не из главного потока.</summary>
    public sealed class SockLink : ILink
    {
        /// <summary>Проверка: не пользоваться UDP, как если бы его не пропускал роутер.</summary>
        public static bool tcpOnly;
        sealed class Line : Wire
        {
            public readonly ConcurrentQueue<(Msg, byte[])> inbox = new ConcurrentQueue<(Msg, byte[])>(); readonly Socket udp; readonly EndPoint to; volatile bool heard; public double ping; volatile bool ready;
            public Line(Socket s, EndPoint to) : base(s, false, Frame.MAX_OUT) { this.to = to; if (!tcpOnly) try { udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); Quiet(udp); udp.Bind(new IPEndPoint(IPAddress.Any, 0)); new Thread(Listen) { IsBackground = true, Name = "Сеть UDP" }.Start(); } catch (SocketException) { udp = null; } Run("Сеть"); }
            public void Say(Msg kind, byte[] body) => Put((int)kind, body);
            public void Fast(byte[] body)
            {
                if (ready && udp != null) try { udp.SendTo(Packet(token, Hears, body), to); } catch (SocketException) { } catch (ObjectDisposedException) { }
                // Пока сервер не подтвердил, что слышит UDP, то же самое идёт по TCP
                if ((!heard || !Hears) && Backlog < 16000) Put((int)Msg.Fast, body);
            }
            void Listen()
            {
                var b = new byte[2048]; EndPoint from = new IPEndPoint(IPAddress.Any, 0); while (Open)
                {
                    try { int n = udp.ReceiveFrom(b, ref from); if (n < HEAD || !ready || Key(b) != token) continue; Interlocked.Exchange(ref udpAt, Stopwatch.GetTimestamp()); heard = (b[8] & HEARD) != 0; if (n > HEAD) inbox.Enqueue((Msg.Fast, Cut(b, HEAD, n - HEAD))); }
                    catch (SocketException e) { if (e.SocketErrorCode == SocketError.Interrupted || !Open) return; Thread.Sleep(5); } catch (ObjectDisposedException) { return; }
                }
            }
            protected override void Got(int kind, byte[] body)
            {
                if (kind == KEY) { token = new Rd(body).U64(); ready = true; return; } if (kind == (int)Msg.Pong) { double t = Clock - new Rd(body).F64(); ping = ping == 0 ? t : ping + (t - ping) * 0.3; return; }
                if (inbox.Count > 20000) { Close(); return; } inbox.Enqueue(((Msg)kind, body));
            }
            protected override void Beat() => Put((int)Msg.Ping, new Wr(8).F64(Clock).Done());
            protected override void Gone() { try { udp?.Close(); } catch (SocketException) { } }
        }
        readonly Line line;
        public SockLink(string host, int port, double wait = 5)
        {
            IPAddress ip = null; if (!IPAddress.TryParse(host, out ip)) { try { foreach (var a in Dns.GetHostAddresses(host)) if (a.AddressFamily == AddressFamily.InterNetwork) { ip = a; break; } } catch (SocketException) { } catch (ArgumentException) { } if (ip == null) throw new Exception($"Адрес «{host}» не найден."); }
            if (ip.AddressFamily != AddressFamily.InterNetwork) throw new Exception("Нужен адрес вида 192.168.0.5."); var to = new IPEndPoint(ip, port); var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try { var h = s.BeginConnect(to, null, null); if (!h.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(wait))) throw new Exception($"Сервер {ip}:{port} не отвечает."); s.EndConnect(h); }
            catch (SocketException e) { s.Close(); throw new Exception(e.SocketErrorCode == SocketError.ConnectionRefused ? $"По адресу {ip}:{port} сервер не запущен." : $"Сервер {ip}:{port} не отвечает."); } catch (Exception) { s.Close(); throw; }
            line = new Line(s, to);
        }
        public bool Open => line.Open; public string Why => line.why; public double Ping => line.ping; public double Silence => line.Silence; public void Close() => line.Close();
        public void Send(Msg kind, byte[] body) => line.Say(kind, body); public void Fast(byte[] body) => line.Fast(body);
        public bool Next(out Msg kind, out byte[] body) { if (line.inbox.TryDequeue(out var q)) { (kind, body) = q; return true; } kind = 0; body = null; return false; }
    }

    /// <summary>Принимает подключения и складывает пришедшее в очередь. Разбирает её один поток: тот, который считает игру.</summary>
    public sealed class Listener
    {
        const int CROWD = 48, PER_IP = 16, FLOOD = 3000; const double GREET = 6;
        sealed class Conn : Wire, IPeer
        {
            readonly Listener host; public volatile EndPoint far; volatile bool heard; public readonly IPAddress ip; public readonly double born = Clock; public volatile bool named; public int waiting; int over; public string Where { get; }
            public Conn(Listener host, Socket s, ulong token) : base(s, true, Frame.MAX_IN) { this.host = host; this.token = token; var e = (IPEndPoint)s.RemoteEndPoint; ip = e.Address; Where = e.ToString(); Put(KEY, new Wr(8).U64(token).Done()); }
            public void Start() => Run("Клиент " + Where);
            public void Send(Msg kind, byte[] body) => Put((int)kind, body);
            public void Fast(byte[] body)
            {
                var to = far; bool udp = to != null && Hears; if (udp) host.Shoot(Packet(token, true, body), to); if ((!udp || !heard) && Backlog < 32000) Put((int)Msg.Fast, body);
            }
            public void Shot(byte[] b, int n, EndPoint from) { Interlocked.Exchange(ref udpAt, Stopwatch.GetTimestamp()); if (!from.Equals(far)) far = from; heard = (b[8] & HEARD) != 0; if (n > HEAD) Pass(Msg.Fast, Cut(b, HEAD, n - HEAD)); }
            void Pass(Msg k, byte[] body) { if (Interlocked.Increment(ref waiting) > FLOOD) { Interlocked.Decrement(ref waiting); if (Interlocked.Increment(ref over) == 200) { why = "слишком много сообщений"; Close(); } return; } host.inbox.Enqueue((this, k, body)); }
            protected override void Got(int kind, byte[] body) { if (kind == (int)Msg.Hello) named = true; else if (kind == (int)Msg.Pong || kind < (int)Msg.Fast) return; Pass((Msg)kind, body); }
            protected override void Beat() { if (!named && Clock - born > GREET) Close(); }
            protected override void Gone() { host.live.TryRemove(token, out _); host.inbox.Enqueue((this, 0, null)); }
        }
        readonly ConcurrentQueue<(Conn, Msg, byte[])> inbox = new ConcurrentQueue<(Conn, Msg, byte[])>(); readonly ConcurrentDictionary<ulong, Conn> live = new ConcurrentDictionary<ulong, Conn>(); readonly Socket tcp, udp; volatile bool stop; readonly RandomNumberGenerator rnd = RandomNumberGenerator.Create();
        public int Port { get; } public int Count => live.Count;
        public Listener(int port)
        {
            tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp); try
            {
                // На Windows без этого второй сервер на том же порту запустился бы молча
                if (Environment.OSVersion.Platform == PlatformID.Win32NT) tcp.ExclusiveAddressUse = true; else tcp.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); tcp.Bind(new IPEndPoint(IPAddress.Any, port)); Port = ((IPEndPoint)tcp.LocalEndPoint).Port; Wire.Quiet(udp); udp.ReceiveBufferSize = udp.SendBufferSize = 1 << 20; udp.Bind(new IPEndPoint(IPAddress.Any, Port)); tcp.Listen(16);
            }
            catch (SocketException) { tcp.Close(); udp.Close(); throw; }
            new Thread(Accept) { IsBackground = true, Name = "Подключения" }.Start(); new Thread(Shots) { IsBackground = true, Name = "UDP" }.Start();
        }
        void Accept()
        {
            var b = new byte[8]; while (!stop)
            {
                Socket s; try { s = tcp.Accept(); } catch (SocketException) { if (stop) return; Thread.Sleep(20); continue; } catch (ObjectDisposedException) { return; }
                try
                {
                    int same = 0; var ip = ((IPEndPoint)s.RemoteEndPoint).Address; foreach (var c in live.Values) if (c.ip.Equals(ip)) same++; if (live.Count >= CROWD || same >= PER_IP) { s.Close(); continue; }
                    ulong key; do { rnd.GetBytes(b); key = Wire.Key(b); } while (key == 0 || live.ContainsKey(key)); var n = new Conn(this, s, key); live[key] = n; n.Start();
                }
                catch (SocketException) { s.Close(); } catch (ObjectDisposedException) { }
            }
        }
        void Shots()
        {
            var b = new byte[4096]; EndPoint from = new IPEndPoint(IPAddress.Any, 0); while (!stop)
                try { int n = udp.ReceiveFrom(b, ref from); if (n >= Wire.HEAD && live.TryGetValue(Wire.Key(b), out var c)) { c.Shot(b, n, from); from = new IPEndPoint(IPAddress.Any, 0); } }
                catch (SocketException) { if (stop) return; Thread.Sleep(1); } catch (ObjectDisposedException) { return; }
        }
        void Shoot(byte[] b, EndPoint to) { try { udp.SendTo(b, to); } catch (SocketException) { } catch (ObjectDisposedException) { } }
        /// <summary>Передаёт серверу игры всё, что пришло с прошлого раза.</summary>
        public void Pump(Lobby lobby)
        {
            for (int i = 0; i < 50000 && inbox.TryDequeue(out var q); i++)
            {
                var (c, k, body) = q; if (body == null) { lobby.Leave(c); continue; } Interlocked.Decrement(ref c.waiting); if (c.Shut) continue; if (k == Msg.Fast) lobby.Fast(c, body); else lobby.Message(c, k, body);
            }
        }
        public void Stop() { stop = true; try { tcp.Close(); } catch (SocketException) { } Thread.Sleep(300); try { udp.Close(); } catch (SocketException) { } }
    }
}
