'use strict';

// The question the host asks when the user closes the window while a direction is on (a close while both are off,
// at Windows sign-out, or from Task Manager never reaches the page). It covers the whole window, above the header and
// any panel dialog, until answered: Minimize instead (focused first), Quit, or Escape, which leaves the window as it was.
// The host takes it away (a message marked dismissed) when the tray's Quit makes the choice instead.
function makeQuitQuestion(postIntent) {
  const scrim = document.createElement('div');
  scrim.className = 'scrim quit-scrim';
  scrim.id = 'quit-scrim';
  scrim.hidden = true;
  scrim.innerHTML = '<section class="dialog quit-question" id="quit-question" role="alertdialog" aria-modal="true"'
    + ' aria-labelledby="quit-question-title" aria-describedby="quit-question-detail">'
    + '<h2 id="quit-question-title">Quit TranslationPortal?</h2>'
    + '<div class="dialog-body"><p id="quit-question-detail"></p></div>'
    + '<div class="dialog-actions"><button type="button" class="btn" id="quit-minimize">Minimize instead</button>'
    + '<button type="button" class="btn btn-danger-solid" id="quit-confirm">Quit</button></div></section>';
  document.body.append(scrim);
  const page = document.querySelector('.window');
  const detail = scrim.querySelector('#quit-question-detail');
  const minimize = scrim.querySelector('#quit-minimize');
  const confirm = scrim.querySelector('#quit-confirm');
  const answers = new Map();
  let request = null;
  let returnFocus = null;

  function describe(outgoing, incomingOn) {
    const on = [];
    if (outgoing === 'translating') on.push('Outgoing is translating');
    else if (outgoing === 'pass-through') on.push('Outgoing is in pass-through');
    if (incomingOn) on.push('Incoming is on');
    const what = on.length > 1 ? 'both' : 'it';
    return on.join(' and ') + '. Quitting turns ' + what + ' off'
      + (outgoing === 'off' ? '.' : ', and a call app set to the virtual microphone then hears nothing.'
        + ' To keep talking after you quit, choose your own microphone in that call app.');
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
    detail.textContent = describe(message.outgoing, message.incomingOn);
    minimize.disabled = confirm.disabled = false;
    page.inert = true;
    scrim.hidden = false;
    minimize.focus();
  }

  function restoreFocus(target) {
    if (!target) return;
    if (target.id?.startsWith('stop-assigning-') && target.id.endsWith('-hotkey') && getComputedStyle(target).visibility === 'hidden') {
      const hotkey = target.id.slice('stop-assigning-'.length, -'-hotkey'.length);
      document.getElementById('assign-' + hotkey + '-hotkey')?.focus();
      return;
    }
    target.focus?.();
  }

  function dismiss() {
    scrim.hidden = true;
    const closeToTrayScrim = document.getElementById('close-to-tray-scrim');
    if (!closeToTrayScrim || closeToTrayScrim.hidden) {
      page.inert = false;
    }
    const target = returnFocus;
    returnFocus = null;
    restoreFocus(target);
  }

  function answer(kind) {
    if (request === null) return;
    const asked = request;
    request = null;
    if (kind === 'quit') {
      // The window closes once the Off sounds have played: until then nothing behind the question takes a click.
      minimize.disabled = confirm.disabled = true;
    } else {
      dismiss();
    }
    answers.set(postIntent('quit-answer', { request: String(asked), answer: kind }), kind);
  }

  minimize.addEventListener('click', () => answer('minimize'));
  confirm.addEventListener('click', () => answer('quit'));
  // Before the shell's own Escape handling, which would otherwise close a panel dialog beneath the question; Tab cycles inside.
  window.addEventListener('keydown', (event) => {
    if (scrim.hidden) return;
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      answer('cancel');
      return;
    }
    if (event.key !== 'Tab') return;
    const stops = [minimize, confirm].filter((button) => !button.disabled);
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

  // The host's answer to the page's own answer says nothing the user needs to see; a refused Quit gives the page back.
  function answered(message) {
    const kind = answers.get(message.id);
    if (kind === undefined) return false;
    answers.delete(message.id);
    if (kind === 'quit' && !message.accepted && request === null) dismiss();
    return true;
  }

  function received(message) {
    if (message.type === 'view') {
      if (!scrim.hidden && request !== null) {
        const outgoing = message.outgoing?.mode ?? 'off';
        const incomingOn = Boolean(message.incoming?.on);
        if (outgoing !== 'off' || incomingOn) {
          detail.textContent = describe(outgoing, incomingOn);
        }
      }
    } else if (message.type === 'quit-question') {
      ask(message);
    }
  }

  return { received, answered };
}
