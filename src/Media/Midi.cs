using System.Buffers.Binary;
using MeltySynth;

namespace Imostra.Media;

/// <summary>MIDI files made sound (docs/plans/executed/29-PLAN-midi.md): rendered whole with MeltySynth and a SoundFont into a
/// WAV, which the stream server serves with ranges, so the page plays and winds it as any sound file.</summary>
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
    static (string Path, SoundFont Font)? font;
    static readonly LinkedList<(string Key, byte[] Wav)> rendered = [];

    /// <summary>The MIDI file as a WAV, rendered with `soundFont` (or found in what was rendered last).</summary>
    public static byte[] Wav(string path, string soundFont)
    {
        var info = new FileInfo(path);
        var key = $"{path}|{info.LastWriteTimeUtc.Ticks}|{info.Length}|{soundFont}";
        lock (gate)
            foreach (var r in rendered)
                if (r.Key == key) return r.Wav;
        var wav = Render(Read(path), Font(soundFont));
        lock (gate)
        {
            rendered.AddFirst((key, wav));
            while (rendered.Count > Kept) rendered.RemoveLast();
        }
        return wav;
    }

    // The SoundFont read once (it is large) and kept while it is the one used.
    static SoundFont Font(string path)
    {
        lock (gate)
        {
            if (font is { } f && f.Path == path) return f.Font;
            var loaded = new SoundFont(path);
            font = (path, loaded);
            return loaded;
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

    // The whole file rendered, from the start (a sequencer only plays forward), into 16-bit stereo PCM with a WAV header.
    internal static byte[] Render(MidiFile midi, SoundFont font)
    {
        var synth = new Synthesizer(font, Rate);
        var sequencer = new MidiFileSequencer(synth);
        sequencer.Play(midi, false);
        var frames = (int)Math.Ceiling((midi.Length + Tail).TotalSeconds * Rate);
        var wav = new byte[44 + frames * 4];
        Header(wav, frames);
        const int Block = 4096;
        var left = new float[Block];
        var right = new float[Block];
        for (var done = 0; done < frames; done += Block)
        {
            var n = Math.Min(Block, frames - done);
            sequencer.Render(left.AsSpan(0, n), right.AsSpan(0, n));
            var at = 44 + done * 4;
            for (var i = 0; i < n; i++, at += 4)
            {
                BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(at), Sample(left[i]));
                BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(at + 2), Sample(right[i]));
            }
        }
        return wav;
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
