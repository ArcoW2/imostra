# Plan 29: Playing MIDI files

Status: not started; see Status.

- 2026-12-21: draft.

Builds on plan 21 (video streaming: the media server's stream links, the page's players), plan 22 (the media server)
and plan 28 (ffmpeg, for converting a MIDI file's sound in plan 30). Foldex has nothing like it: this is Imostra's own.

## 1. What the plan is about

A MIDI file (`.mid`, `.midi`, `.rmi`, `.kar`) holds notes, not sound. Imostra does not list it as sound, so the panes
filter it out, the preview cannot play it, and full screen does not show it. The browser inside WebView2 has no MIDI
synthesizer of its own. To play one, the notes have to be turned into sound with a bank of instrument samples (a
SoundFont), which is not part of Windows in a form a program can read for that.

## 2. The solution, in brief

MIDI files become sound files to Imostra: listed, previewed and played full screen with the same player as other
sound. The host turns a MIDI file into PCM with MeltySynth (MIT, managed C#, no native DLL) and a SoundFont, in the
background, and serves the result through the media server as a WAV, so the page plays and winds it as any sound
file. Imostra ships the SoundFont GeneralUser GS (its license allows it). The user can set another one (a setting
with its path). When the one set is not found, the pane asks for one: a button to point to a SoundFont file, and a
link to the GeneralUser GS page to download one.

## Status

### Built

| Part | What | Reference |
|---|---|---|
### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Kind | `.mid`, `.midi`, `.rmi`, `.kar` as sound: listed, filtered, previewed | -- | 3.1 |
| Synth | MeltySynth from NuGet; a MIDI file rendered to PCM off the window thread, kept while needed | -- | 3.2 |
| Serving | the rendered sound as `audio/wav` through the media server, with ranges | Synth | 3.3 |
| SoundFont | GeneralUser GS shipped (fetched by a script, pinned by hash); the setting; not found: the pick button and the download link | -- | 3.4 |
| Tests | rendering, serving, no SoundFont | Synth; Serving | 3.6 |

## 3. Details

### 3.1 The kind

`MediaTypes` gets the MIDI extensions as sound (`Kind.Audio`), so the filter shows them and the preview and full
screen take them as sound. Their stream link is the media server's, as for a sound type the browser cannot read
itself; the page needs no change beyond what a sound file already does. A MIDI file has no picture: its thumbnail is
the type's icon, as for other sound.

### 3.2 Rendering

MeltySynth (NuGet `MeltySynth` 2.4.1, MIT, .NET Standard 2.1, no dependencies) reads SF2 SoundFonts and has a MIDI
file sequencer that renders into float buffers. The host renders the whole file once, on a background thread, at
44100 Hz stereo [chosen, not measured], into 16-bit PCM. A sequencer only plays forward, so winding needs the whole
render; how long a render takes is [not yet measured]. The render is kept in
memory (or a temporary file when it is large [threshold not yet chosen]) per file and its change date, and dropped
when another file is played, as the transcoded sessions of plan 28 are. A `.rmi` is a RIFF wrapper around a MIDI
file: the `data` chunk is read out first. A `.kar` is a MIDI file with lyrics: played as one.

### 3.3 Serving

The media server answers the stream link with a WAV header and the PCM, with ranges, so the page's audio element
plays, shows the length and winds. The first request waits for the render (in the background, never the window
thread); the player shows that it is loading as it does for a slow network file.

### 3.4 The SoundFont

- Shipped: GeneralUser GS v2.0.3, `GeneralUser-GS.sf2` (32,319,396 bytes, from the GitHub API for the file in
  `mrbumpy409/GeneralUser-GS`), in `soundfonts\` beside the exe, with its license text in `licenses\generaluser-gs`.
  For comparison: the ffmpeg DLLs are 162,714,030 bytes and a whole build 211,388,998 (measured on 2026-12-21). It is
  not kept in git: `tools/fetch-soundfont.ps1` fetches it once after a clone, pinned to a commit and checked by its
  SHA-256 [not yet checked], as `tools/fetch-ffmpeg.ps1` does for ffmpeg.
- Its license (`documentation/LICENSE.txt`, v2.0): "Please feel free to use it in your software projects, and to
  modify the SoundFont bank or its packaging to suit your needs." Its author asks that his download files are not
  linked to directly: the fetch script takes the file from the repository, not his web site, and the link in the
  pane goes to his page, not the file.
- A setting `midiSoundFont` (Media > Sound), the path of an `.sf2` file, with a pick button; empty: the shipped one.
- The one set not found (a file moved, a share away, the shipped one taken out): the preview and full screen show a
  message instead of the player: that a SoundFont is needed, a button that picks an `.sf2` file and sets the setting,
  and a link to the GeneralUser GS page (S. Christian Collins: https://schristiancollins.com/generaluser.php) to
  download one.
- Windows has its own General MIDI bank (`C:\Windows\System32\drivers\gm.dls`, there on this PC), but it is a DLS
  file, which MeltySynth does not read, and it is only Windows' to use; it is not used.

### 3.5 Alternatives

- FluidSynth: LGPL, native DLLs; MeltySynth does the same in managed code without a second native library.
- ffmpeg: the LGPL build of plan 28 has no MIDI synthesizer (no libfluidsynth in its configuration).
- Windows' MIDI output (the GS Wavetable synth through `midiOut`): plays to the sound card directly, not through the
  page's player, so no winding, no length and no sound in the player's volume.
- A synthesizer of our own reading DLS (for `gm.dls`): much more work than MeltySynth, for a bank that is Windows'.

### 3.6 Tests

- A small MIDI file made in the test (a few notes) renders to PCM of the expected length and is not silent.
- A `.rmi` renders as its MIDI data.
- The stream link answers a WAV with ranges.
- The SoundFont set not found: the answer the page shows the message for.

## 4. Open questions

None.

## 5. (not used)
