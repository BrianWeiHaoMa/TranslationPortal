'use strict';

// The one-time in-window notice when the user closes the window with Keep running when I close the window on and no
// hiding answer has been recorded on this PC yet. Covers the whole window above the header, rail and panel dialogs,
// updates its live-activity line from every view arriving while it stands, and offers Hide to notification area
// (focused first), Quit instead, or Stay open (and Escape). Only Hide records the notice on this PC; Quit instead runs
// the full shutdown path so active directions play their Off sounds (G25, G26, G29, G30).
function makeCloseToTrayQuestion(postIntent) {
  const scrim = document.createElement('div');
  scrim.className = 'scrim quit-scrim';
  scrim.id = 'close-to-tray-scrim';
  scrim.hidden = true;
  scrim.innerHTML = '<section class="dialog wide close-to-tray-question" id="close-to-tray-question" role="alertdialog" aria-modal="true"'
    + ' aria-labelledby="close-to-tray-title" aria-describedby="close-to-tray-live close-to-tray-detail">'
    + '<h2 id="close-to-tray-title">Keep running in the notification area?</h2>'
    + '<div class="dialog-body" id="close-to-tray-body">'
    + '<p id="close-to-tray-detail">Closing the window hides TranslationPortal to the notification area (it may be under ^), '
    + 'where its hotkeys keep working. Right-click its icon there to quit. You won\'t be asked again on this PC.</p>'
    + '<p class="close-to-tray-live" id="close-to-tray-live" aria-hidden="true"></p>'
    + '</div>'
    + '<div class="dialog-actions">'
    + '<button type="button" class="btn" id="close-to-tray-stay">Stay open</button>'
    + '<button type="button" class="btn" id="close-to-tray-quit">Quit instead</button>'
    + '<button type="button" class="btn btn-primary" id="close-to-tray-hide">Hide to notification area</button>'
    + '</div></section>';
  document.body.append(scrim);

  const page = document.querySelector('.window');
  const body = scrim.querySelector('#close-to-tray-body');
  const live = scrim.querySelector('#close-to-tray-live');
  const stay = scrim.querySelector('#close-to-tray-stay');
  const quit = scrim.querySelector('#close-to-tray-quit');
  const hide = scrim.querySelector('#close-to-tray-hide');
  const buttons = [stay, quit, hide];
  const answers = new Map();
  let latestView = null;
  let request = null;
  let returnFocus = null;

  // Names everything still active and what the call hears, using mode-words.js's header wording; empty when idle.
  function describeLive(view) {
    if (!callIsLive(view)) {
      return '';
    }
    const mode = view.outgoing?.mode ?? 'off';
    const carriesOwnVoice = Boolean(view.outgoing?.carriesOwnVoice);
    const testActive = Boolean(view.headphoneTest?.active);
    const running = [];
    if (mode === 'translating') {
      running.push('Outgoing is translating (' + outgoingHeaderEffect(mode, carriesOwnVoice, testActive) + ')');
    } else if (mode === 'pass-through') {
      running.push('Outgoing is in pass-through (' + outgoingHeaderEffect(mode, carriesOwnVoice, testActive) + ')');
    } else if (testActive) {
      running.push(outgoingHeaderEffect(mode, carriesOwnVoice, testActive));
    }
    if (view.incoming?.on) {
      running.push('Incoming is on');
    }
    if (view.incoming?.listeningActive) {
      running.push('Listening is on');
    }
    if (running.length === 0) {
      return '';
    }
    const list = running.length === 1
      ? running[0]
      : running.slice(0, -1).join(', ') + ' and ' + running[running.length - 1];
    return 'Still running: ' + list + '.';
  }

  function syncBodyScrollTabStop() {
    if (!scrim.hidden && body.scrollHeight > body.clientHeight + 1) {
      body.tabIndex = 0;
    } else {
      body.removeAttribute('tabindex');
    }
  }

  function syncLive() {
    const words = describeLive(latestView);
    live.textContent = words;
    live.setAttribute('aria-hidden', String(words === ''));
    syncBodyScrollTabStop();
  }

  function ask(message) {
    if (message.dismissed) {
      if (request === message.request) {
        request = null;
        dismiss();
      }
      return;
    }
    window.tpNumericDrafts?.discard();
    window.tpOverlays.closeChipMenus();
    if (scrim.hidden) returnFocus = document.activeElement;
    request = message.request;
    for (const button of buttons) button.disabled = false;
    page.inert = true;
    scrim.hidden = false;
    syncLive();
    hide.focus();
  }

  function dismiss() {
    scrim.hidden = true;
    const quitScrim = document.getElementById('quit-scrim');
    if (!quitScrim || quitScrim.hidden) {
      page.inert = false;
    }
    const target = returnFocus;
    returnFocus = null;
    if (target?.id?.startsWith('stop-assigning-') && target.id.endsWith('-hotkey') && getComputedStyle(target).visibility === 'hidden') {
      const hotkey = target.id.slice('stop-assigning-'.length, -'-hotkey'.length);
      document.getElementById('assign-' + hotkey + '-hotkey')?.focus();
    } else {
      target?.focus?.();
    }
  }

  function answer(kind) {
    if (request === null) return;
    const asked = request;
    request = null;
    if (kind === 'quit') {
      // The window closes once the Off sounds have played: until then nothing behind the question takes a press.
      for (const button of buttons) button.disabled = true;
    } else {
      dismiss();
    }
    answers.set(postIntent('close-to-tray-answer', { request: String(asked), answer: kind }), kind);
  }

  hide.addEventListener('click', () => answer('hide'));
  quit.addEventListener('click', () => answer('quit'));
  stay.addEventListener('click', () => answer('cancel'));

  // Capture phase so Escape never closes a panel dialog beneath this question and Tab cycles cleanly within it.
  window.addEventListener('keydown', (event) => {
    if (scrim.hidden) return;
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      answer('cancel');
      return;
    }
    if (event.key !== 'Tab') return;
    syncBodyScrollTabStop();
    const stops = [
      ...(body.hasAttribute('tabindex') ? [body] : []),
      ...buttons.filter((button) => !button.disabled),
    ];
    if (stops.length === 0) {
      event.preventDefault();
      return;
    }
    const index = stops.indexOf(document.activeElement);
    if (event.shiftKey) {
      if (index <= 0) {
        event.preventDefault();
        stops[stops.length - 1].focus();
      }
    } else if (index < 0 || index === stops.length - 1) {
      event.preventDefault();
      stops[0].focus();
    }
  }, true);

  function received(message) {
    if (message.type === 'view') {
      latestView = message;
      if (!scrim.hidden) syncLive();
    } else if (message.type === 'close-to-tray-question') {
      ask(message);
    }
  }

  function answered(message) {
    const kind = answers.get(message.id);
    if (kind === undefined) return false;
    answers.delete(message.id);
    if (kind === 'quit' && !message.accepted && request === null) dismiss();
    return true;
  }

  return { received, answered };
}
