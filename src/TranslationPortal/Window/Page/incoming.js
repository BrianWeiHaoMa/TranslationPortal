'use strict';

// The Incoming header switch, Listening indicator, setback banners, and Incoming settings view
// (G13, G14, G15, G21, G25, G31, P2). Session's Incoming card lives in session.js.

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
    incomingNow.textContent = '· translating · ' + (appName ?? 'the call app');
  } else if (incoming.pending) {
    incomingNow.textContent = '· starting…';
  } else if (incoming.listeningActive) {
    incomingNow.textContent = appName ? '· ' + appName + ' unchanged' : '· listening';
  } else if (appName && incoming.callApp.state === 'not-running') {
    incomingNow.textContent = '· not running · ' + appName;
    missing = true;
  } else if (appName && incoming.callApp.state === 'started-translation-portal') {
    incomingNow.textContent = '· blocked · ' + appName + ' started TranslationPortal';
    missing = true;
  } else {
    incomingNow.textContent = appName ? '· off · ' + appName : '· off';
  }
  incomingNow.title = incomingNow.textContent;
  incomingNow.className = 'now'
    + (incoming.on || incoming.listeningActive ? ' is-incoming' : '')
    + (missing ? ' is-missing' : '');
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

function makeIncomingView(postIntent, postConfirmedSetting, showSetback) {
  const incomingNow = document.getElementById('incoming-now');
  const listeningIndicator = document.getElementById('listening-indicator');
  const switchButtons = Array.from(document.querySelectorAll('.incoming-mode [data-incoming]'));
  const refusal = document.getElementById('incoming-refusal');
  const listeningMissing = document.getElementById('listening-missing');
  const detectionFailure = document.getElementById('incoming-speech-detection-failure');
  const callAppSelect = document.getElementById('call-app-choice');
  const callAppStatus = document.getElementById('call-app-status');
  const listening = document.getElementById('listening');

  const modeIntents = new Set();
  const editing = new Set();
  let choosingCallApp = null;
  let selectedCallAppPath = '';
  let hasCallAppOptions = false;
  let renderedCallAppOptions = '';
  let settings = null;
  const getSettings = () => settings;

  const numericControls = [
    { input: document.getElementById('incoming-pause'), key: 'pauseMilliseconds', intent: 'set-incoming-pause', units: -3, minKey: 'minPauseMilliseconds', maxKey: 'maxPauseMilliseconds', stepDelta: 0.1 },
    { input: document.getElementById('incoming-maximum'), key: 'maximumMilliseconds', intent: 'set-incoming-maximum', units: -3, minKey: 'minMaximumMilliseconds', maxKey: 'maxMaximumMilliseconds', stepDelta: 1 },
    { input: document.getElementById('incoming-voice-volume'), key: 'voiceVolume', intent: 'set-incoming-voice-volume', units: 2, minKey: 'minVoiceVolume', slider: document.getElementById('slider-incoming-voice-volume'), sliderWrap: document.getElementById('incoming-voice-slider-wrap') },
  ].map((config) => bindConfirmedNumericField({ ...config, getSettings, editing, postConfirmedSetting }));

  const lagControl = bindConfirmedLagLimit(
    document.getElementById('incoming-lag-limit'),
    'set-incoming-lag-limit',
    getSettings,
    postConfirmedSetting);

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

  listening.addEventListener('change', () => {
    if (!settings) {
      return;
    }
    const proposed = listening.checked;
    listening.checked = Boolean(settings.listening);
    postConfirmedSetting('set-listening', { value: String(proposed) });
  });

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

      showCallApp(incoming.callApp);

      const next = incoming.settings;
      lagControl.show(next, settings);
      listening.checked = Boolean(next.listening);
      listening.disabled = false;
      for (const control of numericControls) {
        control.show(next, settings);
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
      return false;
    },
    hasVisibleSetback() {
      return !refusal.hidden || !listeningMissing.hidden || !detectionFailure.hidden;
    },
  };
}
