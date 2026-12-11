'use strict';

// An entry the host says left the transcript (G18): an utterance in which no words were recognized, or one a cancel
// discarded before any. The page removes it only when told, never by guessing from an entry it was sent (Composition
// Window): from the list, the pinned strip and its Copy menu, and so from what Copy copies, with nothing to acknowledge.
// What the reader holds stays where it is; with no entry left, the transcript is empty again.
function makeTranscriptWithdrawal({ transcript, shown, transcriptScroll, transcriptCopy, session, engineFallback, syncLiveDock, dockHeight }) {
  function withdraw(number) {
    const item = shown.get(number);
    if (!item) {
      return;
    }
    window.tpOverlays?.closeOver([item.row, document.getElementById('transcript-pinned')]);
    transcriptCopy.rowGone(item.row);
    const hadFocus = item.row.contains(document.activeElement);
    shown.delete(number);
    item.row.remove();
    // A keyboard user on the row that left lands on the newest row's Copy, never on the page itself.
    if (hadFocus) transcript.lastElementChild?.querySelector('.entry-copy')?.focus({ preventScroll: true });
    const empty = shown.size === 0;
    document.getElementById('transcript-empty').hidden = !empty;
    transcript.hidden = empty;
    document.getElementById('copy-transcript').disabled = empty;
    transcriptScroll.withdrawn(number);
    session.withdrawEntry(number);
    engineFallback.refresh();
    syncLiveDock();
    dockHeight.fit();
  }

  return {
    received(message) {
      if (message.type === 'entry-withdrawn') withdraw(message.number);
    },
  };
}
