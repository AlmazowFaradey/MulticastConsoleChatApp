using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ChatServer
{
    class Program
    {
        const string MulticastIp = "239.0.0.222";
        const int MulticastPort = 6003;
        const int TcpPort = 5000;
        static readonly IPAddress ServerIp = IPAddress.Parse("192.168.56.1");

        static readonly List<ClientInfo> clients = new();
        static readonly object gate = new();
        static readonly UdpClient multicastSender = new();

        static async Task Main()
        {
            multicastSender.Client.SetSocketOption(
                SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);
            multicastSender.MulticastLoopback = true;

            var listener = new TcpListener(ServerIp, TcpPort);
            listener.Start();
            Console.WriteLine($"Сервер: TCP {ServerIp}:{TcpPort}, multicast {MulticastIp}:{MulticastPort}");

            while (true)
            {
                TcpClient tcp = await listener.AcceptTcpClientAsync();
                _ = HandleClientAsync(tcp);
            }
        }

        static async Task HandleClientAsync(TcpClient tcp)
        {
            string? name = null;
            try
            {
                NetworkStream stream = tcp.GetStream();
                var reader = new StreamReader(stream, Encoding.UTF8);
                var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

                string? first = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(first))
                {
                    tcp.Close();
                    return;
                }
                name = first.Trim();

                lock (gate) clients.Add(new ClientInfo(tcp, name));
                Console.WriteLine($"[TCP] {name} подключился");
                await MulticastAsync($"* {name} присоединился");

                while (true)
                {
                    string? line = await reader.ReadLineAsync();
                    if (line == null) break;
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    Console.WriteLine($"[TCP] {name}: {line}");
                    await MulticastAsync($"{name}: {line}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка у {name ?? "?"}: {ex.Message}");
            }
            finally
            {
                if (name != null)
                {
                    lock (gate) clients.RemoveAll(c => c.Name == name);
                    Console.WriteLine($"[TCP] {name} отключился");
                    await MulticastAsync($"* {name} покинул чат");
                }
                tcp.Close();
            }
        }

        static async Task MulticastAsync(string message)
        {
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(message);
                await multicastSender.SendAsync(
                    data,
                    new IPEndPoint(IPAddress.Parse(MulticastIp), MulticastPort));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка multicast: {ex.Message}");
            }
        }

        class ClientInfo
        {
            public TcpClient Tcp { get; }
            public string Name { get; }
            public ClientInfo(TcpClient tcp, string name) { Tcp = tcp; Name = name; }
        }
    }
}