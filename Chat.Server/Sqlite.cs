using System.Runtime.InteropServices;

namespace Chat.Server;

// Небольшая обёртка над SQLite из Windows 10/11. Все значения передаются параметрами.
internal sealed class Sqlite : IDisposable
{
    private const string Dll = "winsqlite3.dll";
    private readonly IntPtr _db;
    private static readonly IntPtr Copy = new(-1); // SQLITE_TRANSIENT

    public Sqlite(string path)
    {
        int code = sqlite3_open16(path, out _db);
        if (code != 0)
        {
            var error = Failure();
            Dispose();
            throw error;
        }
        sqlite3_busy_timeout(_db, 3000);
    }

    private IOException Failure() => new("SQLite — " + Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)));
    public void Dispose() => sqlite3_close(_db);
    public long LastId => sqlite3_last_insert_rowid(_db);
    public int Changed => sqlite3_changes(_db);

    public void Run(string sql, params object?[] args) => Query(sql, _ => { }, args);

    public void Query(string sql, Action<Row> read, params object?[] args)
    {
        if (sqlite3_prepare_v2(_db, sql, -1, out var statement, IntPtr.Zero) != 0) throw Failure();
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                var index = i + 1;
                int code = args[i] switch
                {
                    null => sqlite3_bind_null(statement, index),
                    byte[] b => sqlite3_bind_blob(statement, index, b, b.Length, Copy),
                    long n => sqlite3_bind_int64(statement, index, n),
                    var v => sqlite3_bind_text(statement, index, v!.ToString()!, -1, Copy)
                };
                if (code != 0) throw Failure();
            }
            int result;
            while ((result = sqlite3_step(statement)) == 100) read(new Row(statement));
            if (result != 101) throw Failure();
        }
        finally { sqlite3_finalize(statement); }
    }

    internal readonly struct Row(IntPtr statement)
    {
        public string Text(int col) => Marshal.PtrToStringUTF8(sqlite3_column_text(statement, col)) ?? "";
        public long Number(int col) => sqlite3_column_int64(statement, col);
        public byte[]? Blob(int col)
        {
            IntPtr pointer = sqlite3_column_blob(statement, col);
            if (pointer == IntPtr.Zero) return null;
            byte[] bytes = new byte[sqlite3_column_bytes(statement, col)];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return bytes;
        }
    }

    [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int sqlite3_open16(string file, out IntPtr db);
    [DllImport(Dll)] private static extern int sqlite3_close(IntPtr db);
    [DllImport(Dll)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(Dll)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Dll)] private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int len, out IntPtr statement, IntPtr tail);
    [DllImport(Dll)] private static extern int sqlite3_bind_null(IntPtr p, int i);
    [DllImport(Dll)] private static extern int sqlite3_bind_int64(IntPtr p, int i, long value);
    [DllImport(Dll)] private static extern int sqlite3_bind_text(IntPtr p, int i, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int size, IntPtr lifetime);
    [DllImport(Dll)] private static extern int sqlite3_bind_blob(IntPtr p, int i, byte[] data, int size, IntPtr lifetime);
    [DllImport(Dll)] private static extern int sqlite3_step(IntPtr p);
    [DllImport(Dll)] private static extern int sqlite3_finalize(IntPtr p);
    [DllImport(Dll)] private static extern long sqlite3_last_insert_rowid(IntPtr db);
    [DllImport(Dll)] private static extern int sqlite3_changes(IntPtr db);
    [DllImport(Dll)] private static extern IntPtr sqlite3_column_text(IntPtr p, int col);
    [DllImport(Dll)] private static extern IntPtr sqlite3_column_blob(IntPtr p, int col);
    [DllImport(Dll)] private static extern int sqlite3_column_bytes(IntPtr p, int col);
    [DllImport(Dll)] private static extern long sqlite3_column_int64(IntPtr p, int col);
}
