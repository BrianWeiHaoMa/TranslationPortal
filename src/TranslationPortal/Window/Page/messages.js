'use strict';

function focusMessageReturn(target) {
  const control = target?.();
  const currentView = document.querySelector('#settings-header:not([hidden]) .tabs [aria-current="page"]')
    ?? document.querySelector('.rail [aria-current="page"]');
  const destination = control?.getClientRects().length && !control.disabled ? control : currentView;
  destination?.focus();
}

function messageButton(label) {
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'btn btn-small message-action';
  button.textContent = label;
  return button;
}

function makeMessage(panel, label, { focusReturn, onDismiss } = {}) {
  const close = document.createElement('button');
  close.type = 'button';
  close.className = 'btn btn-ghost message-close';
  close.hidden = true;
  close.setAttribute('aria-label', 'Dismiss ' + label);
  const icon = document.createElement('i');
  icon.className = 'icon i-close';
  icon.setAttribute('aria-hidden', 'true');
  close.append(icon);
  panel.append(close);
  let dismissed = false;

  function setVisible(visible) {
    const moveFocus = !visible && panel.contains(document.activeElement);
    panel.hidden = !visible;
    close.hidden = !visible;
    if (moveFocus) {
      focusMessageReturn(focusReturn);
    }
    return visible;
  }

  close.addEventListener('click', () => {
    dismissed = true;
    setVisible(false);
    onDismiss?.();
  });

  return {
    show(present, renew) {
      if (renew) {
        dismissed = false;
      }
      return setVisible(present && !dismissed);
    },
  };
}

function makeFeedback(id, label, options) {
  const panel = document.getElementById(id);
  panel.classList.add('message-feedback');
  const content = document.createElement('span');
  content.id = id + '-text';
  content.className = 'message-words';
  panel.append(content);
  const message = makeMessage(panel, label, options);
  let previous;

  return function show(text, { error = false, occurrence, renew } = {}) {
    const words = text ?? '';
    const identity = JSON.stringify([occurrence ?? words, error]);
    if (content.textContent !== words) {
      content.textContent = words;
    }
    panel.classList.toggle('is-error', error);
    message.show(Boolean(words), renew ?? (identity !== previous));
    previous = identity;
  };
}

// Standing refusals stay in #save-feedback, red, until dismissed or resolved; a save's confirmation, which the host sends
// only to the page that made it, is a toast and leaves nothing in the view.
function makeSaveFeedback() {
  const show = makeFeedback('save-feedback', 'save feedback');
  let previousRefusals = new Set();
  return ({ accepted, text, refusalOccurrences, confirmation, confirmationSubject }) => {
    if (!Array.isArray(refusalOccurrences)) {
      show(text, { error: accepted === false });
    } else {
      const hasNewRefusal = refusalOccurrences.some((occurrence) => !previousRefusals.has(occurrence));
      previousRefusals = new Set(refusalOccurrences);
      // Removing one cause while another stands, or a confirmation beside it, keeps the user's dismissal.
      show(text, { error: accepted === false, renew: hasNewRefusal });
    }
    if (confirmation && confirmationSubject) {
      window.tpSelectionConfirmations.confirmed(confirmationSubject, confirmation);
    } else if (confirmation) {
      window.tpToasts.show('save', confirmation);
    }
  };
}
