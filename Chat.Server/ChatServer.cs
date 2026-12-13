using System.Net;
using System.Net.Sockets;
using Chat.Shared;

namespace Chat.Server;

public sealed class ChatServer(IHistory history)
{
    private readonly Room _room = new(history);

    public async Task RunAsync(TcpListener listener, CancellationToken ct)
    {
        var tasks = new List<Task>();
        if (!listener.Server.IsBound) listener.Start();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                tasks.RemoveAll(t => t.IsCompleted);
                tasks.Add(ServeAsync(client, ct));
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
            await Task.WhenAll(tasks);
        }
    }

    private async Task ServeAsync(TcpClient tcp, CancellationToken shutdown)
    {
        using var connection = tcp;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        Room.Member? member = null;
        Task? writer = null;
        try
        {
            Wire.Configure(tcp);
            var stream = tcp.GetStream();
            stop.CancelAfter(TimeSpan.FromSeconds(12));
            var hello = await Wire.ReadAsync(stream, stop.Token);
            var result = _room.Join(hello, stop);
            member = result.User;
            if (member == null)
            {
                await Wire.WriteAsync(stream, new Packet(Kind.Error) { Text = result.Error }, stop.Token);
                return;
            }
            stop.CancelAfter(Timeout.Infinite);
            writer = SendLoopAsync(stream, member, result.History!, stop);
            while (!stop.IsCancellationRequested)
            {
                var packet = await Wire.ReadAsync(stream, stop.Token);
                try { _room.Handle(member, packet); }
                catch (IOException ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    member.Enqueue(new Packet(Kind.Error) { Text = "Ошибка записи истории на сервере." });
                }
            }
        }
        catch (Exception ex) when (ex is EndOfStreamException or OperationCanceledException) { }
        catch (IOException ex) when (ex.InnerException is SocketException) { }
        catch (Exception ex) { Console.Error.WriteLine("Подключение закрыто — " + ex.Message); }
        finally
        {
            if (member != null) _room.Leave(member);
            stop.Cancel();
            if (writer != null) await writer;
        }
    }

    private async Task SendLoopAsync(NetworkStream stream, Room.Member member, List<Packet> initial,
        CancellationTokenSource stop)
    {
        // На каждый сокет пишет ровно одна задача. История всегда идёт перед новыми событиями.
        async Task Send(Packet packet)
        {
            stop.Token.ThrowIfCancellationRequested();
            var complete = _room.WithImage(packet);
            if (complete != null) await Wire.WriteAsync(stream, complete, stop.Token);
        }

        try
        {
            await Send(new Packet(Kind.Welcome) { Author = member.Profile });
            foreach (var packet in initial) await Send(packet);
            initial.Clear();
            await Send(new Packet(Kind.Ready));
            await foreach (var packet in member.Outgoing.ReadAllAsync(stop.Token)) await Send(packet);
        }
        catch (Exception ex) when (!stop.IsCancellationRequested)
        {
            Console.Error.WriteLine("Не удалось отправить данные — " + ex.Message);
        }
        catch (Exception) when (stop.IsCancellationRequested) { }
        finally { stop.Cancel(); }
    }
}
