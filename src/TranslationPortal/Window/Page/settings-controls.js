'use strict';

// Shift by decimal places so a value like 7% reads back as 7 instead of 7.000000000000001.
function inUnits(value, places) {
  const [coefficient, power = '0'] = String(value).split('e');
  return Number(coefficient + 'e' + (Number(power) + places));
}

function lagLimitValue(milliseconds) {
  return milliseconds === null ? 'none' : String(milliseconds);
}

const incomingVolumeIntent = 'set-incoming-voice-volume';

// A voice-volume range lets Edge step from the newest request while its save is outstanding.
function bindPendingVolumeKeys(slider, pendingSettingValue, intent) {
  slider.addEventListener('keydown', event => {
    const pending = pendingSettingValue(intent);
    if (pending === undefined || event.defaultPrevented) return;
    const down = ['ArrowLeft', 'ArrowDown', 'PageDown', 'Home'].includes(event.key);
    const up = ['ArrowRight', 'ArrowUp', 'PageUp', 'End'].includes(event.key);
    if (!down && !up) return;
    const percent = inUnits(Number(pending), 2);
    if ((down && percent <= Number(slider.min)) || (up && percent >= Number(slider.max))) {
      // At an endpoint Edge emits no change to restore the confirmed thumb.
      event.preventDefault();
      return;
    }
    slider.value = String(percent);
  });
}

function setSliderFill(slider, value) {
  const min = Number(slider.min);
  const span = Number(slider.max) - min;
  slider.style.setProperty('--v', (span > 0 ? (value - min) * 100 / span : 0) + '%');
}

// A select that shows only the confirmed choice still steps by keyboard from the newest in-flight request.
function bindPendingSelectKeys(select, getLatest, getConfirmed) {
  let snapped = false;
  select.addEventListener('keydown', event => {
    if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey) return;
    const latest = getLatest();
    if (latest === null || latest === undefined) return;
    const down = ['ArrowDown', 'ArrowRight', 'PageDown', 'End'].includes(event.key);
    const up = ['ArrowUp', 'ArrowLeft', 'PageUp', 'Home'].includes(event.key);
    if (!down && !up) return;
    const options = Array.from(select.options);
    const enabled = options.map((option, index) => option.disabled ? -1 : index).filter(index => index >= 0);
    const current = options.findIndex(option => option.value === latest && !option.disabled);
    if (current < 0 || enabled.length === 0) return;
    if ((down && current >= enabled[enabled.length - 1]) || (up && current <= enabled[0])) {
      // At an endpoint Edge emits no change to restore the confirmed option.
      event.preventDefault();
      return;
    }
    select.value = latest;
    snapped = true;
  });
  select.addEventListener('keyup', () => {
    if (!snapped) return;
    snapped = false;
    const confirmed = getConfirmed();
    if (select.value !== confirmed) {
      select.value = confirmed;
      window.tpSelectTitle?.(select);
    }
  });
  select.addEventListener('change', () => {
    snapped = false;
  });
}

// One home for ordered, deduplicated <select> saves: keeps the confirmed choice shown and focus on the list while
// stepping from the newest in-flight request.
function makePendingSelect(select, getConfirmed, onRequest) {
  const inFlight = new Map();
  let latestRequested = null;
  bindPendingSelectKeys(select, () => latestRequested, getConfirmed);
  select.addEventListener('change', () => {
    const requested = select.value;
    select.value = getConfirmed();
    window.tpSelectTitle?.(select);
    const current = latestRequested ?? getConfirmed();
    if (!requested || requested === current) {
      return;
    }
    const id = onRequest(requested);
    if (id !== null && id !== undefined) {
      inFlight.set(id, requested);
      latestRequested = requested;
    }
  });
  return {
    waiting: () => inFlight.size > 0,
    answer(answer) {
      if (!inFlight.has(answer.id)) {
        return false;
      }
      inFlight.delete(answer.id);
      latestRequested = inFlight.size > 0 ? Array.from(inFlight.values()).at(-1) : null;
      return true;
    },
  };
}

function syncConfirmedSlider({ input, slider, sliderWrap, ownVoiceDisclosure }, value) {
  if (!slider) return;
  input.title = String(value) + '%';
  if (!slider.matches(':active')) {
    slider.value = String(value);
    setSliderFill(slider, value);
  }
  // The disclosure describes confirmed audio even while the user previews a different gain.
  if (ownVoiceDisclosure) {
    const audible = value > 0;
    sliderWrap.classList.toggle('is-active', audible);
    ownVoiceDisclosure.hidden = !audible;
    const words = audible ? '· Call also hears you' : '';
    if (ownVoiceDisclosure.textContent !== words) ownVoiceDisclosure.textContent = words;
  }
}

function bindNumericError(input, unit) {
  const error = document.createElement('p');
  error.id = input.id + '-error';
  error.className = 'hint is-error';
  error.hidden = true;
  input.closest('.field').append(error);
  const description = input.getAttribute('aria-describedby');
  input.setAttribute('aria-describedby', description ? description + ' ' + error.id : error.id);

  return (invalid, stepMismatch = false) => {
    if (invalid) {
      const range = `Enter a number from ${input.min} to ${input.max}${unit}`;
      const increment = stepMismatch && input.step && input.step !== 'any'
        ? ` in increments of ${input.step}${unit}` : '';
      error.textContent = range + increment + '.';
      input.setAttribute('aria-invalid', 'true');
    } else {
      error.textContent = '';
      input.removeAttribute('aria-invalid');
    }
    error.hidden = !invalid;
  };
}

// Registered number fields: an in-page leave settles drafts once before hiding; a window hide discards drafts unsaved.
const numericFields = [];
window.tpNumericDrafts = {
  settle() {
    for (const field of numericFields) {
      if (field.edit !== 'none') field.commit(false);
    }
  },
  discard() {
    for (const field of numericFields) {
      if (field.edit === 'draft') field.reset();
    }
  },
};
document.addEventListener('visibilitychange', () => {
  if (document.hidden) window.tpNumericDrafts.discard();
});

// Outgoing and Incoming have the same edit lifecycle. Only the focused number shows an
// outstanding proposal; the slider, audio disclosures and other views use the saved setting.
class NumericSettingField {
  constructor(config, saves) {
    this.config = config;
    this.saves = saves;
    const { input, slider } = config;
    this.input = input;
    this.stepButtons = document.querySelectorAll('[data-step-target="' + input.id + '"]');
    this.showError = bindNumericError(input, slider ? '%' : ' seconds');
    // The step grid is the field's own: Edge validates typed drafts against it, and + / − and the arrows snap to it.
    if (config.stepDelta) input.step = String(config.stepDelta);
    this.edit = 'none';
    numericFields.push(this);

    input.addEventListener('input', () => this.typed());
    input.addEventListener('blur', () => this.commit(false));
    input.addEventListener('change', () => {
      // Accessibility controls may change a number without moving keyboard focus into it.
      if (document.activeElement !== input) this.commit(false);
    });
    input.addEventListener('keydown', event => {
      if (event.isComposing || event.keyCode === 229) return;
      if (event.key === 'Enter') {
        event.preventDefault();
        this.commit(document.activeElement === input);
      } else if (this.config.stepDelta && (event.key === 'ArrowUp' || event.key === 'ArrowDown')) {
        event.preventDefault();
        this.nudge(event.key === 'ArrowUp' ? 1 : -1);
      }
    });
    for (const button of this.stepButtons) {
      // A pointer step consumes a typed draft before a blur could submit it separately.
      button.addEventListener('mousedown', event => event.preventDefault());
      button.addEventListener('click', () => this.step(Number(button.dataset.stepDir)));
    }
    if (slider) {
      bindPendingVolumeKeys(slider, saves.pendingSettingValue, config.intent);
      slider.addEventListener('input', () => {
        this.reset();
        const proposed = Math.round(slider.valueAsNumber);
        input.value = String(proposed);
        setSliderFill(slider, proposed);
      });
      slider.addEventListener('change', () => {
        const proposed = Math.round(slider.valueAsNumber);
        slider.value = String(this.savedDisplay);
        setSliderFill(slider, this.savedDisplay);
        this.submit(proposed, false);
      });
    }
  }

  get savedDisplay() {
    return inUnits(this.saved, this.config.units);
  }

  get latest() {
    const pending = this.saves.pendingSettingValue(this.config.intent);
    return pending === undefined ? this.saved : Number(pending);
  }

  get stepBase() {
    const draft = parseNumericDraft(this.input.value);
    return this.edit === 'draft' && draft !== null
      ? draft
      : parseNumericDraft(String(inUnits(this.latest, this.config.units)));
  }

  // The next grid value in the direction asked: an off-grid draft, or a value saved by an earlier build such as 1.275 s,
  // moves to its neighbouring multiple of the step (1.3 up, 1.2 down), never to another off-grid value.
  clampedStep(direction) {
    return nextGridStep(this.stepBase?.decimal, this.config.stepDelta, direction, this.input.min, this.input.max);
  }

  nudge(direction) {
    if (this.saved === undefined) return;
    const next = String(this.clampedStep(direction));
    if (next !== this.input.value) {
      this.input.value = next;
      this.typed();
    }
  }

  step(direction) {
    this.submit(this.clampedStep(direction), false, this.edit === 'draft');
  }

  syncSteps() {
    if (this.saved === undefined) return;
    const base = this.stepBase?.decimal;
    const min = parseExactDecimal(this.input.min);
    const max = parseExactDecimal(this.input.max);
    for (const button of this.stepButtons) {
      const atLimit = Boolean(base && min && max) && (Number(button.dataset.stepDir) < 0
        ? compareDecimals(base, min) <= 0 : compareDecimals(base, max) >= 0);
      if (atLimit && button === document.activeElement && !this.input.disabled) {
        this.input.focus({ preventScroll: true });
      }
      button.disabled = atLimit;
    }
  }

  reset() {
    if (this.saved === undefined) return;
    this.edit = 'none';
    const value = this.savedDisplay;
    const text = String(value);
    // A clipped scientific exponent would make a tiny gain look many orders of magnitude larger.
    this.input.value = this.config.slider && text.includes('e-')
      ? value.toLocaleString('en-US', { useGrouping: false, maximumSignificantDigits: 21 })
      : text;
    this.showError(false);
    this.syncSteps();
  }

  typed() {
    this.edit = 'draft';
    const check = validateNumericDraft(this.input);
    this.showError(check.value === null, check.stepMismatch);
    this.syncSteps();
  }

  commit(focused) {
    if (this.edit === 'draft') {
      const check = validateNumericDraft(this.input);
      if (check.value !== null) {
        this.submit(check.value, focused, true);
      } else if (!focused) {
        this.reset();
      }
    } else if (!focused) {
      this.reset();
    }
  }

  submit(proposed, focused, typed = false) {
    const converted = proposed === this.savedDisplay ? this.saved : inUnits(proposed, -this.config.units);
    // Edge's step tolerance can admit rounding noise; timing settings use whole milliseconds.
    const value = this.config.units === -3 ? Math.round(converted) : converted;
    if (focused) {
      this.edit = 'submitted';
    } else {
      this.reset();
    }
    // A fresh typed commit can clear a real storage refusal even when it repeats the saved value.
    if (typed || value !== this.latest) {
      this.saves.postConfirmedSetting(this.config.intent, { value: String(value) }, answer => this.answered(answer));
    }
    this.syncSteps();
  }

  // A timing field says its default and range up front, ahead of its advice, before any edit.
  showDefaultAndRange(value) {
    const hint = document.getElementById(this.input.id + '-hint');
    if (!hint || hint.querySelector('.numeric-default')) return;
    const words = document.createElement('span');
    words.className = 'numeric-default';
    words.textContent = `Default ${value} s (${this.input.min}–${this.input.max} s). `;
    hint.prepend(words);
  }

  answered(answer) {
    if (this.edit === 'submitted') {
      // Keeping the spelling of a focused, accepted value lets typing continue (e.g. 1.20 to 1.205).
      const parsed = parseNumericDraft(this.input.value);
      if (answer.accepted && document.activeElement === this.input && parsed !== null && parsed.value === this.savedDisplay) {
        this.edit = 'none';
      } else {
        this.reset();
      }
    }
    this.syncSteps();
  }

  show(next) {
    const { key, units, minKey, maxKey, defaultKey, slider } = this.config;
    const changed = next[key] !== this.saved;
    if (this.saved === undefined) {
      for (const control of slider ? [this.input, slider] : [this.input]) {
        if (minKey) control.min = String(inUnits(next[minKey], units));
        if (maxKey) control.max = String(inUnits(next[maxKey], units));
        control.disabled = false;
      }
      if (defaultKey) this.showDefaultAndRange(inUnits(next[defaultKey], units));
    }
    this.saved = next[key];
    // Preserve an active edit or gesture. An unfocused control follows the host even
    // when the update came from another writer, such as a Session slider or import.
    const focused = document.activeElement === this.input;
    const editing = this.edit !== 'none' && focused;
    if (!editing && !slider?.matches(':active') && (changed || this.edit === 'submitted')) {
      this.reset();
    }
    syncConfirmedSlider(this.config, this.savedDisplay);
    this.syncSteps();
  }
}

// Shared lag-limit stepper binding for Outgoing and Incoming (G15, G27).
function bindConfirmedLagLimit(select, intent, getSettings, postConfirmedSetting, pendingSettingValue) {
  const stepButtons = Array.from(document.querySelectorAll('[data-lag-target="' + select.id + '"]'));

  function effectiveIndex() {
    const pending = pendingSettingValue?.(intent);
    if (pending !== undefined) {
      const idx = Array.from(select.options).findIndex(option => option.value === pending);
      if (idx >= 0) return idx;
    }
    return select.selectedIndex;
  }

  function syncButtons() {
    const idx = effectiveIndex();
    const count = select.options.length;
    for (const button of stepButtons) {
      const dir = Number(button.dataset.stepDir);
      const atLimit = select.disabled || count === 0 || (dir < 0 ? idx <= 0 : idx >= count - 1);
      if (atLimit && button === document.activeElement && !select.disabled) {
        select.focus({ preventScroll: true });
      }
      button.disabled = atLimit;
    }
  }

  function submit(proposed) {
    const current = getSettings();
    if (!current) {
      return;
    }
    const confirmed = lagLimitValue(current.lagLimitMilliseconds);
    const latest = pendingSettingValue?.(intent) ?? confirmed;
    select.value = confirmed;
    if (proposed !== latest) {
      postConfirmedSetting(intent, { value: String(proposed) }, syncButtons);
    }
    syncButtons();
  }

  bindPendingSelectKeys(select, () => pendingSettingValue?.(intent) ?? null,
    () => lagLimitValue(getSettings()?.lagLimitMilliseconds ?? null));
  select.addEventListener('change', () => submit(select.value));
  for (const button of stepButtons) {
    button.addEventListener('click', () => {
      const nextIndex = effectiveIndex() + Number(button.dataset.stepDir);
      if (nextIndex >= 0 && nextIndex < select.options.length) {
        submit(select.options[nextIndex].value);
      }
    });
  }

  return {
    show(next, prev) {
      if (prev && next.lagLimitMilliseconds === prev.lagLimitMilliseconds) {
        return;
      }
      // None is its own choice, never a number; a custom saved limit stays sorted beside finite choices (G27).
      const finite = [...next.lagLimitChoicesMilliseconds];
      if (next.lagLimitMilliseconds !== null && !finite.includes(next.lagLimitMilliseconds)) {
        finite.push(next.lagLimitMilliseconds);
        finite.sort((a, b) => a - b);
      }
      const values = ['none', ...finite.map(String)];
      const current = lagLimitValue(next.lagLimitMilliseconds);
      if (Array.from(select.options, (option) => option.value).join() !== values.join()) {
        select.replaceChildren(...values.map((value) =>
          new Option(value === 'none' ? 'None' : Number(value) / 1000 + ' seconds', value)));
      }
      select.value = current;
      select.disabled = false;
      syncButtons();
    },
  };
}

// Session and Settings share the same ordered saves and can edit the same volume.
function makeSettingSaves(postIntent) {
  const confirmedSettingIntents = new Map();
  const latestSettingIntents = new Map();

  function postConfirmedSetting(intentName, args, callback) {
    const previous = latestSettingIntents.get(intentName);
    if (callback && previous?.value === args.value) {
      // A number field can join a save already sent by Session and still needs its verdict.
      previous.callback = callback;
      return previous.id;
    }
    const id = postIntent(intentName, args);
    // Session can supersede a Settings save. Keep that field's callback for the newest answer.
    const setting = { id, name: intentName, value: args.value, callback: callback ?? previous?.callback };
    confirmedSettingIntents.set(id, setting);
    latestSettingIntents.set(intentName, setting);
    return id;
  }

  function pendingSettingValue(name) {
    return latestSettingIntents.get(name)?.value;
  }

  function confirmedSettingAnswered(answer) {
    const setting = confirmedSettingIntents.get(answer.id);
    if (!setting) {
      return false;
    }
    confirmedSettingIntents.delete(answer.id);
    if (latestSettingIntents.get(setting.name)?.id === answer.id) {
      latestSettingIntents.delete(setting.name);
      setting.callback?.(answer);
    }
    return true;
  }

  return { postConfirmedSetting, pendingSettingValue, confirmedSettingAnswered };
}

// One home for confirmed-before-save Listening switches across Settings → Incoming, Session, and Translation context
// (G23, G25, State: Settings).
function bindListeningSwitch(input, getConfirmed, postConfirmedSetting) {
  input.addEventListener('change', () => {
    const confirmed = getConfirmed();
    if (confirmed === null || confirmed === undefined) {
      return;
    }
    const proposed = input.checked;
    input.checked = Boolean(confirmed);
    postConfirmedSetting('set-listening', { value: String(proposed) });
  });
}

// One home for confirmed capture-style requests across Session and Settings → Outgoing (G6, G8, State: Settings).
function requestConfirmedCaptureStyle(requested, confirmed, postConfirmedSetting, pendingSettingValue) {
  if (!confirmed || requested === (pendingSettingValue('set-outgoing-capture-style') ?? confirmed)) return false;
  return Boolean(postConfirmedSetting('set-outgoing-capture-style', { value: requested }));
}
