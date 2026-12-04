# Plan 02: A folder tree with several media panes: tabbed or side by side, bound to scroll together, previewed, compared

Status: not started; see Status.

- 2026-11-27: draft.

Builds on plan 01 (the frame from Foldex, the media pane, the media store). The models: LexPen's scroll together
(`..\LexPen\docs\plans\executed\PLAN-split-view.md`, `..\LexPen\docs\features.md` "Scroll together"), LexPen's
folder compare (`..\LexPen\src\FolderCompare.cs`, `..\LexPen\docs\plans\executed\PLAN-file-compare.md` 3.5) and
Foldex's plan for it (`..\foldex\docs\plans\42-PLAN-folder-compare.md`). Removing duplicates is plan 03; comparing by
similar pictures waits for it.

## 1. What this is about

Plan 01's window is a folder tree with one media pane. Looking through photos often means two or more folders at
once: an import against the archive, a backup against the original, the edits against the originals. Imostra cannot
show them in an arrangement made for that, cannot keep them scrolled in step, has one way of previewing, and cannot
tell which pictures are on both sides, which differ and which are on one side only.

## 2. The solution, in brief

A window holds the folder tree and any number of media panes as its children, each showing a folder of its own,
tabbed or next to and below each other, using the frame's docking. Focusing a pane highlights its folder in the tree;
choosing a folder in the tree opens it in the focused pane. An icon between two neighbouring panes binds them, as
often as wanted, so a chain of panes scrolls together, as LexPen's panes do: by position or by name (the name without
extension), keeping the distance they had, so one pane can be shifted alone and scrolling goes on together from
there. The same place starts a compare of the two panes (and their subfolders when asked, flattened), marking every
picture as LexPen does: equal, different, to check, on one side only; first by size and date, then by contents in
the background. Preview is per window: each pane its own, or one showing the focused item of the active pane. A later
part adds the marks for the same or a similar picture under another name, from plan 20's comparing of pictures.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Window shape | the tree, media panes as children, tabbed or side by side, the arrangement kept | plan 01 the frame | 3.1 |
| Pane folders | a folder per pane; the tree highlights the focused pane's folder and opens into it | window shape | 3.2 |
| Binding | the icon between two panes, chains of bound panes | window shape | 3.3 |
| Scroll together | bound panes by position or by name, distance kept, Alt+wheel, Level | binding | 3.3 |
| Preview modes | a preview per pane, or one following the active pane | plan 01 preview | 3.4 |
| Compare | two bound panes, optionally with subfolders: marks, second pass by contents, Stop | binding | 3.5 |
| Compare view | marks on the thumbnails, subfolders flattened, Differences only, next / previous difference | compare | 3.6 |
| A pair side by side | Enter on a marked picture: both in the side-by-side view | compare; plan 03 side-by-side view | 3.7 |
| Compare by picture | the same or a similar picture under another name | plan 20 comparing | 3.8 |
| Tests | unit and in the test copy | -- | 3.9 |

## 3. Details

### 3.1 Window shape

- A window has one root: the folder tree (plan 01 3.5). Its children are media panes, as many as wanted.
- Arranged with the frame's docking (Foldex plans 12, 14, 18): children as tabs in one group, or next to each other,
  or below each other, or mixed; dragged by their heads as any docked pane; floating when undocked.
- Quick arrangements in the ribbon (View > Panes) and F1: One pane, Two side by side, Two below each other, Tabs;
  Add pane, Close pane. Adding a pane opens it on the active pane's folder.
- The arrangement, each pane's folder, view and size, the bindings (3.3) and the preview mode (3.4) are kept with
  the window's session and the project (Foldex plan 15).
- The active pane: the one with the keyboard focus, shown by its head as in Foldex. Actions for one pane (preview,
  Level) act on it.

### 3.2 Pane folders

- Every pane shows a folder of its own; any two may show the same one.
- Focusing a pane highlights its folder in the tree (expanded to it and scrolled into view, the highlight in the
  tree's selection colour), so the tree always shows where the active pane is.
- Choosing a folder in the tree opens it in the focused pane (the one last active); the other panes keep theirs.
- A folder opened from within a pane (double click on a subfolder, breadcrumbs, history) changes that pane only, and
  the tree's highlight follows.
- Breadcrumbs and history per pane, as Foldex (plans 17, 29).

### 3.3 Binding and scrolling together

- **The icon**: on the divider between two panes that are next to or below each other, a small round button (a
  chain), as LexPen's scroll together button on its divider. Clicking it binds those two panes; clicking again
  unbinds them. On, it is in the accent colour.
- **Chains**: bindings can be made between any number of neighbours (A with B, B with C), so a row of panes scrolls
  together as one. Scrolling any pane of a chain scrolls all the others in it.
- Panes in one tab group have no divider between them and so no icon. A bound pane dragged elsewhere (into a tab
  group, floating) keeps its binding; its head shows the chain, a click on it there unbinds. A bound pane that is
  hidden behind a tab follows when shown.
- Kept in the window's session, as LexPen keeps scroll together.
- **Two ways**, a setting per window (View > Scroll together by):
  - **By position**: an item's position is its index in the pane's sorted, filtered list. Scrolling one pane so
    that item n is first in view scrolls each bound pane so that its item n + d is first, d being that pair's
    distance. Panes in different layouts or sizes (mosaic in one, grid in the other) still follow by item, not by
    pixel.
  - **By name**: the first item in view of the scrolled pane is looked up by its name without extension in each bound
    pane (`IMG_0001.jpg` meets `IMG_0001.png`); found, it is brought to the same place, d items on (the same row from
    the top when d is 0); not found, the item that sorts next by name is used. A pane sorted otherwise than by name
    still works; it scrolls to wherever that name stands. Two files with the same name without extension in one pane
    (a JPEG and a PNG, not a RAW pair, which plan 01 3.5 shows as one): the one with the same extension as the
    scrolled pane's item is taken, else the first.
- **Shifting one pane, as LexPen**: Alt + mouse wheel (and Alt + the scroll keys) scrolls one pane alone; the new
  distance to each bound neighbour is kept, and scrolling together goes on from there. So pictures can be lined up by
  hand when neither index nor name lines them up.
- **Level** (a second small button under the chain on the divider, View > Level the panes): sets that pair's
  distance to 0.
- Focus follows too, as an option (View > Focus together): moving the cursor in one pane moves it in the bound
  ones by the same rule, so the preview (3.4) of each pane shows the matching item.
- A pane at its end stops there; the others go on.
- Throttled to the page's frame rate; panes of thousands of items must not lag. [Cost per scroll of the name lookup
  in a folder of thousands: not yet calculated; a name index per pane is built when binding.]

### 3.4 Preview modes

- A setting per window (View > Preview), kept with the session:
  - **Per pane**: each media pane has its own preview child, docked beside or below it (where: the frame's
    docking, dragged as any pane), showing that pane's focused item.
  - **One preview**: a single preview pane in the window, showing the focused item of the active pane; switching
    panes switches what it shows.
  - **None**.
- The preview is plan 01's (Foldex plan 04): images large, videos played. Full screen (Enter, plan 01 3.12) is apart
  from it and works the same from any pane.
- With Focus together (3.3) on and Per pane, the previews show the matching items side by side: the quickest way
  to look at two versions of a picture.

### 3.5 Compare

- **Starting**: a compare is always between two neighbouring panes. A right-click on the chain icon between them
  (bound or not) gives Compare these panes; the ribbon (Tools > Compare panes) and F1 take the active pane and its
  bound neighbour, and when it has two, the one on its right or below. Starting binds the two when they were not.
  Options in the start dialog: With subfolders (off by default), the second pass on or off.
- **The host's compare**, as LexPen's and Foldex plan 42 3.1: both folders listed (with subfolders when asked;
  reparse points not followed, unreadable folders skipped), merged by path relative to each side, ignoring case,
  matched by name without extension as in 3.3. Several files with one name without extension on a side: paired by
  the same extension first; what is left is paired by name alone, and what is still left is on one side only.
- **Marks**, LexPen's:
  - `=` equal: same size, dates within 2 seconds;
  - `~` different: another size (which a JPEG against a PNG of the same picture always is);
  - `?` to check: same size, another date;
  - `<` only in the left (or upper) pane, `>` only in the right (or lower) pane;
  - `!` could not be read.
  A folder (with subfolders) is marked by what is inside it.
- **Second pass**, on a thread of its own, with Stop: the `?` pairs compared byte by byte, stopping at the first
  difference; equal contents with another date become `=`. The media store's fingerprint (plan 01 3.7.1) answers
  first where it has both files: two different fingerprints are `~` without reading.
- One compare per pair of panes; a chain of panes can hold a compare on each of its bindings, and a pane in two
  compares shows the marks of the one with the active neighbour.
- Read-only: nothing on disk changes. Copying across is not in this plan; removing what is double is plan 03.

### 3.6 Compare view

- The marks show on the thumbnails in both panes, as plan 01's icons (a corner mark with the sign and its colour),
  and as a Compare column in the Details view.
- With subfolders: each pane shows its folder's tree flattened: one list of every picture below it, its path
  relative to the compared folder as a label and a column, sorted by that path. A picture and its counterpart then
  line up when scrolled together by name.
- Show: all, or the differences only (the `=` hidden), per pane or both at once.
- Next / previous difference (F8 / Shift+F8 proposed, [whether free: not yet checked against plan 01's keys]) moves
  the cursor in the active pane, and with Focus together in the other.
- The compare scrolls its two panes together by name while it lasts; ending it (Close compare, or opening another
  folder in one of them) removes the marks and the flattening and gives back the binding the panes had.
- Again: compares anew; the folder cache's watchers (plan 01 3.9) mark a changed file `?` again.

### 3.7 A pair side by side

- Enter or a double click on a picture marked `~`, `?` or `=` opens both in the side-by-side view of plan 03 (3.6
  there): both pictures zoomed and panned together, with their size, dimensions, format, quality and dates.
- On a picture of one side only: full screen, as in any media pane (plan 01 3.12).

### 3.8 Compare by picture (later)

- Waits for plan 20's comparing of pictures (plan 20 3.4).
- A third pass, optional: the pictures left over on one side only (`<`, `>`) and those marked `~` are matched by
  plan 20's levels across both sides, regardless of name. New marks: `same picture` (a duplicate, plan 20 3.1: other
  bytes or another name) and `similar` (a relative at the folder's similarity level, plan 20 3.14), each pointing
  at its counterpart (hover shows its name; Enter opens the pair, 3.7).
- From there plan 03's duplicates window can be started on the result, both panes as its scope.

### 3.9 Tests

- Unit: the merge by relative path and by name without extension, with a JPEG and a PNG of one name on one side;
  the marks for every case (equal, other size, other date, one side, unreadable); the second pass turning `?` into
  `=` or `~`; Stop; the position and name mapping of scroll together (distance kept after a shift, name missing,
  other sort order, end of list); a chain of three panes.
- In the test copy: two and three panes side by side and tabbed; the tree highlighting the focused pane's folder and
  opening into it; binding by the icon, a chain, scrolling by position and by name, Alt+wheel and Level; the
  arrangement and bindings back after a restart; both preview modes; a compare of two folders with subfolders,
  flattened, the marks on the thumbnails (screenshots), Differences only, next / previous difference, a file changed
  during the compare.

## 4. Open questions

None.
