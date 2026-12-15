# Plan 22: A media server's pictures, videos and music shown and played; local music too

Status: not started; see Status.

- 2026-12-15: draft.

Builds on the shell listing (`src/Frame/Shell/ShellListing.cs`), the pane's filter (`src/web/media.js`
`ListView.prototype.passes`), the own preview (`src/web/frame/previewpane.js`), full screen (`src/Media/MediaServer.cs`,
`src/web/fullscreen.js`) and the control line of plan 21 (`src/web/videoline.js`).

## 1. What the plan is about

A media server (DLNA, e.g. the Synology "Opslag" under This PC) shows its folders in Imostra, but none of its files:
the pane passes only names with a picture or video extension, and a media server's names have none
(`IMG_20250211_124617`, not `IMG_20250211_124617.jpg`). Its files cannot be shown, previewed or played either: they
are no files on disk but shell items with a `dlna-playsingle://` address. Music is not handled at all, neither on a
media server nor on disk: Imostra knows no audio.

## 2. The solution, in brief

Under a media server the pane shows every item the server lists. The host gives each item its kind and extension
from the shell (System.Kind, System.FileExtension), and the address the server serves it at, asked of the server
itself (UPnP ContentDirectory Browse). The server is found on the network (SSDP); a setting names servers the search
does not find. Pictures, videos and music then show, preview and play from that address; the server serves ranges,
so a video can be wound. Music, of a media server and on disk, plays in the preview and full screen with the control
line, without the picture parts.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| All items shown | Under a media server the pane passes every item; kind and extension from the shell | -- | 3.1 |
| Server address | The host finds the server (SSDP) and asks it for an item's address (Browse, BrowseMetadata) | -- | 3.2 |
| Server setting | A setting naming servers by their description address, for those SSDP does not find | Server address | 3.2 |
| Thumbnails | A picture's or video's thumbnail from the server | Server address | 3.3 |
| Preview and full screen | Pictures and videos shown and played from the server's address | Server address | 3.4 |
| Music | Audio played in the preview and full screen, the control line without picture parts | Preview and full screen | 3.5 |
| Local music | Audio files on disk shown in the pane and played as music of a server | Music | 3.5 |

## 3. Details

### 3.1 All items shown

- What a media server is: a location under This PC or Network whose path holds `\uuid:` (the same test as
  `ShellListing.Remote`). Its items are no file system items (`fsInfo` null).
- The host adds to such an entry `kind` (System.Kind: `picture`, `video`, `music`, ...) and `ext`
  (System.FileExtension: `.jpg`). Checked on Photo > 2024-02-11 ...: both are there, with System.MIMEType,
  System.Size, System.Image.Dimensions and System.ItemDate.
- The pane's filter passes every item whose location is a media server. `mediaKind` takes the entry's `ext` when its
  name has none, so the right icon, grouping and actions follow.
- No RAW pairs, bursts or sidecars under a media server: the server gives one item per file.

### 3.2 Server address

- The shell's System.ItemUrl is `dlna-playsingle://uuid:<device>?sid=...ContentDirectory&iid=<object id>`: no
  address a browser can load.
- The device's description address comes from SSDP (M-SEARCH for `uuid:<device>`): for Opslag
  `http://192.168.178.44:50001/desc/device.xml`, its ContentDirectory control at `/ContentDirectory/control`.
- Browse with BrowseMetadata for the object id gives the item's `res` element: for `32$@167723`
  `http://192.168.178.44:50002/p/NDLNA/167723.jpg`, protocolInfo `http-get:*:image/jpeg:*`, with size and resolution.
- Checked with curl: a plain GET gives 200 and the whole file (2714165 bytes); a GET with `Range: bytes=0-99` gives
  206 Partial Content. So a `<video>` can wind.
- A setting `mediaServers` (settings.json, and a row on the Media tab of the settings dialog, `settingrows.js`) names
  servers by their description address (`http://192.168.178.44:50001/desc/device.xml`), for a server SSDP does not
  find (another subnet, multicast blocked). The host reads each named description for its `UDN`; a device found both
  ways is the same device. SSDP is asked first; a named server is used when SSDP gives no answer for its uuid.
- The device's address is found once per device and kept; an item's address once per item and kept with the
  listing. All of it off the window thread (Nothing waits on the disk).
- Browsing the server directly could replace the shell listing too (By Artist took 85570 ms through the shell);
  whether that is faster is `[not yet checked]`.

### 3.3 Thumbnails

- The server may offer a thumbnail as a second `res` or as `upnp:albumArtURI`; whether Opslag does is
  `[not yet checked]`. Otherwise the picture itself is fetched and made small as for a local file.

### 3.4 Preview and full screen

- The preview and full screen get the server's address instead of a file path. A picture loads straight from it; a
  video plays from it with the control line of plan 21 (the stream server of plan 21 is not needed: the server
  already streams).
- What does not work as for a local file: rotating, moving, deleting, date taken, convert. Those actions are not
  enabled under a media server.

### 3.5 Music

- Music of a media server (System.Kind `music`) and audio files on disk are both music to Imostra: `mediaTypes` gets
  a kind `audio` with the audio extensions (`.mp3`, `.flac`, `.m4a`, `.aac`, `.ogg`, `.opus`, `.wav`, `.wma`; the
  host's list, `m.types`, decides which), so the pane shows them in any folder.
- A local audio file plays through the stream server of plan 21, as a local video does; one of a media server from
  the server's address.
- Music items play in an `<audio>` element in the preview and full screen, with the control
  line: play, steps, position, time, speed, sound. Turning, mirroring and the picture menu are left out.
- The album art (`upnp:albumArtURI`) shows when the server gives one; whether Opslag does is `[not yet checked]`. A
  local file shows its embedded cover when the shell gives a thumbnail for it, else the audio icon.

### 3.6 Tests

- Unit: the filter passes an entry without extension under a media server location, and not elsewhere.
- Unit: parsing a Browse answer into address, MIME type and size (a stored answer of Opslag).
- In the test copy via CDP: Photo > a folder shows its pictures with thumbnails; preview and full screen show one;
  Video > a video plays and winds; Music > a song plays in the preview.
- In the test copy: a local folder with `.mp3` and `.flac` files shows them; one plays in the preview and full screen.
- With `mediaServers` naming Opslag's description address and SSDP answers ignored (a test switch), Opslag's
  pictures still load.

## 4. Open questions

None.
