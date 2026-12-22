# Plan 30: Converting sound and video

Status: executed; see Status and As built.

- 2026-12-21: draft.
- 2026-12-22: executed.

Builds on plan 19 (Convert for pictures: the dialog, the list with where each file goes, destination, names and
clashes, running with progress and Cancel, presets), plan 28 (ffmpeg through FFmpeg.AutoGen over the LGPL build: the
decoders, OpenH264 and the graphics card's encoders, `src/Media/Ff`), plan 27 (DVD and Blu-ray titles) and plan 29
(MIDI rendered to sound). Foldex has nothing like it: this is Imostra's own.

## 1. What the plan is about

Imostra converts pictures (plan 19) but not sound or video. A `.MOD`, AVI or DVD title as an MP4 to send or keep, a
video smaller, a part of a video, the sound of a video as an MP3, a WAV or FLAC as MP3 or the other way round, a MIDI
file as sound: today that takes another program, and the files' names, order, dates and information get lost.

## 2. The solution, in brief

Plan 19's Convert dialog, one window, takes sound and video files as well as pictures, but one kind at a time: a
selection of pictures, of sound files or of video files. Its settings on the right are stacked groups, of which only
those that fit the kind selected are shown: for video a Video group and a Sound group, each with its own type and
properties, written apart and joined into the destination; the Video group switched off writes only the sound of a
video. Every type the shipped ffmpeg build can write is offered, through its libraries in-process and off the
window thread (plan 28: H.264 by OpenH264 or the graphics card). Names, destination, clashes, the files' dates,
progress, Cancel and presets work as for pictures. A DVD or Blu-ray title and a MIDI file can be converted as any
video or sound file.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| One kind | Convert for a selection of one kind only (pictures, sound or video); a mixed one refused | 3.1; 6.1 |
| Formats | every container and encoder the build writes, read from it, the common first; per container its encoders | 3.2; 6.2 |
| Pipeline | decode, filter (size, frame rate, deinterlace, part in time), encode video and sound apart or copy them, join them into the container | 3.3; 6.2 |
| Dialog | the Video, Sound and Part groups for the kind selected; Video off writes the sound alone | 3.1; 6.1 |
| Information | tags copied; the files' dates kept | 3.4; 6.2 |
| Running | progress by time, Stop also stops the file being written, nothing left of it | 3.5; 6.2 |
| Discs | a DVD (folder or image) its longest title, a Blu-ray its longest playlist; a sound track by its number | 3.6; 6.2 |
| MIDI | a MIDI file as a source (plan 29's render) | 3.6; 6.2 |
| Tests | clips made in the test written to the common types and read back | 3.7; 6.3 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The dialog

One window: plan 19's dialog, with its list and destination, as is.

- **One kind at a time.** Convert works on a selection of one kind: pictures, sound files or video files (a DVD or
  Blu-ray title is video, a MIDI file sound). A selection that mixes kinds: Convert is not offered, its tooltip says
  why. Pictures keep plan 19's settings unchanged.
- **Stacked groups on the right.** The settings are group boxes stacked under each other, each a conversion type with
  all its properties; only those that fit the kind selected are shown. Sound files: the Sound group. Video files:
  the Video group and the Sound group, each with its own type, encoder and properties, and a check in its header.
- **Video and sound apart.** For a video the picture and the sound are encoded apart and joined into the
  destination's container. The Video group switched off: only the sound is written, to a sound type (the sound of a
  video saved, the video not). The Sound group switched off: a video without sound. Both off: nothing to write,
  Convert disabled.
- **Only the video's own sound.** The Sound group takes the sound of the video being converted, nothing else. Sound
  from another file joined into a video is not offered: that needs shifting, fading in and out and more, which is the
  work of an editing tool, not of Imostra.

### 3.2 Formats

What the shipped build has (its configuration, read from `avcodec`'s DLL): AAC (ffmpeg's own), MP3 (`libmp3lame`),
Opus (`libopus`), Vorbis (`libvorbis`), FLAC and WAV (ffmpeg's own); H.264 (`libopenh264`, or `h264_nvenc`,
`h264_qsv`, `h264_amf`), VP9 (`libvpx`), AV1 (`libsvtav1`, `libaom`), HEVC (`libkvazaar`, or the card's). x264 and
x265 are not in it (they are GPL). Containers: MP4, MKV, WebM, and for sound MP3, M4A, OGG/Opus, FLAC, WAV.

Every type the build can write is offered. The lists are not fixed in Imostra: they are read from the build at run
time (its muxers, and per muxer the audio and video encoders it takes, `avformat_query_codec`), so a later build
offers what it has. The common types (those named above) come first, the rest after them. A card encoder is
offered only when it opens on this PC (plan 28's `Encoders.Card`).

Settings: for sound the encoder, a bit rate (not for a lossless one), the sample rate (Same or a value), the channels
(Same, mono, stereo) and the sound track (the main one, or by its number: a DVD's by its stream number); for video
the encoder, a quality (one for its size, a bit rate, or a constant quality where the encoder has one: OpenH264 has
none), a long side at most (never larger), the frame rate (Same or a value) and deinterlacing (only frames marked
interlaced, as plan 28's `bwdif`). Either encoder can be "As it is": the stream copied when the container takes it.

### 3.3 The pipeline

The same building blocks as plan 28's transcoded pieces (`Ff.Input`, decoders, the filter graph, `Encoders`), but
writing a whole file through a muxer instead of Fmp4 pieces. A part in time: from the key frame before "from",
frames dropped up to it, stopped at "to". The video and the sound are each decoded, filtered and encoded on their
own, and the muxer interleaves their packets by time into the one file. The Video group off: the sound alone, to a
sound container. A file whose streams already fit
the target (an MP4 with H.264 and AAC to MP4, no size or part) could be copied without re-encoding; offered as Same
(as plan 19's lossless JPEG).

### 3.4 Information

Container tags (title, artist, album, date, comment) copied where the target can hold them; the creation time of
a video copied; the files' dates kept as plan 19 does.

### 3.5 Running

As plan 19: off the window thread, progress per file by its time done against its length, Cancel stops the file
being written and removes it, the original replaced only after the one confirmation.

### 3.6 Discs and MIDI

A DVD (a folder or an image) is converted as its longest title, read through plan 27's title stream, its sound track
as the Sound group says. A Blu-ray is converted as its longest playlist, its clips one after the other. A MIDI file
is plan 29's render, encoded as sound.

### 3.7 Tests

Clips made with libavformat in the test, as plan 28's `FfTests`: the common types written, read back with their
streams, length and size as asked; a part in time has the expected length within a frame; streams copied; a sound
track by its number; Stop leaves no file.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The dialog

- `src/web/convert.js`: `convertKind` (a picture, a video, a DVD or Blu-ray folder or image, a sound file, a MIDI
  file); `convertTargets` gives the kind and `mixed`; Convert is disabled for a mixed selection (its hint says one kind
  at a time) and says so in the status bar when run by its key. A media server's sound or video is left out (its
  pictures stay convertible as before). `openConvertMedia` asks the host for the types (`convertMediaTypes`) and opens
  the same dialog with `mediaKind`; the dialog's answers are shared with the pictures' (`convertAnswers`). A row's
  name: a disc image loses its `.iso`, a DVD folder keeps its whole name; with sound alone a container's sound
  extension is used where it has one (`.m4a` for iPod).
- `src/web/convertdialog.js`: for `mediaKind` the right side is Where to (Folder, Filename, If it is there, as for
  pictures), Type (the containers, those with video when Video is on, else those with sound; two of one description
  told apart by their names), the Video, Sound and Part groups, Tags, Dates. Encoders follow the container: its own
  first, the rest, "As it is". Constant quality only where the encoder has a `crf`; the bit rate hidden for a lossless
  sound encoder. Both off, a time not understood or a part that ends before it starts: Convert disabled, the reason
  under the groups. The settings are kept per kind (`mediaVideo`, `mediaSound` in `convertLast`) and go into presets.
  No conversion preview for sound and video.
- The dialog's window is plan 19's: a modal floating window.
- Frame: the args field `kind` is the channel's own (`panechannel.js`), so the kind goes as `mediaKind`.

### 6.2 The host

- `src/Media/Ff/FileWriter.cs`: `Available` reads the muxers (with an extension, writing a file, not a check or
  playlist muxer) and the encoders (not experimental; a graphics card's only when it opens, plan 28's `Encoders.Card`;
  Windows' Media Foundation ones left out) once a session; a muxer takes an encoder when `avformat_query_codec` says so,
  or, when it does not say, its own default only. A muxer that takes only pictures (an MP3's or FLAC's cover) is no
  video container. Two muxers of one name: the second as `name.ext` (`matroska.mka`).
- `FileWriter.Write`: per stream a decoder, a filter graph (video: `bwdif` for interlaced frames, `scale` to the size,
  `setsar=1`, `fps`, the encoder's pixel format; sound: `aresample`, `aformat`, the encoder's frame size) and an
  encoder opened before the header, or the packets copied (from the key frame at or before From). A part: a seek to
  From, frames before it dropped, the stream ended at To, times from 0. A picture without a bit rate gets one for its
  size (0.1 bit a pixel a frame [chosen, not measured]); a lossy sound without one 192 kb/s [chosen, not measured].
  Tags: the container's and the sound stream's copied (`creation_time` with them).
- `src/Media/MediaConverting.cs`: the dialog's settings read; the source opened (a MIDI file's WAV, a Blu-ray's
  longest playlist joined, a DVD's longest title, a DVD title path, a file inside an archive or a file); written to
  `~imostra-<guid>.tmp` in the destination's folder, a file it replaces to the Recycle Bin, then moved; the source's
  dates set (a folder's for a DVD folder) unless Dates now. Stopped or failed: the temporary file removed.
- `ConvertOps.Start`: a `how` with `media` runs `GoMedia` (on the thread pool, not the STA worker), its progress as
  "name: n %" of the file being written; Stop cancels the file being written. `MediaOps` answers `convertMediaTypes`
  off the window thread.
- A Blu-ray's clips are joined whole: a play item's in and out points are not cut.

### 6.3 Tested

- `FfWriterTests` (part of `FfTests`): the types read (the common first, iPod and WebM's encoders, a cover no video,
  no name twice, `.mka`); FfTests' MPEG-2 clip written as MP4 (OpenH264, AAC), MKV (VP9, Opus), WebM (AV1 by SVT,
  Vorbis), MP3, FLAC, WAV, M4A and MKA, each read back with its codecs, its length within half a second and its size,
  the source's date kept, no temporary file left; a part (3 to 7 s) of a DV clip at a long side of 384: 4 s within a
  frame, 384 x 288, no sound; streams copied into MKV; a sound track by number and one not there; Stop at a third
  leaves no file.
- The running app (scratchpad `convlive.ps1`, `convdvd.ps1`, `convprobe.ps1`): a JPEG and an `.mts` together refused;
  the `.mts` dialog showed Video, Sound and Part, the MIDI file's Sound and Part; the `.mts` as MP4, 5 s of it at a
  long side of 640, became 5.02 s at 640 x 360 with its date; the MIDI file became an MP3; a DVD image's first 10 s
  became an MP4 of 10.0 s at 1024 x 576 (16:9) named without `.iso`; Video off listed the sound containers, both off
  disabled Convert with its reason; iPod with sound alone named the file `.m4a`.
- Not tried live: a Blu-ray (none here), a DVD's other sound track, replacing an original, a long video's time.
