'use strict';

// The one floating message surface: a short-lived green confirmation of something done, in the host's words. It takes no
// focus and lies in the band between the status header and the view's content, so it moves nothing and covers neither
// the transcript nor a control. A refusal, a failure or a missing thing is never only a toast.
window.tpToasts = (() => {
  const lifetime = 4000;
  const host = document.getElementById('toasts');
  const showing = new Map();

  function end(key) {
    const toast = showing.get(key);
    showing.delete(key);
    toast?.element.remove();
  }

  return {
    // The same key replaces the words showing and starts its lifetime again; another key shows beside it.
    show(key, text) {
      const words = String(text ?? '');
      if (!words) {
        return;
      }
      let toast = showing.get(key);
      if (toast) {
        clearTimeout(toast.timer);
      } else {
        const element = document.createElement('p');
        element.className = 'toast';
        element.dataset.key = key;
        host.append(element);
        toast = { element };
        showing.set(key, toast);
      }
      toast.element.textContent = words;
      toast.element.title = words;
      toast.timer = setTimeout(() => end(key), lifetime);
    },
  };
})();
