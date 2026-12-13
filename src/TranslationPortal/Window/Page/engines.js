'use strict';

function makeEnginesView(postIntent, onModelRefusal = () => {}) {
  const choices = {};
  const chosenBadges = {};
  const cards = {};
  // Under each detail's head, said only where Select stands: on the ready engine not selected.
  const switchHints = {};
  // Each provider's own detail (`cloud-key-card.js`), made from the first view that lists it.
  const providers = new Map();
  // Key states that arrived before their provider's detail existed (a reload replays them before the first view).
  const earlyKeys = new Map();
  const detail = document.getElementById('engine-detail');
  // Until a detail is picked (a row chosen, a lead followed, or focus taken inside one), the selected engine's is shown.
  let detailPicked = false;
  const list = makeEngineList(document.getElementById('engine-list'), (name) => {
    detailPicked = true;
    showDetail(name, true);
  });
  document.getElementById('engine-detail').addEventListener('focusin', () => {
    detailPicked = true;
  });
  const localReadiness = document.getElementById('local-engine-readiness');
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
  // A removal waits for an inline answer in its card; Keep is focused first and Escape keeps (G2, G3).
  const modelRemoval = makeRemovalQuestion(document.getElementById('local-remove-confirm'), document.getElementById('keep-local-models'),
    document.getElementById('confirm-remove-local-models'), () => modelControls.remove);
  const modelRemovalQuestion = document.getElementById('local-remove-question');

  let models = null;
  let changingModels = null;
  let changingModelsFrom = null;
  // The last refusal of a press on the card, said in its note until the next answer.
  let modelRefusal = '';
  let effective = null;
  let saved = null;
  let choosing = null;
  // The engine whose Select had focus when chosen: its Selected words take the focus once it is in effect.
  let focusOnChosen = null;
  let hardwareShown = false;
  let engineView = null;
  // The whole latest view: what runs on the call now.
  let shownView = null;
  const chip = makeEngineChip(chooseEngine);
  const comparison = makeEngineComparison(document.getElementById('compare-engines'), document.getElementById('engine-comparison'),
    document.getElementById('engine-browser'));

  // An engine's detail joins the view with its Select, its Selected words and its switching hint.
  function addDetail(name, card, button) {
    cards[name] = card;
    choices[name] = button;
    // The chosen engine shows words in its choice's slot, not a button (one way across Engines, Profiles and Voices).
    const badge = document.createElement('span');
    badge.className = 'is-selected-badge';
    badge.id = button.id + '-badge';
    badge.textContent = 'Selected';
    badge.tabIndex = -1;
    badge.hidden = true;
    button.after(badge);
    chosenBadges[name] = badge;
    const hint = document.createElement('p');
    hint.className = 'hint engine-switch-hint';
    hint.id = name + '-engine-switch-hint';
    hint.textContent = 'Switching applies from the next utterance and clears conversation memory. Each engine has its own voices.';
    hint.hidden = true;
    card.querySelector('.card-head').after(hint);
    switchHints[name] = hint;
    button.addEventListener('click', () => chooseEngine(name));
  }
  addDetail('local', document.getElementById('local-engine-card'), document.getElementById('select-local'));

  function addProvider(engine) {
    const provider = makeCloudKeyCard(engine, postIntent, { makeRemovalQuestion, onChange: () => showChoices() });
    providers.set(engine.name, provider);
    detail.append(provider.card);
    addDetail(engine.name, provider.card, provider.select);
    provider.attach();
    provider.sayRemovalEffects(shownView);
    if (earlyKeys.has(engine.name)) {
      provider.showKey(earlyKeys.get(engine.name));
      earlyKeys.delete(engine.name);
    }
  }

  // Shows `name`'s detail and only it. A user's choice brings the detail's head into sight; a key typed and not saved in
  // the detail left behind goes with it (G3), except while a lead only tries whether a control there can be reached.
  function showDetail(name, bringIntoSight, letEntriesGo = true) {
    if (!cards[name]) {
      return;
    }
    if (letEntriesGo && list.chosen !== name) {
      for (const [other, provider] of providers) {
        if (other !== name) {
          provider.clearEntry();
        }
      }
    }
    list.choose(name);
    for (const [cardName, card] of Object.entries(cards)) {
      card.hidden = cardName !== name;
    }
    if (bringIntoSight) {
      cards[name].querySelector('.card-head').scrollIntoView({ block: 'nearest' });
    }
  }

  // Leads (`setbacks.js`) land on a control inside a detail not shown: show that detail, and give back the one shown
  // before for when the control still cannot be reached.
  window.tpEngineDetails = {
    reveal(element) {
      // A lead into the list or a detail while every engine is compared leaves the table for them.
      const table = comparison.leaveFor(element);
      const card = element.closest('.engine-card[data-engine]');
      if (!card || !card.hidden || !cards[card.dataset.engine]) {
        return table;
      }
      const before = list.chosen;
      const pickedBefore = detailPicked;
      showDetail(card.dataset.engine, false, false);
      return () => {
        showDetail(before, false, false);
        detailPicked = pickedBefore;
        table();
      };
    },
  };

  // An inline question in a card before a removal: Keep is focused first, Keep or Escape closes it with nothing sent,
  // and only its confirming button sends the removal. Focus returns to the control that asked.
  function makeRemovalQuestion(box, keep, confirm, trigger) {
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
    // The one filled primary button on Engines is the selected engine's own readying button while it is not ready;
    // once the selected engine is ready, no other engine's readying button is primary.
    const selectedReady = effective !== null && isReady(effective);
    modelControls.download.classList.toggle('btn-primary', effective === 'local' && !selectedReady && !modelControls.download.hidden);
    for (const [name, provider] of providers) {
      provider.setPrimary(name === effective && !selectedReady);
    }
    list.show(effective);
    chip.show({ engine: engineView, effective, saved, choosing: choosing !== null });
    if (shownView) comparison.refresh(shownView);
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
    // A refusal the failure line already says (a drive without room) is not said twice.
    const note = localModelsRefusalRepeatsFailure(modelRefusal, models) ? '' : modelRefusal;
    modelNote.hidden = !note;
    modelNote.textContent = note;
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
    for (const provider of providers.values()) {
      provider.sayRemovalEffects(shownView);
    }
    if (models === null) {
      return;
    }
    // Files on disk with none of them verified yet are a partial download, never "0.0 MB".
    modelRemovalQuestion.textContent = (models.keptBytes === 0
      ? 'Remove the partly downloaded local models? Getting them back is a new download.'
      : 'Remove the ' + localModelsSize(models.keptBytes ?? models.totalBytes) + ' of local models? Getting them back is a new download.')
      + stopsClause(engineRunsNow(shownView, 'local'));
  }

  function askModels(name, from = 'engines') {
    changingModels = postIntent(name, {});
    changingModelsFrom = from;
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

  function showProviders() {
    for (const provider of providers.values()) {
      provider.refresh();
    }
    showChoices();
  }

  return {
    clearEntry() {
      for (const provider of providers.values()) {
        provider.clearEntry();
      }
    },
    show(view) {
      shownView = view;
      engineView = view.engine;
      effective = view.engine.name;
      saved = view.engine.savedName;
      for (const engine of engineStates.list()) {
        if (!engine.isLocal && !providers.has(engine.name)) {
          addProvider(engine);
        }
      }
      // The engine selected, or else the one in effect, is the detail shown first.
      if (!detailPicked || list.chosen === null || !cards[list.chosen]) {
        showDetail(cards[saved] ? saved : cards[effective] ? effective : 'local', false);
      }
      sayRemovalEffects();
      // Readiness arrives with the view: every detail's state and every Select follow it at once.
      showModelControls();
      showProviders();
      // Each detail lists the languages the host says its engine offers, before a download or a key (G4), and the
      // engine's own words at a glance.
      for (const engine of engineStates.list()) {
        const card = cards[engine.name];
        if (!card) {
          continue;
        }
        const languages = document.getElementById(engine.name + '-engine-languages');
        languages.textContent = engineLanguageList(view.profiles.languages, engine.languages);
        for (const row of card.querySelectorAll('[data-engine-row]')) {
          row.textContent = engine.rows?.[row.dataset.engineRow] ?? '';
        }
        card.querySelector('.engine-about').textContent = engine.about ?? '';
      }
    },
    revealKeyVerdict() {
      for (const provider of providers.values()) {
        provider.revealVerdict();
      }
    },
    isReady,
    takesKey: (name) => providers.has(name),
    // Opens `name`'s detail and its key entry as its Replace key does, and gives its field; null for an engine that takes
    // no key.
    openKeyEntry(name) {
      const provider = providers.get(name);
      if (!provider) {
        return null;
      }
      detailPicked = true;
      showDetail(name, false);
      return provider.openEntry();
    },
    choose: chooseEngine,
    showKey(state) {
      const provider = providers.get(state.engine);
      if (provider) {
        provider.showKey(state);
      } else {
        earlyKeys.set(state.engine, state);
      }
      list.show(effective);
      showChoices();
    },
    showModels(state) {
      models = state;
      localModelsProgress.observe(state);
      showModelControls();
    },
    // Session's Engine row starts the download through the card's own request, so one answer serves both.
    downloadModels() {
      if (changingModels === null && models !== null && !models.ready && models.arrivedBytes === null && !models.removing) {
        askModels('download-local-models', 'session');
      }
    },
    answer(answer) {
      if (changingModels === answer.id) {
        const fromSession = changingModelsFrom === 'session';
        changingModels = null;
        changingModelsFrom = null;
        // Say a refusal only where the button was pressed (one live region at a time); an accepted press clears both.
        modelRefusal = !answer.accepted && !fromSession ? answer.reason : '';
        onModelRefusal(!answer.accepted && fromSession ? answer.reason : '');
        showModelControls();
        // The confirming button folded away or was disabled: hand focus to what the card now offers first.
        const active = document.activeElement;
        if (!fromSession && (!active || active === document.body || (cards.local.contains(active) && (active.disabled || !active.getClientRects().length)))) {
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
      for (const provider of providers.values()) {
        if (provider.answer(answer)) {
          return true;
        }
      }
      return false;
    },
  };
}
