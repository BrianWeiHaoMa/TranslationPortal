'use strict';

// A setting chosen from a few stops (each direction's voice speed, open mic sensitivity): one Tab stop whose arrows move
// and choose. Only the stop the host's view says is saved shows as chosen, so a refused save leaves the saved stop shown
// (State: Settings). Saves go through the shared ordered saves, so quick choices are saved in the order made and the
// last one made is the one kept.

// `buttons` are the stops in order, each naming its saved value in `data-stop`; `settingKey` names that value in the
// host's settings view.
function bindSavedStopChoice(buttons, intent, settingKey, postConfirmedSetting, pendingSettingValue) {
  let confirmed = null;

  // The stop the next arrow moves from: the newest one asked for while its save waits, otherwise the saved one.
  const current = () => pendingSettingValue(intent) ?? confirmed;

  function sync() {
    const stop = current();
    for (const button of buttons) {
      const value = button.dataset.stop;
      button.setAttribute('aria-checked', String(confirmed !== null && value === confirmed));
      button.tabIndex = value === stop || (stop === null && button === buttons[0]) ? 0 : -1;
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
    button.addEventListener('click', () => request(button.dataset.stop));
    button.addEventListener('keydown', (event) => {
      if (event.altKey || event.ctrlKey || event.metaKey) {
        return;
      }
      const target = targetOf(event.key, index);
      if (target === null) {
        return;
      }
      event.preventDefault();
      request(target.dataset.stop);
      target.focus();
    });
  }

  sync();
  return {
    show(settings) {
      if (typeof settings?.[settingKey] !== 'string') {
        return;
      }
      confirmed = settings[settingKey];
      sync();
    },
  };
}
