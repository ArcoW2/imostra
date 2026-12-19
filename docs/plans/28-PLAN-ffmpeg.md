# Plan 28: Video read, decoded and encoded by ffmpeg, not by Media Foundation

Status: not started; see Status.

- 2026-12-19: draft.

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
setting asks for it and the card has one, else by OpenH264. They replace every Media Foundation use: the VOB and MPEG-2 transport stream pipeline (read, decode,
deinterlace, encode to H.264 in MP4 pieces), DVD still menus, the frames for thumbnails Imostra makes itself, and the
list of video types Imostra shows. A video the page's player cannot play as it is goes through the same pipeline as a
VOB, so every type ffmpeg reads plays, winds and shows a frame. Imostra's own parts stay where they work: the image
reader, the DVD and Blu-ray programs, the `.mts` repacking of H.264 and the AC-3 decoder.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Libraries | ffmpeg's DLLs fetched, shipped and loaded; the binding | -- | 3.1 |
| Encoder | OpenH264, or the graphics card's encoder by a setting | Libraries | 3.8 |
| Pipeline | VOB, DVD run, MPEG-2 TS and other videos read, decoded, deinterlaced and encoded by ffmpeg into MP4 pieces; winding; the sound chosen | Libraries | 3.2 |
| Every type | A video the page cannot play as it is served through the pipeline (the DV tapes) | Pipeline | 3.3 |
| Frames | `VideoFrame` and `Still` through ffmpeg | Libraries | 3.4 |
| Types | The video types shown from what ffmpeg reads, not from Media Foundation's byte stream handlers | Libraries | 3.5 |
| Media Foundation out | `Mf.cs`, `SoundPick`, the Media Foundation parts of `VobFile`, `VideoFrame`, `Still`, `MediaTypes` removed | Pipeline, Frames, Types | 3.6 |
| Tests | Unit tests and the test copy on the discs and folders of 3.7 | -- | 3.7 |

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
  (filter or swscale: [not yet checked] which keeps the speed of 6.4 in plan 27), non-square pixels made square, then
  encoded to H.264 for the page (3.8). A change of picture type within the stream (the Stardance case)
  is followed, not fatal.
- Sound: the stream the DVD program or the user chose, by its id, so `SoundPick` is not needed; decoded by
  libavcodec, or by Imostra's AC-3 decoder [not yet checked: keep the own decoder or use ffmpeg's], passed on as FLAC as
  now.
- Out: the same `?mts=info|init|piece` protocol and `Fmp4` pieces as now, so `mtsplayer.js` does not change. Winding:
  ffmpeg's seek to the key frame at or before the time.

### 3.3 Every type

- The stream server serves a video as it is when the page's player plays its container and codecs (MP4, WebM, MOV with
  H.264, HEVC [not yet checked], VP9, AV1; `.mts` through plan 22's repacking), else through the pipeline. Which is
  which comes from ffmpeg's probe of the file's start, kept once a session per file.
- `.mod` (and `.tod`, its HD sibling) is a video type; its `.moi` is its companion, as a sidecar is.
- Test folders: `\\Opslag\Arco\Film\DV-tapes` (AVI with DV video), `\\Opslag\Arco\Film\_VanTim` (`.MOD`),
  `\\Opslag\Arco\Film\_Pa Witter\2010-08-18 - 2010-12-22` (`.MPG`), `\\Opslag\Arco\Film\Regulier\2010\2010-01\2010-01-09
  Elise en Ellen schaatsen` (`.MPG`).

### 3.4 Frames

- `VideoFrame`: a frame 4 to 6 seconds in (a shorter video: near its middle) read by ffmpeg, from a file, a stretch of
  an image or a media server's address. Windows' shell thumbnails stay first where Windows has them (Foldex's way).
- `Still`: a DVD still menu's MPEG-2 picture decoded by libavcodec instead of Windows' decoder transform.

### 3.5 Types

- `MediaTypes` lists video extensions from ffmpeg's demuxers instead of the registry's Media Foundation byte stream
  handlers; `src/web/media.js` takes its video list from the host.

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
