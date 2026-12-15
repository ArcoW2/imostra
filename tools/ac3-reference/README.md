# ac3-reference

Makes the test data of `tests/Imostra.Tests/Ac3DecoderTests.cs` (`tests/Imostra.Tests/ac3`): AC-3 frames, and
Windows' own Dolby Digital decoder's output for them as reference. Needs a Windows with the Dolby Digital decoder and
encoder (Media Foundation). Not part of Imostra; `Program.cs` lists all commands.

Windows' encoder makes mono and stereo only (`ac3-reference encoders` lists what it offers), so the 5.1 and coupling
streams come from the small encoder in `Encoder.cs`; Windows decodes them as the reference.

To remake the data (bash, from this folder; `$MTS` an AVCHD file with AC-3 stereo sound, `$T` the test data folder):

```
dotnet build -c Release && X=bin/Release/net10.0-windows/ac3-reference.exe && T=../../tests/Imostra.Tests/ac3
$X extract $MTS full.ac3 100000 && $X cut full.ac3 $T/camera-stereo.ac3 16 4
$X tones six.wav 0.5 && $X encode51 six.wav six.ac3 && $X cut six.ac3 $T/own-5.1.ac3 2 2
$X tones st.wav 0.5 0,4 && $X encode20 st.wav st.ac3 && $X cut st.ac3 $T/own-coupling-2.0.ac3 2 3
$X decode $T/camera-stereo.ac3 $T/camera-stereo.pcm 2
$X decode $T/own-5.1.ac3 $T/own-5.1.pcm 6
$X decode $T/own-coupling-2.0.ac3 $T/own-coupling-2.0.pcm 2
```

`$X compare <x.ac3> <reference.wav>` checks Imostra's decoder against a reference; `$X speed <x.ac3>` times it.
