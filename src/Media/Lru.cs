namespace Imostra.Media;

/// <summary>
/// A memory cache under a budget in bytes (docs/plans/01-PLAN-foundation.md 3.8): the entry used longest ago goes
/// first. Thread-safe.
/// </summary>
sealed class Lru<TKey, TValue>(Func<TValue, long> sizeOf) where TKey : notnull
{
    readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value, long Size)>> map = [];
    readonly LinkedList<(TKey Key, TValue Value, long Size)> order = new();
    readonly object gate = new();
    long budget = 64L * 1024 * 1024;

    public long Bytes { get; private set; }

    public long Budget
    {
        get => budget;
        set { lock (gate) { budget = value; TrimLocked(); } }
    }

    public int Count { get { lock (gate) return map.Count; } }

    public TValue? Get(TKey key)
    {
        lock (gate)
        {
            if (!map.TryGetValue(key, out var node)) return default;
            order.Remove(node);
            order.AddFirst(node);
            return node.Value.Value;
        }
    }

    public void Put(TKey key, TValue value)
    {
        var size = sizeOf(value);
        lock (gate)
        {
            if (map.Remove(key, out var old))
            {
                order.Remove(old);
                Bytes -= old.Value.Size;
            }
            if (size > budget) return;   // larger than all of it: not kept
            map[key] = order.AddFirst((key, value, size));
            Bytes += size;
            TrimLocked();
        }
    }

    public void RemoveWhere(Func<TKey, bool> test)
    {
        lock (gate)
            foreach (var key in map.Keys.Where(test).ToList())
            {
                var node = map[key];
                order.Remove(node);
                map.Remove(key);
                Bytes -= node.Value.Size;
            }
    }

    public void Clear()
    {
        lock (gate)
        {
            map.Clear();
            order.Clear();
            Bytes = 0;
        }
    }

    void TrimLocked()
    {
        while (Bytes > budget && order.Last is { } last)
        {
            order.RemoveLast();
            map.Remove(last.Value.Key);
            Bytes -= last.Value.Size;
        }
    }
}
