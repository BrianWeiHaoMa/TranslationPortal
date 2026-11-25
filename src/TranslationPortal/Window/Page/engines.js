'use strict';

function makeEnginesView(postIntent) {
  const choices = {
    local: document.getElementById('select-local'),
    gemini: document.getElementById('select-gemini'),
  };
  const localModelStatus = document.getElementById('local-model-status');
  const form = document.getElementById('gemini-key-form');
  const input = document.getElementById('gemini-key');
  const inputLabel = document.getElementById('gemini-key-label');
  const save = document.getElementById('save-gemini-key');
  const remove = document.getElementById('remove-gemini-key');
  const status = document.getElementById('gemini-key-status');
  let effective = null;
  let saved = null;
  let choosing = null;
  let changingKey = null;
  let key = null;

  function showChoices() {
    for (const [name, button] of Object.entries(choices)) {
      const selected = name === effective;
      const label = name === 'local' ? 'Local engine' : 'Gemini';
      const pending = name === saved && !selected;
      const action = pending ? 'Preparing…' : selected ? (name === saved ? 'Selected' : 'Keep selected') : 'Select';
      button.textContent = action;
      button.setAttribute('aria-label', label + ' · ' + action);
      button.disabled = effective === null || name === saved || choosing !== null;
    }
  }

  function showKeyControls() {
    const busy = changingKey !== null || key?.busy === true;
    input.disabled = key === null || busy;
    save.disabled = input.disabled || input.value === '';
    remove.hidden = !key?.stored;
    remove.disabled = busy;
    inputLabel.textContent = key?.stored ? 'Replacement Google AI Studio API key' : 'Google AI Studio API key';
    if (key !== null) {
      const mark = key.checked ? 'Checked' : 'Unchecked';
      const ending = key.lastFour ? ' · ••••' + key.lastFour : '';
      status.textContent = key.stored ? mark + ending : 'No API key stored.';
      if (busy) {
        status.textContent += ' Updating Gemini key…';
      }
    }
  }

  function askKey(name, args) {
    changingKey = postIntent(name, args);
    showKeyControls();
  }

  for (const [name, button] of Object.entries(choices)) {
    button.addEventListener('click', () => {
      choosing = postIntent('choose-engine', { engine: name });
      showChoices();
    });
  }

  input.addEventListener('input', showKeyControls);
  form.addEventListener('submit', (event) => {
    event.preventDefault();
    if (save.disabled) {
      return;
    }

    const key = input.value;
    // Keep the typed value out of the document before the host receives it.
    input.value = '';
    askKey('enter-gemini-key', { key });
  });
  remove.addEventListener('click', () => {
    input.value = '';
    askKey('remove-gemini-key', {});
  });

  return {
    clearEntry() {
      input.value = '';
      showKeyControls();
    },
    show(view) {
      effective = view.engine.name;
      saved = view.engine.savedName;
      localModelStatus.textContent = effective === 'local' && view.outgoing.translatingLacks.includes('engine-not-ready')
        ? 'Models not downloaded. Download the local models to translate on this PC.'
        : 'Runs on this PC and requires downloaded models.';
      showChoices();
    },
    showKey(state) {
      key = state;
      showKeyControls();
    },
    answer(answer) {
      if (choosing === answer.id) {
        choosing = null;
        showChoices();
        return true;
      }
      if (changingKey === answer.id) {
        changingKey = null;
        showKeyControls();
        return Boolean(key?.feedback);
      }
      return false;
    },
  };
}
