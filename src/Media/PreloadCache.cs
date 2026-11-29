namespace Imostra.Media;

/// <summary>
/// The pictures read ahead into memory (docs/plans/executed/07-PLAN-preload.md 3.1, 3.2): only the bookkeeping, nothing read
/// here. Per folder its pictures and when it was last used; per picture what is kept, the file's size and date when it
/// was read, and when it was seen (shown full screen or in the preview; 0: not yet).
/// Making room goes by the folders' ranks, which the caller gives: 0 the active pane's folder, 1, 2, ... the other
/// panes' folders (the pane active most recently first), and <see cref="NotShown"/> for a folder no pane shows.
/// Thread-safe: one lock around everything.
/// </summary>
sealed class PreloadCache
{
    public const int NotShown = int.MaxValue;

    public sealed class Pic
    {
        public required string Path { get; init; }
        public required byte[] Data { get; init; }
        public required string Type { get; init; }   // its content type
        public int Side { get; init; }                // 0: the file as it is; else a JPEG made at this side (HEIC, RAW)
        public long Length { get; init; }             // the file's size and date when it was read
        public long Changed { get; init; }
        internal long Read { get; set; }
        internal long Seen { get; set; }
    }

    sealed class Folder(string key)
    {
        public string Key { get; } = key;
        public long Used { get; set; }
        public Dictionary<string, Pic> Pics { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    readonly object gate = new();
    readonly Dictionary<string, Folder> folders = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Folder> folderOf = new(StringComparer.OrdinalIgnoreCase);   // a picture's path -> its folder
    long clock;
    long used;

    /// <summary>The memory it may take, in bytes; 0: nothing is kept.</summary>
    public long Budget { get; set; }

    public long Used { get { lock (gate) return used; } }
    public int Count { get { lock (gate) return folderOf.Count; } }
    public int Folders { get { lock (gate) return folders.Count; } }

    public static string FolderOf(string path) => System.IO.Path.GetDirectoryName(path) ?? path;

    public Pic? Get(string path) { lock (gate) return folderOf.TryGetValue(path, out var f) ? f.Pics[path] : null; }

    public bool Has(string path) { lock (gate) return folderOf.ContainsKey(path); }

    /// <summary>A folder shown in a pane, or a picture of it shown: used now.</summary>
    public void Use(string folder)
    {
        lock (gate) if (folders.TryGetValue(folder, out var f)) f.Used = ++clock;
    }

    /// <summary>A picture shown full screen or in the preview.</summary>
    public void Seen(string path)
    {
        lock (gate)
        {
            if (!folderOf.TryGetValue(path, out var f)) return;
            f.Pics[path].Seen = ++clock;
            f.Used = clock;
        }
    }

    public void Remove(string path) { lock (gate) Drop(path); }

    /// <summary>Whether a picture of `size` bytes for `folder` would fit, room made as <see cref="Put"/> makes it;
    /// nothing is changed. Asked before a file is read, so a full cache reads nothing.</summary>
    public bool CanFit(long size, string folder, IReadOnlyDictionary<string, int> ranks)
    {
        lock (gate) return Fits(size, folder, ranks);
    }

    /// <summary>Keeps a picture read, making room as plan 07 3.2 says; false (nothing kept, nothing pushed out) when
    /// there is no room for it.</summary>
    public bool Put(Pic pic, IReadOnlyDictionary<string, int> ranks)
    {
        var key = FolderOf(pic.Path);
        lock (gate)
        {
            Drop(pic.Path);
            if (pic.Data.Length > Budget) return false;
            var rank = RankOf(key, ranks);
            if (!Fits(pic.Data.Length, key, ranks)) return false;
            while (used + pic.Data.Length > Budget)
            {
                var victim = Victim(rank, ranks);
                if (victim is null) return false;   // CanFit said yes: does not happen
                Drop(victim.Path);
            }
            if (!folders.TryGetValue(key, out var f)) folders[key] = f = new Folder(key) { Used = ++clock };
            pic.Read = ++clock;
            f.Pics[pic.Path] = pic;
            folderOf[pic.Path] = f;
            used += pic.Data.Length;
            return true;
        }
    }

    // CanFit's answer, the lock held.
    bool Fits(long size, string folder, IReadOnlyDictionary<string, int> ranks)
    {
        if (size > Budget) return false;
        var free = Budget - used;
        if (free >= size) return true;
        var rank = RankOf(folder, ranks);
        foreach (var f in folders.Values)
        {
            var r = RankOf(f.Key, ranks);
            if (r > rank) free += f.Pics.Values.Sum(p => (long)p.Data.Length);
            else if (r == rank) free += f.Pics.Values.Where(p => p.Seen > 0).Sum(p => (long)p.Data.Length);
            if (free >= size) return true;
        }
        return false;
    }

    // What goes next to make room for a picture of a folder of `rank`: folders lower in the order first (not shown:
    // used longest ago first; other panes': the pane active longest ago first), their seen pictures (seen longest ago
    // first) before their unseen ones (read last first: the farthest from the focus); then the seen pictures of the
    // folder's own rank. Never an unseen picture of its own rank or a picture of a higher one.
    Pic? Victim(int rank, IReadOnlyDictionary<string, int> ranks)
    {
        foreach (var f in folders.Values.OrderByDescending(f => RankOf(f.Key, ranks)).ThenBy(f => f.Used))
        {
            var r = RankOf(f.Key, ranks);
            if (r < rank) break;
            var seen = f.Pics.Values.Where(p => p.Seen > 0).MinBy(p => p.Seen);
            if (seen is not null) return seen;
            if (r > rank && f.Pics.Values.MaxBy(p => p.Read) is { } unseen) return unseen;
        }
        return null;
    }

    static int RankOf(string folder, IReadOnlyDictionary<string, int> ranks) => ranks.TryGetValue(folder, out var r) ? r : NotShown;

    void Drop(string path)
    {
        if (!folderOf.Remove(path, out var f)) return;
        used -= f.Pics[path].Data.Length;
        f.Pics.Remove(path);
        if (f.Pics.Count == 0) folders.Remove(f.Key);
    }

    /// <summary>Windows short of memory: everything goes but the unseen pictures of `keep` (the active pane's folder).</summary>
    public void LetGo(string? keep)
    {
        lock (gate)
            foreach (var path in folderOf.Keys.ToList())
            {
                var f = folderOf[path];
                if (keep is not null && f.Key.Equals(keep, StringComparison.OrdinalIgnoreCase) && f.Pics[path].Seen == 0) continue;
                Drop(path);
            }
    }

    public void Clear() => LetGo(null);
}
