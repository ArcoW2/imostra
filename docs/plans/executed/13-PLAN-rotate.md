# Plan 13: Rotating and flipping pictures from the panes

Status: executed; see As built.

- 2026-11-29: draft.
- 2026-11-29: partly executed: everything but Ask and Drop the edge for JPEGs with partial edge blocks.
- 2026-11-30: partly executed: the rotation settings, the orientation only, the orientation in a sidecar, Ask every time.
- 2026-12-01: executed.

Builds on plan 11 (writing a file's properties through Windows' property system, keeping its dates:
`src/Media/InfoEdit.cs`) and plan 01 (the media store and thumbnails, full screen, the preview).

## 1. What the plan is about

A picture that stands on its side or upside down can only be turned in another program. And a picture whose
orientation tag says it is turned looks right in Imostra and Explorer, but wrong in programs that ignore the tag.
Wanted: buttons in the ribbon's Home tab, in an Edit group, and keys, that turn or flip the selected pictures, and one
that makes the pixels match the tag, all without losing anything of the picture.

## 2. The solution, in brief

A new group Edit in the Home tab, after Organize, holds Rotate left, Rotate right, Rotate 180, Flip horizontal, Flip
vertical and Correct orientation. Each works on the selected pictures of the active pane (the focused one when nothing
is selected), in the background; the keys are the chords Ctrl+E then L, R, U, H or V (E for edit), in the panes and in
full screen. Only lossless: a turn or flip moves a JPEG's compressed blocks or a PNG's, TIFF's or BMP's exact pixels,
then sets the orientation tag to normal; what cannot be done without loss is refused and named in the status line,
never done lossy. How each kind of file is turned is a setting of its own, in a list in Settings > Media, Rotating:
JPEG with EXIF, JPEG without EXIF, JPEG whose sides are not whole blocks, PNG, TIFF, BMP, RAW, and HEIC, WebP and
AVIF, each row naming the extensions it covers. Per row: change the image (its pixels, losslessly), change the
orientation tag only, put the orientation in a .xmp sidecar beside the file, or ask every time; a row offers only
what can be done for that kind without loss. A JPEG whose sides are not whole blocks cannot have its partial edge
blocks turned for some turns: changing its image then drops those few edge pixels. A RAW's pixels are never touched:
its orientation goes into a .xmp sidecar (the default) or into the RAW's own orientation value (two bytes, in place,
checked); Windows' RAW handler only reads RAW files.
Correct orientation turns the pixels of a picture whose tag says it is turned so they match, and sets the tag to
normal. The files' dates are kept. The thumbnails, the media store, the preview and full screen show the result at
once.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Ribbon | Home > Edit: the six buttons, with icons | 3.1; 6.1 |
| Actions | rotate.left / right / 180, flip.horizontal / vertical, orientation.correct on the selected pictures | 3.2; 6.1 |
| Keys | the chords Ctrl+E, L / R / U / H / V in the panes | 3.3; 6.1 |
| Lossless JPEG | a JPEG's blocks turned or flipped through Windows (WIC's JPEG encoder), checked | 3.4; 6.2 |
| Partial edge blocks: Refuse | a turn that would move a JPEG's partial edge blocks refused, named (what such a turn does until the rotation settings are built) | 3.5; 6.2 |
| Other types | PNG, TIFF, BMP with the same pixels; RAW, HEIC, WebP, AVIF by the tag only; GIF refused | 3.6; 6.2 |
| Correct orientation | the pixels turned to match the tag, the tag set to normal | 3.7; 6.2 |
| Following | thumbnails, media store, read-ahead, preview, full screen show the result | 3.8; 6.3 |
| Full screen | the same chords for the picture shown | 3.9; 6.3 |
| Tests | unit and test copy | 3.10; 6.4 |
| RAW orientation | the setting rawOrientation: a .xmp sidecar (default) or the RAW's own two bytes; Imostra showing a RAW turned by its sidecar | 3.6; 6.5 |
| Rotation settings | Settings > Media, Rotating: a row per kind of file, each with the ways it can be turned; the RAW row takes over the orientation from rawChanges | 3.11; 6.6 |
| Orientation only | the orientation tag set and the pixels left, for JPEG (with or without EXIF), PNG, TIFF, RAW, HEIC | 3.11; 6.6 |
| Orientation in a sidecar | any picture's orientation in name.xmp; Imostra showing every picture turned by its sidecar | 3.11; 6.6 |
| Ask every time | one question per kind set to ask, before anything is turned, with its row's ways | 3.5; 3.11; 6.6 |
| Partial edge blocks: Drop the edge | changing the image of a JPEG whose sides are not whole blocks: the partial blocks dropped, the rest turned losslessly, through libjpeg-turbo bundled with Imostra | 3.4; 3.5; 6.7 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The ribbon

- In the Home tab (`src/defaults/ribbon.json`) a group Edit comes after Organize: Rotate left and Rotate right stacked, Rotate 180
  under them, Flip horizontal and Flip vertical stacked, and Correct orientation. A ribbon of your own (Customize)
  gets them through the ribbon's change mode, as any button.
- Icons in `src/web/frame/ribbonicons.js` (marked `Imostra:`), drawn as the others: a sheet with a curved arrow
  (left, right, half round), a sheet with its mirror line (across, down), and a sheet set upright for Correct
  orientation.
- Foldex has no rotation (no action, no icon; checked in `..\foldex\src`). The group, the actions and the icons are
  Imostra's own, marked where they are in frame files (`ribbon.json`, `actions.js`, `ribbonicons.js`).

### 3.2 The actions

- `rotate.left`, `rotate.right`, `rotate.180`, `flip.horizontal`, `flip.vertical` and `orientation.correct` in
  `src/web/frame/actions.js` (marked), their work in Imostra's own page code (`src/web/media.js`), as `map.open` is.
- They work on the **selected** items of the active pane (several at once); with nothing selected, on the focused
  item, as other actions for several items do (`selectedIds`). Folders and files that are no pictures are left out.
  Enabled when at least one picture is in that set.
- Many pictures: done one after another in the background, off the window's thread (the host, an STA thread of its
  own). The status line says how far it is and, at the end, how many were done and which were refused, each with its
  reason.
- The files' dates (created and modified) are kept: read before, set back after the write, as plan 11's Save does.
- A file is written to a new file beside it first and put in its place only when the write succeeded, so a failure
  leaves the original as it was.

### 3.3 The keys

- Imostra's keys have chords already (the frame's, from Foldex: `src/web/frame/keys.js`, `src/Frame/KeysFile.cs`;
  keys.json writes one as "Ctrl+K, K"). The first key waits for the second without a time limit, the status line
  shows it ("Ctrl+E, ..."), Esc drops it; the second key never types.
- Ctrl+E starts the edit chords (Ctrl+E is free, `src/defaults/keys.json`): Ctrl+E, L rotate left; Ctrl+E, R rotate
  right; Ctrl+E, U rotate 180 (upside down); Ctrl+E, H flip horizontal; Ctrl+E, V flip vertical. Ctrl+R (Fit name
  column) and Ctrl+F (Find) keep what they do.
- Correct orientation has no key; one can be set in your keys.json.

### 3.4 Lossless JPEG

- A JPEG is turned or flipped in its compressed blocks, not decoded and encoded again: nothing of the picture is
  lost. A turn or flip that cannot be done that way is refused, never done lossy.
- What Windows offers: WIC's flip-and-rotate (`IWICBitmapFlipRotator`, `IWICBitmapSourceTransform`) works on decoded
  pixels, so encoding them again would be lossy. WIC's JPEG encoder has a `BitmapTransform` encoder option
  (`WICBitmapTransformOptions`), which .NET's `JpegBitmapEncoder` sets for its Rotation and Flip properties; whether
  it turns a frame from the JPEG decoder in its compressed blocks, without encoding it again, is `[not yet checked]`
  (Microsoft's JPEG format overview does not say so; JPEG XR's encoder documents such a compressed-domain transform).
  The first step of the build checks it: a JPEG turned that way and back four times must decode to exactly the same
  pixels and keep its size class.
- Where Windows has no lossless way, Imostra brings its own: libjpeg-turbo's lossless transform (its `transupp` code,
  as `jpegtran` and its TurboJPEG `tjTransform` use), bundled as a native library. That is the one exception to
  "Windows' handlers only" (plan 11 3.7): lossless turning is a format operation Windows does not offer, and the user
  asked for lossless only. The library only moves blocks; it never encodes pixels.
- After the turn the orientation tag is set to normal (1). The picture's other metadata (EXIF, XMP, GPS, the comment,
  its rating) is kept; the small thumbnail inside its EXIF is made again or dropped `[not yet checked]` which.

### 3.5 Partial edge blocks

- A JPEG is stored in blocks (MCUs) of 8 or 16 pixels a side, by its colour sampling. Camera pictures nearly always
  have sides that are whole blocks (the JPEGs on the test stick, 3264 x 2176: 204 x 136 blocks of 16), so the problem
  rarely shows.
- A picture whose width or height is not a whole number of blocks has partial blocks at its right or bottom edge.
  They cannot be moved like the others: flipping horizontally, rotating 180 and rotating left are imperfect when the
  right edge has partial blocks; flipping vertically, rotating 180 and rotating right are imperfect when the bottom
  edge has them (libjpeg-turbo's `jpegtran` manual and `transupp`).
- What lossless tools do: `jpegtran` by default leaves the partial blocks where they are (the edge looks wrong),
  `-perfect` refuses the transform, `-trim` drops the partial blocks (up to 15 pixels go from one edge; not
  reversible). FastStone: a review says it drops the partial blocks as IrfanView does `[not yet checked]` from
  FastStone's own documentation, and which edge loses them differs between programs.
- Turns that are perfect for a file always go by the file's own row (JPEG with or without EXIF, 3.11): a picture
  with partial blocks only at the bottom can be flipped horizontally. For a turn that would be imperfect for that
  file, the row **JPEG, sides not whole blocks** of the rotation settings (3.11) decides:
  - **Change the image**: the whole blocks are turned losslessly and the partial edge rows or columns are dropped (as
    `jpegtran -trim`: fewer than one block, at most 15 pixels, from one edge); never encoded again. The status line
    names each file and what went.
  - **Change the orientation** or **In a sidecar**: nothing is dropped, as for any JPEG (3.11).
  - **Ask every time** (proposed default): one question for all such files of the action, before any of them is
    turned, listing the files and why their image cannot be turned, with the row's ways as the settings row offers
    them, Skip these and Cancel, each file with how many pixels would go from which edge ("IMG_0012.jpg: 7 pixels from
    the right edge").
    One question for all of them, not one per file: pictures turned together mostly come from one camera and share
    their size, so a question per file would ask the same thing many times.
- The warning in each case says what goes and that the rest stays lossless; a trimmed picture is not turned back to
  its old size by the opposite turn (the dropped pixels are gone).
- Sources for 3.4 and 3.5: libjpeg-turbo's jpegtran manual (man.archlinux.org/man/extra/libjpeg-turbo/jpegtran.1.en) and transupp.c; Microsoft Learn, WIC's JPEG format overview and IWICBitmapSourceTransform; a review on FastStone's and IrfanView's lossless rotation (whatsoftware.com).

### 3.6 Other types

- PNG, TIFF, BMP: lossless by nature. Decoded through WIC, turned (`IWICBitmapFlipRotator`), encoded again through
  WIC with the same pixel format and, for TIFF, the same compression: the same pixels, turned. Their metadata carried
  over through WIC's metadata `[not yet checked]` per format. The orientation tag (TIFF has one) set to normal.
- RAW: its pixels are never touched. Windows' RAW handler (the Raw Image Extension) only reads RAW files: writing its
  orientation through the property system is refused (access denied, seen on an MRW). The RAW row of the rotation
  settings (3.11) says where the orientation goes:
  - **In a sidecar** (default): `<name>.xmp` beside the RAW gets `tiff:Orientation` (made when there is none, the
    rest of an existing one kept), as RAW editors (Lightroom, darktable) keep it. The RAW is never written. Imostra
    shows the RAW turned by it: its thumbnail, full screen, the preview and read-ahead (the picture Windows makes of
    the RAW turned by the sidecar's orientation). Explorer and Windows' own thumbnails do not read sidecars.
  - **Change the orientation**, in the RAW itself: only the orientation value in the RAW's own TIFF header (EXIF tag 274, two bytes) is
    written, in place; nothing else of the file changes. For RAW types whose header Imostra finds (TIFF-based RAWs such
    as NEF, CR2, ARW, DNG, ORF, PEF; MRW through its TTW block); checked by Windows reading the new orientation back,
    and put back as it was when it does not. A RAW without that value: refused, named.
  A sidecar's orientation counts before the RAW's own. Correct orientation leaves a RAW as it is (its pixels must not
  change).
- HEIC, WebP, AVIF: encoding them again loses quality, so their pixels are not touched either: as a RAW, the
  orientation tag changes when Windows can write it (`[not yet checked]` per type), else refused, named, or the
  orientation goes into a sidecar, as their row (3.11) says. Correct orientation leaves them as they are.
- GIF: refused (an animated one has several frames; turning them is not done).

### 3.7 Correct orientation

- For each selected picture whose orientation tag is not normal (`System.Photo.Orientation`, EXIF values 2 to 8:
  turned, mirrored, or both): its pixels turned and flipped as the tag says (3.4 to 3.6), and the tag set to normal.
  It then looks the same in Imostra and Explorer as before, and right in programs that ignore the tag.
- A picture with a normal tag (or none) is left as it is. One that cannot be turned losslessly (partial blocks, a
  type whose pixels are not touched): refused, named.
- The rotation settings (3.11) do not apply: Correct orientation is there to change the pixels. An orientation in a
  sidecar counts before the file's own tag; after the pixels are turned, both are normal.

### 3.8 What follows

- Imostra's thumbnails come from Windows (`Thumbnails.Make`, the shell's thumbnail of the file), which shows a
  picture as its orientation tag says `[not yet checked]` on this machine; the browser turns a JPEG by its tag too
  (CSS `image-orientation: from-image`, Chromium's default). After a turn the tag is normal and the pixels turned (or,
  for a RAW, the tag changed), so both show the result.
- The media store: the file's entry is dropped (`Library.InfoWritten`, as plan 11's Save), so its thumbnail is made
  again and its values read again. Read-ahead lets go of the picture (`Preload.Forget`, in the same call).
- The panes: with the dates kept, a turned file may keep its size and date, so neither the page's thumbnail stamp
  (`thumbStamp` in `src/web/frame/thumbs.js`: size and date) nor the host's thumbnail address (its date,
  `MediaServer.ThumbUrl`, cached by the browser as immutable) would change. The host tells every window which files
  changed; the pages drop those thumbnails (`thumbStore`) and ask again, with an address that carries a change count,
  so the browser does not show the old one.
- The preview and full screen showing a picture that changed: shown again.

### 3.9 Full screen

- The same chords in full screen, on the picture shown: Ctrl+E then L, R, U, H or V. Full screen has its own keys
  (`fullscreen.js`), without chords so far: it gets the same chord handling (the first key waits, a note says
  "Ctrl+E, ...", Esc drops it). Ctrl+E is free there.
- While plan 11's information panel has changes not saved, a turn waits for them: they are saved or discarded first
  (its question), as stepping does.
- After the turn the picture shown is shown again, at the same size mode; a refusal shows as a note with its reason.

### 3.10 Tests

- Unit: each operation on a small JPEG whose sides are whole blocks: decoded pixels compared with the original turned
  in memory, the orientation tag normal after, its dates kept; four turns right give back the same file contents
  `[not yet checked]` whether byte for byte or pixel for pixel; Correct orientation on each of the tags 2 to 8; a JPEG
  with partial blocks at the right: Flip vertical done, and Flip horizontal refused, asked, or done with the right
  edge's partial columns dropped as the setting says; a PNG turned: the same pixels; a RAW:
  only its tag changed, or refused.
- Host: a read-only file: named, unchanged; a write that fails half way: the original unchanged.
- The rotation settings (3.11), unit: per row each of its ways: a JPEG with EXIF turned by the orientation only (the
  pixels and the size class the same, the tag 6); a JPEG without EXIF given one with the tag; a PNG and a TIFF by the
  tag; a JPEG in a sidecar (the JPEG byte for byte the same, `name.xmp` with `tiff:Orientation`, Imostra's picture of
  it turned); a BMP offering no tag; a RAW by the RAW row, not by rawChanges. In the test copy: the list in Settings >
  Media, Rotating, with its rows and extensions; a row set to Ask every time: one question for three JPEGs, the
  answer used for all three; Cancel: nothing turned.
- In the test copy over CDP: three pictures selected and turned right by the button and by Ctrl+E, R: their
  thumbnails show them turned, also with the dates kept; the preview and full screen show the turn; Ctrl+E, U in full
  screen; a folder and a text file in the selection are left out.

### 3.11 How each kind is turned (Settings > Media, Rotating)

- A group of its own in Settings > Media, **Rotating**: one row per kind of file, each a choice of how a turn or flip
  is done for that kind. Each row's title names its extensions, and its hint lists them all, so it is clear what
  falls where (a TIFF is not a RAW; a DNG is). The rows and what each offers:

  | Row | Extensions | Change the image | Change the orientation | In a sidecar | Ask every time | Default (proposed) |
  |---|---|---|---|---|---|---|
  | JPEG with EXIF | .jpg .jpeg .jpe .jfif with an EXIF block | yes | yes | yes | yes | Change the image |
  | JPEG without EXIF | the same, no EXIF block | yes | yes, an EXIF block added | yes | yes | Change the image |
  | JPEG, sides not whole blocks | a JPEG of either row, for a turn that would move its partial edge blocks (3.5) | yes, the edge dropped (3.4) | yes | yes | yes | Ask every time |
  | PNG | .png | yes | yes, in its eXIf chunk | yes | yes | Change the image |
  | TIFF | .tif .tiff | yes | yes | yes | yes | Change the image |
  | BMP | .bmp .dib | yes | no (no tag) | yes | yes | Change the image |
  | RAW | the camera RAW types (`MediaTypes.RawTypes`: .cr2 .cr3 .crw .nef .nrw .arw .srf .sr2 .orf .rw2 .raf .dng .pef .srw .x3f .rwl .3fr .erf .kdc .mrw .raw) | no (pixels never touched) | yes, its own two bytes (3.6) | yes | yes | In a sidecar |
  | HEIC, WebP, AVIF | .heic .heif .webp .avif | no (lossy) | yes, where Windows writes it | yes | yes | Change the orientation |

- What the ways do:
  - **Change the image**: the pixels turned losslessly (3.4 to 3.6), the tag set to normal. Every program shows it
    turned.
  - **Change the orientation**: only the orientation tag (EXIF 274) is set to the new turn; the pixels and the rest
    of the file stay. Imostra, Explorer and the browser show it turned (they read the tag); programs that ignore the
    tag do not (section 1's problem). Checked as every write: read back, else put back and refused. Whether Windows
    writes the tag into a JPEG without EXIF, a PNG's eXIf chunk and a TIFF through the property system, and whether
    Windows' thumbnails and the browser read a PNG's eXIf orientation: `[not yet checked]`; a kind where it is not
    possible loses this way in its row.
  - **In a sidecar**: `name.xmp` beside the file gets `tiff:Orientation` (made, or the rest of an existing one kept),
    the file itself is never written. Imostra shows the picture turned by it (as a RAW now, 6.5: its thumbnail, full
    screen, the preview, read-ahead), for every kind; Explorer and other programs do not read it. The sidecar goes
    with its picture on every file operation (plan 12 3.7).
  - **Ask every time**: before anything is turned, one question per kind set to ask that the action has files of: the
    kind and the turn in its heading, its files (the first ten by name, the rest counted), a choice of the ways its
    settings row offers (never more), then Turn, Skip these and Cancel. Cancel: nothing of the action is turned.
    Kinds not set to ask go as set, without a question. Asked by the host (its question window, AskForm), so full
    screen asks the same way.
- GIF has no row: it is refused (3.6), whatever the settings.
- A file goes by one row: a JPEG by its EXIF row, unless the turn would move its partial edge blocks, then by the
  partial row. The RAW row replaces the orientation part of plan 14's rawChanges, which keeps a RAW's information
  only (title, tags, rating, GPS; its hint and `Sidecar.InRaw` for the orientation change to the RAW row).
- Settings: one choice per row (`turnJpegExif`, `turnJpegNoExif`, `turnJpegPartial`, `turnPng`, `turnTiff`,
  `turnBmp`, `turnRaw`, `turnHeic`; values `image`, `orientation`, `sidecar`, `ask`), each a `choice` row in
  `settingrows.js` (marked) offering only its row's ways, defaults in `src/defaults/settings.json`.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 Ribbon, actions, keys

- Home > Edit after Organize (the shipped ribbon); icons in ribbonicons.js; the six actions in actions.js (marked), in
  the items group, run by media.js `turnSelected`: the active pane's selected pictures (the focused one when none),
  asked of the host (`turn`), the result in the status line ("Turned 3 pictures." and each refusal with its reason).
- Keys: "Ctrl+E, L" (and R, U, H, V) in keys.json, through the frame's chords.

### 6.2 Turning

- `src/Media/Turn.cs`; the WIC interfaces shared with plan 11's GPS writer in `src/Media/Wic.cs`.
- A turn is a 2x2 matrix; the picture's orientation tag's matrix comes first (made upright), then the one asked, and
  the tag is set to normal (1). WIC's options: a quarter turn count and flip horizontal, applied turn first; a flip
  vertical alone is WIC's own flip (as turn 180 and flip horizontal it was not lossless).
- JPEG: WIC's JPEG encoder told `BitmapTransform` (an `IPropertyBag2` option, its PROPBAG2 and VARIANT made by hand:
  .NET's marshalling of them needs a type library Windows does not register) turns the decoder's frame in its blocks.
  Checked by an experiment first (2026-11-29, camera JPEG 3264 x 2176): right then left, four times right, flipped
  twice all gave back exactly the original's pixels; a 1001 x 667 JPEG (partial blocks) did not: Windows does not
  trim them, so for those it is no lossless route.
- A turn and a flip together (orientations 5, 7) in two steps, each lossless (WIC's both at once was not).
- Every turn is checked: the result turned back (a second file) must decode to the original's pixels, else the file
  is left as it was. Written beside the file, put in its place by `File.Replace`; the dates set back as the setting
  infoKeepDates says (on by default).
- Partial edge blocks: read from the JPEG's frame header (its colour sampling gives the block size); a turn that would
  move them is refused with the reason, unless the edge is dropped (6.7).
- PNG, TIFF, BMP: decoded, turned by WIC's flip-rotator, written with the same pixel format. Others: the orientation
  tag through the property system (plan 11's InfoEdit), whether Windows writes it for RAW and HEIC is
  [not yet checked] (no such file at hand); GIF refused.

### 6.3 What follows

- The host's thumbnail and picture addresses carry a turn count (`&v=`) per file turned, so the browser does not show
  its cached old picture (the dates are kept). The media store entry and read-ahead are dropped
  (`Library.InfoWritten`). Every window is told (`mediaChanged`, also to the panes' own pages): the thumbnails of those
  files are asked again, a preview showing one shows it again.
- Full screen: Ctrl+E shows "Ctrl+E, ..." and waits for L, R, U, H or V (Esc or another key: none); the information
  panel's changes are asked about first; the answer (`turned`) shows the picture again at its new address, or the
  reason as a note.

### 6.4 Tests

- Unit (`TurnTests`): a 64 x 48 JPEG with four coloured corners turned left, right, 180, flipped both ways: the corners
  where the turn puts them, the dates kept, no file left beside it; a PNG turned; Correct orientation for each tag 2
  to 8 (each turned right; with 5 and 7 in two steps); a 70 x 48 JPEG (partial blocks at the right): flip horizontal
  refused and the file unchanged, flip vertical done; the matrix math.
- In the test copy: three pictures selected, Rotate right: "Turned 3 pictures.", their thumbnails turned (192 x 128
  became 128 x 192), the dates kept; Ctrl+E, U in full screen: the picture shown again turned after 403 ms.
- Not tested in the test copy: the preview showing a turned picture again; a HEIC.

### 6.5 RAW orientation

- `src/Media/RawOrientation.cs`. Windows' RAW handler refused writing an MRW's orientation (access denied): the
  setting rawOrientation (Settings > Media > Files), "In a .xmp sidecar" by default, "In the RAW itself" the other.
- Sidecar: `name.xmp` gets `tiff:Orientation` on an `rdf:Description` (made when there is none; the rest of an
  existing one kept, its element form replaced by the attribute). The sidecar's orientation counts before the RAW's
  own. Imostra's pictures of a RAW (the thumbnail, full screen's picture, read-ahead: `RawOrientation.Make` where they
  were `Thumbnails.Make`) are turned from the RAW's own orientation to the sidecar's.
- In the RAW: the value of IFD0's tag 274 in its TIFF header (a TIFF-based RAW from its start; an MRW in its TTW
  block), two bytes written in place, then Windows asked for the orientation; not read back as written: the two
  bytes put back. On the test MRW Windows did not read it back (it takes an MRW's orientation from elsewhere): so
  for MRW this choice is refused, the file byte for byte as it was. Other RAW types: [not yet checked] (none at hand).
- The stores (the media store, its thumbnails in memory, read-ahead, the thumbnail's address) take a RAW's date as the
  later of its own and its sidecar's (`Library.Stamp`), so a sidecar changed, here or by another program, makes its
  RAW's pictures again; a changed .xmp in a pane's folder asks its RAW's thumbnail again.
- Tested: unit (`RawOrientationTests`, on a copy of an MRW of the test folder): the turn in the sidecar, the RAW byte
  for byte the same, Imostra's picture of it turned; an existing sidecar's rating kept; in the RAW: two bytes, or put
  back. In the test copy: an MRW turned right showed its thumbnail turned (192 x 144 became 144 x 192), turned left
  again back.

### 6.6 How each kind is turned

- `src/Media/TurnWays.cs`: the rows (setting, name, the ways offered, the default), a file's kind for a turn (a JPEG by
  its EXIF block, WIC's `/app1/ifd`; the partial row when that turn would move its partial edge blocks), the way set
  (a value its row does not offer: Ask). `Turn.Do` takes the way: the image (the existing lossless routes; a sidecar's
  orientation set normal after), the orientation only (`InfoEdit.Write` of `System.Photo.Orientation`, read back, put
  back when not kept; a RAW: its own two bytes as before), or the sidecar (`RawOrientation.ToSidecar`, now for any
  picture). A sidecar's orientation counts before the file's own in every way. Correct orientation always turns the
  image.
- `TurnOps.Run` (FullScreenForm.cs) reads the kinds off the window's thread, asks one question per kind set to ask over
  the window or full screen (AskForm with its choices), then turns; the answer says `cancelled` or how many were
  `skipped`, the status line says so.
- Settings: Settings > Media, Rotating (`settingrows.js`, marked; the Media tab's groups too), its defaults in
  `src/defaults/settings.json`; `rawChanges` keeps a RAW's information only, its hint says so.
- Every picture turned by its sidecar in Imostra: `RawOrientation.Make` turns any file's picture by its sidecar (the
  thumbnail, the host's pictures); a picture the browser would show from its file but whose sidecar turns it
  (`TurnedBySidecar`) is shown as Windows' picture of it, turned, in full screen and read-ahead (`MediaServer`,
  `Preload`); `Library.Stamp` takes a sidecar's date for every file, not only a RAW's (one more file date read per
  picture); the page asks a picture's thumbnail again when its sidecar changes.
- Checked (2026-11-30): Windows writes the orientation tag into a JPEG without EXIF (GDI+'s), a PNG and a TIFF and reads
  it back, so all three rows keep Change the orientation. Whether Windows' thumbnails and the browser turn a PNG by it:
  [not yet checked].
- Tests: unit (`TurnWaysTests`): the kinds (a JPEG without EXIF, one with partial blocks for a flip each way, PNG,
  RAW, HEIC, GIF none), the way set and what a row offers, a JPEG in a sidecar (the file byte for byte the same, the
  sidecar 6 then 3, Imostra's picture taller than wide; then its image turned and the sidecar 1), the orientation only
  for JPEG, PNG and TIFF (the tag 6, the pixels not turned, no sidecar). In the test copy (D:\prive\_TestImg\turntest,
  three camera JPEGs), Rotating, JPEG with EXIF set to Ask every time: Rotate right on the three asked "Rotate right:
  3 JPEG with EXIF files" with T1 to T3 and the three ways; Cancel turned nothing; In a sidecar and Turn wrote
  T1.xmp to T3.xmp, the JPEGs untouched (size and date), their thumbnails turned with the sidecar mark; full screen's
  picture of T1 1275 x 1920.
- Not checked in the test copy: the Settings window's Rotating group drawn (its rows are tested to be in a group the
  window shows), the question in full screen, the partial row's question.

### 6.7 Drop the edge

- The library: libjpeg-turbo 3.2.1, `turbojpeg.dll` from its release `libjpeg-turbo-3.2.1-vc-x64.exe` (GitHub,
  libjpeg-turbo/libjpeg-turbo; the installer's signature checked valid, signed by the project's maintainer), in
  `src/lib/libjpeg-turbo` with its `LICENSE.md` and `README.ijg`. Copied next to the exe (outside the single file);
  the licenses to `licenses\libjpeg-turbo` next to it. About lists it under Included, with the line its licenses ask
  for ("This software is based in part on the work of the Independent JPEG Group") and where the licenses are.
  `LosslessJpeg.Version` holds its version for About; a test keeps it equal to the dll's.
- `src/Media/LosslessJpeg.cs`: TurboJPEG's `tj3Transform` through P/Invoke, the turn as its operation (the matrix
  mapped to TJXOP_*), `TJXOPT_TRIM`; markers copied (its default); a warning counts as a failure. The orientation tag
  set to normal in the result's EXIF block, two bytes in memory.
- `Turn.Pixels`: a JPEG whose turn would move its partial edge blocks goes this way when its image is changed (the
  partial row set to Change the image, or chosen in its question); Correct orientation still refuses it (3.7).
  Checked as every turn: the result turned back (a perfect turn) must decode to the same pixels as the original cut
  to the kept size (cut on whole blocks, without loss, by the same library), else the file is left as it was.
- `Turn.EdgeDropped` names what goes, as the picture is shown now (a tag 6 picture's stored right edge is its bottom):
  in the question per file, in the status line after ("E1.jpg: 9 pixels from the right edge dropped."), and as a note
  in full screen.
- The partial row offers Change the image ("Change the image, its edge dropped"); its default stays Ask every time.
  In its question the orientation is the choice made beforehand, not the image: dropping pixels is never preselected.
- Tests: unit (`TurnTests`): a 70 x 48 JPEG flipped vertically kept whole, flipped horizontally became 64 x 48 with its
  corners right, its dates kept, no file left beside it; with tag 6, Rotate right named "6 pixels from the bottom
  edge", came out 64 x 48 with the tag normal; with tag 3, Correct orientation refused and the file byte for byte the
  same; the dll's version. In the test copy (D:\prive\_TestImg\edgetest, a 1001 x 667 JPEG), the partial row set to
  Change the image: Rotate left gave 667 x 992 and the status line above.
- Not checked in the test copy: the partial row's question (a host window; no input is sent to the desktop), the note
  in full screen.
