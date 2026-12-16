'use strict';

// The page shows only what the host sends it and keeps nothing between runs. It tells the host once it listens and
// sends user actions as intents. A view from the host supplies the mode and saved choices.
// Every text the host sends is put on the page as text, never as markup, so a translation shows exactly as voiced (G18).
(() => {
  const webview = window.chrome && window.chrome.webview;
  const modeButtons = Array.from(document.querySelectorAll('.mode [data-mode]'));
  const outgoingNow = document.getElementById('outgoing-now');
  const setbacks = document.getElementById('setbacks');
  const saveFeedback = document.getElementById('save-feedback');
  const waiting = document.getElementById('waiting');
  const cancel = document.getElementById('cancel');
  const sessionCancelSlot = document.getElementById('session-cancel-slot');
  const dockOpenSession = document.getElementById('dock-open-session');
  const emptyConversation = document.getElementById('empty-conversation');
  const startTest = document.getElementById('start-headphone-test');
  const paneActions = document.getElementById('session-pane-actions');
  const testStatus = document.getElementById('headphone-test-status');
  const transcript = document.getElementById('transcript');
  const transcriptEmpty = document.getElementById('transcript-empty');
  const transcriptPane = document.getElementById('session-view');
  const viewContent = transcriptPane.parentElement;
  const viewMain = document.getElementById('view-main');
  const viewRoot = document.querySelector('.view');
  const side = viewContent.querySelector('.side');
  const liveDock = document.getElementById('live-transcript-dock');
  const sessionMicReading = document.getElementById('session-microphone-reading');
  const speakMeterSlot = document.getElementById('session-speak-meter');
  const viewButtons = Array.from(document.querySelectorAll('.rail [data-view]'));
  const viewPanels = Array.from(document.querySelectorAll('[data-panel]'));

  // Each entry shown, by number: its row, the revision it shows, and that revision as sent.
  const shown = new Map();
  const emptyConversationIntents = new Set();
  const { postConfirmedSetting, pendingSettingValue, confirmedSettingAnswered } = makeSettingSaves(postIntent);
  let nextIntent = 1;
  let activeView = 'session-view';
  let currentMode = 'off';
  let headphoneTestActive = false;
  let dialogShown = false;
  let shownTest = [{ active: false }, null];
  let incomingOn = false;
  let listeningActive = false;
  const audioDevices = makeAudioDevicesView(postIntent);
  const callAppCard = makeCallAppCard(postIntent, fillRemedy, copyToClipboard);
  const engines = makeEnginesView(postIntent, (reason) => session.showModelRefusal(reason));
  const engineFallback = makeEngineFallback(engines, shown, () => activeView, syncSetbacks);
  const profiles = makeProfilesView(postIntent, syncLiveDock);
  const conversationContext = makeConversationContext(postIntent, syncLiveDock);
  const outgoingSettings = makeOutgoingSettingsView(postConfirmedSetting, pendingSettingValue);
  const incoming = makeIncomingView(postIntent, postConfirmedSetting, pendingSettingValue, syncSetbacks);
  const general = makeGeneralView(postIntent);
  const hotkeys = makeHotkeysView(postIntent);
  const voices = makeVoicesView(postIntent, element);
  const session = makeSessionView(postConfirmedSetting, pendingSettingValue, element, engines.downloadModels, postIntent, profiles.languageCode, profiles.languageLabel);
  const sessionStart = makeSessionStart(postIntent);
  const testSwitch = makeHeadphoneTestSwitch(postIntent);
  const quitQuestion = makeQuitQuestion(postIntent);
  const closeToTrayQuestion = makeCloseToTrayQuestion(postIntent);
  const transcriptScroll = makeTranscriptScroll(transcript, shown);
  const sessionEntriesBar = makeSessionEntriesBar(() => transcriptScroll.keepViewport());
  const dockHeight = makeTranscriptDockHeight(viewMain, liveDock, transcriptScroll);
  const dockCollapse = makeTranscriptDockCollapse({ liveDock, viewMain, transcriptPane, transcriptScroll, cancel, shown });
  const transcriptCopy = makeTranscriptCopy({
    element, copyToClipboard, languageName: profiles.languageLabel,
    entries: () => Array.from(shown.values(), (each) => each.entry).sort((one, other) => one.number - other.number),
  });
  const transcriptReplay = makeTranscriptReplay({ shown, postIntent, element, transcriptScroll });
  const transcriptType = makeTranscriptType({ transcriptPane, postIntent });
  const rowControls = { rowCopy: transcriptCopy.rowCopy, rowReplay: transcriptReplay.rowReplay, ...makeTranscriptDelay(element) };
  const transcriptWithdrawal = makeTranscriptWithdrawal({ transcript, shown, transcriptScroll, transcriptCopy, rowControls, session, engineFallback, syncLiveDock, dockHeight, dockCollapse });
  const transcriptClear = makeTranscriptClear({ shown, postIntent, element, focusAfterRemoval: transcriptWithdrawal.focusAfterRemoval });
  const transcriptReadings = makeTranscriptReadings({ transcript, postIntent, transcriptScroll });
  const microphoneMeters = makeMicrophoneMeters((visit) => webview.postMessage({ type: 'microphone-chooser', visit }));
  const openMicMeter = makeOpenMicTimingMeter(postIntent, (visit) => webview.postMessage({ type: 'open-mic-meter-visit', visit }));
  const showOutgoingSetback = makeSetback('refusal', 'Outgoing message', {
    focusReturn: () => modeButtons.find((button) => button.dataset.mode === currentMode),
    onDismiss: syncSetbacks,
  });
  const showBothDirections = makeBothDirectionsSetback(postIntent, {
    focusReturn: () => modeButtons.find((button) => button.dataset.mode === currentMode),
    onDismiss: () => {
      incoming.syncListeningCause();
      syncSetbacks();
    },
  });
  const showTestSetback = makeSetback('headphone-test-refusal', 'headphone test message', {
    focusReturn: () => (startTest.hidden ? testSwitch.element : startTest),
    onDismiss: syncSetbacks,
  });
  const showDetectorFailure = makeFeedback('speech-detection-failure', 'speech detection failure', {
    onDismiss: syncSetbacks,
  });
  const showNote = makeFeedback('note', 'answer');
  const showSaveFeedback = makeSaveFeedback();
  const showConversationFeedback = makeFeedback('conversation-feedback', 'conversation memory feedback', {
    focusReturn: () => emptyConversation,
  });
  let importInFlight = false;

  function postIntent(name, args) {
    const id = nextIntent++;
    webview.postMessage({ type: 'intent', id, name, arguments: args });
    return id;
  }

  // Session's own layout, with the transcript beside its cards; a profile dialog or the Translation context over Session
  // docks the transcript as another view does, beside or below the dialog, so it stays uncovered (G18).
  const dialogOpen = () => profiles.dialogOpen() || conversationContext.inspectorOpen();
  function sessionLaidOut() {
    return activeView === 'session-view' && !dialogOpen();
  }

  function syncLiveDock(preservedFocus = null) {
    const onSession = sessionLaidOut();
    side.hidden = !onSession;
    viewContent.classList.toggle('is-single', !onSession);
    const destination = onSession ? viewContent : liveDock;
    const paneMoves = transcriptPane.parentElement !== destination;
    if (paneMoves) {
      if (onSession) {
        viewContent.prepend(transcriptPane);
      } else {
        liveDock.append(transcriptPane);
      }
    }
    // Show the dock on non-Session views whenever speech can be voiced or heard (G18, G25), and once the run has entries,
    // through every change of mode, so a quick remark in pass-through moves nothing under the pointer.
    const needsDock = !onSession && (
      currentMode === 'translating'
      || headphoneTestActive
      || incomingOn
      || listeningActive
      || shown.size > 0
    );
    const dockMoves = liveDock.hidden === needsDock;
    // The dock narrows the view, whose columns can then stack taller: a control in use and in sight stays in sight.
    const keptInSight = dockMoves && needsDock && document.activeElement !== document.body && window.tpOverlays.inSight(document.activeElement) ? document.activeElement : null;
    liveDock.hidden = !needsDock;
    viewMain.classList.toggle('has-dock', needsDock);
    // The dock rests at one entry under a dialog: it follows the list's end into its new height as a move would.
    const dialogMoves = dialogShown !== dialogOpen();
    dialogShown = dialogOpen();
    if (!dialogShown) dockHeight.rest();
    dockOpenSession.hidden = activeView === 'session-view';
    const cancelSlot = onSession ? sessionCancelSlot : paneActions;
    if (cancel.parentElement !== cancelSlot) {
      cancelSlot.insertBefore(cancel, onSession ? null : dockOpenSession);
    }
    placeSessionMeter();
    const empty = shown.size === 0;
    const callEntry = Array.from(shown.values()).some((each) => !each.entry.isTest);
    sessionStart.transcriptState(empty, callEntry);
    testSwitch.transcriptEmpty(empty);
    window.tpSetupReturn?.transcriptState(callEntry);
    sessionEntriesBar.sync(empty, onSession, callEntry, preservedFocus);
    if (paneMoves || dockMoves || (dialogMoves && needsDock)) {
      if (onSession || needsDock) transcriptScroll.paneShown(false);
      else transcriptScroll.paneHidden();
    }
    dockCollapse.sync(onSession);
    if (dockMoves) window.tpOverlays.followTrigger();
    if (keptInSight && !window.tpOverlays.inSight(keptInSight)) keptInSight.scrollIntoView({ block: 'nearest', container: 'nearest' });
    // A view change, a dialog, or the first entry can hide Session's setup list: a refusal then names its lacks again.
    refitSetbacks();
  }

  // When the cards stack below the transcript, the meter needs the sticky position even before a scroll (G33).
  function placeSessionMeter() {
    window.tpSessionCards.fit();
    if (sessionLaidOut() && side.scrollTop === 0 && getComputedStyle(viewContent).display === 'grid') {
      if (sessionMicReading.parentElement !== speakMeterSlot) {
        speakMeterSlot.append(sessionMicReading);
      }
    } else if (sessionMicReading.parentElement !== viewRoot) {
      const sideTop = side.getBoundingClientRect().top;
      viewRoot.prepend(sessionMicReading);
      if (sessionLaidOut()) {
        side.scrollTop += side.getBoundingClientRect().top - sideTop;
      }
    }
  }

  // `leadsIn`: the press goes on to a control in the view, which a profile dialog left open would cover.
  // `setupLine`: the setup line this lead targets, or null for a view visit that follows whichever unready lines sit there.
  function openView(view, focusPanel = false, leadsIn = false, setupLine = null) {
    const arriving = activeView !== view;
    if (arriving) window.tpNumericDrafts.settle();
    if (arriving && activeView === 'general-view') general.leave();
    // A profile dialog opens over any view and ends with it.
    if (arriving || leadsIn) { profiles.leave(); conversationContext.close(); }
    activeView = view;
    if (view !== 'engines-view') {
      engines.clearEntry();
    }
    if (view !== 'hotkeys-view') {
      hotkeys.leave();
    }
    for (const button of viewButtons) {
      const current = button.dataset.view === view;
      if (current) {
        button.setAttribute('aria-current', 'page');
        // A lead into a view can come while a short rail is scrolled away from its item.
        button.scrollIntoView({ block: 'nearest', inline: 'nearest', container: 'nearest' });
      } else {
        button.removeAttribute('aria-current');
      }
    }
    for (const panel of viewPanels) {
      panel.hidden = panel.dataset.panel !== view;
    }
    window.tpSetupReturn?.opened(view, arriving, setupLine, leadsIn);
    syncLiveDock();
    if (view === 'engines-view') {
      engines.revealKeyVerdict();
    }
    if (arriving && view === 'profiles-view') profiles.entered();
    if (activeView === 'session-view' || !liveDock.hidden) {
      transcriptScroll.paneShown(true);
    }
    window.tpOverlays?.closeChipMenus();
    if (focusPanel) document.getElementById(view).focus();
    microphoneMeters.chooseMicrophoneIn(view === 'audio-devices-view');
  }

  window.tpShell = {
    postConfirmedSetting,
    openView,
    // A press that leaves the view runs whole through this: at once, or after a changed profile draft is let go.
    leaveView: (act) => profiles.whenDraftLetGo(act),
    stopAssigningHotkey: () => hotkeys.leave(),
    startHeadphoneTest,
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
    refitSetbacks();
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
    sessionStart.askHeadphoneTest();
  }

  function showHeadphoneTest(mode, test, settings) {
    const previousPrompt = testStatus.textContent;
    testStatus.hidden = !test.active;
    shownTest = [test, settings];
    testStatus.textContent = headphoneTestPrompt(test, settings, session.pushToTalkWords());
    showTestSetback(test.setback, {
      currentLacks: test.lacks,
      restoredTitle: mode === 'off' ? 'Headphone test requirements are ready' : 'Switch Outgoing to Off to run another headphone test',
      setupLine: setupLineOfLack,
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
    const listening = cableListening(view.virtualMicrophone, mode);
    const headerEffect = outgoingHeaderEffect(mode, outgoing.carriesOwnVoice, headphoneTestActive, listening, outgoing.translatingPending);
    outgoingNow.textContent = '· ' + headerEffect;
    outgoingNow.title = outgoingHeaderTitle(mode, outgoing.carriesOwnVoice, headphoneTestActive, listening, outgoing.translatingPending);
    outgoingNow.className = 'now' + (mode === 'translating' ? ' is-translating' : '') + (ownVoiceHeard ? ' is-own-voice' : '')
      + (mode === 'off' && headphoneTestActive && !outgoing.translatingPending ? ' is-test' : '') + (listening.unused ? ' is-unused' : '');
    const requestedMode = outgoing.setback?.mode;
    const passThrough = requestedMode === 'pass-through';
    const bothTurnedOff = bothDirectionsTurnedOff(view);
    showBothDirections(bothTurnedOff);
    showOutgoingSetback(bothTurnedOff ? null : outgoing.setback, {
      currentLacks: passThrough ? outgoing.passThroughLacks : outgoing.translatingLacks,
      restoredTitle: passThrough ? 'Pass-through is ready' : 'Translating is ready',
      setupLine: setupLineOfLack,
      retryAction: requestedMode && mode !== requestedMode && (passThrough || !outgoing.translatingPending)
        ? { label: passThrough ? 'Switch to Pass-through' : 'Switch to Translating',
            run: () => postIntent('outgoing-mode', { mode: requestedMode }) }
        : null,
    });
    sessionStart.show(view);
    testSwitch.show(view);
    showHeadphoneTest(mode, view.headphoneTest, view.outgoingSettings);
    // Directions decides whether a cancel would act, by the rule the cancel runs on; the page infers nothing (G12).
    session.offer(cancel, Boolean(outgoing.cancelCanAct));
    dockCollapse.cancelOffered(Boolean(outgoing.cancelCanAct));
    session.offer(emptyConversation, canEmptyConversation(view));
    showDetectorFailure(outgoing.speechDetectionFailure
      ? outgoing.speechDetectionFailure + ' Use Cancel speech to retry capture.'
      : '', { occurrence: outgoing.speechDetectionFailure });
    incoming.show(view);
    session.show(view);
    sessionEntriesBar.sync();
    syncSetbacks();

    window.tpSelectionConfirmations.preparing(view.engine.preparingSubject);
    engines.show(view);
    engineFallback.show(view);
    profiles.show(view);
    transcriptCopy.show(view);
    outgoingSettings.show(view);
    general.show(view);
    audioDevices.show(view);
    hotkeys.showHeadphones(view.headphones.present);
    callAppCard.show(view);
    microphoneMeters.show(view.microphoneMeter);
    waiting.hidden = true;
  }

  function showAnswer(answer) {
    if (general.exportAnswered(answer) || general.importAnswered(answer) || general.aboutAnswered(answer)) {
      return;
    }
    if (confirmedSettingAnswered(answer) || profiles.answer(answer) || outgoingSettings.answer(answer) || callAppCard.answer(answer) || session.answer(answer) || general.answer(answer)) {
      if (!answer.accepted && !saveFeedback.hidden) {
        saveFeedback.scrollIntoView({ block: 'nearest' });
      }
      return;
    }
    if (audioDevices.answer(answer) || engines.answer(answer) || hotkeys.answer(answer) || voices.answer(answer) || quitQuestion.answered(answer) || closeToTrayQuestion.answered(answer) || conversationContext.answered(answer) || transcriptReadings.answered(answer) || transcriptType.answered(answer)) {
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

  // Shows the entry unless a later revision of it is already shown, then acknowledges the revision the page shows: the
  // acknowledgment follows the document showing it, so nothing is voiced that the page does not show (G18).
  function showEntry(entry) {
    const current = shown.get(entry.number);
    if (current && current.revision > entry.revision) {
      return;
    }
    if (!current || current.revision < entry.revision) {
      const previousScroll = transcript.scrollTop;
      // A keyboard user on this entry's Copy or delay keeps it through the revision: the new row takes both buttons.
      const focused = current?.row.contains(document.activeElement) ? document.activeElement : null;
      const row = buildTranscriptRow(entry, rowControls, current?.row, element);
      if (current) {
        current.row.replaceWith(row);
        if (focused && row.contains(focused)) {
          // Without scrolling: the list's position is transcript-scroll.js's to decide.
          focused.focus({ preventScroll: true });
        }
      } else {
        const later = Array.from(transcript.children).find((other) => Number(other.dataset.number) > entry.number);
        transcript.insertBefore(row, later || null);
      }
      shown.set(entry.number, { revision: entry.revision, row, entry });
      session.showEntry(entry);
      engineFallback.refresh();
      const emptyFocus = !transcriptEmpty.hidden && transcriptEmpty.contains(document.activeElement) ? document.activeElement : null;
      transcriptEmpty.hidden = true;
      transcript.hidden = false;
      transcriptCopy.offer();
      syncLiveDock(emptyFocus);
      // The text to be voiced can precede newer captures: reveal it, or pin it under a list the reader scrolled up.
      transcriptScroll.reveal(row, entry, current, previousScroll);
      dockCollapse.entryShown(entry);
    }
    dockHeight.fit();
    // Last before acknowledging, once the dock has its height: a popover over the row, the strip or the collapsed bar closes (G18).
    window.tpOverlays?.closeOver([shown.get(entry.number).row, document.getElementById('transcript-pinned'), document.getElementById('dock-minimized')]);
    webview.postMessage({ type: 'acknowledged', number: entry.number, revision: entry.revision });
  }

  if (!webview) {
    waiting.textContent = 'This page runs inside TranslationPortal.';
    return;
  }

  webview.addEventListener('message', (event) => {
    const message = event.data;
    if (message.type === 'view') {
      engineStates.showView(message);
      showView(message);
      voices.show(message);
    } else if (message.type === 'answer') {
      sessionStart.answered(message);
      showAnswer(message);
    } else if (message.type === 'save-feedback') {
      showSaveFeedback(message);
    } else if (message.type === 'cloud-key') {
      engineStates.showKey(message);
      engines.showKey(message);
      session.showKey(message);
      sessionStart.refresh();
      sessionEntriesBar.sync();
      engineFallback.refresh();
    } else if (message.type === 'local-models') {
      engineStates.showModels(message);
      engines.showModels(message);
      engineFallback.showModels(message);
      session.showModels(message);
      sessionStart.refresh();
      sessionEntriesBar.sync();
    } else if (message.type === 'hotkeys') {
      hotkeys.show(message);
      session.showHotkeys(message);
      sessionStart.showHotkeys(message);
      sessionEntriesBar.sync();
      // A reassigned push-to-talk key rewords a waiting test's prompt; no new view follows it.
      testStatus.textContent = headphoneTestPrompt(...shownTest, session.pushToTalkWords());
      outgoingSettings.showHotkeys(message);
    } else if (message.type === 'settings-import') {
      // An import's comparison keeps its precedence: one arriving late ends a profile dialog opened meanwhile.
      if (message.pending) profiles.leave();
      general.showImport(message);
    } else if (message.type === 'conversation-emptied') {
      window.tpSelectionConfirmations.cleared(message.subject, message.text, message.clause);
    } else if (message.type === 'entry') {
      showEntry(message);
    } else if (message.type === 'microphone-level') {
      microphoneMeters.read(message);
    } else if (message.type === 'ready-engine') {
      openEngineToReady(message.engine);
    }
    window.tpSessionCards.fit();
    for (const part of [window.tpShellReach, window.tpSetupReturn, transcriptWithdrawal, transcriptClear, transcriptReadings, transcriptReplay, transcriptType, quitQuestion, closeToTrayQuestion, conversationContext, openMicMeter]) part.received(message);
  });

  for (const button of modeButtons) {
    button.addEventListener('click', () => {
      postIntent('outgoing-mode', { mode: button.dataset.mode });
    });
  }

  for (const button of viewButtons) {
    button.addEventListener('click', () => window.tpShell.leaveView(() => openView(button.dataset.view)));
  }

  cancel.addEventListener('click', () => postIntent('cancel', {}));
  document.getElementById('virtual-microphone-rail').addEventListener('click', () => window.tpShell.leaveView(() => {
    openView('audio-devices-view');
    const heading = document.getElementById('virtual-microphone-heading');
    heading.focus({ preventScroll: true });
    heading.scrollIntoView({ block: 'start' });
  }));
  dockOpenSession.addEventListener('click', () => window.tpShell.leaveView(() => openView('session-view')));
  emptyConversation.addEventListener('click', () => emptyConversationIntents.add(postIntent('empty-conversation', {})));
  startTest.addEventListener('click', startHeadphoneTest);

  side.addEventListener('scroll', placeSessionMeter);
  window.addEventListener('resize', placeSessionMeter);
  new ResizeObserver(syncSetbacks).observe(setbacks);
  webview.postMessage({ type: 'loaded' });
})();
