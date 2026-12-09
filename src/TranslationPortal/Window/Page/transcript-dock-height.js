'use strict';

// Below a profile dialog the docked transcript rests at one entry's strip (page.css), so the dialog keeps its fields in view. A voiced text revealed for voicing, in the list or in the strip pinned under a list the reader scrolled up,
// grows it to that text's full height, up to what the dialog's title and actions leave, before the page acknowledges
// the entry; it rests again once no entry awaits its voicing (G18). page.js calls fit() after each revision's reveal.
function makeTranscriptDockHeight(viewMain, liveDock, transcriptScroll) {
  const property = '--dock-reveal-height';

  function rest() {
    viewMain.style.removeProperty(property);
  }

  function fit() {
    if (!transcriptScroll.awaitingVoicing()) {
      rest();
      return;
    }
    if (!viewMain.querySelector(':scope > .view-content > .scrim:not([hidden])') || liveDock.hidden) {
      return;
    }
    // A grown strip can wrap its texts anew, so it is measured again; past the cap it stops growing.
    for (let pass = 0; pass < 3; pass++) {
      const missing = transcriptScroll.shortfall();
      if (missing <= 0) {
        return;
      }
      const before = liveDock.getBoundingClientRect().height;
      viewMain.style.setProperty(property, Math.ceil(before + missing) + 'px');
      transcriptScroll.revealAgain();
      if (liveDock.getBoundingClientRect().height <= before) {
        return;
      }
    }
  }

  return { fit, rest };
}
