# Plan 28: Video read, decoded and encoded by ffmpeg, not by Media Foundation

Status: executed; see Status and As built.

- 2026-12-19: draft.
- 2026-12-19: executed.

Builds on plan 22 (the `.mts` pipeline: `src/Media/Mts`, MP4 pieces fed to the page's player through MSE, the own
AC-3 decoder, FLAC), plan 27 (`src/Media/Dvd`: VOBs, DVDs, MPEG-2 in a transport stream, Blu-ray) and plan 01 3.6,
which leaves ffmpeg to a plan of its own.

## 1. What the plan is about

Imostra reads, decodes and encodes video through Windows' Media Foundation. That is too narrow for what Imostra has to
show, and it fails where it is used:

- The Stardance DVD (`2013 Stardance-Het Regenboog Mysterie.iso`, title 2 through its Voorstelling button) plays
  black: Media Foundation's MPEG reader gives the first GOP (0.36 to 0.84 s), reports a changed picture type where the
  sequence header gains a display extension, and gives no frame after it while it reads on through the file. A seek
  lands back at the start. Setting the output type again does not help.
- The DV tapes in `\\Opslag\Arco\Film\DV-tapes` (AVI, DV video `dvsd`) show their thumbnail (Windows' shell) but do
  not play in the preview or full screen: the page's player (Chromium) plays no AVI. The same holds for every video
  type Chromium does not play (`.avi`, `.wmv`, `.mpg`, `.mpeg`, `.3gp` with some codecs, `.mkv` with some codecs), which
  the page lists as videos (`src/web/media.js`).
- The camcorder files in `\\Opslag\Arco\Film\_VanTim` (`.MOD`, JVC Everio: MPEG-2 in a program stream, as a VOB, with
  a `.MOI` beside each) cannot be shown either, nor the camcorder `.MPG` files in `\\Opslag\Arco\Film\_Pa Witter`
  (`2010-08-18 - 2010-12-22\2010-08-18_14-12-36.MPG`: MPEG-2 in a program stream too).
- DVD sound needs `SoundPick` and still menus need `Still`, both only to work around Media Foundation's MPEG source.

The user's rule: Imostra does not rely on Media Foundation.

## 2. The solution, in brief

ffmpeg's libraries (libavformat, libavcodec, libswscale, libswresample), an LGPL build, are shipped with Imostra and
called in process through FFmpeg.AutoGen. The picture for the page is encoded by the graphics card's encoder when the
setting asks for it and the card has one, else by OpenH264. They replace every Media Foundation use: the VOB and
MPEG-2 transport stream pipeline (read, decode, deinterlace, encode to H.264 in MP4 pieces), DVD still menus, the
frames for thumbnails Imostra makes itself, and the list of video types Imostra shows. A video the page's player cannot play as it is goes through the same pipeline as a
VOB, so every type ffmpeg reads plays, winds and shows a frame. Imostra's own parts stay where they work: the image
reader, the DVD and Blu-ray programs, the `.mts` repacking of H.264 and the AC-3 decoder.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Libraries | ffmpeg's DLLs fetched by hash, shipped and loaded through FFmpeg.AutoGen | 3.1; 6.1 |
| Encoder | OpenH264, or the graphics card's encoder by the setting `videoEncoderCard` | 3.8; 6.2 |
| Pipeline | VOB, DVD run, MPEG-2 TS and other videos read, decoded, deinterlaced and encoded by ffmpeg into MP4 pieces; winding; the DVD's sound by its number | 3.2; 6.3 |
| Every type | A video the page cannot play as it is served through the pipeline (DV tapes, `.MOD`, `.MPG`) | 3.3; 6.4 |
| Frames | `VideoFrame` and `Still` through ffmpeg | 3.4; 6.5 |
| Types | The video types shown from a fixed list of what ffmpeg's build reads | 3.5; 6.6 |
| Media Foundation out | `Mf.cs`, `VobFile.cs`, `SoundPick.cs` removed; `VideoFrame`, `Still`, `MediaTypes` without Media Foundation | 3.6; 6.7 |
| Tests | Unit tests on clips made in the test; the test copy on the discs and folders of 3.7 | 3.7; 6.8 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 Libraries

- Binding: FFmpeg.AutoGen (NuGet), the version made for the ffmpeg branch of the DLLs (8.1.0 for 8.1).
- Build: BtbN's `win64-lgpl-shared` build of the 8.1 branch, from a monthly release (BtbN keeps the last build of each
  month for two years; dailies go after 14 days): `autobuild-2026-11-30-12-45`,
  `ffmpeg-n8.1.3-1018-g945159fc5b-win64-lgpl-shared-8.1.zip`, SHA-256
  `EE25BBE9F737686B2184FF119CADA3F3DB3371E73D9A5839C63FEAEE84537D4E`. It is configured `--enable-version3` (LGPLv3)
  and without x264 and x265; it has OpenH264, NVENC, Quick Sync (libvpl) and AMF, and the decoders the test files need
  (`mpeg2video`, `dvvideo`, `h264`, `ac3`, `mp2`, `pcm_dvd`, `truehd`). Read from the DLL's configure line, not from a
  run.
- Licence: Imostra stays MIT. The DLLs are linked dynamically and ship unchanged with their own licence text
  (`COPYING.LGPLv3`) and a line on where their source is. No GPL part is used.
- Fetched, not checked in (the DLLs together are far over what a repository should hold): `tools/fetch-ffmpeg.ps1`
  downloads the pinned zip, checks its SHA-256 and unpacks the DLLs to `lib/ffmpeg` (ignored by git); the build copies
  them beside `Imostra.exe`. When the pinned release is gone, the pin moves to a newer monthly build of the same branch.
- No codec outside this build is needed. Should one be needed that only a GPL or non-free library has, Imostra gets
  its own, written from the format's specification, as with the AC-3 decoder.
- Started once, off the window thread; when they are missing or do not load, videos the page plays itself still play
  and the others say they cannot be played.

### 3.2 Pipeline

- Input: a file, a stretch of a disc image (`Contained.OpenRead`), a DVD run (`Disc.OpenVirtual`) or a media server's
  address, all as a seekable stream through an own AVIO context, so nothing is copied out.
- Picture: decoded by libavcodec (MPEG-2, DV, H.264, the rest), deinterlaced when the stream says interlaced
  (libavfilter's `bwdif`), non-square pixels made square, then
  encoded to H.264 for the page (3.8). A change of picture type within the stream (the Stardance case)
  is followed, not fatal.
- Sound: the stream the DVD program chose, by its id, so `SoundPick` is not needed; decoded by libavcodec, passed on
  as FLAC as now. Imostra's own AC-3 decoder stays with the `.mts` repacking.
- Out: the same `?mts=info|init|piece` protocol and `Fmp4` pieces as now. Winding:
  ffmpeg's seek to the key frame at or before the time.

### 3.3 Every type

- The page sends a type its player never plays (MPEG program and transport streams, AVI, DV, Windows Media, Flash,
  RealMedia, MXF, 3GP, Ogg video) to the pipeline at once. One it may play (MP4, MOV, MKV, WebM) it gets as it is;
  when the player then fails on it (a codec it lacks), it goes through the pipeline after all. `.mts` and `.m2ts` with
  H.264 keep plan 22's repacking.
- `.mod` (and `.tod`, its HD sibling) is a video type; its `.moi` goes along with it by name.
- Test folders: `\\Opslag\Arco\Film\DV-tapes` (AVI with DV video), `\\Opslag\Arco\Film\_VanTim` (`.MOD`),
  `\\Opslag\Arco\Film\_Pa Witter\2010-08-18 - 2010-12-22` (`.MPG`), `\\Opslag\Arco\Film\Regulier\2010\2010-01\2010-01-09
  Elise en Ellen schaatsen` (`.MPG`).

### 3.4 Frames

- `VideoFrame`: a frame 4 to 6 seconds in (a shorter video: near its middle) read by ffmpeg, from a file, a stretch of
  an image or a media server's address. Windows' shell thumbnails stay first where Windows has them (Foldex's way).
- `Still`: a DVD still menu's MPEG-2 picture decoded by libavcodec instead of Windows' decoder transform.

### 3.5 Types

- `MediaTypes` lists the video containers ffmpeg's build reads, a fixed list, instead of the registry's Media
  Foundation byte stream handlers; `src/web/media.js` takes its video list from the host. Not from ffmpeg's demuxers:
  those name no extension for MPEG program and transport streams and ASF (found by content), and give `.mod` to
  tracker music.

### 3.6 Media Foundation out

- Once 3.2 to 3.5 are built and tested, no Imostra code calls Media Foundation. The page's player (WebView2) decodes
  what it plays itself; whatever Chromium uses below that is not Imostra's.

### 3.7 Tests

- Unit: the pipeline on short cuts made in the test (MPEG-2 PS, MPEG-2 TS, DV in AVI): info, init, a piece with
  frames and sound, a piece after a seek.
- Test copy: the Stardance disc's title 2 plays past 0.84 s and winds; the 1995 to 2000 DVDs, Le Shaddai, the
  Twinkels and Pa Witter Blu-rays play as before; a DV tape from `DV-tapes` and a `.MOD` from `_VanTim` play in the
  preview and full screen.

### 3.8 Encoder

- OpenH264 (`libopenh264`, BSD) by default: H.264 constrained baseline, which the page's player plays.
- A setting, the graphics card's encoder: when on, Imostra tries `h264_nvenc`, `h264_qsv` and `h264_amf` in that
  order once a session and keeps the first that opens; when none opens, OpenH264. Not x264 (GPL), not Windows'
  `h264_mf` (Media Foundation).
- OpenH264 here is built from source into the DLL, so Cisco's patent licence (which covers only Cisco's own binary)
  does not come with it. [not yet checked: whether that matters for Imostra's use.]

## 4. Open questions

None.

## 6. As built

### 6.1 Libraries

- `tools/fetch-ffmpeg.ps1` downloads the pinned zip, checks its SHA-256 and unpacks the six DLLs Imostra uses
  (avcodec, avfilter, avformat, avutil, swresample, swscale; not avdevice) with `LICENSE.txt` to `src/lib/ffmpeg`, and
  writes `SOURCE.txt` (the build, its address, where its source is). `.gitignore` leaves the folder out. The project
  copies the DLLs next to the exe and the two texts to `licenses\ffmpeg`, outside the single file, as libjpeg-turbo's.
- `src/Media/Ff/Ff.cs`: `Ff.Started` loads them once (`ffmpeg.RootPath` the exe's folder,
  `DynamicallyLoadedBindings`), quiet logging; false when they do not load. `Input` opens a .NET stream through an own
  AVIO context (read and seek callbacks kept alive by fields), or an address by libavformat itself. The probe goes by
  content only (no file name), so a `.MOD` is not taken for tracker music.
- `AllowUnsafeBlocks` on in the app and the test project (FFmpeg.AutoGen is pointers).

### 6.2 Encoder

- `src/Media/Ff/Encoders.cs`. OpenH264 with `profile=constrained_baseline`, `rc_mode=bitrate`; the card's encoders with
  `bf=0`, NV12 in. Time base 90 kHz, no B frames, GOP 1000 frames [chosen, not measured]; the bit rate 4 Mbit/s at
  720x576 and as much per pixel above it [chosen, not measured], as before.
- The setting `videoEncoderCard` (Media > Full screen, "Graphics card encodes videos", default off), read once a
  session. On the test PC (an RTX 4050 laptop with Intel UHD graphics) `h264_nvenc` did not open and `h264_qsv` did
  [not yet checked: why NVENC does not open there].

### 6.3 Pipeline

- `src/Media/Ff/Transcoded.cs` replaces `VobFile`. A session holds the input, both decoders, the filter graph
  (`bwdif=mode=send_frame:deint=interlaced`, `scale` to square pixels, `setsar=1`, the encoder's pixel format) and the
  sound read so far. The graph is made again when the picture's size, format or shape changes in the stream (the
  Stardance case); the size as encoded stays that of the first picture.
- A piece reads on from where the last stopped (the frame that ended it kept); one asked elsewhere seeks to the key
  frame at or before it, and again earlier (10 s, then twice that) when the seek lands past it, as before. After a seek,
  frames before the first key frame are dropped. While the sound catches up with the piece's end, picture packets are
  held (at most 2000 [chosen, not measured]) for the next piece.
- Each piece has an encoder of its own, so it starts on a key frame. At most two sessions are open at a time [chosen,
  not measured]; the oldest is closed when a third opens.
- The DVD's sound: a segment's sound number picks the stream with that id (AC-3 0x80+n, DTS 0x88+n, LPCM 0xA0+n, MPEG
  0x1C0+n); else libavformat's choice. The sound is resampled to 16-bit interleaved (at most 8 channels, else 2) and
  made FLAC as before.
- Measured with a probe test on the share (OpenH264, this PC): a 10 s piece took 1.3 to 1.8 s to make for `MOV004.MOD`,
  `Elise1 02.avi` and both `.MPG` files; opening took 0.1 to 3.9 s.

### 6.4 Every type

- `StreamServer`: `.mts` and `.m2ts` with H.264 go to `MtsFile` as before; everything else asked with `?mts=` goes to
  `Transcoded` (a DVD's title or segment through `Disc.OpenVirtual`, a file in a disc image in place, a media
  server's item by its address).
- The page (`mtsplayer.js`): the types its player never plays go through Media Source at once; another one does when
  the player fails on it with a decode or not-supported error.
- The host gives every video kind a stream link: `MediaServer.FileUrl` (full screen) and `OwnPreview.KindOf` (the
  preview pane, a frame file, marked `// Imostra:`) took only the types the browser plays.
- `.moi`: the frame's rename already takes files of the same name along. Copy and delete were not checked.

### 6.5 Frames

- `src/Media/Ff/Pictures.cs`: `Frame` (VideoFrame's frame 4 to 6 s in, as before, its pixels made square, sized by
  swscale) and `Mpeg2` (a still menu's elementary stream through libavcodec's parser and decoder, as JPEG).
  `VideoFrame` and `Still` call them; their Media Foundation code is gone.

### 6.6 Types

- `MediaTypes.VideoContainers`: the old Media Foundation list's video types plus `.qt`, `.mpe`, `.m2v`, `.dv`, `.dif`,
  `.flv`, `.ogv`, `.mxf`, `.rm`, `.rmvb` and the like.

### 6.7 Media Foundation out

- No code in `src` or `tests` calls `mfplat` or `mfreadwrite` any more. Comments that named Media Foundation as the
  reason for a part were brought up to date.

### 6.8 Tests

- `FfTests`: clips made in the test by libavformat (MPEG-2 with MP2 in a program stream, MPEG-2 with AC-3 in a
  transport stream, DV with PCM in AVI; 12 s at 25 frames a second): info, two pieces with picture and sound, the
  next piece from 10 s, a piece after a seek about as large as the same piece read on; a thumbnail of DV with pixels
  of 16:15 is 192x144; a still's MPEG-2 picture is a 720x576 JPEG; the card's encoder makes a piece when one opens;
  the video types hold the camcorders' and tapes'. 7 of 7 passed. The test of `SoundPick` went with it.
- The settings row's hint first held an unescaped `'`; `ThemeFileTests` (the rows parsed) caught it.
- Full run, last: 582 of 584 passed; the two that failed (`BurstTests.TheBurstsOfAFolderFromItsFiles`,
  `SidecarTests.EveryFieldGoesToTheSidecarAndComesBackTheRawUntouched`) pass with their classes alone, as the ones that
  failed now and then before this plan (a run before had `MediaStoreTests` fail the same way).
- Test copy (the app built to a scratch folder, driven through its page):
  - Full screen: `MOV004.MOD` (1024x576, 34 s), `Elise1 01.avi` (768x576, 25 s, sound decoded), both `.MPG` files
    (1024x576; the 13 s one to its end): frames rising, no error.
  - Preview pane: `MOV004.MOD` and `Elise1 01.avi` show their first frame, size and length.
  - Stardance: the opening title plays, the still menu shows (decoded by ffmpeg), Voorstelling plays its picture past
    20 s, and winds to 600 s and back to 60 s.
  - As before: the 1997 DVD (its menu of 8 buttons, button 4 plays), Le Shaddai (VOBs without IFOs), the Pa Witter
    Blu-ray (menu, then the film), the Twinkels Blu-ray, and `00023.MTS` (to its end, 27 s). Not run again: the other
    DVDs of 1995 to 2000 and Loosduinen.
