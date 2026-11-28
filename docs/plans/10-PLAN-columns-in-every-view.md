# Plan 10: The column bar in every view: sorting, and the information cards show

Status: not started; see Status.

- 2026-11-28: draft.

Builds on the frame's columns (Foldex plan 11, columns; plan 28, column sets: `src/web/frame/columns.js`, `app.js`)
and its thumbnail views (Foldex's thumbnails plan: `src/web/frame/thumbs.js`). Imostra differs from Foldex here; the
changes to frame files are marked `Imostra:`.

## 1. What this is about

A files pane can be sorted only by clicking its column bar, and the column bar shows only in the Details view. In
Icons and in every thumbnail layout (the views a picture viewer is used in) it is hidden, so there is no way to sort
there short of switching to Details and back. Besides, what the Details-thumbnails and Cards layouts show under or
beside a picture is a separate choice for all panes at once (Views > Information), unrelated to the pane's columns.

## 2. The solution, in brief

The column bar shows in every view of a files pane, not only in Details. Clicking a column sorts by it, as in
Details, in any view; its menu chooses the columns, their order and the column set, as now. Those same columns, in
their order, are the information Details-thumbnails and Cards show for each picture, per pane: what is set up for
sorting is what is read on the cards. The separate Views > Information choice goes.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The bar in every view | the column bar shown in Icons and every thumbnail layout; sorting by a click | open question 1 | 3.1 |
| Columns as information | Details-thumbnails and Cards show the pane's columns, in their order | open questions 2, 3 | 3.2 |
| Views menu | Information (details, cards) taken out; the setting `thumbInfo` no longer used | open question 3 | 3.3 |
| Tests | the bar per view; a sort in a thumbnail view; the cards' lines from the columns | -- | 3.5 |

## 3. Details

### 3.1 The column bar in every view

- **Where**: every files pane (kind list), in every view: Details, Icons, and the thumbnail layouts Grid (cut), Grid
  (fit), Mosaic, River, Details, Cards. Not the folders tree (it has its one name column, plan 01 3.6).
- **What it does**, as in Details now (`columns.js`, Foldex plan 28 3.4): a click on a column sorts by it, a second
  click the other way; Ctrl+click opens the Sort window (several sort keys); the sorted columns are marked. Dragging
  a title moves its column; its right-click menu chooses the columns and the column set.
- **How it looks outside Details**: open question 1 (the columns at their widths, as in Details, or each only as wide
  as its name, since nothing lines up under them).
- **Sorting a thumbnail view**: the items are placed again in the new order (the layout functions take the order they
  are given); the focused item stays focused and in view.
- The bar takes one row of height in every view.

### 3.2 The columns as the information on cards

- **Details-thumbnails and Cards** show, for each picture, the pane's columns in the bar's order: one line per column,
  "value" (or "Name: value", open question 2), the name column left out (the picture's name is its label already).
- **Per pane**: each pane has its own columns already, so two panes can show different information; a column set
  chosen in one pane gives its information there.
- **A column without a value** for a picture: its line left out (the card does not keep an empty line), so cards in
  one row may differ in height [not yet checked how the cards layout handles that; it may keep a fixed height with
  the empty lines blank instead].
- **How many**: open question 2.
- **Grid, Mosaic, River**: only the name under the picture, as now (open question 4).
- **Values read**: the columns' values are read as for Details (the media store, plan 01 3.7), so a card shows what
  Details would, read once.

### 3.3 The Views menu and the old setting

- Views > Thumbnails > "Information (details, cards)" goes: the columns replace it (open question 3).
- The setting `thumbInfo` is no longer used; a value in a user's settings.json is left alone and ignored [or taken as
  the first columns of panes made after: with open question 3].
- "Icons on images" (GPS, RAW, video, rating, not read yet) stays as it is: icons, not columns.

### 3.4 Foldex

- Foldex has the same frame: its bar is also hidden outside Details, and its cards also use `thumbInfo`. Whether
  Foldex should get this too is for Foldex; here it is Imostra's change, marked in the frame files.

### 3.5 Tests

- Page (Jint or the test copy): the bar shown in each view; a click on a column in Grid sorts the items and the
  layout follows; Ctrl+click the Sort window; the focused item kept.
- Cards and Details-thumbnails: the lines are the pane's columns in order, without the name; a column moved in the bar
  moves its line; a column without a value leaves no line (or a blank one, as 3.2 settles).
- Two panes with different columns show different information.
- The Views menu without Information; `thumbInfo` in a user file does no harm.

## 4. Open questions

1. **The bar outside Details.** Nothing lines up under the columns in Icons or a thumbnail layout. Show the columns at
   their Details widths (the same bar in every view; a wide one scrolls sideways on its own), or compact, each column
   only as wide as its name (all of them in view at once)?
2. **The lines on a card.** Each line the value only ("12-08-2025 14:02"), or with the column's name ("Date taken:
   12-08-2025 14:02")? And all the pane's columns, so a pane with many columns has tall cards, or only the first few
   [how many: a setting]?
3. **The old Information choice.** Removed outright (the columns are the only way), or kept as the columns a new pane
   starts with?
4. **Grid, Mosaic, River.** Only the name under each picture, as now, or the first column (after the name) as a second
   line too?
