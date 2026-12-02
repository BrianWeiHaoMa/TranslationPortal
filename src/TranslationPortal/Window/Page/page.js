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
  const note = document.getElementById('note');
  const saveFeedback = document.getElementById('save-feedback');
  const keyFeedback = document.getElementById('key-feedback');
  const waiting = document.getElementById('waiting');
  const cancel = document.getElementById('cancel');
  const dockOpenSession = document.getElementById('dock-open-session');
  const emptyConversation = document.getElementById('empty-conversation');
  const conversationFeedback = document.getElementById('conversation-feedback');
  const startTest = document.getElementById('start-headphone-test');
  const startTestLabel = document.getElementById('start-headphone-test-label');
  const paneActions = document.getElementById('session-pane-actions');
  const emptyActions = document.getElementById('transcript-empty-actions');
  const testStatus = document.getElementById('headphone-test-status');
  const transcript = document.getElementById('transcript');
  const transcriptEmpty = document.getElementById('transcript-empty');
  const copyTranscript = document.getElementById('copy-transcript');
  const copyFeedback = document.getElementById('copy-feedback');
  const transcriptPane = document.getElementById('session-view');
  const viewContent = transcriptPane.parentElement;
  const viewMain = document.getElementById('view-main');
  const viewRoot = document.querySelector('.view');
  const side = viewContent.querySelector('.side');
  const liveDock = document.getElementById('live-transcript-dock');
  const sessionMicReading = document.getElementById('session-microphone-reading');
  const speakMeterSlot = document.getElementById('session-speak-meter');
  const virtualMicrophoneRail = document.getElementById('virtual-microphone-rail');
  const virtualMicrophoneSays = document.getElementById('virtual-microphone-says');
  const virtualMicrophoneRemedy = document.getElementById('virtual-microphone-remedy');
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
  let incomingOn = false;
  let listeningActive = false;
  const audioDevices = makeAudioDevicesView(postIntent, fillRemedy, copyToClipboard);
  const engines = makeEnginesView(postIntent);
  const profiles = makeProfilesView(postIntent);
  const outgoingSettings = makeOutgoingSettingsView(postConfirmedSetting);
  const incoming = makeIncomingView(postIntent, postConfirmedSetting, showSetback);
  const general = makeGeneralView(postIntent);
  const hotkeys = makeHotkeysView(postIntent);
  const voices = makeVoicesView(postIntent, element);
  const session = makeSessionView(postConfirmedSetting, element);
  const microphoneMeters = makeMicrophoneMeters((visit) => webview.postMessage({ type: 'microphone-chooser', visit }));
  let importInFlight = false;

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

  function hasPendingEntry() {
    for (const item of shown.values()) {
      if (item.entry.outcome === null || item.entry.outcome === undefined) {
        return true;
      }
    }
    return false;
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
    // Show the dock on non-Session views whenever speech can be voiced or heard, or an entry still awaits a terminal outcome (G18, G25).
    const needsDock = !onSession && (
      currentMode === 'translating'
      || headphoneTestActive
      || incomingOn
      || listeningActive
      || hasPendingEntry()
    );
    liveDock.hidden = !needsDock;
    viewMain.classList.toggle('has-dock', needsDock);
    dockOpenSession.hidden = onSession;
    placeSessionMeter();
    placeHeadphoneTestButton();
  }

  // Keep #session-microphone-reading inside Outgoing's live .speak box on Session while unscrolled,
  // and sticky at top of .view when scrolled or on other views so it stays visible during capture (G33).
  function placeSessionMeter() {
    if (activeView === 'session-view' && side.scrollTop === 0 && speakMeterSlot) {
      if (sessionMicReading.parentElement !== speakMeterSlot) {
        speakMeterSlot.append(sessionMicReading);
      }
    } else if (sessionMicReading.parentElement !== viewRoot) {
      const sideTop = side.getBoundingClientRect().top;
      viewRoot.insertBefore(sessionMicReading, setbacks);
      if (activeView === 'session-view') {
        side.scrollTop += side.getBoundingClientRect().top - sideTop;
      }
    }
  }

  // Keep #start-headphone-test in the rich empty state when empty and in .pane-head once entries exist (G29).
  function placeHeadphoneTestButton() {
    if (shown.size === 0) {
      if (startTest.parentElement !== emptyActions) {
        emptyActions.append(startTest);
      }
      startTest.className = 'btn btn-primary';
      startTestLabel.textContent = 'Test without a call';
    } else {
      if (startTest.parentElement !== paneActions) {
        paneActions.insertBefore(startTest, cancel);
      }
      startTest.className = 'btn btn-small';
      startTestLabel.textContent = 'Test in headphones';
    }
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
    if (window.tpOverlays) {
      window.tpOverlays.closeChipMenus(null);
    }
    microphoneMeters.chooseMicrophoneIn(view === 'audio-devices-view');
  }

  window.tpShell = {
    postConfirmedSetting,
    openView,
    isImportInFlight: () => importInFlight,
    setImportInFlight: (flag) => {
      importInFlight = Boolean(flag);
      profiles.syncImportLock();
    },
  };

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
    incomingOn = Boolean(view.incoming && view.incoming.on);
    listeningActive = Boolean(view.incoming && view.incoming.listeningActive);
    for (const button of modeButtons) {
      button.disabled = false;
      button.setAttribute('aria-pressed', String(button.dataset.mode === mode));
    }
    const ownVoiceHeard = mode === 'pass-through' || (mode === 'translating' && outgoing.carriesOwnVoice);
    outgoingNow.textContent = '· ' + (mode === 'translating' && ownVoiceHeard ? 'call hears your own voice and the translation' : nowWords[mode]);
    outgoingNow.className = 'now' + (mode === 'translating' ? ' is-translating' : '') + (ownVoiceHeard ? ' is-own-voice' : '');
    ownVoice.hidden = !(mode === 'translating' && outgoing.carriesOwnVoice);
    showSetback(refusal, outgoing.setback);
    showHeadphoneTest(mode, view.headphoneTest, view.outgoingSettings);
    syncLiveDock();
    emptyConversation.disabled = false;
    detectionFailure.hidden = !outgoing.speechDetectionFailure;
    detectionFailure.textContent = outgoing.speechDetectionFailure
      ? outgoing.speechDetectionFailure + (mode === 'off' ? ' Start another headphone test.' : ' Use Cancel to retry capture.')
      : '';
    incoming.show(view);
    session.show(view);
    setbacks.hidden = refusal.hidden && testRefusal.hidden && detectionFailure.hidden && !incoming.hasVisibleSetback();

    virtualMicrophoneSays.textContent = view.virtualMicrophone.says;
    virtualMicrophoneSays.className = 'says' + (view.virtualMicrophone.present ? '' : ' is-missing');
    virtualMicrophoneRail.classList.toggle('is-missing', !view.virtualMicrophone.present);
    fillRemedy(virtualMicrophoneRemedy, view.virtualMicrophone);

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
  function copyToClipboard(text, copied, showResult) {
    let writing;
    try {
      writing = navigator.clipboard.writeText(text);
    } catch (error) {
      writing = Promise.reject(error);
    }
    writing.then(
      () => showResult(copied, false, ''),
      () => showResult('Nothing was copied.', true, 'Windows did not let TranslationPortal use the clipboard.'));
  }

  function copyText(text, copied) {
    copyToClipboard(text, copied, showCopied);
  }

  // The words go in space kept for them, so the transcript keeps its height and the translation in view (G18).
  function showCopied(words, failed, reason) {
    copyFeedback.textContent = words;
    copyFeedback.title = reason;
    copyFeedback.classList.toggle('is-error', failed);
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
      const previousScroll = transcript.scrollTop;
      const row = session.buildEntryRow(entry, copyText);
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
      transcript.hidden = false;
      copyTranscript.disabled = false;
      // Close any fixed chip menu and unhide the non-Session dock before scrolling and acknowledging so the translated text is unobstructed (G18).
      if (window.tpOverlays) {
        window.tpOverlays.closeChipMenus(null);
      }
      syncLiveDock();
      // The translation can precede newer captures. Reveal it inside the transcript and any clipping ancestors.
      const translation = row.querySelector('.translated');
      const justStartedVoicing = current?.entry.delayMilliseconds === null && entry.delayMilliseconds !== null;
      if (translation && (!current?.row.querySelector('.translated') || justStartedVoicing)) {
        revealTranslation(translation);
      } else if (translation && current && current.entry.translated === entry.translated && translation.offsetHeight > transcript.clientHeight) {
        transcript.scrollTop = previousScroll;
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
      voices.show(message);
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
      session.showHotkeys(message);
      outgoingSettings.showHotkeys(message);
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
  dockOpenSession.addEventListener('click', () => openView('session-view'));
  emptyConversation.addEventListener('click', () => emptyConversationIntents.add(postIntent('empty-conversation', {})));
  startTest.addEventListener('click', () => testIntents.add(postIntent('start-headphone-test', {})));
  copyTranscript.addEventListener('click', () => {
    const entries = Array.from(shown.values(), (each) => each.entry).sort((one, other) => one.number - other.number);
    copyText(transcriptText(entries), 'Transcript copied.');
  });

  side.addEventListener('scroll', placeSessionMeter);
  webview.postMessage({ type: 'loaded' });
})();
