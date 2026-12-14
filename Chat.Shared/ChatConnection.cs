using System.Net;
using System.Net.Sockets;

namespace Chat.Shared;

// Транспорт не зависит от интерфейса WPF.
public sealed class ChatConnection : IDisposable
{
    private readonly TcpClient _tcp = new();
    private readonly SemaphoreSlim _write = new(1);
    private NetworkStream Stream => _tcp.GetStream();
    public Person Me { get; private set; } = null!;

    public async Task ConnectAsync(IPAddress address, int port, string name, byte[]? avatar, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await _tcp.ConnectAsync(address, port, timeout.Token).ConfigureAwait(false);
        Wire.Configure(_tcp);
        await SendAsync(new Packet(Kind.Hello) { Text = name, Data = avatar }, timeout.Token).ConfigureAwait(false);
        var answer = await ReceiveAsync(timeout.Token).ConfigureAwait(false);
        if (answer.Kind != Kind.Welcome || answer.Author is null)
            throw new InvalidDataException(answer.Text ?? "Сервер не подтвердил вход.");
        Me = answer.Author;
    }

    public Task<Packet> ReceiveAsync(CancellationToken ct) => Wire.ReadAsync(Stream, ct);

    public async Task SendAsync(Packet packet, CancellationToken ct)
    {
        // Два параллельных отправителя не должны перемешать части соседних пакетов.
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Wire.WriteAsync(Stream, packet, ct).ConfigureAwait(false);
        }
        finally { _write.Release(); }
    }

    public void Dispose() => _tcp.Dispose();
}
