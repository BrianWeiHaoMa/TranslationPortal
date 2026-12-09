'use strict';

// Shared overlay helpers for anchored popovers (header chip .menu lists, info popovers) and panel-scoped .scrim/.dialog modals.
// Keeps .rail, .status, and #live-transcript-dock interactive and unobstructed while a panel dialog is open (G18, G31).
window.tpOverlays = (() => {
  let activePopover = null;
  let dismissDialog = null;

  function closeChipMenus() {
    activePopover?.close(activePopover.panel.contains(document.activeElement));
  }

  // canOpen, when given, can leave a closed popover closed so the trigger's own click acts instead (an entry's Copy
  // with one text copies it at once).
  function bindPopover(chip, menu, onOpen, canOpen) {
    function position() {
      const rect = chip.getBoundingClientRect();
      const rail = document.querySelector('.rail').getBoundingClientRect();
      const minLeft = rail.right + 8;
      menu.style.maxWidth = Math.max(0, window.innerWidth - minLeft - 8) + 'px';
      const width = menu.offsetWidth;
      const left = Math.max(minLeft, Math.min(rect.right - width, window.innerWidth - width - 8));
      const below = window.innerHeight - rect.bottom - 12;
      const above = rect.top - 12;
      const openAbove = menu.scrollHeight > below && above > below;
      menu.style.maxHeight = Math.max(0, openAbove ? above : below) + 'px';
      menu.style.left = left + 'px';
      menu.style.top = (openAbove ? rect.top - 4 - menu.offsetHeight : rect.bottom + 4) + 'px';
    }
    function close(restoreFocus) {
      if (menu.hidden) {
        return;
      }
      activePopover = null;
      menu.hidden = true;
      chip.classList.remove('is-open');
      chip.setAttribute('aria-expanded', 'false');
      if (restoreFocus) {
        chip.focus();
      }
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

  function bindChipMenu(chip, menu, render, { canOpen } = {}) {
    const items = () => Array.from(menu.querySelectorAll(':is([role="menuitem"], [role="menuitemcheckbox"]):not(:disabled)'));
    const key = (item) => item.dataset.focusKey ?? item.id;
    function refresh() {
      if (menu.hidden) return;
      const focused = menu.contains(document.activeElement) ? key(document.activeElement) : null;
      render();
      const enabled = items();
      for (const item of enabled) item.tabIndex = -1;
      popover.position();
      if (focused !== null) (enabled.find(item => key(item) === focused) ?? enabled[0])?.focus();
    }
    const popover = bindPopover(chip, menu, () => {
      refresh();
      items()[0]?.focus();
    }, canOpen);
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
    return { close: popover.close, refresh };
  }

  // pageBody is the element the dialog covers, or a function naming the elements it covers as it opens.
  function bindPanelDialog(scrim, dialog, pageBody, onDismiss) {
    let returnFocusId = null;
    let covered = [];
    function open(focusTarget, triggerId) {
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

  function closeOutside(target) {
    if (activePopover && !activePopover.trigger.contains(target) && !activePopover.panel.contains(target)) {
      activePopover.close(false);
    }
  }
  document.addEventListener('focusin', event => closeOutside(event.target));
  document.addEventListener('focusout', event => {
    // Replacing a focused menu item also blurs it. Let its render restore focus first.
    if (activePopover && !event.relatedTarget) queueMicrotask(() => closeOutside(document.activeElement));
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
  function followTrigger(whole = true) {
    if (!activePopover) return;
    const trigger = activePopover.trigger.getBoundingClientRect();
    let shown = trigger.width > 0 && (whole ? trigger.top >= 0 && trigger.bottom <= innerHeight : trigger.bottom > 0 && trigger.top < innerHeight);
    for (let box = activePopover.trigger.parentElement; shown && box; box = box.parentElement) {
      if (getComputedStyle(box).overflowY === 'visible') continue;
      const clip = box.getBoundingClientRect();
      shown = whole ? trigger.top >= clip.top - 1 && trigger.bottom <= clip.bottom + 1 : trigger.bottom > clip.top && trigger.top < clip.bottom;
    }
    if (shown) activePopover.position();
    else activePopover.close(false);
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

  return { bindPopover, bindChipMenu, bindPanelDialog, closeChipMenus, followTrigger };
})();
