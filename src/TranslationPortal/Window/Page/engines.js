'use strict';

function makeEnginesView(postIntent) {
  const choices = {
    local: document.getElementById('select-local'),
    gemini: document.getElementById('select-gemini'),
  };
  const localModelStatus = document.getElementById('local-model-status');
  const modelControls = {
    download: document.getElementById('download-local-models'),
    cancel: document.getElementById('cancel-local-models-download'),
    remove: document.getElementById('remove-local-models'),
  };
  const modelProgress = document.getElementById('local-model-progress');
  const modelFailure = document.getElementById('local-model-failure');
  const modelNote = document.getElementById('local-model-note');
  let models = null;
  let changingModels = null;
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

  // Sizes as Windows Explorer shows them: 1024-based, one decimal.
  function size(bytes) {
    const gigabytes = bytes / 1073741824;
    return gigabytes >= 1 ? gigabytes.toFixed(1) + ' GB' : (bytes / 1048576).toFixed(1) + ' MB';
  }

  function showModelControls() {
    if (models === null) {
      return;
    }
    const downloading = models.arrivedBytes !== null;
    const total = size(models.totalBytes);
    if (models.removing) {
      localModelStatus.textContent = 'Removing the local models…';
    } else if (downloading) {
      localModelStatus.textContent = 'Downloading local models · ' + size(models.arrivedBytes) + ' of ' + total;
    } else if (models.ready) {
      localModelStatus.textContent = 'Downloaded · ' + total;
    } else {
      localModelStatus.textContent = 'Not downloaded · ' + total + ' download';
    }
    modelProgress.hidden = !downloading;
    modelProgress.value = downloading && models.totalBytes > 0 ? (100 * models.arrivedBytes) / models.totalBytes : 0;
    modelFailure.hidden = models.failure === null;
    modelFailure.textContent = models.failure === null ? '' : models.failure.text + ' ' + models.failure.action;
    modelControls.download.hidden = models.removing || downloading || models.ready;
    modelControls.cancel.hidden = models.removing || !downloading;
    modelControls.remove.hidden = models.removing || downloading || !models.onDisk;
    for (const button of Object.values(modelControls)) {
      button.disabled = changingModels !== null;
    }
  }

  for (const [control, name] of [
    ['download', 'download-local-models'],
    ['cancel', 'cancel-local-models-download'],
    ['remove', 'remove-local-models'],
  ]) {
    modelControls[control].addEventListener('click', () => {
      changingModels = postIntent(name, {});
      showModelControls();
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
      showChoices();
    },
    showKey(state) {
      key = state;
      showKeyControls();
    },
    showModels(state) {
      models = state;
      showModelControls();
    },
    answer(answer) {
      if (changingModels === answer.id) {
        changingModels = null;
        modelNote.hidden = answer.accepted;
        modelNote.textContent = answer.accepted ? '' : answer.reason;
        showModelControls();
        return true;
      }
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
