'use strict';

// The one floating message surface: a short-lived confirmation of something done, in the host's words, on a card with a
// check and a close button. It takes no focus and rests in the dedicated band between the status header and the view's
// content, shifting horizontally around any open menu or moving to an unobstructed bottom slot only if the top band is
// blocked, and yielding rather than ever covering transcript text, banners, menus, or controls (G18, G21, G24). Its
// lifetime pauses while the pointer or keyboard focus is on it. A refusal, a failure or a missing thing is never only a
// toast.
//
// One toast shows at a time, the newest: a toast beside another would leave each too narrow to say what happened. The
// newest takes over the card showing, so a pointer or focus on it still holds it and focus on its cross stays there.
window.tpToasts = (() => {
  const lifetime = 4000;
  const minSlotWidth = 120;
  const host = document.getElementById('toasts');
  // Holds that belong to the card's place on screen, not to what it says.
  const placeHolds = ['pointer', 'focus'];
  let showing = null;

  function resetPlacement() {
    delete host.dataset.place;
    host.style.paddingLeft = '';
    host.style.paddingRight = '';
    host.style.removeProperty('--toasts-lift');
  }

  function end() {
    const toast = showing;
    if (!toast) {
      return;
    }
    showing = null;
    clearTimeout(toast.timer);
    const hadFocus = toast.element.contains(document.activeElement);
    toast.element.remove();
    resetPlacement();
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

  function overlaps(one, other) {
    return Math.min(one.right, other.right) - Math.max(one.left, other.left) > 0.5
      && Math.min(one.bottom, other.bottom) - Math.max(one.top, other.top) > 0.5;
  }

  function visibleBox(element) {
    if (!element?.isConnected || element.closest('#toasts') || element.closest('[hidden]')) {
      return null;
    }
    if (getComputedStyle(element).visibility === 'hidden') {
      return null;
    }
    return window.tpOverlays?.shownBox(element) ?? null;
  }

  // Low (toasts.css), the card sits above Type to speak's bar wherever that bar shows, clear of its field and Send.
  const watched = new Set();
  const resizeObserver = new ResizeObserver(() => {
    if (showing) {
      place();
    }
  });

  function watchDynamic() {
    for (const id of ['transcript-type', 'transcript-pinned', 'live-transcript-dock', 'setbacks', 'note', 'save-feedback', 'setup-return']) {
      const target = document.getElementById(id);
      if (target && !watched.has(target)) {
        watched.add(target);
        resizeObserver.observe(target);
      }
    }
  }

  const viewChrome = document.querySelector('.view-chrome');
  if (viewChrome) {
    new MutationObserver(() => {
      if (showing) {
        place();
      }
    }).observe(viewChrome, { subtree: true, attributes: true, attributeFilter: ['hidden', 'class'], childList: true });
  }
  window.addEventListener('resize', () => {
    if (showing) {
      place();
    }
  });
  document.addEventListener('scroll', () => {
    if (showing && (host.dataset.place || window.innerHeight < 520)) {
      place();
    }
  }, { capture: true, passive: true });

  function lift() {
    const bar = document.getElementById('transcript-type');
    const box = bar?.getClientRects().length ? bar.getBoundingClientRect() : null;
    const above = box ? Math.max(0, host.parentElement.getBoundingClientRect().bottom - box.top) : 0;
    host.style.setProperty('--toasts-lift', above + 'px');
  }

  function toastBounds() {
    const card = showing.element.getBoundingClientRect();
    if (window.innerHeight < 520 && window.innerWidth < 800) {
      return card;
    }
    const close = showing.close.getBoundingClientRect();
    return {
      left: Math.min(card.left, close.left),
      top: Math.min(card.top, close.top),
      right: Math.max(card.right, close.right),
      bottom: Math.max(card.bottom, close.bottom),
    };
  }

  function collectObstructions(includePanes, extraElements, inDialog) {
    const selectors = [
      '.chip-menu:not([hidden])',
      '.info-popover:not([hidden])',
      '.clear-popover:not([hidden])',
      '#setbacks > :not([hidden])',
      '#note:not([hidden])',
      '#save-feedback:not([hidden])',
      '#setup-return:not([hidden])',
      '#transcript:not([hidden])',
      '#transcript-pinned:not([hidden])',
      '#transcript-type:not([hidden])',
      '#dock-minimized:not([hidden])',
      '.status .segmented',
    ];
    if (window.innerWidth >= 800) {
      selectors.push('.status .chip', '.status #listening-blocked-summary');
    }
    if (includePanes) {
      selectors.push('#live-transcript-dock:not([hidden])', '.transcript-pane:not([hidden])');
    }
    if (inDialog) {
      selectors.push('.dialog:not([hidden]) :is(button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"]))');
    } else if (includePanes || window.innerHeight >= 520 || window.innerWidth >= 800) {
      selectors.push('.view :is(h1, button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"]))');
    }
    const boxes = [];
    const seen = new Set();
    for (const element of document.querySelectorAll(selectors.join(', '))) {
      if (seen.has(element) || element.closest('#transcript, #transcript-pinned')) {
        continue;
      }
      seen.add(element);
      const box = visibleBox(element);
      if (box) {
        boxes.push(box);
      }
    }
    for (const element of extraElements) {
      if (!element || seen.has(element)) {
        continue;
      }
      seen.add(element);
      const box = visibleBox(element);
      if (box) {
        boxes.push(box);
      }
    }
    return boxes;
  }

  function fitsViewport(bounds) {
    return bounds.top >= -0.5 && bounds.bottom <= window.innerHeight + 0.5
      && bounds.left >= -0.5 && bounds.right <= window.innerWidth + 0.5;
  }

  function freeSegments(bandLeft, bandRight, blocking) {
    let segments = [[bandLeft, bandRight]];
    for (const box of blocking) {
      const cutLeft = box.left - 8;
      const cutRight = box.right + 8;
      const next = [];
      for (const [start, endEdge] of segments) {
        if (cutRight <= start || cutLeft >= endEdge) {
          next.push([start, endEdge]);
        } else {
          if (cutLeft > start) {
            next.push([start, cutLeft]);
          }
          if (cutRight < endEdge) {
            next.push([cutRight, endEdge]);
          }
        }
      }
      segments = next;
    }
    return segments.sort((one, other) => (other[1] - other[0]) - (one[1] - one[0]));
  }

  function trySlot(boxes, basePad) {
    host.style.paddingLeft = '';
    host.style.paddingRight = '';
    const initial = toastBounds();
    if (fitsViewport(initial) && !boxes.some(box => overlaps(initial, box))) {
      return true;
    }
    const hostRect = host.getBoundingClientRect();
    const bandLeft = hostRect.left + basePad;
    const bandRight = hostRect.right - basePad;
    const blocking = boxes.filter(box => Math.min(initial.bottom, box.bottom) - Math.max(initial.top, box.top) > 0.5);
    for (const [segLeft, segRight] of freeSegments(bandLeft, bandRight, blocking)) {
      if (segRight - segLeft < minSlotWidth) {
        break;
      }
      host.style.paddingLeft = Math.max(basePad, Math.ceil(segLeft - hostRect.left)) + 'px';
      host.style.paddingRight = Math.max(basePad, Math.ceil(hostRect.right - segRight)) + 'px';
      const moved = toastBounds();
      if (fitsViewport(moved) && !boxes.some(box => overlaps(moved, box))) {
        return true;
      }
    }
    host.style.paddingLeft = '';
    host.style.paddingRight = '';
    return false;
  }

  // Places the showing toast in an unobstructed slot without delaying G18 acknowledgment or shifting layout.
  function place(extraElements = []) {
    if (!showing) {
      return;
    }
    watchDynamic();
    const basePad = window.innerWidth <= 960 ? 12 : 24;
    const inDialog = Boolean(document.querySelector('.scrim:not([hidden])'));
    delete host.dataset.place;
    const topBoxes = collectObstructions(window.innerHeight >= 520 && !inDialog, extraElements, inDialog);
    if (trySlot(topBoxes, basePad)) {
      return;
    }
    if (!inDialog) {
      lift();
      host.dataset.place = 'bottom';
      const bottomBoxes = collectObstructions(true, extraElements, false);
      if (trySlot(bottomBoxes, basePad)) {
        return;
      }
    }
    const hadFocus = showing.element.contains(document.activeElement);
    host.dataset.place = 'yielded';
    host.style.paddingLeft = '';
    host.style.paddingRight = '';
    // A hidden toast receives no pointerleave/focusout; release place holds so its lifetime still runs out.
    holdToast(showing, 'pointer', false);
    if (hadFocus) {
      holdToast(showing, 'focus', false);
      focusMessageReturn();
    }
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
    const toast = { element, words, close, key: null, held: new Set(), timer: null };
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
      showing ??= make();
      showing.key = key;
      showing.element.dataset.key = key;
      showing.held = new Set([...showing.held].filter(reason => placeHolds.includes(reason)));
      showing.words.textContent = words;
      showing.element.title = words;
      place();
      startLifetime(showing);
    },
    place,
    received(message) {
      // Entry messages already invoke place() synchronously via closeOver() before G18 acknowledgment.
      if (showing && message?.type !== 'entry') {
        place();
      }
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
