'use strict';

// Shared overlay helpers for anchored popovers (header chip .menu lists, info popovers) and panel-scoped .scrim/.dialog modals.
// Keeps .rail, .status, and #live-transcript-dock interactive and unobstructed while a panel dialog is open (G18, G31).
window.tpOverlays = (() => {
  let activePopover = null;
  let dismissDialog = null;

  function closeChipMenus() {
    activePopover?.close(activePopover.panel.contains(document.activeElement));
    window.tpToasts?.place();
  }

  // canOpen, when given, can leave a closed popover closed so the trigger's own click acts instead (an entry's Copy
  // with one text copies it at once). keepClear, when given, is a control under the trigger that the popover must not
  // cover: opening below, it starts under that control instead of under the trigger.
  function bindPopover(chip, menu, onOpen, canOpen, keepClear, onClose) {
    function position() {
      const rect = chip.getBoundingClientRect();
      const rail = document.querySelector('.rail').getBoundingClientRect();
      const minLeft = rail.right + 8;
      menu.style.maxWidth = Math.max(0, window.innerWidth - minLeft - 8) + 'px';
      const width = menu.offsetWidth;
      const left = Math.max(minLeft, Math.min(rect.right - width, window.innerWidth - width - 8));
      const bottom = Math.max(rect.bottom, keepClear?.getBoundingClientRect().bottom ?? rect.bottom);
      const below = window.innerHeight - bottom - 12;
      const above = rect.top - 12;
      const openAbove = menu.scrollHeight > below && above > below;
      menu.style.maxHeight = Math.max(0, openAbove ? above : below) + 'px';
      menu.style.left = left + 'px';
      menu.style.top = (openAbove ? rect.top - 4 - menu.offsetHeight : bottom + 4) + 'px';
      window.tpToasts?.place();
    }
    function close(restoreFocus) {
      if (menu.hidden) {
        return;
      }
      activePopover = null;
      menu.hidden = true;
      chip.classList.remove('is-open');
      chip.setAttribute('aria-expanded', 'false');
      onClose?.();
      // Without scrolling: a trigger the list scrolled away must not pull the list back from the text just revealed.
      if (restoreFocus) {
        chip.focus({ preventScroll: true });
      }
      window.tpToasts?.place();
    }
    const entry = { trigger: chip, panel: menu, close, position };
    chip.addEventListener('click', () => {
      if (!menu.hidden) {
        close(true);
        return;
      }
      if (canOpen && !canOpen()) {
        return;
      }
      activePopover?.close(false);
      activePopover = entry;
      menu.hidden = false;
      chip.classList.add('is-open');
      chip.setAttribute('aria-expanded', 'true');
      onOpen?.();
      position();
    });
    return { close, position };
  }

  // A chip menu's rule: an item that picks a value keeps the menu open and moves its tick; an item that goes somewhere
  // closes the menu first. An item whose save is running is aria-disabled, never natively disabled, so keyboard focus
  // stays on it, and a click or key that reaches it does nothing.
  function bindChipMenu(chip, menu, render, { canOpen } = {}) {
    const allItems = () => Array.from(menu.querySelectorAll('[role="menuitem"], [role="menuitemcheckbox"]'));
    const items = () => Array.from(menu.querySelectorAll(':is([role="menuitem"], [role="menuitemcheckbox"]):not(:disabled)'));
    const key = (item) => item.dataset.focusKey ?? item.id;
    let pointer = null;
    let pressedKey = null;
    const trackPointer = (event) => {
      pointer = { x: event.clientX, y: event.clientY };
    };
    menu.addEventListener('pointerenter', trackPointer);
    menu.addEventListener('pointermove', trackPointer);
    menu.addEventListener('wheel', trackPointer, { passive: true });
    menu.addEventListener('pointerleave', () => { pointer = null; });
    menu.addEventListener('pointerdown', (event) => {
      trackPointer(event);
      const item = event.target.closest?.('[role="menuitem"], [role="menuitemcheckbox"]');
      pressedKey = item ? key(item) : null;
    }, true);
    menu.addEventListener('pointercancel', () => { pressedKey = null; }, true);
    menu.addEventListener('pointerup', () => {
      setTimeout(() => { pressedKey = null; }, 0);
    }, true);

    function scrollerOf() {
      return (menu.scrollHeight > menu.clientHeight + 1 ? menu : menu.querySelector('.profile-menu-choices')) ?? menu;
    }

    function captureAnchor(scroller) {
      const scrollTop = scroller.scrollTop;
      const box = scroller.getBoundingClientRect();
      if (box.height <= 0) return null;
      const rows = allItems();
      if (rows.length === 0) return null;
      let chosen = null;
      if (pointer && pointer.x >= box.left && pointer.x <= box.right && pointer.y >= box.top && pointer.y <= box.bottom) {
        chosen = rows.find((row) => {
          const rect = row.getBoundingClientRect();
          return rect.height > 0 && pointer.y >= rect.top && pointer.y <= rect.bottom;
        }) ?? null;
      }
      if (!chosen && scrollTop > 0) {
        chosen = rows.find((row) => {
          const rect = row.getBoundingClientRect();
          return rect.bottom > box.top + 1 && rect.top < box.bottom;
        }) ?? null;
      }
      if (!chosen) return { scrollTop, key: null, offset: 0, viewportTop: 0 };
      const rect = chosen.getBoundingClientRect();
      return { scrollTop, key: key(chosen), offset: rect.top - box.top, viewportTop: rect.top };
    }

    function restoreAnchor(anchor) {
      const scroller = scrollerOf();
      scroller.scrollTop = anchor.scrollTop;
      if (anchor.key === null) return;
      const match = allItems().find((item) => key(item) === anchor.key);
      if (!match) return;
      const desiredTop = pointer ? anchor.viewportTop : scroller.getBoundingClientRect().top + anchor.offset;
      const delta = match.getBoundingClientRect().top - desiredTop;
      if (Math.abs(delta) >= 0.5) {
        scroller.scrollTop = Math.max(0, scroller.scrollTop + delta);
      }
    }

    function fallbackFocus(enabled, anchor) {
      const scroller = scrollerOf();
      if (scroller.scrollTop > 0) {
        const box = scroller.getBoundingClientRect();
        const desiredY = anchor ? (pointer ? anchor.viewportTop : box.top + anchor.offset) : box.top;
        let best = null;
        let bestDist = Infinity;
        for (const item of enabled) {
          const rect = item.getBoundingClientRect();
          if (rect.top >= box.top - 0.5 && rect.bottom <= box.bottom + 0.5) {
            const dist = Math.abs(rect.top - desiredY);
            if (dist < bestDist) {
              bestDist = dist;
              best = item;
            }
          }
        }
        if (best) return best;
      }
      return enabled[0] ?? null;
    }

    function refresh(opening = false) {
      if (menu.hidden) return;
      const focused = menu.contains(document.activeElement) ? key(document.activeElement) : null;
      const anchor = opening ? null : captureAnchor(scrollerOf());
      const changed = render();
      if (changed === false && !opening) return;
      const enabled = items();
      for (const item of enabled) item.tabIndex = -1;
      popover.position();
      if (!opening && anchor) {
        restoreAnchor(anchor);
      }
      if (focused !== null) {
        const target = enabled.find(item => key(item) === focused) ?? fallbackFocus(enabled, anchor);
        if (target && document.activeElement !== target) {
          target.focus({ preventScroll: true });
        }
      }
    }
    const popover = bindPopover(chip, menu, () => {
      pressedKey = null;
      menu.scrollTop = 0;
      refresh(true);
      items()[0]?.focus();
    }, canOpen, undefined, () => {
      pressedKey = null;
      pointer = null;
    });
    menu.addEventListener('click', (event) => {
      const pressed = pressedKey;
      pressedKey = null;
      if (event.target.closest?.('[aria-disabled="true"]')) {
        event.stopPropagation();
        event.preventDefault();
        return;
      }
      if (pressed !== null) {
        const clicked = event.target.closest?.('[role="menuitem"], [role="menuitemcheckbox"]');
        if (clicked && key(clicked) !== pressed) {
          event.stopPropagation();
          event.preventDefault();
        }
      }
    }, true);
    menu.addEventListener('keydown', (event) => {
      if (event.key === 'Tab') {
        // Let the browser continue from the trigger in the requested direction.
        popover.close(true);
        return;
      }
      const enabled = items();
      const index = enabled.indexOf(document.activeElement);
      let next;
      switch (event.key) {
        case 'Home': next = 0; break;
        case 'End': next = enabled.length - 1; break;
        case 'ArrowDown': next = (index + 1) % enabled.length; break;
        case 'ArrowUp': next = (index - 1 + enabled.length) % enabled.length; break;
        default: return;
      }
      event.preventDefault();
      enabled[next]?.focus();
    });
    return { close: popover.close, refresh: () => refresh(false) };
  }

  // pageBody is the element the dialog covers, or a function naming the elements it covers as it opens.
  function bindPanelDialog(scrim, dialog, pageBody, onDismiss) {
    let returnFocusId = null;
    let covered = [];
    function open(focusTarget, triggerId) {
      window.tpNumericDrafts?.settle();
      returnFocusId = triggerId || document.activeElement?.id || null;
      dismissDialog = onDismiss;
      for (const each of covered) each.inert = false;
      covered = typeof pageBody === 'function' ? pageBody() : [pageBody];
      for (const each of covered) each.inert = true;
      scrim.hidden = false;
      dialog.hidden = false;
      dialog.querySelector('.dialog-body').scrollTop = 0;
      if (focusTarget) {
        focusTarget.focus();
      }
    }
    function close(restoreFocus, fallbackFocus, beforeRestore) {
      const wasOpen = !scrim.hidden || !dialog.hidden;
      const focusId = returnFocusId;
      returnFocusId = null;
      if (dismissDialog === onDismiss) dismissDialog = null;
      scrim.hidden = true;
      dialog.hidden = true;
      for (const each of covered) each.inert = false;
      covered = [];
      if (beforeRestore) {
        beforeRestore();
      }
      if (wasOpen && restoreFocus) {
        const raw = focusId && document.getElementById(focusId);
        const target = (raw && !raw.disabled && !raw.closest('[hidden]')) ? raw : fallbackFocus;
        if (target && !target.disabled && !target.closest('[hidden]')) {
          target.focus();
        }
      }
    }
    return { open, close };
  }

  document.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape' || (!activePopover && !dismissDialog)) return;
    event.preventDefault();
    if (activePopover) activePopover.close(true);
    else dismissDialog();
  }, true);

  // The part of an element the window and every clipping box around it show, or null when none shows.
  function shownBox(element) {
    if (!element?.isConnected || element.getClientRects().length === 0) return null;
    const rect = element.getBoundingClientRect();
    let [left, top, right, bottom] = [Math.max(rect.left, 0), Math.max(rect.top, 0), Math.min(rect.right, innerWidth), Math.min(rect.bottom, innerHeight)];
    for (let box = element.parentElement; box; box = box.parentElement) {
      const style = getComputedStyle(box);
      if (style.overflowX === 'visible' && style.overflowY === 'visible') continue;
      const clip = box.getBoundingClientRect();
      [left, top, right, bottom] = [Math.max(left, clip.left), Math.max(top, clip.top), Math.min(right, clip.right), Math.min(bottom, clip.bottom)];
    }
    return right > left && bottom > top ? { left, top, right, bottom } : null;
  }

  // An arriving transcript entry closes the open popover only when it lies over where the entry shows (G18): the text
  // to be voiced must be on screen when the page acknowledges it. Any other popover stays open under the traffic.
  function closeOver(elements) {
    if (activePopover) {
      const panel = activePopover.panel.getBoundingClientRect();
      const covers = elements.map(shownBox).some(box => box && box.left < panel.right && box.right > panel.left && box.top < panel.bottom && box.bottom > panel.top);
      if (covers) closeChipMenus();
    }
    window.tpToasts?.place(elements);
  }

  function closeOutside(target) {
    if (activePopover && !activePopover.trigger.contains(target) && !activePopover.panel.contains(target)) {
      activePopover.close(false);
    }
  }
  // A press inside the open popover on what takes no focus (the ticked item, a label, a note) drops focus to nothing:
  // the popover stays open and focus goes back to where it was.
  let pressedInside = false;
  document.addEventListener('pointerdown', event => {
    pressedInside = Boolean(activePopover?.panel.contains(event.target));
  }, true);
  document.addEventListener('pointerup', () => {
    pressedInside = false;
  }, true);
  document.addEventListener('focusin', event => closeOutside(event.target));
  document.addEventListener('focusout', event => {
    if (!activePopover || event.relatedTarget) return;
    if (pressedInside && activePopover.panel.contains(event.target)) {
      pressedInside = false;
      const left = event.target;
      queueMicrotask(() => left.isConnected && !left.disabled && left.focus({ preventScroll: true }));
      return;
    }
    // Replacing a focused menu item also blurs it. Let its render restore focus first.
    queueMicrotask(() => closeOutside(document.activeElement));
  });
  // A menu item that re-renders its menu leaves the click's target detached; the click's path still shows where it was.
  document.addEventListener('click', event => {
    if (activePopover && !event.composedPath().some(node => node === activePopover.trigger || node === activePopover.panel)) {
      activePopover.close(false);
    }
  });
  window.addEventListener('blur', () => activePopover?.close(false));
  // The layout moved under an open popover (its pane scrolled, the window resized, the transcript dock came or went):
  // the popover follows its trigger while the window and every clipping box still show the trigger, and otherwise
  // closes, so it never floats over what replaced the trigger. A jump of the layout (not the user's scroll) needs the
  // whole trigger shown, so the popover never hangs past the window's edge beside a trigger the jump cut off.
  // Whether the element is in sight, whole or in part, inside the window and every box that scrolls or clips it.
  function inSight(element, whole = true) {
    const rect = element.getBoundingClientRect();
    let shown = rect.width > 0 && (whole ? rect.top >= 0 && rect.bottom <= innerHeight : rect.bottom > 0 && rect.top < innerHeight);
    for (let box = element.parentElement; shown && box; box = box.parentElement) {
      if (getComputedStyle(box).overflowY === 'visible') continue;
      const clip = box.getBoundingClientRect();
      shown = whole ? rect.top >= clip.top - 1 && rect.bottom <= clip.bottom + 1 : rect.bottom > clip.top && rect.top < clip.bottom;
    }
    return shown;
  }

  function followTrigger(whole = true) {
    if (activePopover) {
      if (inSight(activePopover.trigger, whole)) activePopover.position();
      else activePopover.close(false);
    }
    window.tpToasts?.place();
  }
  document.addEventListener('scroll', event => {
    if (activePopover && event.target instanceof Element && event.target.contains(activePopover.trigger)) followTrigger(false);
  }, true);
  window.addEventListener('resize', () => {
    followTrigger();
    if (!activePopover) return;
    const focused = document.activeElement;
    if (activePopover.panel.contains(focused)) focused.scrollIntoView({ block: 'nearest', container: 'nearest' });
  });

  return { bindPopover, bindChipMenu, bindPanelDialog, closeChipMenus, closeOver, followTrigger, inSight, shownBox };
})();
