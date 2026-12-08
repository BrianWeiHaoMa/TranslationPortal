'use strict';

// The Hotkeys & sounds view: each hotkey in the words the host sends, assignment, clearing, and the mode sounds' silencing.
// The prompt waiting for a combination and a refused assignment's reason sit in the row they concern; an accepted one
// is a toast.
function makeHotkeysView(postIntent) {
  const view = document.getElementById('hotkeys-view');
  const assignButtons = Array.from(view.querySelectorAll('[data-hotkey]'));
  // Each row's refusal keeps the page-local dismissal, renewed by each new refusal the host or an answer gives.
  const rowRefusals = new Map(assignButtons.map((button) => {
    const hotkey = button.dataset.hotkey;
    const box = document.getElementById(hotkey + '-hotkey-box');
    const label = hotkey === 'pass-through' ? button.closest('.hotkey-row').querySelector('.title').textContent : hotkey;
    return [
      hotkey,
      makeFeedback(hotkey + '-hotkey-refusal', 'the refusal of the ' + label + ' hotkey', {
        focusReturn: () => button,
        onDismiss: () => box.classList.remove('is-error'),
      }),
    ];
  }));
  const silenced = document.getElementById('mode-sounds-silenced');
  const soundsSwitch = document.getElementById('mode-sounds-switch');
  let state = null;
  // The assignment asked here and not yet answered, by intent number and hotkey.
  let asked = null;
  // An assignment this page asked for and the host refused at once, on the row it was asked for.
  let refusal = null;
  let refusalOccurrence = 0;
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
    // The host names the hotkey a refusal concerns; nothing is guessed from its words or from what was clicked.
    const shown = waiting === null ? (refusal ?? state?.refusal ?? null) : null;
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
      box.classList.toggle('is-recording', waiting === hotkey);
      keepFocus(hotkey, waiting === hotkey);
      const status = document.getElementById(hotkey + '-hotkey-status');
      const prompt = waiting === hotkey ? 'Press a key or combination for ' + (row?.label ?? button.closest('.hotkey-row').querySelector('.title').textContent) + '.' : '';
      if (status.textContent !== prompt) {
        status.textContent = prompt;
      }
      const mine = shown?.hotkey === hotkey ? shown : null;
      rowRefusals.get(hotkey)(mine?.text, { error: true, occurrence: mine?.occurrence });
      box.classList.toggle('is-error', !document.getElementById(hotkey + '-hotkey-refusal').hidden);
      const clear = document.getElementById('clear-' + hotkey + '-hotkey');
      if (clear) {
        clear.hidden = !row || !row.clearable || row.words === null;
        clear.disabled = waiting !== null || Array.from(clears.values()).includes(hotkey);
      }
    }
    // Always the saved value, even while a change asked here awaits its answer (the view follows the saved document).
    if (state) {
      silenced.checked = state.modeSoundsSilenced;
      soundsSwitch.setAttribute('aria-checked', String(!state.modeSoundsSilenced));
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

  for (const stop of view.querySelectorAll('.hotkey-prompt button')) {
    stop.addEventListener('click', stopAssigning);
  }
  silenced.addEventListener('change', () => requestSilenced(silenced.checked));
  soundsSwitch.addEventListener('click', () => requestSilenced(!state.modeSoundsSilenced));

  return {
    show(message) {
      state = message;
      render();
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
