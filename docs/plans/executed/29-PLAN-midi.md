# Plan 29: Playing MIDI files

Status: executed; see Status and As built.

- 2026-12-21: draft.
- 2026-12-22: executed.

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
| Kind | `.mid`, `.midi`, `.rmi`, `.kar` as sound: listed, filtered, previewed, full screen | 3.1; 6.1 |
| Synth | MeltySynth 2.4.1; a MIDI file rendered whole to a WAV off the window thread, the last few kept (`Midi.cs`) | 3.2; 6.1 |
| Serving | the WAV through the stream server, with ranges; `?midi=check` for the page | 3.3; 6.1 |
| SoundFont | GeneralUser GS shipped (`tools/fetch-soundfont.ps1`, pinned, hashed); the setting with Browse; not found: the notice, its button and link | 3.4; 6.2 |
| Tests | `MidiTests`; full screen in the running app | 3.6; 6.3 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The kind

`MediaTypes` gets the MIDI extensions as sound (`Kind.Audio`), so the filter shows them and the preview and full
screen take them as sound. Their stream link is the media server's, as for a sound type the browser cannot read
itself; the page needs no change beyond what a sound file already does. A MIDI file has no picture: its thumbnail is
the type's icon, as for other sound.

### 3.2 Rendering

MeltySynth (NuGet `MeltySynth` 2.4.1, MIT, .NET Standard 2.1, no dependencies) reads SF2 SoundFonts and has a MIDI
file sequencer that renders into float buffers. The host renders the file on a background thread, at 44100 Hz
stereo [chosen, not measured], into 16-bit PCM, from the start (a sequencer only plays forward), and the page plays
while it is made: winding ahead waits for the render to get there. The renders of the last few files
are kept in memory, per file, its change date and size and the SoundFont, the oldest dropped first. A `.rmi` is a RIFF wrapper around a MIDI
file: the `data` chunk is read out first. A `.kar` is a MIDI file with lyrics: played as one.

### 3.3 Serving

The media server answers the stream link with a WAV header and the PCM, with ranges, so the page's audio element
plays, shows the length and winds. The WAV's length is known once the SoundFont and the file are read, so the
first request waits only for that (in the background, never the window thread); a read of a part not made yet waits
for it.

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
- A setting `midiSoundFont` (Media > Files), the path of an `.sf2` file, with a Browse button; empty: the shipped one.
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

## 6. As built

### 6.1 Playing

- `src/Media/Midi.cs`: `Is`, `SoundFont()` (the setting, else `soundfonts\GeneralUser-GS.sf2` next to the exe; null
  when the one meant is not there), `Wav(path, soundFont)` (the SoundFont read once and kept while it is the one
  used; the last three renders kept [chosen, not measured]), `Unwrapped` (an `.rmi`'s `data` chunk), `Render` (the
  whole song plus two seconds of ring-out [chosen, not measured], 44100 Hz, 16-bit stereo, with a WAV header).
- `src/Frame/Shell/OwnPreview.cs` (marked `// Imostra:`): the MIDI extensions are sounds of type `audio/wav`, so
  `MediaTypes` makes them `Kind.Audio` through `SoundTypes`, and the preview and full screen play them.
- `src/Media/StreamServer.cs`: a MIDI file is rendered (`Task.Run`) and served from memory with the same ranges as a
  file; no SoundFont: 503; `?midi=check` answers `{ ready }`; a file MeltySynth cannot read: 502.
- `src/web/mtsplayer.js` `playSource`: a MIDI link plays as it is; on an error it asks `?midi=check` and, without a
  SoundFont, puts `midiNotice` under the player (`videoline.css`; in full screen in the middle of the screen).

### 6.2 The SoundFont

- `tools/fetch-soundfont.ps1`: GeneralUser GS v2.0.3 and its license from `mrbumpy409/GeneralUser-GS` at commit
  `97049183643d5fc5a9322a69c5b09efb667c6c3a`, each checked by SHA-256, into `src\lib\soundfonts` (git ignores it;
  README names the step). `src/Imostra.csproj` copies the `.sf2` to `soundfonts\` and its license and source to
  `licenses\generaluser-gs`.
- The notice's button: full screen asks its host (`midiSoundFontPick`, `FullScreenForm`) and shows the file again;
  a preview's page asks its window (`midiPick`, `app.js` PreviewView, marked), which asks the host (`MediaOps`) and
  shows the preview again. `Midi.Pick` is Windows' file dialog for `.sf2`, the file kept as the setting. The link
  opens in the browser: full screen got a `NewWindowRequested` handler for it, as the main window has.
- Settings: `midiSoundFont` ("") in `src/defaults/settings.json`, its row in Media > Files with the kind `soundFont`
  (`filetypes.js soundFontControl`: the path typed, or Browse, which asks the host's dialog).

- Credits: About lists ffmpeg, MeltySynth and GeneralUser GS with their versions (built against, nothing read from
  disk) and names their licenses (`MainForm` about, `dialogpage.js`, marked); the MIT notices of MeltySynth and
  FFmpeg.AutoGen (missing since plan 28) are copied from their packages to `licenses\` next to the exe.

### 6.3 Tested

- `MidiTests`: a MIDI file made in the test (half a second of middle C) becomes a WAV of exactly that length plus the
  ring-out, not silent; the same song as an `.rmi` gives the same; the MIDI extensions are sound.
- The running app (scratchpad `midilive.ps1`): full screen on `song.mid` played it to its end (duration 2.5 s, no
  error); with the setting pointing at a file that is not there, the player failed and the notice showed with its
  button and link.
- Not tried live: the preview pane's notice and its button, the settings row's Browse, a real-world MIDI or KAR file,
  and how long a long song takes to render.

### 6.4 Playing while made; SoundFonts MeltySynth refuses

- `Midi.Rendering`: the WAV's bytes, its length known from the start, filled from the front by a background task;
  `Ready` once the SoundFont and the file are read; `Open()` a seekable stream whose reads wait for the part asked.
  The stream server serves that stream with ranges, so playing starts with the first block. `Wav` (Convert, tests)
  waits for the whole.
- A SoundFont MeltySynth refuses for an instrument or preset without a zone (Timbres of Heaven 4.00's instrument
  'Heart Beat') is read again through `SoundFontRepair`: the index (`pdta`) rebuilt in memory with one empty zone for
  each, the samples read from the file in place; the file is not changed. Such an instrument stays silent.
- `?midi=check` also answers `problem`: why the SoundFont or the MIDI file cannot be read; the player's notice then
  says that, with the button to choose another SoundFont.
- Tested: `MidiTests` (a stream read while made equals the whole; a SoundFont that is no SoundFont said why; the index
  repair on a made index; `IMOSTRA_TEST_SOUNDFONT`, when set, a SoundFont of your own loads and plays: passed with
  Timbres of Heaven 4.00). In the app (scratchpad `midisong.ps1`): a song of 4:16 with Timbres of Heaven played after
  1.3 s and went on.
