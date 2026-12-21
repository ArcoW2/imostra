// From Foldex src/Shell/SevenZip.cs at 03600ea (plan 45, archives as folders, carried over by Imostra plan 27 3.2); plan numbers in it are Foldex's plans.
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Imostra.Frame.Shell;

/// <summary>The second reader (docs/plans/executed/45-PLAN-archives-as-folders.md 3.9): 7-Zip's 7z.dll, when 7-Zip is installed,
/// for the archive types Windows' shell does not open (lzh, arj, iso, ...). Read-only. 7z.dll has no registration: its
/// classes are made through its CreateObject export, one class per format; the interfaces are COM-style (IUnknown, the
/// vtable order of 7-Zip's IArchive.h and IStream.h). An archive is opened per call and closed again: nothing kept open,
/// so the file is never locked.</summary>
static class SevenZip
{
    /// <summary>An item in an archive: its path inside (with backslashes), folder or not, unpacked size, modified (UTC).</summary>
    public sealed record Item(string Path, bool Folder, ulong Size, DateTime? Modified);

    // ---------- Loading 7z.dll ----------

    static readonly Lazy<IntPtr> module = new(Load);
    static readonly ConcurrentDictionary<string, Guid?> classes = new(StringComparer.OrdinalIgnoreCase);
    static List<(Guid Id, string[] Extensions)>? formats;

    /// <summary>The 7z.dll of the installed 7-Zip (HKLM\SOFTWARE\7-Zip, Path), or 0: none, or not loadable here (another
    /// bitness).</summary>
    static IntPtr Load()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\7-Zip");
            if (key?.GetValue("Path") is not string dir) return IntPtr.Zero;
            var dll = System.IO.Path.Combine(dir, "7z.dll");
            return File.Exists(dll) && NativeLibrary.TryLoad(dll, out var handle) ? handle : IntPtr.Zero;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return IntPtr.Zero; }
    }

    /// <summary>Whether 7z.dll is there.</summary>
    public static bool Available => module.Value != IntPtr.Zero;

    /// <summary>Whether 7z.dll reads files of this extension: one of its formats names it.</summary>
    public static bool Opens(string extension) => ClassFor(extension) is not null;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateObjectFn(in Guid clsid, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object obj);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetNumberOfFormatsFn(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetHandlerProperty2Fn(uint index, uint propId, out PropVariant value);

    static T Export<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module.Value, name));

    // The format whose extensions name this one (its class id), or null.
    static Guid? ClassFor(string extension) => !Available ? null : classes.GetOrAdd(extension.TrimStart('.'), ext =>
    {
        lock (classes)
        {
            formats ??= ReadFormats();
            foreach (var (id, exts) in formats)
                if (exts.Contains(ext, StringComparer.OrdinalIgnoreCase)) return id;
            return null;
        }
    });

    // Every format of 7z.dll with its extensions (NArchive::NHandlerPropID: 1 the class id, 2 the extensions).
    static List<(Guid, string[])> ReadFormats()
    {
        var list = new List<(Guid, string[])>();
        try
        {
            var count = Export<GetNumberOfFormatsFn>("GetNumberOfFormats");
            var prop = Export<GetHandlerProperty2Fn>("GetHandlerProperty2");
            if (count(out var n) != 0) return list;
            for (uint i = 0; i < n; i++)
            {
                if (prop(i, 1, out var idVar) != 0) continue;
                var id = idVar.Guid();
                idVar.Clear();
                if (prop(i, 2, out var extVar) != 0) continue;
                var exts = (extVar.String() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                extVar.Clear();
                if (id is Guid g) list.Add((g, exts));
            }
        }
        catch (EntryPointNotFoundException) { }
        return list;
    }

    // ---------- Reading ----------

    /// <summary>Every item of an archive, or null when 7z.dll cannot open it. `password`: for an encrypted list of
    /// names (asked through IArchiveOpenCallback's ICryptoGetTextPassword); `needsPassword` says it wanted one.</summary>
    public static List<Item>? Items(string archive, string? password, out bool needsPassword)
    {
        needsPassword = false;
        using var opened = Open(archive, password);
        if (opened is null) return null;
        needsPassword = opened.Callback.Asked && !opened.Ok;
        if (!opened.Ok) return null;
        var a = opened.Archive!;
        if (a.GetNumberOfItems(out var count) != 0) return null;
        var items = new List<Item>((int)count);
        for (uint i = 0; i < count; i++)
        {
            var path = StringProp(a, i, KpidPath) ?? "";
            if (path.Length == 0) path = System.IO.Path.GetFileNameWithoutExtension(archive);   // a single packed file (.gz)
            items.Add(new Item(path.Replace('/', '\\').Trim('\\'), BoolProp(a, i, KpidIsDir), ULongProp(a, i, KpidSize), DateProp(a, i, KpidMTime)));
        }
        return items;
    }

    /// <summary>One item (by its path inside) written to `target`; false when it is not there, could not be read, or
    /// wants a password not given or wrong (`needsPassword`).</summary>
    public static bool Extract(string archive, string inside, string target, string? password, out bool needsPassword)
    {
        needsPassword = false;
        using var opened = Open(archive, password);
        if (opened?.Ok != true) { needsPassword = opened?.Callback.Asked == true; return false; }
        var a = opened.Archive!;
        if (a.GetNumberOfItems(out var count) != 0) return false;
        var want = inside.Trim('\\');
        for (uint i = 0; i < count; i++)
        {
            var path = (StringProp(a, i, KpidPath) ?? System.IO.Path.GetFileNameWithoutExtension(archive)).Replace('/', '\\').Trim('\\');
            if (!path.Equals(want, StringComparison.OrdinalIgnoreCase) || BoolProp(a, i, KpidIsDir)) continue;
            var sink = new ExtractSink(i, target, password);
            var hr = a.Extract([i], 1, 0, sink);
            sink.Close();
            needsPassword = sink.Result == OpWrongPassword || sink.Result == OpDataError && sink.Asked && password is null;
            if (hr != 0 || sink.Result != OpOk)
            {
                try { File.Delete(target); } catch (IOException) { }
                return false;
            }
            return true;
        }
        return false;
    }

    sealed class Opened : IDisposable
    {
        public IInArchive? Archive;
        public required OpenCallback Callback;
        public InStream? Stream;
        public bool Ok;
        public void Dispose()
        {
            try { Archive?.Close(); } catch (COMException) { }
            Stream?.Dispose();
            if (Archive is not null) Marshal.ReleaseComObject(Archive);
        }
    }

    // The archive opened with the format of its extension; null: no such format, or 7z.dll not there.
    static Opened? Open(string archive, string? password)
    {
        if (ClassFor(System.IO.Path.GetExtension(archive)) is not Guid clsid) return null;
        var create = Export<CreateObjectFn>("CreateObject");
        if (create(clsid, typeof(IInArchive).GUID, out var obj) != 0) return null;
        var opened = new Opened { Archive = (IInArchive)obj, Callback = new OpenCallback(password) };
        try
        {
            opened.Stream = new InStream(File.Open(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            ulong scan = 1 << 20;
            opened.Ok = opened.Archive.Open(opened.Stream, ref scan, opened.Callback) == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { opened.Ok = false; }
        return opened;
    }

    // ---------- Properties (PropID.h) ----------

    const uint KpidPath = 3, KpidIsDir = 6, KpidSize = 7, KpidMTime = 12;
    const int OpOk = 0, OpDataError = 2, OpWrongPassword = 9;   // NExtract::NOperationResult

    static string? StringProp(IInArchive a, uint i, uint id)
    {
        if (a.GetProperty(i, id, out var v) != 0) return null;
        try { return v.String(); } finally { v.Clear(); }
    }

    static bool BoolProp(IInArchive a, uint i, uint id)
    {
        if (a.GetProperty(i, id, out var v) != 0) return false;
        try { return v.Bool(); } finally { v.Clear(); }
    }

    static ulong ULongProp(IInArchive a, uint i, uint id)
    {
        if (a.GetProperty(i, id, out var v) != 0) return 0;
        try { return v.ULong(); } finally { v.Clear(); }
    }

    static DateTime? DateProp(IInArchive a, uint i, uint id)
    {
        if (a.GetProperty(i, id, out var v) != 0) return null;
        try { return v.FileTime(); } finally { v.Clear(); }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Vt;
        [FieldOffset(8)] public IntPtr Pointer;
        [FieldOffset(8)] public long Long;
        [FieldOffset(8)] public short Short;

        public readonly string? String() => Vt == 8 ? Marshal.PtrToStringBSTR(Pointer) : null;   // VT_BSTR
        public readonly bool Bool() => Vt == 11 && Short != 0;   // VT_BOOL
        public readonly ulong ULong() => Vt switch
        {
            21 or 20 => (ulong)Long,          // VT_UI8, VT_I8
            19 => (uint)(Long & 0xFFFFFFFF),  // VT_UI4: only its own 4 bytes
            18 => (ushort)Short,              // VT_UI2
            _ => 0,
        };
        public readonly DateTime? FileTime() => Vt == 64 && Long > 0 ? DateTime.FromFileTimeUtc(Long) : null;   // VT_FILETIME
        public readonly Guid? Guid()
        {
            if (Vt != 8 || Pointer == IntPtr.Zero) return null;   // a BSTR holding the 16 bytes
            var bytes = new byte[16];
            Marshal.Copy(Pointer, bytes, 0, 16);
            return new Guid(bytes);
        }
        public void Clear() { PropVariantClear(ref this); }
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant pvar);

    // ---------- Interfaces (IArchive.h, IStream.h, IProgress.h, IPassword.h) ----------

    [ComImport, Guid("23170F69-40C1-278A-0000-000600600000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInArchive
    {
        [PreserveSig] int Open(IInStream stream, ref ulong maxCheckStartPosition, [MarshalAs(UnmanagedType.Interface)] IArchiveOpenCallback callback);
        [PreserveSig] int Close();
        [PreserveSig] int GetNumberOfItems(out uint count);
        [PreserveSig] int GetProperty(uint index, uint propId, out PropVariant value);
        [PreserveSig] int Extract([MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] uint[] indices, uint count, int testMode,
            [MarshalAs(UnmanagedType.Interface)] IArchiveExtractCallback callback);
        // The rest of the vtable (GetArchiveProperty, ...) is not called.
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000300010000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISequentialInStream
    {
        [PreserveSig] int Read(IntPtr data, uint size, IntPtr processed);
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000300030000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInStream
    {
        [PreserveSig] int Read(IntPtr data, uint size, IntPtr processed);
        [PreserveSig] int Seek(long offset, uint origin, IntPtr newPosition);
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000300020000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISequentialOutStream
    {
        [PreserveSig] int Write(IntPtr data, uint size, IntPtr processed);
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000600100000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IArchiveOpenCallback
    {
        [PreserveSig] int SetTotal(IntPtr files, IntPtr bytes);
        [PreserveSig] int SetCompleted(IntPtr files, IntPtr bytes);
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000600200000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IArchiveExtractCallback
    {
        [PreserveSig] int SetTotal(ulong total);
        [PreserveSig] int SetCompleted(IntPtr completeValue);
        [PreserveSig] int GetStream(uint index, [MarshalAs(UnmanagedType.Interface)] out ISequentialOutStream? stream, int askExtractMode);
        [PreserveSig] int PrepareOperation(int askExtractMode);
        [PreserveSig] int SetOperationResult(int result);
    }

    [ComImport, Guid("23170F69-40C1-278A-0000-000500100000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICryptoGetTextPassword
    {
        [PreserveSig] int CryptoGetTextPassword([MarshalAs(UnmanagedType.BStr)] out string? password);
    }

    // ---------- The callbacks and streams given to 7z.dll ----------

    const int SOk = 0, SFalse = 1, EAbort = unchecked((int)0x80004004);

    [ComVisible(true)]
    sealed class OpenCallback(string? password) : IArchiveOpenCallback, ICryptoGetTextPassword
    {
        public bool Asked;
        public int SetTotal(IntPtr files, IntPtr bytes) => SOk;
        public int SetCompleted(IntPtr files, IntPtr bytes) => SOk;
        public int CryptoGetTextPassword(out string? text)
        {
            Asked = true;
            text = password;
            return password is null ? EAbort : SOk;
        }
    }

    [ComVisible(true)]
    sealed class ExtractSink(uint index, string target, string? password) : IArchiveExtractCallback, ICryptoGetTextPassword
    {
        OutStream? output;
        public int Result = -1;
        public bool Asked;
        public int SetTotal(ulong total) => SOk;
        public int SetCompleted(IntPtr completeValue) => SOk;
        public int GetStream(uint i, out ISequentialOutStream? stream, int askExtractMode)
        {
            stream = null;
            if (i != index || askExtractMode != 0) return SOk;
            output = new OutStream(File.Create(target));
            stream = output;
            return SOk;
        }
        public int PrepareOperation(int askExtractMode) => SOk;
        public int SetOperationResult(int result) { Result = result; return SOk; }
        public int CryptoGetTextPassword(out string? text)
        {
            Asked = true;
            text = password;
            return password is null ? EAbort : SOk;
        }
        public void Close() => output?.Dispose();
    }

    [ComVisible(true)]
    sealed class InStream(FileStream file) : IInStream, ISequentialInStream, IDisposable
    {
        public int Read(IntPtr data, uint size, IntPtr processed)
        {
            var buffer = new byte[size];
            var read = file.Read(buffer, 0, (int)size);
            Marshal.Copy(buffer, 0, data, read);
            if (processed != IntPtr.Zero) Marshal.WriteInt32(processed, read);
            return SOk;
        }
        public int Seek(long offset, uint origin, IntPtr newPosition)
        {
            var at = file.Seek(offset, (SeekOrigin)origin);
            if (newPosition != IntPtr.Zero) Marshal.WriteInt64(newPosition, at);
            return SOk;
        }
        public void Dispose() => file.Dispose();
    }

    [ComVisible(true)]
    sealed class OutStream(FileStream file) : ISequentialOutStream, IDisposable
    {
        public int Write(IntPtr data, uint size, IntPtr processed)
        {
            var buffer = new byte[size];
            Marshal.Copy(data, buffer, 0, (int)size);
            file.Write(buffer, 0, (int)size);
            if (processed != IntPtr.Zero) Marshal.WriteInt32(processed, (int)size);
            return SOk;
        }
        public void Dispose() => file.Dispose();
    }
}
