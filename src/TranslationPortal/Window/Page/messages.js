'use strict';

function focusMessageReturn(target) {
  const control = target?.();
  const currentView = document.querySelector('.rail [aria-current="page"]');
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
  // A failure wears a refusal's look: its alert icon and a bold title, run in with the host's reason so it takes no more lines.
  const failure = [];
  if (options?.errorTitle) {
    const icon = document.createElement('i');
    icon.className = 'icon i-alert';
    icon.setAttribute('aria-hidden', 'true');
    const title = document.createElement('strong');
    title.className = 'message-title';
    title.textContent = options.errorTitle + ' ';
    const words = document.createElement('span');
    words.className = 'message-words';
    content.className = '';
    words.append(icon, title, content);
    failure.push(icon, title);
    panel.append(words);
  } else {
    panel.append(content);
  }
  const message = makeMessage(panel, label, options);
  let previous;

  return function show(text, { error = false, occurrence, renew } = {}) {
    const words = text ?? '';
    const identity = JSON.stringify([occurrence ?? words, error]);
    // A second failed write can have identical words. Refresh the live region for the new occurrence only.
    if (content.textContent !== words || (renew && words)) {
      content.textContent = words;
    }
    panel.classList.toggle('is-error', error);
    for (const part of failure) part.hidden = !error;
    message.show(Boolean(words), renew ?? (identity !== previous));
    previous = identity;
  };
}

// A device action can be answered after leaving its view. Keep the claim until that answer arrives, but
// end its words on departure. A denied write already has a standing banner, identified by request, not text.
function makeDeviceRequests() {
  const pending = new Map();
  const shown = new Map();
  let visit = 0;
  let standing = null;
  return {
    track(id, name, show) {
      pending.set(id, { visit, name, show });
    },
    saved(message) {
      // The host sends this immediately before the corresponding answer, never on a replay.
      standing = message.refusedRequest;
    },
    answer(answer) {
      const covered = standing === answer.id;
      if (covered) standing = null;
      const request = pending.get(answer.id);
      if (!request) return covered;
      pending.delete(answer.id);
      if (request.visit === visit) {
        const reason = answer.accepted || covered ? '' : answer.reason;
        request.show(reason);
        if (reason) shown.set(request.name, request.show);
        else shown.delete(request.name);
      }
      return true;
    },
    leave() {
      visit++;
      for (const show of shown.values()) show('');
      shown.clear();
    },
  };
}

// A setup row can disappear before the answer. Keep its fallback separate from unrelated global messages.
function deviceRefusal(control, after) {
  const slot = document.createElement('p');
  slot.id = control.id + '-refusal';
  slot.setAttribute('role', 'status');
  slot.className = 'device-refusal';
  after.after(slot);
  const description = control.getAttribute('aria-describedby');
  return (reason) => {
    if (!reason) {
      slot.textContent = '';
      slot.className = 'device-refusal';
      if (slot.previousElementSibling !== after) after.after(slot);
      control.setAttribute('aria-describedby', description);
      return;
    }
    control.setAttribute('aria-describedby', description + ' ' + slot.id);
    const local = after.checkVisibility();
    slot.className = local ? 'device-refusal hint is-error' : 'device-refusal banner note is-error';
    const anchor = local ? after : document.getElementById('note');
    if (slot.previousElementSibling !== anchor) anchor.after(slot);
    slot.textContent = reason;
  };
}

// Standing refusals stay in #save-feedback, red, until dismissed or resolved; a save's confirmation, which the host sends
// only to the page that made it, is a toast and leaves nothing in the view.
function makeSaveFeedback() {
  const show = makeFeedback('save-feedback', 'save feedback', { errorTitle: 'Not saved' });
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
