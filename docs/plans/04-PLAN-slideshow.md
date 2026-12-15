# Plan 04: Slideshow

Status: not started; see Status.

- 2026-11-27: draft.

Builds on plan 01's full screen (plan 01 3.12): the slideshow is full screen going on by itself. Its music builds on
plan 22's music (local audio files and a media server's music, plan 22 3.5).

## 1. What this is about

Full screen (plan 01 3.12) shows one picture at a time and goes on only when Left or Right is pressed. There is no
way to let the pictures of a folder, or a selection of them, go by on their own, and no way to play music one piece
after another.

## 2. The solution, in brief

A slideshow is full screen moving to the next item after an interval. It shows the selected items when more than one
is selected, else the pane's whole list, as sorted and filtered there, optionally with its subfolders, in order or
shuffled, once or looped. Space pauses, Left and Right step, Escape ends with the cursor on the item shown last.
Pictures use full screen's size modes; videos play to their end; the next picture is read ahead so the change is
immediate. Music plays one piece after another, behind a slideshow or on its own, in an order chosen: as listed,
by name, by album, by artist, shuffled or at random.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Starting | from a pane or from full screen; what it shows | plan 01 full screen | 3.1 |
| Running | interval, order, loop, keys, read-ahead | starting | 3.2 |
| Videos and GIFs | how long they stay | running; open question 1 | 3.3 |
| Changes between pictures | cut or fade | running; open question 2 | 3.4 |
| Music | audio one after another, behind a slideshow or on its own, in an order chosen | running; plan 22 music | 3.6 |
| Tests | unit and in the test copy | -- | 3.5 |

## 3. Details

### 3.1 Starting

- View > Slideshow in the ribbon, F1, and a key (F5 proposed, [whether free: not yet checked against plan 01's
  keys]), from a media pane or from full screen.
- **What it shows**: more than one item selected: those; else the pane's whole list, as sorted and filtered there,
  starting at the focused item. Folders are passed over; a RAW shown with its JPEG (plan 01 3.5) is one item.
- **With subfolders**: a choice in Settings > Media > Slideshow (off by default); on, every item below the folder,
  sorted by path, as plan 02's flattened list (plan 02 3.6).
- From full screen it starts at the item shown, on the same monitor.

### 3.2 Running

- **Interval**: a setting, [default: not yet decided; set in the first build]; + and - change it while running,
  shown briefly on the screen.
- **Order**: as listed, or shuffled (each item once per round). **Loop**: once (ending back in the pane) or again
  from the start; both settings, also switched while running.
- **Keys**: Space pauses and goes on (a small mark while paused), Left / Right step and restart the interval, Home /
  End, Escape ends. The size keys of full screen work as there (plan 01 3.12).
- **Read-ahead**: the next item decoded while the current one shows, so a change never waits on the disk; on a slow
  network share the interval waits for the next item rather than show a blank screen.
- Windows' screen saver and sleep held off while it runs.
- Ending leaves the pane's cursor on the item shown last.

### 3.3 Videos and GIFs

- Proposal (open question 1): a video plays to its end, then the show goes on; an animated GIF stays for its
  animation once or the interval, whichever is longer.

### 3.4 Changes between pictures

- Proposal (open question 2): a setting, Cut (at once) or Fade (a short cross-fade).

### 3.6 Music

- **What plays**: the audio items selected, else every audio item of the pane's list (a folder of music, an album
  of a media server), optionally with subfolders as 3.1. Local files and a media server's music alike (plan 22).
- **On its own**: Play all on an audio pane (ribbon and a key, [which key: not yet checked against keys.json]) plays
  the list in the preview's player, one piece after another, without full screen.
- **Behind a slideshow**: a setting names what plays (a folder, or the music chosen last with Play all); it starts
  with the show, goes on across pictures and stops when the show ends. A video in the show plays with its own sound
  and the music paused meanwhile.
- **Orders**: as listed in the pane; by name; by album (album, then disc and track number); by artist (artist, album,
  track); shuffled (each piece once per round); at random (each next piece drawn anew, repeats possible). Album,
  artist and track come from the shell (System.Music.AlbumTitle, System.Music.Artist, System.Music.TrackNumber) or
  the media server's Browse answer (`upnp:album`, `upnp:artist`, `upnp:originalTrackNumber`). **Loop**: once or
  again from the start. Order and loop are settings, also switched while playing.
- **Keys** while music plays: next and previous piece, pause; [which keys: not yet checked against keys.json and
  full screen's own].
- The next piece is read ahead, so a change has no gap waiting on the disk or the server.

### 3.5 Tests

- Unit: the list built from a selection, from a pane, with subfolders; shuffled order holding each item once per
  round; loop and once.
- In the test copy: a slideshow of a folder of photos, GIFs, RAWs and videos; pause, step, interval changed while
  running; a slow folder on a share (no blank screen); the cursor on the item shown last after Escape.
- Unit: each music order (by album with disc and track, by artist, shuffled once per round, random); loop and once.
- In the test copy: Play all on a local music folder and on a media server album; music behind a slideshow, paused
  for a video and going on after it.

## 4. Open questions

1. **Videos in a slideshow.** Play to the end (3.3), play only for the interval, or leave videos out? Suggestion:
   play to the end, with a setting to cut them at the interval.
2. **Changes between pictures.** Cut and Fade (3.4), or more transitions (slide, zoom), or no choice at all?
   Suggestion: Cut and Fade only.
3. **More than this.** Information over the picture (name, date), a show on a second monitor while browsing on the
   first: in this plan, or later? Suggestion: later, each when wanted.
