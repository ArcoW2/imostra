using System.Buffers.Binary;
using MeltySynth;

namespace Imostra.Media;

/// <summary>MIDI files made sound (docs/plans/executed/29-PLAN-midi.md): rendered with MeltySynth and a SoundFont into a
/// WAV in the background, served by the stream server while it is made (the page plays from the first block on), with
/// ranges, so the page plays and winds it as any sound file.</summary>
static class Midi
{
    // The sound made: CD's rate, stereo, 16 bits [chosen, not measured]; and what is kept rendered: the last few files,
    // so going back and forth between them does not render again [chosen, not measured].
    const int Rate = 44100;
    const int Kept = 3;
    // After the last event: the notes' release rings out this long [chosen, not measured].
    static readonly TimeSpan Tail = TimeSpan.FromSeconds(2);

    public static bool Is(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".mid" or ".midi" or ".rmi" or ".kar";

    /// <summary>The SoundFont shipped with Imostra (tools/fetch-soundfont.ps1).</summary>
    public static string Shipped => Path.Combine(AppContext.BaseDirectory, "soundfonts", "GeneralUser-GS.sf2");

    /// <summary>The SoundFont to play with: the setting midiSoundFont when it names one, else the shipped one; null when the
    /// one meant is not there (then the page asks for one). Reads the settings file: never on the window's thread.</summary>
    public static string? SoundFont()
    {
        var set = Frame.SettingsFile.Load(Frame.AppHost.DataDir)["values"]?["midiSoundFont"]?.GetValue<string>()?.Trim();
        var path = string.IsNullOrEmpty(set) ? Shipped : Environment.ExpandEnvironmentVariables(set);
        return File.Exists(path) ? path : null;
    }

    /// <summary>A SoundFont file chosen in Windows' dialog, kept as the setting midiSoundFont; null when none was.</summary>
    public static string? Pick(Frame.AppHost app, IWin32Window owner)
    {
        using var d = new OpenFileDialog { Filter = "SoundFonts (*.sf2)|*.sf2", CheckFileExists = true, Title = "Choose a SoundFont for MIDI files" };
        if (d.ShowDialog(owner) != DialogResult.OK) return null;
        app.SetSetting("midiSoundFont", d.FileName);
        return d.FileName;
    }

    static readonly Lock gate = new();
    static (string Path, Task<SoundFont> Font)? font;
    static readonly LinkedList<(string Key, Rendering Sound)> rendered = [];

    /// <summary>Why `path` (a MIDI file) cannot be played with `soundFont`, or null when it can: the SoundFont or the
    /// MIDI file not readable. Waits for the SoundFont to load (once: it is kept).</summary>
    public static async Task<string?> Problem(string path, string soundFont)
    {
        try
        {
            await Font(soundFont);
        }
        catch (Exception ex) when (Unreadable(ex)) { return $"The SoundFont {Path.GetFileName(soundFont)} cannot be read: {ex.Message}"; }
        try
        {
            await Task.Run(() => Read(path));
            return null;
        }
        catch (Exception ex) when (Unreadable(ex)) { return $"This MIDI file cannot be read: {ex.Message}"; }
    }

    internal static bool Unreadable(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
        or InvalidOperationException or IndexOutOfRangeException or NotSupportedException or OverflowException or EndOfStreamException;

    /// <summary>The MIDI file being made sound with `soundFont`, started now or found among the last few.</summary>
    public static Rendering Start(string path, string soundFont)
    {
        var info = new FileInfo(path);
        var key = $"{path}|{info.LastWriteTimeUtc.Ticks}|{info.Length}|{soundFont}";
        lock (gate)
        {
            foreach (var r in rendered)
                if (r.Key == key && r.Sound.Failed is null) return r.Sound;
            var sound = new Rendering(path, soundFont);
            rendered.AddFirst((key, sound));
            while (rendered.Count > Kept) rendered.RemoveLast();
            return sound;
        }
    }

    /// <summary>The MIDI file as a whole WAV, rendered with `soundFont` (Convert, the tests).</summary>
    public static byte[] Wav(string path, string soundFont) => Start(path, soundFont).Whole();

    // The SoundFont read once (it is large) and kept while it is the one used; loading it runs in the background.
    static Task<SoundFont> Font(string path)
    {
        lock (gate)
        {
            if (font is { } f && f.Path == path && !f.Font.IsFaulted) return f.Font;
            var loading = Task.Run(() => LoadFont(path));
            font = (path, loading);
            return loading;
        }
    }

    // Read as it is; a SoundFont MeltySynth refuses for an instrument or preset without a zone (Timbres of Heaven 4.00's
    // 'Heart Beat') read again with that index repaired in memory: the file is not changed.
    static SoundFont LoadFont(string path)
    {
        try { return new SoundFont(path); }
        catch (InvalidDataException ex) when (ex.Message.Contains("has no zone", StringComparison.Ordinal))
        {
            using var repaired = SoundFontRepair.Open(path);
            return new SoundFont(repaired);
        }
    }

    // The MIDI data: an .rmi is a RIFF wrapper (RMID) whose "data" chunk is the MIDI file.
    static MidiFile Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return new MidiFile(new MemoryStream(Unwrapped(bytes)));
    }

    internal static byte[] Unwrapped(byte[] bytes)
    {
        if (bytes.Length < 12 || !Tag(bytes, 0, "RIFF") || !Tag(bytes, 8, "RMID")) return bytes;
        for (var at = 12; at + 8 <= bytes.Length;)
        {
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4)), (uint)(bytes.Length - at - 8));
            if (Tag(bytes, at, "data")) return bytes.AsSpan(at + 8, size).ToArray();
            at += 8 + size + (size & 1);
        }
        throw new InvalidDataException("an RMID without MIDI data");
    }

    static bool Tag(byte[] b, int at, string tag) =>
        b[at] == tag[0] && b[at + 1] == tag[1] && b[at + 2] == tag[2] && b[at + 3] == tag[3];

    /// <summary>A MIDI file being made sound: the whole WAV's bytes (its length known from the start), filled from the
    /// front by a background task; what is written so far can be read while the rest is made.</summary>
    public sealed class Rendering
    {
        byte[] data = [];
        long written;                                   // bytes of `data` filled so far
        readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Why it failed, or null.</summary>
        public Exception? Failed { get; private set; }

        /// <summary>Done when the WAV's length is known and its header written (the SoundFont and the MIDI file read);
        /// faulted when either cannot be read.</summary>
        public Task Ready => ready.Task;

        public long Length => data.Length;
        public long Written => Interlocked.Read(ref written);

        public Rendering(string path, string soundFont) => _ = Task.Run(() => Make(path, soundFont));

        async Task Make(string path, string soundFont)
        {
            try
            {
                var f = await Font(soundFont);
                var midi = Read(path);
                var synth = new Synthesizer(f, Rate);
                var sequencer = new MidiFileSequencer(synth);
                sequencer.Play(midi, false);
                var frames = (int)Math.Ceiling((midi.Length + Tail).TotalSeconds * Rate);
                data = new byte[44 + frames * 4L];
                Header(data, frames);
                Interlocked.Exchange(ref written, 44);
                ready.TrySetResult();
                const int Block = 4096;
                var left = new float[Block];
                var right = new float[Block];
                for (var made = 0; made < frames; made += Block)
                {
                    var n = Math.Min(Block, frames - made);
                    sequencer.Render(left.AsSpan(0, n), right.AsSpan(0, n));
                    var at = 44 + made * 4;
                    for (var i = 0; i < n; i++, at += 4)
                    {
                        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(at), Sample(left[i]));
                        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(at + 2), Sample(right[i]));
                    }
                    Interlocked.Exchange(ref written, at);
                }
                done.TrySetResult();
            }
            catch (Exception ex) when (Unreadable(ex))
            {
                Failed = ex;
                ready.TrySetException(ex);
                done.TrySetException(ex);
            }
        }

        /// <summary>The whole WAV, once made; throws what made it fail.</summary>
        public byte[] Whole()
        {
            done.Task.GetAwaiter().GetResult();
            return data;
        }

        /// <summary>The WAV as a seekable stream that waits, on a read, for the part being read to be made.</summary>
        public Stream Open() => new Reader(this);

        sealed class Reader(Rendering r) : Stream
        {
            long position;
            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => r.Length;
            public override long Position { get => position; set => position = Math.Clamp(value, 0, Length); }
            public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => position + offset,
                _ => Length + offset,
            };

            public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

            public override async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken token = default)
            {
                if (position >= Length || into.Length == 0) return 0;
                // Not made yet: wait for it (the render runs much faster than it plays) [the wait's step: chosen, not measured].
                while (r.Written <= position)
                {
                    if (r.Failed is { } failed) throw new IOException("the MIDI file's sound could not be made", failed);
                    await Task.Delay(20, token);
                }
                var n = (int)Math.Min(into.Length, r.Written - position);
                r.data.AsMemory((int)position, n).CopyTo(into);
                position += n;
                return n;
            }

            public override void Flush() { }
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }

    static short Sample(float v) => (short)Math.Clamp(MathF.Round(v * 32767f), short.MinValue, short.MaxValue);

    static void Header(byte[] wav, int frames)
    {
        var data = frames * 4;
        void Text(int at, string s) { for (var i = 0; i < 4; i++) wav[at + i] = (byte)s[i]; }
        Text(0, "RIFF");
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + data);
        Text(8, "WAVE");
        Text(12, "fmt ");
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);       // PCM
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 2);       // stereo
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), Rate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), Rate * 4);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 4);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 16);
        Text(36, "data");
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), data);
    }
}
