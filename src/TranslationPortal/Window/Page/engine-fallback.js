'use strict';

// When utterances on the engine in effect keep failing for the engine's own reasons, a calm banner names that engine and
// the cause and offers the nearest fix: the key's entry for a rejected key, otherwise Engines, and the switch to another
// engine when one is ready. Only the user's click acts, and only the switch selects an engine (G1, G19, G21). And when a
// download this page saw running finishes while the user is elsewhere, a toast says the local engine is ready.

// The failures the engine, not the speaker, caused; "no speech" is the speaker's.
const engineFailureCauses = new Set(['provider unreachable', 'key rejected', 'engine error']);

// The failed utterances on `engine` since its latest voiced or heard one, counted from the transcript as shown, each
// entry by its stamped engine (never the current selection) and once whatever its revisions: a page shown the whole
// transcript again after recovering counts what it counted before (G18). An entry on another engine, or one at or
// below `after`, ends any earlier streak. The latest failure gives the cause and its sentence.
function resetsEngineFailureStreak(entry, engine, after) {
  return entry.number <= after || entry.engine !== engine || entry.outcome === 'voiced' || entry.outcome === 'heard';
}

function countsForEngineFailureStreak(entry) {
  return entry.outcome === 'failed' && engineFailureCauses.has(entry.failure?.cause);
}

function engineFailureStreak(shown, engine, after, orderedList) {
  let count = 0;
  let latest = 0;
  let failure = null;
  // Walk backward from the DOM tail when aligned with `shown`: stops at the first reset in O(1) for ordinary traffic.
  if (orderedList && orderedList.childElementCount === shown.size) {
    for (let node = orderedList.lastElementChild; node; node = node.previousElementSibling) {
      const entry = shown.get(Number(node.dataset.number))?.entry;
      if (!entry) continue;
      if (resetsEngineFailureStreak(entry, engine, after)) {
        break;
      }
      if (countsForEngineFailureStreak(entry)) {
        count += 1;
        if (failure === null) {
          latest = entry.number;
          failure = entry.failure;
        }
      }
    }
    return { count, latest, cause: failure?.cause ?? null, sentence: failure?.sentence ?? '' };
  }
  let inOrder = true;
  let previousNumber = -Infinity;
  for (const item of shown.values()) {
    if (item.entry.number < previousNumber) {
      inOrder = false;
      break;
    }
    previousNumber = item.entry.number;
  }
  const entries = inOrder ? Array.from(shown.values(), (item) => item.entry)
    : Array.from(shown.values(), (item) => item.entry).sort((a, b) => a.number - b.number);
  for (const entry of entries) {
    if (resetsEngineFailureStreak(entry, engine, after)) {
      count = 0;
    } else if (countsForEngineFailureStreak(entry)) {
      count += 1;
      latest = entry.number;
      failure = entry.failure;
    }
  }
  return { count, latest, cause: failure?.cause ?? null, sentence: failure?.sentence ?? '' };
}

// `name` is what the window calls the engine the failures came from.
function engineFailureTitle(name, cause, count) {
  const what = cause === 'provider unreachable'
    ? name + ' could not be reached'
    : cause === 'key rejected' ? name + ' rejected the API key' : name + ' failed';
  return what + ' · ' + (count === 1 ? 'the last utterance was' : 'the last ' + count + ' utterances were') + ' not voiced';
}

// Under the title: an engine error's own sentence, the one that says its cure (waiting or the provider's quota for a
// rate limit, an update for a retired model); the title already says the other causes. Beside a switch, what switching
// costs (G24).
function engineFailureNote(cause, sentence, switching) {
  const words = cause === 'engine error' ? [sentence] : [];
  if (switching) words.push('Switching clears conversation memory.');
  return words.filter(Boolean).join(' ');
}

// The languages every active or pending speech route in `view` needs (G4, G16, G21, G25, G29): both languages of
// Outgoing when translating, pending translating, or testing; both of Incoming when on or pending; and only the call's
// language for Listening when active or pending with Incoming off.
function requiredRouteLanguages(view) {
  const required = new Set();
  if (!view?.profiles) return required;
  const profileById = (id) => (id ? view.profiles.items?.find((item) => item.id === id) ?? null : null);
  const outgoingProfile = profileById(view.profiles.selectedId);
  const incomingProfile = profileById(view.profiles.incomingId ?? view.profiles.selectedId);
  const outgoingInUse = view.outgoing?.mode === 'translating'
    || Boolean(view.outgoing?.translatingPending)
    || Boolean(view.headphoneTest?.active);
  if (outgoingInUse && outgoingProfile) {
    required.add(outgoingProfile.userLanguage);
    required.add(outgoingProfile.callLanguage);
  }
  const incomingInUse = Boolean(view.incoming?.on) || Boolean(view.incoming?.pending);
  if (incomingInUse && incomingProfile) {
    required.add(incomingProfile.userLanguage);
    required.add(incomingProfile.callLanguage);
  }
  const listeningInUse = !view.incoming?.on
    && (Boolean(view.incoming?.listeningActive) || Boolean(view.incoming?.listeningPending));
  if (listeningInUse && incomingProfile) {
    required.add(incomingProfile.callLanguage);
  }
  return required;
}

function engineOffersLanguages(engine, required) {
  if (required.size === 0) return true;
  const offered = new Set(engine.languages ?? []);
  for (const language of required) {
    if (!offered.has(language)) return false;
  }
  return true;
}

// `engines` is the Engines view: `choose(name)` selects an engine as its cards do, `isReady(name)` the engines'
// readiness (G21), `takesKey(name)` whether an engine has a key, `openKeyEntry(name)` opens that key's entry. `shown` is
// the page's map of entries shown; `activeView()` the view open.
function makeEngineFallback(engines, shown, activeView, syncSetbacks) {
  const panel = document.createElement('section');
  panel.className = 'banner engine-fallback';
  panel.id = 'engine-fallback';
  panel.setAttribute('role', 'status');
  panel.hidden = true;
  const icon = document.createElement('i');
  icon.className = 'icon i-info';
  icon.setAttribute('aria-hidden', 'true');
  const body = document.createElement('div');
  body.className = 'banner-body';
  const title = document.createElement('p');
  title.className = 'banner-title';
  title.id = 'engine-fallback-title';
  const note = document.createElement('p');
  note.className = 'banner-text';
  note.id = 'engine-fallback-note';
  const fix = messageButton('');
  fix.id = 'engine-fallback-fix';
  fix.classList.add('message-retry');
  const action = messageButton('');
  action.id = 'engine-fallback-switch';
  action.classList.add('message-retry');
  // The remedies sit on the note's line, not below it, so a banner stacked under another keeps them in sight (G21).
  const line = document.createElement('div');
  line.className = 'banner-line';
  line.append(note, fix, action);
  body.append(title, line);
  panel.append(icon, body);
  document.getElementById('setbacks').append(panel);
  const message = makeMessage(panel, 'engine failure message', { onDismiss: () => { dismissedAt = offered; syncSetbacks(); } });
  panel.querySelector('.message-close').id = 'engine-fallback-dismiss';

  const transcript = document.getElementById('transcript');
  let latestView = null;
  let effective = null;
  let effectiveLabel = null;
  let saved = null;
  // The highest entry number when the engine last changed: failures before it are another selection's.
  let changedAt = 0;
  let offered = 0;
  let dismissedAt = 0;
  let other = null;
  let keyEntry = false;
  // The set whose download this page saw running ('' for a state naming no set), until that download ends.
  let downloadSeen = null;

  // The toast's words when the download seen running has just ended verified, else null. Where the host names sets, only
  // the very set seen downloading, and only its verified end, counts: a second set's download cancelled or failed beside
  // a ready set readies nothing new.
  function downloadFinished(models) {
    const named = 'downloadingSet' in models;
    const running = named ? models.downloadingSet : models.arrivedBytes !== null ? '' : null;
    if (running !== null) {
      downloadSeen = running;
      return null;
    }
    const seen = downloadSeen;
    if (seen === null || (!named && !models.ready)) {
      return null;
    }
    downloadSeen = null;
    if (!named) {
      return 'Local models downloaded · Local engine is ready.';
    }
    if (models.download?.set !== seen || models.download?.outcome !== 'verified') {
      return null;
    }
    if (!localModelsHasSets(models)) {
      return models.ready ? 'Local models downloaded · Local engine is ready.' : null;
    }
    const name = localModelsSetState(models, seen).name;
    return models.ready && models.activeSet === seen ? name + ' models downloaded · Local engine is ready.' : name + ' models downloaded.';
  }

  const [enginesView, enginesLabel] = fixingView('engine-not-ready');

  // Unchanged words are left alone, so the status region announces only what changed.
  function say(element, words) {
    if (element.textContent !== words) element.textContent = words;
  }

  // Never offer "Open Engines" while Engines is already in sight; Replace key still acts on Engines itself.
  function syncFixButton() {
    const hideFix = !keyEntry && activeView() === enginesView;
    fix.hidden = hideFix;
    if (!hideFix) {
      say(fix, keyEntry ? 'Replace key' : 'Open ' + enginesLabel);
    } else if (document.activeElement === fix && !panel.hidden) {
      (!action.hidden ? action : panel.querySelector('.message-close'))?.focus({ preventScroll: true });
    }
  }
  setbackRefits.push(syncFixButton);

  // Taking an act answers the failures shown: the banner stays away until a later one.
  function settle() {
    dismissedAt = offered;
    message.show(false);
    syncSetbacks();
  }

  action.addEventListener('click', () => {
    const chosen = other;
    settle();
    engines.choose(chosen.name);
  });

  fix.addEventListener('click', () => {
    const engine = effective;
    const toKey = keyEntry;
    settle();
    if (!toKey) {
      openViewAtControl(enginesView, fixingControlSelectors('engine-not-ready'), undefined, 'engine');
      return;
    }
    // The key's entry opens as its own Replace key opens it, ready for a paste.
    window.tpShell.leaveView(() => {
      window.tpShell.openView(enginesView, false, true, 'engine');
      const field = engines.openKeyEntry(engine);
      if (!field || !focusFirstControl(['#' + field.id])) {
        document.querySelector(`[data-view="${enginesView}"][aria-current="page"]`)?.focus();
      }
    });
  });

  function highestShownNumber() {
    const last = transcript?.lastElementChild;
    if (last && transcript.childElementCount === shown.size) {
      return Number(last.dataset.number) || 0;
    }
    let highest = 0;
    for (const number of shown.keys()) if (number > highest) highest = number;
    return highest;
  }

  function refresh() {
    const streak = effective === null ? { count: 0, latest: 0, cause: null, sentence: '' }
      : engineFailureStreak(shown, effective, changedAt, transcript);
    const offer = streak.count > 0 && saved === effective;
    offered = offer ? streak.latest : 0;
    const wasHidden = panel.hidden;
    const wasNoteHidden = note.hidden;
    const wasActionHidden = action.hidden;
    const wasFixHidden = fix.hidden;
    if (offer) {
      const required = requiredRouteLanguages(latestView);
      other = engineStates.list().find((choice) => choice.name !== effective && engines.isReady(choice.name)
        && engineOffersLanguages(choice, required)) ?? null;
      keyEntry = streak.cause === 'key rejected' && engines.takesKey(effective);
      say(title, engineFailureTitle(effectiveLabel, streak.cause, streak.count));
      say(note, engineFailureNote(streak.cause, streak.sentence, other !== null));
      note.hidden = note.textContent === '';
      action.hidden = other === null;
      if (other !== null) say(action, 'Switch to ' + other.label);
      syncFixButton();
      if (action.hidden && document.activeElement === action && !panel.hidden) {
        (!fix.hidden ? fix : panel.querySelector('.message-close'))?.focus({ preventScroll: true });
      }
    }
    // A dismissal, or an act taken, holds until a later failure on this engine.
    message.show(offer && streak.latest > dismissedAt, true);
    if (!wasHidden || !panel.hidden || wasNoteHidden !== note.hidden || wasActionHidden !== action.hidden || wasFixHidden !== fix.hidden) {
      syncSetbacks();
    }
  }

  return {
    refresh,
    show(view) {
      if (effective !== null && view.engine.name !== effective) {
        changedAt = highestShownNumber();
      }
      latestView = view;
      effective = view.engine.name;
      effectiveLabel = view.engine.label;
      saved = view.engine.savedName;
      refresh();
    },
    showModels(models) {
      const done = downloadFinished(models);
      if (done && activeView() !== 'engines-view') {
        window.tpToasts.show('local-models', done);
      }
      refresh();
    },
  };
}
