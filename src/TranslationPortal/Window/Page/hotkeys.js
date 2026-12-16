'use strict';

// The Hotkeys & sounds view: each hotkey in the words the host sends, assignment and clearing; the Sounds card is
// sounds-card.js's and the switch under Push-to-talk push-to-talk-taps.js's, each handed the same view message and answers.
// The prompt waiting for a combination, a refused assignment's reason (shown while its row waits on for the next) and
// the line the host gives about what a row's key still does in other programs sit in the row they concern; an accepted
// one is a toast.
function makeHotkeysView(postIntent) {
  const view = document.getElementById('hotkeys-view');
  const assignButtons = Array.from(view.querySelectorAll('[data-hotkey]'));
  // Each row's refusal keeps the page-local dismissal, renewed by each new refusal the host or an answer gives.
  const rowRefusals = new Map(assignButtons.map((button) => {
    const hotkey = button.dataset.hotkey;
    const box = document.getElementById(hotkey + '-hotkey-box');
    const title = button.closest('.hotkey-row').querySelector('.title').textContent;
    const label = hotkey === 'pass-through' ? title : title.toLowerCase();
    return [
      hotkey,
      makeFeedback(hotkey + '-hotkey-refusal', 'the refusal of the ' + label + ' hotkey', {
        focusReturn: () => button,
        onDismiss: () => box.classList.remove('is-error'),
      }),
    ];
  }));
  // The host says which line a row carries; the page never guesses it from the key's words.
  const notes = new Map(assignButtons.map((button) => {
    const row = button.closest('.hotkey-row');
    const note = document.createElement('p');
    note.className = 'hotkey-note';
    note.id = button.dataset.hotkey + '-hotkey-note';
    note.hidden = true;
    row.insertBefore(note, row.querySelector('.hotkey-refusal'));
    return [button.dataset.hotkey, note];
  }));
  const sounds = makeSoundsCard(postIntent, view.querySelector('.hotkeys-stack'));
  const taps = makePushToTalkTapsSwitch(postIntent, view.querySelector('[data-hotkey-row="push-to-talk"]'));
  let state = null;
  // The assignment asked here and not yet answered, by intent number and hotkey.
  let asked = null;
  // An assignment this page asked for and the host refused at once, on the row it was asked for.
  let refusal = null;
  let refusalOccurrence = 0;
  const clears = new Map();
  const stops = new Set();

  function waitingFor() {
    return state?.waiting ?? asked?.hotkey ?? null;
  }

  // While a hotkey waits for its combination, the keys pressed belong to it: Space or Enter must not press a control
  // here again, and the page's own shortcuts must not act. A key's release is swallowed with its press, even once the
  // combination has ended the wait: Space presses a button on its release.
  const swallowed = new Set();
  function swallow(event) {
    const key = event.code || event.key;
    const pressed = event.type === 'keydown';
    if ((swallowed.has(key) && (event.repeat || !pressed)) || waitingFor() !== null) {
      if (pressed) {
        swallowed.add(key);
      } else {
        swallowed.delete(key);
      }
      event.preventDefault();
      event.stopPropagation();
    }
  }
  document.addEventListener('keydown', swallow, true);
  document.addEventListener('keyup', swallow, true);

  // The mouse's middle and side buttons pressed while a hotkey waits belong to it too: the middle one must not start
  // the browser's autoscroll, nor a side one go back or forward, which would leave the page. Their release is swallowed
  // with their press, even once the button has ended the wait, because going back happens on the release. The left
  // and right buttons are the page's: Stop is pressed with them.
  const hotkeyButtons = new Set([1, 3, 4]);
  const swallowedButtons = new Set();
  let releasedButton = null;
  function swallowButton(event) {
    if (!hotkeyButtons.has(event.button)) {
      return;
    }
    if (event.type === 'mousedown') {
      releasedButton = null;
      if (waitingFor() === null) {
        return;
      }
      swallowedButtons.add(event.button);
    } else if (event.type === 'mouseup') {
      if (!swallowedButtons.delete(event.button) && waitingFor() === null) {
        return;
      }
      releasedButton = event.button;
    } else if (releasedButton !== event.button && waitingFor() === null) {
      // The click that follows a release: swallowed only after a swallowed release of the same button.
      return;
    }
    event.preventDefault();
    event.stopPropagation();
  }
  for (const type of ['mousedown', 'mouseup', 'auxclick']) {
    document.addEventListener(type, swallowButton, true);
  }

  // Keyboard focus stays on what is shown: Stop while its row waits, the row's own button once it no longer does.
  function keepFocus(hotkey, waiting) {
    const box = document.getElementById(hotkey + '-hotkey-box');
    const prompt = box.querySelector('.hotkey-prompt');
    const idle = box.querySelector('.hotkey-idle');
    const from = waiting ? idle : prompt;
    if (from.contains(document.activeElement)) {
      (waiting ? prompt.querySelector('button') : document.getElementById('assign-' + hotkey + '-hotkey')).focus();
    }
  }

  function render() {
    const waiting = waitingFor();
    // The host names the hotkey a refusal concerns; nothing is guessed from its words or from what was clicked. A refusal
    // stays while its row waits on, so the next key pressed is seen to be the answer; until the host's state shows the
    // assignment just asked waiting, its refusal is an earlier assignment's.
    const caughtUp = asked === null || state?.waiting === asked.hotkey;
    const shown = refusal ?? (caughtUp ? state?.refusal : null) ?? null;
    for (const button of assignButtons) {
      const hotkey = button.dataset.hotkey;
      const row = state?.rows.find((item) => item.hotkey === hotkey);
      const words = document.getElementById(hotkey + '-hotkey-words');
      const box = document.getElementById(hotkey + '-hotkey-box');
      const unassigned = Boolean(row) && row.words === null;
      words.textContent = row ? (row.words ?? 'Not assigned') : '';
      words.classList.toggle('is-unassigned', unassigned);
      const note = notes.get(hotkey);
      note.textContent = row?.note ?? '';
      note.hidden = !row?.note;
      button.textContent = row && !unassigned ? 'Change' : 'Assign';
      button.disabled = !row || waiting !== null;
      button.setAttribute('aria-pressed', String(waiting === hotkey));
      box.classList.toggle('is-recording', waiting === hotkey);
      keepFocus(hotkey, waiting === hotkey);
      const status = document.getElementById(hotkey + '-hotkey-status');
      const prompt = waiting === hotkey ? 'Press keys or a mouse button for ' + (row?.label ?? button.closest('.hotkey-row').querySelector('.title').textContent) + '.' : '';
      if (status.textContent !== prompt) {
        status.textContent = prompt;
      }
      const mine = shown?.hotkey === hotkey ? shown : null;
      rowRefusals.get(hotkey)(mine?.text, { error: true, occurrence: mine?.occurrence });
      // A row waiting on keeps its recording look; its refusal's words stand under it.
      box.classList.toggle('is-error', waiting !== hotkey && !document.getElementById(hotkey + '-hotkey-refusal').hidden);
      const clear = document.getElementById('clear-' + hotkey + '-hotkey');
      if (clear) {
        clear.hidden = !row || !row.clearable || row.words === null;
        clear.disabled = waiting !== null || Array.from(clears.values()).includes(hotkey);
      }
    }
  }

  for (const button of assignButtons) {
    button.addEventListener('click', () => {
      refusal = null;
      asked = { id: postIntent('assign-hotkey', { hotkey: button.dataset.hotkey }), hotkey: button.dataset.hotkey };
      render();
    });
    const clear = document.getElementById('clear-' + button.dataset.hotkey + '-hotkey');
    if (clear) {
      clear.addEventListener('click', () => {
        clears.set(postIntent('clear-hotkey', { hotkey: button.dataset.hotkey }), button.dataset.hotkey);
        // Clear is disabled at once and hidden once cleared: focus moves to the row's own button rather than to nothing.
        button.focus({ preventScroll: true });
        render();
      });
    }
  }

  function stopAssigning() {
    stops.add(postIntent('stop-assigning-hotkey', {}));
  }

  for (const stop of view.querySelectorAll('.hotkey-prompt button')) {
    stop.addEventListener('click', stopAssigning);
  }

  return {
    showHeadphones(present) {
      sounds.showHeadphones(present);
    },
    show(message) {
      state = message;
      render();
      sounds.show(message);
      taps.show(message);
      // Sent once, and only to the page that asked for the assignment.
      if (message.confirmation) {
        window.tpToasts.show('save', message.confirmation);
      }
    },
    answer(answer) {
      if (asked && answer.id === asked.id) {
        refusal = answer.accepted ? null : { hotkey: asked.hotkey, text: answer.reason, occurrence: 'asked-' + ++refusalOccurrence };
        asked = null;
      } else if (clears.has(answer.id)) {
        clears.delete(answer.id);
      } else if (!stops.delete(answer.id)) {
        return sounds.answer(answer) || taps.answer(answer);
      }
      render();
      return true;
    },
    // Leaving the view or opening a dialog over it gives up an assignment still waiting, so every hotkey acts again.
    leave() {
      if (waitingFor() !== null && stops.size === 0) {
        stopAssigning();
      }
    },
  };
}
