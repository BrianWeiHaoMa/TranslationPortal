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

  // Next passes over a local download already running, since nothing there needs the user until it finishes or fails;
  // every other unready engine state (not started, paused, failed, missing cloud key, lacking language) stays actionable.
  function nextActionable(lines) {
    return lines.find(item => !item.ready
      && !(item.id === 'engine' && item.lack === 'engine-not-ready' && engineStates.isDownloading(view.engine.name)));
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
    const following = nextActionable(lines);
    done.textContent = line.label + ' ready';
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
