'use strict';

// Session view side cards (Outgoing, Incoming, Recent conversation) and empty-state prompt
// (G6–G15, G24–G28, G33, R2, State: Settings).
function captureStyleName(style) {
  return style === 'open-mic' ? 'Open mic' : 'Push-to-talk';
}

function makeSessionView(postConfirmedSetting, makeEl) {
  const emptyHint = document.getElementById('transcript-empty-hint');
  const emptyTitle = document.getElementById('transcript-empty-title');
  const readiness = document.getElementById('session-readiness');
  function readinessRow(id, label) {
    const row = makeEl('li');
    const words = makeEl('div');
    const state = makeEl('span');
    const button = makeEl('button', 'btn btn-small');
    button.id = 'setup-' + id;
    button.type = 'button';
    state.id = button.id + '-state';
    button.setAttribute('aria-describedby', state.id);
    button.addEventListener('click', () => openMessageView(button.dataset.destination));
    words.append(makeEl('strong', null, label), state);
    row.append(words, button);
    readiness.append(row);
    return (ready, detail, lack) => {
      const [view, name] = fixingView(lack);
      state.textContent = detail;
      row.classList.toggle('is-ready', ready);
      button.textContent = name;
      button.dataset.destination = view;
      button.setAttribute('aria-label', 'Open ' + name + ' · ' + label);
    };
  }
  const cableRow = readinessRow('virtual-microphone', 'Virtual microphone');
  const devicesRow = readinessRow('devices', 'Microphone & headphones');
  const engineRow = readinessRow('engine', 'Engine');
  const profileRow = readinessRow('profile', 'Profile');

  // Outgoing card
  const outSpeak = document.getElementById('session-outgoing-speak');
  const outSpeakIcon = document.getElementById('session-outgoing-speak-icon');
  const outSpeakTitle = document.getElementById('session-outgoing-speak-title');
  const outSpeakSub = document.getElementById('capture-style-status');
  const captureButtons = Array.from(document.querySelectorAll('[data-session-capture-style]'));
  const ownVoiceSlider = document.getElementById('session-original-volume');
  const ownVoiceValue = document.getElementById('session-original-volume-value');
  const monitorSlider = document.getElementById('session-monitor-volume');
  const monitorValue = document.getElementById('session-monitor-volume-value');
  const outKeys = document.getElementById('session-outgoing-keys');
  const micFoot = document.getElementById('session-microphone-foot');
  const micName = document.getElementById('microphone-name');

  // Incoming card
  const inSpeak = document.getElementById('session-incoming-speak');
  const inSpeakIcon = document.getElementById('session-incoming-speak-icon');
  const summaryCallApp = document.getElementById('incoming-summary-call-app');
  const summaryStatus = document.getElementById('incoming-summary-status');
  const listeningSwitch = document.getElementById('session-listening');
  const inKeys = document.getElementById('session-incoming-keys');
  const headphonesFoot = document.getElementById('session-headphones-foot');
  const headphonesName = document.getElementById('session-headphones-name');

  // Recent conversation card
  const recentLimit = document.getElementById('recent-conversation-limit');
  const recentOf = document.getElementById('recent-conversation-of');

  let confirmedOutgoing = null;
  let confirmedListening = false;
  let lastView = null;
  const hotkeyWords = new Map();

  function renderSlider(slider, valueLabel, volume, zeroWord, ownVoice) {
    const percent = inUnits(volume, 2);
    // Keep the user's live pointer drag intact if a view update arrives mid-gesture.
    if (!slider.matches(':active')) {
      slider.value = String(percent);
    }
    slider.style.setProperty('--v', percent + '%');
    valueLabel.textContent = percent === 0 ? zeroWord : percent + '%';
    if (ownVoice) {
      valueLabel.classList.toggle('is-own-voice', percent > 0);
    }
  }

  function buildKeyChip(words, label) {
    const wrap = document.createElement('span');
    const kbd = document.createElement('span');
    kbd.className = 'kbd';
    kbd.textContent = words;
    wrap.append(kbd, label);
    return wrap;
  }

  function renderReadiness(view) {
    const cable = view.virtualMicrophone;
    const devicesReady = view.microphone.present && view.headphones.present;
    const languageMismatch = view.outgoing.translatingLacks.includes('engine-language');
    const engineReady = view.engine.ready && !languageMismatch;
    const profile = view.profiles.items.find(item => item.id === view.profiles.selectedId);
    readiness.hidden = view.headphoneTest.active || view.outgoing.mode === 'translating'
      || Boolean(cable.present && devicesReady && engineReady && profile);
    emptyTitle.textContent = readiness.hidden ? 'Nothing said yet this run' : 'Set up your session';
    if (readiness.hidden) {
      return;
    }
    cableRow(cable.present, cable.present ? 'Ready' : cable.remedy, 'virtual-microphone');
    const missingDevices = [];
    for (const [label, device] of [['Microphone', view.microphone], ['Headphones', view.headphones]]) {
      if (!device.present) {
        missingDevices.push(label + (device.name ? ': ' + device.name + ' is not connected' : ' not chosen'));
      }
    }
    devicesRow(devicesReady, devicesReady ? 'Ready' : missingDevices.join(' · '), 'microphone');
    const fixLanguages = view.engine.ready && languageMismatch;
    const engineState = view.engine.ready ? 'Ready' : (view.engine.unreadyReason ?? 'Not ready');
    engineRow(engineReady, fixLanguages ? 'Profile language not supported' : engineState,
      fixLanguages ? 'engine-language' : 'engine-not-ready');
    const profilePrompt = view.profiles.items.length ? 'Choose a profile' : 'Create a profile';
    profileRow(Boolean(profile), profile ? 'Ready · ' + profile.name : profilePrompt, 'profile');
  }

  function renderEmptyHint(view) {
    emptyHint.hidden = !readiness.hidden || view.headphoneTest.active || Boolean(view.outgoing.speechDetectionFailure);
    const passKey = hotkeyWords.get('pass-through') || 'your pass-through key';
    const pttKey = hotkeyWords.get('push-to-talk') || 'your push-to-talk key';
    const translating = view?.outgoing.mode === 'translating';
    const settings = view?.outgoingSettings;
    const style = translating ? settings?.effectiveCaptureStyle : settings?.captureStyle;
    const speech = style === 'open-mic' ? 'Speak and pause.' : 'Hold ' + pttKey + ' and speak.';
    emptyHint.textContent = translating
      ? speech
      : 'Press ' + passKey + ' in any program to start translating. ' + speech;
  }

  function renderHotkeys() {
    outKeys.replaceChildren();
    const outRows = [
      ['pass-through', 'pass-through'],
      ['off', 'off'],
      ['cancel', 'cancel'],
    ];
    for (const [key, label] of outRows) {
      const words = hotkeyWords.get(key);
      if (words) {
        outKeys.append(buildKeyChip(words, label));
      }
    }
    outKeys.hidden = outKeys.childElementCount === 0;

    inKeys.replaceChildren();
    const inWords = hotkeyWords.get('incoming');
    if (inWords) {
      inKeys.append(buildKeyChip(inWords, 'incoming on / off'));
    }
    inKeys.hidden = inKeys.childElementCount === 0;
  }

  function renderOutgoingSpeak(view) {
    const outgoing = view.outgoing;
    const settings = view.outgoingSettings;
    const mode = outgoing.mode;
    const capturing = Boolean(view.microphoneMeter && view.microphoneMeter.capturing);
    const testActive = Boolean(view.headphoneTest && view.headphoneTest.active);
    const pttKey = hotkeyWords.get('push-to-talk');
    const micMissing = outgoing.passThroughLacks.includes('microphone');

    const switching = mode === 'translating' && settings && settings.effectiveCaptureStyle !== settings.captureStyle;
    outSpeak.className = 'speak';
    if (capturing) {
      outSpeak.classList.add('is-capturing');
      outSpeakIcon.className = 'icon i-mic';
      outSpeakTitle.textContent = 'Capturing';
      const capturePrompt = settings?.effectiveCaptureStyle === 'open-mic'
        ? 'Listening for a pause'
        : pttKey ? 'Release ' + pttKey + ' to end' : 'Release push-to-talk to end';
      outSpeakSub.textContent = switching
        ? captureStyleName(settings.effectiveCaptureStyle) + ' is finishing. '
          + captureStyleName(settings.captureStyle) + ' is next. ' + capturePrompt
        : capturePrompt;
    } else if (mode === 'translating') {
      outSpeak.classList.add('is-live');
      if (switching) {
        outSpeakIcon.className = 'icon i-translate';
        outSpeakTitle.textContent = captureStyleName(settings.effectiveCaptureStyle) + ' is finishing';
        outSpeakSub.textContent = captureStyleName(settings.captureStyle) + ' is next';
      } else if (settings?.effectiveCaptureStyle === 'open-mic') {
        outSpeakIcon.className = 'icon i-mic';
        outSpeakTitle.textContent = outgoing.speechDetectionFailure ? 'Open mic paused' : 'Speak anytime';
        outSpeakSub.textContent = outgoing.carriesOwnVoice
          ? 'Open mic · the call also hears your own voice'
          : 'Open mic · the call hears only the translation';
      } else {
        outSpeakIcon.className = 'icon i-keyboard';
        outSpeakTitle.textContent = pttKey ? 'Hold ' + pttKey + ' to speak' : 'Hold push-to-talk to speak';
        outSpeakSub.textContent = outgoing.carriesOwnVoice
          ? 'The call also hears your own voice while you hold it'
          : 'The call hears only the translation';
      }
    } else if (mode === 'pass-through') {
      outSpeak.classList.add('is-pass');
      outSpeakIcon.className = 'icon i-pass';
      outSpeakTitle.textContent = 'Pass-through';
      outSpeakSub.textContent = 'The call hears your own voice';
    } else if (testActive) {
      outSpeak.classList.add('is-live');
      outSpeakIcon.className = 'icon i-test';
      outSpeakTitle.textContent = 'Headphone test';
      outSpeakSub.textContent = 'Only you hear the test';
    } else {
      if (micMissing) {
        outSpeak.classList.add('is-missing');
      }
      outSpeakIcon.className = 'icon i-power';
      outSpeakTitle.textContent = 'Off';
      outSpeakSub.textContent = 'The call hears nothing';
    }
  }

  function renderIncomingCard(view) {
    const incoming = view.incoming;
    if (!incoming) {
      return;
    }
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
      summaryStatus.textContent = 'Listening · recognizing for recent conversation; call app sound plays unchanged.';
    } else if (incoming.listeningPending) {
      summaryStatus.textContent = 'Starting listening…';
    } else if (incoming.settings.listening) {
      summaryStatus.textContent = incoming.listeningBlocked
        ? 'Off · listening needs attention.'
        : 'Off · listening starts after your first direction switch.';
    } else {
      summaryStatus.textContent = 'Off · call app sound plays unchanged.';
    }

    inSpeak.className = 'speak';
    if (incoming.on || incoming.listeningActive) {
      inSpeak.classList.add('is-in');
      inSpeakIcon.className = 'icon ' + (incoming.on ? 'i-headphones' : 'i-ear');
    } else if (missing) {
      inSpeak.classList.add('is-missing');
      inSpeakIcon.className = 'icon i-alert';
    } else {
      inSpeakIcon.className = 'icon i-headphones';
    }

    confirmedListening = Boolean(incoming.settings.listening);
    listeningSwitch.checked = confirmedListening;
    listeningSwitch.disabled = false;

    const hp = view.headphones;
    const hpMissing = hp.name !== null && !hp.present;
    headphonesName.textContent = hp.name === null
      ? 'No headphones chosen'
      : hp.name + (hpMissing ? ' · not connected' : '');
    headphonesName.className = 'says' + (hpMissing ? ' is-missing' : '');
    headphonesFoot.classList.toggle('is-missing', hpMissing);
  }

  // Confirmed-setting bindings: never leave an unsaved value shown before SettingsStore confirms via view (State: Settings).
  for (const button of captureButtons) {
    button.addEventListener('click', () => {
      if (!confirmedOutgoing) {
        return;
      }
      const requested = button.dataset.sessionCaptureStyle;
      if (requested === confirmedOutgoing.captureStyle) {
        return;
      }
      postConfirmedSetting('set-outgoing-capture-style', { value: requested });
    });
  }

  ownVoiceSlider.addEventListener('change', () => {
    if (!confirmedOutgoing) {
      return;
    }
    const proposed = Math.round(ownVoiceSlider.valueAsNumber);
    ownVoiceSlider.value = String(inUnits(confirmedOutgoing.originalVolume, 2));
    renderSlider(ownVoiceSlider, ownVoiceValue, confirmedOutgoing.originalVolume, 'Silent', true);
    if (!Number.isFinite(proposed)) {
      return;
    }
    postConfirmedSetting('set-outgoing-original-volume', { value: String(inUnits(proposed, -2)) });
  });

  monitorSlider.addEventListener('change', () => {
    if (!confirmedOutgoing) {
      return;
    }
    const proposed = Math.round(monitorSlider.valueAsNumber);
    monitorSlider.value = String(inUnits(confirmedOutgoing.monitorVolume, 2));
    renderSlider(monitorSlider, monitorValue, confirmedOutgoing.monitorVolume, 'Off', false);
    if (!Number.isFinite(proposed)) {
      return;
    }
    postConfirmedSetting('set-monitor-volume', { value: String(inUnits(proposed, -2)) });
  });

  listeningSwitch.addEventListener('change', () => {
    const proposed = listeningSwitch.checked;
    listeningSwitch.checked = confirmedListening;
    postConfirmedSetting('set-listening', { value: String(proposed) });
  });

  function makeIcon(name) {
    const el = makeEl('i', 'icon ' + name);
    el.setAttribute('aria-hidden', 'true');
    return el;
  }

  function buildEntryRow(entry, copyText) {
    const id = 'entry-' + entry.number;
    const isOut = entry.direction === 'outgoing';
    const row = makeEl('li', 'entry ' + (isOut ? 'out' : 'in') + (entry.outcome ? '' : ' is-active'));
    row.id = id;
    row.dataset.number = String(entry.number);
    row.dataset.revision = String(entry.revision);
    const dir = makeEl('div', 'entry-dir');
    dir.append(makeIcon(isOut ? 'i-out' : 'i-in'), transcriptDirectionWords(entry));
    row.append(dir);

    const texts = makeEl('div', 'entry-texts');
    for (const [part, text] of [['recognized', entry.recognized], ['translated', entry.translated]]) {
      if (text !== null) {
        const line = makeEl('p', 'line ' + part, text);
        line.id = id + '-' + part;
        texts.append(line);
      }
    }
    if (entry.failure) {
      const causeName = makeEl('p', 'cause-name', transcriptCauseName(entry.failure));
      causeName.id = id + '-cause-name';
      const causeRow = makeEl('p', 'cause-row');
      const cause = makeEl('span', 'cause', entry.failure.sentence);
      cause.id = id + '-cause';
      causeRow.append(makeIcon('i-alert'), cause);
      texts.append(causeName, causeRow);
    }
    row.append(texts);

    const meta = makeEl('div', 'entry-meta');
    if (entry.isTest) {
      const test = makeEl('span', 'test-marker', 'Test');
      test.id = id + '-test';
      meta.append(test);
    }
    const outcomeKind = entry.outcome || 'pending';
    const outcome = makeEl('span', 'outcome ' + outcomeKind);
    const outcomeIcon = outcomeKind === 'voiced' ? 'i-check'
      : outcomeKind === 'heard' ? 'i-ear'
      : (outcomeKind === 'cut-short' || outcomeKind === 'failed') ? 'i-alert'
      : null;
    if (outcomeIcon) {
      outcome.append(makeIcon(outcomeIcon));
    }
    const outcomeText = makeEl('span', null, transcriptProgressWords(entry));
    outcomeText.id = id + '-outcome';
    outcome.append(outcomeText);
    meta.append(outcome);
    if (entry.delayMilliseconds !== null) {
      const delay = makeEl('span', 'delay');
      const delayText = makeEl('span', null, transcriptDelayWords(entry));
      delayText.id = id + '-delay';
      delay.append(makeIcon('i-clock'), delayText);
      meta.append(delay);
    }
    const copy = makeEl('button', 'btn btn-small btn-ghost entry-copy');
    copy.type = 'button';
    copy.id = id + '-copy';
    copy.setAttribute('aria-label', 'Copy this entry');
    copy.append(makeIcon('i-copy'), 'Copy');
    copy.addEventListener('click', () => copyText(transcriptEntryText(entry), 'Entry copied.'));
    meta.append(copy);
    row.append(meta);
    return row;
  }

  return {
    buildEntryRow,
    show(view) {
      lastView = view;
      const outgoing = view.outgoing;
      const settings = view.outgoingSettings;
      renderOutgoingSpeak(view);
      renderReadiness(view);
      renderEmptyHint(view);

      if (settings) {
        confirmedOutgoing = settings;
        for (const button of captureButtons) {
          button.disabled = false;
          button.setAttribute('aria-pressed', String(button.dataset.sessionCaptureStyle === settings.captureStyle));
        }
        ownVoiceSlider.disabled = false;
        renderSlider(ownVoiceSlider, ownVoiceValue, settings.originalVolume, 'Silent', true);
        monitorSlider.disabled = false;
        renderSlider(monitorSlider, monitorValue, settings.monitorVolume, 'Off', false);
      }

      const microphone = view.microphone.name;
      const microphoneMissing = outgoing.passThroughLacks.includes('microphone');
      micName.textContent = microphone === null ? 'No microphone is chosen.' : microphone + (microphoneMissing ? ' · not connected' : '');
      micName.className = 'says' + (microphoneMissing ? ' is-missing' : '');
      micFoot.classList.toggle('is-missing', microphoneMissing);

      renderIncomingCard(view);

      if (view.recentConversation) {
        const len = view.recentConversation.length;
        recentLimit.textContent = String(len);
        recentOf.textContent = len === 0
          ? 'utterances · recent conversation is off'
          : 'utterances max, given to the engine';
      }
    },
    showHotkeys(message) {
      hotkeyWords.clear();
      if (message && Array.isArray(message.rows)) {
        for (const row of message.rows) {
          if (row.words) {
            hotkeyWords.set(row.hotkey, row.words);
          }
        }
      }
      renderHotkeys();
      if (lastView) {
        renderOutgoingSpeak(lastView);
        renderEmptyHint(lastView);
      }
    },
  };
}
