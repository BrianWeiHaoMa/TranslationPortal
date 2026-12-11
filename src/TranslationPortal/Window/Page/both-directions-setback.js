'use strict';

// One banner when something going missing turned both directions off (G21): a headset that is both the microphone and
// the headphones takes Outgoing and Incoming down together, for causes that differ by name, so the test is "both
// directions", never "the same cause". While anything is missing it is one red banner listing what each direction
// lacks, its heading naming the direction that can resume; once both are ready to retry it offers one "Resume both". A
// turn-off of one direction keeps its own banner.

// The two turn-offs this banner stands for, or null when the directions' own banners speak.
function bothDirectionsTurnedOff(view) {
  const outgoing = view.outgoing?.setback;
  const incoming = view.incoming?.setback;
  if (!outgoing || !incoming || outgoing.refused || incoming.refused) {
    return null;
  }
  // Each must still be off: once either is running again, the other's own banner says what is left.
  if (view.outgoing.mode === outgoing.mode || view.incoming.on || view.incoming.pending) {
    return null;
  }
  return { outgoing, incoming };
}

// With one direction ready and one not, the heading still says both are off, then which one the banner's act resumes:
// "ready" alone would read as running again (G21).
function bothDirectionsHeading(modeName, outgoingReady, incomingReady) {
  const both = modeName + ' and Incoming';
  if (outgoingReady && incomingReady) return both + ' are ready';
  if (outgoingReady) return both + ' turned off · ' + modeName + ' can resume, Incoming cannot yet';
  if (incomingReady) return both + ' turned off · Incoming can resume, ' + modeName + ' cannot yet';
  return both + ' turned off · the call hears nothing';
}

function makeBothDirectionsSetback(postIntent, { focusReturn, onDismiss }) {
  const panel = document.getElementById('both-directions-setback');
  const title = panel.querySelector('.refusal-title');
  const list = panel.querySelector('.lacks');
  const action = messageButton('');
  action.classList.add('message-retry');
  action.hidden = true;
  list.after(action);
  const message = makeMessage(panel, 'message about both directions', { focusReturn, onDismiss });
  let prior = null;
  let rendered;
  let runAction = null;
  action.addEventListener('click', () => runAction?.());

  const isMissing = (item) => item.missing !== false;
  const modeWord = (mode) => (mode === 'pass-through' ? 'Pass-through' : 'Translating');

  // Outgoing's items, then Incoming's; a line both say in the same words (an engine not ready) is said once. A profile
  // missing from each direction is worded per direction, so each keeps its line.
  function combinedItems(outgoing, incoming) {
    const items = [...(outgoing.items ?? [])];
    for (const item of incoming.items ?? []) {
      const same = items.findIndex((other) => other.lack === item.lack && other.says === item.says);
      if (same < 0) {
        items.push(item);
      } else if (isMissing(item) && !isMissing(items[same])) {
        items[same] = item;
      }
    }
    return items;
  }

  function chooseAction(turnedOff, outgoingReady, incomingReady) {
    const mode = turnedOff.outgoing.mode;
    const resumeOutgoing = () => postIntent('outgoing-mode', { mode });
    const resumeIncoming = () => postIntent('incoming-mode', { mode: 'on' });
    if (outgoingReady && incomingReady) {
      return { label: 'Resume both', run: () => { resumeOutgoing(); resumeIncoming(); } };
    }
    if (outgoingReady) {
      return { label: 'Switch to ' + modeWord(mode), run: resumeOutgoing };
    }
    if (incomingReady) {
      return { label: 'Turn Incoming on', run: resumeIncoming };
    }
    return null;
  }

  return function show(turnedOff) {
    if (!turnedOff) {
      message.show(false);
      prior = null;
      if (rendered !== undefined) {
        list.replaceChildren();
        title.textContent = '';
        action.hidden = true;
        runAction = null;
        rendered = undefined;
      }
      return false;
    }
    const { outgoing, incoming } = turnedOff;
    // Ready means nothing is missing, an unconfirmed capture of the call app included.
    const outgoingReady = !(outgoing.items ?? []).some(isMissing);
    const incomingReady = !(incoming.items ?? []).some(isMissing);
    const items = combinedItems(outgoing, incoming);
    const lacks = new Set(items.filter(isMissing).map((item) => item.lack));
    const alarm = lacks.size > 0;
    const occurrence = outgoing.occurrence + '/' + incoming.occurrence;
    const renew = prior === null || occurrence !== prior.occurrence || [...lacks].some((lack) => !prior.lacks.has(lack));
    prior = { occurrence, lacks };

    const heading = bothDirectionsHeading(modeWord(outgoing.mode), outgoingReady, incomingReady);
    if (title.textContent !== heading) {
      title.textContent = heading;
    }
    panel.classList.toggle('danger', alarm);
    const role = alarm ? 'alert' : 'status';
    if (panel.getAttribute('role') !== role) {
      panel.setAttribute('role', role);
    }
    const icon = panel.querySelector(':scope > .icon');
    icon.classList.toggle('i-alert', alarm);
    icon.classList.toggle('i-info', !alarm);

    const chosen = chooseAction(turnedOff, outgoingReady, incomingReady);
    const focused = document.activeElement;
    const actionLostFocus = focused === action && (!chosen || chosen.label !== action.textContent);
    action.hidden = !chosen;
    runAction = chosen?.run ?? null;
    if (chosen && action.textContent !== chosen.label) {
      action.textContent = chosen.label;
    }

    const signature = JSON.stringify(items);
    const focusedInList = list.contains(focused);
    if (signature !== rendered) {
      list.replaceChildren(...items.map((item) => setbackItem(item, isMissing(item))));
      rendered = signature;
    }
    const visible = message.show(true, renew);
    if (visible && (actionLostFocus || (focusedInList && !list.contains(document.activeElement)))) {
      (chosen ? action : panel.querySelector('.message-close')).focus({ preventScroll: true });
    }
    if (visible && renew && alarm) {
      panel.parentElement.hidden = false;
    }
    return visible;
  };
}
