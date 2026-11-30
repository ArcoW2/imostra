# Plan 15: The Rename dialog made usable for pictures

Status: executed; see Status and As built.

- 2026-11-30: draft.
- 2026-11-30: executed.

Builds on the frame's Rename dialog (Foldex plan 21, `src/web/frame/renamedialog.js`, `renamer.js`) and on plan 12
3.10 (a stack renamed with all its files, the counter per shot).

## 1. What the plan is about

The Rename dialog (F2 with several selected, or on a stack) cannot be resized, so its list of new names stays small.
It shows rows that do not belong to the way chosen: Find and the counter's start, step and digits appear with "A new
name from a pattern", where they do nothing. The counter fields do not work with the default tokens: `$001` starts at
1 whatever the start says, and the step is ignored; "digits" reads as decimals. What "Rename companions along" means for
a counter is not said. And a sidecar (.xmp) has no date taken of its own, so a name made from the date taken leaves it
out or gives it another name than its picture. The dialog's order does not follow how a rename is thought out: where
in the name, then which part of it, then how it changes; changing a specific part found in the name (a date found by
a regular expression) is hidden among the ways as "Replace", its Find row apart from what it belongs to.

## 2. The solution, in brief

The dialog asks, top to bottom: **Search in** (the whole name, the filename or the extension), **Search for**
(any text, token or regular expression, looked for only in Search in; it starts as Search in's own token, `$N`, `$B`
or `$E`, and text typed there stays when Search in changes), then **Replace with**, the new text in tokens
(`Trip $101`, `${Date taken:yyyyMMdd}`, `$E[-1:1]:upper`, a regular expression's groups). The dollar tokens work in
either case (`$b` is `$B`). The case is a token option (`:upper`, `:lower`, `:title`), a counter only a token with
its step beside Replace with, enabled only when a counter token is used.
The dialog becomes a window you can resize: its first size is its smallest, the list of new names takes the room it
gets, and its size and settings are kept for the next time, also after Cancel. A counter's start and digits are the token
itself (`$101` counts 101, 102, ...); the one counter field left is the step. "Rename companions along" means that files
of the same name with another extension keep the same name as their file, counter included, and says so. A file
without a date taken of its own (a sidecar) takes the date taken of the picture of its name. A part of any token is
written right after it, `[from:length]`, as the name's part is now: `$B[2:3]`, `$E[-1:1]`, `$P[1:4]`. A date token
takes a shift after its format, each part after a `;`: any of year, month, day, hour, minute and second
(`${Date found:yyyyMMdd;day:1;hour:-1}`), or a base for a camera clock that was off
(`${Date taken:yyyy-MM-dd;base:1900-01-01=2026-05-01}`),
and `Date found` is the date in the text Search for matched.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Resizable | the window resizable, its first size the smallest, the list growing, the size kept | 3.1; 6 |
| Search in, Search for, Replace with | the dialog as Search in, Search for (looked for only in Search in), Replace with in tokens; saved renames read in the new form | 3.7; 6 |
| Date found, a date shifted | `${Date found:format;shift}`, a shift or a base after any date token's format | 3.10 |
| Case as a token option | `:upper`, `:lower`, `:title` after a token | 3.8 |
| Rows that apply | what does not apply disabled (Step without a counter token) | 3.2 |
| Counters | start and digits from the token, the step the only field, for every counter token | 3.3 |
| Companions | same name, another extension: renamed along with the same counter; its label says so | 3.4 |
| Date taken from the picture | a file without a date taken (a sidecar) takes its picture's | 3.5; 6 |
| Parts of tokens | `[from:length]` after any token: the name, the extension, the folders, a column | 3.6 |
| Tests | unit, and the test copy | 3.9; 6 |
| The last settings | the dialog opens as it last closed, Rename or Cancel | 3.11 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 Resizable

- The frame has resizable dialogs already (Select columns, Foldex plan 28 3.7: `dialog.inline.resizable`, its first
  size the page's, then a sizable window the page fills; `dialogpage.js`, `PaneForm.Dialog`). The Rename dialog gets
  the same: marked `resizable`, its first size as now, which is also its smallest (`MinimumSize` the first size).
- The list of new names takes the height and width the window gets beyond that (it has a fixed `max-height: 360px`
  now, `dialog.css`); the other rows keep their size.
- The size is kept in Imostra's state for every project (as the saved renames are, renames.json), and used the next
  time the dialog opens, never below the smallest. Frame files changed, marked `Imostra:`.

### 3.2 Rows that apply

- A defect: the rows are hidden with the `hidden` attribute, but `.find-row` sets `display: flex`, which wins (app.css),
  so every row shows whatever is chosen. Fixed; with the dialog as 3.7 has it the rows are few, and what does not
  apply is disabled: Step while Replace with has no counter token, Case counts and first or every match while Search
  for is empty.
- Foldex has the same rule and very likely the same defect `[not yet checked]`; the fix can go back to it.

### 3.3 Counters

- In the default tokens (dollar), a counter token is its start and its digits: `$1` counts 1, 2, 3; `$001` 001, 002;
  `$101` 101, 102. This is how `renamer.js` already reads it; the dialog's Start and Digits fields only ever applied
  to the other token syntax's `[C]`, which has no start of its own.
- The one field left for the default tokens is **Step** (1 by default): `$101` with step 10 counts 101, 111, 121. It
  applies to every counter token in the name. Start and Digits go from the dialog for the default tokens; with the
  bracket tokens (setting renameTokens) they stay, as `[C]` needs them.
- Step stands beside Replace with, enabled only when Replace with has a counter token.

### 3.4 Companions

- The checkbox's meaning: files of the same name with another extension (a RAW and its JPEG, a sidecar) keep the same
  name as their file: renamed along, and with a counter they take their file's number, not one of their own. Its
  label says that ("Files of the same name with another extension keep one name, counter included").
- For a stack (plan 12 3.10) whose files are all items of the dialog: on, the files of one shot share one number (as
  now); off, each file gets its own number.
- Off for a file renamed alone in a group's pane and in a scrap (plan 12 3.10, plan 05 3.4), as now.

### 3.5 Date taken from the picture

- A file without a date taken of its own (a .xmp or another sidecar; any file whose date taken is empty) takes the
  date taken of the picture of the same name in its folder, wherever the dialog uses the date taken: the "Date taken"
  token and "The date in the name" from the date taken. So a sidecar gets the same name as its picture.
- Its picture: the files of the same name with a date taken, the first in the pane's order; none: as now (empty).
- Read with the other values the dialog asks for (`askProps`), off the window's thread.

### 3.6 Parts of tokens

- Now only the name has a part token, `$[first:length]` (`$[2:3]`: characters 2, 3 and 4 of the name). Any token
  takes a part instead, written right after it: `$B[2:3]` (the name), `$E[-1:1]` (the last character of the
  extension), `$N[1:8]` (the whole name), `$P[1:4]` and `$G[-2:2]` (the folder and the one above it), `${Date
  taken:yyyyMMdd}[1:4]` (a column's value). From 1 the first character; below 0 counted from the end (-1 the last);
  the length as many characters as there are, fewer at the end of the text.
- `$[2:3]` stays, the same as `$B[2:3]`, so saved renames (renames.json) keep working.
- A `[` right after a token starts a part only when what follows is `number:number]`; else it is text, as now.
- The token list (the dialog's Tokens...) shows the parts with an example each: "First three characters of the name"
  `$B[1:3]`, "Last three characters of the name" `$B[-3:3]`, "Last character of the extension" `$E[-1:1]`, "First four
  characters of the folder" `$P[1:4]`.
- The bracket tokens (setting renameTokens) keep their own parts (`[N2-5]`, `[N2,4]`); unchanged.
- A part changed in place, keeping the rest of the name: Search for that part as a token part (`$B[2:3]`) or a
  regular expression (3.7).

### 3.7 Search in, Search for, Replace with

- The dialog's rows, top to bottom:
  1. **Search in**: Whole name, Filename, Extension. Only that part of each file's name is searched and changed; the
     rest stays (`.JPG` searched in the filename of `korte vakantie [DSCN1671.JPG].JPG` and replaced by nothing gives
     `korte vakantie [DSCN1671].JPG`). Choosing one puts its own token in Search for (`$N`, `$B`, `$E`) when Search
     for is empty or holds another of these tokens; text typed there stays.
  2. **Search for**: what is replaced, with each file's own token values. A token of the name inside Search in
     (`$B` or `$B[2:3]` in the filename, `$E` or `$E[-1:1]` in the extension, any of them in the whole name) stands
     for that place, not its text; any other token is the text it stands for, looked for. Or any text. With
     **Regular expression** it is a pattern (`\d{4}-\d{2}-\d{2}`), tokens in it taken as plain text. **Case counts**;
     **the first match** or **every match**. A file in which it is not found keeps its name. Changing Search for
     leaves Search in as it is.
  3. **Replace with**: what takes its place, in tokens (3.6, 3.8): `Trip $101`, `${Date taken:yyyyMMdd}`, `$P`, after a
     regular expression its groups as `\1` to `\9` (a `$` and a number is a counter, 3.3). Beside it the tokens list,
     and **Step** for the counters, enabled only when Replace with has a counter token.
  Then Companions (3.4), Predefined, the list.
- The dollar tokens work in either case: `$b` is `$B`, `$e` `$E`, `$p` `$P`. The bracket tokens stay as they are
  (`[M]` the month, `[m]` the minutes).
- Gone from the dialog: the Change and How rows (Search in, Search for and the tokens do their work), the position
  rows (from, length, from the end: token parts), the date rows (the date from, written as, shifted: the date tokens
  and their shift, 3.10), Then the case (a token option, 3.8), the counter's start and digits (the token itself,
  3.3).
- Examples: a date in the name from 2024-05-01 to 20240501: Search in Filename, Search for
  `(\d{4})-(\d{2})-(\d{2})` (regular expression), Replace with `\1\2\3`. The last character of the extension upper
  case: Search in Extension, Search for `$E[-1:1]`, Replace with `$E[-1:1]:upper`. All names numbered: Search in
  Filename, Search for `$B`, Replace with `Trip $101`. A name put around the old one: Search in Filename, Search for
  `$B`, Replace with `korte vakantie [$b]`: `DSCN1671.JPG` to `korte vakantie [DSCN1671].JPG`.
- A saved rename (renames.json) in the old form is read into Search in, Search for and Replace with, Search in being
  what it changed (the name, the extension or both): "A new name from a pattern": Search for `$B`, `$E` or `$N`,
  Replace with its pattern; "Change a part": Search for the part as `$B[from:length]`; "Replace the first / every
  match": Search for and Replace with as they were; "The date in the name": Search for the dates `findDate` knows as
  a regular expression, Replace with the date token it took (`Date found`, `Date taken`, ...) in its format with its
  shift (3.10); "Change the case": Search for `$B`, Replace with `$B:upper` (or `:lower`, `:title`). The bracket
  tokens' `[C]` start and digits: kept as such for that syntax. Saved again in the new form.
- `renamer.js` takes Search in, Search for, Replace with and the checks in place of its modes (frame, marked
  `Imostra:`; Foldex's form differs from here on).

### 3.8 The case as a token option

- A token's text in another case: `:upper`, `:lower` or `:title` (First Letters Up) right after the token, after its
  part if it has one: `$B:upper`, `$E[-1:1]:upper`, `$P[1:4]:lower`, `${Date taken:MMM}:upper`. A colon cannot be in
  a Windows file name, so `:upper` after a token is never meant as text.
- The tokens list offers them ("The name in upper case" `$B:upper`, ...), each with its example.

### 3.9 Tests

- Unit (`RenamerTests`, under Jint): `$101` with step 10; `$001` with step 1; the step for `[C]`; a sidecar given its
  picture's date taken; `$B[2:3]`, `$E[-1:1]`, `$P[1:4]`, `${Date taken:yyyyMMdd}[1:4]`, `$[2:3]` the same as
  `$B[2:3]`, and `$B[x]` left as text.
- Unit: each old way read into Search in, Search for and Replace with gives the same new names as before; a date found by
  a regular expression and rewritten with its groups; `$E[-1:1]:upper`, `$B:lower`, `$P[1:4]:title`; Search for not
  found: the name kept; the examples of 3.7; `$b` as `$B`.
- Unit: `${Date found:yyyyMMdd;day:1;hour:-1}` across midnight; a month shift; `${Date taken:yyyyMMdd;hour:-1}`; no date
  in the match: the name kept; a base with and without a time, from 1900, followed by an hour; a part not understood
  left out.
- In the test copy: the dialog resized larger, the list taller; closed and opened again at that size; not smaller than
  its first size. Search in Extension: Search for `$E`; text typed in Search for kept when Search in changes. Step disabled until Replace
  with has `$1`. A stack with a sidecar renamed `${Date taken:yyyyMMdd} $01`: the sidecar named as its picture.

### 3.10 The date found and a date shifted

- `${Date found}` (bracket tokens `[=Date found]`) is the first date in the text Search for matched, as the dialog finds
  dates now (`findDate`: 2026-11-12, 20261112, 12-11-2026, a time after it). Its format as for any date token
  (`${Date found:yyyyMMdd}`), `yyyy-MM-dd` when none. A file whose match holds no date keeps its name.
- A date token takes a shift after its format, each part after a `;`, applied in their order:
  - `unit:number`, the units year, month, day, hour, minute, second; a number below 0 goes back:
    `${Date found:yyyyMMdd;day:1;hour:-1}`, `${Date taken:yyyyMMdd_HHmm;hour:-1}`.
  - `base:wrong=right`, for a camera clock that was off: the date moves by what lies between the two, as the clock
    reads (a summer time change in between, or another offset from UTC in 1900, does not move it an hour). A time is
    allowed on both sides: `${Date taken:yyyy-MM-dd;base:1900-01-01=2026-05-01}`,
    `${Date taken:yyyyMMdd_HHmmss;base:1900-01-01 00.00=2026-05-01 09.30}`. Both dates are read as `findDate` reads a
    date in a name.
  - A part not understood is left out.
  On the date found or the date taken alike; a saved rename of the old form with a shift is read as such a token
  (3.7).
- The column and its format are split at the first colon, the shift at the first `;`: a format never holds a colon (a
  colon cannot be in a Windows file name), and `;` sets the shift apart where colons inside it would not.
- The tokens list offers, for each date (found, taken, modified, created), its formats and the same date changed: an
  hour back, an hour on, a day on, a day on and an hour back, a year back, and a camera at 1900-01-01 when it was
  2026-05-01, with and without a time.

### 3.11 The last settings

- The dialog opens with the settings it had when it last closed, by Rename or by Cancel: Search in, Search for and
  its checks, Replace with, Step (and the bracket tokens' start and digits), Companions. Kept in renames.json as `last`
  for every project, as the size (3.1), saved on close with it. The first time: Filename, `$B`, `$B`.
- Companions forced off by the caller (a group's pane, 3.4) is not kept as the last: the next dialog elsewhere has
  the companions as they last were there (the setting renameCompanions the first time).
- Tested in the test copy: Search for `T`, Every match, `Trip $101`, step 5, companions off, then Cancel; opened
  again with all of these; renames.json holding them as `last`.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

- Search for that is one token of the name (`$B`, `$E`, `$N`, a part of one such as `$B[2:3]` or `$[2:3]`; bracket
  tokens `[N]`, `[E]`, `[N].[E]`, `[N2-5]`, `[N2,4]`) inside Search in stands for that place in the name, not for its
  text: `$E` in the whole name changes the extension of `jpg photo.jpg`, not the `jpg` at its start; `$E` in the
  filename is the text `jpg` looked for there (`renamer.js` findPlace).
- Replace with is filled in per match, so `Date found` is the date in that match. After a regular expression, `\1` to
  `\9` are its groups; `$1` stays a counter.
- A saved rename of the old form is read when it is chosen in Predefined (`renameFromOld`) and written in the new
  form when saved again; renames.json keeps the old one until then. One old combination comes out close but not the
  same: "Then the case" after a part, a replacement or a date now applies to Replace with only, not to the rest of the
  name. A rename saved in the new form before Search in (with `searchFor`) is read with that place as Search in.
- The window is shown once the first preview is in, so its first size, and its smallest, holds the list of new names
  (up to its height of 360px). The kept size is renames.json `size`, in CSS px, saved when the dialog closes, also on
  Cancel. A dialog that keeps its size marks itself `data-size`; `dialogpage.js` fitWindow then sends its own size as
  the smallest (`minW`, `minH`), and `PaneForm.Dialog` sets `MinimumSize` from it. Select columns is unchanged.
- The column token's function is `tokenColumn`: `columnValue` is already a global of `columns.js`, and the page's
  scripts share one scope.
- The `.find-row[hidden]` defect is fixed in app.css for every dialog; the Rename dialog itself no longer hides rows
  (the bracket tokens' start and digits are only made for that syntax).
- Companions off: no counter per shot (`renameIndexes` only with companions on), so each file gets its own number.
- Tests: `RenamerTests` under Jint (counters with a step, token parts, a place searched for, text and regular expressions,
  case options, Date found and shifts across midnight and a month, a base, every old way read). The sidecar's date taken is
  in `renamedialog.js` (the page side), so it was tested in the test copy: stacktest renamed
  `${Date taken:yyyyMMdd} $01`, B1.xmp and PICT3807.xmp named as their pictures, the RAW too. Also in the test copy:
  Search in Extension fills in `$E`, text typed in Search for stays when Search in changes, `korte vakantie [$b]`
  in the filename; Step disabled (and dimmed) until Replace with has `$01`,
  `T$101` step 10 gives T101, T111, T121; the saved "Old date" (date taken, hours -1) read as a regular expression and
  `${Date taken:yyyyMMdd_HHmm;hour:-1}`; the window not smaller than its first size, made larger, the list taller,
  closed and opened again at that size. The full test run: two known flaky tests failed in parallel and passed alone.
- The list of new names: its columns as wide as their names, at least half the list each; wider than the list, a
  scroll bar (app.css `.rn-list`, a grid with its rows as subgrids, so the header and the rows line up).
