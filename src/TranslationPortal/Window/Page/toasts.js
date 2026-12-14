'use strict';

// The one floating message surface: a short-lived confirmation of something done, in the host's words, on a card with a
// check and a close button. It takes no focus and lies in the band between the status header and the view's content,
// so it moves nothing and covers neither the transcript nor a control; while a menu, a banner or a notice takes that
// band, it lies at the bottom instead, above Type to speak's bar. Its lifetime pauses while the pointer or keyboard
// focus is on it. A refusal, a failure or a missing thing is never only a toast.
//
// One toast shows at a time, the newest: a toast beside another would leave each too narrow to say what happened. The
// newest takes over the card showing, so a pointer or focus on it still holds it and focus on its cross stays there.
window.tpToasts = (() => {
  const lifetime = 4000;
  const host = document.getElementById('toasts');
  // Holds that belong to the card's place on screen, not to what it says.
  const placeHolds = ['pointer', 'focus'];
  let showing = null;

  function end() {
    const toast = showing;
    if (!toast) {
      return;
    }
    showing = null;
    clearTimeout(toast.timer);
    const hadFocus = toast.element.contains(document.activeElement);
    toast.element.remove();
    if (hadFocus) {
      focusMessageReturn();
    }
  }

  function startLifetime(toast) {
    clearTimeout(toast.timer);
    toast.timer = toast.held.size ? null : setTimeout(end, lifetime);
  }

  function holdToast(toast, reason, held) {
    if (toast.held.has(reason) === held) {
      return;
    }
    if (held) {
      toast.held.add(reason);
    } else {
      toast.held.delete(reason);
    }
    // While held there is no timer; released, the toast gets its whole lifetime again so it can still be read.
    if (showing === toast) {
      startLifetime(toast);
    }
  }

  // Low (toasts.css), the card sits above Type to speak's bar wherever that bar shows, clear of its field and Send.
  let barWatched = null;
  function lift() {
    const bar = document.getElementById('transcript-type');
    if (bar && barWatched !== bar) {
      barWatched = bar;
      new ResizeObserver(lift).observe(bar);
    }
    const box = bar?.getClientRects().length ? bar.getBoundingClientRect() : null;
    const above = box ? Math.max(0, host.parentElement.getBoundingClientRect().bottom - box.top) : 0;
    host.style.setProperty('--toasts-lift', above + 'px');
  }

  function make() {
    const element = document.createElement('div');
    element.className = 'toast';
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
    const toast = { element, words, key: null, held: new Set(), timer: null };
    close.addEventListener('click', end);
    element.addEventListener('pointerenter', () => holdToast(toast, 'pointer', true));
    element.addEventListener('pointerleave', () => holdToast(toast, 'pointer', false));
    element.addEventListener('focusin', () => holdToast(toast, 'focus', true));
    element.addEventListener('focusout', (event) => holdToast(toast, 'focus', element.contains(event.relatedTarget)));
    host.append(element);
    return toast;
  }

  return {
    // Shows the words in the one toast, whatever key showed before, and starts its whole lifetime again. A hold asked
    // for the words showing ends with them; whoever wants the new words held asks again.
    show(key, text) {
      const words = String(text ?? '');
      if (!words) {
        return;
      }
      lift();
      showing ??= make();
      showing.key = key;
      showing.element.dataset.key = key;
      showing.held = new Set([...showing.held].filter(reason => placeHolds.includes(reason)));
      showing.words.textContent = words;
      showing.element.title = words;
      startLifetime(showing);
    },
    // The words a key's toast shows, or null when it is not the one showing.
    showing(key) {
      return showing?.key === key ? showing.words.textContent : null;
    },
    // Keeps a key's toast from ending while held for a reason; released, it gets a whole lifetime.
    hold(key, reason, held) {
      if (showing?.key === key) {
        holdToast(showing, reason, held);
      }
    },
  };
})();
