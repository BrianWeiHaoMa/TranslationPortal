'use strict';

// Appearance's text size: one Tab stop whose arrows move and choose, showing as chosen only the size the host's view
// says is saved, so a refused save leaves the saved size shown (State: Settings).
function makeTextSizeChoice(postIntent) {
  const buttons = Array.from(document.querySelectorAll('[data-text-size]'));
  let confirmedSize = null;
  let pendingSize = null;
  let askedSize = null;

  function sync() {
    const unavailable = confirmedSize === null;
    // The one Tab stop: the size being saved while its save waits, otherwise the saved one.
    const stop = pendingSize !== null ? askedSize : confirmedSize;
    for (const button of buttons) {
      const selected = !unavailable && button.dataset.textSize === confirmedSize;
      button.setAttribute('aria-checked', String(selected));
      button.tabIndex = button.dataset.textSize === stop || (unavailable && button === buttons[0]) ? 0 : -1;
      // Native disabling blurs a focused control: while saving the Tab stop stays enabled, and the request guard rejects repeats.
      button.disabled = unavailable || (pendingSize !== null && button.tabIndex !== 0);
      button.setAttribute('aria-disabled', String(unavailable || pendingSize !== null));
    }
  }

  function request(proposed) {
    if (confirmedSize === null || pendingSize !== null || proposed === confirmedSize) {
      return;
    }
    askedSize = proposed;
    pendingSize = postIntent('choose-text-size', { textSize: proposed });
    sync();
  }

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
    button.addEventListener('click', () => request(button.dataset.textSize));
    button.addEventListener('keydown', (event) => {
      const target = targetOf(event.key, index);
      if (target === null) {
        return;
      }
      event.preventDefault();
      if (pendingSize !== null) {
        return;
      }
      target.focus();
      request(target.dataset.textSize);
    });
  }

  sync();
  return {
    show(view) {
      if (typeof view.textSize !== 'number') {
        return;
      }
      confirmedSize = String(view.textSize);
      sync();
    },
    answer(answer) {
      if (answer.id !== pendingSize) {
        return false;
      }
      pendingSize = null;
      sync();
      return true;
    },
  };
}
