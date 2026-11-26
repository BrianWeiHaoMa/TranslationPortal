'use strict';

function makeOutgoingSettingsView(postIntent) {
  const style = document.getElementById('outgoing-capture-style');
  const fields = [
    ['open-mic-pause', 'pauseMilliseconds', -3, 'minPauseMilliseconds', 'maxPauseMilliseconds'],
    ['open-mic-maximum', 'maximumMilliseconds', -3, 'minMaximumMilliseconds', 'maxMaximumMilliseconds'],
    ['outgoing-voice-volume', 'voiceVolume', 2, 'minVoiceVolume'],
    ['outgoing-original-volume', 'originalVolume', 2],
    ['monitor-volume', 'monitorVolume', 2],
  ].map(([id, key, units, min, max]) => ({ input: document.getElementById(id), key, units, min, max }));
  const lagLimit = document.getElementById('outgoing-lag-limit');
  const pending = new Set();
  const editing = new Set();
  let settings = null;

  // Shift by decimal places so a value like 7% reads back as 7 instead of 7.000000000000001.
  function inUnits(value, places) {
    const [coefficient, power = '0'] = String(value).split('e');
    return Number(coefficient + 'e' + (Number(power) + places));
  }

  // None is its own choice, never a number (G27).
  function lagLimitValue(milliseconds) {
    return milliseconds === null ? 'none' : String(milliseconds);
  }

  // A saved limit the list does not offer, such as one from an edited file, is still shown as it is.
  function showLagLimit(next) {
    const offered = ['none', ...next.lagLimitChoicesMilliseconds.map(String)];
    const current = lagLimitValue(next.lagLimitMilliseconds);
    const values = offered.includes(current) ? offered : [...offered, current];
    if (Array.from(lagLimit.options, (option) => option.value).join() !== values.join()) {
      lagLimit.replaceChildren(...values.map((value) =>
        new Option(value === 'none' ? 'None' : Number(value) / 1000 + ' seconds', value)));
    }
    lagLimit.value = current;
    lagLimit.disabled = false;
  }

  function save(control, proposed, confirmed) {
    // Show the last saved value until a view confirms the replacement. A refusal may come with no view.
    control.value = confirmed;
    pending.add(postIntent('set-' + control.id, { value: String(proposed) }));
  }

  style.addEventListener('change', () => save(style, style.value, settings.captureStyle));
  lagLimit.addEventListener('change', () => save(lagLimit, lagLimit.value, lagLimitValue(settings.lagLimitMilliseconds)));
  for (const { input, key, units } of fields) {
    function commit() {
      if (editing.delete(input)) {
        // The browser checks the displayed units before scaling could round an invalid value into range.
        const proposed = input.validity.valid ? inUnits(input.valueAsNumber, -units) : NaN;
        save(input, proposed, inUnits(settings[key], units));
      }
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
  }

  return {
    show(view) {
      const next = view.outgoingSettings;
      if (!next) {
        return;
      }
      if (!settings || next.captureStyle !== settings.captureStyle) {
        style.value = next.captureStyle;
        style.disabled = false;
      }
      if (!settings || next.lagLimitMilliseconds !== settings.lagLimitMilliseconds) {
        showLagLimit(next);
      }
      for (const { input, key, units, min, max } of fields) {
        if (!settings) {
          if (min) {
            input.min = inUnits(next[min], units);
          }
          if (max) {
            input.max = inUnits(next[max], units);
          }
          input.disabled = false;
        }
        // Confirmation of an earlier save can arrive while the user is editing the same number again.
        if ((!settings || next[key] !== settings[key]) && !editing.has(input)) {
          input.value = inUnits(next[key], units);
        }
      }
      settings = next;
    },
    answer(answer) {
      return pending.delete(answer.id);
    },
  };
}
