# Plan 27: Containers as folders, their media played; a DVD played as a DVD, with its menu

Status: executed; see Status.

- 2026-12-18: draft.
- 2026-12-18: partly executed: Foldex 45, image reader, image as folder, media inside, VOB played, VOB frame.
- 2026-12-18: partly executed: DVD tile, DVD titles, DVD menu.
- 2026-12-19: partly executed: MPEG-2 TS.
- 2026-12-19: partly executed: Blu-ray tile, Blu-ray program, Blu-ray menu, DVD in preview.
- 2026-12-19: executed.

Builds on plan 22 (the `.mts` pipeline: `src/Media/Mts`, MP4 pieces fed to the page's player, AC-3 and LPCM passed
on as FLAC; `VideoFrame`; the stream server) and carries over Foldex's plan 45, archives as folders
(`..\foldex\docs\plans\executed\45-PLAN-archives-as-folders.md`, `src\Shell\Archives.cs`), which Imostra's frame does
not have yet.

## 1. What the plan is about

`\\Opslag\Photo\FILMS\EigenMedia (Gemonteerd)\1995-2000\iso` holds disc images (`.iso`) of DVDs. Imostra shows
none of them: an `.iso` is no picture or video, so the pane passes it by, and what is inside it cannot be opened. Each
is a DVD-Video disc: a `VIDEO_TS` folder with its titles (`VTS_xx_1.VOB` and on) and its menus (`VIDEO_TS.VOB`,
`VTS_xx_0.VOB`). Its video is MPEG-2, which the page's player cannot play. Archives (zip, rar, 7z and the like) are
files too. The user wants every such container opened as a folder and what is in it shown and played, and a DVD (an
image, or a `VIDEO_TS` folder on disk) played as a whole DVD, with its menu.

## 2. The solution, in brief

Containers are folders, as in Foldex's plan 45, carried over whole: archives Windows opens are read through the
shell, other types through 7-Zip when it is installed; walked into, in trees with an expander, read-only but for a
zip. Disc images (`.iso`) Imostra reads itself (ISO 9660 and UDF), so every file in one is a stretch of the image.
Pictures in a container are copied out to a temporary file and shown as files are; videos in an image are read in
place, by range, as a media server's are. A VOB, which is MPEG-2 in an MPEG
program stream, is played through the `.mts` pipeline of plan 22: unpacked by Imostra, its picture decoded by
Windows' MPEG-2 decoder and encoded to H.264 on the fly, its sound passed on as FLAC, fed to the page in MP4 pieces,
so it winds both ways. A DVD, an image holding `VIDEO_TS` or a folder holding it, is also one tile in the pane, with
a frame of its main menu as thumbnail. A double-click in a tree opens it as a folder; in a pane without tree it
plays in full screen as a DVD: Imostra's own DVD player follows
the disc's program (first play, menus, titles, chapters), draws the menu's buttons over its picture, and takes the
arrow keys, Enter and the mouse to pick them. An `.m2ts` or `.mts` whose picture is MPEG-2 (a Blu-ray's, an HDV
recording) is made into H.264 the same way. A Blu-ray (an image or folder holding `BDMV\index.bdmv`) is one tile with
a BD mark and plays in full screen as a Blu-ray: its HDMV program (first playback, menus, titles), its menus' buttons
drawn from their IG stream over the picture, keys and mouse as for a DVD; BD-J (Java) discs not.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Foldex 45 | Archives as folders carried over: the setting, shell archives, 7-Zip, preview, copy out, passwords | 3.2; 6.1 |
| Image reader | ISO 9660, Joliet and UDF read by Imostra: the image's folders and files, each file a stretch of the image | 3.1; 6.2 |
| Image as folder | An `.iso` a container as Foldex 45's, listed and copied out by the image reader, ahead of 7-Zip | 3.2; 6.3 |
| Media inside | Files in a container thumbnailed, shown and played; videos in an image read in place by range | 3.3; 6.3 |
| VOB played | MPEG-2 decoded and encoded to H.264; sound as FLAC; MP4 pieces; winding | 3.4; 6.4 |
| VOB frame | A VOB's thumbnail, also of a file inside an image, read in place | 3.4; 6.4 |
| DVD tile | A DVD (image or folder holding `VIDEO_TS`) one tile, a DVD mark, its main menu's frame; double-click by pane, Open as folder | 3.5; 6.5 |
| DVD titles | A title as one video of its cells; chapters on the control line, < and > | 3.6; 6.5 |
| DVD menu | The disc's program run: first play, menus with their buttons, the keys and the mouse; still menus | 3.7; 6.6 |
| MPEG-2 TS | An `.m2ts` or `.mts` with an MPEG-2 picture made into H.264 as a VOB is | 3.10; 6.7 |
| Blu-ray tile | An image or folder holding `BDMV\index.bdmv` one tile, a BD mark, a frame; double-click plays it | 3.11; 6.8 |
| Blu-ray program | index.bdmv, MovieObject.bdmv, playlists and their clips; HDMV commands; a play item as one video, its marks as chapters | 3.12; 6.8 |
| Blu-ray menu | The IG stream: pages, buttons, their pictures and commands; drawn over the menu clip; keys and mouse | 3.12; 6.8 |
| DVD in preview | The preview pane plays a DVD's or Blu-ray's main title, without menu | 3.8; 6.9 |
| Tests | Unit tests; the test copy with a zip and a 7z of pictures, the DVDs and Blu-rays on the share | 3.9; 6.10 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

Moved out: the Stardance title's picture (Media Foundation's reader stops at a sequence header change), to plan 28.

## 3. Details

### 3.1 Image reader

- Seen in the four images in `...\1995-2000\iso`: each has an ISO 9660 volume (sector 16)
  and a UDF bridge (BEA01, NSR02, TEA01 at sectors 18 to 20), with `AUDIO_TS` and `VIDEO_TS` at the root. ISO 9660
  is read first; UDF only for an image without it (UDF-only images, e.g. Blu-ray, are not seen here; they get the UDF
  reader, `[not yet checked]` on a real one).
- A file in either is one contiguous stretch (an extent) or a few: the reader gives each file's extents, so reading
  a file is reading the image at an offset. No extraction, no temporary copy for that.
- The image is read through the same source as plan 22's (`MtsFile.Source`: a file on disk or a share, by
  position), off the window's thread.
- Windows can mount an `.iso` as a drive (`Mount-DiskImage`), but that changes the machine (a drive letter for
  every image opened), needs the image to stay mounted while it plays, and does not reach a UDF-only disc any better.
  Foldex's way, 7-Zip's `7z.dll`, lists an image but gives no offsets: a VOB would be extracted whole (up to 1 GB per VOB file) before
  it plays. So Imostra reads images itself.

### 3.2 Containers as folders

- Foldex's plan 45 carried over whole, as frame code (`Archives.cs` and its parts in `ShellListing.cs`, the pane and
  the preview; listed in `FROM-FOLDEX.txt`): a container is a folder in lists and trees, with an expander, its size,
  date and right-click menu the file's; double-click, Enter, Backspace, the path and history walk into and out of it
  as with any folder. Types Windows opens as folders (zip, cab, rar, 7z, tar, gz and the like) through the shell; others
  through 7-Zip's `7z.dll` when it is installed (here `C:\Program Files\7-Zip`), read-only. Copy out, a zip taking
  copies in, the read-only mark in the pane's head, a preview extracting on a thread of its own, passwords: as Foldex 45
  3.6 to 3.9.
- Where Imostra differs: the setting Archives as folders is on by default (Foldex: off), as the user wants containers
  opened; and an `.iso` is listed by Imostra's own image reader (3.1), ahead of 7-Zip, which would extract a VOB
  whole. A path inside an image is the image's path plus the path inside it
  (`...\iso\1996 Noorder Dierenpark Emmen.iso\VIDEO_TS`), listed past the shell and the folder cache, as `group:` is
  (`MainForm.List`, marked Imostra).
- What changes a file is greyed out inside a read-only container, as for a media server's items (plan 22 6.4).
- The media server: Synology's lists the `iso` folder empty (seen with Browse on `32$11644`), as it does not index
  images; so images are reached through the share (`\\Opslag\Photo\...`), not through the media server.

### 3.3 Media inside

- A picture in a container: copied out (in its listing's turn) to a temporary file kept for the session (Foldex 45's
  extraction), then shown, thumbnailed and kept in the store as a file on disk is, under the container's path plus
  the path inside.
- A video in an image: read in place by range, through the stream server, as a media server's video is (plan 22
  3.4); an `.mts` or `.mp4` plays as it does on disk. A video in an archive: compressed, so extracted first, then
  played from the temporary file.

### 3.4 VOB played

- A VOB is an MPEG program stream: packs of 2048 bytes, a navigation pack at the start of each VOBU (0.4 to 1
  second), MPEG-2 video, sound as AC-3, MPEG audio (MP2) or LPCM, subpictures (subtitles, menu buttons).
- Seen: Windows decodes it here. `VideoFrame` read a frame of a 40 MB cut of `VTS_01_1.VOB` and of the menu
  `VTS_01_0.VOB` of the 1997 image (720 x 576, through Media Foundation's MPEG program stream source). The decoder
  is Microsoft's MPEG-2 Video Extension (Store), installed on this machine. Without it, Imostra says so and which
  extension plays it.
- The page cannot play MPEG-2, so the picture is decoded and encoded again: Imostra unpacks the program stream
  (as it does MPEG-TS, `MpegTs.cs`), Media Foundation's MPEG-2 decoder gives frames, its H.264 encoder (the graphics
  card's where there is one) makes them H.264, and `Fmp4` writes the MP4 pieces the page's player takes, as for an
  `.mts`. DVD video is 720 x 576 or smaller, interlaced: it is deinterlaced before it is encoded (Media Foundation's
  video processor), and its shape (4:3 or 16:9, from the IFO and the sequence header) goes into the MP4, so it is not
  shown squeezed (the frame above came out 384 x 307, 5:4: not yet corrected).
- Sound: AC-3 through Imostra's own decoder and LPCM as they are, both as FLAC (plan 22 6.2, 6.3); MP2 decoded by
  Media Foundation, then FLAC.
- Winding: a moment found through the VOBUs (each navigation pack has its time; the title's IFO has a time map), the
  pieces made from there, as for an `.mts`. Speed of the encoding at DVD size: `[not yet checked]`.
- A VOB's frame for its thumbnail: `VideoFrame` as plan 22 6.6, through a byte stream over the file's extents when it
  is inside an image.

### 3.5 DVD tile

- A DVD is an image or a folder whose `VIDEO_TS` holds `VIDEO_TS.IFO`, or without IFOs the VOBs of its titles; its
  `VIDEO_TS` folder is the DVD as well. In the pane it is one tile with a DVD mark,
  named by the image or folder; its thumbnail a frame of its main menu (where the disc's program first stops), with
  the bounds of a video's thumbnail: 4 to 6 seconds in, a menu shorter than that near its middle; a still menu its
  picture. A disc without a menu: a frame of its main title (the longest title in the IFO), the same way.
- A double-click (and Enter) on it in a tree (a pane whose shape is a tree) opens it as a folder, as any folder;
  in a pane without tree (list, grid) it plays in full screen as a DVD (3.6, 3.7).
- Its right-click menu gains Open as folder, which walks into it in any pane.

### 3.6 DVD titles

- The IFOs give the titles, each title's chapters (parts of title), its cells and their times, and the VOBs they are
  in (a title runs over `VTS_xx_1.VOB` to `VTS_xx_n.VOB` as one stream).
- Without a menu (the menu part not built, or a disc without one), full screen plays the titles in the disc's order;
  the control line shows the title's chapters as marks; keys go to the next and previous chapter and title.

### 3.7 DVD menu

- Imostra's own DVD player follows the disc's program: the first-play program, the menus' programs, the commands
  before and after each program and cell, the general and system registers (the DVD-Video virtual machine). A
  library for it (libdvdnav) is C and GPL; Windows' DVD navigator (`qdvd.dll`, DirectShow) is still there but draws
  in a window of its own, outside the page, and whether it works with today's decoders is `[not yet checked]`. So it
  is written in C# as the AC-3 decoder was, from the format as documented.
- A menu: its picture is a VOB of the menu (moving, or a still), played as 3.4. Its buttons are in each navigation
  pack (their places, the buttons next to them up, down, left and right, the command each runs, the colours of
  selected and activated); their shapes are the subpicture (run-length coded, four colours from the program's
  palette). The page draws them over the picture, the selected button in its colours.
- The 1997 image's menu (`VTS_01_0.VOB`, 11.7 MB) shows four lines with two buttons each (seen in its frame).
- Arrow keys move between buttons as the disc says; Tab and Shift+Tab go through the buttons in their order, round;
  Enter or Space runs the selected one; the mouse selects the button it is over, a click runs it. Backspace goes to
  the title set's menu (from a title: resumed after), Shift+Backspace to the disc's title menu.
- Not in this plan: subtitles and a choice of sound tracks, angles, parental levels, region codes (home-made discs
  have none of them). CSS encryption: not handled; a protected disc says so.

### 3.8 Windows

No new window. Full screen (floating) plays a DVD as it plays a video, with the menu drawn in it; the preview pane
(docked or floating) plays a DVD's or Blu-ray's main title, without menu, as it plays any video.

### 3.9 Tests

- Foldex 45's tests (`ArchivesTests`) carried over with it.
- Unit: the image reader on a small image made in the test (ISO 9660 with a folder and files; a UDF one); the
  program stream unpacked; the IFO read (titles, chapters, cells, times); the virtual machine's commands one by one;
  the subpicture decoded.
- Test copy: a zip and a 7z holding pictures, walked into, previewed, copied out; the four images in `...\1995-2000\iso`: listed as folders, a VOB played and wound, each played as a DVD
  with its menu (the 1997 one with its four by two buttons), keys and mouse.

### 3.10 MPEG-2 in a transport stream

- An `.m2ts` or `.mts` whose program's picture is MPEG-2 (stream type 1 or 2) and not H.264 is not repacked by the
  `.mts` pipeline but made into H.264 by `Dvd.VobFile`, Media Foundation reading it as a transport stream; the rest
  (pieces, FLAC, winding) as for a VOB. The encoder's bit rate grows with the picture's size.

### 3.11 Blu-ray tile

- A Blu-ray is an image or a folder holding `BDMV\index.bdmv` (its `BDMV` folder is the Blu-ray as well, as a
  `VIDEO_TS` is the DVD). In the pane one tile with a BD mark, as a DVD's; its thumbnail a frame of its first menu, else
  of its longest playlist. A double-click in a pane without tree plays it in full screen; Open as folder walks into it.

### 3.12 Blu-ray program and menu

- `index.bdmv`: first playback, top menu and the titles, each an HDMV movie object (a BD-J object: the disc says it
  cannot be played here). `MovieObject.bdmv`: the objects' navigation commands (12 bytes each: branch, compare, set;
  play a playlist, jump and call objects and titles, set streams and buttons), run as the DVD's program is, with
  4096 general registers and the player registers.
- A playlist (`PLAYLIST\nnnnn.mpls`): its play items (a clip each, in and out times, still mode), its marks (the
  chapters). Each play item's clip (`STREAM\nnnnn.m2ts`) one video, the items one after another, served as any
  `.m2ts` (H.264 repacked, MPEG-2 made into H.264).
- A menu: the clip's IG stream (stream type 0x91): its interactive composition (pages, button groups, buttons with
  their place, neighbours, states and commands), palettes (YCrCb) and objects (run-length pictures). The page's
  buttons drawn as one picture over the menu's video or still, the selected one in its selected state; keys, Tab and
  the mouse as for a DVD. Not built: effects and animations, button sounds, pop-up menus over a playing title.
- Test discs on the share: `Pa en Ma Witter\2014 Hele jaar Pa Witter Blue Ray.iso` (HDMV menus: three menu clips with
  an MPEG-2 still and an IG stream; the main clip H.264 and AC-3); `2011-12-24 Kerstmusical De Twinkels (BlueRay).iso`
  and `2010-09 Weekend Loosduinen.iso` (no menu: one MPEG-2 clip).

## 4. Open questions

None.

## 6. As built

### 6.1 Foldex 45

- `Archives.cs` and `SevenZip.cs` copied from Foldex at 03600ea into `src/Frame/Shell`, listed in `FROM-FOLDEX.txt`;
  the rest of Foldex 45 (listing, preview, actions, columns, the page) applied as one diff, the hunks that did not
  apply put in by hand. Foldex's folder sizes and macros are not in Imostra, so their hunks were left out.
- `archivesAsFolders` is on by default in Imostra.
- `ArchivesTests` carried over.

### 6.2 Image reader

- `src/Media/Disc/DiscImage.cs`: ISO 9660 (with Joliet names when there), UDF for an image without ISO 9660. Each file is a list of extents;
  `OpenRead` gives a seekable stream over them.
- `src/Media/Dvd/Ifo.cs`: VMG and VTS IFOs read (titles, the main title, PGCs, cells, commands, palette, time maps),
  for 3.5 to 3.7.
- Tested on images made in the test (`DiscImageTests`, `IfoTests`) and on the four images in `...\1995-2000\iso`
  (all PAL 4:3 720 x 576, AC-3 two channels; the 1997 one has four titles and a menu with pre-commands).

### 6.3 Image as folder, media inside

- `Archives.cs` (marked Imostra) sends an `.iso` to `DiscImages` (listing, copying out) before the shell or 7-Zip;
  `DiscImages` keeps a few images read, by path and date.
- `Contained` (src/Media): a file inside a container is read in place when it is in an image (`OpenRead`), else
  copied out once a session (`Local`). Thumbnails (`Library`), full screen pictures (`MediaServer`), the stream
  server and the `.mts` source go through it. A video in an image is framed in place (`VideoFrame.Make(Stream)`).
- The group pane lists a contained file's same-stem files from the container's own listing (`Groups.List`); for a
  zip (read by the shell) not yet.
- Test copy: the four images listed as folders, `VIDEO_TS` of the 1997 image walked into, the VOBs' thumbnails made
  from inside the image on the share.

### 6.4 VOB played

- Not unpacked by Imostra: Media Foundation's source reader reads the VOB (over a byte stream, so in place inside an
  image), decodes MPEG-2 and deinterlaces it (advanced video processing, NV12), and gives its sound as 16-bit PCM.
  The picture comes out 768 x 576 (square pixels), so 4:3 shows unsqueezed.
- Windows' H.264 encoder in baseline profile (no B frames, so decode order is display order); sound as FLAC; `Fmp4`
  pieces of 10 seconds [chosen, not measured], each from a new encoder so it starts on an IDR frame; served with the
  `.mts` protocol (`?mts=info|init|piece`), so `mtsplayer.js` plays it. Bitrate 4 Mbit/s [chosen, not measured].
- Winding: the reader's seek, backed off when it lands past the moment.
- Speed: a 10-second piece took 835 to 943 ms on this machine (main profile, a 40 MB cut of `VTS_01_1.VOB`).
- Test copy: `VTS_01_1.VOB` of the 1997 image played full screen from the share, inside the image: 374 s long, 4:3,
  wound to 200 s and playing on, sound heard by an analyser (RMS 0.064).

- Stalls (picture still, sound on): each piece appended as a coded frame group of its own (`abort()` before the
  append, mtsplayer.js), as Chrome stopped decoding every second piece when they came as one run; the sound's seek
  stepped further back until it lands before the time (a seek after a cell change landed 40 s on, so the piece had no
  sound and was asked again and again). Test copy: two discs, from the share and from local disk, played without a
  stall to 106 s and 170 s.

### 6.5 DVD tile, DVD titles

- `Dvd/Disc.cs`: a DVD is a folder or `.iso` with `VIDEO_TS\VIDEO_TS.IFO`; its IFOs read and kept while unchanged.
  The page asks the host which folders in view are DVDs after the listing (`dvds`), and for one double-clicked before
  it is known, so no listing waits on it. Its tile gets its main menu's frame (`Library.DvdThumb`: the VM started,
  the menu run it stops at framed by `VideoFrame` as a video, 4 to 6 seconds in or near the middle; a still menu's
  picture from `Still`; no menu: the main title's) and a DVD mark. Test copy: 1995 and 1996 show their still menus,
  1997 its moving menu, 2000 (no menu) its title.
- A double-click in a list or grid (ListView) plays it in full screen (6.6); in a tree pane the tree's own handling
  opens it as a folder. Its menu gains Open as folder (`dvd.openAsFolder`).
- A title, or any run of cells, is one virtual VOB (`TITLE_nn.VOB`, `SEG_ssX_first_last.VOB` under the DVD's
  `VIDEO_TS`), read by `Disc.OpenVirtual` out of the title set's VOBs and served by the stream server as any VOB.
- Chapters: marks on the control line's position, `video.chapterNext` (`Shift+.`) and `video.chapterPrevious`
  (`Shift+Comma`) in keys.json. Titles in the disc's order without a menu: as the disc's program says (the 2000 disc,
  which has no menu, plays its one title); no player-made playlist.
- Test copy: the four images in the `iso` folder show as DVD tiles with their title frames; the 1997 one's title 1
  (6:14) played, title 2 (5:52) followed at its end; Open as folder walked into the image.
- A `VIDEO_TS` folder is its DVD (`Disc.Root`): its tile has the DVD mark and plays the DVD on a double-click, so a
  DVD walked into still plays from there (the user's ask). A DVD without IFOs (only VOBs, as `Concert Le Shaddai` on
  the share) is a DVD too, its folder and its `VIDEO_TS`: `Disc.Loose` plays each title set's titles (`VTS_xx_1.VOB`
  on) as one run, the sets in order, no menu and no chapter marks (without IFOs there are no buttons' commands and no
  cells). Test copy: Le Shaddai's `VIDEO_TS` played from the share (768x576, 3856 s); unit test on a folder of empty
  VOBs.

### 6.6 DVD menu

- `Dvd/Vm.cs`: the virtual machine. The command layouts (types 0 to 6, opcodes, compare and set operations, link
  subinstructions) as dvd.sourceforge.net/dvdinfo/vmi.html documents them; the operand bit places, which that page
  does not give, as players read them, checked by decoding the 1997 disc's program: first play -> VMGM chain 13 ->
  the root menu of title set 1 -> its button chosen from GPRM15 -> the moving menu (11.52 s, looped by its cell
  command LinkTopCell); a title ends with LinkTailPGC, CallSS VMGM chain 14, back in the menu. Types 4 to 6 are not
  used on these discs and are not checked on a disc.
- `Dvd/Nav.cs`: the PCI's buttons (place, neighbours, scheme, command) and the subpicture unit (run-length lines,
  colours, contrasts) of the menu cell's first VOBU; the overlay drawn as a PNG with the selected button in its
  scheme's colours. `Dvd/Player.cs`: one session per DVD opened; the page sends start, ended, key, select, activate,
  menu; the host answers with the run to play, its still, buttons and overlay.
- A still menu (the 1995 and 1996 discs) has no sound, and Media Foundation's MPEG source opens no such stream (not
  the cell, the menu's whole VOB, nor the video alone as `.m2v`). `Dvd/Still.cs` takes its MPEG-2 video out of the
  program stream and decodes it with Windows' MPEG-2 decoder as a transform; the page shows the picture, the buttons
  over it, for as long as the run plays by the disc (its cells' time), then its still.
- A title entered at a chapter (from a menu) is played as the whole run of the title, wound to that chapter, so the
  control line shows the whole title with its chapter marks and the place played in it.
- The sound a title plays with: the one the disc's program chose (SPRM1, SetSTN; its fields a byte each from byte 3),
  through the chain's audio control to its stream, named in the run's path (`SEG_01T_0_1370063_A1.VOB`).
  Media Foundation's MPEG source shows one sound and not the first (the Turkije disc: AC-3 0x80 and 0x81, it played
  0x81, so with and without music sounded the same), so `Dvd/SoundPick.cs` keeps the chosen sound alone in each pack:
  renumbered the first of its kind, the other sounds made padding, the same length. Test copy: pieces with sound 0
  and sound 1 of that disc differ; unit tests for SetSTN and a pack.
- Not built: the action colours shown while a button runs; the navigation timer; parental levels; angles.
- The Stardance disc's program runs right (its 30 s intro, the still menu with two buttons, Voorstelling to title 2,
  4419 s), but title 2 plays black: Media Foundation's MPEG reader gives no frame after the first GOP, where the
  sequence header gains a display extension. Plan 28 replaces Media Foundation with ffmpeg, which fixes it there.
- Test copy, on the share: 1997 moving menu with its 8 buttons, Tab, Shift+Tab and the arrows moving the highlight,
  the menu looping, a click on button 4 playing title 2, Backspace back to the menu; 1995 still menu with its 2
  buttons, Tab and Enter playing title 1 (28:55). Unit: `DvdMenuTests` (a PCI's buttons, a subpicture decoded, the
  VM's set, compare, goto, jump and chain end).

### 6.7 MPEG-2 TS

- `MpegTs` notes a program whose picture is MPEG-1 or MPEG-2; `MtsFile.IsMpeg2` (once a session per file) reads the
  start of the file, and the stream server serves such a file through `Dvd.VobFile` with the name `video.m2ts`, so
  Media Foundation reads it as a transport stream. `VobFile` takes the name for its readers; its encoder's bit rate is
  4 Mbit/s at 720x576 and as much per pixel above that (chosen, not measured).
- Test copy: the Twinkels Blu-ray's clip (`BDMV\STREAM\00000.m2ts`, MPEG-2 1920x1080 with AC-3) played from inside
  the image on the share: 2958 s long, the time and the decoded frames going up at playing speed. Before: the player
  said it could not open it.

### 6.8 Blu-ray tile, program and menu

- `Bluray/Bd.cs` reads index.bdmv, MovieObject.bdmv and the playlists (folder or image, kept while the disc is
  unchanged). `Bluray/Hdmv.cs` runs the movie objects (command layout as libbluray reads it); `Bluray/Ig.cs` reads a
  clip's first IG display set (PID 0x1400 to 0x141F, looked for in the clip's first 2 MB, read from its first 16 MB;
  both chosen, not measured) and draws a page as one PNG at the menu's size.
- The DVD player's session takes either program through `Dvd/IDiscProgram.cs` (Vm and Hdmv), so full screen, the keys
  and the mouse are the DVD's; Tab and Shift+Tab go by the buttons' order, as Blu-ray buttons are not numbered from 1.
  A BD-J disc says it cannot be played.
- A play item shorter than a second with a menu (a still menu) comes as its picture: its MPEG-2 picture (PID 0x1011)
  decoded by `Still` (Media Foundation's reader gives no frame of such a clip), its shape from the sequence header's
  aspect code; another picture framed by `VideoFrame`. A longer one plays as video with the buttons over it.
- An auto-action button runs when it is selected, also when a page shows with it selected: each Pa Witter menu's first
  page is one hidden such button that sets the page to show.
- The `dvds` answer names the Blu-rays too (`bluray`); their tile has a blue `BD` mark; its thumbnail is where the
  program first stops when that is a menu, else the longest playlist's first clip.
- Not built: effects and animations, button sounds, pop-up menus, the user timeout, the default activated button,
  resume at the place a title was left (it starts its play item again), angles.
- Test copy, on the share: Pa Witter's Blu-ray starts at its main menu (its still picture, the selected line marked);
  "2014 vanaf begin" plays the film (frames going up); in the probe, Submenu 1 shows its scenes page (six thumbnails,
  the next-page arrow), a scene starts the film at its mark (192.2 s, 12 chapters), the menu key goes to the disc's top
  menu. Twinkels and Loosduinen start their film and end after it. In a pane, the Blu-ray's tile has its BD mark and
  thumbnail, the DVD beside it its DVD mark. Unit: `BlurayTests` (index, objects and playlists of the Loosduinen disc,
  the program run to the film and its end, an RLE object).
- `2010-08-18 tm 2013-08-22 Pa Witter.iso` beside them gets no mark: it holds zeros at every place sampled (start, 1
  MB, 16 MB, 100 MB, 500 MB, 1000 MB, 1500 MB, its last MB), so it is no readable image.

### 6.9 DVD in preview

- `DiscPreview` (src/Media), asked by the frame's preview (`MainForm`, marked Imostra) before a folder's summary or a
  file's viewer: a DVD or Blu-ray, folder or image, previews as a video of its main title (a DVD's main title, without
  IFOs its first title set's titles; a Blu-ray's longest playlist's first clip) at the stream server's link. It shows
  its first frame and plays on Space or the control line, as any video in the preview; no menu.
- Test copy, on the share: the 1997 DVD image previewed its title 1 (768x576, 374 s, its first frame decoded), the Pa
  Witter Blu-ray image its film (1920x1080, 1686 s).

### 6.10 Tests

- Unit: `DiscImageTests`, `IfoTests`, `DvdMenuTests`, `BlurayTests`, `ArchivesTests`; the full run 578 of 578 passed
  (2026-12-19, before 6.9).
- Test copy: a zip and a 7z of four pictures made for the test (800x600 JPEGs), each walked into as a folder (its four
  pictures listed with thumbnails), a picture inside previewed (800x600), two copied out by a copy into a folder (the
  same sizes as the originals). The zip's thumbnails and preview came later than the 7z's: still icons after 10 s,
  there after 30 s (Windows' zip folder; not measured closer).
