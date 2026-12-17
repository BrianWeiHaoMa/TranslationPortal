'use strict';

// Profiles' Active profiles card: which profile governs each direction, and the switch that separates them (G16).
// profiles.js owns the profile state, whether the switch is on, and the intents; this draws the card and takes its picks.
function makeActiveProfilesCard({ getState, isPending, isLocked, canUseSeparate, pick, langCode }) {
  const card = document.getElementById('active-profiles-card');
  const separateSwitch = document.getElementById('separate-profile-switch');
  const separateToggle = document.getElementById('separate-incoming-toggle');
  const outgoingLabel = document.getElementById('active-profile-outgoing-label');
  const outgoingPicker = document.getElementById('active-profile-outgoing');
  const incomingField = document.getElementById('active-incoming-field');
  const incomingPicker = document.getElementById('active-profile-incoming');
  // Said at the switch while turning it off would change Incoming's governing profile, which empties the recent
  // conversation (G24). Its line stays reserved while the switch is on, so picking the Incoming profile moves nothing.
  const offNote = document.createElement('p');
  offNote.className = 'separate-off-note';
  offNote.id = 'separate-profile-off-note';
  offNote.textContent = 'Turning this off clears conversation memory.';
  separateSwitch.parentElement.append(offNote);
  // Picks made while another save runs wait for its answer, the latest per direction, in the order made. Each becomes
  // its intent only when sent, so a switch turned off meanwhile is respected.
  const waiting = new Map();

  // Each option names a profile with the language pair of the direction it would govern.
  function fillPicker(picker, current, direction) {
    const items = getState().items;
    const labels = profileDisplayLabels(items);
    const options = items.map((profile) => {
      const label = labels.get(profile.id) ?? profile.name;
      const option = new Option(label + ' (' + profileDirectionPair(profile, direction, ' → ', langCode) + ')', profile.id);
      option.title = label;
      return option;
    });
    if (!current) {
      const none = new Option('No profile', '');
      none.disabled = true;
      options.unshift(none);
    }
    picker.replaceChildren(...options);
    picker.value = current?.id ?? '';
    window.tpSelectTitle(picker);
  }

  function show(selected, incoming, separateActive, busy) {
    const items = getState().items;
    card.hidden = items.length === 0;
    const offered = canUseSeparate(items, selected, incoming);
    separateSwitch.hidden = !offered;
    separateToggle.disabled = busy || !offered;
    separateToggle.setAttribute('aria-checked', String(separateActive));
    offNote.hidden = !offered || !separateActive;
    const memoryCleared = !offNote.hidden && Boolean(incoming);
    offNote.classList.toggle('is-unsaid', !memoryCleared);
    if (memoryCleared) {
      separateToggle.setAttribute('aria-describedby', offNote.id);
    } else {
      separateToggle.removeAttribute('aria-describedby');
    }
    card.classList.toggle('is-separate', separateActive);
    outgoingLabel.textContent = separateActive ? 'Outgoing · you speak with' : 'Both directions';
    incomingField.hidden = !separateActive;
    // Native lists keep focus through a save: only a dialog over the view or an import turns them off.
    outgoingPicker.disabled = incomingPicker.disabled = isLocked();
    // A pick still with the host, or waiting for it, stays shown until the answer says what was saved.
    if (!isPending() && waiting.size === 0) {
      fillPicker(outgoingPicker, selected, 'outgoing');
      fillPicker(incomingPicker, incoming ?? selected, 'incoming');
    }
  }

  function choose(direction, picker) {
    if (!getState() || !picker.value) {
      return;
    }
    if (isPending()) {
      waiting.delete(direction);
      waiting.set(direction, picker.value);
      return;
    }
    pick(direction, picker.value);
  }

  // After an answer: sends the oldest waiting pick still meaningful and says whether one was sent.
  function sendWaiting(separateActive) {
    for (const [direction, id] of waiting) {
      waiting.delete(direction);
      const exists = getState().items.some((profile) => profile.id === id);
      if (exists && (direction === 'outgoing' || separateActive)) {
        pick(direction, id, separateActive);
        return true;
      }
    }
    return false;
  }

  outgoingPicker.addEventListener('change', () => choose('outgoing', outgoingPicker));
  incomingPicker.addEventListener('change', () => choose('incoming', incomingPicker));
  return { show, sendWaiting };
}
