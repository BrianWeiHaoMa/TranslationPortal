'use strict';

// What this PC still lacks to translate, as Session's setup list says it, from the view alone (G21). General's lines after
// an import come from here too, so both lists show the same lacks in the same words. Each line's lack opens its view
// through setbacks.js fixingView; engineStates gives the word a stored but unchecked key carries.
function setupLines(view) {
  const cable = view.virtualMicrophone;
  const devicesReady = view.microphone.present && view.headphones.present;
  const missingDevices = ['microphone', 'headphones']
    .filter(lack => !view[lack].present).map(lack => setupLackWords(view, lack));
  const languageMismatch = view.outgoing.translatingLacks.includes('engine-language');
  const engineReady = engineStates.isReady(view.engine.name);
  // Lead with a language mismatch even before models download, so setup never recommends downloading an incompatible engine (G4, G21).
  const fixLanguages = languageMismatch;
  const languageLack = fixLanguages ? languageLackOf(view, 'outgoing') : null;
  // A key that could not be checked still readies the engine (G3, G21); the row says so in the engine's own word.
  const caution = engineReady ? engineStates.caution(view.engine.name) : '';
  const engineState = engineReady ? caution || 'Ready'
    : (view.engine.unreadyReason ?? engineStates.find(view.engine.name)?.notReady ?? 'Not ready');
  const profile = view.profiles.items.find(item => item.id === view.profiles.selectedId);
  const profilePrompt = view.profiles.items.length ? 'Choose a profile' : 'Create a profile';
  // The engine leads: its download is the one long wait, and the rest can be set up beside it.
  return [
    { id: 'engine', label: 'Engine', ready: engineReady && !languageMismatch,
      detail: fixLanguages ? setupLackWords(view, 'engine-language')
        + (languageLack?.offeredByLabel ? ' · ' + languageLack.offeredByLabel + ' offers it' : '') : engineState,
      caution: !fixLanguages && Boolean(caution),
      lack: fixLanguages ? 'engine-language' : 'engine-not-ready', offeredBy: languageLack?.offeredBy ?? null },
    { id: 'devices', label: 'Microphone & headphones', ready: devicesReady,
      detail: devicesReady ? 'Ready' : missingDevices.join(' · '), lack: view.microphone.present ? 'headphones' : 'microphone',
      windowsDefaults: windowsDefaultsOffered(view) },
    { id: 'profile', label: 'Profile', ready: Boolean(profile),
      detail: profile ? 'Ready · ' + profile.name : profilePrompt, lack: 'profile' },
    // Installed is not yet set up: the call app still has to record from it, by the name Windows gives it (G20, P1, N1).
    { id: 'virtual-microphone', label: 'Virtual microphone', ready: cable.present,
      detail: cable.present ? 'Installed · set ' + (cable.name || 'the virtual microphone') + ' in your call app' : cable.remedy,
      lack: 'virtual-microphone', address: virtualCableDownload(cable) },
  ];
}

// Neither device is chosen and Windows names a usable default of each, so one action can choose both; the host checks again
// when it saves, and never chooses them by itself.
function windowsDefaultsOffered(view) {
  return view.microphone.name === null && view.headphones.name === null
    && Boolean(view.microphone.windowsDefault?.usable) && Boolean(view.headphones.windowsDefault?.usable);
}

// A device as Session and the setup lines name it: Windows' default with the device it opens now, else the saved name.
function deviceShownName(device) {
  const followed = device.windowsDefault;
  return followed?.chosen && followed.now ? device.name + ' (now: ' + followed.now + ')' : device.name;
}

// VB-CABLE's own page, from the host's words, while no VB-CABLE device is listed at all; null once one is listed, even
// turned off, because then the fix is in Windows' sound settings, which Audio explains (G20, P1).
function virtualCableDownload(cable) {
  return !cable.present && !cable.cableListed ? webAddressOf(cable) : null;
}

// Session shows its setup list while a line is unready, except while translating or testing, when the transcript leads.
function setupListShown(view, lines = setupLines(view)) {
  return !view.headphoneTest.active && view.outgoing.mode !== 'translating' && lines.some(line => !line.ready);
}

// The first unready setup line the user can act on now. A local download already running (of any set) is passed over,
// since nothing there needs the user until it finishes or fails; every other unready engine state (not started, paused, failed, missing
// cloud key, lacking language) stays actionable. The engine line itself stays unready meanwhile (G21).
function actionableSetupLine(view, lines = setupLines(view)) {
  return lines.find(line => !line.ready
    && !(line.id === 'engine' && line.lack === 'engine-not-ready' && engineStates.isReadiedByDownload(view.engine.name))) ?? null;
}

// The headphone test needs no virtual microphone (G29): while it is the only line unready and the test lacks nothing,
// the private test leads instead of the cable's own steps.
function headphoneTestLeads(view, lines = setupLines(view)) {
  const unready = lines.filter(line => !line.ready);
  return view.outgoing.mode === 'off' && !view.headphoneTest.active && view.headphoneTest.lacks.length === 0
    && unready.length === 1 && unready[0].id === 'virtual-microphone';
}

// Session's one primary button: the first visible button of the first actionable setup row, the empty transcript's
// headphone test while it leads (after a test, the cable's own button again), and Start translating alone once every
// row is ready.
function syncSessionPrimary(readiness, lines, view) {
  const startTest = document.getElementById('start-headphone-test');
  const testLeads = headphoneTestLeads(view, lines) && !startTest.hidden;
  const lead = testLeads ? null : actionableSetupLine(view, lines)?.id ?? null;
  for (const row of readiness.querySelectorAll('li')) {
    const isFirst = !readiness.hidden && row.dataset.setupLine === lead;
    let picked = false;
    for (const button of row.querySelectorAll('button')) {
      const primary = isFirst && !picked && !button.hidden;
      button.classList.toggle('btn-primary', primary);
      if (primary) picked = true;
    }
  }
  startTest.classList.toggle('btn-primary', testLeads);
  const startCall = document.getElementById('start-call');
  if (startCall) {
    startCall.classList.toggle('btn-primary', !startCall.hidden && lines.every(line => line.ready));
  }
}

// The setup line that names a lack while it is missing, for a refusal that gives way to Session's list; none for a lack the
// list never names (a call app, a capture failure). The engine line names the outgoing profile's language mismatch only.
function setupLineOfLack(lack) {
  switch (lack) {
    case 'microphone':
    case 'headphones':
      return 'devices';
    case 'engine-not-ready':
    case 'engine-language':
      return 'engine';
    case 'profile':
    case 'virtual-microphone':
      return lack;
    default:
      return null;
  }
}

// One lack in the words Session's setup list says it, for a line or a status box's title (G21). A title leaves the
// device's name to the line under it.
function setupLackWords(view, lack, named = true) {
  switch (lack) {
    case 'microphone':
    case 'headphones': {
      const device = view[lack];
      const label = lack === 'microphone' ? 'Microphone' : 'Headphones';
      if (!device.name) return label + ' not chosen';
      // Windows' default says which of its three causes leaves it missing, in the host's words.
      if (device.windowsDefault?.chosen && device.windowsDefault.says) {
        return named ? label + ': ' + device.windowsDefault.says : label + ' missing';
      }
      return named ? label + ': ' + device.name + ' is not connected' : label + ' not connected';
    }
    case 'virtual-microphone':
      return 'Virtual microphone missing';
    case 'profile':
      return view.profiles.items.length ? 'No profile chosen' : 'No profile yet';
    case 'engine-language':
      return languageLackOf(view, 'outgoing')?.lacks ?? view.engine.label + ' lacks a profile language';
    case 'engine-not-ready':
      return engineStates.key(view.engine.name)?.unreadable ? engineStates.cause(view.engine.name) : 'Engine not ready';
    default:
      return 'Setup incomplete';
  }
}

// Every lack the headphone test has, in the setup list's own order and words (G21, G29).
const testLackOrder = ['engine-not-ready', 'engine-language', 'microphone', 'headphones', 'profile'];
function headphoneTestReason(view) {
  const lacks = view?.headphoneTest?.lacks ?? [];
  if (!lacks.length) return '';
  const ordered = [...new Set(lacks)].sort((one, other) => {
    const a = testLackOrder.indexOf(one);
    const b = testLackOrder.indexOf(other);
    return (a < 0 ? testLackOrder.length : a) - (b < 0 ? testLackOrder.length : b);
  });
  return 'Test needs: ' + ordered.map(lack => setupLackWords(view, lack)).join(' · ');
}

// Only a chosen app that Incoming lacks gets a line, including when Windows cannot verify its process tree (G21).
function callAppSetupLine(view) {
  const callApp = view.incoming?.callApp;
  const lacks = view.incoming?.lacks ?? [];
  if (!callApp?.path) {
    return null;
  }
  const name = callApp.name || 'The chosen call app';
  if (lacks.includes('call-app-unverified')) {
    return { id: 'call-app', label: 'Call app', ready: false, detail: name + ' · ' + unverifiedApp + ' · Refresh on Audio',
      lack: 'call-app-unverified' };
  }
  if (lacks.includes('call-app-started-translation-portal')) {
    return { id: 'call-app', label: 'Call app', ready: false, detail: name + ' started TranslationPortal',
      lack: 'call-app-started-translation-portal' };
  }
  if (lacks.includes('call-app-not-running')) {
    return { id: 'call-app', label: 'Call app', ready: false, detail: name + ' is not running', lack: 'call-app-not-running' };
  }
  return null;
}
