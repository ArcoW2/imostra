'use strict';
// The Edit info pane's page (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.12; its pane: media.js EditInfoView): the
// information panel for what the window says (target: the selected pictures, the focused one for the histogram), its
// reading and saving asked of the host through the window. A new selection with changes not saved: asked first (3.8);
// Cancel keeps the pictures it had.

let asks = 0;
const answers = new Map();
paneHandlers.answer = m => {
  answers.get(m.req)?.(m.value);
  answers.delete(m.req);
};
function hostAsk(msg) {
  const req = ++asks;
  return new Promise(done => {
    answers.set(req, done);
    toWindow({ kind: 'host', req, msg });
  });
}

let target = { ids: [], others: 0, focus: null, settings: {} };
let picture = null;   // the focused picture, for the histogram: an <img> from the host (this page's own site)
const editPanel = new InfoPanel(document.getElementById('panel'), {
  ask: hostAsk,
  settings: () => target.settings ?? {},
  setSetting: (name, value) => toWindow({ kind: 'setSetting', name, value }),
  picture: () => target.video ? undefined : picture,
  pin: null,
});

function pictureOf(id) {
  if (!id) return null;
  const img = new Image();
  img.decoding = 'async';
  img.src = `/~media/file?w=1600&h=1600&p=${encodeURIComponent(id)}`;
  img.onload = () => editPanel.pictureChanged();
  return img;
}

// The pane about to close (media.js EditInfoView.beforeClose): changes asked about or saved first (3.8); at once a
// word that it is asking, then whether it may go.
paneHandlers.leave = async m => {
  toWindow({ kind: 'leaving', req: m.req });
  toWindow({ kind: 'left', req: m.req, ok: await editPanel.leave() });
};

const sameIds = (a, b) => a.length === b.length && a.every((id, k) => id.toLowerCase() === b[k]?.toLowerCase());
let pending = null, busy = false;
paneHandlers.target = async t => {
  pending = t;
  if (busy) return;
  busy = true;
  while (pending) {
    const next = pending;
    pending = null;
    if (!sameIds(next.ids, editPanel.ids) && editPanel.dirty() && !(await editPanel.leave())) continue;   // Cancel: as it was
    const again = sameIds(next.ids, editPanel.ids);
    if (next.focus !== target.focus) picture = pictureOf(next.focus);
    target = next;
    if (!again) await editPanel.show(next.ids);
    else editPanel.pictureChanged();
    if (!next.ids.length) editPanel.status('Select pictures in a pane to see and change their information.');
    else if (next.others) editPanel.status(`${next.others} other item${next.others > 1 ? 's' : ''} left out: no pictures or videos.`);
  }
  busy = false;
};
