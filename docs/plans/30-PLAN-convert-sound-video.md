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

The Convert dialog takes sound and video files as well as pictures, with the settings that fit what is selected: the
type to write, a quality, for video a size, a part in time (from, to), and for video "sound only". It writes through
the ffmpeg libraries already shipped (plan 28), in-process and off the window thread: H.264 by OpenH264 or the
graphics card (the setting of plan 28), and sound by encoders in that LGPL build. Names, destination, clashes, the
files' dates, progress, Cancel and presets work as for pictures. A DVD or Blu-ray title and a MIDI file can be
converted as any video or sound file.

## Status

### Built

| Part | What | Reference |
|---|---|---|
### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Formats | the types offered for sound and for video, their encoders and settings | Q1 | 3.2 |
| Pipeline | decode, filter (size, part in time), encode, write a container; on the host, off the window thread | Formats | 3.3 |
| Dialog | the settings shown per selection (pictures, sound, video, a mix) | Q2 | 3.1 |
| Information | tags, date taken and the files' dates carried over | Pipeline | 3.4 |
| Running | progress by time, Cancel, a partly written file removed | Pipeline | 3.5 |
| Discs | a DVD or Blu-ray title as a source | Pipeline | 3.6 |
| MIDI | a MIDI file as a source | plan 29 | 3.6 |
| Tests | per format a short clip made in the test, converted and read back | Pipeline | 3.7 |

## 3. Details

### 3.1 The dialog

Plan 19's dialog, with its list and destination, as is. The "how to convert" part shows what fits the selection:
the picture settings for pictures, the sound settings for sound, the video settings (with their sound settings) for
video. A selection with more than one kind shows each kind's settings in its own group. Whether sound and video get
this dialog or one of their own is question 2.

### 3.2 Formats

What the shipped build has (its configuration, read from `avcodec`'s DLL): AAC (ffmpeg's own), MP3 (`libmp3lame`),
Opus (`libopus`), Vorbis (`libvorbis`), FLAC and WAV (ffmpeg's own); H.264 (`libopenh264`, or `h264_nvenc`,
`h264_qsv`, `h264_amf`), VP9 (`libvpx`), AV1 (`libsvtav1`, `libaom`), HEVC (`libkvazaar`, or the card's). x264 and
x265 are not in it (they are GPL). Containers: MP4, MKV, WebM, and for sound MP3, M4A, OGG/Opus, FLAC, WAV. Which of
these are offered is question 1.

Settings per type: for sound a bit rate or quality and the sample rate (Same or a value); for video a quality (a bit
rate, as OpenH264 has no constant-quality mode [not yet checked]), the size (as plan 19: a long side or a factor,
never larger), the frame rate (Same), deinterlacing (on for interlaced sources, as plan 28's `bwdif`), and the sound
track (which, for a DVD).

### 3.3 The pipeline

The same building blocks as plan 28's transcoded pieces (`Ff.Input`, decoders, the filter graph, `Encoders`), but
writing a whole file through a muxer instead of Fmp4 pieces. A part in time: from the key frame before "from",
frames dropped up to it, stopped at "to". "Sound only": the video stream left out. A file whose streams already fit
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

1. Which types to offer: all of 3.2, or a short list (for example MP4 H.264 + AAC, MP3, FLAC, WAV) with the rest
   later?
2. Sound and video in plan 19's Convert dialog (one dialog for every kind), or a dialog of their own?

## 5. (not used)
