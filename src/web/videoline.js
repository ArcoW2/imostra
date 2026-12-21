'use strict';
// The control line of a video (docs/plans/21-PLAN-video-streaming.md 3.6, 3.7): one line at the bottom of the video,
// the same in the preview (previewpane.js media) and in full screen (fullscreen.js show), in place of the browser's
// controls. Left to right: play / pause, back, forward, the position with its time, speed, turn left, turn right,
// mirror, brightness and contrast, sound. Turning, mirroring, brightness and contrast are for viewing only: CSS on the
// shown <video>, the file never changed. Its turn and mirror are kept per file while the page is loaded (VideoLooks), so
// the file shown again shows as it was left; brightness and contrast start from normal with each line.
//
// videoLine(video, host, { layout, id }): the line is put in `host` (positioned: the line lies over the video's bottom);
// `id` is the file's path, its turn kept under it; `layout()` is called when the video is turned another quarter, so
// the page fits it on its turned size (the line's `turned` says whether it stands across). Returns { el, playPause,
// back, forward, mute, turned, dispose }.

const VideoSpeeds = [0.25, 0.5, 1, 1.5, 2];
const VideoSkip = 5;           // s, back / forward while playing (3.6)
const VideoAimKept = 1000;     // ms after a press that the next press goes on from its aim [chosen, not measured]
const VideoFrameMax = 0.2;     // s, the longest a frame is taken to be (5 frames a second) [chosen, not measured]
// Per file (its path, lower case): { turn, mirror } as last left, the last VideoLooksMax files turned or mirrored, the
// one longest ago forgotten first (as full screen keeps a picture's zoom, fullscreen.js kept).
const VideoLooks = new Map();
const VideoLooksMax = 200;     // [chosen, not measured]
const VideoLineKept = 2000;   // ms the line stays after the mouse stops moving over the video [chosen, not measured]

// Drawings on a 16-unit grid, stroked in the text colour (as the ribbon's icons, ribbonicons.js).
const VIDEO_ICONS = {
  play: '<path d="M4.5 2.5v11l9-5.5z" fill="currentColor"/>',
  pause: '<path d="M4.5 2.5v11M11.5 2.5v11" stroke-width="2.4"/>',
  back: '<path d="M8 3.5L3.5 8 8 12.5M13 3.5L8.5 8l4.5 4.5"/>',
  forward: '<path d="M8 3.5l4.5 4.5L8 12.5M3 3.5L7.5 8 3 12.5"/>',
  turnLeft: '<path d="M3.5 7.5A5 5 0 1 1 6 12.3"/><path d="M1.5 5.5l2 2.2 2.3-2"/>',
  turnRight: '<path d="M12.5 7.5A5 5 0 1 0 10 12.3"/><path d="M14.5 5.5l-2 2.2-2.3-2"/>',
  mirror: '<path d="M8 1.5v13" stroke-dasharray="1.5 1.5"/><path d="M6 3.5L1.5 12.5H6zM10 3.5l4.5 9H10z"/>',
  picture: '<circle cx="8" cy="8" r="5.5"/><path d="M8 2.5a5.5 5.5 0 0 1 0 11z" fill="currentColor"/>',
  sound: '<path d="M2.5 6h2.5l3.5-3v10L5 10H2.5z"/><path d="M11 5.5a3.5 3.5 0 0 1 0 5M12.8 3.5a6.5 6.5 0 0 1 0 9"/>',
  muted: '<path d="M2.5 6h2.5l3.5-3v10L5 10H2.5z"/><path d="M10.5 6l4 4M14.5 6l-4 4"/>',
  down: '<path d="M4.5 6.5L8 10l3.5-3.5"/>',
  more: '<path d="M3.5 8h0M8 8h0M12.5 8h0" stroke-width="2.2"/>',
};
const videoIcon = name => `<svg viewBox="0 0 16 16" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">${VIDEO_ICONS[name]}</svg>`;

// 0:07, 12:41, 1:02:03.
function videoTime(s) {
  if (!Number.isFinite(s) || s < 0) s = 0;
  const h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60), sec = Math.floor(s % 60);
  return h ? `${h}:${String(m).padStart(2, '0')}:${String(sec).padStart(2, '0')}` : `${m}:${String(sec).padStart(2, '0')}`;
}

// `audio`: music (docs/plans/executed/22-PLAN-media-server.md 3.5): no turning, mirroring or picture menu; back and forward
// 5 s also while paused (no frames). `chapters`: a DVD title's chapters, their start in seconds (docs/plans/executed/27-PLAN-iso-and-dvd.md
// 3.6): marks on the position, and chapterNext / chapterPrevious.
function videoLine(video, host, { layout, id, audio = false, chapters = [] } = {}) {
  const v = video;
  const off = new AbortController(), opt = { signal: off.signal };
  const look = { turn: 0, mirror: false, brightness: 100, contrast: 100 };
  let aim = null, aimTimer = 0;   // back / forward while playing: where the last press aimed
  let frameLength = null;         // s, one frame's (null: not known yet)

  const node = (tag, className, html) => Object.assign(document.createElement(tag), { className }, html != null ? { innerHTML: html } : {});
  const button = (icon, title, run, extra = '') => {
    const b = node('button', `vl-button ${extra}`.trim(), videoIcon(icon));
    b.type = 'button';
    b.title = title;
    b.tabIndex = -1;   // the keys stay with the page (full screen's Left / Right step through the items; Space once)
    b.addEventListener('mousedown', e => e.preventDefault(), opt);   // not focused by a click either
    b.addEventListener('click', e => { e.stopPropagation(); run(b); }, opt);
    return b;
  };
  const slider = (min, max, step, value, input) => {
    const s = node('input', 'vl-slider');
    Object.assign(s, { type: 'range', min, max, step, value, tabIndex: -1 });
    s.addEventListener('input', () => input(+s.value), opt);
    s.addEventListener('pointerup', () => s.blur(), opt);
    return s;
  };

  const el = node('div', 'vl-line');
  const play = button('play', 'Play', () => playPause());
  const back = button('back', audio ? `Back ${VideoSkip} s` : 'Back: a frame while paused, 5 s while playing', () => step(-1));
  const fwd = button('forward', audio ? `Forward ${VideoSkip} s` : 'Forward: a frame while paused, 5 s while playing', () => step(1));
  const pos = slider(0, 0, 'any', 0, t => { aim = null; v.currentTime = t; });
  pos.classList.add('vl-position');
  let dragging = false;
  pos.addEventListener('pointerdown', () => { dragging = true; }, opt);
  pos.addEventListener('pointerup', () => { dragging = false; }, opt);
  // The chapters' marks over the position, placed once its length is known.
  const track = node('span', 'vl-track');
  const marks = chapters.filter(c => c > 0).map(c => Object.assign(node('span', 'vl-chapter'), { title: `Chapter ${chapters.indexOf(c) + 1}: ${videoTime(c)}` }));
  track.append(pos, ...marks);
  const time = node('span', 'vl-time', '0:00 / 0:00');
  const speed = node('button', 'vl-button vl-speed vl-extra', '1x');
  speed.type = 'button';
  speed.title = 'Speed';
  speed.tabIndex = -1;
  speed.addEventListener('mousedown', e => e.preventDefault(), opt);
  speed.addEventListener('click', e => { e.stopPropagation(); popup(speed, speedMenu); }, opt);
  const left = button('turnLeft', 'Turn left (for viewing only)', () => turn(-90), 'vl-extra');
  const right = button('turnRight', 'Turn right (for viewing only)', () => turn(90), 'vl-extra');
  const mirror = button('mirror', 'Mirror left-right (for viewing only)', () => { look.mirror = !look.mirror; applyLook(); }, 'vl-extra');
  const picture = button('picture', 'Brightness and contrast (for viewing only)', b => popup(b, pictureMenu), 'vl-extra');
  const more = button('more', 'More', b => popup(b, moreMenu), 'vl-more');
  const sound = button('sound', 'Sound off', () => mute());
  const volume = button('down', 'Volume', b => popup(b, volumeMenu), 'vl-small');
  el.append(play, back, fwd, track, time, speed, ...(audio ? [] : [left, right, mirror, picture]), more, sound, volume);
  host.append(el);

  // ---------- Playing ----------

  function playPause() {
    if (v.paused || v.ended) v.play().catch(() => {}); else v.pause();
  }
  function mute() { v.muted = !v.muted; }

  // The next chapter's start; the previous one's (this one's start when more than 3 s in [chosen, not measured]).
  function chapterNext() {
    const t = chapters.find(c => c > v.currentTime + 0.5);
    if (t != null) { aim = null; v.currentTime = t; }
  }
  function chapterPrevious() {
    const t = chapters.findLast(c => c < v.currentTime - 3) ?? 0;
    aim = null;
    v.currentTime = t;
  }

  // Paused: one frame back or on. Playing: 5 s, each press on from where the previous one aimed (3.6), so quick
  // presses add up.
  function step(dir) {
    if (!v.duration) return;
    if (!v.paused || audio) {
      aim = Math.max(0, Math.min(v.duration, (aim ?? v.currentTime) + dir * VideoSkip));
      clearTimeout(aimTimer);
      aimTimer = setTimeout(() => { aim = null; }, VideoAimKept);
      v.currentTime = aim;
      return;
    }
    frameStep(dir);
  }

  // A <video> has no frame step: the step is one frame's length, from the media times of two frames shown in turn
  // (requestVideoFrameCallback); not known yet, two frames are played without sound to learn it. Frames are taken to
  // lie one length apart from 0 (a constant frame rate); the seek aims at the middle of the next (previous) frame, so
  // a time on a frame's edge does not show the same one again.
  async function frameStep(dir) {
    const at = v.currentTime;
    if (!frameLength) await learnFrame();
    if (!frameLength) return;
    const n = Math.floor(at / frameLength + 0.001);
    v.currentTime = Math.max(0, Math.min(v.duration, (n + dir + 0.5) * frameLength));
  }
  function learnFrame() {
    if (!v.requestVideoFrameCallback) return Promise.resolve();
    const at = v.currentTime, wasMuted = v.muted;
    return new Promise(done => {
      const seen = [];
      let over = false;
      const finish = () => {
        if (over) return;
        over = true;
        v.pause();
        v.muted = wasMuted;
        if (seen.length === 2 && seen[1] > seen[0] && seen[1] - seen[0] <= VideoFrameMax) frameLength ??= seen[1] - seen[0];
        v.currentTime = at;
        done();
      };
      const take = (now, meta) => {
        if (over) return;
        seen.push(meta.mediaTime);
        if (seen.length < 2) v.requestVideoFrameCallback(take);
        else finish();
      };
      v.muted = true;
      v.requestVideoFrameCallback(take);
      v.play().catch(finish);
      setTimeout(() => { if (seen.length < 2) finish(); }, 1500);
    });
  }
  // One frame's length, from two frames shown in turn while playing: not across a seek (a paused seek counts as a
  // frame shown too), and not longer than VideoFrameMax.
  if (v.requestVideoFrameCallback) {
    let last = null;
    v.addEventListener('seeking', () => { last = null; }, opt);
    const watch = (now, meta) => {
      if (!el.isConnected || frameLength) return;
      const d = last && !v.paused && meta.presentedFrames === last.frames + 1 ? meta.mediaTime - last.time : 0;
      if (d > 0 && d <= VideoFrameMax) frameLength = d;
      last = { frames: meta.presentedFrames, time: meta.mediaTime };
      v.requestVideoFrameCallback(watch);
    };
    v.requestVideoFrameCallback(watch);
  }

  // ---------- Turning, mirroring, brightness, contrast (3.7) ----------

  function turn(by) {
    look.turn = (look.turn + by + 360) % 360;
    applyLook();
    layout?.();
  }
  // The turn and mirror kept for the file (none: forgotten); used now, the last to be forgotten.
  const lookKey = id ? id.toLowerCase() : null;
  function keepLook() {
    if (!lookKey) return;
    VideoLooks.delete(lookKey);
    if (look.turn || look.mirror) VideoLooks.set(lookKey, { turn: look.turn, mirror: look.mirror });
    while (VideoLooks.size > VideoLooksMax) VideoLooks.delete(VideoLooks.keys().next().value);
  }
  function applyLook() {
    v.style.transform = `rotate(${look.turn}deg)${look.mirror ? ' scaleX(-1)' : ''}`;
    v.style.filter = look.brightness === 100 && look.contrast === 100 ? '' : `brightness(${look.brightness}%) contrast(${look.contrast}%)`;
    keepLook();
    // Lit as turned: left (270) the left button, right (90) the right one, upside down (180) both.
    left.classList.toggle('on', look.turn === 270 || look.turn === 180);
    right.classList.toggle('on', look.turn === 90 || look.turn === 180);
    mirror.classList.toggle('on', look.mirror);
    picture.classList.toggle('on', look.brightness !== 100 || look.contrast !== 100);
  }

  // ---------- Menus ----------

  // A menu of the line: its own element (it holds sliders, which a frame menu (menu.js) has not), at the button,
  // inside the host. As the frame's menus: its button closes it on a second click, one menu open in the window (the
  // frame's menus closed when it opens; it closes when they open, menu.js closeMenus).
  let pop = null;
  function popup(opener, fill) {
    const again = pop?.opener === opener;
    popClose();
    if (again) return;
    if (typeof closeOtherMenus === 'function') closeOtherMenus();
    if (typeof closeMenus === 'function') closeMenus();
    const box = node('div', 'vl-pop menu');   // .menu: the frame's menus leave a press inside it alone (menu.js)
    fill(box);
    host.append(box);
    const h = host.getBoundingClientRect(), b = opener.getBoundingClientRect(), p = box.getBoundingClientRect();
    box.style.left = `${Math.max(4, Math.min(h.width - p.width - 4, b.left - h.left + b.width / 2 - p.width / 2))}px`;
    box.style.bottom = `${h.bottom - el.getBoundingClientRect().top + 4}px`;
    pop = { el: box, opener };
    shown();
    // Registered with the frame's menus where the page has them (the preview), so their rules hold: closed by a press
    // elsewhere, by Esc, by another menu opening and by the window (closeMenus).
    if (typeof openMenus !== 'undefined') {
      const stand = { el: { remove: () => {} }, rows: [], key: e => { if (e.key === 'Escape') { closeMenus(); return true; } return false; },
        closed: () => { if (pop?.stand === stand) popClose(); } };
      pop.stand = stand;
      openMenus.push(stand);
      menuOpener = opener;
    }
  }
  function popClose() {
    if (!pop) return;
    const p = pop;
    pop = null;
    p.el.remove();
    if (p.stand && typeof openMenus !== 'undefined') {
      const i = openMenus.indexOf(p.stand);
      if (i >= 0) openMenus.splice(i, 1);
    }
  }
  // A page without the frame's menus (full screen): a press outside closes it; on its button, the button's click
  // closes it (popup), Esc closes it.
  if (typeof openMenus === 'undefined') {
    document.addEventListener('pointerdown', e => {
      if (pop && !pop.el.contains(e.target) && !pop.opener.contains(e.target)) popClose();
    }, { capture: true, signal: off.signal });
    document.addEventListener('keydown', e => {
      if (pop && e.key === 'Escape') { e.preventDefault(); e.stopImmediatePropagation(); popClose(); }
    }, { capture: true, signal: off.signal });
  }

  const item = (label, checked, run) => {
    const r = node('div', `vl-item${checked ? ' on' : ''}`);
    r.textContent = label;
    r.addEventListener('click', e => { e.stopPropagation(); run(); popClose(); }, opt);
    return r;
  };
  function speedMenu(box) {
    for (const s of VideoSpeeds) box.append(item(`${s}x`, v.playbackRate === s, () => { v.playbackRate = s; }));
  }
  const labelled = (label, s) => { const r = node('label', 'vl-row'); r.append(node('span', 'vl-label', label), s); return r; };
  function pictureMenu(box) {
    const bright = slider(20, 300, 1, look.brightness, x => { look.brightness = x; applyLook(); });
    const contrast = slider(20, 300, 1, look.contrast, x => { look.contrast = x; applyLook(); });
    const reset = item('Back to normal', false, () => { look.brightness = look.contrast = 100; applyLook(); });
    // A double click on a slider (or its name) sets it back to normal, the other kept (as the Settings' sliders).
    const normal = (row, s, key) => {
      row.addEventListener('dblclick', e => { e.stopPropagation(); look[key] = 100; s.value = 100; applyLook(); }, opt);
      return row;
    };
    box.append(normal(labelled('Brightness', bright), bright, 'brightness'), normal(labelled('Contrast', contrast), contrast, 'contrast'), reset);
  }
  function volumeMenu(box) {
    box.append(labelled('Volume', slider(0, 1, 0.01, v.volume, x => { v.volume = x; if (x > 0) v.muted = false; })));
  }
  // Too narrow: speed, turn, mirror, brightness and contrast as items of More.
  function moreMenu(box) {
    box.append(item(`Speed: ${v.playbackRate}x`, false, () => setTimeout(() => popup(more, speedMenu))));
    if (audio) return;
    box.append(item('Turn left', look.turn === 270 || look.turn === 180, () => turn(-90)), item('Turn right', look.turn === 90 || look.turn === 180, () => turn(90)),
      item('Mirror', look.mirror, () => { look.mirror = !look.mirror; applyLook(); }),
      item('Brightness and contrast...', false, () => setTimeout(() => popup(more, pictureMenu))));
  }

  // ---------- What the line shows ----------

  function update() {
    const paused = v.paused || v.ended;
    play.innerHTML = videoIcon(paused ? 'play' : 'pause');
    play.title = paused ? 'Play' : 'Pause';
    sound.innerHTML = videoIcon(v.muted || v.volume === 0 ? 'muted' : 'sound');
    sound.title = v.muted ? 'Sound on' : 'Sound off';
    speed.textContent = `${v.playbackRate}x`;
    if (Number.isFinite(v.duration)) pos.max = v.duration;
    if (Number.isFinite(v.duration) && v.duration > 0)
      chapters.filter(c => c > 0).forEach((c, i) => { marks[i].style.left = `${Math.min(100, c / v.duration * 100)}%`; });
    if (!dragging) pos.value = aim ?? v.currentTime;
    time.textContent = `${videoTime(aim ?? v.currentTime)} / ${videoTime(v.duration)}`;
    el.classList.toggle('paused', paused);
    if (paused) shown();
  }
  for (const ev of ['play', 'pause', 'ended', 'timeupdate', 'seeking', 'durationchange', 'loadedmetadata', 'volumechange', 'ratechange'])
    v.addEventListener(ev, update, opt);

  // Too narrow: the time goes first, then speed, turn, mirror, brightness and contrast move into More.
  function fit() {
    el.classList.remove('no-time', 'narrow');
    if (el.scrollWidth > el.clientWidth) el.classList.add('no-time');
    if (el.scrollWidth > el.clientWidth) el.classList.add('narrow');
  }
  const sizes = new ResizeObserver(fit);
  sizes.observe(el);

  // Shown while the mouse is over the video or the line, and for a moment after; always while paused or a menu is open.
  // Music: always (nothing else to see).
  let hideTimer = 0;
  function shown() {
    el.classList.add('on');
    clearTimeout(hideTimer);
    if (audio) return;
    hideTimer = setTimeout(() => {
      if (!v.paused && !v.ended && !pop && !el.matches(':hover')) el.classList.remove('on');
    }, VideoLineKept);
  }
  host.addEventListener('pointermove', shown, opt);
  host.addEventListener('pointerleave', () => { if (!v.paused && !pop && !audio) { clearTimeout(hideTimer); el.classList.remove('on'); } }, opt);

  function dispose() {
    off.abort();
    sizes.disconnect();
    clearTimeout(hideTimer);
    clearTimeout(aimTimer);
    popClose();
    el.remove();
    v.style.transform = v.style.filter = '';
  }

  // As the file was left (VideoLooks).
  const keptLook = lookKey && VideoLooks.get(lookKey);
  if (keptLook) Object.assign(look, keptLook);
  applyLook();
  if (keptLook?.turn) layout?.();
  update();
  shown();
  return { el, playPause, back: () => step(-1), forward: () => step(1), mute, chapterNext, chapterPrevious, turned: () => look.turn % 180 !== 0, dispose };
}

// ---------- Keys (full screen: it has no keys.js) ----------

// A key press as keys.json writes it ("Comma", "Shift+/"), as the frame's keys.js strokeOf names it: by the physical key.
const VideoKeyNames = { Backquote: '`', Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']', Backslash: '\\', Semicolon: ';',
  Quote: "'", Period: '.', Comma: 'Comma', Slash: '/', Tab: 'Tab', Enter: 'Enter', NumpadEnter: 'Enter', Escape: 'Esc', Space: 'Space',
  Backspace: 'Backspace', Insert: 'Ins', Delete: 'Del', Home: 'Home', End: 'End', PageUp: 'PgUp', PageDown: 'PgDn',
  ArrowLeft: 'Left', ArrowRight: 'Right', ArrowUp: 'Up', ArrowDown: 'Down', NumpadAdd: 'NumPlus', NumpadSubtract: 'NumMinus' };
function videoKeyStroke(e) {
  const c = e.code;
  const name = /^Key[A-Z]$/.test(c) ? c[3] : /^Digit\d$/.test(c) ? c[5] : /^Numpad\d$/.test(c) ? 'Num' + c[6]
    : /^F\d{1,2}$/.test(c) ? c : VideoKeyNames[c];
  if (!name) return null;
  const altGr = !!e.getModifierState?.('AltGraph');
  return (e.ctrlKey || altGr ? 'Ctrl+' : '') + (e.altKey || altGr ? 'Alt+' : '') + (e.shiftKey ? 'Shift+' : '') + name;
}
// The line's method for a key: keys.json's action for it when it is a video's ("video.back" -> "back"), else null.
function videoKeyOp(map, stroke) {
  const call = stroke && map?.[stroke];
  const name = Array.isArray(call) ? call[0] : call;
  return typeof name === 'string' && /^video\.(playPause|back|forward|mute|chapterNext|chapterPrevious)$/.test(name) ? name.slice(6) : null;
}
