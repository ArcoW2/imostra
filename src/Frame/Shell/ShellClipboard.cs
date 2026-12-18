// From Foldex src/Shell/ShellClipboard.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Collections.Specialized;
using System.Runtime.InteropServices;

namespace Imostra.Frame.Shell;

/// <summary>
/// Copy, cut and paste of files through the Windows clipboard, as Explorer does it (docs/plans/02-PLAN-ui-technology.md
/// 3.1): the file list, and "Preferred DropEffect" saying whether a paste copies (1) or moves (2), so Explorer pastes
/// what Imostra copied and the reverse. On the UI thread (the clipboard wants an STA thread).
/// </summary>
static class ShellClipboard
{
    const string DropEffect = "Preferred DropEffect";

    /// <summary>The items on the clipboard; null, or why not (an item without a path, such as one in the Recycle Bin).</summary>
    public static string? Put(IReadOnlyList<string> ids, bool cut)
    {
        if (ids.Count == 0) return "nothing selected";
        // Imostra: items without a path (a media server's, docs/plans/executed/22-PLAN-media-server.md 3.4) copied as the shell's
        // own items; never cut.
        if (ids.All(id => Native.IsToken(id))) return cut ? "a media server's items can be copied, not cut" : PutShellItems(ids);
        if (ids.Any(id => !Path.IsPathFullyQualified(id))) return "only files and folders on disk can go on the clipboard";
        var files = new StringCollection();
        files.AddRange([.. ids]);
        var data = new DataObject();
        data.SetFileDropList(files);
        data.SetData(DropEffect, new MemoryStream(BitConverter.GetBytes(cut ? 2 : 1)));
        Clipboard.SetDataObject(data, true);
        return null;
    }

    /// <summary>A link source (docs/plans/executed/31-PLAN-elevated-helper-tasks.md 3.2): the item as a copy is (so Paste pastes a
    /// copy, in Imostra and in Explorer) and Imostra's own format with the kind and the path. Null, or why not.</summary>
    public static string? PutLinkSource(string path, string kind)
    {
        if (!Path.IsPathFullyQualified(path)) return "only a file or folder on disk can be linked to";
        var data = new DataObject();
        data.SetFileDropList(new StringCollection { path });
        data.SetData(DropEffect, new MemoryStream(BitConverter.GetBytes(1)));
        data.SetData(Links.ClipboardFormat, new MemoryStream(Links.SourceBytes(kind, path)));
        Clipboard.SetDataObject(data, true);
        return null;
    }

    /// <summary>The link source on the clipboard: its kind and path, when Imostra's format is there and its path is the
    /// file on the clipboard; else null.</summary>
    public static (string Kind, string Path)? LinkSource()
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } data || !data.GetDataPresent(Links.ClipboardFormat)) return null;
            var source = Links.SourceOf((data.GetData(Links.ClipboardFormat) as MemoryStream)?.ToArray());
            var files = Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList().Cast<string>().ToList() : [];
            return source is { } s && files.Count == 1 && string.Equals(files[0], s.Path, StringComparison.OrdinalIgnoreCase) ? s : null;
        }
        catch (ExternalException) { return null; }   // the clipboard held by another program a moment
    }

    // Imostra: the clipboard read off the window's thread (docs/plans/01-PLAN-foundation.md 3.13): Windows Forms tries
    // again for about a second while another program holds it open, and a program that does not answer holds it longer.
    /// <summary>The link source as read last (<see cref="ReadLinkSource"/>): for the menus and a page's hello.</summary>
    public static (string Kind, string Path)? Known { get; private set; }

    /// <summary>The link source on the clipboard (<see cref="LinkSource"/>), read on an STA thread of its own.</summary>
    public static async Task<(string Kind, string Path)?> ReadLinkSource()
    {
        var source = await StaWorker.Once("clipboard", LinkSource);
        Known = source;
        return source;
    }

    // Imostra: a media server's items on the clipboard (docs/plans/executed/22-PLAN-media-server.md 3.4). They have no path, so
    // the shell's own data object goes there, as a drag gives it, with "copy" as its drop effect: Explorer pastes them
    // as files (it fetches them from the server), and so does Imostra's Paste, which reads their ID lists (Take) and
    // copies them with Windows' copy (FileOps), its progress included.
    const string IdListFormat = "Shell IDList Array";

    static string? PutShellItems(IReadOnlyList<string> ids)
    {
        IntPtr[] pidls;
        try { pidls = Native.IdLists(ids); }
        catch (Exception ex) when (ex is COMException or ArgumentException) { return ex.Message; }
        try
        {
            var (data, _) = ShellDrag.DataObject(pidls);
            if (data == IntPtr.Zero) return "the shell made no data object for these items";
            try
            {
                try
                {
                    var com = (System.Runtime.InteropServices.ComTypes.IDataObject)Marshal.GetObjectForIUnknown(data);
                    var format = new System.Runtime.InteropServices.ComTypes.FORMATETC
                    {
                        cfFormat = unchecked((short)DataFormats.GetFormat(DropEffect).Id), dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,
                        lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL,
                    };
                    var global = Marshal.AllocHGlobal(4);
                    Marshal.WriteInt32(global, 1);
                    var medium = new System.Runtime.InteropServices.ComTypes.STGMEDIUM { tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL, unionmember = global };
                    com.SetData(ref format, ref medium, true);
                }
                catch (COMException) { }   // no drop effect: a paste copies anyway
                var hr = OleSetClipboard(data);
                return hr < 0 ? $"the clipboard refused the items (0x{hr:X8})" : null;
            }
            finally { Marshal.Release(data); }
        }
        finally { Native.FreeIdLists(pidls); }
    }

    [DllImport("ole32.dll")]
    static extern int OleSetClipboard(IntPtr pDataObj);

    // The ids of the shell items on the clipboard as ID lists (a CIDA: a count, the offsets of the parent folder's ID
    // list and of each item's, relative to it): a media server's items copied here or in Explorer.
    static List<string> ShellItems()
    {
        if (Clipboard.GetDataObject()?.GetData(IdListFormat) is not MemoryStream stream) return [];
        var bytes = stream.ToArray();
        var offsets = CidaOffsets(bytes);
        if (offsets.Count < 2) return [];
        var ids = new List<string>();
        var block = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, block, bytes.Length);
            foreach (var offset in offsets.Skip(1))
            {
                var pidl = Native.ILCombine(block + offsets[0], block + offset);
                if (pidl == IntPtr.Zero) continue;
                try { ids.Add(Native.IdOfIdList(pidl)); }
                catch (COMException) { }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
        }
        finally { Marshal.FreeHGlobal(block); }
        return ids;
    }

    /// <summary>The offsets in a CIDA (Shell IDList Array): the parent's first, then each item's; empty when it is not one.</summary>
    internal static List<int> CidaOffsets(byte[] cida)
    {
        if (cida.Length < 8) return [];
        var count = BitConverter.ToUInt32(cida, 0);
        if (count == 0 || count > (cida.Length - 4) / 4 - 1) return [];
        var offsets = Enumerable.Range(0, (int)count + 1).Select(i => BitConverter.ToInt32(cida, 4 + 4 * i)).ToList();
        return offsets.All(o => o >= 4 + 4 * (count + 1) && o + 2 <= cida.Length) ? offsets : [];
    }

    /// <summary>The files on the clipboard, and whether they were cut. Imostra: shell items without a path (a media
    /// server's) by their ids, always copied.</summary>
    public static (List<string> Files, bool Move) Take()
    {
        if (!Clipboard.ContainsFileDropList()) return (ShellItems(), false);
        var files = Clipboard.GetFileDropList().Cast<string>().ToList();
        var move = Clipboard.GetDataObject()?.GetData(DropEffect) is MemoryStream effect && effect.Length >= 4
            && (BitConverter.ToInt32(effect.ToArray(), 0) & 2) != 0;
        return (files, move);
    }
}
