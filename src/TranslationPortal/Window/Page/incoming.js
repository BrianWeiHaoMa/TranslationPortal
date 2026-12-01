'use strict';

// The Incoming header switch, Listening indicator, Session summary, setback banners, and Incoming settings view
// (G13, G14, G15, G21, G25, G31, P2).

function incomingInUnits(value, places) {
  const [coefficient, power = '0'] = String(value).split('e');
  return Number(coefficient + 'e' + (Number(power) + places));
}

function incomingLagLimitValue(milliseconds) {
  return milliseconds === null ? 'none' : String(milliseconds);
}

function incomingCallAppOptions(choices) {
  const counts = new Map();
  for (const choice of choices) {
    counts.set(choice.name, (counts.get(choice.name) || 0) + 1);
  }
  return choices.map(({ path, name }) => {
    const label = counts.get(name) > 1 ? name + ' (' + path + ')' : name;
    return new Option(label, path);
  });
}

function renderIncomingHeader(incoming, incomingNow, listeningIndicator, switchButtons) {
  const mode = incoming.on ? 'on' : 'off';
  for (const button of switchButtons) {
    button.disabled = false;
    button.setAttribute('aria-pressed', String(button.dataset.incoming === mode));
  }
  listeningIndicator.hidden = !incoming.listeningActive;

  const appName = incoming.callApp.name;
  let missing = false;
  if (incoming.on) {
    incomingNow.textContent = '· you hear ' + (appName ?? 'the call app') + ' and the translation';
  } else if (incoming.pending) {
    incomingNow.textContent = '· starting…';
  } else if (incoming.listeningActive) {
    incomingNow.textContent = appName ? '· ' + appName + ' unchanged' : '· listening';
  } else if (appName && incoming.callApp.state === 'not-running') {
    incomingNow.textContent = '· ' + appName + ' not running';
    missing = true;
  } else if (appName && incoming.callApp.state === 'started-translation-portal') {
    incomingNow.textContent = '· ' + appName + ' started TranslationPortal';
    missing = true;
  } else {
    incomingNow.textContent = appName ? '· you hear ' + appName + ' unchanged' : '· off';
  }
  incomingNow.className = 'now'
    + (incoming.on || incoming.listeningActive ? ' is-incoming' : '')
    + (missing ? ' is-missing' : '');
}

function renderIncomingSummary(incoming, summaryCallApp, summaryStatus) {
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
  } else if (incoming.listeningActive) {
    summaryStatus.textContent = "Listening · recognizing for recent conversation; call app sound plays unchanged.";
  } else if (incoming.listeningPending) {
    summaryStatus.textContent = 'Starting listening…';
  } else if (incoming.settings.listening) {
    summaryStatus.textContent = incoming.listeningBlocked
      ? 'Off · listening needs attention.'
      : 'Off · listening starts after your first direction switch.';
  } else {
    summaryStatus.textContent = 'Off · call app sound plays unchanged.';
  }
}

function renderIncomingLagLimit(lagLimit, next) {
  const offered = ['none', ...next.lagLimitChoicesMilliseconds.map(String)];
  const current = incomingLagLimitValue(next.lagLimitMilliseconds);
  const values = offered.includes(current) ? offered : [...offered, current];
  if (Array.from(lagLimit.options, (option) => option.value).join() !== values.join()) {
    lagLimit.replaceChildren(...values.map((value) =>
      new Option(value === 'none' ? 'None' : Number(value) / 1000 + ' seconds', value)));
  }
  lagLimit.value = current;
  lagLimit.disabled = false;
}

function renderCallAppStatus(callApp, callAppStatus) {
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

function makeIncomingView(postIntent, showSetback) {
  const incomingNow = document.getElementById('incoming-now');
  const listeningIndicator = document.getElementById('listening-indicator');
  const switchButtons = Array.from(document.querySelectorAll('.incoming-mode [data-incoming]'));
  const refusal = document.getElementById('incoming-refusal');
  const listeningMissing = document.getElementById('listening-missing');
  const detectionFailure = document.getElementById('incoming-speech-detection-failure');
  const summaryCallApp = document.getElementById('incoming-summary-call-app');
  const summaryStatus = document.getElementById('incoming-summary-status');
  const callAppSelect = document.getElementById('call-app-choice');
  const callAppStatus = document.getElementById('call-app-status');
  const lagLimit = document.getElementById('incoming-lag-limit');
  const listening = document.getElementById('listening');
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
      callAppSelect.replaceChildren(empty, ...incomingCallAppOptions(callApp.options));
      renderedCallAppOptions = listing;
    }
    callAppSelect.value = selectedCallAppPath;
    callAppSelect.disabled = choosingCallApp !== null || !hasCallAppOptions;
    renderCallAppStatus(callApp, callAppStatus);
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

  lagLimit.addEventListener('change', () =>
    saveSetting(lagLimit, lagLimit.value, incomingLagLimitValue(settings.lagLimitMilliseconds)));
  listening.addEventListener('change', () => {
    const proposed = listening.checked;
    listening.checked = settings.listening;
    pendingSaves.add(postIntent('set-listening', { value: String(proposed) }));
  });

  for (const { input, key, units } of fields) {
    function commit() {
      if (editing.delete(input)) {
        const proposed = input.validity.valid ? incomingInUnits(input.valueAsNumber, -units) : NaN;
        saveSetting(input, proposed, incomingInUnits(settings[key], units));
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
      renderIncomingHeader(incoming, incomingNow, listeningIndicator, switchButtons);
      showSetback(refusal, incoming.setback);
      showSetback(listeningMissing, incoming.listeningBlocked);
      detectionFailure.hidden = !incoming.speechDetectionFailure;
      detectionFailure.textContent = incoming.speechDetectionFailure
        ? incoming.speechDetectionFailure + (incoming.on ? ' Turn Incoming off and on again to retry capture.' : ' Toggle Listening off and on again to retry capture.')
        : '';

      renderIncomingSummary(incoming, summaryCallApp, summaryStatus);
      showCallApp(incoming.callApp);

      const next = incoming.settings;
      if (!settings || next.lagLimitMilliseconds !== settings.lagLimitMilliseconds) {
        renderIncomingLagLimit(lagLimit, next);
      }
      listening.checked = Boolean(next.listening);
      listening.disabled = false;
      for (const { input, key, units, min, max } of fields) {
        if (!settings) {
          if (min) {
            input.min = incomingInUnits(next[min], units);
          }
          if (max) {
            input.max = incomingInUnits(next[max], units);
          }
          input.disabled = false;
        }
        if ((!settings || next[key] !== settings[key]) && !editing.has(input)) {
          input.value = incomingInUnits(next[key], units);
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
      return !refusal.hidden || !listeningMissing.hidden || !detectionFailure.hidden;
    },
  };
}
