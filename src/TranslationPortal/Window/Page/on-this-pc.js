'use strict';

// Settings → General's On this PC card, before About: Start with Windows and When TranslationPortal starts, which this
// PC alone keeps and no export holds (G6, G23, S15). Each control shows only the choice the host's view says is saved,
// so a refused save leaves the saved choice shown (State: Startup on this PC); the host says a refusal in the save banner.
function makeOnThisPcCard(postIntent, generalPage) {
  const card = document.createElement('section');
  card.className = 'card general-card on-this-pc-card';
  card.setAttribute('aria-labelledby', 'on-this-pc-title');
  card.innerHTML = '<div class="card-head"><i class="icon i-power" aria-hidden="true"></i><h2 id="on-this-pc-title">On this PC</h2></div>'
    + '<div class="toggle-row"><div class="text"><div class="title" id="start-with-windows-label">Start with Windows</div>'
    + '<p class="sub" id="start-with-windows-hint">Starts TranslationPortal in the notification area when you sign in. Windows can '
    + 'still keep it from starting: in Safe Mode, by a policy, or where it is turned off in Windows\' Startup apps settings.</p>'
    + '<p class="sub">This PC only · not included in exports</p><p class="sub" id="start-with-windows-note" hidden></p></div>'
    + '<button type="button" class="switch-track" id="start-with-windows-switch" role="switch" aria-checked="false" '
    + 'aria-labelledby="start-with-windows-label" aria-describedby="start-with-windows-hint start-with-windows-note" disabled></button></div>'
    + '<div class="toggle-row start-mode-row"><div class="text"><div class="title" id="start-mode-label">When TranslationPortal starts</div>'
    + '<p class="sub" id="start-mode-hint">Outgoing starts in Off, or in Pass-through when your microphone and '
    + 'the virtual microphone are both ready.</p><p class="sub">This PC only · not included in exports</p></div>'
    + '<div class="segmented start-mode-choices" role="radiogroup" aria-labelledby="start-mode-label" aria-describedby="start-mode-hint">'
    + '<button type="button" class="seg" id="start-mode-off" role="radio" data-start-mode="off" aria-checked="false" disabled>Off</button>'
    + '<button type="button" class="seg" id="start-mode-pass-through" role="radio" data-start-mode="pass-through" '
    + 'aria-checked="false" disabled>Pass-through</button></div></div>';
  generalPage.append(card);

  const windowsToggle = card.querySelector('#start-with-windows-switch');
  const windowsNote = card.querySelector('#start-with-windows-note');
  let savedWindows = null;
  let pendingWindows = null;

  function syncWindows() {
    const usable = savedWindows !== null && savedWindows.available;
    windowsToggle.setAttribute('aria-checked', String(savedWindows !== null && savedWindows.on));
    windowsToggle.disabled = !usable || (pendingWindows !== null && windowsToggle !== document.activeElement);
    windowsToggle.setAttribute('aria-disabled', String(!usable || pendingWindows !== null));
    const note = savedWindows === null ? '' : savedWindows.note || '';
    windowsNote.textContent = note;
    windowsNote.hidden = note === '';
  }

  windowsToggle.addEventListener('click', () => {
    if (savedWindows === null || !savedWindows.available || pendingWindows !== null) {
      return;
    }
    pendingWindows = postIntent('set-start-with-windows', { on: String(!savedWindows.on) });
    syncWindows();
  });

  const startChoices = [...card.querySelectorAll('[data-start-mode]')];
  let savedStart = null;
  let pendingStart = null;

  function syncStart() {
    for (const choice of startChoices) {
      choice.setAttribute('aria-checked', String(savedStart === choice.dataset.startMode));
      choice.disabled = savedStart === null || (pendingStart !== null && choice !== document.activeElement);
      choice.setAttribute('aria-disabled', String(savedStart === null || pendingStart !== null));
    }
  }

  for (const choice of startChoices) {
    choice.addEventListener('click', () => {
      if (savedStart === null || pendingStart !== null || choice.dataset.startMode === savedStart) {
        return;
      }
      pendingStart = postIntent('set-start-mode', { mode: choice.dataset.startMode });
      syncStart();
    });
  }

  syncWindows();
  syncStart();
  return {
    show(view) {
      const windows = view.startWithWindows;
      if (windows && typeof windows.on === 'boolean') {
        savedWindows = { on: windows.on, available: windows.available !== false, note: typeof windows.note === 'string' ? windows.note : '' };
        syncWindows();
      }
      if (typeof view.startInPassThrough === 'boolean') {
        savedStart = view.startInPassThrough ? 'pass-through' : 'off';
        syncStart();
      }
    },
    answer(answer) {
      if (answer.id === pendingWindows) {
        pendingWindows = null;
        syncWindows();
        return true;
      }
      if (answer.id === pendingStart) {
        pendingStart = null;
        syncStart();
        return true;
      }
      return false;
    },
  };
}
