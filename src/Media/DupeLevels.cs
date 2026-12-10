namespace Imostra.Media;

/// <summary>
/// What counts as a duplicate (docs/plans/20-PLAN-duplicate-engine.md 3.1): every pair of pictures has one level, the
/// strictest that holds. Same bytes, Same pixels, Same picture and Same shot make a duplicate; Similar a relative only.
/// The order of the values is the order of 3.2 ("In order"): a level is also every level after it, Same shot apart.
/// </summary>
enum DupeLevel { SameBytes, SamePixels, SamePicture, SameShot, Similar, None }

static class DupeLevels
{
    /// <summary>A duplicate: one picture in several files. Similar is a relative only, None nothing.</summary>
    public static bool IsDuplicate(this DupeLevel level) => level <= DupeLevel.SameShot;

    /// <summary>The level as a window names it.</summary>
    public static string Title(this DupeLevel level) => level switch
    {
        DupeLevel.SameBytes => "Same bytes",
        DupeLevel.SamePixels => "Same pixels",
        DupeLevel.SamePicture => "Same picture",
        DupeLevel.SameShot => "Same shot",
        DupeLevel.Similar => "Similar",
        _ => "Not related",
    };

    /// <summary>A group's level: its loosest pair (3.1). Same shot counts as a duplicate beside Same picture.</summary>
    public static DupeLevel Loosest(IEnumerable<DupeLevel> levels) => levels.DefaultIfEmpty(DupeLevel.SameBytes).Max();
}

/// <summary>
/// One of the eight ways a picture can lie (3.2): mirrored (left and right swapped) or not, then turned clockwise by 0,
/// 90, 180 or 270 degrees, as Magick.NET's Flop then Rotate do it. <see cref="Index"/> 0 to 7 is the order the
/// fingerprints keep their hashes in.
/// </summary>
readonly record struct Lie(int Degrees, bool Mirrored)
{
    public static readonly Lie None = new(0, false);

    public int Index => Degrees / 90 + (Mirrored ? 4 : 0);

    public static Lie Of(int index) => new(index % 4 * 90, index >= 4);

    public static IEnumerable<Lie> All => Enumerable.Range(0, 8).Select(Of);

    /// <summary>Its sides swapped (a quarter turn).</summary>
    public bool Swaps => Degrees is 90 or 270;

    /// <summary>The turn that undoes it: a mirrored one undoes itself.</summary>
    public Lie Inverse => Mirrored ? this : new((360 - Degrees) % 360, false);

    /// <summary>A square grid of `n` x `n` cells (row by row, `stride` values per cell) turned so, as the picture would be.</summary>
    public T[] Apply<T>(T[] grid, int n, int stride = 1)
    {
        var d = new T[grid.Length];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                // The rotation's source cell in the mirrored grid, then the mirror's in the original.
                var (mx, my) = Degrees switch { 90 => (y, n - 1 - x), 180 => (n - 1 - x, n - 1 - y), 270 => (n - 1 - y, x), _ => (x, y) };
                var sx = Mirrored ? n - 1 - mx : mx;
                Array.Copy(grid, (my * n + sx) * stride, d, (y * n + x) * stride, stride);
            }
        return d;
    }

    public override string ToString() => Degrees == 0 && !Mirrored ? "upright" : $"{(Mirrored ? "mirrored, " : "")}turned {Degrees} degrees";
}
