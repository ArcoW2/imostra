# Plan 22: A media server's pictures, videos and music shown and played; local music too

Status: partly executed; see Status.

- 2026-12-15: draft.
- 2026-12-15: partly executed: a media server's items shown, with thumbnails of its pictures; preview and full screen
  from the server through the stream server; music, of a server and on disk; the setting mediaServers.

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
with the control line, without the picture parts. An `.mts` video, which WebView2 cannot play, is made into an MP4
by Windows itself (Media Foundation) the first time it is played, and kept for the session.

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

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Actions kept off | Rotate, move, delete, date taken, convert not offered for a media server's items | -- | 3.4 |
| Video thumbnails | A server video's thumbnail | -- | 3.3 |
| MTS played | An `.mts`/`.m2ts` video, of a server or on disk, made into an MP4 by Windows and played | Open question 1 | 3.6 |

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
- No RAW pairs, bursts or sidecars under a media server: the server gives one item per file.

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
  [chosen, not measured]. An item's address is kept by its listing id. All of it on the listing's thread, never the
  window's (Nothing waits on the disk).
- Browsing the server directly could replace the shell listing too (By Artist took 85570 ms through the shell);
  whether that is faster is `[not yet checked]`.

### 3.3 Thumbnails

- Opslag gives one `res` per item and no `upnp:albumArtURI` (seen in Browse answers for a photo, a video and a song).
  A picture's thumbnail is therefore made from the picture itself: fetched, turned upright by its EXIF orientation,
  made small; kept in memory only, not in a media store (it is no file).
- A video's thumbnail would need a frame of it; not built.

### 3.4 Preview and full screen

- The preview and full screen get the server's item through the stream server of plan 21: its link passes each
  request on to the server, the player's range included. The server's own address cannot be used: Imostra's pages are
  https, and Chromium does not load http from another machine in them (mixed content; localhost is allowed).
- The preview takes an id `pidl:n` (what the shell gives a media server's item) to the host, which knows its address;
  the preview's title is the item's title from the server.
- Opslag's home videos are MPEG-TS (`.mts`, `video/mpeg`), which WebView2 does not play; 3.6 makes them playable.
- What does not work as for a local file: rotating, moving, deleting, date taken, convert. Those actions should not
  be offered for a media server's items; not built (Not yet built, Actions kept off).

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
  and PGS subtitles (0x90); read from the program table of `2026.MTS`. WebView2 plays H.264 in MP4, but neither
  MPEG-TS nor AC-3.
- Windows has what it takes, from Microsoft, no download: on this PC Media Foundation lists a Dolby Digital Plus
  decoder (AC-3 too), an AAC encoder, an H.264 decoder and an MPEG-TS to MP4 remux. Windows N editions lack them
  without the Media Feature Pack; there the video stays unplayable, as now.
- Checked with Windows' `MediaTranscoder` (a script, profile MP4 1080p, hardware on): `2026.MTS` (4 s, 9412608 bytes)
  in 320 ms; `2023.MTS` (61 s, 131727360 bytes) fetched in 1311 ms and made in 2478 ms. The result has H.264 video
  and AAC sound.
- So: the first time an `.mts` or `.m2ts` is played (preview or full screen), the host fetches it (a server's item)
  and has Windows make an MP4 of it, off the window thread; the page shows that it is being made, then plays the MP4
  through the stream server. The MP4 is kept in a folder under the temporary folder for the rest of the session, so a
  second play starts at once; the folder is emptied when Imostra closes. The same for an `.mts` on disk.
- Converting while playing (MP4 in pieces) would start at once, but winding past what is made is hard; with the
  times above, a home clip waits a few seconds at most. A long `.mts` waits longer: `[not yet checked]`.
- Not chosen: CSVideoPlayer (MicronCode) and the like: a native video window, not a page element, so the control line
  does not work on it; FFmpeg DLLs to ship; a paid license for commercial use.

### 3.7 Tests

- Unit: an item's and a container's address read; a folder's shell path to its container; a Browse answer read into
  addresses, kinds and music details (containers and other types left out); a device description read; the kind from
  the type, else the extension.
- In the test copy via CDP: Photo > a folder shows its pictures with thumbnails; preview and full screen show one;
  Music > a song plays in the preview and winds.
- In the test copy: a local folder with `.wav` files shows them; one plays in the preview and full screen.
- In the test copy: an `.mts` of Opslag plays in the preview and full screen, with sound, and winds; a second play
  starts without making it again; an `.mts` on disk plays too.

## 4. Open questions

1. How Imostra calls Windows for the MP4 (3.6). (a) Windows' `MediaTranscoder`, as tested: the project's target
   framework becomes `net10.0-windows10.0.19041.0`, which adds the Windows API projection (a NuGet download; its size
   in the output `[not yet checked]`). (b) Media Foundation directly through COM: no project change, more code, and
   the video can be copied instead of encoded again (lighter); not yet tried.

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
