using Chat.Shared;

namespace Chat.Server;

public interface IHistory
{
    List<Packet> Read();
    long Add(Person author, string text, byte[]? image, DateTimeOffset time);
    bool Edit(Guid session, long id, string text);
    bool Delete(Guid session, long id);
    byte[]? Photo(long id);
    void SetAvatar(Person person);
}

public sealed class SqliteHistory : IHistory, IDisposable
{
    private readonly Sqlite _db;

    public SqliteHistory(string path)
    {
        _db = new Sqlite(path);
        _db.Run("PRAGMA journal_mode=WAL");
        _db.Run("PRAGMA foreign_keys=ON");
        _db.Run("CREATE TABLE IF NOT EXISTS authors(session TEXT PRIMARY KEY, name TEXT, avatar BLOB)");
        _db.Run("""
            CREATE TABLE IF NOT EXISTS messages(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                session TEXT NOT NULL REFERENCES authors(session),
                body TEXT NOT NULL, created INTEGER NOT NULL,
                edited INTEGER DEFAULT 0, photo BLOB)
            """);
        _db.Run("DELETE FROM authors WHERE session NOT IN (SELECT session FROM messages)");
    }

    // Сначала берём текст и ссылки. Оригиналы загружаются по одному при отправке истории.
    public List<Packet> Read()
    {
        var authors = new Dictionary<Guid, Person>();
        _db.Query("SELECT session,name,avatar FROM authors", row =>
        {
            var key = Guid.Parse(row.Text(0));
            authors[key] = new Person(key, row.Text(1), row.Blob(2));
        });
        var result = new List<Packet>();
        _db.Query("SELECT id,session,body,created,edited,photo IS NOT NULL FROM messages ORDER BY id", row =>
            result.Add(new Packet(Kind.Post)
            {
                Id = row.Number(0), Author = authors[Guid.Parse(row.Text(1))], Text = row.Text(2),
                Time = DateTimeOffset.FromUnixTimeMilliseconds(row.Number(3)),
                Edited = row.Number(4) == 1, HasPhoto = row.Number(5) == 1
            }));
        return result;
    }

    public long Add(Person author, string text, byte[]? image, DateTimeOffset time)
    {
        _db.Run("INSERT OR IGNORE INTO authors VALUES(?,?,?)", author.Session, author.Name, author.Avatar);
        _db.Run("INSERT INTO messages(session,body,created,photo) VALUES(?,?,?,?)",
            author.Session, text, time.ToUnixTimeMilliseconds(), image);
        return _db.LastId;
    }

    // Проверка владельца выполняется прямо в запросе. У картинки может быть пустая подпись.
    public bool Edit(Guid session, long id, string text)
    {
        _db.Run("UPDATE messages SET body=?,edited=1 WHERE id=? AND session=? AND (?<>'' OR photo IS NOT NULL)",
            text, id, session, text);
        return _db.Changed == 1;
    }

    public bool Delete(Guid session, long id)
    {
        _db.Run("DELETE FROM messages WHERE id=? AND session=?", id, session);
        return _db.Changed == 1;
    }

    public byte[]? Photo(long id)
    {
        byte[]? data = null;
        _db.Query("SELECT photo FROM messages WHERE id=?", row => data = row.Blob(0), id);
        return data;
    }

    public void SetAvatar(Person person) =>
        _db.Run("UPDATE authors SET avatar=? WHERE session=?", person.Avatar, person.Session);

    public void Dispose() => _db.Dispose();
}
