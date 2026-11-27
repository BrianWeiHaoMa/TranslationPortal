'use strict';

// The Hotkeys & sounds view: each hotkey in the words the host sends, assignment, clearing, and the mode sounds' silencing.
function makeHotkeysView(postIntent) {
  const view = document.getElementById('hotkeys-view');
  const assignButtons = Array.from(view.querySelectorAll('[data-hotkey]'));
  const waitingBox = document.getElementById('hotkey-waiting');
  const waitingText = document.getElementById('hotkey-waiting-text');
  const stop = document.getElementById('stop-assigning-hotkey');
  const feedback = document.getElementById('hotkey-feedback');
  const silenced = document.getElementById('mode-sounds-silenced');
  let state = null;
  // The assignment asked here and not yet answered, by intent number and hotkey.
  let asked = null;
  let refusal = null;
  const clears = new Map();
  const stops = new Set();
  let silencing = null;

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
    if ((!pressed && swallowed.delete(key)) || waitingFor() !== null) {
      if (pressed) {
        swallowed.add(key);
      }
      event.preventDefault();
      event.stopPropagation();
    }
  }
  document.addEventListener('keydown', swallow, true);
  document.addEventListener('keyup', swallow, true);

  function labelOf(hotkey) {
    return state?.rows.find((row) => row.hotkey === hotkey)?.label ?? hotkey;
  }

  function render() {
    const waiting = waitingFor();
    for (const button of assignButtons) {
      const row = state?.rows.find((item) => item.hotkey === button.dataset.hotkey);
      const words = document.getElementById(button.dataset.hotkey + '-hotkey-words');
      words.textContent = row ? (row.words ?? 'Not assigned') : '';
      words.classList.toggle('is-unassigned', Boolean(row) && row.words === null);
      button.disabled = !row || waiting !== null;
      button.setAttribute('aria-pressed', String(waiting === button.dataset.hotkey));
      const clear = document.getElementById('clear-' + button.dataset.hotkey + '-hotkey');
      if (clear) {
        clear.hidden = !row || !row.clearable || row.words === null;
        clear.disabled = waiting !== null || Array.from(clears.values()).includes(button.dataset.hotkey);
      }
    }
    waitingBox.hidden = waiting === null;
    waitingText.textContent = waiting === null ? '' : 'Press the key or combination for ' + labelOf(waiting) + '.';
    const shown = refusal ?? state?.feedback ?? null;
    feedback.hidden = !shown?.text;
    feedback.textContent = shown?.text ?? '';
    feedback.classList.toggle('is-error', shown?.accepted === false);
    // Always the saved value, even while a change asked here awaits its answer (the view follows the saved document).
    if (state) {
      silenced.checked = state.modeSoundsSilenced;
    }
    silenced.disabled = !state || silencing !== null;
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
        render();
      });
    }
  }

  function stopAssigning() {
    stops.add(postIntent('stop-assigning-hotkey', {}));
  }

  stop.addEventListener('click', stopAssigning);

  silenced.addEventListener('change', () => {
    const proposed = silenced.checked;
    // A refused save may send no new state. Keep showing the saved value while waiting.
    silenced.checked = state.modeSoundsSilenced;
    silencing = postIntent('set-mode-sounds-silenced', { value: String(proposed) });
    render();
  });

  return {
    show(message) {
      state = message;
      render();
    },
    answer(answer) {
      if (asked && answer.id === asked.id) {
        asked = null;
        refusal = answer.accepted ? null : { accepted: false, text: answer.reason };
      } else if (clears.has(answer.id)) {
        clears.delete(answer.id);
      } else if (answer.id === silencing) {
        silencing = null;
      } else if (!stops.delete(answer.id)) {
        return false;
      }
      render();
      return true;
    },
    // Leaving the view gives up an assignment still waiting, so every hotkey acts again.
    leave() {
      if (waitingFor() !== null) {
        stopAssigning();
      }
    },
  };
}
