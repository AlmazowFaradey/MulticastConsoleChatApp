using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ChatClient
{
    class Program
    {
        const string ServerIp = "192.168.56.1";
        const int TcpPort = 5000;
        const string MulticastIp = "239.0.0.222";
        const int MulticastPort = 6003;

        static async Task Main()
        {
            Console.Write("Введите имя: ");
            string? name = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                Console.WriteLine("Пустое имя недопустимо.");
                return;
            }

            var udp = new UdpClient();
            udp.Client.SetSocketOption(
                SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, MulticastPort));
            var group = IPAddress.Parse(MulticastIp);
            udp.JoinMulticastGroup(group);
            udp.MulticastLoopback = true;

            using var cts = new CancellationTokenSource();

            Task receiveTask = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        UdpReceiveResult res = await udp.ReceiveAsync(cts.Token);
                        string text = Encoding.UTF8.GetString(res.Buffer);
                        Console.WriteLine(text);
                    }
                }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
                catch (Exception ex)
                {
                    Console.WriteLine($"Ошибка приёма multicast: {ex.Message}");
                }
            });

            using var tcp = new TcpClient();
            try
            {
                await tcp.ConnectAsync(ServerIp, TcpPort);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Не удалось подключиться к {ServerIp}:{TcpPort}: {ex.Message}");
                cts.Cancel();
                udp.DropMulticastGroup(group);
                udp.Dispose();
                return;
            }

            NetworkStream stream = tcp.GetStream();
            var writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

            await writer.WriteLineAsync(name);
            Console.WriteLine($"Подключено как {name}. Введите сообщение (/exit — выход):");

            while (true)
            {
                string? line = Console.ReadLine();
                if (line == null) break;
                if (line.Trim().Equals("/exit", StringComparison.OrdinalIgnoreCase)) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                try
                {
                    await writer.WriteLineAsync(line);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Ошибка отправки: {ex.Message}");
                    break;
                }
            }

            cts.Cancel();
            udp.DropMulticastGroup(group);
            udp.Dispose();
            tcp.Close();
            try { await receiveTask; } catch { }
        }
    }
}