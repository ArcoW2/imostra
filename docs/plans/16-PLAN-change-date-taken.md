# Plan 16: Changing the date taken of one or more pictures and videos

Status: partly executed; see Status.

- 2026-11-30: draft.
- 2026-12-15: partly executed: the in-place writer, the host's writing, the dialog, the ribbon button and menu item,
  saved changes, the unit tests; not yet tried in the running app.

Builds on plan 15 (the Rename dialog's date shift and base, `shiftDate` in `src/web/frame/renamer.js`; 3.10 there),
plan 11 (writing a picture's information through Windows' property store, `src/Media/InfoEdit.cs`, the files' dates
kept by setting) and plan 14 (a RAW's information in its .xmp sidecar, `src/Media/Sidecar.cs`, the setting RAW
changes). Foldex has nothing like it: this dialog is Imostra's own.

## 1. What the plan is about

A camera whose clock was off (never set after a new battery: 1900-01-01 or 2000-01-01; an hour off after summer time;
another time zone on a trip) gives its pictures a wrong date taken. Imostra sorts, groups (bursts, stacks) and names
pictures by that date, so they land in the wrong place among those of other cameras. The Rename dialog can now put a
corrected date in a name, but the date taken in the file stays wrong, and there is no way to change it for many
pictures at once.

## 2. The solution, in brief

A dialog, **Change date taken**, for the selected pictures and videos alike, from their context menu and the ribbon's
group for items. It asks step by step: the kind of change (a fixed value or a shift), which part (the date, the time or both), then the fixed date and time, or for a shift a base date and time (typed, taken from one of the files, or the oldest of them)
and either the new date and time it should become (the shift worked out) or the shift itself (the result worked
out). Checkmarks also set the files' created and modified dates, and other dates in the files, to the new date
taken. Under the settings a list with the columns Name, Old date/time and New date/time shows every file, live,
before anything is written. Change writes the new date taken in each file through Windows' property store, for a RAW in its .xmp sidecar as the setting
RAW changes says, off the window's thread. The files of one shot (a JPEG and its RAW, a stack) move together, as every
file moves by the same change. Changes can be saved under a name, picked again, edited and run; the dialog opens with
what it had when it last closed.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Fixed date and time | `date:` and `time:` in `shiftDate` (`renamer.js`), so the Rename dialog's token has them too | 3.2; 6.1 |
| In-place writer | EXIF dates in JPEG, TIFF, TIFF-based RAWs and MRW; XMP dates in their form; MP4/MOV header times; all in place (`DateWriter.cs`) | 3.7; 6.1 |
| Writing | per file the date taken, the other dates, the files' dates by the checkmarks, off the window's thread (`DateChange.cs`, op `datesChange`) | 3.3; 6.1 |
| RAW and sidecars | a RAW's date taken in its sidecar as `exif:DateTimeOriginal`, `xmp:CreateDate` and `photoshop:DateCreated` in step (`Sidecar.cs`) | 3.4; 6.1 |
| Into the originals | the dialog's checkmark: the RAW's EXIF date taken written in place | 3.4; 6.1 |
| After | each file read again by the media store, every window told (`mediaChanged`) | 3.5 |
| The dialog | kind, part, values, Take from's menu, How To and By, the checkmarks, the sortable list, Change (`datechangedialog.js`) | 3.1; 6.1 |
| Where offered | Home > Organize beside Rename (`ribbon.json`), the items' menu (`datechange.js`) | 3.1 |
| Saved changes | Predefined, Save, Delete; the last settings kept (settings `dateChangeLast`, `dateChangePresets`, `dateChangeSize`) | 3.1; 6.1 |
| Unit tests | `DateWriterTests`, `DateChangeTests`, `RenamerTests.AFixedDateOrTime` | 3.6; 6.2 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Tried in the app | the dialog opened from the ribbon and the menu, docked and paged panes, a change written and seen in the panes | -- | 3.6 |
| Real files | the writer on copies of real files: a camera JPEG, the GoPro MP4, a RAW (MRW, NEF), read back by Windows and another program | -- | 3.6 |
| GoPro companions | a video's `.THM` and `.LRV` moved with it when grouped with it | `.THM` and `.LRV` as a shot's files (plan 12) | 3.3 |

## 3. Details

### 3.1 The dialog

- Opened for the selected items (the *selected* ones, not the focused one alone) that are pictures or videos; with
  one selected, for that one. Pictures and videos are handled alike, also mixed in one selection.
- Offered as "Change date taken..." in the context menu of pictures and videos and in the ribbon's group for items,
  beside Rename (the ribbon's layout is plan 05's). No key.
- A modal floating window of its own, as the Rename dialog (plan 14 3.7 of Foldex, `dialogWindow`): floating only, not
  a docked pane, as every dialog. Resizable, its first size its smallest, its size kept, as the Rename dialog (plan 15
  3.1).
- Rows, top to bottom; a row shows only when the choices above it call for it:
  1. **Predefined** and **Save**, as the Rename dialog's (`renamedialog.js`): picking a saved change fills in every
     setting below; they can then be edited and run with Change; Save stores the settings under a name (an existing
     name is overwritten).
  2. **Kind**: Fixed date/time, or Shift date/time.
  3. **Part**: Date, Time (checkmarks; at least one).
  4. Fixed: **New date** and/or **New time**, as Part says. The file's other part stays: a fixed date keeps each
     file's time, a fixed time keeps each file's date.
  5. Shift: **Base date** and/or **Base time**, as Part says, then one button, **Take from**, with a drop-down menu
     (the frame's menu: a second click on the button closes it; one menu open in the window):
     - **Focused file**: the date taken of the row focused in the list (row 8) fills them in;
     - **Oldest file**: the oldest date taken of the files to be changed fills them in (files without a date taken
       left out; none has one: the item is off). The base filled in can still be edited. When the dialog opens, it
     holds the base it had when it last closed; only at the very first open, with nothing kept, the focused item's
     date taken (the one the cursor was on in the pane, if it is among the selected), else the first file's.
  6. Shift: **How**, one of two:
     - **To**: a **New date** and/or **New time** for the base; the shift is worked out and shown beside it
       (`+1 day 2 h 13 min 5 s`, or back).
     - **By**: the shift itself, as Part says: years, months, days for the date; hours, minutes, seconds for the
       time; each forward or back. The base's result is worked out and shown beside it.
     A time shift that passes midnight moves the date with it, as the clock does (23.30 an hour on is 00.30 the next
     day), also with Part Time alone.
  7. **Checkmarks**: "Also set the created date", "Also set the modified date", each setting that date of the file to
     its new date taken; "Also change the other dates in the file", moving them by the same change (3.3). Off by
     default. With them, only when the setting RAW changes says a sidecar and the files hold a RAW: "Write in the
     original files, not in a sidecar" (3.4). Off by default.
  8. **The list**, under the settings: the columns **Name**, **Old date/time**, **New date/time**, every file, live
     with each setting changed, its columns as wide as their content (as the Rename dialog's).
     Sortable by any of the three columns: a click on a column's head sorts by it, a second click turns the order
     (ascending, descending), an arrow in the head shows which. By Name, ascending, at the first open; names in the
     panes' natural order (the dialog's `collator`, numbers as numbers); a file without a date taken last in either
     order of a date. The sort is kept with the last settings. A file without a date
     taken: changed by a fixed date and time (Part both), else marked and left as it is. A setting not filled in or not
     valid: said beside it, nothing changes until it is.
  9. **Change** and **Cancel**.
- The last settings (every row's, the size) are kept when the dialog closes, by Change or Cancel, and it opens with
  them the next time, the base and "Write in the original files" included, as the Rename dialog (plan 15 3.11). A
  saved change (Predefined, row 1) holds them too. Kept with the saved changes in a file of their own in the data
  folder, `datechanges.json`, as the Rename dialog's `renames.json`.

### 3.2 One calculation

- The dialog's settings become the parts of a date token's shift (plan 15 3.10): Fixed gives `date:` and/or
  `time:`; Shift To gives `base:<base>=<new>`; Shift By gives `year:`, `month:`, `day:`, `hour:`, `minute:`,
  `second:`. The new date is then `shiftDate` of `renamer.js`, the same function the Rename dialog uses for
  `${Date taken;...}`, so a name and a date taken changed alike agree to the second. It moves the date as the clock
  reads (a summer time change in between does not move it an hour).
- The page works out every new date (it has the dates already, read with the other values the panes ask for) and
  sends the host the new value per file; the host writes values, it does not calculate.
- A fixed date or time: `date:2026-05-01` sets the date and keeps the time; `time:09.30` (`09.30.15` with seconds)
  sets the time and keeps the date; both set both. Added to `shiftDate` (a frame file, marked `// Imostra:` as the
  shift is), so the Rename dialog's date token understands them too. Parts are applied in their order, so
  `date:2026-05-01;hour:-1` sets the date, then moves an hour back.
- Sub-seconds (`src/Media/SubSec.cs`): kept as they were, so the order of a burst's shots stays; a fixed time keeps
  them too.

### 3.3 Writing

- `InfoEdit.SaveMany` per file, one file at a time, off the window's thread (nothing waits on the disk, plan 01 3.13):
  a picture's `System.Photo.DateTaken`, a video's `System.Media.DateEncoded` [not yet checked: whether that is
  what Imostra reads as a video's date taken; whether Windows' MP4 property handler writes `System.Media.DateEncoded`; whether it
  reads and writes it as UTC, as MP4 keeps it, or as local time; GoPro and other cameras write local time there.]
- The files' created and modified dates: a checked checkmark sets that date to the file's new date taken; an
  unchecked one leaves it as the setting "Keep the files' dates when saving information" says (plan 11 3.7).
- Other dates in the file, by their checkmark, each moved by the same change as the date taken (a fixed value: set
  to the new date taken). Which dates a file can have:
  - a picture: EXIF `DateTimeDigitized` and `DateTime` (the last edit), XMP `xmp:CreateDate`, `xmp:ModifyDate`,
    `photoshop:DateCreated`;
  - a video (MP4, MOV): the QuickTime `CreateDate` and `ModifyDate` of the file, and of each track and its media.
  All of them are moved. Windows' property store shows none of them (a JPEG's only writable date is
  `System.Photo.DateTaken`, an MP4's `System.Media.DateEncoded`; measured on copies on 2026-12-14), so Imostra writes
  them itself, in place (3.7). A file of a kind the in-place writer does not know: its other dates listed after as
  not written; its date taken is still changed.
- The GPS date and time is never changed, by any kind or checkmark: a picture's EXIF `GPSDateStamp` and
  `GPSTimeStamp`, a video's GPS times in its telemetry (a GoPro's GPMF track). It comes from the satellites, not from
  the camera's clock, so it is about right whatever the clock said (off only by the time between the GPS fix and the
  shot).
- A file Windows cannot write (read-only, a type without a writable date taken, locked): left as it is and listed
  after, with Windows' message, as the information panel's Save does.
- A video's companions: a GoPro video comes with a `.THM` (a small JPEG) and an `.LRV` (a low-resolution MP4) of the
  same name. When the pane groups them with their video as one shot's files (plan 12), they move with it, as a JPEG
  with its RAW: their date taken and, by the checkmarks, their file dates. One that cannot be written (a `.THM`
  without a writable date taken) is listed after, as any file Windows cannot write; its video is still changed.
  Imostra does not know them yet (no code names `.thm` or `.lrv`): plan 12's shot gets them first. [not yet checked:
  whether Windows writes a date taken into a GoPro `.THM`, and `System.Media.DateEncoded` into an `.LRV`.]

### 3.4 RAW and sidecars

- A RAW: as the setting RAW changes says (plan 14 3.1). In the sidecar (default): the date taken written in its .xmp
  as `exif:DateTimeOriginal` (and `xmp:CreateDate`, `photoshop:DateCreated` when the sidecar has them, so other programs
  agree) [which of these the RAW editors read first: not yet checked], and read back from there wherever Imostra shows
  a RAW's date taken (`Sidecar.Fields` gets the date; `Sidecar.Overlay` then shows it). In the RAW itself: when the
  setting says so, or for this change when the dialog's "Write in the original files, not in a sidecar" is checked
  (the setting itself unchanged). Windows writes into no RAW (the setting's own text in
  `src/defaults/settings.json`), so the in-place writer (3.7) writes the RAW's EXIF dates; a RAW it does not know is
  listed as not written and its sidecar is left as it was.
- A sidecar of its own (B1.xmp beside B1.jpg) has no date taken of its own (plan 15 3.5) and needs no change.

### 3.5 After

- A file written is dropped from the media store (`Library.InfoWritten`, as the information panel's Save), so its date
  taken, its place in a sorted pane, its burst and stack are read again. The panes showing it update as for any file
  changed.

### 3.6 Tests

- Unit: the shift's parts read (each unit, several parts, a base with and without a time, a part not understood) is plan 15's
  `RenamerTests` already; here the writing: a JPEG's date taken written and read back, its file dates kept; a RAW's in
  its sidecar and read back through the overlay; a read-only file reported, nothing else stopped.
- In the test copy (D:\prive\_TestImg, copies only): turntest's pictures an hour back, the list before and after,
  the columns and the sort after Change; withRaw's RAW and JPEG a day on, both moved alike, the RAW's in its .xmp;
  a camera at 2000 moved to 2026 by a base.
- Unit: `date:`, `time:` and both, alone and with a shift after them; the Rename dialog's token with them.
- Unit: the dialog's settings turned into a shift's parts and back (3.2): Fixed with Date, Time, both; Shift To and
  By with Date, Time, both; a time shift over midnight moving the date; the shift shown for To, the result shown for
  By.
- The dialog: each row shown only when its choices call for it; Take from's menu: Focused file with a focused row, Oldest file with
  files with and without a date taken and off when none has one, the menu closed by a second click on its button; the base
  filled in then edited; the base at the next open as it was left, at the very first open from the focused item,
  else the first file; the list's three columns live with every change; sorted by each column both ways, files without a
  date taken last, the sort back at the next open; a new setting re-sorting by the New date/time when that is the
  sort.
- Other dates in the file: each one moved and read back; with the checkmark off, all unchanged.
- The in-place writer: on copies of a JPEG, a TIFF, a RAW (`D:\prive\_TestImg\stacktest` PICT3807.MRW and others at
  hand), an MP4 (`GX010450.MP4`): each date moved, read back, the file's size unchanged, its pixels or its video
  playing as before; both byte orders; an MP4 with a version 1 `mvhd`; a file it cannot parse left untouched.
- The GPS date and time: unchanged after every kind of change, with every checkmark on. Needs pictures with a GPS
  date and time: none in D:\prive\_TestImg (a scan of their EXIF on 2026-12-14 found no GPS position).
- Videos: an MP4's date taken written and read back, also on a copy of a GoPro file
  (`GX010450.MP4`); compared with Windows Explorer's Media created, so local time and UTC agree.
- The checkmarks: created and modified set to the new date taken; unchecked, kept as the setting says.
- Into the originals: shown only with RAW changes on a sidecar and a RAW among the files; off at the very first open, then as it was left and as a saved change holds it; checked,
  the sidecar left alone and each RAW written or listed as not written; the setting unchanged after.
- Saved changes: saved, picked, edited and run, the base and "Write in the original files" with them; the dialog
  reopened shows the last settings, after Change and after Cancel.

### 3.7 The in-place writer

`src/Media/DateWriter.cs`: the dates Windows does not write, overwritten where they stand, so the file keeps its
size and layout and nothing is encoded again. Run after the property store's write (which may move the metadata).
Every value is read before anything is written and then set to that old value moved by the file's change (its new
date taken minus its old one, on the clock), so a field the property store already wrote (an MP4's `mvhd` creation
time is its `System.Media.DateEncoded`) is not moved twice.

- EXIF (JPEG's APP1, TIFF, TIFF-based RAWs such as NEF, CR2, ARW, DNG, ORF, PEF): the IFDs walked, both byte
  orders; `DateTime` (0x0132), `DateTimeOriginal` (0x9003), `DateTimeDigitized` (0x9004) are 20 bytes of ASCII
  (`yyyy:MM:dd HH:mm:ss` and a NUL) and are overwritten with the new value of the same length. `SubSecTime*` and
  `OffsetTime*` left as they are; the GPS IFD never touched.
- XMP (a JPEG's XMP packet, a sidecar): `xmp:CreateDate`, `xmp:ModifyDate`, `photoshop:DateCreated`,
  `exif:DateTimeOriginal`, `exif:DateTimeDigitized`, written in the form they had (with or without seconds, fraction
  and zone), so the length stays the same; a value whose new form would differ in length: listed as not written.
- MP4 and MOV: the `moov` box's `mvhd`, each `trak`'s `tkhd` and `mdhd`: creation and modification time (version 0:
  32 bits, version 1: 64 bits, seconds since 1904-01-01 UTC), moved by the same amount as the date taken.
- A file the writer does not know or cannot parse: nothing written, listed as not written. Every write is read back;
  the file's own created and modified dates kept as 3.3 says.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 What differs from the plan

- The last settings and the saved changes are settings (`dateChangeLast`, `dateChangePresets`, `dateChangeSize` in
  `settings.json`), as Convert keeps its own (plan 19), not a file `datechanges.json`. Saved changes can be deleted too.
- Shift To becomes one part, `second:<n>`: the base's new value minus the base, on the clock; shiftDate moves each
  file by it as the clock reads. The shift is shown read out (`+1 day 2 h 13 min 5 s`).
- The other dates are moved by each file's own change (its new date taken minus its old one), for a fixed value too,
  not set to the new date taken: a last-edit date stays that far from the shot.
- A file with no date taken gets one only from a fixed date and time (both parts); else it is left and its row says why.
- The in-place writer also reads a Minolta MRW (its TIFF block), and the XMP packet inside a TIFF (tag 700).
- Measured on copies on 2026-12-14 (before building): Windows writes `System.Media.DateEncoded` into the 3 GB GoPro MP4
  in 81 ms, the file's size unchanged, read back; it holds UTC (11:00:41Z shown as 12:00 local, as the file's own
  times). A JPEG's `System.Photo.DateTaken` written in 87 ms; Windows rewrites its metadata block (672522 to 667216
  bytes). Windows shows no other EXIF, XMP or MP4 date of either file.

### 6.2 Tests

- `DateWriterTests` (13): a TIFF in both byte orders (the GPS IFD's date unchanged), a JPEG's EXIF and XMP dates in
  their forms (UTC by the instant, the rest by the clock), an MP4's version 0 and 1 boxes (an unset time stays 0), a
  file it does not know left alone, a value not moved twice, the sidecar's date taken, a RAW written in itself, a RAW
  with the setting on a sidecar, the checkmarks' file dates.
- `DateChangeTests` (4, Jint): the settings as a shift's parts, the shift read out, each file's new date (a time
  shift over midnight moving the date, a file without a date), the list sorted both ways with dateless files last.
- `RenamerTests.AFixedDateOrTime`: `date:`, `time:`, both, a shift after them, ones not understood.
- Full run on 2026-12-15: 454 of 455 passed; `BurstTests.TheBurstsOfAFolderFromItsFiles` failed in the parallel run
  and passed alone (13 of 13 BurstTests).
