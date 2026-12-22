# Plan 30: Converting sound and video

Status: not started; see Status.

- 2026-12-21: draft.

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
### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| One kind | Convert for a selection of one kind only (pictures, sound or video) | -- | 3.1 |
| Formats | every type the build writes, for sound and for video, their encoders and settings | -- | 3.2 |
| Pipeline | decode, filter (size, part in time), encode video and sound apart, join them into the container; on the host, off the window thread | Formats | 3.3 |
| Dialog | the stacked groups on the right, shown per kind; Video and Sound each switched on or off | One kind | 3.1 |
| Information | tags, date taken and the files' dates carried over | Pipeline | 3.4 |
| Running | progress by time, Cancel, a partly written file removed | Pipeline | 3.5 |
| Discs | a DVD or Blu-ray title as a source | Pipeline | 3.6 |
| MIDI | a MIDI file as a source | plan 29 | 3.6 |
| Tests | per format a short clip made in the test, converted and read back | Pipeline | 3.7 |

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

Settings per type: for sound a bit rate or quality and the sample rate (Same or a value); for video a quality (a bit
rate, as OpenH264 has no constant-quality mode [not yet checked]), the size (as plan 19: a long side or a factor,
never larger), the frame rate (Same), deinterlacing (on for interlaced sources, as plan 28's `bwdif`), and the sound
track (which, for a DVD).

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

A DVD or Blu-ray title is read through plan 27's virtual stream, its chosen sound track (plan 28's stream id). A MIDI
file is plan 29's render, encoded as sound.

### 3.7 Tests

Clips made with libavformat in the test, as plan 28's `FfTests`: each offered type written, read back with its
streams, length and size as asked; a part in time has the expected length within a frame; Cancel leaves no file.

## 4. Open questions

None.

## 5. (not used)
