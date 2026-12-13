'use strict';

// Engines' Local detail: the `Model set` choice (G1, G2, P3, P5). Each set says its download size and state, the set
// the host recommends for this PC's graphics memory carries `Recommended`, and the line above names the graphics read.
// The checked radio is the set the detail below describes. Picking a ready set, or any set while none is ready and none
// downloads, chooses it for this PC; picking a set that is not ready while another serves only shows it here, with its
// download, so the set in use keeps serving (G21).

// One radio card of a Local detail radiogroup in `group`, its id `id`, its name `name`, its value `value`. A click calls
// `onPick(value, false)`; an arrow, Home or End key calls `onPick(neighbour, true)` with the neighbouring value of
// `values()`, whose radio then takes the focus. Gives the button, its title row and its text line.
function makeLocalChoiceRadio(group, id, className, name, values, onPick, value) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = className;
  button.id = id;
  button.setAttribute('role', 'radio');
  const mark = document.createElement('span');
  mark.className = 'radio';
  mark.setAttribute('aria-hidden', 'true');
  const words = document.createElement('div');
  const title = document.createElement('div');
  title.className = 'choice-title';
  const label = document.createElement('span');
  label.textContent = name;
  title.append(label);
  const text = document.createElement('p');
  text.className = 'choice-text';
  words.append(title, text);
  button.append(mark, words);
  button.addEventListener('click', () => onPick(value, false));
  button.addEventListener('keydown', (event) => {
    const ids = values();
    const at = ids.indexOf(value);
    const next = { ArrowRight: at + 1, ArrowDown: at + 1, ArrowLeft: at - 1, ArrowUp: at - 1, Home: 0, End: ids.length - 1 }[event.key];
    if (next === undefined) {
      return;
    }
    event.preventDefault();
    onPick(ids[(next + ids.length) % ids.length], true);
  });
  group.append(button);
  return { button, title, text };
}

// `before` is the element the choice stands above; `postIntent(name, args)` sends an intent and gives its id;
// `changed()` redraws the detail for the set now described; `busy()` says a download, cancel or removal awaits its answer,
// when a pick only shows a set.
function makeLocalModelSetChoice(before, postIntent, changed, busy) {
  const field = document.createElement('div');
  field.className = 'field local-model-sets';
  field.id = 'local-model-set-field';
  field.hidden = true;
  const label = document.createElement('span');
  label.className = 'field-label';
  label.id = 'local-model-set-label';
  label.textContent = 'Model set';
  const graphics = document.createElement('p');
  graphics.className = 'hint';
  graphics.id = 'local-graphics';
  const group = document.createElement('div');
  group.className = 'choices two local-model-set-choices';
  group.id = 'local-model-sets';
  group.setAttribute('role', 'radiogroup');
  group.setAttribute('aria-labelledby', 'local-model-set-label');
  group.setAttribute('aria-describedby', 'local-graphics');
  const caution = document.createElement('p');
  caution.className = 'hint local-model-set-caution';
  caution.id = 'local-model-set-caution';
  caution.hidden = true;
  const meanwhile = document.createElement('p');
  meanwhile.className = 'hint';
  meanwhile.id = 'local-model-set-meanwhile';
  meanwhile.hidden = true;
  const note = document.createElement('p');
  note.className = 'hint is-error';
  note.id = 'local-model-set-note';
  note.setAttribute('role', 'status');
  note.hidden = true;
  field.append(label, graphics, group, caution, meanwhile, note);
  before.before(field);

  let models = null;
  // The set the detail describes; null until a state offering sets arrives.
  let inspected = null;
  let choosing = null;
  let refusal = '';
  const radios = new Map();

  const setOf = (id) => localModelsSetState(models, id);
  const nameOf = (id) => setOf(id).name;

  function radioFor(set) {
    const radio = makeLocalChoiceRadio(group, 'local-model-set-' + set.id, 'choice local-model-set', set.name, () => [...radios.keys()], (id, byKey) => {
      if (byKey) {
        radios.get(id).button.focus();
      }
      pick(id);
    }, set.id);
    const recommended = document.createElement('span');
    recommended.className = 'tag tag-recommended';
    recommended.id = radio.button.id + '-recommended';
    radio.title.append(recommended);
    radio.text.id = radio.button.id + '-state';
    radios.set(set.id, { button: radio.button, recommended, text: radio.text });
  }

  // A set's size and state in its radio: in use, chosen and not downloaded, downloaded, downloading, partly kept, or not.
  function stateWords(id) {
    const set = setOf(id);
    const size = localModelsSize(set.totalBytes);
    if (set.arrivedBytes !== null) {
      return size + ' · Downloading · ' + Math.floor(localModelsPercentValue(set)) + '%';
    }
    if (id === models.activeSet) {
      return size + (set.ready ? ' · In use' : ' · Chosen · not downloaded');
    }
    if (set.ready) {
      return size + ' · Downloaded';
    }
    return size + (localModelsKept(set) ? ' · Partly downloaded' : ' · Not downloaded');
  }

  // This PC's graphics as the host read them before any download (P3); a card sold as 12 GB is said as 12 GB.
  function graphicsWords(read) {
    if (!read) {
      return "This PC's graphics memory could not be read.";
    }
    if (!read.name) {
      return 'This PC: no graphics card found.';
    }
    if (read.usable) {
      return 'This PC: ' + read.name + ' · ' + Math.round(read.dedicatedBytes / 1073741824) + ' GB of graphics memory.';
    }
    return 'This PC: ' + read.name + (read.nvidia ? " · NVIDIA's display driver was not found." : ' · not an NVIDIA graphics card.');
  }

  function render() {
    if (!localModelsHasSets(models)) {
      field.hidden = true;
      return;
    }
    field.hidden = false;
    for (const set of models.sets) {
      if (!radios.has(set.id)) {
        radioFor(set);
      }
    }
    for (const [id, radio] of radios) {
      const checked = id === inspected;
      radio.button.classList.toggle('is-selected', checked);
      radio.button.setAttribute('aria-checked', String(checked));
      radio.button.tabIndex = checked ? 0 : -1;
      radio.recommended.textContent = id === models.recommendedSet ? 'Recommended' : '';
      const words = stateWords(id);
      if (radio.text.textContent !== words) {
        radio.text.textContent = words;
      }
    }
    graphics.textContent = graphicsWords(models.graphics);
    // Only High quality asks more than Standard of the graphics card; where Standard is recommended, say so before it
    // is downloaded or chosen.
    const cautious = inspected === 'high-quality' && models.recommendedSet === 'standard';
    caution.hidden = !cautious;
    caution.textContent = cautious
      ? nameOf('high-quality') + ' is meant for an NVIDIA graphics card with 12 GB or more of memory: on this PC it can translate slowly. '
        + nameOf('standard') + ' is recommended.'
      : '';
    // The set in use keeps serving while another set is shown or downloads, and gives way only once that one is ready.
    const active = setOf(models.activeSet);
    const other = models.downloadingSet && models.downloadingSet !== models.activeSet ? models.downloadingSet
      : inspected !== models.activeSet && !setOf(inspected).ready ? inspected : null;
    const waits = active.ready && other !== null;
    meanwhile.hidden = !waits;
    meanwhile.textContent = waits
      ? active.name + ' stays active while ' + nameOf(other) + ' downloads, then ' + nameOf(other) + ' is used from the next utterance.'
      : '';
    const said = refusal || models.saveRefusal || '';
    note.hidden = !said;
    if (note.textContent !== said) {
      note.textContent = said;
    }
  }

  function pick(id) {
    if (models === null || !radios.has(id)) {
      return;
    }
    refusal = '';
    inspected = id;
    const set = setOf(id);
    const noneReady = !models.sets.some((item) => item.ready);
    if (id !== models.activeSet && choosing === null && !busy() && !models.removing && (set.ready || (noneReady && !models.downloadingSet))) {
      choosing = postIntent('choose-local-model-set', { set: id });
    }
    render();
    changed();
  }

  return {
    // Whether a choice awaits its answer.
    choosing: () => choosing !== null,
    // The id of the set the detail describes, or null while the host offers no sets.
    shown: () => (localModelsHasSets(models) ? inspected : null),
    show(next) {
      const previousActive = models?.activeSet;
      models = next;
      if (localModelsHasSets(next)
        && (inspected === null || next.activeSet !== previousActive || !next.sets.some((set) => set.id === inspected))) {
        inspected = next.activeSet;
      }
      render();
    },
    answer(answer) {
      if (answer.id !== choosing) {
        return false;
      }
      choosing = null;
      if (!answer.accepted) {
        // A refused choice changed nothing: the radio returns to the set in use and says why (G23).
        refusal = answer.reason;
        inspected = models.activeSet;
        if (group.contains(document.activeElement)) {
          radios.get(inspected)?.button.focus();
        }
      }
      render();
      changed();
      return true;
    },
  };
}

// Engines' Local detail: recognition and translation on this PC (G2). `Automatic` tries the graphics card first and
// `Processor only` never uses it; voice always uses the processor. The radio says the saved preference, and a change
// applies when the local models next load. Apart from it, `Last model load` says where the last load that served placed
// the models, which can differ from the preference until the next load. After Automatic has fallen back to the
// processor, `Try card on next load` asks once for a new graphics-card attempt. Each is told from the `local-models`
// state's `compute` alone.

// `after` is the element the section stands below; `postIntent(name, args)` sends an intent and gives its id.
function makeLocalProcessing(after, postIntent) {
  const choice = makeLocalProcessingChoice(postIntent);
  const retry = makeLocalCardRetry(postIntent, choice.focusChecked);
  choice.field.append(retry.element);
  const lastLoad = makeLocalLastLoad();
  after.after(choice.field, lastLoad.field);
  return {
    // `models` is the latest `local-models` state; `placed` whether the set in use is there to run, when the last load's
    // placement is said. A state without `compute` (one set's own state) says only where the models ran.
    show(models, placed) {
      const compute = models.compute ?? null;
      choice.show(compute);
      retry.show(compute);
      lastLoad.show(compute ? compute.lastLoad : models.runningOn, placed);
    },
    answer: (answer) => choice.answer(answer) || retry.answer(answer),
  };
}

// The preference's radiogroup, saved through `set-local-processing`. The checked radio is the saved preference as the
// host last said it, so a choice shows as made only once saved, and a refused one says why (State Settings, G23).
function makeLocalProcessingChoice(postIntent) {
  const values = ['automatic', 'processor-only'];
  const names = { automatic: 'Automatic', 'processor-only': 'Processor only' };
  const texts = { automatic: 'Tries the graphics card first', 'processor-only': 'Never uses the graphics card' };
  const field = document.createElement('div');
  field.className = 'field local-processing';
  field.id = 'local-processing-field';
  field.hidden = true;
  const label = document.createElement('span');
  label.className = 'field-label';
  label.id = 'local-processing-label';
  label.textContent = 'Recognition and translation on this PC';
  const group = document.createElement('div');
  group.className = 'choices two local-processing-choices';
  group.id = 'local-processing-choices';
  group.setAttribute('role', 'radiogroup');
  group.setAttribute('aria-labelledby', 'local-processing-label');
  group.setAttribute('aria-describedby', 'local-processing-hint');
  const hint = document.createElement('p');
  hint.className = 'hint';
  hint.id = 'local-processing-hint';
  hint.textContent = 'Voice always uses the processor. A change applies when the local models next load, never during speech.';
  const pending = document.createElement('p');
  pending.className = 'hint';
  pending.id = 'local-processing-pending';
  pending.setAttribute('role', 'status');
  pending.hidden = true;
  const note = document.createElement('p');
  note.className = 'hint is-error';
  note.id = 'local-processing-note';
  note.setAttribute('role', 'status');
  note.hidden = true;
  field.append(label, group, hint, pending, note);

  let compute = null;
  let choosing = null;
  let refusal = '';
  const radios = new Map();
  for (const value of values) {
    const radio = makeLocalChoiceRadio(group, 'local-processing-' + value, 'choice local-processing-choice', names[value], () => values,
      (picked, byKey) => {
        // While a save awaits its answer, keys move nothing: the focus stays with the choice being saved.
        if (byKey && choosing === null) {
          radios.get(picked).button.focus();
        }
        pick(picked);
      }, value);
    radio.text.textContent = texts[value];
    radios.set(value, radio);
  }

  // One save at a time; picking the saved preference asks nothing.
  function pick(value) {
    if (compute === null || choosing !== null || value === compute.preference) {
      return;
    }
    refusal = '';
    choosing = postIntent('set-local-processing', { processing: value });
    render();
  }

  // Whether the saved preference differs from where the last load placed the models: the next load changes that.
  function differsFromLastLoad() {
    if (!compute.lastLoad) {
      return false;
    }
    return compute.preference === 'processor-only' ? compute.lastLoad !== 'processor-chosen' : compute.lastLoad === 'processor-chosen';
  }

  function render() {
    field.hidden = compute === null;
    if (compute === null) {
      return;
    }
    for (const [value, radio] of radios) {
      const checked = value === compute.preference;
      radio.button.classList.toggle('is-selected', checked);
      radio.button.setAttribute('aria-checked', String(checked));
      radio.button.tabIndex = checked ? 0 : -1;
    }
    // While the fallback stands, Automatic's next load still uses the processor: the retry is what is offered instead.
    const waits = !compute.retryArmed && !compute.canRetryCard && differsFromLastLoad();
    pending.hidden = !waits;
    pending.textContent = waits ? 'Saved. Applies when the local models next load.' : '';
    note.hidden = !refusal;
    note.textContent = refusal;
  }

  function focusChecked() {
    radios.get(compute?.preference)?.button.focus();
  }

  return {
    field,
    focusChecked,
    show(next) {
      compute = next;
      render();
    },
    answer(answer) {
      if (answer.id !== choosing) {
        return false;
      }
      choosing = null;
      refusal = answer.accepted ? '' : answer.reason;
      // A refused save changed nothing: focus returns to the saved preference.
      if (!answer.accepted && group.contains(document.activeElement)) {
        focusChecked();
      }
      render();
      return true;
    },
  };
}

// `Try card on next load`: offered exactly while the host says an attempt can be asked for (`canRetryCard`), never from
// where the last load ran, and said as asked while that attempt waits for its load (`retryArmed`). When it goes from
// under the focus, `focusAway()` places the focus.
function makeLocalCardRetry(postIntent, focusAway) {
  const element = document.createElement('div');
  element.className = 'local-card-retry';
  element.id = 'local-card-retry';
  element.hidden = true;
  const words = document.createElement('p');
  words.className = 'hint';
  words.id = 'local-card-retry-words';
  words.setAttribute('role', 'status');
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'btn';
  button.id = 'try-card-on-next-load';
  button.textContent = 'Try card on next load';
  const note = document.createElement('p');
  note.className = 'hint is-error';
  note.id = 'local-card-retry-note';
  note.setAttribute('role', 'status');
  note.hidden = true;
  element.append(words, button, note);

  let compute = null;
  let asking = null;
  // The state the accepted request was made from, until a newer one says how the attempt stands.
  let acceptedFrom = null;
  let refusal = '';

  // One request at a time; the button stays enabled, so the focus never falls from it while the answer is awaited.
  button.addEventListener('click', () => {
    if (asking === null && compute?.canRetryCard && acceptedFrom === null) {
      refusal = '';
      asking = { id: postIntent('try-card-on-next-load', {}), from: compute };
      render();
    }
  });

  function render() {
    const offered = compute !== null && compute.canRetryCard && !compute.retryArmed && acceptedFrom !== compute;
    const armed = compute !== null && compute.retryArmed;
    const hadFocus = button === document.activeElement;
    element.hidden = !offered && !armed && !refusal;
    button.hidden = !offered;
    words.hidden = !offered && !armed;
    words.textContent = armed ? 'The next load under Automatic tries the graphics card once.'
      : offered ? 'Automatic fell back to the processor. The next load can try the graphics card once.' : '';
    note.hidden = !refusal;
    note.textContent = refusal;
    if (hadFocus && button.hidden) {
      focusAway();
    }
  }

  return {
    element,
    show(next) {
      compute = next;
      acceptedFrom = null;
      render();
    },
    answer(answer) {
      if (asking === null || answer.id !== asking.id) {
        return false;
      }
      refusal = answer.accepted ? '' : answer.reason;
      // Accepted with no newer state yet: hidden until that state says the attempt is asked for.
      acceptedFrom = answer.accepted && asking.from === compute ? compute : null;
      asking = null;
      render();
      return true;
    },
  };
}

// `Last model load`: where the last load that served placed the models, said while the set in use is there to run.
function makeLocalLastLoad() {
  const words = {
    'graphics-card': 'Graphics card',
    'processor-chosen': 'Processor · your choice',
    'processor-card-failed': 'Processor · the graphics card could not be used',
    'processor-no-card': 'Processor · no supported graphics card',
  };
  const field = document.createElement('div');
  field.className = 'field';
  field.id = 'local-last-load-field';
  field.hidden = true;
  const label = document.createElement('span');
  label.className = 'field-label';
  label.textContent = 'Last model load';
  const load = document.createElement('span');
  load.className = 'dim';
  load.id = 'local-last-load';
  field.append(label, load);
  return {
    field,
    show(lastLoad, placed) {
      const said = placed && words[lastLoad] !== undefined;
      field.hidden = !said;
      load.textContent = said ? words[lastLoad] : '';
    },
  };
}
