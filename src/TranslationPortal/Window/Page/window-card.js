'use strict';

// Settings → General's Window card: Keep running when I close the window, saved in settings.json and carried in exports
// (G23, G31). Shows only the choice the host's view says is saved, so a refused save leaves the saved choice shown.
function makeWindowCard(postIntent, generalPage) {
  const card = document.createElement('section');
  card.className = 'card general-card window-card';
  card.setAttribute('aria-labelledby', 'window-card-title');
  card.innerHTML = '<div class="card-head"><i class="icon i-app" aria-hidden="true"></i><h2 id="window-card-title">Window</h2></div>'
    + '<div class="toggle-row"><div class="text"><div class="title" id="close-to-tray-label">Keep running when I close the window</div>'
    + '<p class="sub" id="close-to-tray-hint">Closing the window leaves TranslationPortal running in the notification area, '
    + 'with its hotkeys working. To quit, right-click its icon there.</p></div>'
    + '<button type="button" class="switch-track" id="close-to-tray-switch" role="switch" aria-checked="false" '
    + 'aria-labelledby="close-to-tray-label" aria-describedby="close-to-tray-hint" disabled></button></div>';
  generalPage.append(card);

  const toggle = card.querySelector('#close-to-tray-switch');
  let saved = null;
  let pending = null;

  function sync() {
    toggle.setAttribute('aria-checked', String(saved === true));
    // Native disabling blurs a focused control: while saving it stays enabled, and the request guard rejects repeats.
    toggle.disabled = saved === null || (pending !== null && toggle !== document.activeElement);
    toggle.setAttribute('aria-disabled', String(saved === null || pending !== null));
  }

  toggle.addEventListener('click', () => {
    if (saved === null || pending !== null) {
      return;
    }
    pending = postIntent('set-close-to-tray', { value: String(!saved) });
    sync();
  });

  sync();
  return {
    show(view) {
      if (typeof view.closeToTray === 'boolean') {
        saved = view.closeToTray;
        sync();
      }
    },
    answer(answer) {
      if (answer.id !== pending) {
        return false;
      }
      pending = null;
      sync();
      return true;
    },
  };
}
