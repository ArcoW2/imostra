using System.Numerics;

namespace Imostra.Media;

/// <summary>
/// A group the engine made (docs/plans/20-PLAN-duplicate-engine.md 3.5): its level (its loosest pair), its files (the
/// centre's first), the picture it was built around, its shots (a RAW with its pictures, each a list), the pictures
/// close to it that went to a closer group, and each member's pair with the centre.
/// </summary>
sealed record DupeGroup(DupeLevel Level, IReadOnlyList<string> Files, string Centre, IReadOnlyList<IReadOnlyList<string>> Shots,
    IReadOnlyList<string> Possible, IReadOnlyDictionary<string, DupePair> Pairs)
{
    public bool Duplicates => Level.IsDuplicate();
}

static class DupeGroups
{
    /// <summary>
    /// The groups of the files a caller gives (3.5), at a similarity level (0 to 100) and with the narrowing checks: the
    /// engine never chooses the scope. A shot's files are one unit, compared by its picture (3.2), and grouped at every
    /// level. Duplicates first: units around their best (3.7), each other unit close to it, a unit close to two going to
    /// the closer, so nothing chains. Then relatives, among the groups' best pictures and the units left, the same way.
    /// Pairs in `ignored` are never in one group. Candidates come from the byte hashes and an index of the DCT hash
    /// searched in all eight turns, not from every pair. `layoutOf` gives a folder's shots (3.10).
    /// </summary>
    public static List<DupeGroup> Group(IReadOnlyList<DupeFile> files, double level, DupeChecks? checks = null,
        Func<string, DupeShots.Choice?>? layoutOf = null, ISet<(string, string)>? ignored = null, DupeNames? names = null,
        Func<DupeFile, Lie, UInt128?>? pixels = null, CancellationToken cancel = default)
    {
        checks ??= DupeChecks.None;
        names ??= new DupeNames(files.Select(f => f.Path));
        var byPath = files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        bool Ignored(string a, string b) => ignored is not null && (ignored.Contains((a, b)) || ignored.Contains((b, a))
            || ignored.Contains((a.ToLowerInvariant(), b.ToLowerInvariant())) || ignored.Contains((b.ToLowerInvariant(), a.ToLowerInvariant())));
        var pairs = new Dictionary<(DupeFile, DupeFile), DupePair>();
        DupePair Pair(DupeFile a, DupeFile b)
        {
            if (pairs.TryGetValue((a, b), out var p)) return p;
            var layout = layoutOf?.Invoke(a.IsRaw ? b.Folder : a.Folder);
            return pairs[(a, b)] = pairs[(b, a)] = DupeCompare.Compare(a, b, layout, pixels);
        }

        // 1. The shots: a RAW and a picture of one stem (in its folder or where the layout puts it), or with the same
        // date taken and camera (developed later), made one unit.
        var unitOf = files.ToDictionary(f => f, f => new List<DupeFile> { f });
        void Join(DupeFile a, DupeFile b)
        {
            var (ua, ub) = (unitOf[a], unitOf[b]);
            if (ua == ub) return;
            ua.AddRange(ub);
            foreach (var f in ub) unitOf[f] = ua;
        }
        var raws = files.Where(f => f.IsRaw).ToList();
        if (raws.Count > 0)
        {
            var pictures = files.Where(f => !f.IsRaw && MediaTypes.Of(f.Path) == MediaTypes.Kind.Image).ToList();
            var byStem = pictures.ToLookup(f => f.Stem, StringComparer.OrdinalIgnoreCase);
            var byTaken = pictures.Where(f => f.Info.TakenAt is not null).ToLookup(f => (f.Info.TakenAt, f.Info.Camera?.ToLowerInvariant()));
            foreach (var raw in raws)
                foreach (var pic in byStem[raw.Stem].Concat(byTaken[(raw.Info.TakenAt, raw.Info.Camera?.ToLowerInvariant())]).Distinct())
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!Ignored(raw.Path, pic.Path) && Pair(raw, pic).Level == DupeLevel.SameShot) Join(raw, pic);
                }
        }
        var units = unitOf.Values.Distinct().ToList();
        // A unit is compared by its best picture that is not a RAW (its pixels are the ones shown).
        var rep = units.ToDictionary(u => u, u => DupeBest.Ranked(u.Where(f => !f.IsRaw).DefaultIfEmpty(u[0]).ToList(), names, (_, _) => false)[0]);
        var unitByRep = rep.ToDictionary(p => p.Value, p => p.Key);

        // 2. Candidate pairs of units: the same bytes anywhere in them; the DCT hash within the level's range.
        var candidates = new HashSet<(List<DupeFile>, List<DupeFile>)>();
        void Candidate(List<DupeFile> a, List<DupeFile> b)
        {
            if (a == b) return;
            candidates.Add(units.IndexOf(a) < units.IndexOf(b) ? (a, b) : (b, a));
        }
        foreach (var same in files.GroupBy(f => (f.Size, f.Print.Bytes)).Where(g => g.Count() > 1))
            foreach (var a in same) foreach (var b in same) Candidate(unitOf[a], unitOf[b]);
        var radius = Math.Max(DupeScale.Range(Math.Min(level, DupeScale.Top)).P, 0);
        if (level <= DupeScale.Pixels)
        {
            var tree = new BkTree();
            foreach (var u in units) if (rep[u].Print.Decoded) tree.Add(rep[u].Print.PHash[0], u);
            foreach (var u in units)
            {
                cancel.ThrowIfCancellationRequested();
                if (!rep[u].Print.Decoded) continue;
                foreach (var lie in Lie.All)
                    foreach (var v in tree.Find(rep[u].Print.PHash[lie.Index], radius)) Candidate(u, (List<DupeFile>)v);
            }
        }

        // 3. Each candidate measured: the pair of the units' pictures, Same bytes when any of their files are.
        var close = new Dictionary<(List<DupeFile>, List<DupeFile>), DupePair>();
        foreach (var (a, b) in candidates)
        {
            cancel.ThrowIfCancellationRequested();
            if (a.Any(x => b.Any(y => Ignored(x.Path, y.Path)))) continue;
            var pair = a.SelectMany(x => b.Where(y => x.Size == y.Size && x.Print.Bytes == y.Print.Bytes).Select(y => Pair(x, y))).FirstOrDefault()
                ?? Pair(rep[a], rep[b]);
            if (pair.Level == DupeLevel.None || pair.Percent < level || !checks.Pass(rep[a], rep[b])) continue;
            close[(a, b)] = close[(b, a)] = pair;
        }

        // 4. Duplicates around their best, then relatives around theirs. A duplicate group takes part in the relatives
        // by its best picture only (a picture Similar to a group of duplicates is not in that group, 3.1).
        // (Ranked without the upscale check: that is for the files of one group, DupeBest.Of.)
        var ranked = DupeBest.Ranked(units.Select(u => rep[u]).ToList(), names, (_, _) => false).Select(f => unitByRep[f]).ToList();
        var result = new List<DupeGroup>();
        var grouped = new HashSet<List<DupeFile>>();
        var heads = new Dictionary<List<DupeFile>, List<DupeFile>>();
        foreach (var (centre, members, possible) in Around(ranked, (a, b) => close.TryGetValue((a, b), out var p) && p.Level.IsDuplicate() ? p : null))
        {
            if (members.Count == 0 && centre.Count == 1) continue;
            result.Add(Make(DupeLevel.SameBytes, centre, members, possible));
            grouped.UnionWith(members);
            heads[centre] = [rep[centre]];
        }
        var nodes = ranked.Where(u => !grouped.Contains(u)).ToList();
        foreach (var (centre, members, possible) in Around(nodes, (a, b) => close.TryGetValue((a, b), out var p) && !p.Level.IsDuplicate() ? p : null))
            if (members.Count > 0) result.Add(Make(DupeLevel.Similar, centre, members, possible));
        return result;

        // The group of a centre unit and its member units, each unit's files or (a duplicate group's centre among
        // relatives) its best picture only; each file's pair with the centre's picture.
        DupeGroup Make(DupeLevel kind, List<DupeFile> centre, List<List<DupeFile>> members, List<(List<DupeFile> Unit, List<DupeFile> Went)> possible)
        {
            List<DupeFile> Files(List<DupeFile> u) => kind == DupeLevel.Similar && heads.TryGetValue(u, out var h) ? h : u;
            var all = new[] { centre }.Concat(members).ToList();
            var pairs = new Dictionary<string, DupePair>(StringComparer.OrdinalIgnoreCase);
            var levels = new List<DupeLevel>();
            foreach (var u in all)
            {
                var unitPair = u == centre ? null : close[(centre, u)];
                if (unitPair is not null) levels.Add(unitPair.Level);
                foreach (var f in Files(u).Where(f => f != rep[centre]))
                {
                    var p = f == rep[u] && unitPair is not null ? unitPair : Pair(rep[centre], f);
                    pairs[f.Path] = p;
                    if (p.Level == DupeLevel.SameShot) levels.Add(DupeLevel.SameShot);
                }
            }
            var shots = all.Select(Files).Where(u => u.Count > 1 && u.Any(f => f.IsRaw)).Select(u => (IReadOnlyList<string>)u.Select(f => f.Path).ToList()).ToList();
            return new DupeGroup(DupeLevels.Loosest(levels), all.SelectMany(Files).Select(f => f.Path).ToList(), rep[centre].Path, shots,
                possible.SelectMany(p => Files(p.Unit)).Select(f => f.Path).ToList(), pairs);
        }
    }

    // Groups without chaining: in order (best first), a unit not close to a centre before it becomes a centre; every
    // other goes to the closest centre (the first of equals), and is a possible one of the others it is close to.
    static List<(List<DupeFile> Centre, List<List<DupeFile>> Members, List<(List<DupeFile>, List<DupeFile>)> Possible)> Around(
        List<List<DupeFile>> order, Func<List<DupeFile>, List<DupeFile>, DupePair?> close)
    {
        var centres = new List<List<DupeFile>>();
        foreach (var u in order)
            if (!centres.Any(c => close(c, u) is not null)) centres.Add(u);
        var groups = centres.ToDictionary(c => c, c => (Members: new List<List<DupeFile>>(), Possible: new List<(List<DupeFile>, List<DupeFile>)>()));
        foreach (var u in order.Except(centres))
        {
            var near = centres.Select(c => (Centre: c, Pair: close(c, u))).Where(x => x.Pair is not null).ToList();
            var closest = near.OrderByDescending(x => x.Pair!.Percent).First().Centre;   // OrderBy is stable: the first of equals
            groups[closest].Members.Add(u);
            foreach (var (c, _) in near) if (c != closest) groups[c].Possible.Add((u, closest));
        }
        return centres.Select(c => (c, groups[c].Members, groups[c].Possible)).ToList();
    }

    /// <summary>A BK-tree over 64-bit hashes by their Hamming distance: finds every item within a distance of a hash
    /// without measuring against all of them.</summary>
    sealed class BkTree
    {
        sealed class Node(ulong hash, object item)
        {
            public readonly ulong Hash = hash;
            public readonly List<object> Items = [item];
            public readonly Dictionary<int, Node> Children = [];
        }

        Node? root;

        public void Add(ulong hash, object item)
        {
            if (root is null) { root = new Node(hash, item); return; }
            var n = root;
            while (true)
            {
                var d = BitOperations.PopCount(n.Hash ^ hash);
                if (d == 0) { n.Items.Add(item); return; }
                if (!n.Children.TryGetValue(d, out var next)) { n.Children[d] = new Node(hash, item); return; }
                n = next;
            }
        }

        public List<object> Find(ulong hash, int radius)
        {
            var found = new List<object>();
            var stack = new Stack<Node>();
            if (root is not null) stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                var d = BitOperations.PopCount(n.Hash ^ hash);
                if (d <= radius) found.AddRange(n.Items);
                foreach (var (k, child) in n.Children)
                    if (k >= d - radius && k <= d + radius) stack.Push(child);
            }
            return found;
        }
    }
}
