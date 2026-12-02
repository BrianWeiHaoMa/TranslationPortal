'use strict';

// Shared overlay helpers for header chip .menu popovers and panel-scoped .scrim/.dialog modals.
// Keeps .rail, .status, and #live-transcript-dock interactive and unobstructed while a panel dialog is open (G18, G31).
window.tpOverlays = (() => {
  const chipMenus = [];

  function closeChipMenus(except) {
    for (const entry of chipMenus) {
      if (entry.menu !== except && !entry.menu.hidden) {
        entry.close(false);
      }
    }
  }

  function bindChipMenu(chip, menu, onBeforeOpen) {
    function position() {
      const rect = chip.getBoundingClientRect();
      const rail = document.querySelector('.rail').getBoundingClientRect();
      const header = chip.closest('.status').getBoundingClientRect();
      const minLeft = header.left < rail.right ? rail.right + 8 : 8;
      menu.style.maxWidth = Math.max(0, window.innerWidth - minLeft - 8) + 'px';
      const width = menu.offsetWidth;
      const left = Math.max(minLeft, Math.min(rect.right - width, window.innerWidth - width - 8));
      const top = Math.min(rect.bottom + 4, window.innerHeight - 120);
      menu.style.left = left + 'px';
      menu.style.top = top + 'px';
      menu.style.maxHeight = Math.max(100, window.innerHeight - top - 8) + 'px';
    }
    function close(restoreFocus) {
      if (menu.hidden) {
        return;
      }
      menu.hidden = true;
      chip.classList.remove('is-open');
      chip.setAttribute('aria-expanded', 'false');
      if (restoreFocus) {
        chip.focus();
      }
    }
    function open() {
      closeChipMenus(menu);
      if (onBeforeOpen) {
        onBeforeOpen();
      }
      menu.hidden = false;
      chip.classList.add('is-open');
      chip.setAttribute('aria-expanded', 'true');
      position();
      const first = menu.querySelector('button:not(:disabled)');
      if (first) {
        first.focus();
      }
    }
    chip.addEventListener('click', () => (menu.hidden ? open() : close(false)));
    menu.addEventListener('keydown', (event) => {
      if (event.key === 'Escape') {
        event.preventDefault();
        close(true);
      }
    });
    const entry = { chip, menu, close, position };
    chipMenus.push(entry);
    return { close };
  }

  function bindPanelDialog(scrim, dialog, pageBody, onDismiss) {
    let returnFocusId = null;
    function open(focusTarget, triggerId) {
      returnFocusId = triggerId || document.activeElement?.id || null;
      pageBody.inert = true;
      scrim.hidden = false;
      dialog.hidden = false;
      if (focusTarget) {
        focusTarget.focus();
      }
    }
    function close(restoreFocus, fallbackFocus, beforeRestore) {
      const wasOpen = !scrim.hidden || !dialog.hidden;
      const focusId = returnFocusId;
      returnFocusId = null;
      scrim.hidden = true;
      dialog.hidden = true;
      pageBody.inert = false;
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
    scrim.addEventListener('keydown', (event) => {
      if (event.key === 'Escape' && !scrim.hidden) {
        event.preventDefault();
        onDismiss();
      }
    });
    return { open, close };
  }

  document.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape') {
      return;
    }
    for (const entry of chipMenus) {
      if (!entry.menu.hidden) {
        event.preventDefault();
        entry.close(true);
      }
    }
  });
  document.addEventListener('click', (event) => {
    for (const entry of chipMenus) {
      if (!entry.menu.hidden && !entry.chip.contains(event.target) && !entry.menu.contains(event.target)) {
        entry.close(false);
      }
    }
  });
  window.addEventListener('resize', () => {
    for (const entry of chipMenus) {
      if (!entry.menu.hidden) {
        entry.position();
      }
    }
  });

  return { bindChipMenu, bindPanelDialog, closeChipMenus };
})();
