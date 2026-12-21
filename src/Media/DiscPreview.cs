using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// A DVD or Blu-ray in the preview pane (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.8): its main title played as a video,
/// without menu. A DVD's main title (Ifo.MainTitle), without IFOs its first title set's titles (Disc.Loose); a
/// Blu-ray's longest playlist's first clip. Off the window's thread: it reads the disc.
/// </summary>
static class DiscPreview
{
    /// <summary>The preview's own message (`own`) for a disc: a video at the stream server's link; null when the path
    /// is no disc or it has no title to play.</summary>
    public static JsonObject? Of(string path)
    {
        string? video = null;
        if (Bluray.Bd.Is(path))
        {
            var bd = Bluray.Bd.Root(path);
            if (Bluray.Bd.Read(bd)?.Playlists.Values.OrderByDescending(p => p.Seconds).FirstOrDefault()?.Items.FirstOrDefault() is { } item)
                video = Bluray.Bd.ClipPath(bd, item.Clip);
        }
        else if (Dvd.Disc.Is(path))
        {
            var dvd = Dvd.Disc.Root(path);
            video = Dvd.Disc.Read(dvd) is { } info
                ? Dvd.Ifo.MainTitle(info.Titles) is { } main ? Dvd.Disc.TitlePath(dvd, main.Number) : null
                : Dvd.Disc.Loose(dvd).FirstOrDefault();
        }
        if (video is null || StreamServer.Link(video, "video/mpeg") is not { } url) return null;
        return new JsonObject { ["kind"] = "video", ["url"] = url };
    }
}
