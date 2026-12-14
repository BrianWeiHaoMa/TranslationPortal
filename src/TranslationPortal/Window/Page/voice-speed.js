'use strict';

// A direction's voice speed (G7, G13): five stops chosen as saved-stop-choice.js says.

// The stops as Settings saves them (Engines/VoiceSpeed.cs), slowest first.
const voiceSpeedStops = ['0.8', '0.9', '1', '1.15', '1.3'];

function makeVoiceSpeedChoice(group, intent, postConfirmedSetting, pendingSettingValue) {
  const buttons = voiceSpeedStops.map((speed) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'seg';
    button.id = group.id + '-' + speed.replace('.', '-');
    button.setAttribute('role', 'radio');
    button.dataset.stop = speed;
    button.textContent = speed + '×';
    if (speed === '1') {
      button.setAttribute('aria-label', '1× (normal)');
      button.title = 'Normal';
    }
    return button;
  });
  group.replaceChildren(...buttons);
  return bindSavedStopChoice(buttons, intent, 'voiceSpeed', postConfirmedSetting, pendingSettingValue);
}
