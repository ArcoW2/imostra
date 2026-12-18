# Plan 22: A media server's pictures, videos and music shown and played; local music too

Status: executed; see Status and As built.

- 2026-12-15: draft.
- 2026-12-15: partly executed: a media server's items shown, with thumbnails of its pictures; preview and full screen
  from the server through the stream server; music, of a server and on disk; the setting mediaServers.
- 2026-12-15: partly executed: `.mts` and `.m2ts` repacked while they play, of a server and on disk, wound both ways;
  LPCM sound passed on as FLAC.
- 2026-12-15: partly executed: Imostra's own AC-3 decoder.
- 2026-12-18: partly executed: what changes a file greyed out for a server's items; Copy and Paste fetch them as
  files; Convert reads them; the path shows a server's folder by name.
- 2026-12-18: partly executed: items described later; requests capped; thumbnails and details kept in the central
  store; bursts of a server's pictures.
- 2026-12-18: executed.

Builds on the shell listing (`src/Frame/Shell/ShellListing.cs`), the pane's filter (`src/web/media.js`
`ListView.prototype.passes`), the own preview (`src/web/frame/previewpane.js`), full screen (`src/Media/MediaServer.cs`,
`src/web/fullscreen.js`), the stream server and the control line of plan 21 (`src/Media/StreamServer.cs`,
`src/web/videoline.js`).

## 1. What the plan is about

A media server (DLNA, e.g. the Synology "Opslag" under This PC) shows its folders in Imostra, but none of its files:
the pane passes only names with a picture or video extension, and a media server's names have none
(`IMG_20250211_124617`, not `IMG_20250211_124617.jpg`). Its files cannot be shown, previewed or played either: they
are no files on disk but shell items with a `dlna-playsingle://` address. Music is not handled at all, neither on a
media server nor on disk: Imostra knows no audio.

## 2. The solution, in brief

Under a media server the pane shows every item the server lists. The host asks the server itself (UPnP
ContentDirectory Browse) what each item is and where it serves it; the server is found on the network (SSDP), and a
setting names servers the search does not find. Pictures, videos and music then show, preview and play from that
address, passed on by Imostra's own stream server (a page may not load http from another machine); the server serves
ranges, so a video or song can be wound. Music, of a media server and on disk, plays in the preview and full screen
with the control line, without the picture parts. An `.mts` video, which WebView2 cannot play, is repacked by
Imostra itself while it plays: its picture is copied unchanged from MPEG-TS into MP4 pieces, which the page feeds to
its player (Media Source); winding either way asks for the pieces from that moment on. Its sound, AC-3 or LPCM, is
decoded by Imostra's own AC-3 decoder (none of Windows) or taken as it is (LPCM), and passed on as FLAC, which the
page's player decodes itself.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| All items shown | Under a media server the pane passes every item; kind, extension and type from the server | 3.1; 6.1 |
| Server address | The host finds the server (SSDP) and asks it for a folder's items (Browse) | 3.2; 6.1 |
| Server setting | The setting mediaServers names servers by their description address | 3.2; 6.1 |
| Thumbnails | A server picture's thumbnail, made from the picture | 3.3; 6.1 |
| Preview and full screen | Pictures and videos shown and played from the server, through the stream server | 3.4; 6.1 |
| Music | Audio played in the preview and full screen, the control line without picture parts | 3.5; 6.1 |
| Local music | Audio files on disk shown in the pane and played as music | 3.5; 6.1 |
| MTS played | An `.mts`/`.m2ts` video, of a server or on disk, repacked into MP4 pieces while it plays; winds both ways | 3.6; 6.2 |
| MTS sound | AC-3 decoded by Imostra's own decoder, LPCM taken as it is; both passed on as FLAC | 3.6; 6.2; 6.3 |
| Actions kept off | What changes a file (rotate, flip, date taken, rename, cut, delete, paste into it) greyed out for a server's items | 3.4; 6.4 |
| Copied to disk | Copy and Paste: Windows fetches a server's items as files, in Imostra and in Explorer | 3.4; 6.4 |
| Convert from a server | Convert reads a server's picture (fetched first) and writes it to a folder on disk | 3.4; 6.4 |
| Path by name | The path shows a server's folder by its folders' names, a server icon before it | 3.4; 6.4 |
| Described later | Items the server did not describe while listed asked for again, the pane told | 3.1; 6.5 |
| Requests capped | At most two requests to one server machine at a time (setting) | 3.1; 6.5 |
| Kept thumbnails and details | One fetch per picture: thumbnails and details, kept in the central store | 3.3; 6.5 |
| Server bursts | Bursts of a server's pictures from their details, the server's date until then | 3.3; 6.5 |
| Video thumbnails | A server video's thumbnail: its frame 4 to 6 seconds in (a shorter one: near its middle) | 3.3; 6.6 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 All items shown

- What a media server is: a location under This PC or Network whose path holds `\uuid:` (`ShellListing.Remote`). Its
  items are no file system items, and their shell parsing name is a `dlna-playsingle://` address.
- For such an item the host sets `server` on the listing's entry, and from the server's answer (3.2) `mediaKind`
  (`image`, `video`, `audio`, from the MIME type, else the extension), `ext`, `mime`, `size`, and for music `album`,
  `artist`, `track`. The shell has the extension and type too (System.FileExtension, System.MIMEType), but not the
  address the server serves an item at, so the server is asked anyway, once per listing.
- The pane's filter passes every item with `server`, whatever it is. The page takes an entry's kind from `mediaKind`
  when its name has no extension (`itemKind`, media.js), for the video mark and full screen.
- No RAW pairs or sidecars under a media server: the server gives one item per file. Its pictures are grouped by the
  pane's grouping set as files of their kind (their title and the server's extension), so a Same burst grouping
  stacks their bursts (3.3).
- The server is not always found or does not always answer while a folder is listed (seen when Imostra started on
  a server's folder). The items it did not describe are asked for again after the listing, a few times after a wait
  (2, 5, 15 and 30 seconds [chosen, not measured]), the server looked for anew; each one described is told to the
  pane, which shows it with its thumbnail, preview and full screen. No Refresh is needed.
- At most two requests go to one server machine at a time (setting `mediaServerRequests`, 1 to 8) [chosen, not
  measured]: listings, thumbnails, details and fetched copies wait their turn, so a large folder does not flood the
  server. What plays (preview, full screen) is not held back.

### 3.2 Server address

- The shell's System.ItemUrl is `dlna-playsingle://uuid:<device>?sid=...ContentDirectory&iid=<object id>`: no
  address a browser can load. The folder's container id is the last part of its shell path
  (`...\uuid:<device>\32\32$11976`: `32$11976`).
- The device's description address comes from SSDP (M-SEARCH for `uuid:<device>`): for Opslag
  `http://192.168.178.44:50001/desc/device.xml`, its ContentDirectory control at `/ContentDirectory/control`.
- Browse with BrowseDirectChildren for the container, in pages of 500 [chosen, not measured], gives each item's `res`
  element: for `32$@167723` `http://192.168.178.44:50002/p/NDLNA/167723.jpg`, protocolInfo `http-get:*:image/jpeg:*`,
  with size and resolution. Its object id is the shell's `iid`.
- Checked with curl: a plain GET gives 200 and the whole file (2714165 bytes); a GET with `Range: bytes=0-99` gives
  206 Partial Content. So a player can wind.
- The setting `mediaServers` (settings.json, and Media > Files > Media servers in the settings dialog) names servers
  by their description address, several with "; " between, for a server SSDP does not find (another subnet,
  multicast blocked). SSDP is asked first; the named descriptions are read when it gives none for the device, and the
  one whose `UDN` is the device's is used.
- The device's control address is found once per device and kept; one not found is asked again after a minute
  [chosen, not measured], or at once when a listing's undescribed items are asked for again (3.1). An item's address
  is kept by its listing id. All of it on the listing's thread, never the
  window's (Nothing waits on the disk).
- Browsing the server directly could replace the shell listing too (By Artist took 85570 ms through the shell);
  whether that is faster is `[not yet checked]`.

### 3.3 Thumbnails

- Opslag gives one `res` per item and no `upnp:albumArtURI` (seen in Browse answers for a photo, a video and a song).
  A picture's thumbnail is therefore made from the picture itself: fetched, turned upright by its EXIF orientation,
  made small. Opslag serves only the whole picture (about 7 MB from a camera), so one fetch makes all of it at once:
  the thumbnail at each size and the picture's own details (date taken with its fraction, camera, size).
- They are kept in the central media store under the item's lasting key (`dlna:<device>/<object id>`; the listing's
  ids last only while Imostra runs), with the server's size as its stamp, so the next session shows them without
  fetching. A fetch that fails is tried again once; nothing is kept for it, so it is asked again later.
- Bursts are told from those details, as for files on disk. While a picture's details are not read yet, what the
  server says stands in: its date (to the second, no fraction) and its size, no camera, so all count as of one
  camera; the Same burst line's rule decides (plan 26 3.2). A server's pictures behind a stack's face are hidden as
  other files are. The pane asks for its bursts again when its
  thumbnails have come in.
- A video's thumbnail: the server gives none, so it is made from a frame of the video, read from the server's address
  by Media Foundation (only the ranges it needs, in the server's turn): the frame 5 seconds in, or the middle one of
  a shorter video. Any frame within a fifth of that either way will do (4 to 6 seconds), as the key frames decide
  where a seek lands; one that lands past it is set earlier. Kept as a picture's are; its details are what the server
  says. A video on disk Windows has no thumbnail for gets its frame the same way.

### 3.4 Preview and full screen

- The preview and full screen get the server's item through the stream server of plan 21: its link passes each
  request on to the server, the player's range included. The server's own address cannot be used: Imostra's pages are
  https, and Chromium does not load http from another machine in them (mixed content; localhost is allowed).
- The preview takes an id `pidl:n` (what the shell gives a media server's item) to the host, which knows its address;
  the preview's title is the item's title from the server, and full screen names it by that title too.
- Opslag's home videos are MPEG-TS (`.mts`, `video/mpeg`), which WebView2 does not play; 3.6 makes them playable.
- A server's item is read only: a media server lets programs browse and stream, not write. So what changes a file
  is greyed out for its items: rotate, flip, correct orientation, date taken, rename, cut, delete; Paste into a
  server's folder too. Edit info leaves them out (it counts them as others).
- Copy works: the shell's own items go on the clipboard (as a drag gives them), and a paste fetches them as files:
  Explorer does that itself, Imostra's Paste reads the items' ID lists and copies them with Windows' copy, its
  progress included. Checked first with the shell: `CopyHere` of `IMG_20250211_124617` gave
  `IMG_20250211_124617.jpg`, the whole file (2714165 bytes). No Download action of its own.
- Convert works, but not to the same place: the picture is fetched to a file in Imostra's temporary folder and read
  from there; a row with To Same folder, or a folder under its own, is skipped ("on a media server: choose a folder on
  disk under Folder"). Its name tokens use what the pane knows; the shell's values are not read for it (that asks the
  server per item).
- The path shows a server's folder by name, from the server down: `Opslag\Photo\<folder>`, with a server icon (hint
  "Media server") before the path box, outside its text; in the path as buttons the icon is on the server's button.
  The names come from the shell after the listing (a name may ask the server), kept for the session. The shell does
  not always name the server itself at once: asked again a few times while a name is lacking, not kept until given.

### 3.5 Music

- Music of a media server and audio files on disk are both music to Imostra: the host's types (`MediaTypes`) get a
  kind `audio` with the sounds the page plays (OwnPreview's: `.mp3`, `.wav`, `.ogg`, `.oga`, `.opus`, `.m4a`,
  `.aac`, `.flac`, `.weba`), so the pane shows them in any folder.
- A local audio file plays through the stream server, as a local video does; one of a media server through the
  stream server's relay (3.4).
- Music plays in the preview in an `<audio>` element, in full screen in its `<video>`, both with the control line:
  play, back and forward 5 s (also while paused: music has no frames), position, time, speed, sound. Turning,
  mirroring and the picture menu are left out; the line stays shown.

### 3.6 MTS played

- What is in them: Opslag's `.mts` (AVCHD, 192-byte packets) holds H.264 video (stream type 0x1b), AC-3 sound (0x81)
  and PGS subtitles (0x90); read from the program table of `2026.MTS`.
- What WebView2 takes (asked in the test copy): MP4 with H.264 through Media Source, and as sound AAC, Opus, FLAC,
  AC-3 and E-AC-3; no PCM in any form (`ipcm`, `lpcm`, `pcm`, WAV). MPEG-TS through Media Source only with H.264: with
  AC-3 it is refused. So the picture only needs another container, not another codec.
- Picture: the host reads the MPEG-TS packets (188 or 192 bytes) and puts the H.264 frames (length-prefixed, the
  SPS/PPS in the header) as they are into fragmented MP4: a header (`moov`) and pieces (`moof`+`mdat`), each starting
  on a key frame. Subtitles are left out. Tried with a script on `2026.MTS`: Media Source took the result, picture
  1920x1080 decoded, no frames dropped.
- Sound, AC-3: WebView2 decodes AC-3 only through Windows' Dolby decoder, which some Windows lacks (N editions without
  the Media Feature Pack; other devices). So Imostra decodes AC-3 itself, always, and does not depend on Windows for
  it. No decoder to take fits: liba52 (ac3dec) is GPL-2.0, and Imostra is MIT; Cavern (C#) has its own licence, which
  forbids selling it; ac3.js (MIT, JavaScript) was last changed in 2018 and its README lists downmixing as partial.
  So the decoder is Imostra's own C#, written from the AC-3 standard (ATSC A/52, public), with ac3.js as a reference:
  frames, exponents, bit allocation, mantissas, coupling, rematrixing, the transform (512 and 256), the window, all
  channels (up to 5.1). Its size and speed are `[not yet calculated]`.
- Sound, LPCM: AVCHD's LPCM (stream type 0x80, HDMV) carries a 4-byte header per PES packet (channels, rate, bits)
  and big-endian samples (16, 20 or 24 bits); taken as it is, channels put in FLAC's order.
- Passing on: the decoded or taken samples go into the MP4 pieces as FLAC, with uncompressed (verbatim) subframes: a
  frame header, the samples, two checksums; nothing to compress. Tried with a script: a tone in FLAC frames of 1536
  samples in fragmented MP4 played through Media Source (`audio/mp4; codecs="flac"`), decoded by the page's player
  itself; `video/mp4; codecs="avc1.640028,flac"` is taken too. FLAC is lossless, so nothing is lost after the
  decoding; it is larger than AC-3 (stereo 48 kHz 16 bit: 1536000 bit/s), which matters only on the relay, from the
  server over the network it stays AC-3.
- Winding: the page's player is a Media Source. The host's stream server gives the header, the length (from the
  first and last time stamp in the file), and the pieces from a given time on. A time is found in the file by
  halving: read the time stamp at a byte position, a range request for a server's item, until the key frame at or
  before the time is found. Winding back or ahead outside what is loaded drops the request in flight and asks for
  the pieces from the new time. What lies far from the playing position is removed from the player, so a long video
  does not fill its memory. Piece length 10 s [chosen, not measured].
- Where: the host part in Imostra's own code (`src/Media`); the page part in `src/web`, used by the preview and full
  screen (frame files, marked Imostra) for an item of kind video with extension `.mts` or `.m2ts`. The control line
  works as for any video: it drives the same `<video>`.
- Not chosen:
  - Windows making a whole MP4 first (`MediaTranscoder`): works (`2023.MTS`, 61 s: fetched in 1311 ms, made in 2478
    ms), but waits before the first frame, encodes the picture again, and needs another target framework.
  - Media Foundation directly: depends on Windows' Dolby decoder, which is the thing some devices lack.
  - AC-3 copied as it is to the page: plays only where Windows has the Dolby decoder (as above).
  - CSVideoPlayer (MicronCode) and the like: a native video window, not a page element, so the control line does not
    work on it; FFmpeg DLLs to ship; a paid license for commercial use.

### 3.7 Tests

- Unit: an item's and a container's address read; a folder's shell path to its container; a Browse answer read into
  addresses, kinds and music details (containers and other types left out); a device description read; the kind from
  the type, else the extension.
- In the test copy via CDP: Photo > a folder shows its pictures with thumbnails; preview and full screen show one;
  Music > a song plays in the preview and winds.
- In the test copy: a local folder with `.wav` files shows them; one plays in the preview and full screen.
- Unit: a small MPEG-TS made in the test (192-byte packets, H.264 and AC-3) repacked: header boxes and sample
  entries, pieces starting on key frames, time stamps kept; a time found by halving.
- Unit: the AC-3 decoder against a reference: AC-3 frames (stereo and 5.1) decoded by Windows' Dolby decoder on this
  PC, kept as test data, and Imostra's decoder within a small difference [chosen, not measured]. LPCM: a PES packet
  of 16 and of 24 bits taken into the right samples and channel order. FLAC: a frame's header and checksums as the
  FLAC format says.
- In the test copy: an `.mts` of Opslag plays in the preview and full screen, with sound; winding ahead past what is
  loaded and back again plays from there; an `.mts` on disk plays too; the sound comes from Imostra's decoder, not
  Windows'.

## 4. Open questions

None.

## 6. As built

### 6.1 Items, addresses, preview, full screen, music (2026-12-15)

- Host: `src/Media/MediaServers.cs` (SSDP, the setting, Browse, the items kept by id, a picture's thumbnail);
  `ShellListing.ListShell` calls `MediaServers.Describe` for each item that is no file system item (marked Imostra).
  `StreamServer.Relay` passes a server's item on. `MediaTypes.Kind.Audio`; `MediaServer.FileUrl` gives music the
  stream server's link. The preview (`MainForm` "preview") answers a server item at once from the kept address;
  `FullScreenForm.Open` gives its items the relay link.
- Page: `media.js` `itemKind`, `screenKind`; the filter passes `server` items. `app.js` `PreviewView.show` lets a
  `pidl:` id through, `showOwn` takes the server's title (marked Imostra). `previewpane.js` gives music the control
  line; `videoline.js` option `audio`; `fullscreen.js` `played` (a video or music).
- Two tests of the old rule (`.mp3` is no media) now say the new one (Audio).
- Tests: full suite 478 passed (with the 5 new MediaServersTests).
- Test copy against Opslag via CDP:
  - Photo > "2024-02-11 ...": 5 items, kind image; thumbnails 192x86, two of them 86x192 (portrait, turned upright).
  - Preview of one: an `<img>` from `http://localhost:<port>/<token>/1/167724.jpg`, 1800x4000. Full screen: the same.
  - Music > By Album > an album: 1 song, kind audio, mp3. The preview plays it (currentTime 2.3 s after 2.5 s), the
    control line shown with 7 buttons; set to 150 s it went on from 152.4 s (the relay passes ranges).
  - `C:\Windows\Media`: 81 `.wav` files shown; tada.wav plays in the preview and in full screen (from the stream
    server), with the control line.
- Not tested live: a server found only through `mediaServers` (SSDP always answered here); a server video that plays
  (Opslag's are `.mts`).

### 6.2 MTS played (2026-12-15)

- Host: `src/Media/Mts/` holds `MpegTs.cs` (packets, PAT/PMT, PES, H.264 units, the SPS read for the picture size),
  `Fmp4.cs` (header and pieces), `Flac.cs` (verbatim frames), `Lpcm.cs`, `Ac3Decoder.cs` and `MtsFile.cs` (a file
  opened once and kept; info, header and a piece from a time on). `StreamServer.Serve` hands a request with
  `?mts=info|init|piece&at=<ticks>` to it; a piece's answer names the time of the next one (`X-Next`, or `end`).
  `.mts` and `.m2ts` are videos (`MediaServer.BrowserTypes`, `OwnPreview.Videos`, marked Imostra).
- Page: `src/web/mtsplayer.js` `playSource`, used by the preview (`previewpane.js`, marked Imostra) and full screen.
- What differs from 3.6:
  - Key frames: AVCHD has an IDR only at the start of a file; later key frames are I frames (with a recovery point),
    one about every 0.48 s in `2023.MTS`. A frame whose first slice is an I slice counts as key.
  - Each piece stands on its own: it starts on a key frame, the B frames before that key in display order (open GOP)
    are left out, and only its first frame is marked key. Pieces 10 s [chosen, not measured] from key to key.
  - Parameter sets stay in the frames as well as in the header: a camera of 2012 (AVCHD 1440x1080) uses five PPS
    by id, and with only the first one its second I frame failed to decode. Its pixels are 4:3 (the SPS's VUI): the
    header carries that as `pasp`, and the page is given the shown width, 1920.
  - Winding opens a new Media Source from the new time. Winding within one Media Source, even with what was loaded
    removed first, made Chromium's software H.264 decoder fail (decode error, "Failed to send video packet") on
    1080i; a fresh Media Source per wind plays.
- Tests:
  - Unit (`tests/Imostra.Tests/MtsTests.cs`): FLAC's CRC-8 and CRC-16 check values; a FLAC frame's header and
    verbatim samples; LPCM of 16 and 24 bits and 5.1 in FLAC's channel order; a made-up MPEG-TS (192-byte packets,
    H.264 with an I frame every 12, LPCM sound) read into pieces: picture
    size, codecs, length, pieces from key frame to key frame, the next time, a time in the middle found by halving,
    the last piece. 4 passed.
  - Test copy via CDP, Opslag's `2023.MTS` (61 s) in the preview: plays; wound to 9 (over the piece edge at 10.24),
    50, back to 5, and 58 to the end: each plays on, no player error; frames dropped once 1 of 48. Eight single
    winds (5, 0.6, 9.3, 9, 30, 4.9, 20.5, 60) each play.
  - The same run on `2023.MTS` on disk, in the preview and in full screen: plays and winds, no error.
  - LPCM: `2026.MTS` with its AC-3 replaced by an LPCM tone (made by a script): plays, the page's player decodes the
    FLAC (523472 bytes of sound in 2.5 s), wound back plays on.
  - Sound in two pieces in a row joins without a gap (piece 0 ends at 10.248 s, piece 1 starts there).

### 6.3 AC-3 decoder (2026-12-15)

- `src/Media/Mts/Ac3Decoder.cs`, written from ATSC A/52; the tables (latab, hth, baptab, band sizes) from ac3.js
  (MIT notice in the file header), with two latab entries of ac3.js corrected (208 and 209 are 1): with them wrong,
  some frames of the camera's files failed to decode.
- Built: headers and CRCs, exponents, bit allocation with delta bit allocation, all mantissas with dither, coupling
  with phase flags, rematrixing, block switching (512 and 2x256), the window, LFE. Not built: E-AC-3 (`bsid` above 8
  gives no samples), dialogue normalization, downmixing, dynamic range (`dynrng`, `compr`): the full range is passed
  on. With LFE every layout gives 6 channels, L R C LFE Ls Rs (FLAC's order).
- Differs from Windows' Dolby decoder: Windows applies `compr`; the camera's files carry E2, so Windows plays them
  0.18 dB softer than Imostra.
- Tests (`tests/Imostra.Tests/Ac3DecoderTests.cs`, data in `tests/Imostra.Tests/ac3/`): frames of `2026.MTS` (stereo),
  5.1 frames and coupled stereo frames, each against Windows' decoder's output. The 5.1 and coupling frames come from
  a test encoder (`tools/ac3-reference/`; Windows' Dolby encoder makes mono and stereo only). Max difference 1
  sample value for 5.1 and coupling; the camera's frames differ by the dither (random in both) and the `compr` gain.
  Not compared with Windows: coupling with dither; layouts 1/0, 1+1, 3/0, 2/1, 3/1, 2/2; 44.1 and 32 kHz.
- Speed (`tools/ac3-reference` `speed`, Release, one thread): stereo 1.99 ms per second of sound (`2023.MTS`), 5.1 at
  448 kbps 4.8 ms per second.

### 6.4 Read only, copied, converted, the path by name (2026-12-18)

- Greyed out: frame `actions.js` (marked Imostra) `anyOnServer` / `allOnServer` from the entries' `server`: Delete,
  Delete from disk, Delete permanently off; Copy on for items all of a server. `datechange.js`: Date taken off (a
  paged pane enabled it whatever was selected). Rotate, flip, rename, cut, copy path, paste, Edit info were off
  already (they go by a path on disk or a name with an extension).
- Copy and Paste: frame `ShellClipboard.cs` (marked Imostra): `Put` gives items that are tokens (`Native.IsToken`) the
  shell's data object (`ShellDrag.DataObject`, made internal) with Preferred DropEffect copy, through
  `OleSetClipboard`; cut refused. `Take` reads "Shell IDList Array" (`CidaOffsets`, `ILCombine`,
  `Native.IdOfIdList`) when there is no file list, always as a copy; the paste then runs through `FileOps` as any copy.
- Convert: `convert.js` `convertName` (the server's `ext` added), a server row without a full folder skipped, no
  values read for it. `MediaServers.LocalCopy` fetches an item to `%TEMP%\Imostra\server` once per session;
  `ConvertOps.Go` and `Preview` read that file, the results still name the item.
- Path: `MediaServers.Trail` (names by location, kept); `MainForm` posts `locationTrail` after a media server folder's
  listing (marked Imostra); `media.js` `locationTrailCame` keeps it and hands it from the pane's page to the
  window's, and names a pane's head the shell left as an id; frame `bars.js` (marked Imostra) `LocationTrails` in
  `shownLocation` and `pathSegments`, `serverMark` (an inline SVG, hint "Media server") before the path box and on
  the server's segment; frame `app.css` `.bar-server`.
- Tests: `MediaServersTests.AShellIdListArrayGivesItsOffsets`. Full suite 535 passed.
- Test copy against Opslag via CDP, folder "2024-02-11 ...":
  - All selected: Copy on; Cut, Delete (all three), Rename, Rotate left, Flip horizontal, Correct orientation, Paste,
    Copy path off; Date taken off after the fix; Convert on.
  - Copy, then Paste in a folder on disk: the folder's 5 pictures written as `.jpg`, each at the server's size.
  - Convert to PNG: with Folder Same the row is skipped with its reason; with a folder on disk
    `IMG_20250211_124617.png` written.
  - The path box: `Opslag\Photo\2024-02-11 verjaardag Ellen bij eetcafe West, Utrecht`, the server icon before it
    (hint "Media server"). In one run the shell gave the server's own name only on a later ask; the retry covers it.
- Not tested: pasting in Explorer and dragging to Explorer (Imostra may not drive the desktop).
- Seen, not of this part: in one run the pictures of that folder showed no thumbnails (the host gave none); later
  runs showed them. The cause is in 6.5.

### 6.5 Described later, requests capped, kept details, bursts (2026-12-18)

- Found first: on a start with a server's folder restored, its items came without kind and size (the server's
  Browse gave nothing for that listing), so no thumbnail, preview or full screen until the folder was listed again;
  a Refresh within the minute a device not found is kept gave nothing either. And each thumbnail fetched the whole
  picture, many at once; those that failed were kept as having none.
- `MediaServers`: `undescribed` and `Redescribe` (a device not found looked for anew); `Fill`. `MainForm` (marked
  Imostra) asks again after the listing and posts `serverDescribed`; `media.js` merges it into the pane's items.
- `Gated` with a `SemaphoreSlim` per server host (`mediaServerRequests`, default 2) around Browse, the description,
  each picture's fetch and `LocalCopy`.
- `Details`: one fetch (in the server's turn, tried twice), decoded in `Reading.Decode`: `Made` gives the thumbnails
  at every size and `Exif` (DateTimeOriginal, SubSecTimeOriginal, Make, Model, size). `ParseBrowse` keeps `dc:date`
  and `resolution`; `ServerDetails` makes them the stand-in. `Library.ServerThumb`, `ServerRead` (one fetch however
  many ask), `ServerProps` (in `Props`); `MediaStore.KeyOf` keeps a `dlna:` key as it is.
- Page: `mediaPairs` takes a server item as its title plus its extension; `events.thumbs` asks the bursts again once
  the thumbnails stop coming; full screen names a server item by its title (`screenItem`, `fullscreen.js`,
  `fullscreenzoom.js`).
- Tests: `MediaServersTests.WhatTheServerSaysStandsInForAPicturesDetails`, `APicturesOwnDetailsComeFromItsExif`,
  `AServerItemsKeyIsKeptAsItIs`, the Browse test with date and resolution. Full suite 538 passed.
- Test copy against Opslag:
  - Started with "2025-02-24 Weekend weg ..." restored: its 3 pictures described, thumbnails shown.
  - Their details: Panasonic DMC-LX15, taken 08:54:20.714, 08:54:22.834 and 08:54:24.955, 5472 x 3648. With the
    burst setting of 0.2 seconds they are no burst (about 2.1 seconds apart).
  - The keys `dlna:uuid:001132e0-.../32$@167811` to `...167813` in the central store; after a restart the thumbnails
    came from it.
  - "2025-02-23 Weekend weg ...": 61 items, thumbnails 9 after 10 s, 36 after 30 s, all 61 after 60 s, none empty.
- Not tested live: the asking again of undescribed items (the server answered in every run since); a fetch failing.
- Test copy via CDP, `2023.MTS` from Opslag and on disk in the preview: the sound measured through Web Audio (output
  at gain 0) has a level (RMS 0.02 to 0.08 over 6 s, and after winding to 40 s); the player decodes it as FLAC.
- Full suite: 486 passed, 1 failed: `SidecarTests.EveryFieldGoesToTheSidecarAndComesBackTheRawUntouched`, which
  passed twice on its own; not touched by this plan.

### 6.6 Video thumbnails (2026-12-18)

- `VideoFrame`: `Make(Uri, size)` beside `Make(path, size)`, both through `Frame`; Media Foundation started in full
  (not lite), as its network source needs sockets. `At(length)`: 5 seconds, or half a shorter length; a frame within
  a fifth of it is taken (asked for: "somewhere between 4 and 6 seconds is good"). A seek that lands past it is set
  1, 2 and 4 seconds earlier and read forward.
- Seen: on Opslag's `.MTS` the seek landed 0.7 seconds past (5.73 s for 5 s; 5.22 s for the middle, 4.46 s, of a
  9 second clip); both within the window, so taken as they came.
- `MediaServers.Details` for a video: `VideoDetails`, the frame in the server's turn (`Gated`, tried twice), the
  thumbnails at each size by `Small`, the details `ServerDetails`. `Library.ServerThumb` keeps them as a picture's.
- A disk video Windows has no thumbnail for (plan 23 3.3) now gets the same frame, no longer a tenth in (at most 2 s).
- Tests: `MediaServersTests.AVideosFrameIsFiveSecondsInOrItsMiddle`. A probe, not kept, read frames of Opslag's
  `2022.MTS` (23 s; 0.7 to 1.1 s) and `2025.MTS` (9 s; about 4 s) over http and of `2025.MTS` on disk (0.3 s).
  Full suite: 542 of 543 passed; `SidecarTests.EveryFieldGoesToTheSidecarAndComesBackTheRawUntouched` failed and
  passed alone.
- Test copy: Opslag's "Video\2021-07-14 Verjaardagsfeest Sem 10 jaar" (23 `.MTS`): every tile shows its frame.
