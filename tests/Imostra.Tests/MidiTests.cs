using System.Buffers.Binary;
using Imostra.Media;
using Xunit;

namespace Imostra.Tests;

/// <summary>MIDI files made sound (docs/plans/executed/29-PLAN-midi.md 3.6): a MIDI file made here, rendered with the SoundFont that
/// tools/fetch-soundfont.ps1 put in src\lib\soundfonts.</summary>
public sealed class MidiTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("imostra-midi-").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    // One track: 120 beats a minute, a piano, middle C for one beat (480 ticks): half a second.
    static readonly byte[] Song =
    [
        .. "MThd"u8, 0, 0, 0, 6, 0, 0, 0, 1, 0x01, 0xE0,
        .. "MTrk"u8, 0, 0, 0, 23,
        0x00, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20,
        0x00, 0xC0, 0x00,
        0x00, 0x90, 0x3C, 0x64,
        0x83, 0x60, 0x80, 0x3C, 0x40,
        0x00, 0xFF, 0x2F, 0x00,
    ];

    // The same song in a RIFF RMID wrapper, as an .rmi has it.
    static byte[] Wrapped()
    {
        var b = new byte[20 + Song.Length + (Song.Length & 1)];
        "RIFF"u8.CopyTo(b);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), b.Length - 8);
        "RMID"u8.CopyTo(b.AsSpan(8));
        "data"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), Song.Length);
        Song.CopyTo(b.AsSpan(20));
        return b;
    }

    static string SoundFont()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var sf = Path.Combine(dir.FullName, "src", "lib", "soundfonts", "GeneralUser-GS.sf2");
            if (File.Exists(sf)) return sf;
        }
        throw new FileNotFoundException("GeneralUser-GS.sf2: run tools\\fetch-soundfont.ps1 first");
    }

    string Make(string name, byte[] bytes)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    // Frames for half a second of song and the two seconds of ring-out, at 44100 a second.
    const int Frames = 110250;

    [Fact]
    public void AMidiFileBecomesAWavOfItsLengthAndIsNotSilent()
    {
        var wav = Midi.Wav(Make("song.mid", Song), SoundFont());
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal(44 + Frames * 4, wav.Length);
        Assert.Equal(Frames * 4, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)));
        var loudest = 0;
        for (var at = 44; at < wav.Length; at += 2) loudest = Math.Max(loudest, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(at))));
        Assert.True(loudest > 1000, $"the loudest sample is {loudest}");
    }

    [Fact]
    public void AnRmiPlaysAsTheMidiFileInIt()
    {
        Assert.Equal(Song, Midi.Unwrapped(Wrapped()));
        var wav = Midi.Wav(Make("song.rmi", Wrapped()), SoundFont());
        Assert.Equal(44 + Frames * 4, wav.Length);
    }

    [Fact]
    public void MidiTypesAreSound()
    {
        foreach (var ext in new[] { ".mid", ".midi", ".rmi", ".kar" })
        {
            Assert.True(Midi.Is("x" + ext));
            Assert.Equal(MediaTypes.Kind.Audio, MediaTypes.Codec[ext]);
        }
    }

    [Fact]
    public async Task TheSoundIsReadWhileItIsMadeTheSameAsWhole()
    {
        var path = Make("stream.mid", Song);
        var sound = Midi.Start(path, SoundFont());

        await sound.Ready;
        using var stream = sound.Open();
        var head = new byte[44];
        await stream.ReadExactlyAsync(head);   // at once: the header is there before the sound
        var rest = new MemoryStream();
        await stream.CopyToAsync(rest);

        Assert.Equal(sound.Whole(), head.Concat(rest.ToArray()).ToArray());
        Assert.Equal(44 + Frames * 4, sound.Length);
    }

    [Fact]
    public async Task ASoundFontThatCannotBeReadIsSaidWhy()
    {
        var bad = Make("bad.sf2", "RIFF\0\0\0\0sfbk"u8.ToArray());

        var problem = await Midi.Problem(Make("song.mid", Song), bad);

        Assert.StartsWith("The SoundFont bad.sf2 cannot be read: ", problem);
    }

    // An index of two instruments, the first without a zone (as Timbres of Heaven 4.00's 'Heart Beat'), and the list's end.
    [Fact]
    public void AnInstrumentWithoutAZoneGetsAnEmptyOne()
    {
        static byte[] Record(int size, int field, int bag)
        {
            var r = new byte[size];
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(field), (ushort)bag);
            return r;
        }
        static byte[] Bag(int gen) { var b = new byte[4]; BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)gen); return b; }
        static byte[] Chunk(string id, byte[] data) => [.. System.Text.Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(data.Length), .. data];
        byte[] inst = [.. Record(22, 20, 0), .. Record(22, 20, 0), .. Record(22, 20, 1)];   // empty, one zone, end
        byte[] ibag = [.. Bag(0), .. Bag(2)];                                               // one zone (generators 0-1), end
        byte[] phdr = [.. Record(38, 24, 0), .. Record(38, 24, 1)];
        byte[] pbag = [.. Bag(0), .. Bag(1)];
        byte[] index = [.. Chunk("phdr", phdr), .. Chunk("pbag", pbag), .. Chunk("pmod", []), .. Chunk("pgen", new byte[8]),
            .. Chunk("inst", inst), .. Chunk("ibag", ibag), .. Chunk("imod", []), .. Chunk("igen", new byte[12]), .. Chunk("shdr", new byte[92])];

        var repaired = SoundFontRepair.Repaired(index);

        byte[] Part(string id)
        {
            for (var at = 0; ; )
            {
                var size = BinaryPrimitives.ReadInt32LittleEndian(repaired.AsSpan(at + 4));
                if (System.Text.Encoding.ASCII.GetString(repaired, at, 4) == id) return repaired.AsSpan(at + 8, size).ToArray();
                at += 8 + size;
            }
        }
        var newInst = Part("inst");
        var newBag = Part("ibag");
        Assert.Equal([0, 1, 2], new[] { 0, 1, 2 }.Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(newInst.AsSpan(i * 22 + 20))));
        Assert.Equal([0, 0, 2], new[] { 0, 1, 2 }.Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(newBag.AsSpan(i * 4))));   // the empty zone: no generators
        Assert.Equal(phdr, Part("phdr"));
    }

    // A SoundFont of your own, named by IMOSTRA_TEST_SOUNDFONT (not in git): it loads, repaired where it must be, and plays.
    [Fact]
    public void AnOwnSoundFontPlays()
    {
        var own = Environment.GetEnvironmentVariable("IMOSTRA_TEST_SOUNDFONT");
        if (string.IsNullOrEmpty(own) || !File.Exists(own)) return;

        var wav = Midi.Wav(Make("own.mid", Song), own);

        Assert.Equal(44 + Frames * 4, wav.Length);
    }
}
