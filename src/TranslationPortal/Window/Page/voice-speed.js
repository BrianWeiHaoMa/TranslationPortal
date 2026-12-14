'use strict';

// A direction's voice speed (G7, G13): five stops in one Tab stop whose arrows move and choose. Only the speed the host's
// view says is saved shows as chosen, so a refused save leaves the saved speed shown (State: Settings). Saves go through
// the shared ordered saves, so quick choices are saved in the order made and the last one made is the one kept.

// The stops as Settings saves them (Engines/VoiceSpeed.cs), slowest first.
const voiceSpeedStops = ['0.8', '0.9', '1', '1.15', '1.3'];

function makeVoiceSpeedChoice(group, intent, postConfirmedSetting, pendingSettingValue) {
  const buttons = voiceSpeedStops.map((speed) => {
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'seg';
    button.id = group.id + '-' + speed.replace('.', '-');
    button.setAttribute('role', 'radio');
    button.dataset.voiceSpeed = speed;
    button.textContent = speed + '×';
    if (speed === '1') {
      button.setAttribute('aria-label', '1× (normal)');
      button.title = 'Normal';
    }
    return button;
  });
  group.replaceChildren(...buttons);
  let confirmed = null;

  // The speed the next arrow moves from: the newest one asked for while its save waits, otherwise the saved one.
  const current = () => pendingSettingValue(intent) ?? confirmed;

  function sync() {
    const stop = current();
    for (const button of buttons) {
      const speed = button.dataset.voiceSpeed;
      button.setAttribute('aria-checked', String(confirmed !== null && speed === confirmed));
      button.tabIndex = speed === stop || (stop === null && button === buttons[0]) ? 0 : -1;
      button.disabled = confirmed === null;
    }
  }

  function request(proposed) {
    if (confirmed === null || proposed === current()) {
      return;
    }
    postConfirmedSetting(intent, { value: proposed }, sync);
    sync();
  }

  // From the stop the key was pressed on, so after a refused save the arrows go on from where focus stands.
  function targetOf(key, index) {
    switch (key) {
      case 'ArrowRight':
      case 'ArrowDown':
        return buttons[(index + 1) % buttons.length];
      case 'ArrowLeft':
      case 'ArrowUp':
        return buttons[(index - 1 + buttons.length) % buttons.length];
      case 'Home':
        return buttons[0];
      case 'End':
        return buttons[buttons.length - 1];
      default:
        return null;
    }
  }

  for (const [index, button] of buttons.entries()) {
    button.addEventListener('click', () => request(button.dataset.voiceSpeed));
    button.addEventListener('keydown', (event) => {
      if (event.altKey || event.ctrlKey || event.metaKey) {
        return;
      }
      const target = targetOf(event.key, index);
      if (target === null) {
        return;
      }
      event.preventDefault();
      request(target.dataset.voiceSpeed);
      target.focus();
    });
  }

  sync();
  return {
    show(settings) {
      if (typeof settings?.voiceSpeed !== 'string') {
        return;
      }
      confirmed = settings.voiceSpeed;
      sync();
    },
  };
}
