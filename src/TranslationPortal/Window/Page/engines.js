'use strict';

function makeEnginesView(postIntent) {
  const choices = {
    local: document.getElementById('select-local'),
    gemini: document.getElementById('select-gemini'),
  };
  // The chosen engine shows words in its choice's slot, not a button (one way across Engines, Profiles and Voices).
  const chosenBadges = Object.fromEntries(Object.entries(choices).map(([name, button]) => {
    const badge = document.createElement('span');
    badge.className = 'is-selected-badge';
    badge.id = button.id + '-badge';
    badge.textContent = 'Selected';
    badge.tabIndex = -1;
    badge.hidden = true;
    button.after(badge);
    return [name, badge];
  }));
  const cards = {
    local: document.getElementById('local-engine-card'),
    gemini: document.getElementById('gemini-engine-card'),
  };
  const localReadiness = document.getElementById('local-engine-readiness');
  const geminiReadiness = document.getElementById('gemini-engine-readiness');
  const localModelStatus = document.getElementById('local-model-status');
  const modelMeanwhile = document.getElementById('local-model-meanwhile');
  const downloadWords = document.getElementById('download-local-models-words');
  const runningOnField = document.getElementById('local-running-on-field');
  const runningOn = document.getElementById('local-running-on');
  const runningOnHint = document.getElementById('local-running-on-hint');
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
  hardware.textContent = localModelsReferenceHardware;
  const storedKeyBox = document.getElementById('gemini-stored-key-box');
  const storedKeyMask = document.getElementById('gemini-key-mask');
  const form = document.getElementById('gemini-key-form');
  const input = document.getElementById('gemini-key');
  // The engine whose key this card takes, from its field's id (`<name>-key`), and each such engine with its field.
  const keyEngine = input.id.replace(/-key$/, '');
  const keyFields = { [keyEngine]: input };
  const inputLabel = document.getElementById('gemini-key-label');
  const save = document.getElementById('save-gemini-key');
  const replace = document.getElementById('replace-gemini-key');
  const cancelReplacement = document.getElementById('cancel-gemini-key-replacement');
  const remove = document.getElementById('remove-gemini-key');
  const status = document.getElementById('gemini-key-status');
  // A removal waits for an inline answer in its card; Keep is focused first and Escape keeps (G2, G3).
  const modelRemoval = makeRemovalQuestion('local-remove-confirm', 'keep-local-models', 'confirm-remove-local-models', () => modelControls.remove);
  const keyRemoval = makeRemovalQuestion('gemini-remove-confirm', 'keep-gemini-key', 'confirm-remove-gemini-key', () => remove);
  const modelRemovalQuestion = document.getElementById('local-remove-question');
  const keyRemovalQuestion = document.getElementById('gemini-remove-question');
  const keyRemovalWords = keyRemovalQuestion.textContent;

  const keyNotice = document.getElementById('key-feedback');
  const showKeyFeedback = makeFeedback('key-feedback', 'Gemini key feedback', { focusReturn: () => (form.hidden ? replace : input) });

  let models = null;
  let changingModels = null;
  let effective = null;
  let saved = null;
  let choosing = null;
  // The engine whose Select had focus when chosen: its Selected words take the focus once it is in effect.
  let focusOnChosen = null;
  let changingKey = null;
  let changingKeyName = null;
  let key = null;
  let replacing = false;
  let hardwareShown = false;
  let unreadVerdict = false;
  let engineView = null;
  // The whole latest view: what runs on the call now.
  let shownView = null;
  const chip = makeEngineChip(chooseEngine);
  // Under each card's actions, said only where Select stands: on the ready engine not selected.
  const switchHints = Object.fromEntries(Object.entries(cards).map(([name, card]) => {
    const hint = document.createElement('p');
    hint.className = 'hint engine-switch-hint';
    hint.id = name + '-engine-switch-hint';
    hint.textContent = 'Switching applies from the next utterance and clears conversation memory. Each engine has its own voices.';
    hint.hidden = true;
    card.querySelector('.engine-actions').after(hint);
    return [name, hint];
  }));
  // A stored key Google could not confirm can be checked again where it is kept; the page never sends it back (G3).
  const recheck = document.createElement('button');
  recheck.type = 'button';
  recheck.className = 'btn';
  recheck.id = 'check-gemini-key';
  recheck.hidden = true;
  replace.before(recheck);

  // An inline question in a card before a removal: Keep is focused first, Keep or Escape closes it with nothing sent,
  // and only its confirming button sends the removal. Focus returns to the control that asked.
  function makeRemovalQuestion(boxId, keepId, confirmId, trigger) {
    const box = document.getElementById(boxId);
    const keep = document.getElementById(keepId);
    const confirm = document.getElementById(confirmId);
    let confirmed = () => {};
    let refresh = () => {};
    const question = {
      isOpen: () => !box.hidden,
      open(render) {
        refresh = render;
        box.hidden = false;
        render();
        keep.focus();
      },
      close(returnFocus) {
        if (box.hidden) {
          return;
        }
        box.hidden = true;
        refresh();
        const asker = trigger();
        if (returnFocus && !asker.hidden && !asker.disabled) {
          asker.focus();
        }
      },
      onConfirm(handler) {
        confirmed = handler;
      },
    };
    keep.addEventListener('click', () => question.close(true));
    confirm.addEventListener('click', () => {
      box.hidden = true;
      confirmed();
    });
    box.addEventListener('keydown', (event) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        question.close(true);
      }
    });
    return question;
  }

  function revealKeyVerdict() {
    if (unreadVerdict && keyNotice.getClientRects().length) {
      keyNotice.scrollIntoView({ block: 'nearest' });
      unreadVerdict = false;
    }
  }

  const isReady = (name) => engineStates.isReady(name);

  function chooseEngine(name) {
    focusOnChosen = document.activeElement === choices[name] ? name : null;
    choosing = postIntent('choose-engine', { engine: name });
    showChoices();
  }

  function showChoices() {
    for (const [name, button] of Object.entries(choices)) {
      const selected = name === effective;
      const label = engineStates.label(name);
      const pending = name === saved && !selected;
      const isSelectedBadge = selected && name === saved;
      const action = pending ? 'Preparing…' : selected ? 'Keep selected' : 'Select';
      // An engine that is not ready cannot be newly chosen (G21): its card offers only what readies it. The saved
      // choice and the engine in effect keep their badge or Keep selected.
      button.hidden = isSelectedBadge || (!isReady(name) && !selected && !pending);
      button.textContent = action;
      button.setAttribute('aria-label', label + ' · ' + action);
      button.disabled = effective === null || name === saved || choosing !== null;
      const badge = chosenBadges[name];
      badge.hidden = !isSelectedBadge;
      badge.setAttribute('aria-label', label + ' · Selected');
      // Choosing turns the button into words; focus goes to them rather than dropping to the page, unless the user
      // has moved it elsewhere meanwhile.
      if (isSelectedBadge && focusOnChosen === name) {
        focusOnChosen = null;
        if (document.activeElement === button || document.activeElement === document.body) {
          badge.focus();
        }
      }
      cards[name].classList.toggle('is-selected', selected);
      switchHints[name].hidden = button.hidden || selected || pending;
    }
    chip.show({ engine: engineView, effective, saved, choosing: choosing !== null });
  }

  // The entry form stands open with no key stored; with one stored it opens only when asked for, while a check runs, or
  // after a rejection, so the replacement and its reason stay in front of the user.
  function showKeyControls() {
    const busy = changingKey !== null || key?.busy === true;
    const stored = Boolean(key?.stored);
    // A re-check of the stored key, like a removal, runs with the form closed.
    const keyAsked = changingKeyName === 'remove-cloud-key' || changingKeyName === 'check-cloud-key';
    const formOpen = !stored || replacing || (busy && !keyAsked);
    input.disabled = key === null || busy;
    save.disabled = input.disabled || input.value === '';
    storedKeyBox.hidden = !stored;
    form.hidden = !formOpen;
    replace.hidden = !stored || formOpen;
    replace.disabled = busy;
    // Both sit in the card's action row; the save button stays the key form's own submit button, so Enter submits.
    save.hidden = !formOpen;
    cancelReplacement.hidden = !stored || !formOpen;
    cancelReplacement.disabled = busy;
    remove.hidden = !stored || keyRemoval.isOpen();
    remove.disabled = busy;
    // Replacing and removing are two answers to one key: the open form ends the removal question.
    if (!stored || busy || formOpen) {
      keyRemoval.close(false);
    }
    recheck.hidden = !stored || key.checked || formOpen;
    recheck.disabled = busy;
    recheck.textContent = busy && changingKeyName === 'check-cloud-key' ? 'Checking with Google…' : 'Check again';
    save.textContent = busy && formOpen ? 'Checking with Google…' : 'Check and save key';
    // Only the last four characters are ever shown, once, and never cut: the stylesheet's bullets give way first (G3).
    storedKeyMask.textContent = stored ? key.lastFour || '' : '';
    const caution = engineStates.caution(keyEngine);
    const keyReady = isReady(keyEngine);
    geminiReadiness.textContent = keyReady ? caution || 'Ready' : 'Not ready';
    geminiReadiness.className = 'state ' + (!keyReady ? 'warn' : caution ? 'caution' : 'ok');
    inputLabel.textContent = stored ? 'Replacement Google AI Studio API key' : 'Google AI Studio API key';
    if (key !== null) {
      // The pill above says Unchecked; this line says why, so the card says the word once.
      status.textContent = stored ? (key.checked ? 'Checked with Google' : 'Google could not confirm this key') : 'No API key stored.';
      status.className = 'gemini-key-status' + (stored ? (key.checked ? ' state ok' : ' state unchecked') : ' dim');
    }
    showChoices();
  }

  function askKey(name, args) {
    changingKey = postIntent(name, { engine: keyEngine, ...args });
    changingKeyName = name;
    showKeyControls();
  }

  for (const [name, button] of Object.entries(choices)) {
    button.addEventListener('click', () => chooseEngine(name));
  }

  const runningOnWords = {
    'graphics-card': 'Graphics card',
    'processor-card-failed': 'Processor · the graphics card could not be used this run',
    'processor-no-card': 'Processor · no supported graphics card',
  };

  function showModelControls() {
    // The pill follows readiness from the first view, before the models' own state arrives.
    const localReady = isReady('local');
    localReadiness.textContent = localReady ? 'Ready' : 'Not ready';
    localReadiness.className = 'state ' + (localReady ? 'ok' : 'warn');
    if (models === null) {
      return;
    }
    const downloading = models.arrivedBytes !== null;
    localModelStatus.textContent = localModelsStatusWords(models);
    modelMeanwhile.hidden = !downloading;
    downloadWords.textContent = localModelsDownloadWords(models);
    // Said once a load has settled where the models run, and only while they are there to run (State Models).
    const placed = models.ready && runningOnWords[models.runningOn] !== undefined;
    runningOnField.hidden = !placed;
    runningOn.textContent = placed ? runningOnWords[models.runningOn] : '';
    runningOnHint.hidden = !placed || models.runningOn !== 'processor-card-failed';
    sayRemovalEffects();
    modelProgress.hidden = !downloading;
    modelProgress.value = localModelsPercentValue(models);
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
    modelControls.remove.hidden = models.removing || downloading || !models.onDisk || modelRemoval.isOpen();
    for (const button of Object.values(modelControls)) {
      button.disabled = changingModels !== null;
    }
    if (models.removing || downloading || !models.onDisk || changingModels !== null) {
      modelRemoval.close(false);
    }
    showChoices();
  }

  // Each removal question says what it would stop on the call, from the latest view while it stays open (G21).
  function sayRemovalEffects() {
    keyRemovalQuestion.textContent = keyRemovalWords + stopsClause(engineRunsNow(shownView, keyEngine));
    if (models === null) {
      return;
    }
    // Files on disk with none of them verified yet are a partial download, never "0.0 MB".
    modelRemovalQuestion.textContent = (models.keptBytes === 0
      ? 'Remove the partly downloaded local models? Getting them back is a new download.'
      : 'Remove the ' + localModelsSize(models.keptBytes ?? models.totalBytes) + ' of local models? Getting them back is a new download.')
      + stopsClause(engineRunsNow(shownView, 'local'));
  }

  function askModels(name) {
    changingModels = postIntent(name, {});
    showModelControls();
  }

  modelControls.download.addEventListener('click', () => askModels('download-local-models'));
  modelControls.cancel.addEventListener('click', () => askModels('cancel-local-models-download'));
  modelControls.remove.addEventListener('click', () => modelRemoval.open(showModelControls));
  modelRemoval.onConfirm(() => askModels('remove-local-models'));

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
    askKey('enter-cloud-key', { key: entered });
  });
  remove.addEventListener('click', () => {
    replacing = false;
    input.value = '';
    keyRemoval.open(showKeyControls);
  });
  recheck.addEventListener('click', () => askKey('check-cloud-key', {}));
  keyRemoval.onConfirm(() => {
    input.value = '';
    askKey('remove-cloud-key', {});
  });

  return {
    clearEntry() {
      input.value = '';
      showKeyControls();
    },
    show(view) {
      shownView = view;
      engineView = view.engine;
      effective = view.engine.name;
      saved = view.engine.savedName;
      sayRemovalEffects();
      // Readiness arrives with the view: both cards' states and every Select follow it at once.
      showModelControls();
      showKeyControls();
      // Each card lists the languages the host says its engine offers, before a download or a key (G4), and the
      // engine's own words at a glance.
      for (const engine of engineStates.list()) {
        const list = document.getElementById(engine.name + '-engine-languages');
        if (list) {
          list.textContent = engine.languages.map((code) => languageWords(view.profiles.languages, code)).join(', ');
        }
        for (const row of cards[engine.name]?.querySelectorAll('[data-engine-row]') ?? []) {
          row.textContent = engine.rows[row.dataset.engineRow] ?? '';
        }
      }
    },
    revealKeyVerdict,
    isReady,
    takesKey: (name) => name in keyFields,
    // Opens `name`'s key entry as its Replace key does, and gives its field; null for an engine that takes no key.
    openKeyEntry(name) {
      const field = keyFields[name] ?? null;
      if (field && key?.stored && !replacing) {
        replacing = true;
        showKeyControls();
      }
      return field;
    },
    choose: chooseEngine,
    showKey(state) {
      if (state.engine !== keyEngine) {
        return;
      }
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
      localModelsProgress.observe(state);
      showModelControls();
    },
    // Session's Engine row starts the download through the card's own request, so one answer serves both.
    downloadModels() {
      if (changingModels === null && models !== null && !models.ready && models.arrivedBytes === null && !models.removing) {
        askModels('download-local-models');
      }
    },
    answer(answer) {
      if (changingModels === answer.id) {
        changingModels = null;
        modelNote.hidden = answer.accepted;
        modelNote.textContent = answer.accepted ? '' : answer.reason;
        showModelControls();
        // The confirming button folded away or was disabled: hand focus to what the card now offers first.
        const active = document.activeElement;
        if (!active || active === document.body || (cards.local.contains(active) && (active.disabled || !active.getClientRects().length))) {
          [...cards.local.querySelectorAll('.engine-actions button')].find(button => !button.hidden && !button.disabled)?.focus();
        }
        return true;
      }
      if (choosing === answer.id) {
        choosing = null;
        if (!answer.accepted) {
          focusOnChosen = null;
        }
        showChoices();
        return true;
      }
      if (changingKey === answer.id) {
        const removing = changingKeyName === 'remove-cloud-key';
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
          window.tpToasts.show('cloud-key', answer.reason);
        }
        // The disabled or folded control that held focus gave it up; hand it to what the card now offers.
        const active = document.activeElement;
        if (!active || active === document.body || (cards[keyEngine].contains(active) && (active.disabled || !active.getClientRects().length))) {
          (!form.hidden ? input : removing ? remove : replace).focus();
        }
        return true;
      }
      return false;
    },
  };
}
