// Windows' Dolby Digital encoder and decoder MFTs, called through their COM vtables.
using System.Runtime.InteropServices;

static unsafe partial class Program
{
    static readonly Guid DecoderClsid = new("0C0EA61D-74FB-449B-8CA4-1DDF1BA9AA47"); // Microsoft Dolby Digital Plus Decoder MFT
    static readonly Guid EncoderClsid = new("AC3315C9-F481-45D7-826C-0B406C1F64B8"); // Microsoft Dolby Digital Encoder MFT
    static readonly Guid IidTransform = new("bf94c121-5b05-4e6f-8000-ba29961414d3");
    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid MediaTypeAudio = new("73647561-0000-0010-8000-00AA00389B71");
    static readonly Guid FormatPcm = new("00000001-0000-0010-8000-00AA00389B71");
    static readonly Guid FormatAc3 = new("e06d802c-db46-11cf-b4d1-00805f6cbbea");
    static readonly Guid NumChannels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    static readonly Guid SamplesPerSecond = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    static readonly Guid AvgBytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731");
    static readonly Guid BlockAlignment = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    static readonly Guid BitsPerSample = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    static readonly Guid ChannelMask = new("55fb5765-644a-4caf-8479-938983bb1588");

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out nint type);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(out nint sample);
    [DllImport("mf.dll")] static extern int MFTranscodeGetAudioOutputAvailableTypes(in Guid sub, int flags, nint codecConfig, out nint types);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int max, out nint buffer);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(nint r, int c);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, nint attrs, out nint reader);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string url, nint stream, nint attrs, out nint writer);

    static void Ok(int hr, string what) { if (hr < 0) throw new Exception($"{what}: 0x{hr:X8}"); }
    static nint* Vt(nint o) => *(nint**)o;
    static void Release(nint o) { if (o != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Vt(o)[2])(o); }
    static void SetU32(nint a, Guid k, int v) => Ok(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Vt(a)[21])(a, &k, (uint)v), "SetUINT32");
    static void SetGuid(nint a, Guid k, Guid v) => Ok(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Vt(a)[24])(a, &k, &v), "SetGUID");
    static int GetU32(nint a, Guid k) { uint v = 0; ((delegate* unmanaged[Stdcall]<nint, Guid*, uint*, int>)Vt(a)[7])(a, &k, &v); return (int)v; }

    static nint AudioType(Guid sub, int rate, int ch, int bits, int avgBytes, int mask)
    {
        Ok(MFCreateMediaType(out var t), "MFCreateMediaType");
        SetGuid(t, MajorType, MediaTypeAudio);
        SetGuid(t, Subtype, sub);
        SetU32(t, SamplesPerSecond, rate);
        SetU32(t, NumChannels, ch);
        if (bits > 0) { SetU32(t, BitsPerSample, bits); SetU32(t, BlockAlignment, ch * bits / 8); }
        if (avgBytes > 0) SetU32(t, AvgBytesPerSecond, avgBytes);
        if (mask > 0) SetU32(t, ChannelMask, mask);
        return t;
    }

    static int Mask(int ch) => ch switch { 1 => 0x4, 2 => 0x3, 6 => 0x3F, _ => 0 };

    // encoders: the output types Windows' AC-3 encoder offers (on this PC: 1 and 2 channels only, no 5.1).
    static void ListEncoderTypes()
    {
        CoInitializeEx(0, 0);
        Ok(MFStartup(0x20070, 0), "MFStartup");
        Ok(MFTranscodeGetAudioOutputAvailableTypes(FormatAc3, 0x3F, 0, out var col), "MFTranscodeGetAudioOutputAvailableTypes");
        int count;
        ((delegate* unmanaged[Stdcall]<nint, int*, int>)Vt(col)[3])(col, &count);
        for (int i = 0; i < count; i++)
        {
            nint t;
            ((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Vt(col)[4])(col, i, &t);
            Console.WriteLine($"{i}: {GetU32(t, NumChannels)} ch, {GetU32(t, SamplesPerSecond)} Hz, {GetU32(t, AvgBytesPerSecond) * 8 / 1000} kbps, mask 0x{GetU32(t, ChannelMask):X}");
            Release(t);
        }
    }

    // Windows' encoder through a sink writer into an MP4 (the Dolby MFTs are field-of-use locked: made by hand they
    // refuse; Media Foundation's own pipeline unlocks them). The AC-3 frames are then taken out of the MP4 by Scan.
    static void Encode(string wav, string outPath, int kbps)
    {
        var (rate, ch, pcm) = ReadWav(wav);
        CoInitializeEx(0, 0);
        Ok(MFStartup(0x20070, 0), "MFStartup");
        var mp4 = Path.ChangeExtension(Path.GetFullPath(outPath), ".mp4");
        File.Delete(mp4);
        Ok(MFCreateSinkWriterFromURL(mp4, 0, 0, out var w), "MFCreateSinkWriterFromURL");
        var vt = Vt(w);
        var outType = AudioType(FormatAc3, rate, ch, 0, kbps * 125, Mask(ch));
        var inType = AudioType(FormatPcm, rate, ch, 16, rate * ch * 2, Mask(ch));
        int stream;
        Ok(((delegate* unmanaged[Stdcall]<nint, nint, int*, int>)vt[3])(w, outType, &stream), "AddStream");
        Ok(((delegate* unmanaged[Stdcall]<nint, int, nint, nint, int>)vt[4])(w, stream, inType, 0), "SetInputMediaType");
        Ok(((delegate* unmanaged[Stdcall]<nint, int>)vt[5])(w), "BeginWriting");
        int block = 1536 * ch * 2;
        long time = 0;
        for (int o = 0; o < pcm.Length; o += block)
        {
            int len = Math.Min(block, pcm.Length - o);
            var sample = Sample(pcm.AsSpan(o, len), time, 10_000_000L * (len / (ch * 2)) / rate);
            time += 10_000_000L * (len / (ch * 2)) / rate;
            Ok(((delegate* unmanaged[Stdcall]<nint, int, nint, int>)vt[6])(w, stream, sample), "WriteSample");
            Release(sample);
        }
        Ok(((delegate* unmanaged[Stdcall]<nint, int>)vt[11])(w), "Finalize");
        Release(w);
        Scan(mp4, outPath);
        File.Delete(mp4);
    }

    static nint Sample(ReadOnlySpan<byte> data, long time, long duration)
    {
        Ok(MFCreateMemoryBuffer(data.Length, out var buf), "MFCreateMemoryBuffer");
        byte* p; int max, len;
        Ok(((delegate* unmanaged[Stdcall]<nint, byte**, int*, int*, int>)Vt(buf)[3])(buf, &p, &max, &len), "Lock");
        data.CopyTo(new Span<byte>(p, data.Length));
        ((delegate* unmanaged[Stdcall]<nint, int>)Vt(buf)[4])(buf);
        Ok(((delegate* unmanaged[Stdcall]<nint, int, int>)Vt(buf)[6])(buf, data.Length), "SetCurrentLength");
        Ok(MFCreateSample(out var sample), "MFCreateSample");
        Ok(((delegate* unmanaged[Stdcall]<nint, nint, int>)Vt(sample)[42])(sample, buf), "AddBuffer");
        Ok(((delegate* unmanaged[Stdcall]<nint, long, int>)Vt(sample)[36])(sample, time), "SetSampleTime");
        Ok(((delegate* unmanaged[Stdcall]<nint, long, int>)Vt(sample)[38])(sample, duration), "SetSampleDuration");
        Release(buf);
        return sample;
    }

    // Windows' decoder through a source reader on the raw .ac3 file, 16-bit PCM asked with the given channel count.
    static void Decode(string ac3Path, string outPath, int ch)
    {
        CoInitializeEx(0, 0);
        Ok(MFStartup(0x20070, 0), "MFStartup");
        Ok(MFCreateSourceReaderFromURL(Path.GetFullPath(ac3Path), 0, out var r), "MFCreateSourceReaderFromURL");
        var vt = Vt(r);
        const int firstAudio = unchecked((int)0xFFFFFFFD);
        nint native;
        Ok(((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)vt[5])(r, firstAudio, 0, &native), "GetNativeMediaType");
        int rate = GetU32(native, SamplesPerSecond);
        Console.WriteLine($"native: {GetU32(native, NumChannels)} channels, {rate} Hz");
        Release(native);
        Ok(MFCreateMediaType(out var t), "MFCreateMediaType");
        SetGuid(t, MajorType, MediaTypeAudio);
        // AC3REF_FLOAT: ask the decoder for 32-bit float and convert here (x 32768, rounded, clipped); it showed that the
        // decoder's own output carries its level, not a later conversion.
        bool asFloat = Environment.GetEnvironmentVariable("AC3REF_FLOAT") != null;
        SetGuid(t, Subtype, asFloat ? new Guid("00000003-0000-0010-8000-00AA00389B71") : FormatPcm);
        SetU32(t, BitsPerSample, asFloat ? 32 : 16);
        if (ch > 0) SetU32(t, NumChannels, ch);
        Ok(((delegate* unmanaged[Stdcall]<nint, int, nint, nint, int>)vt[7])(r, firstAudio, 0, t), "SetCurrentMediaType");
        Release(t);
        nint cur;
        Ok(((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)vt[6])(r, firstAudio, &cur), "GetCurrentMediaType");
        ch = GetU32(cur, NumChannels);
        rate = GetU32(cur, SamplesPerSecond);
        Console.WriteLine($"output: {ch} channels, {rate} Hz, {GetU32(cur, BitsPerSample)} bits, mask 0x{GetU32(cur, ChannelMask):X}");
        Release(cur);
        var pcm = new MemoryStream();
        long first = -1;
        while (true)
        {
            int actual, flags; long ts; nint sample;
            Ok(((delegate* unmanaged[Stdcall]<nint, int, int, int*, int*, long*, nint*, int>)vt[9])(r, firstAudio, 0, &actual, &flags, &ts, &sample), "ReadSample");
            if (sample != 0)
            {
                if (first < 0) { first = ts; Console.WriteLine($"first sample at {ts} (100 ns)"); }
                nint cbuf;
                Ok(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Vt(sample)[41])(sample, &cbuf), "ConvertToContiguousBuffer");
                byte* p; int max, len;
                Ok(((delegate* unmanaged[Stdcall]<nint, byte**, int*, int*, int>)Vt(cbuf)[3])(cbuf, &p, &max, &len), "Lock");
                pcm.Write(new ReadOnlySpan<byte>(p, len));
                ((delegate* unmanaged[Stdcall]<nint, int>)Vt(cbuf)[4])(cbuf);
                Release(cbuf); Release(sample);
            }
            if ((flags & 2) != 0) break;
        }
        Release(r);
        var bytes = pcm.ToArray();
        if (asFloat)
        {
            var f = new float[bytes.Length / 4];
            Buffer.BlockCopy(bytes, 0, f, 0, bytes.Length);
            Console.WriteLine($"float peak {f.Max(Math.Abs)}");
            bytes = new byte[f.Length * 2];
            for (int i = 0; i < f.Length; i++)
                BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)Math.Clamp(Math.Round(f[i] * 32768.0), -32768, 32767));
        }
        if (outPath.EndsWith(".pcm", StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(outPath, bytes);
        else WriteWav(outPath, rate, ch, bytes);
        Console.WriteLine($"{ac3Path} -> {outPath}: {pcm.Length / (2 * ch)} samples per channel");
    }

    static (int rate, int ch, byte[] pcm) ReadWav(string path)
    {
        var b = File.ReadAllBytes(path);
        int rate = 0, ch = 0;
        for (int at = 12; at + 8 <= b.Length;)
        {
            var id = System.Text.Encoding.ASCII.GetString(b, at, 4);
            int len = BitConverter.ToInt32(b, at + 4);
            if (id == "fmt ") { ch = BitConverter.ToUInt16(b, at + 10); rate = BitConverter.ToInt32(b, at + 12); }
            if (id == "data") return (rate, ch, b[(at + 8)..(at + 8 + len)]);
            at += 8 + len + (len & 1);
        }
        throw new Exception("no data chunk");
    }

    static void WriteWav(string path, int rate, int ch, byte[] pcm)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(4 + 8 + 40 + 8 + pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(40);
        w.Write((ushort)0xFFFE); w.Write((ushort)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((ushort)(ch * 2)); w.Write((ushort)16);
        w.Write((ushort)22); w.Write((ushort)16); w.Write(Mask(ch));
        w.Write(FormatPcm.ToByteArray());
        w.Write("data"u8); w.Write(pcm.Length); w.Write(pcm);
    }
}
