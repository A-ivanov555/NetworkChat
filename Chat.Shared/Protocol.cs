using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chat.Shared;

public enum Kind
{
    Hello = 1, Welcome, Roster, Post, Edit, Delete, Avatar, Download, File, Error, Ready
}

// Session выдаёт сервер. Новое подключение получает новый идентификатор даже с тем же именем.
public sealed record Person(Guid Session, string Name, byte[]? Avatar = null);

public sealed record Packet(Kind Kind)
{
    public string? Text { get; init; }
    public long Id { get; init; }
    public Person? Author { get; init; }
    public Person[]? People { get; init; }
    public byte[]? Data { get; init; }
    public DateTimeOffset Time { get; init; }
    public bool Edited { get; init; }
    public bool HasPhoto { get; init; }
}

public static class Limits
{
    public const int Photo = 5 * 1024 * 1024;
    public const int Avatar = 64 * 1024;
    public const int Text = 4000;
    public const int Name = 24;
    public const int Participants = 64;

    public static bool IsPng(byte[] b) => b.AsSpan().StartsWith(new byte[] {137,80,78,71,13,10,26,10});
    public static bool IsImage(byte[] b, int max) =>
        b.Length is > 12 && b.Length <= max &&
        (IsPng(b) || b[0] == 0xff && b[1] == 0xd8 && b[2] == 0xff);
}

// TCP передаёт поток байтов. Первые 4 байта задают точный размер JSON в байтах.
public static class Wire
{
    private const int MaxFrame = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new JsonStringEnumConverter<Kind>() }
    };

    public static async Task WriteAsync(Stream stream, Packet packet, CancellationToken ct)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(packet, Options);
        if (bytes.Length > MaxFrame) throw new InvalidDataException("Слишком большой пакет.");
        byte[] size = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, bytes.Length);
        await stream.WriteAsync(size, ct);
        await stream.WriteAsync(bytes, ct);
    }

    public static async Task<Packet> ReadAsync(Stream stream, CancellationToken ct)
    {
        byte[] size = new byte[4];
        await stream.ReadExactlyAsync(size, ct);
        int length = BinaryPrimitives.ReadInt32BigEndian(size);
        if (length is < 1 or > MaxFrame) throw new InvalidDataException("Неверный размер пакета.");
        byte[] bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, ct);
        return JsonSerializer.Deserialize<Packet>(bytes, Options)
            ?? throw new InvalidDataException("Пустой пакет.");
    }

    public static void Configure(TcpClient tcp)
    {
        tcp.NoDelay = true;
        tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 30);
        tcp.Client.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
    }
}
