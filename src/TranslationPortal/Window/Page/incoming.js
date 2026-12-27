'use strict';

// The Incoming header switch, Listening indicator, setback banners, and Incoming settings view
// (G13, G14, G15, G21, G25). Session's Incoming card lives in session.js; the call-app chooser in audio-call-app.js.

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
    incomingNow.textContent = (incoming.sameLanguage ? '· shown, not voiced · ' : '· translating · ') + (appName ?? 'the call app');
  } else if (incoming.pending) {
    incomingNow.textContent = '· starting…';
  } else if (incoming.listeningActive) {
    incomingNow.textContent = appName ? '· ' + appName + ' unchanged' : '· listening';
  } else if (appName && incoming.callApp.state === 'unverified') {
    incomingNow.textContent = '· ' + unverifiedApp + ' · ' + appName;
    missing = true;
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

function makeIncomingView(postIntent, postConfirmedSetting, pendingSettingValue, syncSetbacks) {
  const incomingNow = document.getElementById('incoming-now');
  const listeningIndicator = document.getElementById('listening-indicator');
  const listeningSummary = document.getElementById('listening-blocked-summary');
  const listeningCause = document.getElementById('listening-blocked-cause');
  const listeningStateNote = document.getElementById('listening-state-note');
  const switchButtons = Array.from(document.querySelectorAll('.incoming-mode [data-incoming]'));
  const listening = document.getElementById('listening');

  let settings = null;
  let listeningProblem = null;
  // Whether Listening's own banner stands, and whether Incoming's setback names every lack Listening has.
  let listeningBannerShown = false;
  let listeningCovered = false;
  const getSettings = () => settings;
  const focusIncoming = () => switchButtons.find((button) => button.getAttribute('aria-pressed') === 'true');
  const incomingBanners = ['incoming-refusal', 'both-directions-setback'].map((id) => document.getElementById(id));
  // Listening's paused line stands in the header once no banner names its cause: neither its own nor Incoming's.
  const syncListeningCause = () => showListeningCause(listeningBannerShown
    || (listeningCovered && incomingBanners.some((banner) => !banner.hidden)));
  const showRefusal = makeSetback('incoming-refusal', 'Incoming message', {
    focusReturn: focusIncoming,
    onDismiss: () => {
      syncListeningCause();
      syncSetbacks();
    },
  });
  const showListeningSetback = makeSetback('listening-missing', 'Listening message', {
    focusReturn: focusIncoming,
    onDismiss: () => {
      listeningBannerShown = false;
      syncListeningCause();
      syncSetbacks();
    },
  });
  const showDetectionFailure = makeFeedback('incoming-speech-detection-failure', 'Incoming speech detection failure', {
    focusReturn: focusIncoming,
    onDismiss: syncSetbacks,
  });

  // The summary opens the view that fixes the first missing thing; Incoming only when none of them has another home.
  function listeningFix() {
    const item = listeningProblem?.items.find((each) => fixingView(each.lack));
    return item ? fixingView(item.lack, item.offeredBy) : ['incoming-view', 'Settings → Incoming'];
  }

  function showListeningCause(bannerVisible) {
    const blocked = Boolean(listeningProblem) && !bannerVisible;
    const words = blocked ? listeningProblem.items.map((item) => item.says).join(' ') : '';
    if (!blocked && document.activeElement === listeningSummary) {
      focusIncoming()?.focus({ preventScroll: true });
    }
    listeningSummary.hidden = !blocked;
    listeningSummary.title = words;
    listeningSummary.setAttribute('aria-label', words ? 'Listening paused. ' + words + ' Open ' + listeningFix()[1] + '.' : 'Listening paused');
    if (listeningCause.textContent !== words) {
      listeningCause.textContent = words;
    }
    listeningCause.hidden = !blocked;
  }

  listeningSummary.addEventListener('click', () => {
    const item = listeningProblem?.items.find((each) => fixingView(each.lack));
    if (item) openFix(item.lack, item.offeredBy);
    else openMessageView('incoming-view');
  });

  const volumeSlider = document.getElementById('slider-incoming-voice-volume');
  const numericControls = [
    { input: document.getElementById('incoming-pause'), key: 'pauseMilliseconds', intent: 'set-incoming-pause', units: -3, minKey: 'minPauseMilliseconds', maxKey: 'maxPauseMilliseconds', defaultKey: 'defaultPauseMilliseconds', stepDelta: 0.1 },
    { input: document.getElementById('incoming-maximum'), key: 'maximumMilliseconds', intent: 'set-incoming-maximum', units: -3, minKey: 'minMaximumMilliseconds', maxKey: 'maxMaximumMilliseconds', defaultKey: 'defaultMaximumMilliseconds', stepDelta: 1 },
    { input: document.getElementById('incoming-voice-volume'), key: 'voiceVolume', intent: incomingVolumeIntent, units: 2, minKey: 'minVoiceVolume', slider: volumeSlider },
  ].map((config) => new NumericSettingField(config, { postConfirmedSetting, pendingSettingValue }));

  const voiceSpeed = makeVoiceSpeedChoice(
    document.getElementById('incoming-voice-speed'), 'set-incoming-voice-speed', postConfirmedSetting, pendingSettingValue);

  const lagControl = bindConfirmedLagLimit(
    document.getElementById('incoming-lag-limit'),
    'set-incoming-lag-limit',
    getSettings,
    postConfirmedSetting,
    pendingSettingValue);

  for (const button of switchButtons) {
    button.addEventListener('click', () => {
      postIntent('incoming-mode', { mode: button.dataset.incoming });
    });
  }

  bindListeningSwitch(listening, () => settings?.listening, postConfirmedSetting);

  return {
    syncListeningCause,
    show(view) {
      const incoming = view.incoming;
      if (!incoming) {
        return;
      }
      renderIncomingHeader(incoming, incomingNow, listeningIndicator, switchButtons);
      // Both directions turned off together share one banner (both-directions-setback.js).
      showRefusal(bothDirectionsTurnedOff(view) ? null : incoming.setback, {
        currentLacks: incoming.lacks,
        restoredTitle: 'Incoming is ready',
        // Session's engine line speaks for the outgoing profile; Incoming's own profile's languages have no line there.
        setupLine: (lack) => (lack === 'engine-language' && view.profiles?.incomingId ? null : setupLineOfLack(lack)),
        retryAction: !incoming.on && !incoming.pending
          ? { label: 'Turn Incoming on', run: () => postIntent('incoming-mode', { mode: 'on' }) }
          : null,
      });
      listeningProblem = incoming.listeningBlocked;
      // A lack Incoming's setback names, in its own banner or the one for both directions, is said there once, and
      // stays unsaid here after that banner is closed: Listening's banner keeps the lacks that are Listening's alone,
      // and the header's and Session's Listening lines still say the rest (G21, G25).
      const named = new Set((incoming.setback?.items ?? []).filter((item) => item.missing !== false).map((item) => item.lack));
      const ownItems = (listeningProblem?.items ?? []).filter((item) => !named.has(item.lack));
      listeningCovered = Boolean(listeningProblem) && ownItems.length === 0;
      listeningBannerShown = showListeningSetback(ownItems.length > 0 ? { ...listeningProblem, items: ownItems } : null);
      syncListeningCause();
      showDetectionFailure(incoming.speechDetectionFailure
        ? incoming.speechDetectionFailure + (incoming.on ? ' Turn Incoming off and on again to retry capture.' : ' Toggle Listening off and on again to retry capture.')
        : '', { occurrence: incoming.speechDetectionFailure });

      const next = incoming.settings;
      lagControl.show(next, settings);
      voiceSpeed.show(next);
      listening.checked = Boolean(next.listening);
      listening.disabled = false;
      if (listeningStateNote) {
        const note = incomingListeningStateWords(view);
        listeningStateNote.textContent = note;
        listeningStateNote.hidden = note === '';
      }
      for (const control of numericControls) {
        control.show(next);
      }
      settings = next;
    },
  };
}
