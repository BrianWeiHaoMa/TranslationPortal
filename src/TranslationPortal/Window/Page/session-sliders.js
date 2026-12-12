'use strict';

// Session's four volume sliders: preview fill, readout and aria-valuetext while moved, save once on release, and
// keep own-voice amber marks on the host-confirmed value alone (G7, G13, G26, G28, State: Settings).

// A Session volume read-out holds its width: one decimal at most, a nonzero value never shown as nothing
// (G26, G28); the exact percentage goes in its title and the slider's value text.
function sessionPercentWords(percent) {
  const shown = Number(percent.toFixed(1));
  return percent > 0 && shown === 0 ? '<0.1%' : shown + '%';
}

function bindSessionVolume(slider, valueLabel, intent, postConfirmedSetting, pendingSettingValue, { zeroWord = null, ownVoice = false } = {}) {
  let confirmed = null;
  let previewing = false;
  let pointerDragging = false;
  function format(percent) {
    if (zeroWord !== null && percent === 0) {
      return [zeroWord, zeroWord];
    }
    return [percent + '%', sessionPercentWords(percent)];
  }
  function render(percent) {
    setSliderFill(slider, percent);
    const [exact, shown] = format(percent);
    slider.setAttribute('aria-valuetext', exact);
    valueLabel.title = exact;
    valueLabel.textContent = shown;
  }
  function restore() {
    previewing = false;
    if (confirmed !== null) {
      slider.value = String(confirmed);
      render(confirmed);
    }
  }
  function submit() {
    const proposed = Math.round(slider.valueAsNumber);
    const pending = pendingSettingValue(intent);
    const latest = pending === undefined ? confirmed : inUnits(Number(pending), 2);
    if (latest !== null && Number.isFinite(proposed) && proposed !== latest) {
      postConfirmedSetting(intent, { value: String(inUnits(proposed, -2)) });
    }
  }
  slider.addEventListener('pointerdown', () => {
    pointerDragging = true;
  });
  slider.addEventListener('input', () => {
    previewing = true;
    render(Math.round(slider.valueAsNumber));
  });
  slider.addEventListener('change', () => {
    // Losing focus mid-drag fires change before blur in Chromium; only a release or keyboard step commits.
    if (!pointerDragging) {
      submit();
    }
    restore();
  });
  bindPendingVolumeKeys(slider, pendingSettingValue, intent);
  slider.addEventListener('pointerup', () => {
    pointerDragging = false;
    // Edge omits change when a drag ends at its starting value, even if another save arrived mid-drag.
    if (previewing) submit();
    requestAnimationFrame(() => {
      if (!slider.matches(':active')) {
        restore();
      }
    });
  });
  slider.addEventListener('blur', () => {
    pointerDragging = false;
    restore();
  });
  slider.addEventListener('pointercancel', () => {
    pointerDragging = false;
    restore();
  });
  return (volume, minimum) => {
    confirmed = inUnits(volume, 2);
    if (minimum !== undefined) {
      slider.min = String(inUnits(minimum, 2));
    }
    slider.disabled = false;
    if (ownVoice) {
      const audible = confirmed > 0;
      slider.classList.toggle('is-amber', audible);
      valueLabel.classList.toggle('is-own-voice', audible);
    }
    if (!previewing && !slider.matches(':active')) {
      restore();
    }
  };
}
