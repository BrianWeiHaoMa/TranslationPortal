'use strict';

// What came of a button's action, said beside the button in a slot whose space is always kept, so nothing moves. A
// success ends by itself; a failure stays, red, until the next try replaces it.
function makeActionFeedback(id) {
  const lifetime = 4000;
  const slot = document.getElementById(id);
  let timer = null;

  function say(words, failed) {
    clearTimeout(timer);
    timer = null;
    slot.textContent = words;
    // Two lines show beside the button; the whole text stays readable on hover and to a screen reader.
    slot.title = words;
    slot.classList.toggle('is-error', failed);
    slot.classList.toggle('is-done', Boolean(words) && !failed);
  }

  return {
    succeeded(words) {
      say(words, false);
      timer = setTimeout(() => say('', false), lifetime);
    },
    failed(words) {
      say(words, true);
    },
    clear() {
      say('', false);
    },
  };
}
