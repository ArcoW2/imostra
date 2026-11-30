# Plan 16: Changing the date taken of one or more pictures

Status: not started; see Status.

- 2026-11-30: draft.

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

A dialog, **Change date taken**, for the selected pictures: one line says how the date changes, written as the date
token's shift in the Rename dialog (`hour:-1`, `day:1;hour:-1`, `base:1900-01-01=2026-05-01`, a time allowed), and a
list shows every picture with its date taken now and after, live, before anything is written. Change writes the new
date taken in each file through Windows' property store, for a RAW in its .xmp sidecar as the setting RAW changes
says, off the window's thread, the files' own dates kept as the information panel keeps them. The pictures of one shot
(a JPEG and its RAW, a stack) move together, as every file moves by the same change.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The dialog | the change in one line, the list of dates now and after, Change and Cancel | open questions 1, 4, 5 | 3.1; 3.2 |
| Writing | the new date taken per file, off the window's thread, the files' dates kept; errors shown | open questions 2, 3 | 3.3 |
| RAW and sidecars | a RAW's date taken in its .xmp sidecar (RAW changes setting); a sidecar's own date kept in step | -- | 3.4 |
| After | the media store, the columns, bursts and stacks see the new date | Writing | 3.5 |
| Tests | unit, and the test copy | the parts above | 3.6 |

## 3. Details

### 3.1 The dialog

- Opened for the selected items (the *selected* ones, not the focused one alone) that are pictures; with one picture
  selected, for that one. Where it is offered: open question 1.
- A modal floating window of its own, as the Rename dialog (plan 14 3.7 of Foldex, `dialogWindow`): floating only, not
  a docked pane, as every dialog. Resizable, its first size its smallest, its size kept, as the Rename dialog (plan 15
  3.1).
- Rows, top to bottom:
  1. **Change**: the change in one line, the parts after a `;` as in a date token (plan 15 3.10): `hour:-1`,
     `day:1;hour:-1`, `base:1900-01-01=2026-05-01`, `base:1900-01-01 00.00=2026-05-01 09.30`. Beside it a list of
     examples that fills it in (the same as the Rename dialog's tokens list offers for a date).
  2. **The list**: every picture, its date taken now and after, its columns as wide as their content (as the Rename
     dialog's). A picture without a date taken: marked, left as it is. A part of Change that is not understood: said
     under the line, nothing changes until it is.
  3. **Change** and **Cancel**.
- Saved changes, as the Rename dialog's Predefined: open question 5.

### 3.2 One calculation

- The new date is `shiftDate` of `renamer.js`, the same function the Rename dialog uses for `${Date taken;...}`, so a
  name and a date taken changed with the same line agree to the second. It moves the date as the clock reads (a summer
  time change in between does not move it an hour).
- The page works out every new date (it has the dates already, read with the other values the panes ask for) and
  sends the host the new value per file; the host writes values, it does not calculate.
- Sub-seconds (`src/Media/SubSec.cs`): kept as they were, so the order of a burst's shots stays.

### 3.3 Writing

- `InfoEdit.SaveMany` with `System.Photo.DateTaken` per file, one file at a time, off the window's thread (nothing waits
  on the disk, plan 01 3.13). The files' created and modified dates kept as the setting "Keep the files' dates when
  saving information" says (plan 11 3.7).
- A file Windows cannot write (read-only, a type without a writable date taken, locked): left as it is and listed
  after, with Windows' message, as the information panel's Save does.
- Whether the file's own modified date is also set to the new date taken: open question 2.
- Videos: open question 3.

### 3.4 RAW and sidecars

- A RAW: as the setting RAW changes says (plan 14 3.1). In the sidecar (default): the date taken written in its .xmp
  as `exif:DateTimeOriginal` (and `xmp:CreateDate`, `photoshop:DateCreated` when the sidecar has them, so other programs
  agree) [which of these the RAW editors read first: not yet checked], and read back from there wherever Imostra shows
  a RAW's date taken (`Sidecar.Fields` gets the date; `Sidecar.Overlay` then shows it). In the RAW itself: only when
  Windows can write it there; else listed as not written.
- A sidecar of its own (B1.xmp beside B1.jpg) has no date taken of its own (plan 15 3.5) and needs no change.

### 3.5 After

- A file written is dropped from the media store (`Library.InfoWritten`, as the information panel's Save), so its date
  taken, its place in a sorted pane, its burst and stack are read again. The panes showing it update as for any file
  changed.

### 3.6 Tests

- Unit: the line read (each unit, several parts, a base with and without a time, a part not understood) is plan 15's
  `RenamerTests` already; here the writing: a JPEG's date taken written and read back, its file dates kept; a RAW's in
  its sidecar and read back through the overlay; a read-only file reported, nothing else stopped.
- In the test copy (D:\prive\_TestImg, copies only): turntest's pictures an hour back, the list before and after,
  the columns and the sort after Change; withRaw's RAW and JPEG a day on, both moved alike, the RAW's in its .xmp;
  a camera at 2000 moved to 2026 by a base.

## 4. Open questions

1. **Where it is offered.** In the context menu of pictures and in the ribbon's group for items (beside Rename), as
   "Change date taken..."; also a key? (The ribbon's layout is plan 05's.)
2. **The file's modified date.** Leave it as the keep-dates setting says (as now for any information written), or set
   it to the new date taken (some programs do, so a folder sorted by date modified follows)?
3. **Videos.** Pictures only, or also a video's media created date (`System.Media.DateEncoded`), with the same line?
4. **A fixed date.** Besides a shift and a base, also "set to" one date and time for all selected (a scan, a picture
   without any date taken), or a base is enough?
5. **Saved changes.** A Predefined list as the Rename dialog's (a camera that is always an hour off), or not needed?

## 5. (not used)
