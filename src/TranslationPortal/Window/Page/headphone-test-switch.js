'use strict';

// "Test in headphones" in the transcript's head: one switch that turns the headphone test on and off while Outgoing is
// off, and stays on across utterances until the user turns it off (G29). It shows as on from the moment the test is
// asked for, through its preparation. Session's empty transcript keeps its own button to turn the test on, so the
// switch steps aside there until the test is on.
function makeHeadphoneTestSwitch(postIntent) {
  const toggle = document.getElementById('headphone-test-switch');
  let view = null;
  let empty = true;

  function render() {
    if (!view) {
      return;
    }
    const test = view.headphoneTest;
    const unready = !test.active && test.lacks.length > 0;
    toggle.hidden = view.outgoing.mode !== 'off' || (empty && !test.active);
    toggle.disabled = toggle.hidden || unready;
    toggle.setAttribute('aria-checked', String(test.active));
    toggle.title = unready ? 'Test needs: ' + setupLackWords(view, test.lacks[0]) : '';
  }

  toggle.addEventListener('click', () => {
    postIntent(toggle.getAttribute('aria-checked') === 'true' ? 'stop-headphone-test' : 'start-headphone-test', {});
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
