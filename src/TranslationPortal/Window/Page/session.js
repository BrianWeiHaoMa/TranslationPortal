'use strict';

// Session view side cards (Outgoing, Incoming, Conversation memory) and empty-state prompt
// (G6–G15, G24–G28, G33, R2, State: Settings).
function captureStyleName(style) {
  return style === 'open-mic' ? 'Open mic' : 'Push-to-talk';
}

// A Session volume read-out holds its width: one decimal at most, a nonzero value never shown as nothing
// (G26, G28); the exact percentage goes in its title and the slider's value text.
function sessionPercentWords(percent) {
  const shown = Number(percent.toFixed(1));
  return percent > 0 && shown === 0 ? '<0.1%' : shown + '%';
}

function makeSessionView(postConfirmedSetting, pendingSettingValue, makeEl, downloadModels, postIntent, languageCode, languageLabel) {
  const cards = makeSessionCards(postIntent, languageCode, languageLabel);
  const emptyHint = document.getElementById('transcript-empty-hint');
  const emptyTitle = document.getElementById('transcript-empty-title');
  const readiness = document.getElementById('session-readiness');
  function readinessRow(id, label) {
    const row = makeEl('li'); row.dataset.setupLine = id;
    const words = makeEl('div');
    const state = makeEl('span');
    const button = makeEl('button', 'btn btn-small');
    button.id = 'setup-' + id;
    button.type = 'button';
    state.id = button.id + '-state';
    button.setAttribute('aria-describedby', state.id);
    words.append(makeEl('strong', null, label), state);
    const engineRow = id === 'engine' ? makeEngineSetupRow(words, state, button) : null;
    // Both devices as Windows' defaults, saved as one change; offered only while neither is chosen.
    const defaultsButton = id === 'devices' ? makeEl('button', 'btn btn-small', 'Use Windows defaults') : null;
    if (defaultsButton) {
      defaultsButton.id = 'use-windows-default-devices';
      defaultsButton.type = 'button';
      defaultsButton.hidden = true;
      defaultsButton.setAttribute('aria-describedby', state.id);
      // One request at a time: a second click before the answer would only be refused once the first has saved.
      defaultsButton.addEventListener('click', () => {
        defaultsPending = postIntent('use-windows-default-devices', {});
        defaultsButton.disabled = true;
      });
    }
    let address = null;
    button.addEventListener('click', () => {
      if (engineRow?.downloads()) downloadModels();
      // The host's address goes to the user's own browser as a new window; the page itself never leaves (S5).
      else if (address) window.open(address, '_blank', 'noopener');
      // A ready virtual microphone still has its step in the call app, which Audio's steps tell (N1: they only instruct).
      else if (id === 'virtual-microphone' && row.classList.contains('is-ready')) {
        openViewAtControl('audio-devices-view', ['#virtual-microphone-heading'], 'start');
      } else openFix(button.dataset.lack, button.dataset.offeredBy || null);
    });
    row.append(words, ...(defaultsButton ? [defaultsButton] : []), button, ...(engineRow ? [engineRow.useProvider] : []));
    readiness.append(row);
    return (line, shown) => {
      const [view, name] = fixingView(line.lack, line.offeredBy);
      address = line.address ?? null;
      state.textContent = line.detail;
      state.classList.toggle('is-caution', Boolean(line.caution));
      row.classList.toggle('is-ready', line.ready);
      const steps = id === 'virtual-microphone' && line.ready;
      button.textContent = address ? 'Get VB-CABLE' : steps ? 'Call app steps' : name;
      button.dataset.destination = address ? '' : view;
      button.dataset.lack = line.lack;
      button.dataset.offeredBy = line.offeredBy ?? '';
      button.setAttribute('aria-label', address ? 'Get VB-CABLE in your browser · ' + label
        : steps ? 'Call app steps on Audio · ' + label : 'Open ' + name + ' · ' + label);
      engineRow?.update(line.lack, shown, localModels);
      if (defaultsButton) {
        defaultsButton.hidden = line.ready || !line.windowsDefaults;
        defaultsButton.disabled = defaultsPending !== null;
      }
    };
  }
  // One row per setup line (setup-lines.js), made the first time the list shows, in the lines' order.
  const readinessRows = {};
  let defaultsPending = null;
  let localModels = null;

  // Outgoing card
  const outSpeak = document.getElementById('session-outgoing-speak');
  const outSpeakIcon = document.getElementById('session-outgoing-speak-icon');
  const outSpeakTitle = document.getElementById('session-outgoing-speak-title');
  const outSpeakSub = document.getElementById('capture-style-status');
  const outPushToTalk = document.getElementById('session-outgoing-push-to-talk');
  const captureButtons = Array.from(document.querySelectorAll('[data-session-capture-style]'));
  const outgoingVoiceSlider = document.getElementById('session-outgoing-voice-volume');
  const outgoingVoiceValue = document.getElementById('session-outgoing-voice-volume-value');
  const ownVoiceSlider = document.getElementById('session-original-volume');
  const ownVoiceValue = document.getElementById('session-original-volume-value');
  const monitorSlider = document.getElementById('session-monitor-volume');
  const monitorValue = document.getElementById('session-monitor-volume-value');
  const micFoot = document.getElementById('session-microphone-foot');
  const micName = document.getElementById('microphone-name');

  // Incoming card
  const incomingVoiceSlider = document.getElementById('session-incoming-voice-volume');
  const incomingVoiceValue = document.getElementById('session-incoming-voice-volume-value');
  const headphonesFoot = document.getElementById('session-headphones-foot');
  const headphonesName = document.getElementById('session-headphones-name');

  // Conversation memory card
  const recentCount = document.getElementById('recent-conversation-count');

  let confirmedOutgoing = null;
  let lastView = null;
  // The newest outgoing utterance the call could hear: a headphone test's entry never stands for it (G29). A change of
  // mode, of the outgoing profile or of the engine clears it, and no utterance begun before that change brings it back;
  // a recovered page cannot tell which did, so what is replayed to it never stands for it.
  let latestCallEntry = null;
  let callEntryContext = null;
  let callEntryFloor = 0;
  let newestEntryNumber = 0;
  const hotkeyWords = new Map();

  function renderSlider(slider, valueLabel, volume, zeroWord, ownVoice) {
    const percent = inUnits(volume, 2);
    // Keep the user's live pointer drag intact if a view update arrives mid-gesture.
    if (!slider.matches(':active')) {
      slider.value = String(percent);
    }
    slider.style.setProperty('--v', percent + '%');
    const exact = percent === 0 ? zeroWord : percent + '%';
    slider.setAttribute('aria-valuetext', exact);
    valueLabel.title = exact;
    valueLabel.textContent = percent === 0 ? zeroWord : sessionPercentWords(percent);
    if (ownVoice) {
      valueLabel.classList.toggle('is-own-voice', percent > 0);
    }
  }

  // A translated voice's volume, never silent (G7, G13): it previews while moved and saves when let go; otherwise it
  // shows the saved value, so a refused save leaves the saved value in view (State: Settings).
  function bindVoiceVolume(slider, valueLabel, intent) {
    let confirmed = null;
    let previewing = false;
    function render(percent) {
      setSliderFill(slider, percent);
      const words = percent + '%';
      slider.setAttribute('aria-valuetext', words);
      valueLabel.title = words;
      valueLabel.textContent = sessionPercentWords(percent);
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
    slider.addEventListener('input', () => {
      previewing = true;
      render(Math.round(slider.valueAsNumber));
    });
    slider.addEventListener('change', () => {
      submit();
      restore();
    });
    bindPendingVolumeKeys(slider, pendingSettingValue, intent);
    slider.addEventListener('pointerup', () => {
      // Edge omits change when a drag ends at its starting value, even if another save arrived mid-drag.
      if (previewing) submit();
      requestAnimationFrame(() => {
        if (!slider.matches(':active')) {
          restore();
        }
      });
    });
    slider.addEventListener('blur', restore);
    slider.addEventListener('pointercancel', restore);
    return (volume, minimum) => {
      confirmed = inUnits(volume, 2);
      if (minimum !== undefined) {
        slider.min = String(inUnits(minimum, 2));
      }
      slider.disabled = false;
      if (!previewing && !slider.matches(':active')) {
        restore();
      }
    };
  }
  const showOutgoingVoiceVolume = bindVoiceVolume(outgoingVoiceSlider, outgoingVoiceValue, 'set-outgoing-voice-volume');
  const showIncomingVoiceVolume = bindVoiceVolume(incomingVoiceSlider, incomingVoiceValue, incomingVolumeIntent);

  // A device's name and its state are separate parts, so the compact form can cut the name and keep the state (G21).
  // Unchosen words given as [kept, more] let the compact form leave out `more` and still name the device.
  function renderDevice(foot, says, device, missing, unchosenWords) {
    const part = (className, text) => Object.assign(document.createElement('span'), { className, textContent: text });
    const [kept, more] = [].concat(unchosenWords);
    const name = deviceShownName(device);
    const state = !device.windowsDefault?.chosen ? 'not connected' : device.windowsDefault.usable ? 'not working' : 'missing';
    says.replaceChildren(...(name === null
      ? [part('device-state', kept), ...(more ? [part('device-state-more', more)] : [])]
      : [part('device-name', name), ...(missing ? [part('device-separator', ' · '), part('device-state', state)] : [])]));
    says.title = says.textContent;
    says.className = 'says' + (missing ? ' is-missing' : '');
    foot.classList.toggle('is-missing', missing);
  }

  function renderReadiness(view) {
    const lines = setupLines(view);
    readiness.hidden = !setupListShown(view, lines);
    emptyTitle.textContent = readiness.hidden ? 'Nothing said yet this run' : 'Set up your session';
    if (!readiness.hidden) {
      for (const line of lines) {
        readinessRows[line.id] ??= readinessRow(line.id, line.label);
        readinessRows[line.id](line, view);
      }
    }
    syncSessionPrimary(readiness, lines);
  }

  function renderEmptyHint(view) {
    emptyHint.hidden = !readiness.hidden || view.headphoneTest.active || Boolean(view.outgoing.speechDetectionFailure);
    const passKey = hotkeyWords.get('pass-through') || 'your Translate on/off key';
    const pttKey = hotkeyWords.get('push-to-talk') || 'your push-to-talk key';
    const translating = view?.outgoing.mode === 'translating';
    const settings = view?.outgoingSettings;
    const style = translating ? settings?.effectiveCaptureStyle : settings?.captureStyle;
    const speech = style === 'open-mic' ? 'Speak and pause.' : 'Hold ' + pttKey + ' and speak.';
    emptyHint.textContent = translating
      ? speech
      : 'Press ' + passKey + ' in any program to start translating. ' + speech;
  }

  function renderOutgoingSpeak(view) {
    const outgoing = view.outgoing;
    const settings = view.outgoingSettings;
    const mode = outgoing.mode;
    const capturing = Boolean(view.microphoneMeter && view.microphoneMeter.capturing);
    const testActive = Boolean(view.headphoneTest && view.headphoneTest.active);
    const pttKey = hotkeyWords.get('push-to-talk');
    // Off names the first thing missing as the box's title, the microphone and the cable first (G21).
    const lack = outgoing.passThroughLacks[0] ?? outgoing.translatingLacks[0] ?? null;
    const noSpeech = noSpeechHeardLine(view, capturing);
    let spareLine = '';

    const switching = mode === 'translating' && settings && settings.effectiveCaptureStyle !== settings.captureStyle;
    outSpeak.className = 'speak';
    outSpeakTitle.className = '';
    outSpeakTitle.removeAttribute('title');
    outSpeakTitle.parentElement.classList.remove('is-line');
    outSpeakSub.title = '';
    outSpeakSub.classList.remove('is-entry');
    if (capturing) {
      outSpeak.classList.add('is-capturing');
      outSpeakIcon.className = 'icon i-mic';
      outSpeakTitle.textContent = 'Capturing';
      const capturePrompt = settings?.effectiveCaptureStyle === 'open-mic'
        ? 'Waiting for a pause'
        : pttKey ? 'Release ' + pttKey + ' to end' : 'Release push-to-talk to end';
      outSpeakSub.textContent = switching
        ? captureStyleName(settings.effectiveCaptureStyle) + ' finishing · '
          + captureStyleName(settings.captureStyle) + ' next'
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
      } else {
        outSpeakIcon.className = 'icon i-keyboard';
        outSpeakTitle.textContent = pttKey ? 'Hold ' + pttKey + ' to speak' : 'Hold push-to-talk to speak';
      }
      if (!switching) {
        // Did the last sentence go out: the newest call utterance's stage or outcome and its text, in one fixed place
        // (G18). The own-voice disclosure keeps its own line, so no utterance's length can push it out (G26).
        const effect = outgoingModeEffectLine(mode, outgoing.carriesOwnVoice);
        const openMic = settings?.effectiveCaptureStyle === 'open-mic';
        // No words is no entry, but still the newest outgoing utterance's outcome (G19).
        const outcome = noSpeech || (latestCallEntry ? callEntryWords(latestCallEntry) : '');
        outSpeakSub.textContent = outcome || (openMic ? 'Open mic · ' + outgoingModeEffect(mode, outgoing.carriesOwnVoice) : effect);
        outSpeakSub.title = outSpeakSub.textContent;
        outSpeakSub.classList.toggle('is-entry', Boolean(outcome));
        if (outcome && outgoing.carriesOwnVoice) {
          spareLine = effect;
          // Three lines are the box's room: the key's words keep one line, whole in the title.
          outSpeakTitle.parentElement.classList.add('is-line');
          outSpeakTitle.title = outSpeakTitle.textContent;
        }
      }
    } else if (mode === 'pass-through') {
      outSpeak.classList.add('is-pass');
      outSpeakIcon.className = 'icon i-pass';
      outSpeakTitle.textContent = 'Pass-through';
      outSpeakSub.textContent = outgoingModeEffectLine(mode, false);
    } else if (testActive) {
      outSpeak.classList.add('is-live');
      outSpeakIcon.className = 'icon i-test';
      outSpeakTitle.textContent = 'Headphone test';
      outSpeakSub.textContent = noSpeech || 'Only you hear the test';
    } else if (lack) {
      outSpeak.classList.add('is-missing');
      outSpeakIcon.className = 'icon i-alert';
      outSpeakTitle.textContent = setupLackWords(view, lack, false);
      outSpeakTitle.className = 'is-missing';
      outSpeakTitle.title = outSpeakTitle.textContent;
      outSpeakSub.textContent = 'Off · ' + outgoingModeEffect(mode, false);
    } else {
      outSpeakIcon.className = 'icon i-power';
      outSpeakTitle.textContent = 'Off';
      outSpeakSub.textContent = outgoingModeEffectLine(mode, false);
    }
    // A headphone test in push-to-talk names its key on the spare line; translating's title already names it, and in
    // off or pass-through the key captures nothing (G8, G29).
    const keyShown = Boolean(pttKey) && !capturing && mode === 'off' && testActive
      && settings?.effectiveCaptureStyle === 'push-to-talk';
    if (keyShown) {
      spareLine = 'Push-to-talk: ' + pttKey;
    } else if (mode !== 'translating' && !testActive) spareLine = noSpeech;
    outPushToTalk.hidden = !spareLine;
    outPushToTalk.textContent = spareLine;
    outPushToTalk.title = spareLine;
    outPushToTalk.classList.toggle('is-own-voice', spareLine !== '' && !keyShown && spareLine !== noSpeech);
    cards.fitOutgoingPair();
  }

  function callEntryWords(entry) {
    const text = entry[transcriptVoicedPart(entry)] ?? entry.recognized;
    return transcriptProgressWords(entry) + (text ? ' · ' + text : '');
  }

  function clearCallEntryOnChange(view) {
    const context = [view.outgoing.mode, view.profiles?.selectedId ?? '', view.engine?.name ?? ''].join('\n');
    if (callEntryContext !== null && context !== callEntryContext) {
      latestCallEntry = null;
      callEntryFloor = newestEntryNumber;
    }
    callEntryContext = context;
  }

  // Focus left on a control as it disables, or hides as Cancel speech does in the dock, moves to the nearest control
  // still shown beside it, so a keyboard user is never dropped to the page.
  function focusBeside(control) {
    const container = control.closest('.side-card, .session-actions') ?? document.body;
    const shown = Array.from(container.querySelectorAll('button, input, select, [tabindex]:not([tabindex="-1"])'))
      .filter(el => el === control || (!el.disabled && el.checkVisibility({ checkVisibilityCSS: true, visibilityProperty: true })));
    const at = shown.indexOf(control);
    const target = shown[at + 1] ?? shown[at - 1] ?? document.querySelector('.mode .seg[aria-pressed="true"]');
    if (target) target.focus();
  }

  function renderIncomingCard(view) {
    if (!view.incoming) {
      return;
    }
    showIncomingVoiceVolume(view.incoming.settings.voiceVolume);
    const hp = view.headphones;
    const hpMissing = hp.name !== null && !hp.present;
    renderDevice(headphonesFoot, headphonesName, hp, hpMissing, ['No headphones', ' chosen']);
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
    renderSlider(ownVoiceSlider, ownVoiceValue, confirmedOutgoing.originalVolume, 'Off', true);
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

  return {
    show(view) {
      lastView = view;
      clearCallEntryOnChange(view);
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
        showOutgoingVoiceVolume(settings.voiceVolume, settings.minVoiceVolume);
        ownVoiceSlider.disabled = false;
        renderSlider(ownVoiceSlider, ownVoiceValue, settings.originalVolume, 'Off', true);
        monitorSlider.disabled = false;
        renderSlider(monitorSlider, monitorValue, settings.monitorVolume, 'Off', false);
      }
      // The monitor copy plays only while the headphones are present (G28): its line keeps its place, unseen, without them.
      monitorSlider.closest('.ctl').classList.toggle('is-unheard', !view.headphones?.present);

      const microphoneMissing = outgoing.passThroughLacks.includes('microphone');
      renderDevice(micFoot, micName, view.microphone, microphoneMissing, 'No microphone is chosen.');

      cards.show(view);
      renderIncomingCard(view);

      if (view.recentConversation) {
        const { count, length } = view.recentConversation;
        recentCount.textContent = count + ' of ' + length;
      }
    },
    offer(control, offered) {
      const hadFocus = document.activeElement === control;
      control.disabled = !offered;
      if (hadFocus && !offered) focusBeside(control);
    },
    showEntry(entry) {
      newestEntryNumber = Math.max(newestEntryNumber, entry.number);
      if (entry.direction !== 'outgoing' || entry.isTest || entry.replayed || entry.number <= callEntryFloor
        || (latestCallEntry && latestCallEntry.number > entry.number)) {
        return;
      }
      latestCallEntry = entry;
      if (lastView) {
        renderOutgoingSpeak(lastView);
      }
    },
    withdrawEntry(number) {
      if (latestCallEntry?.number === number) latestCallEntry = null;
      if (lastView) renderOutgoingSpeak(lastView);
    },
    answer(answer) {
      if (answer.id === defaultsPending) {
        defaultsPending = null;
        const button = document.getElementById('use-windows-default-devices');
        if (button) button.disabled = false;
      }
      return cards.answer(answer);
    },
    pushToTalkWords() {
      return hotkeyWords.get('push-to-talk') || null;
    },
    showModels(models) {
      localModels = models;
      if (lastView) {
        renderReadiness(lastView);
      }
    },
    // A key's state rewords the Engine row's caution (engineStates holds it).
    showKey() {
      if (lastView) renderReadiness(lastView);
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
      cards.showHotkeys(message);
      if (lastView) {
        renderOutgoingSpeak(lastView);
        renderEmptyHint(lastView);
      }
    },
  };
}
