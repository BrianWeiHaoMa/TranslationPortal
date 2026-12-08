'use strict';

// The one floating message surface: a short-lived confirmation of something done, in the host's words, on a card with a
// check and a close button. It takes no focus and lies in the band between the status header and the view's content,
// so it moves nothing and covers neither the transcript nor a control. Its lifetime pauses while the pointer or keyboard
// focus is on it. A refusal, a failure or a missing thing is never only a toast.
window.tpToasts = (() => {
  const lifetime = 4000;
  const host = document.getElementById('toasts');
  const showing = new Map();

  function end(key) {
    const toast = showing.get(key);
    if (!toast) {
      return;
    }
    showing.delete(key);
    clearTimeout(toast.timer);
    const hadFocus = toast.element.contains(document.activeElement);
    toast.element.remove();
    if (hadFocus) {
      focusMessageReturn();
    }
  }

  function startLifetime(key, toast) {
    clearTimeout(toast.timer);
    toast.timer = toast.held.size ? null : setTimeout(() => end(key), lifetime);
  }

  function holdToast(key, toast, reason, held) {
    if (toast.held.has(reason) === held) {
      return;
    }
    if (held) {
      toast.held.add(reason);
    } else {
      toast.held.delete(reason);
    }
    // While held there is no timer; released, the toast gets its whole lifetime again so it can still be read.
    if (showing.get(key) === toast) {
      startLifetime(key, toast);
    }
  }

  function make(key) {
    const element = document.createElement('div');
    element.className = 'toast';
    element.dataset.key = key;
    const check = document.createElement('i');
    check.className = 'icon i-check';
    check.setAttribute('aria-hidden', 'true');
    const words = document.createElement('span');
    words.className = 'toast-words';
    const close = document.createElement('button');
    close.type = 'button';
    close.className = 'toast-close';
    close.setAttribute('aria-label', 'Close confirmation');
    const cross = document.createElement('i');
    cross.className = 'icon i-close';
    cross.setAttribute('aria-hidden', 'true');
    close.append(cross);
    element.append(check, words, close);
    const toast = { element, words, held: new Set(), timer: null };
    close.addEventListener('click', () => end(key));
    element.addEventListener('pointerenter', () => holdToast(key, toast, 'pointer', true));
    element.addEventListener('pointerleave', () => holdToast(key, toast, 'pointer', false));
    element.addEventListener('focusin', () => holdToast(key, toast, 'focus', true));
    element.addEventListener('focusout', (event) => holdToast(key, toast, 'focus', element.contains(event.relatedTarget)));
    host.append(element);
    return toast;
  }

  return {
    // The same key replaces the words showing and starts its lifetime again; another key shows beside it.
    show(key, text) {
      const words = String(text ?? '');
      if (!words) {
        return;
      }
      let toast = showing.get(key);
      if (!toast) {
        toast = make(key);
        showing.set(key, toast);
      }
      toast.words.textContent = words;
      toast.element.title = words;
      startLifetime(key, toast);
    },
    // The words a key's toast shows, or null when none is showing.
    showing(key) {
      return showing.get(key)?.words.textContent ?? null;
    },
    // Keeps a key's toast from ending while held for a reason; released, it gets a whole lifetime.
    hold(key, reason, held) {
      const toast = showing.get(key);
      if (toast) {
        holdToast(key, toast, reason, held);
      }
    },
  };
})();
