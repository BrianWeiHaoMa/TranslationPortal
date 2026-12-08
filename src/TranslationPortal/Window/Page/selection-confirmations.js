'use strict';

// One confirmation per selection (G16, G24). A profile or engine selection's save and the clearing of conversation
// memory it caused arrive apart, in either order (an engine clears only once prepared), so they are joined by the
// subject the host gives both, never by arrival time: one toast names the selection and adds the clause when that very
// selection cleared memory. An engine's confirmation stays while that engine is prepared, however long that takes. A
// clearing with no confirmation showing for its selection says so on its own.
window.tpSelectionConfirmations = (() => {
  // Saves share one toast, so a selection replaces an earlier save's confirmation instead of showing beside it.
  const key = 'save';
  let last = null;

  function showingFor(subject) {
    return last?.subject === subject && window.tpToasts.showing(key) === last.shown ? last : null;
  }

  function show(state) {
    state.shown = !state.confirmed ? state.clearedWords
      : state.clause ? state.words.replace(/\.$/, '') + ' · ' + state.clause + '.'
        : state.words;
    window.tpToasts.show(key, state.shown);
    last = state;
  }

  return {
    confirmed(subject, words) {
      const same = showingFor(subject);
      if (same && !same.confirmed) {
        show({ ...same, confirmed: true, words });
      } else {
        show({ subject, confirmed: true, words, clause: null });
      }
    },
    // The view names the selection whose engine is still being prepared, or null.
    preparing(subject) {
      const waiting = subject != null && showingFor(subject)?.confirmed === true && !last.clause;
      window.tpToasts.hold(key, 'preparing', waiting);
    },
    cleared(subject, words, clause) {
      const same = showingFor(subject);
      if (same?.confirmed && !same.clause) {
        show({ ...same, clause });
      } else {
        show({ subject, confirmed: false, clearedWords: words, clause });
      }
    },
  };
})();
