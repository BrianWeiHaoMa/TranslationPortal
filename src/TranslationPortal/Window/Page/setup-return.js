'use strict';

// The way back through first-run setup (G21): the rail's Session item counts the setup lines still unready while
// Session's list shows them, and a view opened from that list says once its line is ready, offering the next unready
// line or the way back to Session. What it follows is the setup line, never the view, since two lines share Audio.
// page.js hands it each host message once shown; it leaves setup navigation at any rail or tab visit.
(() => {
  const strip = document.getElementById('setup-return');
  const done = document.getElementById('setup-return-done');
  const next = document.getElementById('setup-return-next');
  const back = document.getElementById('setup-return-session');
  const left = document.getElementById('nav-session-left');
  const leftCount = document.getElementById('nav-session-left-count');
  const readiness = document.getElementById('session-readiness');
  const transcriptEmpty = document.getElementById('transcript-empty');
  let view = null;
  // The setup line the user is fixing, and the view it was opened in; null outside setup navigation.
  let followed = null;

  function shownView() {
    return document.querySelector('.rail [data-view][aria-current="page"]')?.dataset.view ?? null;
  }

  // The control that fixes a line, in the order worth trying; the first one the user can reach takes focus. With no
  // VB-CABLE listed, that is the link to VB-CABLE's page in Audio's words.
  function fixingControls(line) {
    switch (line.id) {
      case 'engine':
        if (line.lack === 'engine-language') return ['#profiles-view'];
        return view.engine.name === 'gemini'
          ? ['#gemini-key', '#replace-gemini-key', '#engines-view']
          : ['#download-local-models', '#engines-view'];
      case 'devices':
        return view.microphone.present ? ['#headphones-choice'] : ['#microphone-choice'];
      case 'profile':
        return ['#new-profile', '#profiles-view'];
      case 'virtual-microphone':
        return ['#audio-virtual-mic-remedy a[href]', '#virtual-microphone-heading'];
      default:
        return [];
    }
  }

  // Leaving the view, recording the route and focusing the fix are one act, held whole for a changed profile draft.
  function follow(line) {
    const [target] = fixingView(line.lack) ?? [];
    if (!target) return;
    window.tpShell.leaveView(() => {
      followed = { id: line.id, view: target };
      openMessageView(target);
      const control = fixingControls(line).map(selector => document.querySelector(selector))
        .find(element => element && !element.disabled && element.getClientRects().length);
      if (control) {
        control.focus({ preventScroll: true });
        control.scrollIntoView({ block: 'nearest' });
      }
      render();
    });
  }

  function render() {
    const lines = view ? setupLines(view) : [];
    const unready = lines.filter(line => !line.ready);
    // Session holds the list only while its transcript is empty; once an entry shows, there is no list to count.
    const counted = Boolean(view) && setupListShown(view, lines) && !transcriptEmpty.hidden;
    left.hidden = !counted;
    leftCount.textContent = counted ? String(unready.length) : '';
    if (followed && shownView() !== followed.view) followed = null;
    const line = followed && lines.find(item => item.id === followed.id);
    strip.hidden = !line?.ready;
    if (strip.hidden) return;
    const following = unready[0];
    done.textContent = line.label + ' ready';
    next.hidden = !following;
    next.textContent = following ? 'Next: ' + following.label : '';
    next.dataset.line = following?.id ?? '';
  }

  // A line's own button on Session's list starts setup navigation once it opened the line's view; a download started
  // there, or VB-CABLE's page opened in the browser, leaves Session where it is.
  readiness.addEventListener('click', event => {
    const button = event.target.closest('button[id^="setup-"]');
    const id = button?.id.slice('setup-'.length);
    const destination = button?.dataset.destination;
    if (!id || !destination) return;
    // Queued behind the button's own leaving, so a held press records its route only once the view opened.
    window.tpShell.leaveView(() => {
      if (shownView() !== destination) return;
      followed = { id, view: destination };
      render();
    });
  });
  next.addEventListener('click', () => {
    const line = view && setupLines(view).find(item => item.id === next.dataset.line);
    if (line) follow(line);
  });
  back.addEventListener('click', () => window.tpShell.leaveView(() => {
    followed = null;
    openMessageView('session-view');
    render();
  }));
  for (const button of document.querySelectorAll('.rail button, .tabs [data-view]')) {
    button.addEventListener('click', () => window.tpShell.leaveView(() => {
      followed = null;
      render();
    }));
  }
  // Any other way out of the followed view (a banner's or the dock's button) leaves setup navigation too.
  document.addEventListener('click', () => {
    if (followed && shownView() !== followed.view) render();
  });

  window.tpSetupReturn = {
    received(message) {
      if (message.type === 'view') view = message;
      render();
    },
  };
})();
