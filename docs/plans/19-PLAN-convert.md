# Plan 19: Converting pictures (format, size, cut, quality)

Status: partly executed; see Status.

- 2026-12-02: draft.
- 2026-12-04: partly executed: own codecs, showing.
- 2026-12-04: partly executed: formats, quality, size and cut, reading, information (the conversion on the host).
- 2026-12-04: partly executed: the dialog, the list, destination, how to convert, presets, names and clashes, running,
  of a group (stacks).
- 2026-12-04: partly executed: the conversion preview.

Builds on plan 13 (turning: lossless JPEG in `src/Media/LosslessJpeg.cs` with libjpeg-turbo, the files' dates kept),
plan 14 (a RAW's .xmp sidecar, `src/Media/Sidecar.cs`, `RawOrientation.cs`), plan 15 (the Rename dialog: a resizable
modal window, its last settings kept, the name tokens of `src/web/frame/renamer.js`) and plan 12 (a shot's files: a
JPEG and its RAW, a stack). Plan 20 (what counts as a duplicate) is built after this plan and decodes through its
codecs. Foldex has nothing like it: this dialog is Imostra's own.

## 1. What the plan is about

Imostra can show, turn, rename and edit the information of pictures, but cannot make a new picture from them: a HEIC
or RAW as a JPEG to send or upload, a set of large JPEGs smaller (a long side of 2000 px, half the size, a lower
quality), a picture with a part cut off (a border, a strip at the bottom, to a 16:9 or square shape), or a PNG or TIFF
as a JPEG. Today that takes another program, and the pictures' order, names and information get lost on the way.

## 2. The solution, in brief

A dialog, **Convert** (Home > Edit), for the selected pictures (one or many), in a resizable window as the other
dialogs: on the left a list of the pictures, each with its original name and where it goes, updated live; on the
right, past a splitter, the settings. First the destination, each part with a check Same: the type (unchecked: a list
of the types to write; a RAW is skipped when Same), the folder (unchecked: a folder typed or picked, checked, made on
Convert when it is not there) and the file name (unchecked: a name with the Rename dialog's tokens, never a path, a
wrong extension warned about). Under it how to convert, every setting with a check (off: the picture left as it is in
that respect) and shown only when it can apply (the JPEG quality only when a picture can become a JPEG): the type's
settings, a quality that is re-encoded to only when checked (unchecked: without loss where possible, else at a JPEG's
own quality; a picture that is no JPEG gets the quality shown, from a default in the settings), the size, a cut (its
shape following the picture's orientation), for a RAW its development, its embedded preview or both, which files of a
group (only when the selection holds a group), and what of its information goes along, in the file, a sidecar or both,
with the picture's place name written into its description if asked. A setting with settings of its own is a group
box, its check in the header. A picture clicked in the list shows as it will be converted, in a preview pane right of
the settings (shown and hidden by a button) or full screen. Pictures are always written upright, with no sidecar
unless asked. Convert writes new files off the window's thread with progress and Cancel; it replaces an original only
when the user confirms it once, the original then going to the Recycle Bin. The last settings are kept, and can be
saved as a preset.

Imostra does not depend on the codecs a PC happens to have: it brings Magick.NET (ImageMagick) for decoding and
encoding every format it offers, credited in About, beside the libjpeg-turbo it has for lossless JPEG. Convert and
plan 20's fingerprints always go through it, so a picture converts and compares the same on every PC; the panes,
preview and full screen use it where Windows has no codec, so a picture Imostra can write it can also show.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Own codecs | Magick.NET bundled; one place that picks the codec per format and use (`Codecs.cs`) | 3.11; 6.1 |
| Showing | thumbnails, preview and full screen through Magick.NET where Windows has no codec | 3.11; 6.1 |
| Formats | the formats offered and their settings; a RAW skipped for "Same as the original" (`Converting.cs`) | 3.3; 6.2 |
| Quality | checked: re-encoded to it; unchecked: without loss, a JPEG's own quality, or the quality shown for other pictures; the settings' default (`Converting.cs`) | 3.3; 6.2 |
| Size and cut | the size and cut rows worked out per picture, cut then size, the shape following the orientation (`Converting.cs`) | 3.4; 6.2 |
| Reading | every picture read whole and upright; a RAW developed, its embedded preview, or both (`Converting.cs`) | 3.5; 6.2 |
| Information | the picture's information written along, as chosen; orientation normal; in the file, a sidecar or both; the place name in the description (`Converting.cs`) | 3.6; 6.2 |
| The dialog | Home > Edit, Convert; the list and the settings with a splitter; Convert and Cancel (`convert.js`, `convertdialog.js`) | 3.1; 6.3 |
| The list | each picture's original name and its destination, live; skipped and clashing ones marked | 3.1; 6.3 |
| Destination | type, folder and file name, each with Same; the folder checked; the name's tokens and extension | 3.2; 3.7; 6.3 |
| How to convert | the rows under the destination, each with a check, shown only when they can apply | 3.2; 6.3 |
| Presets | the last settings kept; saved as a named preset, picked from a list, deleted | 3.2; 6.3 |
| Names and clashes | the new names by tokens, a name already there, replacing an original (`ConvertOps.cs`) | 3.7; 6.3 |
| Running | off the window's thread, progress and Stop in the dialog, errors per picture in the Log | 3.8; 6.3 |
| Of a group (stacks) | the main picture, every file, or the files of one type, of a stack (plan 12) in the selection | 3.9; 6.3 |
| Conversion preview | the focused row converted in memory, in a pane right of the settings (Preview), at 100 % on a click, and full screen | 3.12; 6.4 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Of a group (similarity) | the same for a group of a grouped pane | plan 20 | 3.9 |
| Tests | the rest of 3.10: a HEIC and a RAW with a turned sidecar converted in the test copy, the place name in the preview, a PC without the HEIF extension | -- | 3.10 |

## 3. Details

### 3.1 Where it is offered and how it looks

- For the *selected* items that are pictures (not the focused one alone); with one picture selected, for that one.
  Videos and folders in the selection are left out, and the dialog says how many were.
- On the ribbon at Home > Edit, beside the turns. [Its key: not yet decided.]
- A modal floating window, as the other dialogs (`dialogWindow`): floating only, not a docked pane. Resizable, its
  first size its smallest, its size kept (plan 15 3.1).
- **Sides with splitters**: the list on the left, the settings in the middle, and the conversion preview on the right
  (3.12) when shown. The splitters' places are kept with the window's size. Dialogs have no splitter yet (the
  frame's splitters are the dock's, `areaSplitter` in `app.js`); these are Imostra's own, in the dialog.
- **Preview**, a toggle button above the settings: shows or hides the preview pane, the window growing or shrinking
  by its width; its state kept with the dialog's settings.
- **The list**: one row per picture to convert, in the selection's order, two columns:
  - **Original**: the file name;
  - **Destination**: the folder and file name it will be written to; only the file name when the folder is the
    picture's own. A destination too long for the column starts with `...`, its end (the name) always shown; the
    whole path in the row's hint.
  - Updated live while the destination (3.2) changes. A row that is skipped (a RAW with type Same), that clashes
    with a file there or with another row, or that replaces its original, is marked, the reason in its hint.
  - Under the list: how many will be written, replaced and skipped; and for the focused row what it becomes
    (`4032 x 3024 -> 2000 x 1500, JPEG 85`).
  - A click on a row (or the arrows) focuses it: the preview pane shows that picture converted (3.12).
- **Under the settings**: the preset (a list of the saved presets, "Web 2000 px", "Mail 1024 px"; Save as preset, a
  name asked; Delete), then **Convert** and **Cancel**. Picking a preset fills every setting; a setting changed
  afterwards is just a change, the preset stays as saved. Convert is disabled while a setting is not understood (a
  folder name that cannot be, a size of 0, a slash in a file name), the setting marked.
- The last settings are always kept as the Rename dialog's are (plan 15), in the settings; the presets beside them.

### 3.2 The settings

Top to bottom on the right side; first where the pictures go, then how they are converted.

**Where to**

1. **To**, a check **Same** (on by default): each picture keeps its own type. A RAW cannot be written (Imostra
   writes no RAW): with Same and a RAW in the selection, a warning under the row that RAWs are skipped, and those rows
   marked in the list. Unchecked: **Type** appears, a list of every type Imostra writes (JPEG, PNG, TIFF, WebP, HEIC,
   AVIF, JPEG XL, BMP, GIF; 3.3).
2. **Same folder**, a check (on by default): each picture is written in its own folder. Unchecked: **Folder**
   appears, an edit box with a Browse button and the last folders in its list, typed or picked. Checked as typed:
   a name Windows can make (no `< > : " | ? *`, no reserved names as `CON`), on a drive or share that is there; a
   folder that is not there is fine, and made when Convert starts. A folder without a drive or share (`converted`,
   `web\small`) is taken inside each picture's own folder. A path to a file, or a drive that is not there: marked,
   and Convert disabled.
3. **Filename**, a check **Same** (on by default): each picture keeps its name, the extension the type's. Unchecked:
   **File** appears, an edit box taking the Rename dialog's tokens (`renamer.js`: `$B` the name, `$N` the name with
   its extension, `${Date taken:yyyyMMdd}`, `${Date created:yyyyMMdd}`, a counter as `$01`), with its list of tokens.
   It is a file name only: a `/` or `\` is refused, the box marked. An extension typed that does not fit the type
   (`$B.png` written as JPEG): a warning under the box that the type's extension is added (`IMG_0412.png.jpg`); one
   that fits (`.jpg`, `.jpeg` for JPEG) is kept as typed.
4. **If it is there**: Ask, Number it (`name (2)`), Skip, Replace (3.7).

The list on the left follows every change of these at once.

**How to convert**

Every setting here has a check, so it is on or off:

- **Off**: the picture is left as it is in that respect: its own quality (3.3), size, information and dates; a RAW
  developed; of a group, its main picture.
- **On**: the setting's controls appear and apply.
- **A group box for a setting with settings of its own**: the main setting's check is in the box's header, its own
  settings inside the box (Size: its kind and Never larger; Information: what goes along, Place name, Where).
  Off, the box shows its header only. A setting without settings of its own is a check with its value beside it
  (Quality).
- **Shown only when it can apply**: a setting is in the list only when a picture of the selection, written as the
  destination's type, can use it. The JPEG quality shows when a picture can become a JPEG: To set to JPEG, or To Same
  with a JPEG in the selection; PNG's settings when one can become a PNG; RAW only with a RAW in the selection; Of a
  group only when the selection holds a group (3.9): in a pane that is not grouped and with no stacks, it is not
  shown. The list of settings follows the destination at once, as the list on the left does.

5. **Quality** (JPEG; and WebP, AVIF, HEIC, JPEG XL when written): its value from the settings' default, editable
   whenever shown (3.3).
6. **The type's other settings**, one check each (3.3): chroma subsampling, progressive (JPEG); compression,
   interlaced (PNG); compression (TIFF). Off: Magick.NET's default for that type.
7. **RAW**: Developed; Embedded preview (the camera's own JPEG in the RAW); Both (two files, the preview's name with
   a postfix, `_preview` by default, changeable in the row). Off: developed.
8. **Of a group**: for a group in the selection (3.9): The main picture (the one the pane shows for the group);
   Every file; Only the files of a type (a list of the types in the groups: RAW, JPEG, HEIC, ...). Off: the main
   picture.
9. **Cut**: Off each edge (top, right, bottom, left, in px or %); To a shape (1:1, 4:3, 3:2, 16:9, or typed as
   `w:h`), centred, following the picture's orientation (3.4). Before the size. Off: nothing cut.
10. **Size**: Percentage; Width; Height; Width and height (stretched or fitted, a choice); Long side; Short side; Fit
    within a box (w x h). A check **Never larger**: a picture already smaller stays its size. Resampling: the high
    quality one by default (3.4). Off: its own size.
11. **Information** (a group box): what goes along: All but the GPS place, or None; **Place name** (a group box of its
    own): the picture's place name ("Town, Country") written into a field of the description (Title, Subject or
    Comments; Comments by default), Replace, Start with it or Append (Append by default); **Where**: In the file, In a
    sidecar (.xmp), or Both. The colour profile kept (3.6). Off: all of it, in the file, no place name added.
12. **Dates**: now. Off: the original's dates (the setting the Turn uses, plan 13).

### 3.3 Formats, their settings and the quality

Every format is decoded by Magick.NET (3.11), and written by it but for HEIC, so the formats are the same on every
PC. What Windows has differs per PC: on the development PC (2026-12-02, by creating each WIC encoder) JPEG, PNG, TIFF,
BMP, GIF, JPEG XR and HEIF could be made, WebP could not (`WINCODEC_ERR_COMPONENTNOTFOUND`), and a JPEG XL encoder was
registered as a Store extension; that is why Convert does not use Windows' encoders for the others.

**HEIC** is the exception: Magick.NET reads it but cannot write it (it bundles no HEVC encoder: "no encode delegate
for HEIC", Magick.NET 15.1.1 on 2026-12-04). HEIC is written through Windows' HEIF encoder (WIC) where it is
installed, and is in the Type list only on a PC that has it. That encoder writes the pixels only, so a HEIC's
information always goes into a sidecar (.xmp) beside it, whatever Where says (3.6).

Per format, its settings:

- **JPEG**: quality, chroma subsampling (4:2:0, 4:2:2, 4:4:4), progressive.
- **PNG**: compression level; interlaced or not.
- **TIFF**: compression (none, LZW, ZIP).
- **WebP**, **AVIF**, **HEIC**, **JPEG XL**: quality, or lossless (AVIF: as near lossless as it gets, 6.2).
- **BMP**, **GIF**: none. GIF: 256 colours, said under the list.

Which settings Magick.NET really takes per format: [not yet checked].

**The quality** (lossy types), a check with a value, shown only when a picture can become such a type (3.2):

- The value comes from the settings' default (Settings > Convert, JPEG quality, 90), and is editable whenever shown,
  on or off.
- **On**: every picture written as that type is re-encoded at the value.
- **Off**: no loss that is not needed:
  - a JPEG to JPEG with only a cut whose top and left edges lie on whole blocks, or nothing but the information
    changed: done without loss by libjpeg-turbo (`LosslessJpeg.Cropped`, plan 13);
  - a JPEG that must be re-encoded (a size, a cut off the block borders): at its own quality, estimated from its
    quantization tables (an estimate plan 20 3.7 uses as well);
  - WebP, JPEG XL: lossless; AVIF as near lossless as it gets (no channel more than one level in 255 off); HEIC at
    the highest quality Windows' encoder has (its ImageQuality 1.0, not bit for bit);
  - a picture that is no JPEG (a PNG, TIFF, HEIC or RAW, with no JPEG quality of its own) to JPEG: at the value.
- The line under the list says which: "JPEG 90" or "JPEG 87 (its own)".

### 3.4 Cut and size

- Worked out per picture, after it is turned upright (3.5): first the cut, then the size, so "to 16:9, long side
  1920" gives 1920 x 1080 from a landscape picture.
- **A shape follows the orientation**: 16:9 on a portrait picture is 9:16, so a portrait picture stays portrait.
- Off each edge in %: of that side's length. A cut that leaves nothing: that picture is skipped with the reason.
- Size from percentage, width, height, sides and box: whole pixels, rounded; the proportions kept except with
  Width and height stretched.
- Scaling and cutting through Magick.NET, a high quality filter (Lanczos) by default. [Memory for a large RAW
  developed at full size: not yet checked.]

### 3.5 Reading the picture

- Every picture read whole at full size through Magick.NET (3.11).
- **A RAW**, as the RAW row says: **developed** by Magick.NET's RAW decoder (LibRaw), so it does not need the Raw
  Image Extension; its **embedded preview**, the camera's own JPEG kept in the RAW, written as it is when no cut or
  size asks for more (no loss); or **both**, two files. Magick.NET gives the embedded preview as the profile
  `dng:thumbnail` when read with the define `dng:read-thumbnail` (checked on 2026-12-04 on an MRW).
- **Upright, always**: turned by the sidecar's orientation when there is one, else the file's own (as
  `RawOrientation.Make` and `Turn` do), and written that way.
- Read at the lowest rank of the reading priorities (plan 06), after everything the window shows.

### 3.6 Information

- All of it: the metadata blocks copied (EXIF, XMP, IPTC) through Magick.NET's profiles, as far as the target format
  holds them (a PNG holds XMP and EXIF chunks; a BMP none: said under the list). A RAW's .xmp sidecar values
  (title, rating, keywords: plan 14) go into the new file's XMP, over the RAW's own.
- The orientation written as normal, the pixels being upright; the picture's width and height in EXIF set to the new
  size.
- All but the GPS place: as All, the GPS block left out.
- None: nothing but what the format needs.
- The colour profile (ICC) copied when the target holds one; no conversion between colour spaces.
- **Where**: In the file (as above); In a sidecar, a `.xmp` beside each new file holding the information, the file
  itself then carrying only what its format needs; Both. A type that holds no information (BMP, HEIC as Windows
  writes it) gets it in a sidecar only, said under the list.
- **A sidecar** holds the picture's XMP with the EXIF's main values added where the XMP has none of its own (date
  taken, camera, exposure, GPS position, author, copyright, title, comments, tags), so the information a file cannot
  keep is not lost.
- **The place name in the description**: the name `Places.Find` gives for the picture's GPS position (plan 08 3.6:
  "Town, Country", a name kept in the media store first, asked of OpenStreetMap only when going online is allowed,
  App > Internet), written into the field chosen (Title, Subject or Comments; Comments by default), as chosen:
  - **Replace**: the field becomes the place name;
  - **Start with it**: the place name on a line of its own before what the field holds;
  - **Append** (the default): the place name on a new line after what the field holds.
  - A field that is empty gets the place name alone. One that already starts with it (Start with it) or ends with it
    (Append) is left as it is, so converting twice does not add it twice.
  - It goes where Where says: into the file, the sidecar, or both. A sidecar holds every field it can be written into
    (Subject too, in Imostra's own XMP name, XMP having no standard one), and the place also in fields of its own:
    its town and country (`photoshop:City`, `photoshop:Country`, split at the name's last comma). The file gets the
    description field only, no other fields added to its EXIF.
  - With All but the GPS place, the coordinates are left out but the place name in the description stays: a picture
    can say where it was without its exact spot.
  - A picture without GPS, or whose place name cannot be found (offline and not kept): its field left as it is, the
    row's hint saying so, and counted under the list.
  - Place names are looked up before the pictures are written, as Nominatim allows (one a second, pictures nearby
    sharing a kept name), with the run's progress; [time for many pictures in many places: not yet calculated].

### 3.7 Names and clashes

- A new name comes from the File box through the Rename dialog's token engine (`renamer.js`), run per picture, with
  the counter over the selection in its order; with Filename Same, the picture's own name. The extension is the
  type's (`.jpg`, `.png`, `.tif`, `.bmp`, `.gif`, `.heic`), added as 3.2 says.
- A folder that is not there (typed, or inside each picture's folder): made when Convert starts, without asking.
- A name already there (or made twice by the tokens): as If it is there says. Ask asks once per name with "for all"
  (the frame's conflict question for copying). A prefix, postfix or counter in File puts the new files in the same
  folder beside the originals without any clash.
- **Replacing an original**: the same folder, name and type as the original (a JPEG made smaller under its own
  name). Asked once for the whole run, listing how many originals will be replaced; confirmed, each original goes to
  the Recycle Bin before its new file takes the name. Refused, those pictures are skipped.

### 3.8 Running

- On the host, off the window's thread (plan 01 3.13), one picture after the other; the bottom bar's progress as a
  copy has it, with Cancel. Cancel stops after the picture being written; a half-written file is removed.
- Each picture written to a temporary name in the destination, then moved to its name, so a failed write leaves
  nothing (and an original to be replaced stays until its new file is whole).
- At the end, in the status line: written, replaced, skipped and failed, the failures with their reasons in the Log.
- The panes showing the destination see the new files through their folder watch; nothing else to do.

### 3.9 The files of one group

A group is one item in the selection: a stack of plan 12 (a JPEG with its RAW, the files of one name, a burst), and,
once plan 20 is built, a group of a grouped pane (plan 03 3.15), made by the similarity level the user set for the
folder (plan 20 3.14, 3.15). Selected as one item, converting all of its files gives the same picture more than once.
The Of a group setting says what of it is converted: the main picture (the one the pane shows for the group: for a
JPEG with its RAW the JPEG, for a group of similar pictures its best or the one chosen by hand), every file, or only
the files of a type (only the RAWs, so each is developed as the RAW setting says). A RAW in a group follows the RAW
setting as any RAW does. A selection with no group in it (a pane not grouped, no stacks): the setting is not shown,
and each file is converted as it is.

### 3.10 Tests

- Unit (xUnit, as `TurnTests`): size and cut worked out (percentages, sides, box, a 16:9 shape on a portrait picture
  giving 9:16, Never larger, a cut that leaves nothing); names from tokens with the extension replaced, a wrong
  extension kept with the type's added, a `/` or `\` refused; the folder checked (a name Windows cannot make, a path
  to a file, a drive that is not there, a folder without a drive taken inside each picture's folder, a folder not
  there made on Convert); the list's destination (only the name in the picture's own folder, `...` in front when too
  long) following each change; a name already there with each choice; replacing an original (asked once, to the
  Recycle Bin, refused skips); a JPEG to JPEG with a block cut and quality unchecked unchanged in its other pixels
  (lossless), with a size at its own quality, with quality checked at that quality; PNG to JPEG with quality unchecked
  at the quality shown (the settings' default when untouched); a picture with orientation 6 written upright with
  orientation normal; no sidecar unless asked, the information in a sidecar only or both as Where says; the place name
  replacing a field, put on a line before its text, appended on a new line after it, not added twice, the field left
  as it is for a picture without GPS, the place name kept while the GPS coordinates are left out; the information
  kept, the GPS left out; a RAW skipped for type Same, its row marked; a group (a stack; a group of a grouped pane)
  converted as each Of a group choice, the setting not shown for a selection without a group; a group box's settings
  shown only when its header's check is on; the preview of the clicked row matching the file written with the same
  settings, following a change of a setting, shown and hidden by its button, and full screen; every setting off
  leaving the picture as it is in that respect; a setting shown only when it can apply (the JPEG quality with To JPEG,
  with To Same and a JPEG selected, not with To Same and only PNGs selected); Cancel removes the half-written file.
- The test copy (`D:\prive\_TestImg`): a HEIC, a RAW with a turned sidecar (developed, its preview, both) and a burst
  converted to JPEG at a long side of 2000 into a subfolder, checked by size, orientation and the information panel;
  a preset saved and picked; the same on a PC without the HEIF extension.

### 3.11 Imostra's own codecs, for converting and showing

- **Why**: what Windows decodes and encodes depends on the PC: the HEIF, WebP, AVIF, JPEG XL and RAW codecs are Store
  extensions, installed or not; WebP has no encoder in Windows at all (3.3). Imostra shows and writes the same formats
  on every PC.
- **What**: Magick.NET (ImageMagick for .NET, the Q16 build so 16-bit pictures keep their depth), bundled with
  Imostra, holding the decoders and encoders of every format offered and LibRaw for the RAWs; libjpeg-turbo stays for
  the lossless JPEG transforms (plan 13). Measured on 2026-12-04 with Magick.NET 15.1.1 (ImageMagick 7.1.2-36): it
  reads JPEG, PNG, TIFF, WebP, HEIC, AVIF, JPEG XL, BMP, GIF and the RAW types (ARW, CR2, CR3, DNG, MRW, NEF, ORF, RAF,
  RW2); it writes all of these but HEIC and the RAWs; its native library (`Magick.Native-Q16-x64.dll`) is 24 MB.
- **One place that picks**: per format and use, which codec reads it and which writes it, in one class on the host:
  - Convert and plan 20's fingerprints: Magick.NET always, so the result is the same on every PC; writing HEIC:
    Windows' HEIF encoder (3.3);
  - lossless JPEG transforms: libjpeg-turbo;
  - showing: Windows' codecs and thumbnail handlers where Windows has them (as now), Magick.NET where it has none.
- **Showing**: the thumbnails (`Library.Thumb`), the preview's picture (`RawOrientation.Picture`) and full screen's
  (`MediaServer.FileAnswer`, `RawOrientation.Make`) take a picture from the picking class when Windows has no codec
  for the file, so a HEIC, AVIF, JPEG XL or RAW shows on a PC without the extensions. What the browser shows itself
  (JPEG, PNG, GIF, WebP, AVIF) stays the browser's.
- **The media types**: `MediaTypes` (built from the codecs Windows has) adds the formats Magick.NET reads.
- **About**: lists Magick.NET and ImageMagick (and the libraries they hold) with version and licence, as it lists
  libjpeg-turbo. Imostra stays free to give away: the libraries are credited in About and their notices ship with it
  (`licenses\Magick.NET`).

### 3.12 The conversion preview

- **What it shows**: the focused row's picture as it will be written, with every setting as it stands: decoded,
  upright, cut, sized, and encoded in memory at the type and quality chosen, then decoded again, so compression shows
  as it will be. Nothing is written to disk.
- **Where**: the preview pane right of the settings (3.1), the picture fitted; a click or the wheel zooms to 100 %
  and pans, as the preview does elsewhere. Under it: the new dimensions, type and quality, the file size the encoding
  gave, and the description field as it will be written when a place name is added. For a RAW with Both, the
  developed picture and its embedded preview in turn (a button).
- **Full screen**: a button on the pane (and Enter in the list) opens the result in Imostra's full screen (plan 08),
  zoom and pan as there; Esc back to the dialog. Full screen takes items by path through the media server; the
  converted result is served from memory under an id of its own [how: not yet checked].
- **Live**: made again when the focused row or a setting changes, off the window's thread at the lowest reading
  priority (plan 06), a change while it is being made stopping it and starting over; the pane shows the last result
  dimmed until the new one is there. [Time for a large RAW developed at full size: not yet calculated.]
- **Skipped rows**: a row that will be skipped shows the reason in the pane, no picture.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 Own codecs and showing

- `src/Media/Codecs.cs` is the one place that picks: `Read` (the whole picture upright, for Convert and plan 20),
  `RawPreview` (a RAW's embedded JPEG, the profile `dng:thumbnail` read with the define `dng:read-thumbnail`),
  `RawOwnOrientation` (tag 274 from the RAW's TIFF header, through `RawOrientation.OrientationOffset`), `Picture` (for
  showing) and `WriteTypes` (HEIC only when WIC can make its HEIF encoder, `GUID_ContainerFormatHeif`).
- Showing: `RawOrientation.Make`, which every thumbnail, preload, preview and full screen picture passes through, asks
  `Codecs.Picture` when Windows gives nothing (`Thumbnails.Make` asks Windows with ThumbnailOnly, so a type without a
  codec gives null). Magick.NET's picture comes back with the own orientation it was turned by, so a sidecar's turn is
  put on top of the right one (Windows' own reading would say 1 for a RAW it cannot read).
- A RAW is shown from its embedded preview when that is at least the size asked, turned by the RAW's own orientation;
  else developed by LibRaw, which turns it itself. A JPEG is decoded smaller through the define `jpeg:size`.
- `MediaTypes` adds `Codecs.ReadExtensions` to Windows' decoders, so a type Magick.NET reads shows on every PC.
- About lists Magick.NET with its ImageMagick version; the package's `Notice.txt` (the licenses of Magick.NET,
  ImageMagick and every library they hold) is copied to `licenses\Magick.NET`.
- Package: `Magick.NET-Q16-x64` 15.1.1.
- Tested: `CodecsTests` (the formats read, the write types, a picture with orientation 6 read upright and made small,
  a RAW from its preview and developed, what cannot be read giving nothing); `RawOrientationTests` and the full suite
  as before (one known flaky test, `SidecarTests.EveryField...`, failed in the parallel run and passed alone).

### 6.2 The conversion on the host

- `src/Media/Converting.cs` does one picture: `How.From` reads the dialog's settings (JSON, a setting that is off left
  out); `CutRect` and `SizeOf` work out the cut and the size (pure, tested on their own); `Make` gives the new picture
  in memory (for the conversion preview); `Write` puts it on disk. HEIC goes through `src/Media/Heic.cs` (the picture
  as a lossless PNG in a temporary file, WIC's HEIF encoder, its ImageQuality option).
- Reading: upright by the sidecar's orientation when it differs from the file's own (the turn worked out as
  `RawOrientation.Make` does), else by the file's own; a RAW developed or from its embedded preview.
- Without loss: a JPEG kept a JPEG with quality unchecked, nothing sized, no turn needed, its information all in the
  file, and no cut or one whose top and left lie on whole blocks: the file's own bytes, or libjpeg-turbo's lossless
  crop (`LosslessJpeg.Region`, new: perfect or nothing). Otherwise a JPEG is encoded at its own quality (ImageMagick's
  estimate from the quantization tables).
- Quality unchecked for the other lossy types: WebP and JPEG XL lossless (checked bit for bit). **AVIF cannot be made
  lossless here**: quality 100 with full colour detail (`heic:chroma=444`) leaves a channel at most one level in 255
  off, from its YCbCr; that is what AVIF gets (measured on 2026-12-04).
- Information: all (Magick.NET keeps EXIF, XMP, IPTC and the colour profile; the orientation written normal; EXIF's
  pixel dimensions set to the new size), all but GPS (EXIF's GPS tags and XMP's exif:GPS values out), none (every
  profile but the colour profile out). A RAW's sidecar becomes the new file's XMP, its orientation taken out. Where:
  the sidecar is the XMP beside the new file (`name.xmp`, as Imostra's sidecars); sidecar only strips the file.
- HEIC: WIC encodes the pixels of the temporary PNG, which holds no information; the information goes into a sidecar
  always (unless None). Every sidecar is the XMP with the EXIF's main values put in (`WithExif`: date taken, camera,
  exposure, GPS, author, copyright, and the XP fields Windows writes Title, Comments and Tags into).
- A sidecar beside a new picture that is no RAW is read back (`Sidecar.Read(path, anyFile: true)`), so a place name
  appended in a sidecar keeps the text there.
- The place name: written through `InfoEdit.Write` (the file) and `Sidecar.Write` (the sidecar), the field's text read
  as stored (`FieldText`, InfoEdit.Read's value: Windows' shown text has line breaks as spaces, which would have
  flattened a field appended to). A sidecar has a Subject field (`imostra:Subject`, namespace
  `http://ns.imostra.app/1.0/`; also filled from EXIF's XPSubject), and gets the place's town and country
  (`photoshop:City`, `photoshop:Country`; `Converting.PlaceParts`). The GPS position: the sidecar's, else the file's EXIF.
- Writing: to `~imostra-<guid>.tmp` in the destination folder, then moved to its name; a file there is replaced only
  when the job says so, sent to the Recycle Bin first; the sidecar, the place name, then the dates (the original's,
  unless Dates is on). A RAW with Both writes two files, the preview's name with the postfix.
- Tested: `ConvertingTests` (cuts in px and %, shapes on landscape and portrait, every size kind and Never larger, the
  quality rules, a RAW with To Same refused, a picture with orientation 6 written upright, a JPEG made smaller at its
  own quality and a PNG at the value, a lossless block cut and an off-block cut, GPS left out and none, the sidecar
  only, WebP and JPEG XL lossless and AVIF within one level, HEIC through WIC, a HEIC's sidecar with the EXIF's values
  (no GPS without it, none with None), the dates kept or now, never over a file unasked, the place name rules, the
  place name in Comments and appended on a new line, appended in a sidecar keeping its text, into Subject in a sidecar with the town and country beside it, a RAW's developed picture,
  its preview and both). Replacing a file is not tested (it fills the Recycle Bin). The full suite: 405 passed.
### 6.3 The dialog, names and the run

- **Where the code is**: `src/web/convert.js` (the window's side: the pictures of the selection, a stack's files as Of
  a group says, each destination by the Rename dialog's token engine, the check against the disk; the action, its
  icon, and its run in a pane's own page through the frame's `PageActions`), `src/web/convertdialog.js` (the dialog in
  the frame's modal floating window, hooked into `paneHandlers.args`), `src/Media/ConvertOps.cs` (the host: the types,
  the folder checked, which destinations are there, the run). Frame files changed, each marked Imostra: `index.html`,
  `view.html` and `dialog.html` (their script tags), `settingrows.js` (Media > Converting, JPEG quality).
- **Kept**: the last settings, the presets, the window's size with the list's width, and the last folders (ten, the
  last first) are settings (`convertLast`, `convertPresets`, `convertSize`, `convertFolders` in settings.json), not a
  file of their own as the Rename dialog's renames.json.
- **The list**: its two columns sized by dragging the handle at the Original header's right edge (a double click shares
  the width out again), the width kept with the window's size. The destination's front cut off with `...` (CSS right to left, the path isolated), the whole in the
  row's hint with the reason it is marked. The line under the list shows for the focused row its type and quality
  ("JPEG (its own quality)"), not its dimensions: those are known only once the picture is read (the conversion
  preview will have them).
- **Filename Same** keeps the picture's own extension as written when it fits the type (`PICT3807.JPG` stays `.JPG`),
  so the original is replaced under its own name.
- **Names and clashes**: a name made twice by the tokens (a JPEG and its RAW, every file of a group) is always
  numbered, `name (2)`, whatever If it is there says. Ask is one question for all the files there (Yes: replaced, No:
  skipped), not one per name. Replacing originals is asked once, listing them. Folder's Browse is Windows' folder
  dialog (the frame's `pickFolder`).
- **Running**: the progress is in the dialog (a bar, the picture being written, Stop), not in the bottom bar: the
  dialog stays open showing per row what it gave (written, skipped, the error), so a failure is seen where it
  happened; the failures and notes go to the Log as well, the totals to the status line. After the run the dialog
  offers only Close; a new run starts from the dialog opened again. The dialog asks the host for the progress (a few
  times a second) instead of being told.
- **A replaced original's sidecar**: its orientation is taken out, the new picture being upright (else the picture
  would show turned twice). A file there and not to be replaced no longer leaves the temporary file behind.
- **Key**: none yet (3.1).
- Tested: `ConvertOpsTests` (the folder rules, a name numbered); the ribbon tests load `convert.js` beside the
  frame's files. The test copy, on a copy of D:\prive\_TestImg\stacktest: the button at Home > Edit, enabled for a
  pane with pictures selected; the dialog's rows following To, Folder (`small`), File (`$B_web`) and Of a group at
  once; the settings shown only when they apply (the RAW box only with a RAW written, Of a group only with a stack,
  the JPEG rows only for JPEG); 8 pictures written at a long side of 2000 with Never larger (the 400 x 300 ones kept
  their size, unchanged JPEGs copied byte for byte), the RAW developed and numbered; opened again, the files there
  asked about once and skipped on No; Of a group with only the RAWs, developed and its embedded preview both written;
  a preset saved; the settings and size kept in settings.json. The full suite: 409 passed.

### 6.4 The conversion preview

- **Host**: `ConvertOps.Preview` makes the focused row's picture with `Converting.Make` (the same code as the run) on an
  STA thread, one at a time; a preview asked while one is being made waits, and only the newest is made (the others
  answer stale). It is not run at plan 06's lowest reading priority but beside it, one at a time. The result is kept in
  memory (the last six) and served at `~media/converted?k=`: as it is when the browser shows the type (JPEG, PNG, GIF,
  WebP, AVIF, BMP), else decoded again and served as a PNG (TIFF, HEIC, JPEG XL). Under the picture: its size, type,
  quality, and the bytes it will take.
- **The description**: with a place name asked, the field as it will be written, from a place name already kept
  (the preview does not go online; a name not kept yet is said to be looked up on Convert).
- **Full screen**: full screen shows files, so the result is written to a temporary folder of its own
  (`%TEMP%\imostra-convert-preview`, emptied each time) and shown there, Esc back to the dialog; the only file the
  preview writes, never beside the pictures.
- **The pane**: the Preview button above the settings; the window grows or shrinks by the pane's width (a marked
  change in the frame's `PaneForm`: a resizable dialog may ask to grow, `grow` in its size message). The pane has a
  fixed width, no splitter of its own. Shown or not is kept with the last settings (not in a preset). A click shows
  100 % at the place clicked and back; dragged, it moves; no wheel zoom. For a RAW with Both, a button switches
  between its developed picture and its embedded preview. Enter in the list opens full screen.
- Tested: `ConvertOpsTests` (a TIFF preview at its new size, served as PNG, its file for full screen the TIFF itself and
  nothing beside the picture, a file that cannot be read giving why). The test copy: the pane shown and hidden (the
  window 900 and 1288 px wide), a JPEG without loss, the RAW developed (3272 x 2456) and its embedded preview
  (640 x 480), full screen of the result, a HEIC preview; the list's columns dragged narrower (stopping at the
  Original column's least width) and wider, the width there again after the dialog was opened again. Not yet tried: the description with a place name.
