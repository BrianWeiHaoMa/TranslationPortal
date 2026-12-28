'use strict';

// Session's start controls while Outgoing is off and no test is on: one click into a call (or Translating alone unless
// Incoming can start too), the empty-state headphone test beside it with every lack it has, leading while only the
// virtual microphone is missing, the call app's steps beside Start until a first call, and a way to give Incoming its
// key once setup is ready (G6, G11, G13, G20, G21, G29, N1).
function makeSessionStart(postIntent) {
  const startCall = document.getElementById('start-call');
  const startCallLabel = document.getElementById('start-call-label');
  const startTest = document.getElementById('start-headphone-test');
  const testReason = document.getElementById('start-headphone-test-reason');
  const keyLine = document.getElementById('incoming-key-line');
  const assignIncoming = document.getElementById('assign-incoming-from-session');
  // Said only while the private test leads: the cable can wait (G29).
  const testNote = document.createElement('p');
  testNote.className = 'start-reason';
  testNote.id = 'start-headphone-test-note';
  testNote.textContent = 'Only you will hear this. You can set up the call app afterward.';
  testNote.hidden = true;
  document.getElementById('transcript-empty-actions').after(testNote);
  // The one manual step left once VB-CABLE arrives, for someone this page saw setting up (N1: Audio's steps only instruct).
  const callAppSteps = document.createElement('button');
  callAppSteps.type = 'button';
  callAppSteps.className = 'btn';
  callAppSteps.id = 'setup-call-app';
  callAppSteps.textContent = 'Set up call app';
  callAppSteps.hidden = true;
  startCall.after(callAppSteps);
  let view = null;
  let empty = true;
  let hasCallEntry = false;
  // Kept for the page's life: Clear and withdrawal empty the transcript, but neither undoes a first call or a setup seen.
  let sawUnfinishedSetup = false;
  let everHadCallEntry = false;
  // The one start-headphone-test awaiting its answer: a second press before it would only be refused.
  let testAsked = null;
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
    const idle = off && !headphoneTestRuns(view);
    const idleEmpty = empty && idle;
    const lines = setupLines(view);
    const allSetupReady = lines.every(line => line.ready);
    sawUnfinishedSetup ||= !allSetupReady;
    // Translating needs no headphones (G21), so only what Outgoing lacks for translating holds the button back.
    // Offered on the empty transcript and after headphone tests, before an ordinary call entry arrives.
    const starting = Boolean(view.outgoing.translatingPending);
    const startable = idle && !hasCallEntry && view.outgoing.translatingLacks.length === 0;
    startCall.hidden = !startable;
    startCall.disabled = !startable || starting;
    startCallLabel.textContent = starting
      ? (view.incoming?.pending ? 'Starting call…' : outgoingStartingWords(view))
      : (incomingCanStart() ? 'Start call · Translating + Incoming' : 'Start translating');
    callAppSteps.hidden = !startable || !sawUnfinishedSetup || everHadCallEntry || !view.virtualMicrophone.present;

    // On the empty transcript an unready test stays in view with every lack it has; once on, the head's switch turns it off.
    startTest.hidden = !idleEmpty;
    startTest.disabled = startTest.hidden || test.lacks.length > 0;
    const reason = idleEmpty ? headphoneTestReason(view) : '';
    testReason.hidden = !reason;
    testReason.textContent = reason;
    testNote.hidden = !idleEmpty || !headphoneTestLeads(view, lines);
    const described = reason ? testReason.id : testNote.hidden ? '' : testNote.id;
    if (described) startTest.setAttribute('aria-describedby', described);
    else startTest.removeAttribute('aria-describedby');
    syncSessionPrimary(document.getElementById('session-readiness'), lines, view);

    // Kept out of an unfinished setup and once a call has entries; offered once every setup row is ready and Incoming has no key.
    keyLine.hidden = !idle || hasCallEntry || !allSetupReady || incomingKeyAssigned;
  }

  startCall.addEventListener('click', () => {
    if (view?.outgoing?.translatingPending) {
      return;
    }
    const startIncoming = incomingCanStart();
    postIntent('outgoing-mode', { mode: 'translating' });
    if (startIncoming) {
      postIntent('incoming-mode', { mode: 'on' });
    }
  });

  assignIncoming.addEventListener('click', () => assignHotkeyFromSession('incoming'));
  callAppSteps.addEventListener('click', openCallAppSteps);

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
      everHadCallEntry ||= callEntry;
      render();
    },
    askHeadphoneTest() {
      if (testAsked === null) testAsked = postIntent('start-headphone-test', {});
    },
    answered(answer) {
      if (answer.id === testAsked) testAsked = null;
    },
    showHotkeys(message) {
      const rows = Array.isArray(message?.rows) ? message.rows : [];
      incomingKeyAssigned = rows.some(row => row.hotkey === 'incoming' && row.words);
      render();
    },
  };
}
