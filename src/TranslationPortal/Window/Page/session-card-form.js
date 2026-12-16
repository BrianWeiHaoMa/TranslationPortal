'use strict';

// Chooses Session's side cards' form: the full form wherever the column has room for it, else the compact form
// (transcript.css). The room is the column's own height, so the header's rows and any notice above the view count,
// with the capture meter's sticky row given back: a capture never changes the form. What the full form needs is
// measured with every status box at its fixed height, so a state change never changes the form either; only a
// resize, a notice arriving or leaving, or a change to the hotkey reminders can.
(() => {
  const side = document.querySelector('.side');
  const view = document.querySelector('.view');
  const meterReading = document.getElementById('session-microphone-reading');
  let measuredFor = null;

  function room() {
    const pad = getComputedStyle(side);
    const inner = side.clientHeight - parseFloat(pad.paddingTop) - parseFloat(pad.paddingBottom);
    const stickyMeter = meterReading.parentElement === view && !meterReading.hidden;
    return inner + (stickyMeter ? meterReading.offsetHeight + parseFloat(getComputedStyle(view).rowGap) : 0);
  }

  function fullFormNeeds() {
    side.classList.add('is-measuring');
    side.classList.remove('is-compact');
    const cards = [...side.children].filter(card => card.getClientRects().length > 0);
    const rowsWhole = [...side.querySelectorAll('.ctl')]
      .every(row => row.getBoundingClientRect().height <= parseFloat(getComputedStyle(row).minHeight) + 0.5);
    const needs = cards.length === 0 ? 0 : cards.at(-1).getBoundingClientRect().bottom - cards[0].getBoundingClientRect().top;
    side.classList.remove('is-measuring');
    return rowsWhole ? needs : Infinity;
  }

  // A control the compact form drops while a banner shows (in-call-reach.css) hands focus to the last control its card
  // still shows, never to the page's body.
  function keepFocusShown() {
    const focused = document.activeElement;
    if (!side.contains(focused) || focused.getClientRects().length > 0) {
      return;
    }
    const shown = [...(focused.closest('.side-card')?.querySelectorAll('button, input, select') ?? [])]
      .filter(control => !control.disabled && control.getClientRects().length > 0);
    if (shown.length > 0) {
      shown.at(-1).focus({ preventScroll: true });
    } else {
      focusMessageReturn();
    }
  }

  function fit() {
    if (side.hidden || side.clientHeight === 0) {
      return;
    }
    // Words, or a part shown or hidden, can change what the full form needs; a further meter reading changes neither.
    const available = room();
    const key = [available, side.clientWidth, side.querySelectorAll('[hidden]').length, side.textContent].join('|');
    if (key !== measuredFor) {
      measuredFor = key;
      side.classList.toggle('is-compact', fullFormNeeds() > available);
    }
    keepFocusShown();
  }

  new ResizeObserver(fit).observe(side);
  window.tpSessionCards = { fit };
})();
