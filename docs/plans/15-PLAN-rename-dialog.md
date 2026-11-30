# Plan 15: The Rename dialog made usable for pictures

Status: not started; see Status.

- 2026-11-30: draft.

Builds on the frame's Rename dialog (Foldex plan 21, `src/web/frame/renamedialog.js`, `renamer.js`) and on plan 12
3.10 (a stack renamed with all its files, the counter per shot).

## 1. What the plan is about

The Rename dialog (F2 with several selected, or on a stack) cannot be resized, so its list of new names stays small.
It shows rows that do not belong to the way chosen: Find and the counter's start, step and digits appear with "A new
name from a pattern", where they do nothing. The counter fields do not work with the default tokens: `$001` starts at
1 whatever the start says, and the step is ignored; "digits" reads as decimals. What "Rename companions along" means for
a counter is not said. And a sidecar (.xmp) has no date taken of its own, so a name made from the date taken leaves it
out or gives it another name than its picture.

## 2. The solution, in brief

The dialog becomes a window you can resize: its first size is its smallest, the list of new names takes the room it
gets, and the size is kept for the next time. A row shows only for the way it belongs to, so Find only for the
Replace ways and no counter fields for a pattern in the default tokens. A counter's start and digits are the token
itself (`$101` counts 101, 102, ...); the one counter field left is the step. "Rename companions along" means that files
of the same name with another extension keep the same name as their file, counter included, and says so. A file
without a date taken of its own (a sidecar) takes the date taken of the picture of its name.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Resizable | the window resizable, its first size the smallest, the list growing, the size kept | -- | 3.1 |
| Rows by way | a row shown only for the way it belongs to (Find, the counter) | -- | 3.2 |
| Counters | start and digits from the token, the step the only field, for every counter token | -- | 3.3 |
| Companions | same name, another extension: renamed along with the same counter; its label says so | -- | 3.4 |
| Date taken from the picture | a file without a date taken (a sidecar) takes its picture's | -- | 3.5 |
| Defined part | "Change" with a defined part of the name | open question 1 | 3.6 |
| Tests | unit, and the test copy | the parts above | 3.7 |

## 3. Details

### 3.1 Resizable

- The frame has resizable dialogs already (Select columns, Foldex plan 28 3.7: `dialog.inline.resizable`, its first
  size the page's, then a sizable window the page fills; `dialogpage.js`, `PaneForm.Dialog`). The Rename dialog gets
  the same: marked `resizable`, its first size as now, which is also its smallest (`MinimumSize` the first size).
- The list of new names takes the height and width the window gets beyond that (it has a fixed `max-height: 360px`
  now, `dialog.css`); the other rows keep their size.
- The size is kept in Imostra's state for every project (as the saved renames are, renames.json), and used the next
  time the dialog opens, never below the smallest. Frame files changed, marked `Imostra:`.

### 3.2 Rows by way

- A defect: the rows are hidden with the `hidden` attribute, but `.find-row` sets `display: flex`, which wins (app.css),
  so every row shows whatever the way. With that fixed, as the code already means: Find (with Regular expression and
  Case counts) only for "Replace the first match" and "Replace every match", where it is what is looked for and New
  name what it becomes; the part's row only for "Change a part"; the date's rows only for "The date in the name".
- Foldex has the same rule and very likely the same defect `[not yet checked]`; the fix can go back to it.

### 3.3 Counters

- In the default tokens (dollar), a counter token is its start and its digits: `$1` counts 1, 2, 3; `$001` 001, 002;
  `$101` 101, 102. This is how `renamer.js` already reads it; the dialog's Start and Digits fields only ever applied
  to the other token syntax's `[C]`, which has no start of its own.
- The one field left for the default tokens is **Step** (1 by default): `$101` with step 10 counts 101, 111, 121. It
  applies to every counter token in the name. Start and Digits go from the dialog for the default tokens; with the
  bracket tokens (setting renameTokens) they stay, as `[C]` needs them.
- The counter row shows only when the name has a counter token.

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

### 3.6 A defined part

- "How" has "Change a part" now: a part marked in the first item's name or by position (from, length, from the end),
  replaced by what New name says. Whether "Defined" under "Change" is that, offered under "Change" (beside the name,
  the extension, the whole name), or something else: open question 1.

### 3.7 Tests

- Unit (`RenamerTests`, under Jint): `$101` with step 10; `$001` with step 1; the step for `[C]`; a sidecar given its
  picture's date taken.
- In the test copy: the dialog resized larger, the list taller; closed and opened again at that size; not smaller than
  its first size. "A new name from a pattern": no Find and no counter row until the name has `$1`; "Replace every
  match": Find shown. A stack with a sidecar renamed `${Date taken:yyyyMMdd} $01`: the sidecar named as its picture.

## 4. Open questions

1. **"Defined" under Change.** Is it the existing "Change a part" (a part marked in the name or by position) shown as a
   choice of Change, or a part defined another way, such as the text between two separators ("everything after the
   first _") or a part matched by a pattern? An example of a name before and after would settle it.

## 5. (not used)
