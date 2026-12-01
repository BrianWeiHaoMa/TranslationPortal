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
  const soundsSwitch = document.getElementById('mode-sounds-switch');
  const soundsList = document.getElementById('mode-sounds-list');
  let state = null;
  // The assignment asked here and not yet answered, by intent number and hotkey.
  let asked = null;
  let lastAssignedHotkey = null;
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

  function labelOf(hotkey) {
    return state?.rows.find((row) => row.hotkey === hotkey)?.label ?? hotkey;
  }

  function errorHotkeyFor(shown) {
    if (!shown || shown.accepted !== false || !shown.text) {
      return null;
    }
    if (lastAssignedHotkey) {
      return lastAssignedHotkey;
    }
    if (!state) {
      return null;
    }
    for (const row of state.rows) {
      if (shown.text.includes(row.label + ' stays') ||
          shown.text.includes(row.label + ' still uses') ||
          shown.text.includes('The ' + row.hotkey + ' hotkey was not changed')) {
        return row.hotkey;
      }
    }
    return null;
  }

  function render() {
    const waiting = waitingFor();
    const shown = refusal ?? state?.feedback ?? null;
    const errorHotkey = waiting === null ? errorHotkeyFor(shown) : null;
    for (const button of assignButtons) {
      const hotkey = button.dataset.hotkey;
      const row = state?.rows.find((item) => item.hotkey === hotkey);
      const words = document.getElementById(hotkey + '-hotkey-words');
      const box = document.getElementById(hotkey + '-hotkey-box');
      const unassigned = Boolean(row) && row.words === null;
      words.textContent = row ? (row.words ?? 'Not assigned') : '';
      words.classList.toggle('is-unassigned', unassigned);
      button.textContent = row && !unassigned ? 'Change' : 'Assign';
      button.disabled = !row || waiting !== null;
      button.setAttribute('aria-pressed', String(waiting === hotkey));
      if (box) {
        box.classList.toggle('is-recording', waiting === hotkey);
        box.classList.toggle('is-error', errorHotkey === hotkey);
      }
      const clear = document.getElementById('clear-' + hotkey + '-hotkey');
      if (clear) {
        clear.hidden = !row || !row.clearable || row.words === null;
        clear.disabled = waiting !== null || Array.from(clears.values()).includes(hotkey);
      }
    }
    waitingBox.hidden = waiting === null;
    waitingText.textContent = waiting === null ? '' : 'Press the key or combination for ' + labelOf(waiting) + '.';
    feedback.hidden = !shown?.text;
    feedback.textContent = shown?.text ?? '';
    feedback.classList.toggle('is-error', shown?.accepted === false);
    // Always the saved value, even while a change asked here awaits its answer (the view follows the saved document).
    if (state) {
      silenced.checked = state.modeSoundsSilenced;
      soundsSwitch.setAttribute('aria-checked', String(!state.modeSoundsSilenced));
      soundsList.classList.toggle('is-silenced', state.modeSoundsSilenced);
    }
    const toggleDisabled = !state || silencing !== null;
    silenced.disabled = toggleDisabled;
    soundsSwitch.disabled = toggleDisabled;
  }

  function requestSilenced(proposed) {
    if (!state || silencing !== null) {
      return;
    }
    // A refused save may send no new state. Keep showing the saved value while waiting.
    silenced.checked = state.modeSoundsSilenced;
    silencing = postIntent('set-mode-sounds-silenced', { value: String(proposed) });
    render();
  }

  for (const button of assignButtons) {
    button.addEventListener('click', () => {
      refusal = null;
      lastAssignedHotkey = button.dataset.hotkey;
      asked = { id: postIntent('assign-hotkey', { hotkey: button.dataset.hotkey }), hotkey: button.dataset.hotkey };
      render();
    });
    const clear = document.getElementById('clear-' + button.dataset.hotkey + '-hotkey');
    if (clear) {
      clear.addEventListener('click', () => {
        refusal = null;
        lastAssignedHotkey = null;
        clears.set(postIntent('clear-hotkey', { hotkey: button.dataset.hotkey }), button.dataset.hotkey);
        render();
      });
    }
  }

  function stopAssigning() {
    stops.add(postIntent('stop-assigning-hotkey', {}));
  }

  stop.addEventListener('click', stopAssigning);
  silenced.addEventListener('change', () => requestSilenced(silenced.checked));
  soundsSwitch.addEventListener('click', () => requestSilenced(!state.modeSoundsSilenced));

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
