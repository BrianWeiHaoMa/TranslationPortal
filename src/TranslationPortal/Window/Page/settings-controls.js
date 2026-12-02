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

// Both Incoming ranges let Edge step from the newest request while its save is outstanding.
function bindIncomingVolumeKeys(slider, pendingSettingValue) {
  slider.addEventListener('keydown', event => {
    const pending = pendingSettingValue(incomingVolumeIntent);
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

  return (invalid) => {
    if (invalid) {
      const range = `Enter a number from ${input.min} to ${input.max}${unit}`;
      const increment = input.validity.stepMismatch ? ` in increments of ${input.step}${unit}` : '';
      error.textContent = range + increment + '.';
      input.setAttribute('aria-invalid', 'true');
    } else {
      error.textContent = '';
      input.removeAttribute('aria-invalid');
    }
    error.hidden = !invalid;
  };
}

function validNumericDraft(input) {
  const value = input.valueAsNumber;
  const min = Number(input.min);
  const negativeUnderflow = value === 0 && min === 0 && /^-[^eE]*[1-9]/.test(input.value);
  // Check displayed units before conversion can round an out-of-range percentage into range.
  if (!Number.isFinite(value) || value < min || value > Number(input.max) || negativeUnderflow || !input.validity.valid) {
    return null;
  }
  return value;
}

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
    this.edit = 'none';
    this.timer = null;

    input.addEventListener('input', () => this.typed());
    input.addEventListener('blur', () => this.commit(false));
    input.addEventListener('change', () => {
      // Accessibility controls may change a number without moving keyboard focus into it.
      if (document.activeElement !== input) this.commit(false);
    });
    input.addEventListener('keydown', event => {
      if (event.key === 'Enter') {
        event.preventDefault();
        this.commit(document.activeElement === input);
      }
    });
    for (const button of this.stepButtons) {
      // A pointer step consumes a typed draft before a blur could submit it separately.
      button.addEventListener('mousedown', event => event.preventDefault());
      button.addEventListener('click', () => this.step(Number(button.dataset.stepDir)));
    }
    if (slider) {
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
    const draft = this.input.valueAsNumber;
    return this.edit === 'draft' && Number.isFinite(draft) ? draft : inUnits(this.latest, this.config.units);
  }

  step(direction) {
    const next = Math.round((this.stepBase + direction * this.config.stepDelta) * 1000) / 1000;
    this.submit(Math.min(Number(this.input.max), Math.max(Number(this.input.min), next)), false, this.edit === 'draft');
  }

  syncSteps() {
    for (const button of this.stepButtons) {
      button.disabled = Number(button.dataset.stepDir) < 0
        ? this.stepBase <= Number(this.input.min) : this.stepBase >= Number(this.input.max);
    }
  }

  cancelTimer() {
    clearTimeout(this.timer);
    this.timer = null;
  }

  reset() {
    this.cancelTimer();
    this.edit = 'none';
    const value = this.savedDisplay;
    const text = String(value);
    // A clipped scientific exponent would make a tiny gain look many orders of magnitude larger.
    this.input.value = this.config.slider && text.includes('e-')
      ? value.toLocaleString('en-US', { useGrouping: false, maximumSignificantDigits: 21 })
      : text;
    this.showError(false);
  }

  typed() {
    this.cancelTimer();
    this.edit = 'draft';
    const valid = validNumericDraft(this.input) !== null;
    this.showError(!valid);
    this.syncSteps();
    if (valid) {
      this.timer = setTimeout(() => this.commit(document.activeElement === this.input), 400);
    }
  }

  commit(focused) {
    this.cancelTimer();
    if (this.edit === 'draft') {
      const proposed = validNumericDraft(this.input);
      if (proposed !== null) this.submit(proposed, focused, true);
    } else if (!focused && (this.edit === 'submitted' || this.config.slider)) {
      this.reset();
    }
  }

  submit(proposed, focused, typed = false) {
    this.cancelTimer();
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

  answered(answer) {
    if (this.edit === 'submitted') {
      // Keeping the spelling of a focused, accepted value lets typing continue (e.g. 1.20 to 1.205).
      if (answer.accepted && document.activeElement === this.input && this.input.valueAsNumber === this.savedDisplay) {
        this.edit = 'none';
      } else {
        this.reset();
      }
    }
    this.syncSteps();
  }

  show(next) {
    const { key, units, minKey, maxKey, slider } = this.config;
    const changed = next[key] !== this.saved;
    if (this.saved === undefined) {
      for (const control of slider ? [this.input, slider] : [this.input]) {
        if (minKey) control.min = String(inUnits(next[minKey], units));
        if (maxKey) control.max = String(inUnits(next[maxKey], units));
        control.disabled = false;
      }
    }
    this.saved = next[key];
    // Preserve an active edit or gesture. An unfocused control follows the host even
    // when the update came from another writer, such as a Session slider or import.
    const focused = document.activeElement === this.input;
    const editing = this.edit !== 'none' && (focused || this.timer !== null);
    if (!editing && !slider?.matches(':active') && (changed || this.edit === 'submitted')) {
      this.reset();
    }
    syncConfirmedSlider(this.config, this.savedDisplay);
    this.syncSteps();
  }
}

// Shared lag-limit stepper binding for Outgoing and Incoming (G15, G27).
function bindConfirmedLagLimit(select, intent, getSettings, postConfirmedSetting) {
  const stepButtons = Array.from(document.querySelectorAll('[data-lag-target="' + select.id + '"]'));

  function syncButtons() {
    const idx = select.selectedIndex;
    const count = select.options.length;
    for (const button of stepButtons) {
      const dir = Number(button.dataset.stepDir);
      button.disabled = select.disabled || count === 0 || (dir < 0 ? idx <= 0 : idx >= count - 1);
    }
  }

  function submit(proposed) {
    const current = getSettings();
    if (!current) {
      return;
    }
    const confirmed = lagLimitValue(current.lagLimitMilliseconds);
    select.value = confirmed;
    syncButtons();
    if (proposed !== confirmed) {
      postConfirmedSetting(intent, { value: String(proposed) });
    }
  }

  select.addEventListener('change', () => submit(select.value));
  for (const button of stepButtons) {
    button.addEventListener('click', () => {
      const nextIndex = select.selectedIndex + Number(button.dataset.stepDir);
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
