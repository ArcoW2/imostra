using Microsoft.Data.Sqlite;

namespace Imostra.Media;

/// <summary>
/// One media store (docs/plans/01-PLAN-foundation.md 3.7): a SQLite file keeping per file its identity (path, size,
/// date changed), a fingerprint of its content, its thumbnails and its property values, read once. The central store
/// (in the data folder, full paths, WAL mode) or a folder's store (.imostra.db next to the images, names only,
/// rollback journal mode so it can be opened read-only anywhere and is safe when the folder is reached from another
/// PC). A store opened read-only is never written. Thread-safe: one connection, behind a lock; used off the window's
/// thread only (3.13).
/// </summary>
sealed class MediaStore : IDisposable
{
    /// <summary>The version of what reads files (thumbnails, properties): an entry made by an older one is read anew.</summary>
    public const int ReaderVersion = 1;

    public const string FolderFile = ".imostra.db";

    readonly SqliteConnection db;
    readonly object gate = new();

    /// <summary>The file it is, and whether it holds names only (a folder's store) or full paths (the central one).</summary>
    public string File { get; }
    public bool InFolder { get; }
    public bool ReadOnly { get; }

    MediaStore(string file, bool inFolder, bool readOnly, SqliteConnection connection)
    {
        File = file;
        InFolder = inFolder;
        ReadOnly = readOnly;
        db = connection;
    }

    /// <summary>The central store, made when it is not there.</summary>
    public static MediaStore OpenCentral(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var c = Connect(file, SqliteOpenMode.ReadWriteCreate);
        Exec(c, "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;");
        var store = new MediaStore(file, false, false, c);
        store.Create();
        return store;
    }

    /// <summary>A folder's store: opened to write (made when `create` and it is not there), else read-only; null when
    /// it cannot be opened at all (not there and not to be made, locked, damaged, a folder that cannot be written).</summary>
    public static MediaStore? OpenFolder(string folder, bool write, bool create)
    {
        var file = Path.Combine(folder, FolderFile);
        var exists = System.IO.File.Exists(file);
        if (!exists && !(write && create)) return null;
        try
        {
            if (write)
            {
                var c = Connect(file, exists ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadWriteCreate);
                // SQLite opens a file it may not write read-only without a word: then it is one to read only.
                if (SQLitePCL.raw.sqlite3_db_readonly(c.Handle, "main") == 1) { c.Dispose(); return null; }
                // Never WAL in a folder: plan 01 3.7 (read-only opening, and a folder reached from another PC).
                Exec(c, "PRAGMA journal_mode=DELETE; PRAGMA synchronous=NORMAL;");
                var store = new MediaStore(file, true, false, c);
                store.Create();
                if (!exists) try { System.IO.File.SetAttributes(file, System.IO.File.GetAttributes(file) | FileAttributes.Hidden); } catch (IOException) { }
                return store;
            }
            var r = Connect(file, SqliteOpenMode.ReadOnly);
            var ro = new MediaStore(file, true, true, r);
            ro.Scalar("SELECT count(*) FROM files");   // a store that is not one (or not readable) fails here
            return ro;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static SqliteConnection Connect(string file, SqliteOpenMode mode)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file, Mode = mode, Pooling = false, DefaultTimeout = 2,
        }.ToString());
        c.Open();
        Exec(c, "PRAGMA busy_timeout=2000;");
        return c;
    }

    static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    void Create()
    {
        // auto_vacuum before the first table, so space freed can be given back a part at a time (3.9).
        Exec(db, """
            PRAGMA auto_vacuum=INCREMENTAL;
            CREATE TABLE IF NOT EXISTS files (
              id INTEGER PRIMARY KEY, path TEXT NOT NULL UNIQUE COLLATE NOCASE, size INTEGER NOT NULL,
              changed INTEGER NOT NULL, print TEXT, reader INTEGER NOT NULL, used INTEGER NOT NULL, gone INTEGER);
            CREATE INDEX IF NOT EXISTS files_print ON files (size, print);
            CREATE INDEX IF NOT EXISTS files_used ON files (used);
            CREATE TABLE IF NOT EXISTS thumbs (
              file INTEGER NOT NULL REFERENCES files(id) ON DELETE CASCADE, size INTEGER NOT NULL,
              type TEXT NOT NULL, width INTEGER NOT NULL, height INTEGER NOT NULL, data BLOB,
              PRIMARY KEY (file, size));
            CREATE TABLE IF NOT EXISTS props (
              file INTEGER NOT NULL REFERENCES files(id) ON DELETE CASCADE, name TEXT NOT NULL,
              shown TEXT, raw REAL, date INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (file, name));
            CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT);
            CREATE TABLE IF NOT EXISTS places (key TEXT PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS prints (
              file INTEGER PRIMARY KEY REFERENCES files(id) ON DELETE CASCADE, data BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS folders (path TEXT PRIMARY KEY COLLATE NOCASE, level TEXT, shots TEXT);
            INSERT OR IGNORE INTO meta VALUES ('schema', '1');
            PRAGMA foreign_keys=ON;
            """);
    }

    /// <summary>The key a file has in this store: its name in a folder's store, its full path in the central one.</summary>
    /// A media server's item (MediaServers.KeyOf, docs/plans/executed/22-PLAN-media-server.md 3.3) is no path: kept as it is.
    public string KeyOf(string path) => MediaServers.IsKey(path) ? path : InFolder ? Path.GetFileName(path) : Path.GetFullPath(path);

    public sealed record Entry(long Id, string Path, long Size, long Changed, string? Print, int Reader, long Used, long? Gone)
    {
        /// <summary>Whether it is the file as it is now (same size and date changed) and read by the current reader.</summary>
        public bool Fits(long size, long changed) => Size == size && Changed == changed && Reader >= ReaderVersion;
    }

    public sealed record Thumb(string Type, int Width, int Height, byte[]? Data);

    public Entry? Find(string path)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT id, path, size, changed, print, reader, used, gone FROM files WHERE path = $p", ("$p", KeyOf(path)));
            using var r = cmd.ExecuteReader();
            return r.Read() ? Read(r) : null;
        }
    }

    /// <summary>The entries with this size and fingerprint (a file moved outside Imostra's sight, 3.7.1).</summary>
    public List<Entry> FindByPrint(long size, string print)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT id, path, size, changed, print, reader, used, gone FROM files WHERE size = $s AND print = $f",
                ("$s", size), ("$f", print));
            using var r = cmd.ExecuteReader();
            var list = new List<Entry>();
            while (r.Read()) list.Add(Read(r));
            return list;
        }
    }

    static Entry Read(SqliteDataReader r) => new(r.GetInt64(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3),
        r.IsDBNull(4) ? null : r.GetString(4), r.GetInt32(5), r.GetInt64(6), r.IsDBNull(7) ? null : r.GetInt64(7));

    public Thumb? GetThumb(long file, int size)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT type, width, height, data FROM thumbs WHERE file = $f AND size = $s", ("$f", file), ("$s", size));
            using var r = cmd.ExecuteReader();
            return r.Read() ? new Thumb(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.IsDBNull(3) ? null : (byte[])r[3]) : null;
        }
    }

    /// <summary>The property values kept for a file: name -> (shown, raw, date).</summary>
    public Dictionary<string, (string? Shown, double? Raw, bool Date)> GetProps(long file)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT name, shown, raw, date FROM props WHERE file = $f", ("$f", file));
            using var r = cmd.ExecuteReader();
            var map = new Dictionary<string, (string?, double?, bool)>(StringComparer.Ordinal);
            while (r.Read()) map[r.GetString(0)] = (r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetDouble(2), r.GetInt64(3) != 0);
            return map;
        }
    }

    /// <summary>A file's fingerprint for the duplicate engine (DupePrints, docs/plans/20-PLAN-duplicate-engine.md 3.3),
    /// with the engine's version in it; null when none is kept.</summary>
    public byte[]? GetPrint(long file)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT data FROM prints WHERE file = $f", ("$f", file));
            return cmd.ExecuteScalar() as byte[];
        }
    }

    public void PutPrint(long file, byte[] data) =>
        Run("INSERT OR REPLACE INTO prints (file, data) VALUES ($f, $d)", ("$f", file), ("$d", data));

    /// <summary>A folder's own setting for the duplicate engine (DupeFolders, docs/plans/20-PLAN-duplicate-engine.md
    /// 3.10, 3.15): `what` "level" or "shots", as JSON; null when it has none.</summary>
    public string? GetFolder(string folder, string what)
    {
        lock (gate)
        {
            using var cmd = Command($"SELECT {Column(what)} FROM folders WHERE path = $p", ("$p", folder));
            return cmd.ExecuteScalar() as string;
        }
    }

    /// <summary>A folder's own setting kept, or dropped (null).</summary>
    public void PutFolder(string folder, string what, string? json)
    {
        if (ReadOnly) return;
        var column = Column(what);
        Run($"INSERT INTO folders (path, {column}) VALUES ($p, $v) ON CONFLICT(path) DO UPDATE SET {column} = $v",
            ("$p", folder), ("$v", (object?)json ?? DBNull.Value));
        Run("DELETE FROM folders WHERE path = $p AND level IS NULL AND shots IS NULL", ("$p", folder));
    }

    static string Column(string what) => what switch { "level" => "level", "shots" => "shots", _ => throw new ArgumentException(what) };

    /// <summary>A place name kept for rounded coordinates (plan 08 3.6, the central store); null when none.</summary>
    public string? GetPlace(string key)
    {
        lock (gate)
        {
            using var cmd = Command("SELECT name FROM places WHERE key = $k", ("$k", key));
            return cmd.ExecuteScalar() as string;
        }
    }

    public void PutPlace(string key, string name) =>
        Run("INSERT OR REPLACE INTO places (key, name) VALUES ($k, $n)", ("$k", key), ("$n", name));

    // ---------- Writing (by the writer thread, in batches: Media.Writer) ----------

    /// <summary>Runs `work` in one transaction. Nothing on a read-only store.</summary>
    public void Batch(Action<MediaStore> work)
    {
        if (ReadOnly) return;
        lock (gate)
        {
            using var t = db.BeginTransaction();
            current = t;
            try
            {
                work(this);
                t.Commit();
            }
            finally { current = null; }
        }
    }

    SqliteTransaction? current;

    /// <summary>The entry for the file as it is now: made, or brought up to date (its thumbnails and properties
    /// dropped when the file changed). Its id. Inside <see cref="Batch"/>.</summary>
    public long Upsert(string path, long size, long changed, string? print)
    {
        var key = KeyOf(path);
        var now = Now();
        using (var find = Command("SELECT id, size, changed, reader FROM files WHERE path = $p", ("$p", key)))
        using (var r = find.ExecuteReader())
            if (r.Read())
            {
                var id = r.GetInt64(0);
                var same = r.GetInt64(1) == size && r.GetInt64(2) == changed && r.GetInt32(3) >= ReaderVersion;
                r.Close();
                if (!same)
                {
                    Run("DELETE FROM thumbs WHERE file = $f", ("$f", id));
                    Run("DELETE FROM props WHERE file = $f", ("$f", id));
                    Run("DELETE FROM prints WHERE file = $f", ("$f", id));
                }
                Run("UPDATE files SET size = $s, changed = $c, print = coalesce($pr, print), reader = $v, used = $u, gone = NULL WHERE id = $f",
                    ("$s", size), ("$c", changed), ("$pr", (object?)print ?? DBNull.Value), ("$v", ReaderVersion), ("$u", now), ("$f", id));
                return id;
            }
        Run("INSERT INTO files (path, size, changed, print, reader, used) VALUES ($p, $s, $c, $pr, $v, $u)",
            ("$p", key), ("$s", size), ("$c", changed), ("$pr", (object?)print ?? DBNull.Value), ("$v", ReaderVersion), ("$u", now));
        return Convert.ToInt64(Scalar("SELECT last_insert_rowid()"));
    }

    public void PutThumb(long file, int size, Thumb t) =>
        Run("INSERT OR REPLACE INTO thumbs (file, size, type, width, height, data) VALUES ($f, $s, $t, $w, $h, $d)",
            ("$f", file), ("$s", size), ("$t", t.Type), ("$w", t.Width), ("$h", t.Height), ("$d", (object?)t.Data ?? DBNull.Value));

    public void PutProp(long file, string name, string? shown, double? raw, bool date) =>
        Run("INSERT OR REPLACE INTO props (file, name, shown, raw, date) VALUES ($f, $n, $s, $r, $d)",
            ("$f", file), ("$n", name), ("$s", (object?)shown ?? DBNull.Value), ("$r", (object?)raw ?? DBNull.Value), ("$d", date ? 1 : 0));

    /// <summary>Used now: the last to go when the store is trimmed (3.9).</summary>
    public void Touch(long file) => Run("UPDATE files SET used = $u WHERE id = $f", ("$u", Now()), ("$f", file));

    /// <summary>A file renamed or moved (the watcher, 3.7.1): its entry takes the new path; false when it had none.
    /// A file already at the new path loses its entry.</summary>
    public bool Move(string from, string to)
    {
        var a = KeyOf(from);
        var b = KeyOf(to);
        if (string.Equals(a, b, StringComparison.Ordinal)) return true;
        if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) Run("DELETE FROM files WHERE path = $p", ("$p", b));
        return Run("UPDATE files SET path = $b, gone = NULL WHERE path = $a", ("$a", a), ("$b", b)) > 0;
    }

    /// <summary>An entry found by its fingerprint takes the path the file has now.</summary>
    public void Repath(long file, string path) => Run("UPDATE files SET path = $p, gone = NULL WHERE id = $f", ("$p", KeyOf(path)), ("$f", file));

    /// <summary>A file deleted (the watcher) or not there when its folder was read: marked gone, dropped after the
    /// grace time (<see cref="DropGone"/>).</summary>
    public void MarkGone(string path) => Run("UPDATE files SET gone = $g WHERE path = $p AND gone IS NULL", ("$g", Now()), ("$p", KeyOf(path)));

    /// <summary>The entries of a folder (the central store: those under it, not deeper; a folder's store: all) whose
    /// names are not in `present`, marked gone. The number marked.</summary>
    public int MarkGoneExcept(string folder, IReadOnlySet<string> present)
    {
        var gone = 0;
        foreach (var (id, path) in Entries(folder))
            if (!present.Contains(Path.GetFileName(path)))
                gone += Run("UPDATE files SET gone = $g WHERE id = $f AND gone IS NULL", ("$g", Now()), ("$f", id));
        return gone;
    }

    List<(long Id, string Path)> Entries(string folder)
    {
        var list = new List<(long, string)>();
        if (InFolder)
        {
            using var all = Command("SELECT id, path FROM files");
            using var r = all.ExecuteReader();
            while (r.Read()) list.Add((r.GetInt64(0), r.GetString(1)));
            return list;
        }
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        using var cmd = Command("SELECT id, path FROM files WHERE path >= $a AND path < $b", ("$a", prefix), ("$b", prefix + char.MaxValue));
        using var rd = cmd.ExecuteReader();
        while (rd.Read())
        {
            var p = rd.GetString(1);
            if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && p.IndexOf(Path.DirectorySeparatorChar, prefix.Length) < 0)
                list.Add((rd.GetInt64(0), p));
        }
        return list;
    }

    /// <summary>Entries gone longer than `grace` dropped. The number dropped.</summary>
    public int DropGone(TimeSpan grace) => Run("DELETE FROM files WHERE gone IS NOT NULL AND gone < $t", ("$t", Now() - (long)grace.TotalMilliseconds));

    /// <summary>The entries used longest ago dropped until the store's data is under `limit` bytes (down to nine
    /// tenths of it), then the space given back. The bytes before.</summary>
    public long Trim(long limit)
    {
        if (ReadOnly) return Size();
        var before = Size();
        if (before <= limit) return before;
        lock (gate)
        {
            // A part at a time (a tenth of the entries, at most 200), the size measured again after each.
            var chunk = Math.Clamp(Convert.ToInt64(Scalar("SELECT count(*) FROM files")) / 10, 1, 200);
            while (Size() > limit * 9 / 10)
            {
                var n = Run("DELETE FROM files WHERE id IN (SELECT id FROM files ORDER BY used LIMIT $n)", ("$n", chunk));
                if (n == 0) break;
                Exec(db, "PRAGMA incremental_vacuum;");
            }
        }
        return before;
    }

    /// <summary>The bytes the store's data takes (its pages in use).</summary>
    public long Size()
    {
        lock (gate)
        {
            var pages = Convert.ToInt64(Scalar("PRAGMA page_count"));
            var free = Convert.ToInt64(Scalar("PRAGMA freelist_count"));
            var size = Convert.ToInt64(Scalar("PRAGMA page_size"));
            return (pages - free) * size;
        }
    }

    /// <summary>The space of dropped entries given back to the disk (while idle, 3.9).</summary>
    public void Compact()
    {
        if (ReadOnly) return;
        lock (gate) Exec(db, "PRAGMA incremental_vacuum;");
    }

    public sealed record Counts(long Files, long Thumbs, long Gone, long Bytes);

    public Counts Count()
    {
        lock (gate)
            return new Counts(Convert.ToInt64(Scalar("SELECT count(*) FROM files")), Convert.ToInt64(Scalar("SELECT count(*) FROM thumbs")),
                Convert.ToInt64(Scalar("SELECT count(*) FROM files WHERE gone IS NOT NULL")), Size());
    }

    /// <summary>Everything dropped (Settings > Media > Media store > Empty).</summary>
    public void Empty()
    {
        if (ReadOnly) return;
        lock (gate)
        {
            Exec(db, "DELETE FROM files;");
            Exec(db, "VACUUM;");
        }
    }

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    SqliteCommand Command(string sql, params (string Name, object Value)[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = current;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }

    int Run(string sql, params (string Name, object Value)[] args)
    {
        lock (gate)
        {
            using var cmd = Command(sql, args);
            return cmd.ExecuteNonQuery();
        }
    }

    object? Scalar(string sql)
    {
        using var cmd = Command(sql);
        return cmd.ExecuteScalar();
    }

    public void Dispose()
    {
        lock (gate) db.Dispose();
    }
}
