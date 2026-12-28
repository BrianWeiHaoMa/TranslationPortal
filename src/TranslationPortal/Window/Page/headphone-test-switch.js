'use strict';

// "Test in headphones" in the transcript's head: one switch that turns the headphone test on and off while Outgoing is
// off, and stays on across utterances until the user turns it off (G29). It shows as on from the moment the test is
// asked for, through its preparation. Session's empty transcript keeps its own button to turn the test on, so the
// switch steps aside there until the test is on.
function makeHeadphoneTestSwitch(postIntent) {
  const toggle = document.getElementById('headphone-test-switch');
  // Kept hidden on the transcript pane outside #session-pane-actions: hidden elements referenced by aria-describedby
  // supply the accessible description without entering visual fit checks or rendered text.
  const reasonNote = document.createElement('span');
  reasonNote.id = 'headphone-test-switch-reason';
  reasonNote.hidden = true;
  document.getElementById('session-view').append(reasonNote);
  let view = null;
  let empty = true;

  function render() {
    if (!view) {
      return;
    }
    const test = view.headphoneTest;
    const matching = Boolean(view.volumeMatch?.activeToken);
    const unready = !test.active && (matching || test.lacks.length > 0);
    toggle.hidden = view.outgoing.mode !== 'off' || (empty && !test.active);
    toggle.disabled = toggle.hidden || unready;
    toggle.setAttribute('aria-checked', String(test.active));
    const reason = !toggle.hidden && unready ? (matching ? 'Finish or cancel Match my volume first.' : headphoneTestReason(view)) : '';
    toggle.title = reason;
    reasonNote.textContent = reason;
    if (reason) toggle.setAttribute('aria-describedby', reasonNote.id);
    else toggle.removeAttribute('aria-describedby');
  }

  toggle.addEventListener('click', () => {
    if (toggle.getAttribute('aria-checked') === 'true') postIntent('stop-headphone-test', {});
    else window.tpShell.startHeadphoneTest();
  });

  return {
    element: toggle,
    show(next) {
      view = next;
      render();
    },
    transcriptEmpty(isEmpty) {
      empty = isEmpty;
      render();
    },
  };
}
