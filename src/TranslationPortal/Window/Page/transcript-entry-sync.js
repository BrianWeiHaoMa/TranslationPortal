'use strict';

// Transcript entry wire insertion and finished-replay coalescing (G18, R1). Every entry revision enters #transcript
// synchronously in arrival order using an O(1) tail fast path (binary search for out-of-order numbers) and posts its
// acknowledgment in wire order. For finished replayed history while not scroll-held, post-entry layout and streak
// refreshes coalesce until the next frame or any non-replayed, unfinished/awaiting-voicing, withdrawal, clear, or
// view/navigation event.
// Keep the newest tail rows uncontained so arriving entries render synchronously before acknowledgment (G18).
const recentUncontainedRows = 24;

function uncontainRecentTranscriptRows(transcript) {
  for (let i = Math.max(0, transcript.children.length - recentUncontainedRows); i < transcript.children.length; i++) {
    transcript.children[i].classList.remove('is-contained');
  }
}

function insertTranscriptRow(transcript, row, number) {
  const last = transcript.lastElementChild;
  if (!last || Number(last.dataset.number) < number) {
    transcript.append(row);
    const older = transcript.children[transcript.children.length - recentUncontainedRows - 1];
    if (older) older.classList.add('is-contained');
    return;
  }
  const children = transcript.children;
  let low = 0;
  let high = children.length;
  while (low < high) {
    const mid = (low + high) >>> 1;
    if (Number(children[mid].dataset.number) > number) {
      high = mid;
    } else {
      low = mid + 1;
    }
  }
  transcript.insertBefore(row, children[low] || null);
  if (low < children.length - recentUncontainedRows) {
    row.classList.add('is-contained');
  }
  const older = children[children.length - recentUncontainedRows - 1];
  if (older) older.classList.add('is-contained');
}

function makeTranscriptEntrySync({
  transcript, transcriptEmpty, shown, element, rowControls, session, engineFallback,
  transcriptCopy, transcriptScroll, dockCollapse, dockHeight, syncLiveDock, postAcknowledged,
}) {
  let lastSyncEmpty = true;
  let lastSyncCallEntry = false;
  let replayPending = false;
  let flushRaf = null;
  let flushTimer = null;

  function hasCallEntry() {
    for (const each of shown.values()) {
      if (!each.entry.isTest) {
        return true;
      }
    }
    return false;
  }

  function recordDockSync(empty, callEntry) {
    lastSyncEmpty = empty;
    lastSyncCallEntry = callEntry;
  }

  function cancelScheduledFlush() {
    if (flushRaf !== null) {
      cancelAnimationFrame(flushRaf);
      flushRaf = null;
    }
    if (flushTimer !== null) {
      clearTimeout(flushTimer);
      flushTimer = null;
    }
  }

  function flush() {
    if (!replayPending) {
      return;
    }
    replayPending = false;
    cancelScheduledFlush();
    engineFallback.refresh();
    transcriptScroll.finishReplay();
    dockHeight.fit();
    const last = transcript.lastElementChild;
    if (last) {
      window.tpOverlays?.closeOver([last, document.getElementById('transcript-pinned'), document.getElementById('dock-minimized')]);
    }
  }

  function scheduleFlush() {
    if (flushRaf !== null || flushTimer !== null) {
      return;
    }
    if (document.hidden) {
      flushTimer = setTimeout(() => {
        flushTimer = null;
        flush();
      }, 0);
      return;
    }
    flushRaf = requestAnimationFrame(() => {
      flushRaf = null;
      flush();
    });
  }

  document.addEventListener('visibilitychange', () => {
    if (document.hidden && replayPending && flushRaf !== null) {
      cancelScheduledFlush();
      scheduleFlush();
    }
  });

  function syncDockIfNeeded(entry, emptyFocus) {
    if (lastSyncEmpty || (!entry.isTest && !lastSyncCallEntry)) {
      syncLiveDock(emptyFocus);
    }
  }

  // Shows the entry unless a later revision of it is already shown, then acknowledges the revision the page shows:
  // the acknowledgment follows the document showing it, so nothing is voiced that the page does not show (G18).
  function showEntry(entry) {
    if (entry.replayed && entry.outcome && !replayPending) {
      transcriptScroll.captureReaderScroll();
    }
    const canCoalesce = Boolean(entry.replayed && entry.outcome && !transcriptScroll.isHeld());
    if (!canCoalesce) {
      flush();
    }
    const current = shown.get(entry.number);
    if (current && current.revision > entry.revision) {
      return;
    }
    if (!current || current.revision < entry.revision) {
      const previousScroll = canCoalesce ? 0 : transcript.scrollTop;
      // A keyboard user on this entry's Copy or delay keeps it through the revision: the new row takes both buttons.
      const focused = current?.row.contains(document.activeElement) ? document.activeElement : null;
      const row = buildTranscriptRow(entry, rowControls, current?.row, element);
      if (current) {
        if (current.row.classList.contains('is-contained')) {
          row.classList.add('is-contained');
        }
        current.row.replaceWith(row);
        if (focused && row.contains(focused)) {
          // Without scrolling: the list's position is transcript-scroll.js's to decide.
          focused.focus({ preventScroll: true });
        }
      } else {
        insertTranscriptRow(transcript, row, entry.number);
      }
      shown.set(entry.number, { revision: entry.revision, row, entry });
      transcriptScroll.noteEntry(entry);
      session.showEntry(entry);
      const emptyFocus = !transcriptEmpty.hidden && transcriptEmpty.contains(document.activeElement) ? document.activeElement : null;
      transcriptEmpty.hidden = true;
      transcript.hidden = false;
      transcriptCopy.offer();
      if (canCoalesce) {
        if (current) {
          transcriptScroll.decorateRevision(row, current.row);
        }
        syncDockIfNeeded(entry, emptyFocus);
        replayPending = true;
        scheduleFlush();
      } else {
        engineFallback.refresh();
        syncDockIfNeeded(entry, emptyFocus);
        // The text to be voiced can precede newer captures: reveal it, or pin it under a list the reader scrolled up.
        transcriptScroll.reveal(row, entry, current, previousScroll);
        dockCollapse.entryShown(entry);
      }
    }
    if (!canCoalesce) {
      dockHeight.fit();
      // Last before acknowledging, once the dock has its height: a popover over the row, the strip or the collapsed bar closes (G18).
      window.tpOverlays?.closeOver([shown.get(entry.number).row, document.getElementById('transcript-pinned'), document.getElementById('dock-minimized')]);
    }
    postAcknowledged(entry.number, entry.revision);
  }

  return { showEntry, flush, hasCallEntry, recordDockSync };
}
