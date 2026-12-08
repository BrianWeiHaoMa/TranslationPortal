'use strict';

// What came of a button's action, said beside the button in a slot whose space is always kept, so nothing moves. A
// success ends by itself; a failure stays, red, until the next try replaces it; a note, plain, until replaced.
function makeActionFeedback(id) {
  const lifetime = 4000;
  const slot = document.getElementById(id);
  let timer = null;

  function say(words, failed, done = Boolean(words) && !failed) {
    clearTimeout(timer);
    timer = null;
    slot.textContent = words;
    // Two lines show beside the button; the whole text stays readable on hover and to a screen reader.
    slot.title = words;
    slot.classList.toggle('is-error', failed);
    slot.classList.toggle('is-done', done);
  }

  return {
    succeeded(words) {
      say(words, false);
      timer = setTimeout(() => say('', false), lifetime);
    },
    failed(words) {
      say(words, true);
    },
    noted(words) {
      say(words, false, false);
    },
    clear() {
      say('', false);
    },
  };
}
