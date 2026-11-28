# Plan 10: The column bar in every view: sorting, and the information cards show

Status: executed; see Status and As built.

- 2026-11-28: draft.
- 2026-11-28: executed.

Builds on the frame's columns (Foldex plan 11, columns; plan 28, column sets: `src/web/frame/columns.js`, `app.js`)
and its thumbnail views (Foldex's thumbnails plan: `src/web/frame/thumbs.js`, `app.js` ThumbView). Imostra differs
from Foldex here; the changes to frame files are marked `Imostra:`.

## 1. What this is about

A files pane can be sorted only by clicking its column bar, and the column bar shows only in the Details view. In
Icons and in every thumbnail layout (the views a picture viewer is used in) it is hidden, so there is no way to sort
there short of switching to Details and back. Besides, what the Details-thumbnails and Cards layouts show under or
beside a picture is a separate choice for all panes at once (Views > Information), unrelated to the pane's columns.

## 2. The solution, in brief

The column bar shows in every view of a files pane, as it is in Details. Clicking a column sorts by it in any view;
its menu chooses the columns, their order and the column set, as now. Those same columns, in their order, are the
information Details-thumbnails and Cards show for each picture, per pane, as values without their names (a setting
adds the names). Grid, Mosaic and River keep only the name under a picture; the columns show in its hint. Small icons
at the picture's lower right, whatever the columns: a GPS pin when it has a location, a pen when it has a description
(each on or off under Views > Icons on images). The separate Views > Information choice is removed.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| The bar in every view | the column bar shown in Icons and every thumbnail layout; sorting by a click | 3.1; 6.1 |
| Columns as information | Details-thumbnails and Cards show all the pane's columns, in their order, values only | 3.2; 6.1 |
| Hints and icons | the columns in a picture's hint; the GPS pin and the pen at its lower right | 3.3; 6.2 |
| Views menu | Information (details, cards) removed; Description added to Icons on images; `thumbInfo` no longer used | 3.4; 6.3 |
| Settings | names on cards (off) | 3.5; 6.3 |
| Tests | the bar, a sort in Grid, the cards' lines, the hint, the icons, in the test copy; the suite | 3.7; 6.4 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The column bar in every view

- **Where**: every files pane (kind list), in every view: Details, Icons, and the thumbnail layouts Grid (cut), Grid
  (fit), Mosaic, River, Details, Cards. Not the folders tree (it has its one name column, plan 01 3.6).
- **What it does**, as in Details now (`columns.js`, Foldex plan 28 3.4): a click on a column sorts by it, a second
  click the other way; Ctrl+click opens the Sort window (several sort keys); the sorted columns are marked. Dragging
  a title moves its column; its right-click menu chooses the columns and the column set.
- **How it looks**: the same bar as in Details, the columns at their widths. Outside Details nothing lines up under
  them, which is expected; a bar wider than the pane scrolls sideways as it does in Details.
- **Sorting a thumbnail view**: the items are placed again in the new order (the layout functions take the order they
  are given); the focused item stays focused and in view.
- The bar takes one row of height in every view.

### 3.2 The columns as the information on cards

- **Details-thumbnails and Cards** show, for each picture, the pane's columns in the bar's order, one line per column,
  the value only ("12-08-2025 14:02"): a card is as wide as its picture, too narrow for names. The setting "Column
  names on cards" (off by default, 3.5) puts each column's name before its value. The name column is left out (the
  picture's name is its label already).
- **Per pane**: each pane has its own columns already, so two panes can show different information; a column set
  chosen in one pane gives its information there.
- **A column without a value** for a picture: an empty line, so the lines of the cards in a row stay at the same
  height and each column is on the same line on every card [the frame draws it so now: `thumb-info` with an empty
  text].
- **How many lines**: all the pane's columns (but the name). Fewer or other lines on the cards: another column set
  for the pane (its columns menu), which is also how its Details view changes.
- **Values read**: the columns' values are read as for Details (the media store, plan 01 3.7), so a card shows what
  Details would, read once.

### 3.3 Grid, Mosaic, River: the hint and the icons

- **Under the picture**: only its name, as now.
- **The hint** (the mouse resting on a picture): its name, then each of the pane's columns with its name and value
  ("Date taken: 12-08-2025 14:02"), in the bar's order; a column without a value left out. Also in the Details and
  Cards layouts, where a card's line may be cut.
- **Icons at the lower right of the picture**, small, side by side, whatever the pane's columns are (the frame's
  marks, RAW, video, rating, not read yet, stay at the lower left):
  - a **GPS pin** when the picture has a location; its hint the coordinates (it replaces the frame's red "GPS" mark
    at the lower left);
  - a **pen** when the picture has a description (Windows' `System.Title`, shown as "Description (title)"); its hint
    the description. Windows shows a picture's EXIF description (ImageDescription) as `System.Title` (checked: a JPEG
    with only an ImageDescription got the pen with its text). Its value is read for every picture shown, as
    the GPS location is now.
  - Each on or off under Views > Icons on images (GPS location, and a new Description), as the other icons are.
  - The GPS pin first, the pen beside it (nearest the corner the GPS pin, as asked: "next to gps when that's there").
  - In every thumbnail layout, Details and Cards too.

### 3.4 The Views menu and the old setting

- Views > Thumbnails > "Information (details, cards)" is removed; the columns are the only way.
- The setting `thumbInfo` is no longer used: removed from the defaults; a value in a user's settings.json is taken out
  of it on start, as the frame's renamed settings are (a setting the defaults do not have would be reported as a
  problem).
- Views > "Icons on images": GPS location (now the pin at the lower right) and a new Description (the pen), beside
  RAW, video, rating and not read yet.

### 3.5 Settings

- Settings > Contents > Thumbnails: "Column names on cards" (off): each line on a card "Name: value" instead of the
  value only.

### 3.6 Foldex

- Foldex has the same frame: its bar is also hidden outside Details, and its cards also use `thumbInfo`. Whether
  Foldex should get this too is for Foldex; here it is Imostra's change, marked in the frame files.

### 3.7 Tests

- Page (Jint or the test copy): the bar shown in each view; a click on a column in Grid sorts the items and the
  layout follows; Ctrl+click the Sort window; the focused item kept.
- Cards and Details-thumbnails: the lines are the pane's columns in order, without the name column, values only; with
  the setting, with names; a column moved in the bar moves its line; a column without a value an empty line.
- The hint in Grid: the name and the columns with their names, an empty one left out.
- The icons: the GPS pin for a picture with a location, without any GPS column; the pen for one with a description;
  both at the lower right, the GPS pin first; each off under Icons on images.
- Two panes with different columns show different information.
- The Views menu without Information, with Description under Icons on images; `thumbInfo` in a user file does no harm.

## 4. Open questions

None.

## 5. (not used)

## 6. As built

### 6.1 The bar and the cards

- `app.js` (marked `Imostra:`): the column bar is shown for a files pane in every view (the ListView's constructor
  and `setPaneView`); `renderThumbs` takes the pane's shown columns but the name as the cards' lines (`info`), and
  writes the value only, or "Name: value" with the setting `cardColumnNames`. `columns.js`: a pane redraws for folder
  sizes when its columns show the size, in every view.
- Sorting needed nothing more: the thumbnail layouts place the items in the pane's order, which a click on the bar
  sorts.

### 6.2 The hint and the icons

- The hint (`renderThumbs`, `el.title`): the name, then "Column: value" per column with a value.
- The icons (`media.js`, after the frame's `renderThumbs`): a bar at the lower right of the picture, the GPS pin
  nearest the corner, the pen beside it; small round marks with an SVG drawn in white. The frame's red "GPS" mark at
  the lower left is not drawn any more (`app.js`, marked).
- A frame bug found on the way: the frame asked only the latitude for its GPS mark, while "has a location" needs the
  longitude too, so the mark never showed (Foldex has the same code). `media.js` asks all four GPS values while the
  pin is on.
- The pen reads `System.Title` for each picture shown, as the rating is read.

### 6.3 The Views menu and the settings

- `thumbs.js` (marked): Information (details, cards) removed, with `ThumbInfoChoices` and `thumbInfo()`; Icons on
  images has Description (`desc`), on by default. `SettingsFile.cs` (marked): `thumbInfo` renamed to nothing, so a
  user's value goes on start. Settings > Contents > Thumbnails: "Column names on cards" (`cardColumnNames`, off).

### 6.4 Tests

- In the test copy (over CDP, the pane's own page, real mouse clicks on the bar): the bar shown in Grid with the
  pane's columns (Name, Size, Type, Date modified); a click on Name sorting it from Z to A, the layout following;
  Cards: a picture's lines "71 KB", "FastStone JPG File", "27-11-2026 23:03" (the pane's columns, values only); the
  hint "gps.jpg / Size: 21 KB / Type: ... / Date modified: ..."; the GPS pin on a JPEG with GPS, its hint the
  coordinates; the pen on a JPEG with an EXIF description, its hint the description.
- Not done as unit tests: the page's rendering has no plain functions to test apart; the checks are the test copy's.
- The whole suite passes.
