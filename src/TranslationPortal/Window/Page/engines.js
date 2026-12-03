'use strict';

function makeEnginesView(postIntent) {
  const choices = {
    local: document.getElementById('select-local'),
    gemini: document.getElementById('select-gemini'),
  };
  const cards = {
    local: document.getElementById('local-engine-card'),
    gemini: document.getElementById('gemini-engine-card'),
  };
  const localReadiness = document.getElementById('local-engine-readiness');
  const geminiReadiness = document.getElementById('gemini-engine-readiness');
  const localModelsLabel = document.getElementById('local-models-label');
  const localModelStatus = document.getElementById('local-model-status');
  const modelControls = {
    download: document.getElementById('download-local-models'),
    cancel: document.getElementById('cancel-local-models-download'),
    remove: document.getElementById('remove-local-models'),
  };
  const modelProgress = document.getElementById('local-model-progress');
  const modelFailure = document.getElementById('local-model-failure');
  const modelNote = document.getElementById('local-model-note');
  const hardware = document.getElementById('local-model-hardware');
  const hardwareToggle = document.getElementById('local-model-hardware-toggle');
  const storedKeyBox = document.getElementById('gemini-stored-key-box');
  const storedKeyMask = document.getElementById('gemini-key-mask');
  const form = document.getElementById('gemini-key-form');
  const input = document.getElementById('gemini-key');
  const inputLabel = document.getElementById('gemini-key-label');
  const save = document.getElementById('save-gemini-key');
  const replace = document.getElementById('replace-gemini-key');
  const cancelReplacement = document.getElementById('cancel-gemini-key-replacement');
  const remove = document.getElementById('remove-gemini-key');
  const status = document.getElementById('gemini-key-status');
  const engineChip = document.getElementById('engine-chip');
  const engineMenu = document.getElementById('engine-menu');

  const keyNotice = document.getElementById('key-feedback');
  const showKeyFeedback = makeFeedback('key-feedback', 'Gemini key feedback', { focusReturn: () => (form.hidden ? replace : input) });

  let models = null;
  let changingModels = null;
  let effective = null;
  let saved = null;
  let choosing = null;
  let changingKey = null;
  let changingKeyName = null;
  let key = null;
  let replacing = false;
  let hardwareShown = false;
  let unreadVerdict = false;
  let renderedMenuState = null;

  function revealKeyVerdict() {
    if (unreadVerdict && keyNotice.getClientRects().length) {
      keyNotice.scrollIntoView({ block: 'nearest' });
      unreadVerdict = false;
    }
  }

  function isReady(name) {
    return name === 'local' ? Boolean(models?.ready) : Boolean(key?.stored);
  }

  function chooseEngine(name) {
    choosing = postIntent('choose-engine', { engine: name });
    showChoices();
  }

  function showChoices() {
    for (const [name, button] of Object.entries(choices)) {
      const selected = name === effective;
      const label = name === 'local' ? 'Local engine' : 'Gemini';
      const pending = name === saved && !selected;
      const action = pending ? 'Preparing…' : selected ? (name === saved ? 'Selected' : 'Keep selected') : 'Select';
      button.textContent = action;
      button.setAttribute('aria-label', label + ' · ' + action);
      button.disabled = effective === null || name === saved || choosing !== null;
      const isSelectedBadge = selected && name === saved;
      button.className = 'btn' + (isSelectedBadge ? ' is-selected-badge' : !button.disabled && (action === 'Keep selected' || isReady(name)) ? ' btn-primary' : '');
      cards[name].classList.toggle('is-selected', selected);
    }
    menuControl.refresh();
  }

  // The entry form stands open with no key stored; with one stored it opens only when asked for, while a check runs, or
  // after a rejection, so the replacement and its reason stay in front of the user.
  function showKeyControls() {
    const busy = changingKey !== null || key?.busy === true;
    const stored = Boolean(key?.stored);
    const formOpen = !stored || replacing || (busy && changingKeyName !== 'remove-gemini-key');
    input.disabled = key === null || busy;
    save.disabled = input.disabled || input.value === '';
    storedKeyBox.hidden = !stored;
    form.hidden = !formOpen;
    replace.hidden = !stored || formOpen;
    replace.disabled = busy;
    cancelReplacement.hidden = !stored;
    cancelReplacement.disabled = busy;
    remove.hidden = !stored;
    remove.disabled = busy;
    // Only the last four characters are ever shown, once, and never cut: the stylesheet's bullets give way first (G3).
    storedKeyMask.textContent = stored ? key.lastFour || '' : '';
    geminiReadiness.textContent = stored ? 'Ready' : 'Not ready';
    geminiReadiness.className = 'state ' + (stored ? 'ok' : 'warn');
    inputLabel.textContent = stored ? 'Replacement Google AI Studio API key' : 'Google AI Studio API key';
    if (key !== null) {
      status.textContent = stored ? (key.checked ? 'Checked with Google' : 'Unchecked: Google could not confirm it') : 'No API key stored.';
      if (busy) {
        status.textContent += stored ? ' · Updating Gemini key…' : ' Updating Gemini key…';
      }
      status.className = 'gemini-key-status' + (stored ? (key.checked ? ' state ok' : ' state unchecked') : ' dim');
    }
    showChoices();
  }

  function askKey(name, args) {
    changingKey = postIntent(name, args);
    changingKeyName = name;
    showKeyControls();
  }

  for (const [name, button] of Object.entries(choices)) {
    button.addEventListener('click', () => chooseEngine(name));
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
    localReadiness.textContent = models.ready ? 'Ready' : 'Not ready';
    localReadiness.className = 'state ' + (models.ready ? 'ok' : 'warn');
    localModelsLabel.textContent = downloading ? 'Downloading local models' : 'Local models';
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
    // The reference hardware stands beside the size whenever the models are not downloaded (P5); once they are, it
    // folds behind its disclosure.
    if (!models.ready) {
      hardwareShown = false;
    }
    hardwareToggle.hidden = !models.ready;
    hardwareToggle.setAttribute('aria-expanded', String(hardwareShown));
    hardware.hidden = models.ready && !hardwareShown;
    modelFailure.hidden = models.failure === null;
    modelFailure.textContent = models.failure === null ? '' : models.failure.text + ' ' + models.failure.action;
    modelControls.download.hidden = models.removing || downloading || models.ready;
    modelControls.cancel.hidden = models.removing || !downloading;
    modelControls.remove.hidden = models.removing || downloading || !models.onDisk;
    for (const button of Object.values(modelControls)) {
      button.disabled = changingModels !== null;
    }
    showChoices();
  }

  function menuButton(id, iconClass, text, endText, endTagClass, selected, disabled, onClick) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'menu-item' + (selected ? ' is-selected' : '');
    btn.setAttribute('role', 'menuitem');
    if (id) {
      btn.id = id;
    }
    btn.disabled = disabled;
    const icon = document.createElement('i');
    icon.className = 'icon ' + iconClass;
    icon.setAttribute('aria-hidden', 'true');
    btn.append(icon, document.createTextNode(text));
    if (endText) {
      const end = document.createElement('span');
      end.className = 'end';
      const tag = document.createElement('span');
      tag.className = 'tag ' + endTagClass;
      tag.textContent = endText;
      end.append(tag);
      btn.append(end);
    }
    btn.addEventListener('click', onClick);
    return btn;
  }

  function renderEngineMenu() {
    // Progress reports must leave a pressed button in place until the user's click or Space release.
    const menuState = JSON.stringify([effective, saved, choosing !== null, isReady('local'), isReady('gemini')]);
    if (menuState === renderedMenuState) return;
    renderedMenuState = menuState;
    const box = document.createElement('div');
    box.className = 'menu';
    const label = document.createElement('div');
    label.className = 'menu-label';
    label.textContent = 'Engines';
    box.append(label);

    const entries = [
      { name: 'local', label: 'Local engine', icon: 'i-engine', kind: 'Local', kindClass: 'tag-local' },
      { name: 'gemini', label: 'Gemini', icon: 'i-cloud', kind: 'Cloud', kindClass: 'tag-cloud' },
    ];
    for (const item of entries) {
      const ready = isReady(item.name);
      const selected = item.name === effective;
      const pending = item.name === saved && !selected;
      const keepSelected = selected && item.name !== saved;
      const tagText = pending ? 'Preparing…' : keepSelected ? 'Keep selected' : ready ? item.kind : 'Not ready';
      const tagClass = pending ? 'tag-warn' : keepSelected ? 'tag-ready' : ready ? item.kindClass : 'tag-warn';
      const iconClass = selected ? 'i-check' : item.icon;
      const disabled = effective === null || choosing !== null || (ready && item.name === saved);
      box.append(menuButton(
        'engine-menu-' + item.name,
        iconClass,
        item.label,
        tagText,
        tagClass,
        selected,
        disabled,
        () => {
          menuControl.close(ready || keepSelected);
          if (ready || keepSelected) {
            chooseEngine(item.name);
          } else {
            window.tpShell.openView('engines-view', true);
          }
        },
      ));
    }

    const rule = document.createElement('div');
    rule.className = 'menu-rule';
    box.append(rule);
    box.append(menuButton('engine-menu-manage', 'i-engine', 'Manage engines…', '', '', false, false, () => {
      menuControl.close(false);
      window.tpShell.openView('engines-view', true);
    }));
    const note = document.createElement('p');
    note.className = 'menu-note';
    note.textContent = 'Applies from the next utterance and empties Recent conversation.';
    box.append(note);
    engineMenu.replaceChildren(box);
  }

  const menuControl = window.tpOverlays.bindChipMenu(engineChip, engineMenu, renderEngineMenu);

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

  hardwareToggle.addEventListener('click', () => {
    hardwareShown = !hardwareShown;
    showModelControls();
  });

  input.addEventListener('input', showKeyControls);
  replace.addEventListener('click', () => {
    replacing = true;
    showKeyControls();
    input.focus();
  });
  cancelReplacement.addEventListener('click', () => {
    replacing = false;
    input.value = '';
    showKeyControls();
    replace.focus();
  });
  form.addEventListener('submit', (event) => {
    event.preventDefault();
    if (save.disabled) {
      return;
    }
    const entered = input.value;
    // Keep the typed value out of the document before the host receives it (G3).
    input.value = '';
    askKey('enter-gemini-key', { key: entered });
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
    revealKeyVerdict,
    showKey(state) {
      const newVerdict = Boolean(state.feedback) && !key?.feedback;
      // A page reloaded during a check did not ask for it, but a rejection must still leave the form beside its reason.
      const wasChecking = changingKey === null && key?.busy === true;
      key = state;
      // A refusal stays in the card; a confirmation is a toast for the page that asked, so a replayed one leaves nothing
      // behind. An unchecked key is told by the card's status line.
      const inCard = key.feedback?.accepted === false ? key.feedback.text : '';
      unreadVerdict = Boolean(inCard) && (unreadVerdict || newVerdict);
      if (newVerdict && wasChecking && key.feedback.accepted === false && key.stored) {
        replacing = true;
      }
      showKeyControls();
      showKeyFeedback(inCard, { error: true });
      revealKeyVerdict();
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
        const removing = changingKeyName === 'remove-gemini-key';
        changingKey = null;
        changingKeyName = null;
        if (answer.accepted) {
          replacing = false;
          input.value = '';
        }
        showKeyControls();
        if (!key?.feedback && !answer.accepted) {
          showKeyFeedback(answer.reason, { error: true, occurrence: answer.id });
        }
        if (answer.accepted) {
          window.tpToasts.show('gemini-key', answer.reason);
        }
        // The disabled or folded control that held focus gave it up; hand it to what the card now offers.
        const active = document.activeElement;
        if (!active || active === document.body || (cards.gemini.contains(active) && (active.disabled || !active.getClientRects().length))) {
          (!form.hidden ? input : removing ? remove : replace).focus();
        }
        return true;
      }
      return false;
    },
  };
}
