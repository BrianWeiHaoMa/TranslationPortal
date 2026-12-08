'use strict';

// Session's empty transcript, once Outgoing can translate: one click into a call, the headphone test beside it, and a
// way to give Incoming its key (G6, G11, G13, G21, G29). Each switch is the existing intent, refused or confirmed on its
// own terms with its own sound; a refusal shows as that direction's banner.
function makeSessionStart(postIntent) {
  const startCall = document.getElementById('start-call');
  const startCallLabel = document.getElementById('start-call-label');
  const startTest = document.getElementById('start-headphone-test');
  const testReason = document.getElementById('start-headphone-test-reason');
  const keyLine = document.getElementById('incoming-key-line');
  const assignIncoming = document.getElementById('assign-incoming-from-session');
  let view = null;
  let empty = true;
  // Unknown until the first `hotkeys` message: the line never shows for a key that may be assigned.
  let incomingKeyAssigned = true;

  // With no call app chosen Incoming has nothing to start, so the one click starts Outgoing alone (G13, G21).
  function callAppChosen() {
    return Boolean(view?.incoming?.callApp?.path);
  }

  function render() {
    if (!view) {
      return;
    }
    const off = view.outgoing.mode === 'off';
    const test = view.headphoneTest;
    const idleEmpty = empty && off && !test.active;
    // Translating needs no headphones (G21), so only what Outgoing lacks for translating holds the button back.
    const startable = idleEmpty && view.outgoing.translatingLacks.length === 0;
    startCall.hidden = !startable;
    startCall.disabled = !startable;
    startCallLabel.textContent = callAppChosen() ? 'Start call · Translating + Incoming' : 'Start translating';

    // On the empty transcript an unready test stays in view with what it needs; beside entries it steps aside.
    startTest.hidden = !off || test.active || (!empty && test.lacks.length > 0);
    startTest.disabled = startTest.hidden || test.lacks.length > 0;
    const reason = idleEmpty && test.lacks.length > 0 ? 'Test needs: ' + setupLackWords(view, test.lacks[0]) : '';
    testReason.hidden = !reason;
    testReason.textContent = reason;
    if (reason) startTest.setAttribute('aria-describedby', testReason.id);
    else startTest.removeAttribute('aria-describedby');

    keyLine.hidden = !idleEmpty || incomingKeyAssigned;
  }

  startCall.addEventListener('click', () => {
    postIntent('outgoing-mode', { mode: 'translating' });
    if (callAppChosen() && !view.incoming.on) {
      postIntent('incoming-mode', { mode: 'on' });
    }
  });

  // The Hotkeys row's own Assign runs the capture, so Stop, leaving the view and a duplicate's refusal behave as there.
  assignIncoming.addEventListener('click', () => {
    openMessageView('hotkeys-view');
    const assign = document.getElementById('assign-incoming-hotkey');
    document.querySelector('[data-hotkey-row="incoming"]').scrollIntoView({ block: 'nearest' });
    if (!assign.disabled) {
      assign.click();
    }
  });

  return {
    show(next) {
      view = next;
      render();
    },
    transcriptEmpty(isEmpty) {
      empty = isEmpty;
      render();
    },
    showHotkeys(message) {
      const rows = Array.isArray(message?.rows) ? message.rows : [];
      incomingKeyAssigned = rows.some(row => row.hotkey === 'incoming' && row.words);
      render();
    },
  };
}
