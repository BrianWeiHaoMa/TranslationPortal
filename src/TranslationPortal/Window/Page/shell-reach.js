'use strict';

// Reach and glanceability across the shell, handed each host message by page.js once it has shown it: each header
// direction switch is one Tab stop whose arrow keys move focus without switching; a finished outcome is said once in
// a hidden polite region; and a band along the top edge shows the outgoing mode, a headphone test, and the user's own
// voice reaching the call, at the edge of vision.
(() => {
  const groups = Array.from(document.querySelectorAll('.status .segmented'));
  const announcer = document.getElementById('transcript-announcer');
  const band = document.getElementById('mode-band');
  // The entries whose outcome is said, or was already final when a recovered page was sent it again (G18).
  const said = new Set();
  const keptLines = 5;

  function segmentsOf(group) {
    return Array.from(group.querySelectorAll('.seg'));
  }

  // The group's one Tab stop: the focused segment while focus is inside it, otherwise the pressed one.
  function syncStops(group) {
    const segments = segmentsOf(group);
    const focused = segments.find((segment) => segment === document.activeElement);
    const stop = focused || segments.find((segment) => segment.getAttribute('aria-pressed') === 'true') || segments[0];
    for (const segment of segments) {
      segment.tabIndex = segment === stop ? 0 : -1;
    }
  }

  const moves = {
    ArrowLeft: (index, count) => (index + count - 1) % count,
    ArrowRight: (index, count) => (index + 1) % count,
    Home: () => 0,
    End: (index, count) => count - 1,
  };

  // Arrows only move focus: a mode changes on Enter or Space, as a click, so moving plays no mode sound (G30).
  // Raw Input hotkeys are read by the host whichever program has focus, so nothing here can stop one (G11).
  for (const group of groups) {
    group.addEventListener('keydown', (event) => {
      const move = moves[event.key];
      if (!move || event.altKey || event.ctrlKey || event.metaKey) return;
      const segments = segmentsOf(group).filter((segment) => !segment.disabled);
      const index = segments.indexOf(document.activeElement);
      if (index < 0) return;
      event.preventDefault();
      segments[move(index, segments.length)].focus();
      syncStops(group);
    });
    group.addEventListener('focusin', () => syncStops(group));
    group.addEventListener('focusout', (event) => {
      // Focus is still on the leaving segment during focusout, so the pressed one takes the stop back by name.
      if (!group.contains(event.relatedTarget)) {
        for (const segment of segmentsOf(group)) {
          segment.tabIndex = segment.getAttribute('aria-pressed') === 'true' ? 0 : -1;
        }
      }
    });
    syncStops(group);
  }

  // Says an entry's outcome once, when it becomes final while this page watches: never a stage on the way, a revision
  // of an outcome already said, or an outcome already final in what a recovered page is sent again. Each is a line of
  // its own added to the polite region, so outcomes finishing together are each read, the same words twice included;
  // only the latest few are kept, and a removal is never read.
  function announce(entry) {
    if (!entry.outcome || said.has(entry.number)) return;
    said.add(entry.number);
    if (entry.replayed) return;
    const { opening, text, language } = transcriptOutcomeAnnouncement(entry);
    const line = document.createElement('p');
    line.textContent = text ? opening + ': ' : opening;
    if (text) {
      const words = document.createElement('span');
      words.textContent = text;
      if (language) words.lang = language;
      line.append(words);
    }
    announcer.append(line);
    while (announcer.childElementCount > keptLines) announcer.firstElementChild.remove();
  }

  // A headphone test runs only in off (G29), and the user's own voice is carried by the mode, not by a held key (G26).
  function showBand(view) {
    const mode = view.outgoing.mode;
    const test = mode === 'off' && Boolean(view.headphoneTest?.active);
    band.hidden = mode !== 'translating' && mode !== 'pass-through' && !test;
    band.dataset.mode = mode;
    band.classList.toggle('is-test', test);
    band.classList.toggle('is-own-voice', mode === 'translating' && Boolean(view.outgoing.carriesOwnVoice));
    band.classList.toggle('is-capturing', mode === 'translating' && Boolean(view.microphoneMeter?.capturing));
  }

  // Browser refresh, print, and developer-tools shortcuts do nothing in the app window, leaving Ctrl+F and editing keys
  // untouched (F3, S9). Kept in sync with MainWindow.IsSuppressedBrowserKey (MainWindowBrowserKeys.cs).
  window.addEventListener('keydown', (event) => {
    if (event.altKey || event.metaKey) return;
    const key = event.key;
    const lower = key.length === 1 ? key.toLowerCase() : '';
    const suppress = key === 'F5' || key === 'BrowserRefresh' || key === 'F12'
      || (event.ctrlKey && (lower === 'r' || lower === 'p' || (event.shiftKey && lower === 'i')));
    if (suppress) {
      event.preventDefault();
    }
  });

  window.tpShellReach = {
    received(message) {
      if (message.type === 'view') {
        showBand(message);
        groups.forEach(syncStops);
      } else if (message.type === 'entry') {
        announce(message);
      }
    },
  };
})();
