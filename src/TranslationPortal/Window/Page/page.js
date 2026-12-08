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
  const engineReadiness = document.getElementById('engine-readiness');
  const engineKind = document.getElementById('engine-kind');
  const setbacks = document.getElementById('setbacks');
  const saveFeedback = document.getElementById('save-feedback');
  const waiting = document.getElementById('waiting');
  const cancel = document.getElementById('cancel');
  const sessionCancelSlot = document.getElementById('session-cancel-slot');
  const dockOpenSession = document.getElementById('dock-open-session');
  const emptyConversation = document.getElementById('empty-conversation');
  const startTest = document.getElementById('start-headphone-test');
  const startTestLabel = document.getElementById('start-headphone-test-label');
  const paneActions = document.getElementById('session-pane-actions');
  const emptyActions = document.getElementById('transcript-empty-actions');
  const testStatus = document.getElementById('headphone-test-status');
  const transcript = document.getElementById('transcript');
  const transcriptEmpty = document.getElementById('transcript-empty');
  const copyTranscript = document.getElementById('copy-transcript');
  const transcriptPane = document.getElementById('session-view');
  const viewContent = transcriptPane.parentElement;
  const viewMain = document.getElementById('view-main');
  const viewRoot = document.querySelector('.view');
  const side = viewContent.querySelector('.side');
  const liveDock = document.getElementById('live-transcript-dock');
  const sessionMicReading = document.getElementById('session-microphone-reading');
  const speakMeterSlot = document.getElementById('session-speak-meter');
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
  const latestCopies = new WeakMap();
  const emptyConversationIntents = new Set();
  const { postConfirmedSetting, pendingSettingValue, confirmedSettingAnswered } = makeSettingSaves(postIntent);
  let nextIntent = 1;
  let activeView = 'session-view';
  let lastSettingsView = 'outgoing-view';
  let currentMode = 'off';
  let headphoneTestActive = false;
  let shownTest = [{ active: false }, null];
  let incomingOn = false;
  let listeningActive = false;
  const audioDevices = makeAudioDevicesView(postIntent, fillRemedy, copyToClipboard);
  const engines = makeEnginesView(postIntent);
  const profiles = makeProfilesView(postIntent);
  const outgoingSettings = makeOutgoingSettingsView(postConfirmedSetting, pendingSettingValue);
  const incoming = makeIncomingView(postIntent, postConfirmedSetting, pendingSettingValue, syncSetbacks);
  const general = makeGeneralView(postIntent);
  const hotkeys = makeHotkeysView(postIntent);
  const voices = makeVoicesView(postIntent, element);
  const session = makeSessionView(postConfirmedSetting, pendingSettingValue, element, engines.downloadModels);
  const quitQuestion = makeQuitQuestion(postIntent);
  const microphoneMeters = makeMicrophoneMeters((visit) => webview.postMessage({ type: 'microphone-chooser', visit }));
  const showOutgoingSetback = makeSetback('refusal', 'Outgoing message', {
    focusReturn: () => modeButtons.find((button) => button.dataset.mode === currentMode),
    onDismiss: syncSetbacks,
  });
  const showBothDirections = makeBothDirectionsSetback(postIntent, {
    focusReturn: () => modeButtons.find((button) => button.dataset.mode === currentMode),
    onDismiss: syncSetbacks,
  });
  const showTestSetback = makeSetback('headphone-test-refusal', 'headphone test message', {
    focusReturn: () => startTest,
    onDismiss: syncSetbacks,
  });
  const showDetectorFailure = makeFeedback('speech-detection-failure', 'speech detection failure', {
    onDismiss: syncSetbacks,
  });
  const showNote = makeFeedback('note', 'answer');
  const showSaveFeedback = makeSaveFeedback();
  const showConversationFeedback = makeFeedback('conversation-feedback', 'recent conversation feedback', {
    focusReturn: () => emptyConversation,
  });
  let importInFlight = false;

  function postIntent(name, args) {
    const id = nextIntent++;
    webview.postMessage({ type: 'intent', id, name, arguments: args });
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
    const dockMoves = liveDock.hidden === needsDock;
    liveDock.hidden = !needsDock;
    viewMain.classList.toggle('has-dock', needsDock);
    dockOpenSession.hidden = onSession;
    const cancelSlot = onSession ? sessionCancelSlot : paneActions;
    if (cancel.parentElement !== cancelSlot) {
      cancelSlot.insertBefore(cancel, onSession ? null : dockOpenSession);
    }
    placeSessionMeter();
    placeHeadphoneTestButton();
    if (dockMoves) window.tpOverlays.followTrigger();
  }

  // When the cards stack below the transcript, the meter needs the sticky position even before a scroll (G33).
  function placeSessionMeter() {
    window.tpSessionCards.fit();
    if (activeView === 'session-view' && side.scrollTop === 0 && getComputedStyle(viewContent).display === 'grid') {
      if (sessionMicReading.parentElement !== speakMeterSlot) {
        speakMeterSlot.append(sessionMicReading);
      }
    } else if (sessionMicReading.parentElement !== viewRoot) {
      const sideTop = side.getBoundingClientRect().top;
      viewRoot.prepend(sessionMicReading);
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
        paneActions.prepend(startTest);
      }
      startTest.className = 'btn btn-small';
      startTestLabel.textContent = 'Test in headphones';
    }
  }

  function openView(requested, focusPanel = false) {
    const view = requested === 'settings' ? lastSettingsView : requested;
    if (activeView !== view) {
      if (activeView === 'general-view') general.leave();
      if (activeView === 'profiles-view') profiles.leave();
    }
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
        if (settingsHeader.contains(button)) {
          button.scrollIntoView({ block: 'nearest', inline: 'nearest', container: 'nearest' });
        }
      } else {
        button.removeAttribute('aria-current');
      }
    }
    for (const panel of viewPanels) {
      panel.hidden = panel.dataset.panel !== view;
    }
    syncLiveDock();
    if (isSettings) settingsHeader.scrollIntoView({ block: 'nearest', container: 'nearest' });
    if (view === 'engines-view') {
      engines.revealKeyVerdict();
    }
    if (activeView === 'session-view' || !liveDock.hidden) {
      const pendingTranslation = transcript.querySelector('.entry:has(.outcome.pending) .voiced-text');
      if (pendingTranslation) {
        revealTranslation(pendingTranslation);
      } else {
        transcript.scrollTop = transcript.scrollHeight;
      }
    }
    if (window.tpOverlays) {
      window.tpOverlays.closeChipMenus();
    }
    if (focusPanel) document.getElementById(view).focus();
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

  function syncSetbacks() {
    const hidden = !setbacks.querySelector(':scope > :not([hidden])');
    if (hidden && document.activeElement === setbacks) {
      focusMessageReturn();
    }
    setbacks.hidden = hidden;
    if (!hidden && setbacks.scrollHeight > setbacks.clientHeight) {
      setbacks.tabIndex = 0;
    } else {
      setbacks.removeAttribute('tabindex');
    }
    window.tpSessionCards.fit();
  }

  function startHeadphoneTest() {
    postIntent('start-headphone-test', {});
  }

  function showHeadphoneTest(mode, test, settings) {
    const previousPrompt = testStatus.textContent;
    startTest.hidden = mode !== 'off' || test.active || test.lacks.length > 0;
    startTest.disabled = startTest.hidden;
    cancel.disabled = mode !== 'translating' && !test.active;
    testStatus.hidden = !test.active;
    shownTest = [test, settings];
    testStatus.textContent = headphoneTestPrompt(test, settings, session.pushToTalkWords());
    showTestSetback(test.setback, {
      currentLacks: test.lacks,
      restoredTitle: mode === 'off' ? 'Headphone test requirements are ready' : 'Switch Outgoing to Off to run another headphone test',
      retryAction: mode === 'off' && !test.active
        ? { label: 'Start another test', run: startHeadphoneTest }
        : null,
    });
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
    syncLiveDock();
    for (const button of modeButtons) {
      button.disabled = false;
      button.setAttribute('aria-pressed', String(button.dataset.mode === mode));
    }
    const ownVoiceHeard = mode === 'pass-through' || (mode === 'translating' && outgoing.carriesOwnVoice);
    outgoingNow.textContent = '· ' + (mode === 'translating' && ownVoiceHeard ? 'call also hears your own voice' : nowWords[mode]);
    outgoingNow.className = 'now' + (mode === 'translating' ? ' is-translating' : '') + (ownVoiceHeard ? ' is-own-voice' : '');
    const requestedMode = outgoing.setback?.mode;
    const passThrough = requestedMode === 'pass-through';
    const bothTurnedOff = bothDirectionsTurnedOff(view);
    showBothDirections(bothTurnedOff);
    showOutgoingSetback(bothTurnedOff ? null : outgoing.setback, {
      currentLacks: passThrough ? outgoing.passThroughLacks : outgoing.translatingLacks,
      restoredTitle: passThrough ? 'Pass-through is ready' : 'Translating is ready',
      retryAction: requestedMode && mode !== requestedMode
        ? { label: passThrough ? 'Switch to Pass-through' : 'Switch to Translating',
            run: () => postIntent('outgoing-mode', { mode: requestedMode }) }
        : null,
    });
    showHeadphoneTest(mode, view.headphoneTest, view.outgoingSettings);
    emptyConversation.disabled = false;
    showDetectorFailure(outgoing.speechDetectionFailure
      ? outgoing.speechDetectionFailure + (mode === 'off' ? ' Start another headphone test.' : ' Use Cancel to retry capture.')
      : '', { occurrence: outgoing.speechDetectionFailure });
    incoming.show(view);
    session.show(view);
    syncSetbacks();

    window.tpSelectionConfirmations.preparing(view.engine.preparingSubject);
    engineIcon.className = 'icon ' + (view.engine.isLocal ? 'i-engine' : 'i-cloud');
    engineName.textContent = view.engine.label;
    engineReadiness.hidden = view.engine.ready;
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
    if (general.exportAnswered(answer) || general.importAnswered(answer)) {
      return;
    }
    if (confirmedSettingAnswered(answer) || profiles.answer(answer) || outgoingSettings.answer(answer) || incoming.answer(answer) || general.answer(answer)) {
      if (!answer.accepted && !saveFeedback.hidden) {
        saveFeedback.scrollIntoView({ block: 'nearest' });
      }
      return;
    }
    if (audioDevices.answer(answer) || engines.answer(answer) || hotkeys.answer(answer) || voices.answer(answer) || quitQuestion.answered(answer)) {
      return;
    }
    if (emptyConversationIntents.delete(answer.id)) {
      // Done goes to a toast; a refusal stays in the Recent conversation card until dismissed.
      showConversationFeedback(answer.accepted ? '' : answer.reason, { error: true, occurrence: answer.id });
      if (answer.accepted) {
        window.tpToasts.show('conversation', answer.reason);
      }
      return;
    }
    if (!answer.coveredBySetback) {
      showNote(answer.accepted ? '' : answer.reason, { error: true, occurrence: answer.id });
    }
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

  // A labelled button says the result in its label; an icon button (an entry's) swaps its icon and keeps its name in its title.
  function copyText(button, text) {
    const label = button.querySelector('span');
    const action = button.dataset.copyAction;
    function restoreAction() {
      if (label) {
        label.textContent = 'Copy';
        button.removeAttribute('title');
      } else {
        button.title = action;
      }
      button.setAttribute('aria-label', action);
      button.classList.remove('is-error', 'is-copied');
    }
    restoreAction();
    const write = Symbol();
    latestCopies.set(button, write);
    copyToClipboard(text, 'Copied', (words, failed, reason) => {
      if (latestCopies.get(button) !== write) {
        return;
      }
      if (label) {
        label.textContent = words;
      }
      button.setAttribute('aria-label', action + '. ' + words + (failed ? ' ' + reason : ''));
      if (failed) {
        latestCopies.delete(button);
        button.title = reason;
        button.classList.add('is-error');
      } else {
        if (!label) {
          button.title = words;
        }
        button.classList.add('is-copied');
        setTimeout(() => {
          if (latestCopies.get(button) === write) {
            latestCopies.delete(button);
            restoreAction();
          }
        }, 1500);
      }
    });
  }

  function revealTranslation(line) {
    line.scrollIntoView({ block: 'start', container: 'nearest' });
    line.scrollIntoView({ block: 'nearest' });
    // The scroll position snaps to whole pixels, which can leave a fraction of the line's start above the transcript.
    const above = transcript.getBoundingClientRect().top + transcript.clientTop - line.getBoundingClientRect().top;
    if (above > 0) {
      transcript.scrollTop -= Math.ceil(above);
    }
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
      const entryCopy = current?.row.querySelector('.entry-copy');
      const refocus = entryCopy === document.activeElement;
      const row = buildTranscriptRow(entry, copyText, entryCopy, element);
      if (current) {
        // A keyboard user on this entry's Copy keeps it through the revision.
        current.row.replaceWith(row);
        if (refocus) {
          entryCopy.focus();
        }
      } else {
        const later = Array.from(transcript.children).find((other) => Number(other.dataset.number) > entry.number);
        transcript.insertBefore(row, later || null);
      }
      shown.set(entry.number, { revision: entry.revision, row, entry });
      transcriptEmpty.hidden = true;
      transcript.hidden = false;
      copyTranscript.disabled = false;
      // Close any fixed chip menu and unhide the non-Session dock before scrolling and acknowledging so the text to be voiced is unobstructed (G18).
      if (window.tpOverlays) {
        window.tpOverlays.closeChipMenus();
      }
      syncLiveDock();
      // The text to be voiced can precede newer captures. Reveal it inside the transcript and any clipping ancestors.
      const translation = row.querySelector('.voiced-text');
      const justStartedVoicing = current?.entry.delayMilliseconds === null && entry.delayMilliseconds !== null;
      if (translation && (!current?.row.querySelector('.voiced-text') || justStartedVoicing)) {
        revealTranslation(translation);
      } else if (translation && current && current.row.querySelector('.voiced-text').textContent === translation.textContent && translation.offsetHeight > transcript.clientHeight) {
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
      showSaveFeedback(message);
    } else if (message.type === 'gemini-key') {
      engines.showKey(message);
    } else if (message.type === 'local-models') {
      engines.showModels(message);
      session.showModels(message);
    } else if (message.type === 'hotkeys') {
      hotkeys.show(message);
      session.showHotkeys(message);
      // A reassigned push-to-talk key rewords a waiting test's prompt; no new view follows it.
      testStatus.textContent = headphoneTestPrompt(...shownTest, session.pushToTalkWords());
      outgoingSettings.showHotkeys(message);
    } else if (message.type === 'settings-import') {
      general.showImport(message);
    } else if (message.type === 'conversation-emptied') {
      window.tpSelectionConfirmations.cleared(message.subject, message.text, message.clause);
    } else if (message.type === 'entry') {
      showEntry(message);
    } else if (message.type === 'microphone-level') {
      microphoneMeters.read(message);
    } else if (message.type === 'quit-question') {
      quitQuestion.ask(message);
    }
    window.tpSessionCards.fit();
  });

  for (const button of modeButtons) {
    button.addEventListener('click', () => {
      postIntent('outgoing-mode', { mode: button.dataset.mode });
    });
  }

  for (const button of viewButtons) {
    button.addEventListener('click', () => openView(button.dataset.view));
  }

  cancel.addEventListener('click', () => postIntent('cancel', {}));
  document.getElementById('virtual-microphone-rail').addEventListener('click', () => {
    openView('audio-devices-view');
    const heading = document.getElementById('virtual-microphone-heading');
    heading.focus({ preventScroll: true });
    heading.scrollIntoView({ block: 'start' });
  });
  dockOpenSession.addEventListener('click', () => openView('session-view'));
  emptyConversation.addEventListener('click', () => emptyConversationIntents.add(postIntent('empty-conversation', {})));
  startTest.addEventListener('click', startHeadphoneTest);
  copyTranscript.addEventListener('click', () => {
    const entries = Array.from(shown.values(), (each) => each.entry).sort((one, other) => one.number - other.number);
    copyText(copyTranscript, transcriptText(entries));
  });

  side.addEventListener('scroll', placeSessionMeter);
  window.addEventListener('resize', placeSessionMeter);
  new ResizeObserver(syncSetbacks).observe(setbacks);
  webview.postMessage({ type: 'loaded' });
})();
