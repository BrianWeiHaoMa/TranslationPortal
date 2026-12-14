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
