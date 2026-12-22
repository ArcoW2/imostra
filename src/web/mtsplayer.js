'use strict';
// An .mts or .m2ts video (docs/plans/executed/22-PLAN-media-server.md 3.6): WebView2 plays neither MPEG-TS nor (everywhere)
// AC-3, so the host repacks it while it plays (src/Media/Mts/MtsFile.cs) and the player is fed through Media Source:
// the header, then pieces from where it plays on. Winding outside what is loaded asks for the pieces from there;
// what lies far behind is removed, so a long video does not fill the player's memory.

// How far ahead the pieces are fetched, and how much is kept behind the playing position, in seconds: chosen, not
// measured.
const MtsAhead = 30;
const MtsBehind = 30;

// Every other video the page's player does not play the same way: ffmpeg in the host makes it H.264 and FLAC
// (docs/plans/executed/28-PLAN-ffmpeg.md 3.2, 3.3; src/Media/Ff/Transcoded.cs): a DVD's VOB, AVI (DV tapes), Windows Media,
// MPEG (camcorders' .mpg and .mod), and the like.
function isMts(url) {
  try {
    return /\.(mts|m2ts|m2t|ts|vob|mpg|mpeg|mpe|m2v|mp2v|mod|tod|avi|dv|dif|asf|wmv|wm|dvr-ms|wtv|flv|3gp|3gpp|3g2|3gp2|rm|rmvb|mxf|ogv)$/i
      .test(new URL(url).pathname);
  } catch { return false; }
}

// The player's source: a video it cannot play through Media Source, anything else as it is. One it was given as it
// is and then could not play (a codec in an MP4, MOV or MKV it does not have) goes through Media Source after all.
function playSource(v, url) {
  v.playSourceUrl = url;
  if (isMidi(url)) return midiPlay(v, url);
  if (isMts(url) && window.MediaSource) { mtsPlay(v, url); return; }
  v.src = url;
  if (!window.MediaSource) return;
  v.addEventListener('error', () => {
    // MEDIA_ERR_DECODE (3) or MEDIA_ERR_SRC_NOT_SUPPORTED (4), on this source still.
    if (v.playSourceUrl === url && v.error && v.error.code >= 3) mtsPlay(v, url);
  }, { once: true });
}

function mtsPlay(v, url) {
  const ask = (op, more = '') => `${url}?mts=${op}${more}`;
  // What the host says of the file (length, codecs) and its MP4 header: asked once.
  let info = null, init = null;
  const meta = (async () => {
    info = await (await fetch(ask('info'))).json();
    init = await (await fetch(ask('init'))).arrayBuffer();
  })();
  let current = null, ours = false;

  // A Media Source of its own from `at` (seconds) on. Wound, the player gets a new one: AVCHD's GOPs are open, and
  // pieces put into the one it decodes from made its decoder fail (seen: decode errors after winding, also when what
  // was loaded was removed first); a piece in a new one starts without what needs the GOP before.
  function open(at) {
    if (current) { current.dead = true; current.ctrl?.abort(); }
    const s = current = { ms: new MediaSource(), sb: null, ctrl: null, busy: false, again: false, atEnd: false, dead: false, starts: [] };
    const old = v.src;
    v.src = URL.createObjectURL(s.ms);
    if (old.startsWith('blob:')) URL.revokeObjectURL(old);
    s.ms.addEventListener('sourceopen', async () => {
      try {
        await meta;
        if (s.dead) return;
        s.sb = s.ms.addSourceBuffer(info.mime);
        s.ms.duration = info.duration;
        await append(s, init.slice(0));
      } catch { fail(s); return; }
      if (at > 0) { ours = true; v.currentTime = at; }
      pump(s);
    }, { once: true });
  }

  const live = s => !s.dead && v.isConnected && s.ms.readyState !== 'closed';
  const fail = s => { if (!s.dead && s.ms.readyState === 'open') try { s.ms.endOfStream('network'); } catch { } };
  const wait = s => new Promise((ok, no) => {
    const done = () => { s.sb.removeEventListener('error', bad); ok(); };
    const bad = () => { s.sb.removeEventListener('updateend', done); no(new Error('append')); };
    s.sb.addEventListener('updateend', done, { once: true });
    s.sb.addEventListener('error', bad, { once: true });
  });
  const append = async (s, buf) => { if (s.sb.updating) await wait(s); s.sb.appendBuffer(buf); await wait(s); };
  const remove = async (s, a, b) => { if (b <= a) return; if (s.sb.updating) await wait(s); s.sb.remove(a, b); await wait(s); };
  // A piece appended. A full player (QuotaExceededError; seen on a 1080p AVCHD camera file: full after two 25 MB
  // pieces, 20 s) lets go of the pieces before the one playing and, when there are none, waits for the
  // position to move on, then appends again. A piece's only key frame is its first, and a removal takes the frames up
  // to the next key frame with it, so only whole pieces go: up to the start of the piece playing.
  const fill = async (s, buf, from) => {
    for (;;) {
      if (s.sb.updating) await wait(s);
      s.sb.abort();
      try { s.sb.appendBuffer(buf); await wait(s); s.starts.push(from); return; }
      catch (e) { if (e.name !== 'QuotaExceededError') throw e; }
      const t = v.currentTime, start = Math.max(0, ...s.starts.filter(x => x <= t)) - 0.1;
      if (s.sb.buffered.length && s.sb.buffered.start(0) < start - 0.1) await remove(s, 0, start);
      else await new Promise(ok => setTimeout(ok, 1000));
      if (!live(s)) return;
    }
  };
  // The end of the loaded stretch the position is in; null when it is in none.
  const loadedTo = (s, t) => {
    const b = s.sb.buffered;
    for (let i = 0; i < b.length; i++) if (b.start(i) - 0.2 <= t && t < b.end(i)) return b.end(i);
    return null;
  };

  async function pump(s) {
    if (!s.sb) return;
    if (s.busy) { s.again = true; return; }
    s.busy = true;
    try {
      while (live(s) && !s.atEnd) {
        const t = v.currentTime, to = loadedTo(s, t);
        if (to !== null && to - t > MtsAhead) break;
        s.ctrl = new AbortController();
        // Following what is loaded, or from the position.
        const r = await fetch(ask('piece', `&at=${Math.round((to ?? t) * 90000)}`), { signal: s.ctrl.signal });
        if (!r.ok) throw new Error(`piece ${r.status}`);
        const next = r.headers.get('X-Next'), buf = await r.arrayBuffer();
        if (!live(s)) break;
        const behind = v.currentTime - MtsBehind;
        if (behind > 0 && s.sb.buffered.length && s.sb.buffered.start(0) < behind) await remove(s, 0, behind);
        // Each piece a coded frame group of its own (abort() starts one; a piece starts on a key frame): appended as
        // one run, Chrome stopped decoding every second piece after its first frames, the sound playing on (seen on
        // DVD titles: a piece fine alone and after the one before it, but not once the one after it came).
        if (buf.byteLength) await fill(s, buf, to ?? t);
        if (!live(s)) break;
        if (next === 'end') {
          s.atEnd = true;
          if (s.ms.readyState === 'open' && !s.sb.updating) s.ms.endOfStream();
        }
      }
    } catch (e) {
      if (e.name !== 'AbortError' && live(s)) fail(s);
    } finally {
      s.busy = false;
      if (s.again && !s.dead) { s.again = false; pump(s); }
    }
  }

  v.addEventListener('seeking', () => {
    if (ours) { ours = false; return; }   // the position a new Media Source was opened at
    if (!current?.sb) return;
    const playing = !v.paused, rate = v.playbackRate;
    open(v.currentTime);
    v.playbackRate = rate;
    if (playing && v.isConnected) v.play().catch(() => { });   // never one taken out of the page: it would play unseen
  });
  v.addEventListener('timeupdate', () => { if (current && !current.busy && !current.atEnd) pump(current); });
  open(0);
}

// ---------- MIDI (docs/plans/executed/29-PLAN-midi.md 3.3, 3.4) ----------

// A MIDI file: the host makes it sound with a SoundFont and serves it as a WAV. When it cannot (no SoundFont where the
// setting says, or the shipped one taken out) the player says so instead, with a button to choose a SoundFont file and
// a link to a page to download one. The button asks the page's host: `midiPick` (full screen sets it; a preview's page
// asks its window, which shows the preview again once one is chosen).
const MidiSoundFontPage = 'https://schristiancollins.com/generaluser.php';
function isMidi(url) {
  try { return /\.(mid|midi|rmi|kar)$/i.test(new URL(url).pathname); } catch { return false; }
}
function midiPlay(v, url) {
  v.src = url;
  v.addEventListener('error', async () => {
    if (v.playSourceUrl !== url) return;
    let check = { ready: true };
    try { check = await (await fetch(`${url}?midi=check`)).json(); } catch { }
    if (check.ready && !check.problem || v.playSourceUrl !== url || !v.isConnected) return;
    midiNotice(v, check.ready ? check.problem : null);
  }, { once: true });
}
// `problem`: why the SoundFont or the MIDI file cannot be read (the host's words); none: the SoundFont set is not there.
function midiNotice(v, problem = null) {
  const box = Object.assign(document.createElement('div'), { className: 'midi-notice' });
  box.append(Object.assign(document.createElement('div'), {
    textContent: problem ? `${problem}.` : 'A MIDI file holds notes, not sound: it is played with a SoundFont (a bank of instruments), and the one set is not there.' }));
  const pick = Object.assign(document.createElement('button'), { textContent: 'Choose a SoundFont file...' });
  pick.addEventListener('click', () => (window.midiPick ?? (() => toWindow({ kind: 'midiPick' })))());
  const link = Object.assign(document.createElement('a'), { href: MidiSoundFontPage, target: '_blank', rel: 'noopener',
    textContent: 'Download one: GeneralUser GS (free)' });
  const row = Object.assign(document.createElement('div'), { className: 'midi-notice-row' });
  row.append(pick, link);
  box.append(row);
  v.after(box);
}

