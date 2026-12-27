'use strict';

// Session view side cards (Outgoing, Incoming, Conversation memory) and empty-state prompt
// (G6–G15, G24–G28, G33, R2, State: Settings).
function captureStyleName(style) {
  return style === 'open-mic' ? 'Open mic' : 'Push-to-talk';
}

function makeSessionView(postConfirmedSetting, pendingSettingValue, makeEl, downloadModels, postIntent, languageCode, languageLabel) {
  const cards = makeSessionCards(postIntent, postConfirmedSetting, languageCode, languageLabel);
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
    if (engineRow) {
      engineSetupRow = engineRow;
    }
    // Both devices as Windows' defaults, saved as one change; offered only while neither is chosen.
    const defaultsButton = id === 'devices' ? makeEl('button', 'btn btn-small', 'Use Windows defaults') : null;
    if (defaultsButton) {
      defaultsButton.id = 'use-windows-default-devices';
      defaultsButton.type = 'button';
      defaultsButton.hidden = true;
      defaultsButton.setAttribute('aria-describedby', state.id);
      const refusal = deviceRefusal(defaultsButton, state);
      // One request at a time: a second click before the answer would only be refused once the first has saved.
      defaultsButton.addEventListener('click', () => {
        defaultsPending = postIntent('use-windows-default-devices', {}, refusal);
        defaultsButton.disabled = true;
      });
    }
    let address = null;
    button.addEventListener('click', () => {
      if (engineRow?.downloads()) downloadModels();
      // The host's address goes to the user's own browser as a new window; the page itself never leaves (S5).
      else if (address) window.open(address, '_blank', 'noopener');
      else if (id === 'virtual-microphone' && row.classList.contains('is-ready')) openCallAppSteps();
      else openFix(button.dataset.lack, button.dataset.offeredBy || null);
    });
    row.append(words, ...(defaultsButton ? [defaultsButton] : []), button, ...(engineRow ? [engineRow.chooseSet, engineRow.useProvider] : []));
    readiness.append(row);
    return (line, shown) => {
      const [, name] = fixingView(line.lack, line.offeredBy);
      address = line.address ?? null;
      state.textContent = line.detail;
      state.classList.toggle('is-caution', Boolean(line.caution));
      row.classList.toggle('is-ready', line.ready);
      const steps = id === 'virtual-microphone' && line.ready;
      button.textContent = address ? 'Get VB-CABLE' : steps ? 'Call app steps' : name;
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
  let engineSetupRow = null;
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
  const memory = makeSessionMemory(postIntent);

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

  const showOutgoingVoiceVolume = bindSessionVolume(outgoingVoiceSlider, outgoingVoiceValue, 'set-outgoing-voice-volume', postConfirmedSetting, pendingSettingValue);
  const showOwnVoiceVolume = bindSessionVolume(ownVoiceSlider, ownVoiceValue, 'set-outgoing-original-volume', postConfirmedSetting, pendingSettingValue, { zeroWord: 'Off', ownVoice: true });
  const showMonitorVolume = bindSessionVolume(monitorSlider, monitorValue, 'set-monitor-volume', postConfirmedSetting, pendingSettingValue, { zeroWord: 'Off' });
  const showIncomingVoiceVolume = bindSessionVolume(incomingVoiceSlider, incomingVoiceValue, incomingVolumeIntent, postConfirmedSetting, pendingSettingValue);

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
    syncSessionPrimary(readiness, lines, view);
  }

  function renderEmptyHint(view) {
    emptyHint.hidden = !readiness.hidden || view.headphoneTest.active || Boolean(view.outgoing.speechDetectionFailure);
    const passKey = hotkeyWords.get('pass-through') || 'your Translate on/off key';
    const pttKey = hotkeyWords.get('push-to-talk') || 'your push-to-talk key';
    const translating = view?.outgoing.mode === 'translating';
    const pending = Boolean(view?.outgoing.translatingPending);
    const settings = view?.outgoingSettings;
    const style = translating ? settings?.effectiveCaptureStyle : settings?.captureStyle;
    const speech = style === 'open-mic' ? 'Speak and pause.' : 'Hold ' + pttKey + ' and speak.';
    emptyHint.textContent = translating
      ? speech
      : pending
        ? outgoingStartingWords(view) + ' Once ready, ' + speech.charAt(0).toLowerCase() + speech.slice(1)
        : 'Press ' + passKey + ' in any program to start translating. ' + speech;
  }

  function renderOutgoingSpeak(view) {
    const outgoing = view.outgoing;
    const settings = view.outgoingSettings;
    const mode = outgoing.mode;
    const pending = Boolean(outgoing.translatingPending);
    const startingWords = outgoingStartingWords(view);
    const capturing = Boolean(view.microphoneMeter && view.microphoneMeter.capturing);
    const testActive = Boolean(view.headphoneTest && view.headphoneTest.active);
    const pttKey = hotkeyWords.get('push-to-talk');
    // Off names the first thing missing as the box's title, the microphone and the cable first (G21).
    const lack = outgoing.passThroughLacks[0] ?? outgoing.translatingLacks[0] ?? null;
    const noSpeech = noSpeechHeardLine(view, capturing);
    // Who listens on the virtual microphone; with nobody, the warning keeps a line of the box in every sending state.
    const listening = cableListening(view.virtualMicrophone, mode);
    const listeningLine = capitalized(outgoingListeningWords(mode, outgoing.carriesOwnVoice, listening));
    let spareLine = '';
    let subListens = false;

    const switching = mode === 'translating' && settings && settings.effectiveCaptureStyle !== settings.captureStyle;
    outSpeak.className = 'speak';
    outSpeakTitle.className = '';
    outSpeakTitle.removeAttribute('title');
    outSpeakTitle.parentElement.classList.remove('is-line');
    outSpeakSub.title = '';
    outSpeakSub.classList.remove('is-entry', 'is-one-line', 'is-unused');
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
      if (listening.unused && mode !== 'off') spareLine = listeningLine;
    } else if (mode === 'translating') {
      outSpeak.classList.add('is-live');
      if (switching) {
        outSpeakIcon.className = 'icon i-translate';
        outSpeakTitle.textContent = captureStyleName(settings.effectiveCaptureStyle) + ' is finishing';
        outSpeakSub.textContent = captureStyleName(settings.captureStyle) + ' is next';
        if (listening.unused) spareLine = listeningLine;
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
        const effect = listeningLine;
        const openMic = settings?.effectiveCaptureStyle === 'open-mic' && !listening.unused;
        // No words is no entry, but still the newest outgoing utterance's outcome (G19).
        const outcome = noSpeech || (latestCallEntry ? callEntryWords(latestCallEntry) : '');
        outSpeakSub.textContent = outcome || (openMic ? 'Open mic · ' + outgoingListeningWords(mode, outgoing.carriesOwnVoice, listening) : effect);
        outSpeakSub.title = outSpeakSub.textContent;
        outSpeakSub.classList.toggle('is-entry', Boolean(outcome));
        subListens = !outcome;
        if (outcome && (outgoing.carriesOwnVoice || listening.unused)) {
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
      if (pending) {
        // Keep the live own-voice disclosure visible while Translating waits on preparation (G5, G6, G26).
        outSpeakTitle.parentElement.classList.add('is-line');
        outSpeakTitle.title = outSpeakTitle.textContent;
        outSpeakSub.textContent = startingWords;
        outSpeakSub.title = startingWords;
        spareLine = listening.unused ? listeningLine : outgoingModeEffectLine(mode, false);
      } else {
        outSpeakSub.textContent = listeningLine;
        subListens = true;
      }
    } else if (pending) {
      outSpeakIcon.className = testActive ? 'icon i-test' : 'icon i-translate';
      outSpeakTitle.textContent = startingWords;
      outSpeakSub.textContent = testActive ? 'Headphone test · only you hear' : 'Off · ' + outgoingModeEffect(mode, false);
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
    const keyShown = Boolean(pttKey) && !capturing && !pending && mode === 'off' && testActive
      && settings?.effectiveCaptureStyle === 'push-to-talk';
    if (keyShown) {
      spareLine = 'Push-to-talk: ' + pttKey;
    } else if (mode !== 'translating' && !testActive && !spareLine) spareLine = noSpeech;
    outPushToTalk.hidden = !spareLine;
    outPushToTalk.textContent = spareLine;
    outPushToTalk.title = mode === 'pass-through' && pending && !listening.unused ? listeningLine : spareLine;
    outPushToTalk.classList.toggle('is-own-voice', spareLine !== '' && !keyShown && spareLine !== noSpeech);
    const spareWarns = listening.unused && (spareLine === listeningLine || (mode === 'pass-through' && pending));
    outPushToTalk.classList.toggle('is-unused', spareWarns);
    // Who listens, or nobody, keeps one line: a long list of programs is cut short, whole in the line's title. With the
    // warning on the spare line the box's other two keep one line each, so the warning stays inside the box.
    if (spareWarns) {
      outSpeakTitle.parentElement.classList.add('is-line');
      outSpeakTitle.title = outSpeakTitle.textContent;
    }
    outSpeakSub.classList.toggle('is-one-line', (mode === 'pass-through' && pending) || spareWarns || (subListens && (listening.unused || listening.named !== '')));
    if (spareWarns || subListens) outSpeakSub.title = outSpeakSub.textContent;
    outSpeakSub.classList.toggle('is-unused', subListens && listening.unused);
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

  // Confirmed-setting bindings: compare against the newest pending save so a quick reversal before host confirmation
  // is never dropped, while never showing an unsaved value before SettingsStore confirms via view (State: Settings).
  for (const button of captureButtons) {
    button.addEventListener('click', () => {
      requestConfirmedCaptureStyle(button.dataset.sessionCaptureStyle, confirmedOutgoing?.captureStyle, postConfirmedSetting, pendingSettingValue);
    });
  }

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
        showOwnVoiceVolume(settings.originalVolume);
        showMonitorVolume(settings.monitorVolume);
      }
      // The monitor copy plays only while the headphones are present (G28): its line keeps its place, unseen, without them.
      monitorSlider.closest('.ctl').classList.toggle('is-unheard', !view.headphones?.present);

      const microphoneMissing = outgoing.passThroughLacks.includes('microphone');
      renderDevice(micFoot, micName, view.microphone, microphoneMissing, 'No microphone is chosen.');

      cards.show(view);
      renderIncomingCard(view);

      memory.show(view);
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
    // Once per removal, however many entries left: the Outgoing box measures itself as it renders.
    withdrawEntries(numbers) {
      if (numbers.includes(latestCallEntry?.number)) latestCallEntry = null;
      if (lastView) renderOutgoingSpeak(lastView);
    },
    answer(answer) {
      if (answer.id === defaultsPending) {
        defaultsPending = null;
        const button = document.getElementById('use-windows-default-devices');
        if (button) button.disabled = false;
      }
      return memory.answer(answer) || cards.answer(answer);
    },
    pushToTalkWords() {
      return hotkeyWords.get('push-to-talk') || null;
    },
    showModels(models) {
      localModels = models;
      engineSetupRow?.observeModels(models);
      if (lastView) {
        renderReadiness(lastView);
      }
    },
    showModelRefusal(reason) {
      engineSetupRow?.setRefusal(reason);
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
      memory.showHotkey(hotkeyWords.get('clear-conversation'));
      if (lastView) {
        renderOutgoingSpeak(lastView);
        renderEmptyHint(lastView);
      }
    },
  };
}
