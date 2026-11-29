using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// A pane's thumbnails (the frame's `thumbs` request, MainForm.Thumbs) made by priority across all windows
/// (docs/plans/executed/06-PLAN-reading-priorities.md 3.1): the ones in view first, the rest after the other panes' in view; a
/// new request of the pane drops what is left of its old one before it starts. They go to the page in small batches,
/// as they come.
/// </summary>
static class ThumbWork
{
    /// <summary>`owner` the pane ("window:pane"); the first `inView` of `ids` are in view.</summary>
    public static void Ask(string owner, IReadOnlyList<string> ids, int inView, int size, Action<JsonArray> send)
    {
        Reading.Drop(owner);
        if (ids.Count == 0) return;
        var batch = new Batch(send);
        for (var k = 0; k < ids.Count; k++)
        {
            var id = ids[k];
            Reading.Run(id, owner, k < inView ? Reading.Kind.InView : Reading.Kind.OutOfView, () => MediaServer.Thumb(id, size))
                .ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully)
                        batch.Add(new JsonObject { ["id"] = id, ["url"] = t.Result.Url, ["width"] = t.Result.Width, ["height"] = t.Result.Height });
                }, TaskScheduler.Default);
        }
    }

    // Sent when eight are in, or 150 ms after the first of a batch came.
    sealed class Batch(Action<JsonArray> send)
    {
        JsonArray items = [];
        System.Threading.Timer? timer;

        public void Add(JsonObject item)
        {
            JsonArray? full = null;
            lock (this)
            {
                items.Add(item);
                if (items.Count >= 8) full = Take();
                else timer ??= new System.Threading.Timer(_ => { JsonArray? part; lock (this) part = Take(); if (part is not null) send(part); }, null, 150, Timeout.Infinite);
            }
            if (full is not null) send(full);
        }

        JsonArray? Take()
        {
            timer?.Dispose();
            timer = null;
            if (items.Count == 0) return null;
            var part = items;
            items = [];
            return part;
        }
    }
}
