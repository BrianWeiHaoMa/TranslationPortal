'use strict';

// Entries the host says left the transcript (G18): an utterance in which no words were recognized, or one a cancel
// discarded before any (entry-withdrawn), and the finished entries the user cleared (transcript-cleared). The page
// removes them only when told, never by guessing from an entry it was sent (Composition Window): from the list, the
// pinned strip, their Copy menus and delay steps in the body, and so from what Copy copies, and from the collapsed
// dock's counts, with nothing to acknowledge. What the reader holds stays where it is; with no entry left, the
// transcript is empty again. entriesRemoved(numbers) is the one removal path, whatever message names the entries.
function makeTranscriptWithdrawal({ transcript, shown, transcriptScroll, transcriptCopy, rowControls, session, engineFallback, syncLiveDock, dockHeight, dockCollapse }) {
  // Writes only, so a clear of hundreds of rows lays the page out once, not once per row.
  function remove(number) {
    const item = shown.get(number);
    if (!item) {
      return false;
    }
    transcriptCopy.rowGone(item.row);
    rowControls.rowDelayGone(item.row);
    shown.delete(number);
    item.row.remove();
    return true;
  }

  // Focus on what left, or on what a removal disabled or hid, goes to a control still shown, never to the page itself:
  // the newest row's Copy where the list shows it, else the transcript's Copy, else the view's rail item.
  function focusAfterRemoval() {
    const list = transcript.getBoundingClientRect();
    const rowCopy = transcript.lastElementChild?.querySelector('.entry-copy');
    const box = rowCopy?.getBoundingClientRect();
    const transcriptCopyButton = document.getElementById('copy-transcript');
    const target = box && box.top >= list.top && box.bottom <= list.bottom && rowCopy.checkVisibility() ? rowCopy
      : !transcriptCopyButton.disabled && transcriptCopyButton.checkVisibility() ? transcriptCopyButton
        : document.querySelector('.rail [aria-current="page"]');
    target?.focus({ preventScroll: true });
  }

  function focusLost(element) {
    return element !== document.body && (!element.isConnected || element.disabled || !element.checkVisibility());
  }

  function entriesRemoved(numbers) {
    const rows = numbers.map((number) => shown.get(number)?.row).filter(Boolean);
    // A number the page never showed changes nothing.
    if (rows.length === 0) {
      return;
    }
    window.tpOverlays?.closeOver([...rows, document.getElementById('transcript-pinned')]);
    const focused = document.activeElement;
    const removed = numbers.filter(remove);
    transcriptScroll.withdrawn(removed);
    session.withdrawEntries(removed);
    const empty = shown.size === 0;
    document.getElementById('transcript-empty').hidden = !empty;
    transcript.hidden = empty;
    document.getElementById('copy-transcript').disabled = empty;
    dockCollapse.entriesRemoved(numbers);
    engineFallback.refresh();
    syncLiveDock();
    dockHeight.fit();
    transcriptScroll.endHoldIfWhole();
    if (focused && focusLost(focused)) focusAfterRemoval();
  }

  return {
    entriesRemoved,
    focusAfterRemoval,
    received(message) {
      if (message.type === 'entry-withdrawn') entriesRemoved([message.number]);
      else if (message.type === 'transcript-cleared') entriesRemoved(message.removed);
    },
  };
}
