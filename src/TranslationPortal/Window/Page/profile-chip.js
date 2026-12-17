'use strict';

// The header's Profile chip and its menu. profiles.js owns the profile state and hands it here.
function makeProfileChip({ getState, isBusy, isSeparateActive, canUseSeparate, pick, toggleSeparateMode, canEdit, editProfile, langCode, langLabel }) {
  const active = document.getElementById('active-profile');
  const activePair = document.getElementById('active-profile-pair');
  const statusLabel = document.getElementById('profile-status-label');
  const profileChip = document.getElementById('profile-chip');
  const profileMenu = document.getElementById('profile-menu');

  function iconEl(className) {
    const icon = document.createElement('i');
    icon.className = 'icon ' + className;
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }

  // `waiting`: a save is running; the item stays focusable but does nothing (tpOverlays.bindChipMenu's rule).
  function menuButton(id, iconClass, labelText, endContent, selected, disabled, onClick, waiting = false) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'menu-item' + (selected ? ' is-selected' : '');
    if (id) {
      btn.id = id;
    }
    btn.setAttribute('role', 'menuitem');
    btn.disabled = disabled && !waiting;
    if (waiting) {
      btn.setAttribute('aria-disabled', 'true');
    }
    if (iconClass) {
      btn.append(iconEl(iconClass));
    }
    const nameSpan = document.createElement('span');
    nameSpan.className = 'menu-item-name';
    nameSpan.textContent = labelText;
    nameSpan.title = labelText;
    btn.append(nameSpan);
    if (endContent) {
      const end = document.createElement('span');
      end.className = 'end';
      end.append(endContent);
      btn.append(end);
    }
    btn.addEventListener('click', onClick);
    return btn;
  }

  // The Active profiles card's words, each direction marked by its icon and colour.
  function menuLabel(text, direction) {
    const label = document.createElement('div');
    label.className = 'menu-label' + (direction ? ' is-' + direction : '');
    if (direction) {
      label.append(iconEl(direction === 'in' ? 'i-in' : 'i-out'));
    }
    label.append(document.createTextNode(text));
    return label;
  }

  function menuRule() {
    const rule = document.createElement('div');
    rule.className = 'menu-rule';
    return rule;
  }

  // One choice per profile; each moves only the direction it is listed under (profiles.js decides the intent).
  function profileChoices(items, labels, current, busy, separateActive, incomingGroup) {
    return items.map((profile, index) => {
      const isCurrent = profile === current;
      const label = labels.get(profile.id) ?? profile.name;
      const pair = profileDirectionPair(profile, incomingGroup ? 'incoming' : 'outgoing', ' → ', langCode);
      const id = (incomingGroup ? 'profile-menu-incoming-' : 'profile-menu-item-') + index;
      // A pick keeps the menu open: the tick moves once the host has saved it.
      const choice = menuButton(id, isCurrent ? 'i-check' : 'i-profile', label, document.createTextNode(pair), isCurrent, isCurrent, () => {
        pick(incomingGroup ? 'incoming' : 'outgoing', profile.id);
      }, busy);
      choice.classList.toggle('is-incoming', incomingGroup);
      choice.title = label;
      if (separateActive) {
        choice.setAttribute('aria-label', (incomingGroup ? 'Incoming: ' : 'Outgoing: ') + label + ', ' + pair);
      }
      choice.dataset.focusKey = (incomingGroup ? 'incoming:' : '') + profile.id;
      return choice;
    });
  }

  function editItem(id, profile, words) {
    return menuButton(id, 'i-edit', words, null, false, !canEdit(), () => {
      menuControl.close(false);
      editProfile(profile);
    }, isBusy() && canEdit());
  }

  // The choices and the switch scroll; the foot (Edit, Manage profiles, the note) stays on screen however many profiles.
  function renderProfileMenu() {
    const state = getState();
    const box = document.createElement('div');
    box.className = 'menu';
    const choices = document.createElement('div');
    choices.className = 'profile-menu-choices';
    const foot = document.createElement('div');
    foot.className = 'profile-menu-foot';

    const items = state?.items ?? [];
    const labels = profileDisplayLabels(items);
    const labelOf = (profile) => labels.get(profile.id) ?? profile.name;
    const selected = items.find((profile) => profile.id === state.selectedId);
    const incoming = items.find((profile) => profile.id === state.incomingId);
    const busy = isBusy();
    const separateActive = state ? isSeparateActive(incoming) : false;

    choices.append(separateActive ? menuLabel('Outgoing · you speak with', 'out') : menuLabel('Both directions'));
    if (items.length === 0) {
      const none = document.createElement('p');
      none.className = 'menu-note';
      none.textContent = 'No profiles saved.';
      choices.append(none);
    } else {
      choices.append(...profileChoices(items, labels, selected, busy, separateActive, false));
    }

    // Offered as the card offers it. Either way the menu stays open: turned on it shows the Incoming choices; turned
    // off it is a saved change.
    if (canUseSeparate(items, selected, incoming)) {
      const dot = document.createElement('span');
      dot.className = 'switch-track incoming';
      dot.setAttribute('aria-hidden', 'true');
      const separateBtn = menuButton('profile-menu-separate', '', 'Separate profile for Incoming', dot, false, false, () => {
        toggleSeparateMode();
        // With many profiles the Incoming choices start below the list's edge: bring the first into view.
        profileMenu.querySelector('[id^="profile-menu-incoming-"]')?.scrollIntoView({ block: 'nearest' });
      }, busy);
      separateBtn.setAttribute('role', 'menuitemcheckbox');
      separateBtn.setAttribute('aria-checked', String(separateActive));
      choices.append(menuRule(), separateBtn);
    }
    if (separateActive) {
      choices.append(menuLabel('Incoming · you hear with', 'in'), ...profileChoices(items, labels, incoming ?? selected, busy, separateActive, true));
    }

    foot.append(menuRule());
    if (state && state.languages.length > 0) {
      // Edit for each profile that governs a direction, named by its direction while two do.
      if (incoming && selected) {
        foot.append(editItem('profile-menu-edit', selected, 'Edit Outgoing (' + labelOf(selected) + ')…'),
          editItem('profile-menu-edit-incoming', incoming, 'Edit Incoming (' + labelOf(incoming) + ')…'));
      } else if (incoming) {
        foot.append(editItem('profile-menu-edit-incoming', incoming, 'Edit Incoming (' + labelOf(incoming) + ')…'));
      } else if (selected) {
        foot.append(editItem('profile-menu-edit', selected, 'Edit ' + labelOf(selected) + '…'));
      }
    }
    foot.append(menuButton('profile-menu-manage', 'i-profile', 'Manage profiles…', null, false, false, () => {
      menuControl.close(false);
      window.tpShell.leaveView(() => window.tpShell.openView('profiles-view', true));
    }));
    if (items.length > 0) {
      const note = document.createElement('p');
      note.className = 'menu-note';
      note.textContent = 'Changing active profiles applies from the next utterance and clears conversation memory.';
      foot.append(note);
    }
    box.append(choices, foot);
    profileMenu.replaceChildren(box);
  }

  const menuControl = window.tpOverlays.bindChipMenu(profileChip, profileMenu, renderProfileMenu);

  // Below 1080 px the chip shows each direction's language pair in its name's place (in-call-reach.css): two names
  // would each be cut to a letter there.
  function directionName(className, iconClass, text, pair) {
    const part = document.createElement('span');
    part.className = 'profile-direction ' + className;
    const words = document.createElement('span');
    words.className = 'direction-name';
    words.dir = 'auto';
    words.textContent = text;
    const languages = document.createElement('span');
    languages.className = 'direction-pair';
    languages.textContent = pair;
    part.append(iconEl(iconClass), words, languages);
    return part;
  }

  function governs(direction, profile, label) {
    if (!profile) {
      return direction + ': no profile';
    }
    return direction + ': ' + label + ', ' + profileDirectionPair(profile, direction.toLowerCase(), ' to ', langLabel);
  }

  // With a separate profile the chip shows both names, each marked by its direction's icon, as far as its room allows,
  // and both full names in the tooltip and the accessible name.
  function renderProfileHeader(selected, incoming) {
    const labels = profileDisplayLabels(getState()?.items);
    const labelOf = (profile) => (profile ? (labels.get(profile.id) ?? profile.name) : '');
    statusLabel.textContent = incoming ? 'Profiles' : 'Profile';
    active.classList.toggle('is-split', Boolean(incoming));
    if (incoming) {
      const selectedLabel = selected ? labelOf(selected) : 'No profile';
      const incomingLabel = labelOf(incoming);
      active.replaceChildren(
        directionName('is-out', 'i-out', selectedLabel,
          selected ? profileDirectionPair(selected, 'outgoing', ' → ', langCode) : 'No profile'),
        directionName('is-in', 'i-in', incomingLabel, profileDirectionPair(incoming, 'incoming', ' → ', langCode)));
      active.removeAttribute('title');
      activePair.hidden = true;
      activePair.textContent = '';
      const words = governs('Outgoing', selected, selectedLabel) + '. ' + governs('Incoming', incoming, incomingLabel) + '.';
      profileChip.title = words;
      profileChip.setAttribute('aria-label', 'Profiles. ' + words);
    } else {
      active.textContent = selected ? labelOf(selected) : 'No profile selected';
      active.title = active.textContent;
      activePair.hidden = !selected;
      activePair.textContent = selected ? profileDirectionPair(selected, 'outgoing', ' → ', langCode) : '';
      profileChip.removeAttribute('title');
      profileChip.removeAttribute('aria-label');
    }
  }

  return { renderHeader: renderProfileHeader, refresh: menuControl.refresh };
}
