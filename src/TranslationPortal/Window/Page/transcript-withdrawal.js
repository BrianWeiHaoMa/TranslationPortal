'use strict';

// Entries the host says left the transcript (G18): an utterance in which no words were recognized, or one a cancel
// discarded before any. The page removes them only when told, never by guessing from an entry it was sent (Composition
// Window): from the list, the pinned strip and its Copy menu, and so from what Copy copies, and from the collapsed
// dock's counts, with nothing to acknowledge. What the reader holds stays where it is; with no entry left, the
// transcript is empty again. entriesRemoved(numbers) is the one removal path, whatever message names the entries.
function makeTranscriptWithdrawal({ transcript, shown, transcriptScroll, transcriptCopy, session, engineFallback, syncLiveDock, dockHeight, dockCollapse }) {
  function remove(number) {
    const item = shown.get(number);
    if (!item) {
      return false;
    }
    window.tpOverlays?.closeOver([item.row, document.getElementById('transcript-pinned')]);
    transcriptCopy.rowGone(item.row);
    const hadFocus = item.row.contains(document.activeElement);
    shown.delete(number);
    item.row.remove();
    // A keyboard user on the row that left lands on the newest row's Copy, never on the page itself.
    if (hadFocus) transcript.lastElementChild?.querySelector('.entry-copy')?.focus({ preventScroll: true });
    transcriptScroll.withdrawn(number);
    session.withdrawEntry(number);
    return true;
  }

  function entriesRemoved(numbers) {
    // Each removal runs, then the rest once; a number the page never showed changes nothing.
    if (!numbers.map(remove).includes(true)) {
      return;
    }
    const empty = shown.size === 0;
    document.getElementById('transcript-empty').hidden = !empty;
    transcript.hidden = empty;
    document.getElementById('copy-transcript').disabled = empty;
    dockCollapse.entriesRemoved(numbers);
    engineFallback.refresh();
    syncLiveDock();
    dockHeight.fit();
  }

  return {
    entriesRemoved,
    received(message) {
      if (message.type === 'entry-withdrawn') entriesRemoved([message.number]);
    },
  };
}
