using System.Threading.Channels;
using Chat.Shared;

namespace Chat.Server;

// Все изменения в комнате упорядочены. Сетевая запись всегда идёт за пределами lock.
internal sealed class Room(IHistory history)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Member> _members = new();

    public sealed class Member(Person person, CancellationTokenSource stop)
    {
        public Person Profile { get; set; } = person;
        private readonly Channel<Packet> _queue = Channel.CreateBounded<Packet>(256);
        public ChannelReader<Packet> Outgoing => _queue.Reader;

        public void Enqueue(Packet packet)
        {
            // Если клиент перестал читать, отключаем только его.
            if (!_queue.Writer.TryWrite(packet)) stop.Cancel();
        }
    }

    public (Member? User, List<Packet>? History, string? Error) Join(Packet hello, CancellationTokenSource stop)
    {
        string name = hello.Text?.Trim() ?? "";
        if (hello.Kind != Kind.Hello || name.Length is < 1 or > Limits.Name || name.Any(char.IsControl))
            return (null, null, "Введите имя от 1 до 24 символов.");
        if (hello.Data != null && !Limits.IsImage(hello.Data, Limits.Avatar))
            return (null, null, "Неверный формат аватара.");

        lock (_gate)
        {
            if (_members.Count >= Limits.Participants) return (null, null, "Сервер заполнен.");
            if (_members.Values.Any(x => string.Equals(x.Profile.Name, name, StringComparison.OrdinalIgnoreCase)))
                return (null, null, "Это имя уже занято. Введите другое.");

            // Между снимком истории и подпиской на новые сообщения нет пропуска.
            var snapshot = history.Read();
            var person = new Person(Guid.NewGuid(), name, hello.Data);
            var member = new Member(person, stop);
            _members.Add(person.Session, member);
            Roster(name + " теперь в чате");
            return (member, snapshot, null);
        }
    }

    public void Leave(Member member)
    {
        lock (_gate)
        {
            if (_members.Remove(member.Profile.Session))
                Roster(member.Profile.Name + " покидает чат");
        }
    }

    private void Broadcast(Packet packet)
    {
        foreach (var member in _members.Values) member.Enqueue(packet);
    }

    private void Roster(string? notice)
    {
        if (notice != null) Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {notice} ({_members.Count})");
        Broadcast(new Packet(Kind.Roster)
        {
            Text = notice, Time = DateTimeOffset.UtcNow, People = _members.Values.Select(m => m.Profile).ToArray()
        });
    }

    // Очереди содержат ссылки на фотографии. Читаем байты только перед отправкой.
    public Packet? WithImage(Packet packet)
    {
        if (!packet.HasPhoto) return packet;
        byte[]? bytes;
        lock (_gate) bytes = history.Photo(packet.Id);
        if (bytes != null) return packet with { Data = bytes };
        return packet.Kind == Kind.File ? Error("Изображение больше недоступно.") : null;
    }

    private static Packet Error(string text) => new(Kind.Error) { Text = text };

    public void Handle(Member sender, Packet request)
    {
        lock (_gate)
        {
            var author = sender.Profile;
            var text = request.Text?.Trim() ?? "";
            if (text.Length > Limits.Text || text.Contains('\0'))
            {
                sender.Enqueue(Error("Проверьте текст. Максимум 4000 символов."));
                return;
            }

            switch (request.Kind)
            {
                case Kind.Post:
                    if (text.Length == 0 && request.Data == null)
                    {
                        sender.Enqueue(Error("Пустое сообщение."));
                        return;
                    }
                    if (request.Data != null && !Limits.IsImage(request.Data, Limits.Photo))
                    {
                        sender.Enqueue(Error("Выберите PNG, JPG или JPEG до 5 МБ."));
                        return;
                    }
                    var now = DateTimeOffset.UtcNow;
                    long id = history.Add(author, text, request.Data, now);
                    Broadcast(new Packet(Kind.Post)
                    {
                        Id = id, Author = author, Time = now, Text = text, HasPhoto = request.Data != null
                    });
                    break;

                case Kind.Edit:
                    if (history.Edit(author.Session, request.Id, text))
                        Broadcast(new Packet(Kind.Edit) { Id = request.Id, Text = text, Edited = true });
                    else sender.Enqueue(Error("Нельзя изменить это сообщение."));
                    break;

                case Kind.Delete:
                    if (history.Delete(author.Session, request.Id))
                        Broadcast(new Packet(Kind.Delete) { Id = request.Id });
                    else sender.Enqueue(Error("Нельзя удалить это сообщение."));
                    break;

                case Kind.Download:
                    sender.Enqueue(new Packet(Kind.File) { Id = request.Id, HasPhoto = true });
                    break;

                case Kind.Avatar:
                    if (request.Data != null && !Limits.IsImage(request.Data, Limits.Avatar))
                    {
                        sender.Enqueue(Error("Неверная фотография профиля."));
                        return;
                    }
                    var updated = author with { Avatar = request.Data };
                    history.SetAvatar(updated);
                    sender.Profile = updated;
                    Roster(null);
                    break;

                default:
                    sender.Enqueue(Error("Неизвестная команда."));
                    break;
            }
        }
    }
}
