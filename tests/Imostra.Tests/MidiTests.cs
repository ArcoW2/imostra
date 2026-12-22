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
}
