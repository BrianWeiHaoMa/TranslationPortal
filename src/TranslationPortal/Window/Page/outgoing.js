'use strict';

// Shift by decimal places so a value like 7% reads back as 7 instead of 7.000000000000001.
function inUnits(value, places) {
  const [coefficient, power = '0'] = String(value).split('e');
  return Number(coefficient + 'e' + (Number(power) + places));
}

function lagLimitValue(milliseconds) {
  return milliseconds === null ? 'none' : String(milliseconds);
}

function syncNumericVisual(state, value, fromDrag) {
  const { input, slider, sliderWrap, stateLabel, zeroWord, ownVoice, stepButtons, editing } = state;
  if (slider) {
    const span = state.maxVal - state.minVal;
    const ratio = span > 0 ? ((Number.isFinite(value) ? value : state.minVal) - state.minVal) / span : 0;
    const clamped = Math.min(100, Math.max(0, ratio * 100));
    slider.style.setProperty('--v', clamped + '%');
    if (!fromDrag && !slider.matches(':active')) {
      slider.value = String(value);
    }
    if (fromDrag && !editing.has(input)) {
      input.value = String(value);
    }
  }
  if (sliderWrap && ownVoice) {
    sliderWrap.classList.toggle('is-active', value > 0);
  }
  // Only claim the call hears the user once SettingsStore confirmed a non-zero volume.
  if (stateLabel && !fromDrag) {
    if (ownVoice) {
      stateLabel.textContent = value > 0 ? '· Call also hears you' : '· ' + zeroWord;
      stateLabel.classList.toggle('is-own-voice', value > 0);
    } else {
      stateLabel.textContent = value === 0 ? '· ' + zeroWord : '';
    }
  }
  for (const button of stepButtons) {
    const dir = Number(button.dataset.stepDir);
    button.disabled = dir < 0 ? value <= state.minVal : value >= state.maxVal;
  }
}

function bindStepButtons(state) {
  const { input, key, intent, units, stepDelta, stepButtons, getSettings, editing, postConfirmedSetting } = state;
  for (const button of stepButtons) {
    // Prevent blurring a focused numeric input before the step click runs so blur + click never fires two saves.
    button.addEventListener('mousedown', (event) => event.preventDefault());
    button.addEventListener('click', () => {
      const current = getSettings();
      if (!current) {
        return;
      }
      const confirmed = inUnits(current[key], units);
      const base = editing.has(input) && Number.isFinite(input.valueAsNumber) ? input.valueAsNumber : confirmed;
      editing.delete(input);
      const dir = Number(button.dataset.stepDir);
      const stepped = Math.min(state.maxVal, Math.max(state.minVal, Math.round((base + dir * stepDelta) * 1000) / 1000));
      input.value = String(confirmed);
      syncNumericVisual(state, confirmed, false);
      if (stepped !== confirmed) {
        postConfirmedSetting(intent, { value: String(inUnits(stepped, -units)) });
      }
    });
  }
}

function bindRangeSlider(state) {
  const { input, key, intent, units, slider, getSettings, editing, postConfirmedSetting } = state;
  slider.addEventListener('input', () => {
    if (Number.isFinite(slider.valueAsNumber)) {
      syncNumericVisual(state, Math.round(slider.valueAsNumber), true);
    }
  });
  slider.addEventListener('change', () => {
    const current = getSettings();
    if (!current) {
      return;
    }
    const confirmed = inUnits(current[key], units);
    const proposed = Math.round(slider.valueAsNumber);
    editing.delete(input);
    input.value = String(confirmed);
    syncNumericVisual(state, confirmed, false);
    if (Number.isFinite(proposed) && proposed !== confirmed) {
      postConfirmedSetting(intent, { value: String(inUnits(proposed, -units)) });
    }
  });
}

// Shared stepper/slider numeric field binding used by both Outgoing and Incoming settings views.
// Protects uncommitted focused edits from intervening view updates, avoids duplicate blur+step saves,
// and rolls back both native and visual state until SettingsStore confirms via view (State: Settings).
function bindConfirmedNumericField(config) {
  const { input, key, intent, units, minKey, maxKey, slider, getSettings, editing, postConfirmedSetting } = config;
  const state = {
    ...config,
    stepButtons: Array.from(document.querySelectorAll('[data-step-target="' + input.id + '"]')),
    minVal: input.min !== '' ? Number(input.min) : 0,
    maxVal: input.max !== '' ? Number(input.max) : 100,
  };

  function commit() {
    if (!editing.delete(input)) {
      return;
    }
    const current = getSettings();
    if (!current) {
      return;
    }
    const confirmed = inUnits(current[key], units);
    // The browser checks the displayed units before scaling could round an invalid value into range.
    const proposed = input.validity.valid ? inUnits(input.valueAsNumber, -units) : NaN;
    input.value = String(confirmed);
    syncNumericVisual(state, confirmed, false);
    postConfirmedSetting(intent, { value: String(proposed) });
  }

  input.addEventListener('input', () => editing.add(input));
  input.addEventListener('change', () => {
    // An accessibility value action can commit without moving focus to the number field.
    if (document.activeElement !== input) {
      commit();
    }
  });
  input.addEventListener('blur', commit);
  input.addEventListener('keydown', (event) => {
    if (event.key === 'Enter') {
      event.preventDefault();
      commit();
    }
  });

  bindStepButtons(state);
  if (slider) {
    bindRangeSlider(state);
  }

  return {
    show(next, prev) {
      if (!prev) {
        if (minKey) {
          state.minVal = inUnits(next[minKey], units);
          input.min = String(state.minVal);
          if (slider) {
            slider.min = String(state.minVal);
          }
        }
        if (maxKey) {
          state.maxVal = inUnits(next[maxKey], units);
          input.max = String(state.maxVal);
          if (slider) {
            slider.max = String(state.maxVal);
          }
        }
        input.disabled = false;
        if (slider) {
          slider.disabled = false;
        }
      }
      const confirmed = inUnits(next[key], units);
      const dragging = Boolean(slider && slider.matches(':active'));
      // Keep uncommitted numeric edits and live slider drags intact if an intervening view arrives.
      if ((!prev || next[key] !== prev[key]) && !editing.has(input) && !dragging) {
        input.value = String(confirmed);
      }
      if (!editing.has(input) && !dragging) {
        syncNumericVisual(state, confirmed, false);
      }
    },
  };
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

function makeOutgoingSettingsView(postConfirmedSetting) {
  const captureButtons = Array.from(document.querySelectorAll('#outgoing-capture-style [data-capture-style]'));
  const pttKeyWrap = document.getElementById('outgoing-ptt-key-wrap');
  const ownVoicePttWrap = document.getElementById('outgoing-own-voice-ptt-wrap');
  const editing = new Set();
  let settings = null;
  const getSettings = () => settings;

  const numericControls = [
    { input: document.getElementById('open-mic-pause'), key: 'pauseMilliseconds', intent: 'set-open-mic-pause', units: -3, minKey: 'minPauseMilliseconds', maxKey: 'maxPauseMilliseconds', stepDelta: 0.1 },
    { input: document.getElementById('open-mic-maximum'), key: 'maximumMilliseconds', intent: 'set-open-mic-maximum', units: -3, minKey: 'minMaximumMilliseconds', maxKey: 'maxMaximumMilliseconds', stepDelta: 1 },
    { input: document.getElementById('outgoing-voice-volume'), key: 'voiceVolume', intent: 'set-outgoing-voice-volume', units: 2, minKey: 'minVoiceVolume', slider: document.getElementById('slider-outgoing-voice-volume'), sliderWrap: document.getElementById('outgoing-voice-slider-wrap') },
    { input: document.getElementById('outgoing-original-volume'), key: 'originalVolume', intent: 'set-outgoing-original-volume', units: 2, slider: document.getElementById('slider-outgoing-original-volume'), sliderWrap: document.getElementById('outgoing-original-slider-wrap'), stateLabel: document.getElementById('outgoing-original-state'), zeroWord: 'Silent', ownVoice: true },
    { input: document.getElementById('monitor-volume'), key: 'monitorVolume', intent: 'set-monitor-volume', units: 2, slider: document.getElementById('slider-monitor-volume'), sliderWrap: document.getElementById('monitor-slider-wrap'), stateLabel: document.getElementById('monitor-volume-state'), zeroWord: 'Off' },
  ].map((config) => bindConfirmedNumericField({ ...config, getSettings, editing, postConfirmedSetting }));

  const lagControl = bindConfirmedLagLimit(
    document.getElementById('outgoing-lag-limit'),
    'set-outgoing-lag-limit',
    getSettings,
    postConfirmedSetting);

  function renderCaptureStyle(value) {
    for (const button of captureButtons) {
      const selected = button.dataset.captureStyle === value;
      button.disabled = false;
      button.classList.toggle('is-selected', selected);
      button.setAttribute('aria-checked', String(selected));
      button.tabIndex = selected ? 0 : -1;
    }
  }

  function requestCaptureStyle(requested) {
    if (!settings || requested === settings.captureStyle) {
      return;
    }
    renderCaptureStyle(settings.captureStyle);
    postConfirmedSetting('set-outgoing-capture-style', { value: requested });
  }

  for (let i = 0; i < captureButtons.length; i++) {
    const button = captureButtons[i];
    button.addEventListener('click', () => requestCaptureStyle(button.dataset.captureStyle));
    button.addEventListener('keydown', (event) => {
      if (event.key === 'ArrowLeft' || event.key === 'ArrowUp' || event.key === 'ArrowRight' || event.key === 'ArrowDown') {
        event.preventDefault();
        const next = captureButtons[(i + 1) % captureButtons.length];
        next.focus();
        requestCaptureStyle(next.dataset.captureStyle);
      }
    });
  }

  function setHotkeyLabel(container, words) {
    if (!container) {
      return;
    }
    if (!words) {
      container.textContent = 'your push-to-talk key';
      return;
    }
    const kbd = document.createElement('kbd');
    kbd.className = 'kbd';
    kbd.textContent = words;
    container.replaceChildren(kbd);
  }

  return {
    show(view) {
      const next = view.outgoingSettings;
      if (!next) {
        return;
      }
      if (!settings || next.captureStyle !== settings.captureStyle) {
        renderCaptureStyle(next.captureStyle);
      }
      lagControl.show(next, settings);
      for (const control of numericControls) {
        control.show(next, settings);
      }
      settings = next;
    },
    showHotkeys(message) {
      const ptt = (message.rows || []).find((row) => row.hotkey === 'push-to-talk');
      const words = ptt && ptt.words ? ptt.words : '';
      setHotkeyLabel(pttKeyWrap, words);
      setHotkeyLabel(ownVoicePttWrap, words);
    },
    answer() {
      return false;
    },
  };
}
