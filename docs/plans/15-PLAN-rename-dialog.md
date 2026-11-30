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
out or gives it another name than its picture. The dialog's order does not follow how a rename is thought out: where
in the name, then which part of it, then how it changes; changing a specific part found in the name (a date found by
a regular expression) is hidden among the ways as "Replace", its Find row apart from what it belongs to.

## 2. The solution, in brief

A rename is **Find** and **Replace with**, both written with tokens: Find what in each file's whole name (by default
`$B`, the name; a part of it, `$B[2:3]`; a text; or a regular expression), Replace with the new text (`Trip $101`,
`${Date taken:yyyyMMdd}`, a regular expression's groups). Change and How only fill those two in for the usual cases
(Change: the name `$B`, the extension `$E`, the whole name `$N`, a specific part; How: a new name, the date in the
name, the case), to be edited after. A row that does not apply is not shown.
The dialog becomes a window you can resize: its first size is its smallest, the list of new names takes the room it
gets, and the size is kept for the next time. A counter's start and digits are the token
itself (`$101` counts 101, 102, ...); the one counter field left is the step. "Rename companions along" means that files
of the same name with another extension keep the same name as their file, counter included, and says so. A file
without a date taken of its own (a sidecar) takes the date taken of the picture of its name. A part of any token is
written right after it, `[from:length]`, as the name's part is now: `$B[2:3]`, `$E[-1:1]`, `$P[1:4]`.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Resizable | the window resizable, its first size the smallest, the list growing, the size kept | -- | 3.1 |
| Find and Replace with | a rename as Find and Replace with, both with tokens; Change and How only fill them in; saved renames read in the new form | open question 1 | 3.7 |
| Rows that apply | a row shown only when it applies (the counter's step) | Find and Replace with | 3.2 |
| Counters | start and digits from the token, the step the only field, for every counter token | -- | 3.3 |
| Companions | same name, another extension: renamed along with the same counter; its label says so | -- | 3.4 |
| Date taken from the picture | a file without a date taken (a sidecar) takes its picture's | -- | 3.5 |
| Parts of tokens | `[from:length]` after any token: the name, the extension, the folders, a column | -- | 3.6 |
| Tests | unit, and the test copy | the parts above | 3.8 |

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
  so every row shows whatever is chosen. Fixed, and a row shown only when it applies (3.7): the counter's step only
  with a counter token in Replace with; Case counts and first or every match always with Find. Not shown rather than
  disabled: the dialog stays short.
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
- A part changed in place, keeping the rest of the name: Find that part as a token part (`$B[2:3]`) or a regular
  expression (3.7).

### 3.7 Find and Replace with

- A rename is two texts, each with tokens, worked out for each file:
  - **Find**: what is replaced in the file's whole name (name and extension). Its tokens are that file's own values:
    `$B` its name, `$E` its extension, `$N` the whole name, `$B[2:3]` characters 2 to 4 of the name, `$E[-1:1]` the last
    character of the extension. With **Regular expression** it is a pattern (`\d{4}-\d{2}-\d{2}`), tokens in it taken as
    plain text. **Case counts**; **the first match** or **every match**. A file in which Find is not found keeps its
    name.
  - **Replace with**: what takes its place, with tokens (`Trip $101`, `${Date taken:yyyyMMdd}`, `$P`) and, after a
    regular expression, its groups as `\1` to `\9` (a `$` and a number is a counter, 3.3).
  - **Then the case**: lower, UPPER or First Letters Up, on what was put in.
- **Change** and **How**, at the top, only fill in Find and Replace with; what they filled in can be edited after, and
  editing it does not change them back. Change sets Find: The name `$B`, The extension `$E`, The whole name `$N`, A
  specific part (Find emptied, the cursor in it, Regular expression offered). How sets Replace with: A new name (`$B`,
  to be edited), The date in the name (Find a date `(\d{4})-?(\d{2})-?(\d{2})` as a regular expression, Replace with
  `\1-\2-\3`, to be put in the order wanted), The case (Replace with the same as Find, Then the case set).
- Examples: a date in the name from 2024-05-01 to 20240501: Find `(\d{4})-(\d{2})-(\d{2})` (regular expression),
  Replace with `\1\2\3`. The last character of the extension upper case: Find `$E[-1:1]`, Replace with `$E[-1:1]`,
  Then the case UPPER. All names numbered: Find `$B`, Replace with `Trip $101`.
- Shown: Change, How, Find with its checks, Replace with with the tokens, Then the case, the counter's step (only with
  a counter token in Replace with), Companions (3.4), Predefined, the list. The position rows ("The part", from,
  length, from the end) and the date rows (the date from, written as, shifted) go: token parts and groups do it.
- A saved rename (renames.json) in the old form is read into Find and Replace with: "A new name from a pattern": Find
  `$N` or `$B` or `$E` by what it changed, Replace with its pattern; "Change a part": Find the part as `$B[from:length]`;
  "Replace the first / every match": Find and Replace with as they were; "The date in the name": Find the date
  pattern, Replace with its groups in its format's order (a shift: open question 1); "Change the case": Find `$B`,
  Replace with `$B`, Then the case. Saved again in the new form.
- `renamer.js` takes Find, Replace with and the checks in place of its modes (frame, marked `Imostra:`; Foldex's form
  differs from here on, said in FROM-FOLDEX.txt).

### 3.8 Tests

- Unit (`RenamerTests`, under Jint): `$101` with step 10; `$001` with step 1; the step for `[C]`; a sidecar given its
  picture's date taken; `$B[2:3]`, `$E[-1:1]`, `$P[1:4]`, `${Date taken:yyyyMMdd}[1:4]`, `$[2:3]` the same as
  `$B[2:3]`, and `$B[x]` left as text.
- Unit: each old way read into Find and Replace with gives the same new names as before; a date found by a regular
  expression and rewritten with its groups; `$E[-1:1]` upper case; Find not found: the name kept; Change and How
  filling in Find and Replace with.
- In the test copy: the dialog resized larger, the list taller; closed and opened again at that size; not smaller than
  its first size. "A new name from a pattern": no Find and no counter row until the name has `$1`; "Replace every
  match": Find shown. A stack with a sidecar renamed `${Date taken:yyyyMMdd} $01`: the sidecar named as its picture.

## 4. Open questions

1. **A date shifted.** The dialog can now shift a date found in the name by days and hours (a camera clock that was
   off). Groups cannot add to a date. Keep it as a token for the date found, `${Date found:yyyyMMdd}` with a shift
   field, or drop shifting?

## 5. (not used)
