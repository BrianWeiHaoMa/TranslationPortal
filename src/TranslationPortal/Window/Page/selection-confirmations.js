'use strict';

// One confirmation per selection (G16, G24). A profile or engine selection's save and the clearing of conversation
// memory it caused arrive apart, in either order (an engine clears only once prepared), so they are joined by the
// subject the host gives both, never by arrival time: one toast names the selection and leads with the host's clause
// when that very selection cleared memory, so a long name, never the clearing, is what a narrow window cuts. An engine's
// confirmation stays while that engine is prepared, however long that takes, whichever of the view naming the engine
// being prepared and the save's answer arrives first. A clearing with no confirmation showing for its selection says so
// on its own.
window.tpSelectionConfirmations = (() => {
  // Saves share one toast key, so a selection replaces an earlier save's confirmation.
  const key = 'save';
  let last = null;
  let preparingSubject = null;

  function showingFor(subject) {
    return last?.subject === subject && window.tpToasts.showing(key) === last.shown ? last : null;
  }

  function holdWhilePreparing() {
    const waiting = preparingSubject != null && showingFor(preparingSubject)?.confirmed === true && !last.clause;
    window.tpToasts.hold(key, 'preparing', waiting);
  }

  function show(state) {
    state.shown = !state.confirmed ? state.clearedWords
      : state.clause ? state.clause + ' · ' + state.words
        : state.words;
    window.tpToasts.show(key, state.shown);
    last = state;
    holdWhilePreparing();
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
      preparingSubject = subject ?? null;
      holdWhilePreparing();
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
