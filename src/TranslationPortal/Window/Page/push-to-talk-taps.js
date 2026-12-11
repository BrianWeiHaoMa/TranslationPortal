'use strict';

// Hotkeys & sounds → under the Push-to-talk row: whether two quick taps of that key cancel (G12). The switch shows only
// what the host's view says is saved, so a refused save leaves the saved choice shown. The Cancel hotkey and Cancel
// speech work whatever it says.
function makePushToTalkTapsSwitch(postIntent, pushToTalkRow) {
  const row = document.createElement('li');
  row.className = 'toggle-row hotkey-taps-row';
  row.innerHTML = '<div class="text"><div class="title" id="push-to-talk-taps-label">Tap twice to cancel</div>'
    + '<p class="sub" id="push-to-talk-taps-hint">Two quick taps of the push-to-talk key cancel what you said that is still '
    + 'waiting or being voiced, as Cancel does.</p></div>'
    + '<button type="button" class="switch-track" id="push-to-talk-taps-switch" role="switch" aria-checked="false" '
    + 'aria-labelledby="push-to-talk-taps-label" aria-describedby="push-to-talk-taps-hint" disabled></button>';
  pushToTalkRow.after(row);

  const toggle = row.querySelector('#push-to-talk-taps-switch');
  let saved = null;
  // The intent awaiting an answer, by its number.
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
    pending = postIntent('set-push-to-talk-taps-cancel', { value: String(!saved) });
    sync();
  });

  sync();
  return {
    show(view) {
      if (typeof view.pushToTalkTapsCancel === 'boolean') {
        saved = view.pushToTalkTapsCancel;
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
