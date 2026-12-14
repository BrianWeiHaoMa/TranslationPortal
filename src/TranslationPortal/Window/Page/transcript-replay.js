'use strict';

// Replay (G18): each entry the host holds for replay shows a Replay button beside its Copy, which plays that entry's
// voice again in the headphones only; pressed while it plays, it asks to stop, and another entry's button takes over.
// The host's replay-state names the entries held and the one playing, which keeps its Stop even once the bound lets it
// go; the page shows exactly that, whichever of it and the entries arrives first (Composition Window). The replay
// hotkey, once assigned, is named in each button's tooltip.
function makeTranscriptReplay({ shown, postIntent, element, transcriptScroll }) {
  let available = new Set();
  let playing = null;
  let hotkeyWords = null;

  function makeIcon(name) {
    const icon = element('i', 'icon ' + name);
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }

  // Whether the button showed or hid, which can change its row's height where no room is kept for it.
  function sync(button) {
    const number = Number(button.dataset.number);
    const isPlaying = playing === number;
    const held = isPlaying || available.has(number);
    const label = isPlaying ? 'Stop replay' : 'Replay in headphones';
    button.setAttribute('aria-label', label);
    button.setAttribute('aria-pressed', String(isPlaying));
    button.title = hotkeyWords ? label + ' (' + hotkeyWords + ' replays the latest)' : label;
    button.querySelector('.icon').className = 'icon ' + (isPlaying ? 'i-close' : 'i-headphones');
    if (button.classList.contains('is-unheld') === held) {
      const hadFocus = document.activeElement === button;
      button.classList.toggle('is-unheld', !held);
      // A Replay that hides while focused hands focus to its row's Copy, never to the page itself.
      if (hadFocus && !held) button.closest('.entry')?.querySelector('.entry-copy')?.focus({ preventScroll: true });
      return true;
    }
    return false;
  }

  // The entry's Replay, made on its first revision and kept through later ones, like its Copy.
  function rowReplay(entry, existing) {
    let button = existing;
    if (!button) {
      button = element('button', 'btn btn-small btn-ghost entry-replay');
      button.type = 'button';
      button.id = 'entry-' + entry.number + '-replay';
      button.dataset.number = String(entry.number);
      button.classList.add('is-unheld');
      button.append(makeIcon('i-headphones'));
      // Stop says so: a stop crossing the clip's end must not start it again.
      button.addEventListener('click', () => postIntent('replay-entry', button.getAttribute('aria-pressed') === 'true'
        ? { number: button.dataset.number, stop: 'true' } : { number: button.dataset.number }));
    }
    sync(button);
    return button;
  }

  function syncAll() {
    let changed = false;
    for (const { row } of shown.values()) {
      const button = row.querySelector('.entry-replay');
      if (button) changed = sync(button) || changed;
    }
    // Rows grew or shrank in place: the list keeps the reader's passage, or its newest line (transcript-scroll.js).
    if (changed) transcriptScroll.rowsResized();
  }

  return {
    rowReplay,
    received(message) {
      if (message.type === 'replay-state') {
        available = new Set(message.available);
        playing = message.playing;
        syncAll();
      } else if (message.type === 'hotkeys') {
        hotkeyWords = message.rows.find((row) => row.hotkey === 'replay')?.words ?? null;
        syncAll();
      }
    },
  };
}
