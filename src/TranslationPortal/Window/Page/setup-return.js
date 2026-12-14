'use strict';

// The way back through first-run setup (G21): the rail's Session item counts the setup lines still unready while
// Session's list shows them, and any visit to a view that fixes an unready line — from Session's setup list, the rail,
// a banner's lead or Go to fix, the header's Engine chip, or Next — says once that line is ready and offers the next
// actionable unready line or the way back to Session. What it follows is the setup line, never the view, since two lines
// share Audio. page.js hands it each view opening and host message.
(() => {
  const strip = document.getElementById('setup-return');
  const done = document.getElementById('setup-return-done');
  const next = document.getElementById('setup-return-next');
  const back = document.getElementById('setup-return-session');
  const left = document.getElementById('nav-session-left');
  const leftCount = document.getElementById('nav-session-left-count');
  // While the private headphone test can already run, it leads instead of the virtual microphone's steps (G29).
  const tryNote = document.createElement('span');
  tryNote.className = 'setup-return-try-note';
  tryNote.id = 'setup-return-try-note';
  tryNote.textContent = 'Ready to try · only you will hear it';
  tryNote.hidden = true;
  done.after(tryNote);
  const tryTest = document.createElement('button');
  tryTest.type = 'button';
  tryTest.className = 'btn btn-small btn-primary';
  tryTest.id = 'setup-return-try';
  tryTest.textContent = 'Try in headphones';
  tryTest.setAttribute('aria-describedby', tryNote.id);
  tryTest.hidden = true;
  next.before(tryTest);
  let view = null;
  let hasCallEntry = false;
  // What this visit is watching on `view`: unready setup line ids (`ids`) and the watched line that became ready (`doneId`).
  let followed = null;

  function unreadyLinesForView(targetView) {
    if (!view) return [];
    return setupLines(view)
      .filter(line => !line.ready && fixingView(line.lack, line.offeredBy)?.[0] === targetView)
      .map(line => line.id);
  }

  function render() {
    const lines = view ? setupLines(view) : [];
    const unready = lines.filter(line => !line.ready);
    // Counted whenever Session's setup list shows (empty or beside headphone-test entries), not while translating, testing, or after a call entry.
    const counted = Boolean(view) && !hasCallEntry && setupListShown(view, lines);
    left.hidden = !counted;
    leftCount.textContent = counted ? String(unready.length) : '';
    if (followed && shownViewName() !== followed.view) followed = null;
    if (followed) {
      const newlyReady = followed.ids.find(id => lines.find(item => item.id === id)?.ready);
      if (newlyReady) {
        followed.doneId = newlyReady;
        followed.ids = followed.ids.filter(id => id !== newlyReady);
      }
      const doneLine = followed.doneId ? lines.find(item => item.id === followed.doneId) : null;
      if (doneLine && !doneLine.ready) {
        if (!followed.ids.includes(doneLine.id)) followed.ids.unshift(doneLine.id);
        followed.doneId = null;
      }
    }
    const line = followed?.doneId ? lines.find(item => item.id === followed.doneId && item.ready) : null;
    strip.hidden = !line;
    if (strip.hidden) return;
    const testLeads = headphoneTestLeads(view, lines);
    const following = testLeads ? null : actionableSetupLine(view, lines);
    done.textContent = line.label + ' ready';
    tryNote.hidden = !testLeads;
    tryTest.hidden = !testLeads;
    next.hidden = !following;
    next.textContent = following ? 'Next: ' + following.label : '';
    next.dataset.line = following?.id ?? '';
  }

  // Every route into or out of a view passes through page.js openView (already inside tpShell.leaveView).
  function opened(targetView, arriving, lineId = null, leadsIn = false) {
    if (!view) {
      followed = null;
    } else if (lineId) {
      const line = setupLines(view).find(item => item.id === lineId);
      followed = line && !line.ready ? { view: targetView, ids: [lineId], doneId: null } : null;
    } else if (arriving) {
      const ids = unreadyLinesForView(targetView);
      followed = ids.length ? { view: targetView, ids, doneId: null } : null;
    } else if (!leadsIn) {
      followed = null;
    }
    render();
  }

  next.addEventListener('click', () => {
    const line = view && setupLines(view).find(item => item.id === next.dataset.line);
    if (line) openFix(line.lack, line.offeredBy);
  });
  back.addEventListener('click', () => openMessageView('session-view'));
  // Straight to Session with the test asked for; the host's answer says any lack that arrived meanwhile (G29).
  // Focus rests on Session's rail item: the test's own controls change while it starts.
  tryTest.addEventListener('click', () => window.tpShell.leaveView(() => {
    window.tpShell.openView('session-view');
    document.querySelector('[data-view="session-view"][aria-current="page"]')?.focus();
    window.tpShell.startHeadphoneTest();
  }));

  window.tpSetupReturn = {
    opened,
    transcriptState(callEntry) {
      hasCallEntry = Boolean(callEntry);
      render();
    },
    received(message) {
      if (message.type === 'view') view = message;
      render();
    },
  };
})();
