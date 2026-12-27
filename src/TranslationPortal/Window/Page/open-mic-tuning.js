'use strict';

// Open mic sensitivity (G9) on Settings → Outgoing: three stops inside Open mic timing, chosen as saved-stop-choice.js
// says. Like the timing fields it stays settable while Push-to-talk dims the group.

// The stops as Settings saves them (Settings/OpenMicSensitivity.cs), least sensitive first.
const openMicSensitivityStops = [
  { value: 'low', words: 'Low' },
  { value: 'normal', words: 'Normal' },
  { value: 'high', words: 'High' },
];

function makeOpenMicSensitivityChoice(timingGroup, postConfirmedSetting, pendingSettingValue) {
  const field = document.createElement('div');
  field.className = 'field';
  const label = document.createElement('span');
  label.className = 'field-label';
  label.id = 'open-mic-sensitivity-label';
  label.textContent = 'Open mic sensitivity';
  const group = document.createElement('div');
  group.className = 'segmented open-mic-sensitivity-choices';
  group.id = 'open-mic-sensitivity';
  group.setAttribute('role', 'radiogroup');
  group.setAttribute('aria-labelledby', label.id);
  group.setAttribute('aria-describedby', 'open-mic-sensitivity-hint');
  const hint = document.createElement('p');
  hint.className = 'hint';
  hint.id = 'open-mic-sensitivity-hint';
  hint.textContent = 'Default: Normal. Background sound starting utterances? Choose Low. Quiet speech missed? Choose High.';

  const buttons = openMicSensitivityStops.map((stop) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'seg';
    button.id = 'open-mic-sensitivity-' + stop.value;
    button.setAttribute('role', 'radio');
    button.dataset.stop = stop.value;
    button.textContent = stop.words;
    return button;
  });
  group.replaceChildren(...buttons);
  field.append(label, group, hint);
  timingGroup.append(field);
  return bindSavedStopChoice(buttons, 'set-open-mic-sensitivity', 'openMicSensitivity', postConfirmedSetting, pendingSettingValue);
}

// Open mic timing meter (G9, G10), below the sensitivity: while Settings → Outgoing shows uncovered, the page tells
// the host its visit; the host sends readings for that visit only. Test timing asks the host to open the microphone
// for the meter alone, in off; while open mic runs, the meter shows that route's own cuts. Every number shown is the
// host's (the page shows only what it was sent), and the status line changes only with the phase, not each reading.

const openMicMeterPhaseWords = {
  listening: 'Listening…',
  speaking: 'Speech detected',
  // The pause or the maximum, whichever comes first, ends the utterance (G9, G10).
  pause: 'Pause: ends when a bar fills',
  failed: 'Detection stopped',
};

// One note before and during a test, so starting one moves nothing.
const openMicMeterTestNote = 'Opens your microphone only while testing. Nothing reaches the call or an engine.';
const openMicMeterNotes = {
  available: openMicMeterTestNote,
  testing: openMicMeterTestNote,
  live: 'Showing open mic as it runs now.',
  'pass-through': 'Not in Pass-through: the call hears your microphone. Switch Outgoing to Off to test.',
  busy: 'Available while Outgoing is Off, and shown live while open mic runs.',
  'no-microphone': 'Choose a microphone in Audio to test.',
};

function buildOpenMicMeter(timingGroup) {
  const field = document.createElement('div');
  field.className = 'field open-mic-meter';
  field.id = 'open-mic-meter';
  field.setAttribute('role', 'group');
  field.setAttribute('aria-label', 'Open mic timing meter');
  const head = document.createElement('div');
  head.className = 'open-mic-meter-head';
  const test = document.createElement('button');
  test.type = 'button';
  test.className = 'btn open-mic-test';
  test.id = 'open-mic-test';
  test.setAttribute('aria-describedby', 'open-mic-meter-note');
  test.setAttribute('aria-pressed', 'false');
  test.textContent = 'Test timing';
  const status = document.createElement('p');
  status.className = 'open-mic-meter-status';
  status.id = 'open-mic-meter-status';
  status.setAttribute('role', 'status');
  head.append(test, status);

  const rows = document.createElement('div');
  rows.className = 'microphone-level open-mic-meter-rows';
  function row(key, words) {
    const name = document.createElement('span');
    name.className = 'open-mic-meter-name';
    name.id = 'open-mic-meter-' + key + '-name';
    name.textContent = words;
    const bar = document.createElement('meter');
    bar.id = 'open-mic-meter-' + key;
    bar.min = 0;
    bar.max = 1;
    bar.value = 0;
    bar.setAttribute('aria-labelledby', name.id);
    const value = document.createElement('span');
    value.className = 'open-mic-meter-value';
    value.id = 'open-mic-meter-' + key + '-value';
    rows.append(name, bar, value);
    return { bar, value };
  }
  const level = row('level', 'Microphone');
  const pause = row('pause', 'Pause');
  const length = row('length', 'Length');
  const last = document.createElement('p');
  last.className = 'hint open-mic-meter-last';
  last.id = 'open-mic-meter-last';
  const note = document.createElement('p');
  note.className = 'hint open-mic-meter-note';
  note.id = 'open-mic-meter-note';
  note.setAttribute('role', 'status');
  field.append(head, rows, last, note);
  timingGroup.append(field);
  return { field, test, status, level, pause, length, last, note };
}

const openMicMeterSeconds = (milliseconds) => (milliseconds / 1000).toFixed(1);

function openMicMeterLastWords(reading) {
  if (!reading.lastCut) return '';
  return 'Last utterance: ' + openMicMeterSeconds(reading.lastLengthMilliseconds) + ' s, ended by '
    + (reading.lastCut === 'maximum' ? 'the maximum length.' : 'its pause.');
}

// Shown means the view is open and nothing covers it: no panel dialog or question over it.
function openMicMeterViewShown(panel) {
  if (panel.hidden || document.visibilityState === 'hidden') return false;
  for (const dialog of document.querySelectorAll('[role="dialog"], [role="alertdialog"]')) {
    if (dialog.checkVisibility()) return false;
  }
  return true;
}

function makeOpenMicTimingMeter(postIntent, reportVisit) {
  const timingGroup = document.getElementById('open-mic-timing');
  const panel = timingGroup.closest('[data-panel]');
  const { field, test, status, level, pause, length, last, note } = buildOpenMicMeter(timingGroup);
  let visitNumber = 0;
  let visit = null;
  let preview = { state: 'no-microphone', visit: null, failure: null };
  let refused = null;
  let settings = null;
  let phase = null;

  // Without a reading the bars rest at zero against the saved lengths; the last cut stays until a reading replaces it.
  function showReading(reading) {
    level.bar.value = reading ? reading.peak : 0;
    const pauseLength = reading ? reading.pauseLengthMilliseconds : settings?.pauseMilliseconds ?? 0;
    const maximum = reading ? reading.maximumMilliseconds : settings?.maximumMilliseconds ?? 0;
    const paused = reading ? reading.pauseMilliseconds : 0;
    const spoken = reading ? reading.speechMilliseconds : 0;
    pause.bar.value = pauseLength > 0 ? paused / pauseLength : 0;
    pause.value.textContent = openMicMeterSeconds(paused) + ' / ' + openMicMeterSeconds(pauseLength) + ' s';
    length.bar.value = maximum > 0 ? spoken / maximum : 0;
    length.value.textContent = openMicMeterSeconds(spoken) + ' / ' + openMicMeterSeconds(maximum) + ' s';
    if (reading) last.textContent = openMicMeterLastWords(reading);
    const nextPhase = reading ? reading.phase : null;
    if (nextPhase !== phase) {
      phase = nextPhase;
      status.textContent = openMicMeterPhaseWords[phase] ?? '';
    }
  }

  function render() {
    const testing = preview.state === 'testing' && visit !== null && preview.visit === visit;
    const running = testing || preview.state === 'live';
    test.textContent = testing ? 'Stop' : 'Test timing';
    test.setAttribute('aria-pressed', String(testing));
    test.disabled = visit === null || !(preview.state === 'available' || testing);
    field.classList.toggle('is-running', running);
    const failure = visit !== null && preview.failureVisit === visit ? preview.failure : null;
    const words = failure || refused || openMicMeterNotes[preview.state];
    if (note.textContent !== words) note.textContent = words;
    if (!running) showReading(null);
  }

  function leave() {
    if (visit === null) return;
    visit = null;
    refused = null;
    reportVisit(null);
  }

  function sync() {
    const shown = openMicMeterViewShown(panel);
    if (shown === (visit !== null)) return;
    if (shown) {
      visit = ++visitNumber;
      reportVisit(visit);
    } else {
      leave();
    }
    // A new visit starts from nothing shown: Directions sends it fresh readings.
    last.textContent = '';
    showReading(null);
    render();
  }

  test.addEventListener('click', () => {
    if (visit === null) return;
    const on = !(preview.state === 'testing' && preview.visit === visit);
    const requested = visit;
    postIntent('open-mic-preview', { on: String(on), visit: String(visit) }, (reason) => {
      if (requested !== visit) return;
      // A switch can win the race with Test timing. Keep that refusal until the mode or visit changes.
      refused = reason;
      render();
    });
  });

  new MutationObserver(sync).observe(document.body, { subtree: true, attributes: true, attributeFilter: ['hidden'] });
  document.addEventListener('visibilitychange', sync);
  // A reload ends the visit; the host also ends it when the next page loads.
  window.addEventListener('pagehide', leave);
  render();

  return {
    received(message) {
      if (message.type === 'view') {
        if (message.openMicPreview?.state !== preview.state) refused = null;
        if (message.openMicPreview?.visit === visit && visit !== null && preview.visit !== visit) last.textContent = '';
        preview = message.openMicPreview ?? preview;
        settings = message.outgoingSettings ?? settings;
        render();
      } else if (message.type === 'open-mic-meter' && message.visit === visit
        && (message.live ? preview.state === 'live' : preview.state === 'testing' && preview.visit === visit)) {
        showReading(message);
      }
    },
  };
}
