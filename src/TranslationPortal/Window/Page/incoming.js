'use strict';

// The Incoming header switch, Session summary, setback banner, and Incoming settings view (G13, G14, G15, G21, G31, P2).
function makeIncomingView(postIntent, showSetback) {
  const incomingNow = document.getElementById('incoming-now');
  const switchButtons = Array.from(document.querySelectorAll('.incoming-mode [data-incoming]'));
  const refusal = document.getElementById('incoming-refusal');
  const detectionFailure = document.getElementById('incoming-speech-detection-failure');
  const summaryCallApp = document.getElementById('incoming-summary-call-app');
  const summaryStatus = document.getElementById('incoming-summary-status');
  const callAppSelect = document.getElementById('call-app-choice');
  const callAppStatus = document.getElementById('call-app-status');
  const lagLimit = document.getElementById('incoming-lag-limit');
  const fields = [
    ['incoming-pause', 'pauseMilliseconds', -3, 'minPauseMilliseconds', 'maxPauseMilliseconds'],
    ['incoming-maximum', 'maximumMilliseconds', -3, 'minMaximumMilliseconds', 'maxMaximumMilliseconds'],
    ['incoming-voice-volume', 'voiceVolume', 2, 'minVoiceVolume'],
  ].map(([id, key, units, min, max]) => ({ input: document.getElementById(id), key, units, min, max }));

  const modeIntents = new Set();
  const pendingSaves = new Set();
  const editing = new Set();
  let choosingCallApp = null;
  let selectedCallAppPath = '';
  let hasCallAppOptions = false;
  let renderedCallAppOptions = '';
  let settings = null;

  function inUnits(value, places) {
    const [coefficient, power = '0'] = String(value).split('e');
    return Number(coefficient + 'e' + (Number(power) + places));
  }

  function lagLimitValue(milliseconds) {
    return milliseconds === null ? 'none' : String(milliseconds);
  }

  function callAppOptions(choices) {
    const counts = new Map();
    for (const choice of choices) {
      counts.set(choice.name, (counts.get(choice.name) || 0) + 1);
    }
    return choices.map(({ path, name }) => {
      const label = counts.get(name) > 1 ? name + ' (' + path + ')' : name;
      return new Option(label, path);
    });
  }

  function showCallApp(callApp) {
    // Only treat the running option as selected when Audio confirmed the saved identity is present (P2, G31).
    const matched = callApp.path === null || callApp.state !== 'present'
      ? null
      : callApp.options.find((option) => option.path.toLowerCase() === callApp.path.toLowerCase()) ?? null;
    selectedCallAppPath = matched ? matched.path : '';
    hasCallAppOptions = callApp.options.length > 0;
    const placeholder = callApp.name !== null && !selectedCallAppPath
      ? callApp.name
      : hasCallAppOptions ? 'Choose a running call app' : 'No running programs found';
    const listing = JSON.stringify([placeholder, callApp.options]);
    if (listing !== renderedCallAppOptions) {
      const empty = new Option(placeholder, '');
      empty.disabled = true;
      callAppSelect.replaceChildren(empty, ...callAppOptions(callApp.options));
      renderedCallAppOptions = listing;
    }
    callAppSelect.value = selectedCallAppPath;
    callAppSelect.disabled = choosingCallApp !== null || !hasCallAppOptions;

    let statusText = '';
    let missing = false;
    if (callApp.name === null) {
      statusText = 'No call app chosen. Start your call app and choose it here.';
    } else if (callApp.state === 'present') {
      statusText = 'Running';
    } else if (callApp.state === 'not-running') {
      statusText = 'Not running · start ' + callApp.name + ' or choose another running program.';
      missing = true;
    } else if (callApp.state === 'started-translation-portal') {
      statusText = 'Started TranslationPortal · start TranslationPortal outside ' + callApp.name + ', or choose another running program.';
      missing = true;
    }
    callAppStatus.textContent = statusText;
    callAppStatus.classList.toggle('is-missing', missing);
  }

  function showSummary(incoming) {
    const callApp = incoming.callApp;
    let missing = false;
    if (callApp.name === null) {
      summaryCallApp.textContent = 'No call app is chosen.';
    } else if (callApp.state === 'not-running') {
      summaryCallApp.textContent = callApp.name + ' · not running';
      missing = true;
    } else if (callApp.state === 'started-translation-portal') {
      summaryCallApp.textContent = callApp.name + ' · started TranslationPortal';
      missing = true;
    } else {
      summaryCallApp.textContent = callApp.name;
    }
    summaryCallApp.className = 'says' + (missing ? ' is-missing' : '');

    if (incoming.on) {
      summaryStatus.textContent = "Translating in your headphones beside the call app's unchanged sound.";
    } else if (incoming.pending) {
      summaryStatus.textContent = 'Starting incoming translation…';
    } else {
      summaryStatus.textContent = 'Off · call app sound plays unchanged.';
    }
  }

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

  function saveSetting(control, proposed, confirmed) {
    control.value = confirmed;
    pendingSaves.add(postIntent('set-' + control.id, { value: String(proposed) }));
  }

  for (const button of switchButtons) {
    button.addEventListener('click', () => {
      modeIntents.add(postIntent('incoming-mode', { mode: button.dataset.incoming }));
    });
  }

  callAppSelect.addEventListener('change', () => {
    const requested = callAppSelect.value;
    callAppSelect.value = selectedCallAppPath;
    if (requested && requested !== selectedCallAppPath && choosingCallApp === null) {
      choosingCallApp = postIntent('choose-call-app', { path: requested });
      callAppSelect.disabled = true;
    }
  });

  lagLimit.addEventListener('change', () => saveSetting(lagLimit, lagLimit.value, lagLimitValue(settings.lagLimitMilliseconds)));
  for (const { input, key, units } of fields) {
    function commit() {
      if (editing.delete(input)) {
        const proposed = input.validity.valid ? inUnits(input.valueAsNumber, -units) : NaN;
        saveSetting(input, proposed, inUnits(settings[key], units));
      }
    }

    input.addEventListener('input', () => editing.add(input));
    input.addEventListener('change', () => {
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
      const incoming = view.incoming;
      if (!incoming) {
        return;
      }
      const mode = incoming.on ? 'on' : 'off';
      for (const button of switchButtons) {
        button.disabled = false;
        button.setAttribute('aria-pressed', String(button.dataset.incoming === mode));
      }
      const appName = incoming.callApp.name;
      if (incoming.on) {
        incomingNow.textContent = '· you hear ' + (appName ?? 'the call app') + ' and the translation';
      } else if (incoming.pending) {
        incomingNow.textContent = '· starting…';
      } else if (appName && incoming.callApp.state === 'not-running') {
        incomingNow.textContent = '· ' + appName + ' not running';
      } else if (appName && incoming.callApp.state === 'started-translation-portal') {
        incomingNow.textContent = '· ' + appName + ' started TranslationPortal';
      } else {
        incomingNow.textContent = appName ? '· you hear ' + appName + ' unchanged' : '· off';
      }
      incomingNow.className = 'now' + (incoming.on ? ' is-incoming' : '');

      showSetback(refusal, incoming.setback);
      detectionFailure.hidden = !incoming.speechDetectionFailure;
      detectionFailure.textContent = incoming.speechDetectionFailure
        ? incoming.speechDetectionFailure + ' Turn Incoming off and on again to retry capture.'
        : '';

      showSummary(incoming);
      showCallApp(incoming.callApp);

      const next = incoming.settings;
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
        if ((!settings || next[key] !== settings[key]) && !editing.has(input)) {
          input.value = inUnits(next[key], units);
        }
      }
      settings = next;
    },
    modeAnswered(answer) {
      return modeIntents.delete(answer.id) && (answer.accepted || !refusal.hidden);
    },
    answer(answer) {
      if (choosingCallApp === answer.id) {
        choosingCallApp = null;
        callAppSelect.disabled = !hasCallAppOptions;
        return true;
      }
      return pendingSaves.delete(answer.id);
    },
    hasVisibleSetback() {
      return !refusal.hidden || !detectionFailure.hidden;
    },
  };
}
