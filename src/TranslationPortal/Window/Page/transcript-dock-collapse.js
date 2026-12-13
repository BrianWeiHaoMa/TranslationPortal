'use strict';

// The docked transcript put away and brought back. Whenever the transcript is docked (any view but Session laid out,
// and Session under a profile dialog), Minimize in its head collapses the dock to a bar below the view (below 1100 px)
// or a strip beside it (transcript-dock.css). The choice is the page's memory for this document only: it survives view
// switches and dialogs, starts expanded on a fresh load, and nothing but the user's own press opens it again.
// Collapsed, every entry is still put in the list and acknowledged as it arrives (page.js), so voicing never waits on
// a restore (G18); the bar counts the distinct entries that arrived or changed meanwhile, and marks failures with a red
// count and the latest cause (G19), whose sentence quotes nothing of the utterance. Restore, or Session laid out again,
// shows them at once: the list goes to its newest row, or to the latest failure, past any earlier reader's hold.
function makeTranscriptDockCollapse({ liveDock, viewMain, transcriptPane, transcriptScroll, cancel, shown }) {
  const paneHead = transcriptPane.querySelector('.pane-head');
  const minimize = button('dock-minimize', 'btn btn-small btn-ghost btn-icon dock-minimize', 'Minimize transcript');
  minimize.title = 'Minimize transcript';
  minimize.append(icon('i-chevron'));
  minimize.hidden = true;
  paneHead.append(minimize);

  const bar = document.createElement('div');
  bar.className = 'dock-minimized';
  bar.id = 'dock-minimized';
  bar.hidden = true;
  const restore = button('dock-restore', 'dock-restore', 'Show transcript');
  restore.title = 'Show transcript';
  const title = document.createElement('span');
  title.className = 'dock-restore-title';
  title.textContent = 'Transcript';
  const unseenBadge = badge('dock-unseen', 'dock-count', ' new');
  const failedBadge = badge('dock-failed', 'dock-count is-failed', ' failed');
  const cause = document.createElement('span');
  cause.className = 'dock-failed-cause';
  cause.id = 'dock-failed-cause';
  cause.hidden = true;
  restore.append(icon('i-chevron'), title, unseenBadge, failedBadge, cause);
  // A sibling of Restore, never inside it: one button cannot hold another.
  const minCancel = button('dock-min-cancel', 'btn btn-small dock-min-cancel', 'Cancel speech');
  minCancel.textContent = 'Cancel speech';
  minCancel.hidden = true;
  bar.append(restore, minCancel);
  liveDock.append(bar);

  let collapsed = false;
  let cancelCanAct = false;
  // Entries that arrived or changed while collapsed, by number, and those of them that failed.
  const unseen = new Set();
  const failed = new Set();

  function button(id, className, label) {
    const made = document.createElement('button');
    made.type = 'button';
    made.id = id;
    made.className = className;
    made.setAttribute('aria-label', label);
    return made;
  }

  function icon(name) {
    const made = document.createElement('i');
    made.className = 'icon ' + name;
    made.setAttribute('aria-hidden', 'true');
    return made;
  }

  // A count and its word, which the narrow strip leaves out.
  function badge(id, className, word) {
    const made = document.createElement('span');
    made.id = id;
    made.className = className;
    made.hidden = true;
    const number = document.createElement('span');
    const words = document.createElement('span');
    words.className = 'dock-count-word';
    words.textContent = word;
    made.append(number, words);
    return made;
  }

  // Collapsed and showing: the pane in the dock, and the dock on screen.
  function showsCollapsed() {
    return collapsed && transcriptPane.parentElement === liveDock && !liveDock.hidden;
  }

  function showCounts() {
    unseenBadge.hidden = unseen.size === 0;
    unseenBadge.firstChild.textContent = unseen.size;
    failedBadge.hidden = failed.size === 0;
    failedBadge.firstChild.textContent = failed.size;
    const latestFailed = failed.size > 0 ? shown.get(Math.max(...failed))?.entry : null;
    cause.hidden = !latestFailed?.failure;
    cause.textContent = latestFailed?.failure?.sentence ?? '';
    const words = ['Show transcript'];
    if (unseen.size > 0) words.push(unseen.size + ' new');
    if (failed.size > 0) words.push(failed.size + ' failed' + (cause.textContent ? ': ' + cause.textContent : ''));
    restore.setAttribute('aria-label', words.join(', '));
  }

  // The list as the user left it, unless something arrived meanwhile: then its newest row, or its latest failure.
  function showArrivals() {
    if (unseen.size > 0 || failed.size > 0) {
      transcriptScroll.showLatest(failed.size > 0 ? shown.get(Math.max(...failed))?.row : null);
    } else {
      transcriptScroll.paneShown(true);
    }
    unseen.clear();
    failed.clear();
    showCounts();
  }

  function layout() {
    const showing = showsCollapsed();
    liveDock.classList.toggle('is-collapsed', showing);
    viewMain.classList.toggle('dock-collapsed', showing);
    bar.hidden = !showing;
    minCancel.hidden = !(showing && cancelCanAct);
  }

  function collapse() {
    const hadFocus = transcriptPane.contains(document.activeElement);
    collapsed = true;
    layout();
    transcriptScroll.paneHidden();
    window.tpOverlays?.followTrigger();
    if (hadFocus) restore.focus();
  }

  function expand() {
    const hadFocus = bar.contains(document.activeElement);
    collapsed = false;
    layout();
    showArrivals();
    window.tpOverlays?.followTrigger();
    if (hadFocus) minimize.focus();
  }

  minimize.addEventListener('click', collapse);
  restore.addEventListener('click', expand);
  // The one cancel control's own press, so the bar cancels exactly as it does (G12).
  minCancel.addEventListener('click', () => cancel.click());

  return {
    // After page.js placed the pane and showed or hid the dock; `laidOut` is Session's own layout.
    sync(laidOut) {
      // The dock just went (a run's live states ended): a keyboard user on its controls lands on the view's rail item.
      if (liveDock.hidden && liveDock.contains(document.activeElement)) document.querySelector('.rail [aria-current="page"]')?.focus();
      minimize.hidden = laidOut;
      const counted = unseen.size > 0 || failed.size > 0;
      layout();
      // Session laid out shows every entry: what the bar counted is seen there.
      if (laidOut && counted) showArrivals();
    },
    // Whether a cancel would act, as Directions says (G12); a focused bar Cancel that goes hands focus to Restore.
    cancelOffered(canAct) {
      cancelCanAct = canAct;
      const hadFocus = document.activeElement === minCancel;
      layout();
      if (hadFocus && minCancel.hidden) restore.focus();
    },
    // After page.js showed a new revision of `entry` (and before it acknowledges it, which collapsing never delays).
    entryShown(entry) {
      if (!showsCollapsed() || entry.replayed) return;
      unseen.add(entry.number);
      if (entry.outcome === 'failed') failed.add(entry.number);
      showCounts();
    },
    // After the host removed entries (transcript-withdrawal.js): they are no longer counted.
    entriesRemoved(numbers) {
      for (const number of numbers) {
        unseen.delete(number);
        failed.delete(number);
      }
      showCounts();
    },
  };
}
