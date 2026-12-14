'use strict';

// Where the transcript list stands as entries arrive (G18). Following (at the bottom, or scrolled up by less than a
// row), the page reveals each voiced text by scrolling to it and otherwise keeps the newest row in view. Once the reader
// scrolls up past the bottom row, the list stays where they put it, across new entries, revisions and resizes, and keeps
// the passage they were reading when it moves to or from the dock. A strip pinned under it then shows the entry whose
// voiced text is being revealed for voicing, or the latest entry when none awaits its voicing, at the text's full height
// up to the list's, with "↓ N new" counting the distinct entries that arrived or changed since. That button, or
// scrolling back to the bottom, jumps there and ends the strip. The strip holds a copy of the entry's row with its ids
// prefixed and the button in place of its Copy, so its texts wrap as the row's do and the list keeps the one Copy per
// entry that transcript-copy.js owns. page.js calls reveal() after the document shows a revision and before it
// acknowledges it, so the voiced text is on screen then.
function makeTranscriptScroll(transcript, shown) {
  const pinned = document.createElement('div');
  pinned.className = 'transcript-pinned';
  pinned.id = 'transcript-pinned';
  pinned.hidden = true;
  const pinnedRow = document.createElement('ol');
  pinnedRow.className = 'transcript-pinned-row';
  // Scrolled by pointer only: the whole entry is in the list, which the button reaches.
  pinnedRow.tabIndex = -1;
  const jump = document.createElement('button');
  jump.type = 'button';
  jump.className = 'btn btn-small transcript-jump';
  jump.id = 'transcript-jump';
  pinned.append(pinnedRow);
  transcript.after(pinned);

  let held = false;
  // The row at the top of what the reader was reading, and the share of it above the list's top edge.
  let anchor = null;
  let pinnedNumber = null;
  const unseen = new Set();
  // Where the page last left the list, and the list's size then. A scroll event at that position is the page's own; one
  // after the list changed size is the browser keeping its content in place (a resize, a reflow), not the reader.
  let pageTop = null;
  let pageSize = null;
  // Set when the pane moved or hid since the last revision: the position read before that revision is not the reader's.
  let paneMoved = false;
  // The voiced text last revealed for voicing, in the list or the strip, while it awaits its voicing.
  let revealed = null;
  // Room kept above a short list's first row, which fills from the top (transcript.css), after a bar above it shrank.
  let roomAbove = 0;
  // Set when a removal left a held list while its pane was hidden: whether its rows all fit is measured once it shows.
  let fitPending = false;
  // Shows over a revision's new row what its previous row showed over the same texts (transcript-readings.js).
  let decorate = () => {};

  function size() {
    return {
      width: transcript.clientWidth,
      height: transcript.clientHeight,
      content: transcript.scrollHeight,
      top: transcript.getBoundingClientRect().top,
    };
  }

  // The list's own box changed size since the page last left it (not only its content).
  function boxResized() {
    return Boolean(pageSize) && (pageSize.width !== transcript.clientWidth || pageSize.height !== transcript.clientHeight);
  }

  // When a bar above a held list grows or shrinks without changing its width, adjust scrollTop by the top-edge shift so
  // the row and Copy button under a stationary pointer keep their viewport position (G18, G21). A short list, which
  // cannot scroll, takes the shift as room above its first row instead, until it overflows or the pane moves.
  function keepViewport() {
    if (!pageSize || transcript.clientHeight === 0 || pageSize.width !== transcript.clientWidth) {
      return false;
    }
    const short = !held && transcript.scrollHeight <= transcript.clientHeight;
    if (!held && !short) {
      return false;
    }
    const delta = pageSize.top - transcript.getBoundingClientRect().top;
    if (Math.abs(delta) >= 0.5) {
      if (held) transcript.scrollTop = Math.max(0, transcript.scrollTop - delta);
      else keepRoomAbove(Math.max(0, roomAbove + delta));
    }
    settle();
    return true;
  }

  function keepRoomAbove(room) {
    roomAbove = room;
    transcript.style.paddingTop = room > 0 ? room + 'px' : '';
  }

  // After the list's box changed size: a following list goes back to its newest line, or to the voiced text awaiting
  // its voicing; a held one keeps its rows steady if its top edge moved at the same width, and always settles its new
  // size so later reader scrolls are not mistaken for a resize.
  function resized() {
    if (held) {
      if (!keepViewport()) settle();
      return;
    }
    if (!boxResized()) settle();
    else keepPlace(true);
  }

  function sameSize(one, other) {
    return Boolean(one && other) && one.width === other.width && one.height === other.height
      && one.content === other.content && Math.abs(one.top - other.top) < 0.5;
  }

  function readAnchor() {
    const top = transcript.getBoundingClientRect().top + transcript.clientTop;
    const row = Array.from(transcript.children).find((each) => each.getBoundingClientRect().bottom > top);
    return row ? { number: Number(row.dataset.number), share: (top - row.getBoundingClientRect().top) / row.offsetHeight } : null;
  }

  function settle() {
    if (transcript.clientHeight === 0) {
      return;
    }
    pageTop = transcript.scrollTop;
    pageSize = size();
    if (held) {
      anchor = readAnchor();
    }
  }

  // One row, capped at half the list so that a row taller than the list still lets a scroll within it count as a hold.
  function rowHeight() {
    const last = transcript.lastElementChild;
    return Math.min(last ? last.offsetHeight : 0, transcript.clientHeight / 2);
  }

  function toBottom() {
    transcript.scrollTop = transcript.scrollHeight;
    settle();
  }

  // What of the scroller shows a line: below its row's status line where that sticks at the top over the line's columns
  // (the strip's narrow row; the wide row's status sits beside the texts), all of it otherwise. scroll-padding-top in
  // transcript.css only sets where a line revealed at the start sits; it is not what the status line covers.
  function lineView(line, scroller) {
    const box = line.getBoundingClientRect();
    let inset = 0;
    for (const part of line.closest('.entry')?.querySelectorAll('.entry-meta, .transcript-jump') ?? []) {
      const style = getComputedStyle(part);
      const rect = part.getBoundingClientRect();
      if (style.position === 'sticky' && rect.width > 0 && rect.left < box.right && rect.right > box.left) {
        inset = Math.max(inset, (parseFloat(style.top) || 0) + rect.height);
      }
    }
    return { inset, height: scroller.clientHeight - inset };
  }

  // Brings a line into view in its scroller and any clipping ancestor, aligned by `block`: 'start' puts its start at the
  // top of what shows it; 'nearest' moves least to show it whole when it fits there. Scroll positions snap to whole
  // pixels, which can leave a fraction of the line outside; that is corrected.
  function revealLine(line, scroller, block) {
    const shows = lineView(line, scroller);
    line.scrollIntoView({ block, container: 'nearest' });
    line.scrollIntoView({ block: 'nearest' });
    const view = scroller.getBoundingClientRect();
    const box = line.getBoundingClientRect();
    const above = view.top + scroller.clientTop + shows.inset - box.top;
    const below = box.bottom - (view.top + scroller.clientTop + scroller.clientHeight);
    if (above > 0) {
      scroller.scrollTop -= Math.ceil(above);
    } else if (below > 0 && box.height <= shows.height) {
      scroller.scrollTop += Math.ceil(below);
    }
  }

  function awaitsVoicing(number) {
    const item = shown.get(number);
    return Boolean(item && !item.entry.outcome && item.row.querySelector('.voiced-text'));
  }

  function showPinned(restart) {
    const keptScroll = pinnedRow.scrollTop;
    const jumpFocused = document.activeElement === jump;
    const copy = shown.get(pinnedNumber).row.cloneNode(true);
    copy.querySelector('.entry-copy')?.replaceWith(jump);
    // The row's Replay is the list's control: the jump stays the strip's only button.
    copy.querySelector('.entry-replay')?.remove();
    for (const each of [copy, ...copy.querySelectorAll('[id]')]) {
      if (each !== jump) each.id = 'pinned-' + each.id;
    }
    // A copy of a row the list already offers to assistive technology; only the button is the strip's own.
    for (const part of copy.querySelectorAll(':scope > :not(.entry-meta), .entry-status')) {
      part.setAttribute('aria-hidden', 'true');
    }
    // The copied delay button is the list's control, not the strip's: it takes no focus or click here.
    for (const delay of copy.querySelectorAll('button.delay')) {
      delay.inert = true;
      delay.removeAttribute('aria-controls');
      delay.removeAttribute('aria-describedby');
    }
    pinnedRow.replaceChildren(copy);
    if (jumpFocused) jump.focus({ preventScroll: true });
    jump.textContent = '↓ ' + unseen.size + ' new';
    jump.setAttribute('aria-label', 'Jump to the latest entry, ' + unseen.size + ' new');
    pinned.hidden = false;
    const voiced = copy.querySelector('.voiced-text');
    if (!restart) {
      pinnedRow.scrollTop = keptScroll;
    } else if (voiced) {
      revealLine(voiced, pinnedRow, voiced.offsetHeight > lineView(voiced, pinnedRow).height ? 'start' : 'nearest');
    } else {
      pinnedRow.scrollTop = 0;
    }
    // Inside any clipping ancestor; the strip is not inside the list, so the list stays put.
    pinned.scrollIntoView({ block: 'nearest' });
  }

  function endHold() {
    revealed = null;
    held = false;
    fitPending = false;
    anchor = null;
    unseen.clear();
    pinnedNumber = null;
    pinned.hidden = true;
    pinnedRow.replaceChildren();
  }

  function jumpToLatest() {
    endHold();
    toBottom();
  }

  // The reader scrolled the list: back near its bottom ends a hold, anywhere else holds it.
  function readerScrolled(gap) {
    if (gap <= rowHeight()) {
      if (held) {
        jumpToLatest();
      }
    } else {
      held = true;
    }
  }

  // After the document shows a revision of `entry` in `row`, replacing `previous` ({ row, entry }) when it had one;
  // `previousScroll` is the list's position before the document changed.
  function reveal(row, entry, previous, previousScroll) {
    // Before anything is measured, so a revision's row stands as tall as the one it replaced.
    if (previous) decorate(row, previous.row);
    if (roomAbove > 0 && transcript.scrollHeight > transcript.clientHeight) keepRoomAbove(0);
    // A scroll by the reader whose event the browser has not delivered yet still counts.
    if (!paneMoved && pageTop !== null && previousScroll !== pageTop && transcript.clientHeight > 0) {
      readerScrolled(pageSize.content - pageSize.height - previousScroll);
    }
    const translation = row.querySelector('.voiced-text');
    const previousTranslation = previous?.row.querySelector('.voiced-text');
    const justStartedVoicing = previous?.entry.delayMilliseconds === null && entry.delayMilliseconds !== null;
    const reveals = Boolean(translation && (!previousTranslation || justStartedVoicing));
    if (held) {
      unseen.add(entry.number);
      const before = pinnedNumber;
      // The entry whose voiced text is being revealed, kept while it awaits its voicing; otherwise the latest.
      if (reveals) {
        pinnedNumber = entry.number;
      } else if (pinnedNumber === null || !awaitsVoicing(pinnedNumber)) {
        pinnedNumber = Math.max(...shown.keys());
      }
      showPinned(reveals || pinnedNumber !== before);
      if (reveals) revealed = { number: entry.number, line: pinnedRow.querySelector('.voiced-text'), scroller: pinnedRow };
    } else if (reveals) {
      revealLine(translation, transcript, 'start');
      revealed = { number: entry.number, line: translation, scroller: transcript };
    } else if (translation && previousTranslation.textContent === translation.textContent && translation.offsetHeight > transcript.clientHeight) {
      transcript.scrollTop = previousScroll;
    } else if (row === transcript.lastElementChild) {
      transcript.scrollTop = transcript.scrollHeight;
    }
    paneMoved = false;
    settle();
  }

  // After the pane moved between Session and the dock, or the dock appeared, or another view opened.
  function paneShown(revealPending) {
    paneMoved = true;
    keepRoomAbove(0);
    keepPlace(revealPending);
    if (fitPending) endHoldIfWhole();
  }

  // Held, the reader's passage comes back into view; following, the voiced text awaiting its voicing is revealed (when
  // asked) or else the newest line is.
  function keepPlace(revealPending) {
    const row = held && anchor && shown.get(anchor.number)?.row;
    if (row) {
      transcript.scrollTop += row.getBoundingClientRect().top - transcript.getBoundingClientRect().top - transcript.clientTop + anchor.share * row.offsetHeight;
      settle();
      return;
    }
    if (held) {
      settle();
      return;
    }
    const pendingTranslation = revealPending && transcript.querySelector('.entry:has(.outcome.pending) .voiced-text');
    if (pendingTranslation) {
      revealLine(pendingTranslation, transcript, 'start');
      settle();
    } else {
      toBottom();
    }
  }

  // After the dock hid with the pane in it: its position reads 0 until it shows again.
  function paneHidden() {
    paneMoved = true;
    keepRoomAbove(0);
    pageTop = null;
    pageSize = null;
  }

  transcript.addEventListener('scroll', () => {
    if (transcript.clientHeight === 0 || transcript.scrollTop === pageTop) {
      return;
    }
    if (pageSize && !sameSize(size(), pageSize)) {
      resized();
      return;
    }
    readerScrolled(transcript.scrollHeight - transcript.clientHeight - transcript.scrollTop);
    settle();
  });

  jump.addEventListener('click', () => {
    const hadFocus = document.activeElement === jump;
    jumpToLatest();
    // The button goes with the strip; a keyboard user lands on the latest entry's Copy, brought into view.
    if (hadFocus) {
      transcript.lastElementChild?.querySelector('.entry-copy')?.focus();
      settle();
    }
  });
  // A resize (the window, the dock's share) is the page's place to keep, so the reader's next scroll reads as theirs.
  new ResizeObserver(() => {
    if (transcript.clientHeight > 0) resized();
  }).observe(transcript);

  function awaitingVoicing() {
    return Array.from(shown.keys()).some(awaitsVoicing);
  }

  // How much of the voiced text last revealed is out of its scroller's view, while it awaits its voicing.
  function shortfall() {
    if (!revealed || !revealed.line?.isConnected || !awaitsVoicing(revealed.number)) {
      return 0;
    }
    return Math.max(0, revealed.line.getBoundingClientRect().height - lineView(revealed.line, revealed.scroller).height);
  }

  // After the pane grew to show the voiced text last revealed: shown again at its start.
  function revealAgain() {
    if (revealed?.line?.isConnected) {
      revealLine(revealed.line, revealed.scroller, 'start');
      settle();
    }
  }

  // After the pane came back with entries the reader has not seen (transcript-dock-collapse.js): any earlier hold ends,
  // and the list stands at its newest row, or with `row` (the latest failure) in view, from its start when it is taller
  // than the list, held there when that is above the newest row.
  function showLatest(row) {
    jumpToLatest();
    if (row && (row !== transcript.lastElementChild || row.offsetHeight > transcript.clientHeight)) {
      revealLine(row, transcript, 'nearest');
      readerScrolled(transcript.scrollHeight - transcript.clientHeight - transcript.scrollTop);
      settle();
    }
  }

  // After the rows of entries `numbers` were removed (G18): the strip never shows them, and the list is left where it
  // stands, rows that left from below the reader moving nothing; the position is read again, once, so the browser's
  // clamp is the page's.
  function withdrawn(numbers) {
    for (const number of numbers) {
      unseen.delete(number);
      if (revealed?.number === number) revealed = null;
    }
    if (shown.size === 0) {
      endHold();
      keepRoomAbove(0);
    } else if (pinnedNumber !== null && unseen.size === 0) {
      // Nothing that arrived since the reader scrolled up is left: the strip goes, and the list stays held.
      pinnedNumber = null;
      pinned.hidden = true;
      pinnedRow.replaceChildren();
    } else if (pinnedNumber !== null) {
      const restart = numbers.includes(pinnedNumber);
      if (restart) pinnedNumber = Math.max(...unseen);
      showPinned(restart);
    }
    settle();
  }

  // Once the page has laid itself out after a removal: a held list whose rows now all fit it, measured without the
  // strip (which can take all of the list's room), stops holding, since no scroll could end a hold on a list that
  // cannot move. One that still scrolls stays held, even near its bottom, so a voiced text in the strip stays in view.
  // With the pane hidden, the measure waits for paneShown.
  function endHoldIfWhole() {
    if (!held) {
      return;
    }
    const stripShown = !pinned.hidden;
    pinned.hidden = true;
    fitPending = transcript.clientHeight === 0;
    if (!fitPending && transcript.scrollHeight <= transcript.clientHeight) {
      endHold();
      settle();
      return;
    }
    // Edge gives back the place it clamped while the list was taller once the strip returns in the same turn.
    pinned.hidden = !stripShown;
  }

  // After rows changed height in place (readings shown or taken away): the reader's passage comes back into view, or a
  // following list keeps the voiced text awaiting its voicing, else its newest line; the strip's copy keeps its voiced
  // text awaiting voicing in its view, as when it was pinned, even where the strip has taken all of the list's room.
  function rowsResized() {
    if (transcript.clientHeight > 0) keepPlace(true);
    const voiced = !pinned.hidden && pinnedNumber !== null && awaitsVoicing(pinnedNumber) && pinnedRow.querySelector('.voiced-text');
    if (voiced) revealLine(voiced, pinnedRow, voiced.offsetHeight > lineView(voiced, pinnedRow).height ? 'start' : 'nearest');
  }

  // `each(row, previousRow)` shows over a revision's row what the row it replaced showed over the same texts.
  function decorateRows(each) {
    decorate = each;
  }

  return { reveal, paneShown, paneHidden, awaitingVoicing, shortfall, revealAgain, withdrawn, endHoldIfWhole, keepViewport, showLatest, rowsResized,
    decorateRows };
}
