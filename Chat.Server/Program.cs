using System.Net;
using System.Net.Sockets;
using Chat.Server;

Console.Title = "Сетевой чат — сервер";
int port = 5000;
if (args.Length > 0 && args[0] != "--local" && (!int.TryParse(args[0], out port) || port is < 1 or > 65535))
{
    Console.WriteLine("Укажите порт от 1 до 65535. Пример — Chat.Server.exe 5000");
    return 1;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    string folder = Path.Combine(Environment.GetEnvironmentVariable("NETWORKCHAT_DATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NetworkChat", "Server");
    Directory.CreateDirectory(folder);
    string path = Path.Combine(folder, $"chat-{port}.sqlite");
    bool localOnly = args.Contains("--local");
    using var listener = new TcpListener(localOnly ? IPAddress.Loopback : IPAddress.Any, port);
    listener.Server.ExclusiveAddressUse = true;
    listener.Start();
    using var history = new SqliteHistory(path);
    Console.WriteLine($"Сетевой чат  •  порт {port}\nНа этом компьютере — 127.0.0.1");
    if (!localOnly)
    {
        try
        {
            foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()).Where(x => x.AddressFamily == AddressFamily.InterNetwork))
                Console.WriteLine($"Адрес в сети — {ip}");
        }
        catch (SocketException) { Console.WriteLine("Адрес локальной сети можно посмотреть через ipconfig."); }
    }
    Console.WriteLine($"История — {path}\nДля остановки нажмите Ctrl+C.\n");
    await new ChatServer(history).RunAsync(listener, stop.Token);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("Не удалось запустить сервер — " + ex.Message);
    if (!Console.IsInputRedirected)
    {
        Console.WriteLine("Нажмите Enter для выхода.");
        Console.ReadLine();
    }
    return 1;
}
