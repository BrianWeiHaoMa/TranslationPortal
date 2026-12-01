'use strict';

// The page shows only what the host sends it and keeps nothing between runs. It tells the host once it listens and
// sends user actions as intents. A view from the host supplies the mode and saved choices.
// Every text the host sends is put on the page as text, never as markup, so a translation shows exactly as voiced (G18).
(() => {
  const webview = window.chrome && window.chrome.webview;
  const modeButtons = Array.from(document.querySelectorAll('.mode [data-mode]'));
  const outgoingNow = document.getElementById('outgoing-now');
  const engineIcon = document.getElementById('engine-icon');
  const engineName = document.getElementById('engine-name');
  const engineKind = document.getElementById('engine-kind');
  const setbacks = document.getElementById('setbacks');
  const refusal = document.getElementById('refusal');
  const testRefusal = document.getElementById('headphone-test-refusal');
  const detectionFailure = document.getElementById('speech-detection-failure');
  const ownVoice = document.getElementById('own-voice');
  const captureStatus = document.getElementById('capture-style-status');
  const note = document.getElementById('note');
  const saveFeedback = document.getElementById('save-feedback');
  const keyFeedback = document.getElementById('key-feedback');
  const waiting = document.getElementById('waiting');
  const cancel = document.getElementById('cancel');
  const emptyConversation = document.getElementById('empty-conversation');
  const conversationFeedback = document.getElementById('conversation-feedback');
  const startTest = document.getElementById('start-headphone-test');
  const testStatus = document.getElementById('headphone-test-status');
  const transcript = document.getElementById('transcript');
  const transcriptEmpty = document.getElementById('transcript-empty');
  const copyTranscript = document.getElementById('copy-transcript');
  const copyFeedback = document.getElementById('copy-feedback');
  const transcriptPane = document.getElementById('session-view');
  const viewContent = transcriptPane.parentElement;
  const viewMain = document.getElementById('view-main');
  const side = viewContent.querySelector('.side');
  const liveDock = document.getElementById('live-transcript-dock');
  const virtualMicrophoneRail = document.getElementById('virtual-microphone-rail');
  const virtualMicrophoneSays = document.getElementById('virtual-microphone-says');
  const virtualMicrophoneRemedy = document.getElementById('virtual-microphone-remedy');
  const microphoneName = document.getElementById('microphone-name');
  const settingsNav = document.getElementById('nav-settings');
  const settingsHeader = document.getElementById('settings-header');
  const viewButtons = Array.from(document.querySelectorAll('.rail [data-view], .tabs [data-view]'));
  const viewPanels = Array.from(document.querySelectorAll('[data-panel]'));
  const settingsViews = new Set(['outgoing-view', 'incoming-view', 'hotkeys-view', 'voices-view', 'general-view']);

  const nowWords = {
    'off': 'call hears nothing',
    'pass-through': 'call hears your own voice',
    'translating': 'call hears the translation',
  };

  // Each entry shown, by number: its row, the revision it shows, and that revision as sent.
  const shown = new Map();
  // Switches asked here: a refusal of one is shown by the view's setback, not by its answer.
  const modeIntents = new Set();
  const testIntents = new Set();
  const emptyConversationIntents = new Set();
  const confirmedSettingIntents = new Set();
  let nextIntent = 1;
  let activeView = 'session-view';
  let lastSettingsView = 'outgoing-view';
  let currentMode = 'off';
  let headphoneTestActive = false;
  const audioDevices = makeAudioDevicesView(postIntent);
  const engines = makeEnginesView(postIntent);
  const profiles = makeProfilesView(postIntent);
  const outgoingSettings = makeOutgoingSettingsView(postIntent);
  const incoming = makeIncomingView(postIntent, showSetback);
  const general = makeGeneralView(postIntent);
  const hotkeys = makeHotkeysView(postIntent);
  const voices = makeVoicesView(postIntent);
  const microphoneMeters = makeMicrophoneMeters((visit) => webview.postMessage({ type: 'microphone-chooser', visit }));

  function postIntent(name, args) {
    const id = nextIntent++;
    webview.postMessage({ type: 'intent', id, name, arguments: args });
    return id;
  }

  // Shared confirmed-setting save helper: takes an explicit intent name (never derived from control.id),
  // routes each answer once, and surfaces refused saves on #save-feedback.
  function postConfirmedSetting(intentName, args) {
    const id = postIntent(intentName, args);
    confirmedSettingIntents.add(id);
    return id;
  }

  function syncLiveDock() {
    const onSession = activeView === 'session-view';
    side.hidden = !onSession;
    viewContent.classList.toggle('is-single', !onSession);
    const destination = onSession ? viewContent : liveDock;
    if (transcriptPane.parentElement !== destination) {
      if (onSession) {
        viewContent.prepend(transcriptPane);
      } else {
        liveDock.append(transcriptPane);
      }
    }
    const needsDock = !onSession && (currentMode === 'translating' || headphoneTestActive || shown.size > 0);
    liveDock.hidden = !needsDock;
    viewMain.classList.toggle('has-dock', needsDock);
  }

  function openView(requested) {
    const view = requested === 'settings' ? lastSettingsView : requested;
    activeView = view;
    const isSettings = settingsViews.has(view);
    if (isSettings) {
      lastSettingsView = view;
    }
    if (view !== 'engines-view') {
      engines.clearEntry();
    }
    if (view !== 'hotkeys-view') {
      hotkeys.leave();
    }
    settingsHeader.hidden = !isSettings;
    settingsNav.setAttribute('aria-controls', lastSettingsView);
    for (const button of viewButtons) {
      const current = button === settingsNav ? isSettings : button.dataset.view === view;
      button.classList.toggle('is-current', current);
      if (current) {
        button.setAttribute('aria-current', 'page');
      } else {
        button.removeAttribute('aria-current');
      }
    }
    for (const panel of viewPanels) {
      panel.hidden = panel.dataset.panel !== view;
    }
    syncLiveDock();
    if (activeView === 'session-view' || !liveDock.hidden) {
      const pendingTranslation = transcript.querySelector('.entry:has(.outcome.pending) .translated');
      if (pendingTranslation) {
        revealTranslation(pendingTranslation);
      } else {
        transcript.scrollTop = transcript.scrollHeight;
      }
    }
    microphoneMeters.chooseMicrophoneIn(view === 'audio-devices-view');
  }

  window.tpShell = { postConfirmedSetting, openView };

  function element(tag, className, text) {
    const made = document.createElement(tag);
    if (className) {
      made.className = className;
    }
    if (text !== undefined && text !== null) {
      made.textContent = text;
    }
    return made;
  }

  // A remedy as text, the web address the host names in it, if any, as a link; the host's navigation rule sends a web
  // address to the user's browser and lets nothing else leave the app's own files.
  function fillRemedy(target, words) {
    target.replaceChildren();
    const address = typeof words.address === 'string' ? words.address : null;
    const at = address ? words.remedy.indexOf(address) : -1;
    if (at < 0) {
      target.textContent = words.remedy;
      return;
    }
    const link = element('a', null, address);
    link.href = address;
    target.append(words.remedy.slice(0, at), link, words.remedy.slice(at + address.length));
  }

  function showSetback(panel, setback) {
    const title = panel.querySelector('.refusal-title');
    const items = panel.querySelector('.lacks');
    panel.hidden = !setback;
    items.replaceChildren();
    if (!setback) {
      title.textContent = '';
      return;
    }
    title.textContent = setback.title;
    for (const item of setback.items) {
      const row = element('li', 'lack');
      row.dataset.lack = item.lack;
      const remedy = element('span', 'remedy');
      fillRemedy(remedy, item);
      row.append(element('span', 'says', item.says), ' ', remedy);
      items.append(row);
    }
  }

  function captureStyleName(style) {
    return style === 'open-mic' ? 'Open mic' : 'Push-to-talk';
  }

  function showCaptureStyle(outgoing, settings) {
    captureStatus.hidden = outgoing.mode !== 'translating' || !settings;
    if (captureStatus.hidden) {
      captureStatus.textContent = '';
    } else if (settings.effectiveCaptureStyle !== settings.captureStyle) {
      captureStatus.textContent = captureStyleName(settings.effectiveCaptureStyle) + ' is finishing. '
        + captureStyleName(settings.captureStyle) + ' is next.';
    } else if (settings.effectiveCaptureStyle === 'open-mic') {
      captureStatus.textContent = outgoing.speechDetectionFailure ? 'Open mic' : 'Open mic is active. Speak to translate.';
    } else {
      captureStatus.textContent = 'Push-to-talk is active. Hold your push-to-talk key and speak.';
    }
  }

  function showHeadphoneTest(mode, test, settings) {
    const previousPrompt = testStatus.textContent;
    startTest.hidden = mode !== 'off' || test.active;
    startTest.disabled = startTest.hidden;
    cancel.disabled = mode !== 'translating' && !test.active;
    testStatus.hidden = !test.active;
    if (!test.active) {
      testStatus.textContent = '';
    } else if ((test.awaitingHold || test.awaitingSpeech) && settings && settings.effectiveCaptureStyle !== settings.captureStyle) {
      testStatus.textContent = 'Switching to ' + captureStyleName(settings.captureStyle) + '. Wait for the test prompt.';
    } else if (test.awaitingSpeech) {
      testStatus.textContent = 'Speak one utterance. The test plays in your headphones.';
    } else if (test.awaitingHold) {
      testStatus.textContent = 'Hold your push-to-talk key and speak. The test plays in your headphones.';
    } else {
      testStatus.textContent = 'Headphone test in progress.';
    }
    showSetback(testRefusal, test.setback);
    if ((test.awaitingHold || test.awaitingSpeech) && testStatus.textContent !== previousPrompt) {
      testStatus.scrollIntoView({ block: 'nearest' });
    }
  }

  function showView(view) {
    if (view.theme) {
      // The host resolved the user's choice against Windows' mode (G32); the page never asks the browser.
      document.documentElement.dataset.theme = view.theme.shown;
    }
    const outgoing = view.outgoing;
    const mode = outgoing.mode;
    currentMode = mode;
    headphoneTestActive = Boolean(view.headphoneTest && view.headphoneTest.active);
    for (const button of modeButtons) {
      button.disabled = false;
      button.setAttribute('aria-pressed', String(button.dataset.mode === mode));
    }
    const ownVoiceHeard = mode === 'pass-through' || (mode === 'translating' && outgoing.carriesOwnVoice);
    outgoingNow.textContent = '· ' + (mode === 'translating' && ownVoiceHeard ? 'call hears your own voice and the translation' : nowWords[mode]);
    outgoingNow.className = 'now' + (mode === 'translating' ? ' is-translating' : '') + (ownVoiceHeard ? ' is-own-voice' : '');
    ownVoice.hidden = !(mode === 'translating' && outgoing.carriesOwnVoice);
    showSetback(refusal, outgoing.setback);
    showCaptureStyle(outgoing, view.outgoingSettings);
    showHeadphoneTest(mode, view.headphoneTest, view.outgoingSettings);
    syncLiveDock();
    emptyConversation.disabled = false;
    detectionFailure.hidden = !outgoing.speechDetectionFailure;
    detectionFailure.textContent = outgoing.speechDetectionFailure
      ? outgoing.speechDetectionFailure + (mode === 'off' ? ' Start another headphone test.' : ' Use Cancel to retry capture.')
      : '';
    incoming.show(view);
    setbacks.hidden = refusal.hidden && testRefusal.hidden && detectionFailure.hidden && !incoming.hasVisibleSetback();

    virtualMicrophoneSays.textContent = view.virtualMicrophone.says;
    virtualMicrophoneSays.className = 'says' + (view.virtualMicrophone.present ? '' : ' is-missing');
    virtualMicrophoneRail.classList.toggle('is-missing', !view.virtualMicrophone.present);
    fillRemedy(virtualMicrophoneRemedy, view.virtualMicrophone);
    const microphone = view.microphone.name;
    const microphoneMissing = outgoing.passThroughLacks.includes('microphone');
    microphoneName.textContent = microphone === null ? 'No microphone is chosen.' : microphone + (microphoneMissing ? ' · not connected' : '');
    microphoneName.className = 'says' + (microphoneMissing ? ' is-missing' : '');

    engineIcon.className = 'icon ' + (view.engine.isLocal ? 'i-engine' : 'i-cloud');
    engineName.textContent = view.engine.label;
    engineKind.textContent = view.engine.isLocal ? 'Local' : 'Cloud';
    engineKind.className = 'tag ' + (view.engine.isLocal ? 'is-local' : 'is-cloud');
    engines.show(view);
    profiles.show(view);
    outgoingSettings.show(view);
    general.show(view);
    audioDevices.show(view);
    microphoneMeters.show(view.microphoneMeter);
    waiting.hidden = true;
  }

  function showAnswer(answer) {
    if (general.exportAnswered(answer) || general.importAnswered(answer) || incoming.modeAnswered(answer)) {
      return;
    }
    if (confirmedSettingIntents.delete(answer.id) || profiles.answer(answer) || outgoingSettings.answer(answer) || incoming.answer(answer) || general.answer(answer)) {
      if (!answer.accepted) {
        saveFeedback.scrollIntoView({ block: 'nearest' });
      }
      return;
    }
    if (audioDevices.answer(answer) || engines.answer(answer) || hotkeys.answer(answer) || voices.answer(answer)) {
      return;
    }
    if (emptyConversationIntents.delete(answer.id)) {
      showFeedback(conversationFeedback, { accepted: answer.accepted, text: answer.reason });
      return;
    }
    const covered = modeIntents.delete(answer.id) || (testIntents.delete(answer.id) && !testRefusal.hidden);
    note.hidden = answer.accepted || covered;
    note.textContent = note.hidden ? '' : answer.reason;
  }

  function showFeedback(target, feedback) {
    target.hidden = !feedback?.text;
    target.textContent = feedback?.text ?? '';
    target.classList.toggle('is-error', feedback?.accepted === false);
  }

  // The text goes from the page's memory to the clipboard and nowhere else (N3).
  function copyText(text, copied) {
    let writing;
    try {
      writing = navigator.clipboard.writeText(text);
    } catch (error) {
      writing = Promise.reject(error);
    }
    writing.then(
      () => showCopied(copied, false, ''),
      () => showCopied('Nothing was copied.', true, 'Windows did not let TranslationPortal use the clipboard.'));
  }

  // The words go in space kept for them, so the transcript keeps its height and the translation in view (G18).
  function showCopied(words, failed, reason) {
    copyFeedback.textContent = words;
    copyFeedback.title = reason;
    copyFeedback.classList.toggle('is-error', failed);
  }

  function entryRow(entry) {
    const id = 'entry-' + entry.number;
    const row = element('li', 'entry ' + (entry.direction === 'outgoing' ? 'out' : 'in'));
    row.id = id;
    row.dataset.number = String(entry.number);
    row.dataset.revision = String(entry.revision);
    row.append(element('div', 'entry-dir', transcriptDirectionWords(entry)));

    const texts = element('div', 'entry-texts');
    for (const [part, text] of [['recognized', entry.recognized], ['translated', entry.translated]]) {
      if (text !== null) {
        const line = element('p', 'line ' + part, text);
        line.id = id + '-' + part;
        texts.append(line);
      }
    }
    if (entry.failure) {
      const causeName = element('p', 'cause-name', transcriptCauseName(entry.failure));
      causeName.id = id + '-cause-name';
      const cause = element('p', 'cause', entry.failure.sentence);
      cause.id = id + '-cause';
      texts.append(causeName, cause);
    }
    row.append(texts);

    const meta = element('div', 'entry-meta');
    if (entry.isTest) {
      const test = element('span', 'test-marker', 'Test');
      test.id = id + '-test';
      meta.append(test);
    }
    const outcome = element('span', 'outcome ' + (entry.outcome || 'pending'), transcriptProgressWords(entry));
    outcome.id = id + '-outcome';
    meta.append(outcome);
    if (entry.delayMilliseconds !== null) {
      const delay = element('span', 'delay', transcriptDelayWords(entry));
      delay.id = id + '-delay';
      meta.append(delay);
    }
    const copy = element('button', 'button entry-copy', 'Copy');
    copy.type = 'button';
    copy.id = id + '-copy';
    copy.setAttribute('aria-label', 'Copy this entry');
    copy.addEventListener('click', () => copyText(transcriptEntryText(entry), 'Entry copied.'));
    meta.append(copy);
    row.append(meta);
    return row;
  }

  function revealTranslation(line) {
    line.scrollIntoView({ block: 'start', container: 'nearest' });
    line.scrollIntoView({ block: 'nearest' });
  }

  // Shows the entry unless a later revision of it is already shown, then acknowledges the revision the page shows: the
  // acknowledgment follows the document showing it, so nothing is voiced that the page does not show (G18).
  function showEntry(entry) {
    const current = shown.get(entry.number);
    if (current && current.revision > entry.revision) {
      return;
    }
    if (!current || current.revision < entry.revision) {
      const row = entryRow(entry);
      if (current) {
        // A keyboard user on this entry's Copy keeps it through the revision.
        const refocus = current.row.contains(document.activeElement);
        current.row.replaceWith(row);
        if (refocus) {
          row.querySelector('.entry-copy').focus();
        }
      } else {
        const later = Array.from(transcript.children).find((other) => Number(other.dataset.number) > entry.number);
        transcript.insertBefore(row, later || null);
      }
      shown.set(entry.number, { revision: entry.revision, row, entry });
      transcriptEmpty.hidden = true;
      copyTranscript.disabled = false;
      // Unhide the non-Session dock before scrolling and acknowledging so the translated text is visible first (G18).
      syncLiveDock();
      // The translation can precede newer captures. Reveal it inside the transcript and any clipping ancestors.
      const translation = row.querySelector('.translated');
      if (translation && !current?.row.querySelector('.translated')) {
        revealTranslation(translation);
      } else if (row === transcript.lastElementChild) {
        transcript.scrollTop = transcript.scrollHeight;
      }
    }
    webview.postMessage({ type: 'acknowledged', number: entry.number, revision: entry.revision });
  }

  if (!webview) {
    waiting.textContent = 'This page runs inside TranslationPortal.';
    return;
  }

  webview.addEventListener('message', (event) => {
    const message = event.data;
    if (message.type === 'view') {
      showView(message);
      voices.show(message.voices);
    } else if (message.type === 'answer') {
      showAnswer(message);
    } else if (message.type === 'save-feedback') {
      showFeedback(saveFeedback, message);
    } else if (message.type === 'gemini-key') {
      engines.showKey(message);
      showFeedback(keyFeedback, message.feedback);
    } else if (message.type === 'local-models') {
      engines.showModels(message);
    } else if (message.type === 'hotkeys') {
      hotkeys.show(message);
    } else if (message.type === 'settings-import') {
      general.showImport(message);
    } else if (message.type === 'entry') {
      showEntry(message);
    } else if (message.type === 'microphone-level') {
      microphoneMeters.read(message);
    }
  });

  for (const button of modeButtons) {
    button.addEventListener('click', () => {
      modeIntents.add(postIntent('outgoing-mode', { mode: button.dataset.mode }));
    });
  }

  for (const button of viewButtons) {
    button.addEventListener('click', () => openView(button.dataset.view));
  }

  cancel.addEventListener('click', () => postIntent('cancel', {}));
  emptyConversation.addEventListener('click', () => emptyConversationIntents.add(postIntent('empty-conversation', {})));
  startTest.addEventListener('click', () => testIntents.add(postIntent('start-headphone-test', {})));
  copyTranscript.addEventListener('click', () => {
    const entries = Array.from(shown.values(), (each) => each.entry).sort((one, other) => one.number - other.number);
    copyText(transcriptText(entries), 'Transcript copied.');
  });

  webview.postMessage({ type: 'loaded' });
})();
