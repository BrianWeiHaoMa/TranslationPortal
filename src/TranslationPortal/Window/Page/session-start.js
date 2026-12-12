'use strict';

// Session's start controls while Outgoing is off and no test is on: one click into a call (or Translating alone unless
// Incoming can start too), the empty-state headphone test beside it with every lack it has, and a way to give Incoming
// its key once setup is ready (G6, G11, G13, G21, G29).
function makeSessionStart(postIntent) {
  const startCall = document.getElementById('start-call');
  const startCallLabel = document.getElementById('start-call-label');
  const startTest = document.getElementById('start-headphone-test');
  const testReason = document.getElementById('start-headphone-test-reason');
  const keyLine = document.getElementById('incoming-key-line');
  const assignIncoming = document.getElementById('assign-incoming-from-session');
  let view = null;
  let empty = true;
  let hasCallEntry = false;
  // Unknown until the first `hotkeys` message: the line never shows for a key that may be assigned.
  let incomingKeyAssigned = true;

  // Incoming starts beside Translating only when it is off and lacks nothing (G13, G21); otherwise the click starts
  // Translating alone so it never promises Incoming only to raise a refusal and warning sound (G30).
  function incomingCanStart() {
    return Boolean(view?.incoming && !view.incoming.on && !view.incoming.pending
      && Array.isArray(view.incoming.lacks) && view.incoming.lacks.length === 0);
  }

  function render() {
    if (!view) {
      return;
    }
    const off = view.outgoing.mode === 'off';
    const test = view.headphoneTest;
    const idle = off && !test.active;
    const idleEmpty = empty && idle;
    const lines = setupLines(view);
    const allSetupReady = lines.every(line => line.ready);
    // Translating needs no headphones (G21), so only what Outgoing lacks for translating holds the button back.
    // Offered on the empty transcript and after headphone tests, before an ordinary call entry arrives.
    const startable = idle && !hasCallEntry && view.outgoing.translatingLacks.length === 0;
    startCall.hidden = !startable;
    startCall.disabled = !startable;
    startCallLabel.textContent = incomingCanStart() ? 'Start call · Translating + Incoming' : 'Start translating';
    syncSessionPrimary(document.getElementById('session-readiness'), lines);

    // On the empty transcript an unready test stays in view with every lack it has; once on, the head's switch turns it off.
    startTest.hidden = !idleEmpty;
    startTest.disabled = startTest.hidden || test.lacks.length > 0;
    const reason = idleEmpty ? headphoneTestReason(view) : '';
    testReason.hidden = !reason;
    testReason.textContent = reason;
    if (reason) startTest.setAttribute('aria-describedby', testReason.id);
    else startTest.removeAttribute('aria-describedby');

    // Kept out of an unfinished setup and once a call has entries; offered once every setup row is ready and Incoming has no key.
    keyLine.hidden = !idle || hasCallEntry || !allSetupReady || incomingKeyAssigned;
  }

  startCall.addEventListener('click', () => {
    const startIncoming = incomingCanStart();
    postIntent('outgoing-mode', { mode: 'translating' });
    if (startIncoming) {
      postIntent('incoming-mode', { mode: 'on' });
    }
  });

  assignIncoming.addEventListener('click', () => assignHotkeyFromSession('incoming'));

  return {
    show(next) {
      view = next;
      render();
    },
    refresh() {
      render();
    },
    transcriptState(isEmpty, callEntry) {
      empty = isEmpty;
      hasCallEntry = callEntry;
      render();
    },
    showHotkeys(message) {
      const rows = Array.isArray(message?.rows) ? message.rows : [];
      incomingKeyAssigned = rows.some(row => row.hotkey === 'incoming' && row.words);
      render();
    },
  };
}
