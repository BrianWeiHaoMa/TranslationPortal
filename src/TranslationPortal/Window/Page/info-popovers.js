'use strict';

// An explanation behind a small info button: the button names what it explains and controls the popover holding the
// words, which follows the button in reading order and stays the control's accessible description while hidden. Bound
// through tpOverlays.bindPopover, so it is the one open popover: Escape, a click elsewhere, focus leaving, a chip menu
// and a transcript acknowledgment close it (G18), and it is positioned inside the window, clear of the rail.
(() => {
  for (const button of document.querySelectorAll('.info-button')) {
    window.tpOverlays.bindPopover(button, document.getElementById(button.getAttribute('aria-controls')));
  }
})();
