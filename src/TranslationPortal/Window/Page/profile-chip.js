'use strict';

// The header's Profile chip and its menu. profiles.js owns the profile state and hands it here.
function makeProfileChip({ getState, isBusy, isSeparateActive, canUseSeparate, ask, toggleSeparateMode, canEdit, editSelected, langCode, langLabel }) {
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

  function menuLabel(text) {
    const label = document.createElement('div');
    label.className = 'menu-label';
    label.textContent = text;
    return label;
  }

  function menuRule() {
    const rule = document.createElement('div');
    rule.className = 'menu-rule';
    return rule;
  }

  // One choice per profile. Outgoing choices select the profile; Incoming ones select the incoming direction's own.
  function profileChoices(items, current, busy, separateActive, incomingGroup) {
    return items.map((profile, index) => {
      const isCurrent = profile === current;
      const pair = incomingGroup
        ? sameLanguagePair(profile, profile.callLanguage, profile.userLanguage, ' → ', langCode)
        : sameLanguagePair(profile, profile.userLanguage, profile.callLanguage, ' → ', langCode);
      const id = (incomingGroup ? 'profile-menu-incoming-' : 'profile-menu-item-') + index;
      // A pick keeps the menu open: the tick moves once the host has saved it.
      const choice = menuButton(id, isCurrent ? 'i-check' : 'i-profile', profile.name, document.createTextNode(pair), isCurrent, isCurrent, () => {
        ask(incomingGroup ? 'select-incoming-profile' : 'select-profile', { id: profile.id });
      }, busy);
      choice.title = profile.name;
      if (separateActive) {
        choice.setAttribute('aria-label', (incomingGroup ? 'Incoming: ' : 'Outgoing: ') + profile.name + ', ' + pair);
      }
      choice.dataset.focusKey = (incomingGroup ? 'incoming:' : '') + profile.id;
      return choice;
    });
  }

  function renderProfileMenu() {
    const state = getState();
    const box = document.createElement('div');
    box.className = 'menu';

    const items = state?.items ?? [];
    const selected = items.find((profile) => profile.id === state.selectedId);
    const incoming = items.find((profile) => profile.id === state.incomingId);
    const busy = isBusy();
    const separateActive = state ? isSeparateActive(incoming) : false;

    box.append(menuLabel(separateActive ? 'Outgoing' : 'Profiles'));
    if (items.length === 0) {
      const none = document.createElement('p');
      none.className = 'menu-note';
      none.textContent = 'No profiles saved.';
      box.append(none);
    } else {
      box.append(...profileChoices(items, selected, busy, separateActive, false));
    }

    const dot = document.createElement('span');
    dot.className = 'switch-track';
    dot.setAttribute('aria-hidden', 'true');
    // Either way the menu stays open: turned on it shows the Incoming choices; turned off it is a saved change.
    const separateBtn = menuButton('profile-menu-separate', '', 'Separate profile for Incoming', dot, false, !canUseSeparate(items, incoming), () => {
      toggleSeparateMode();
      // With many profiles the Incoming choices start below the menu's edge: bring the first into view.
      profileMenu.querySelector('[id^="profile-menu-incoming-"]')?.scrollIntoView({ block: 'nearest' });
    }, busy);
    separateBtn.setAttribute('role', 'menuitemcheckbox');
    separateBtn.setAttribute('aria-checked', String(separateActive));
    box.append(menuRule(), separateBtn);
    if (separateActive) {
      box.append(menuLabel('Incoming'), ...profileChoices(items, incoming ?? selected, busy, separateActive, true));
    }

    box.append(menuRule());
    if (selected && state.languages.length > 0) {
      box.append(menuButton('profile-menu-edit', 'i-edit', 'Edit ' + selected.name + '…', null, false, !canEdit(), () => {
        menuControl.close(false);
        editSelected(selected);
      }, busy && canEdit()));
    }
    box.append(menuButton('profile-menu-manage', 'i-profile', 'Manage profiles…', null, false, false, () => {
      menuControl.close(false);
      window.tpShell.leaveView(() => window.tpShell.openView('profiles-view', true));
    }));
    const note = document.createElement('p');
    note.className = 'menu-note';
    note.textContent = 'A new selection applies from the next utterance and clears conversation memory.';
    box.append(note);
    profileMenu.replaceChildren(box);
  }

  const menuControl = window.tpOverlays.bindChipMenu(profileChip, profileMenu, renderProfileMenu);

  function directionName(className, iconClass, text) {
    const part = document.createElement('span');
    part.className = 'profile-direction ' + className;
    const words = document.createElement('span');
    words.className = 'direction-name';
    words.dir = 'auto';
    words.textContent = text;
    part.append(iconEl(iconClass), words);
    return part;
  }

  function governs(direction, profile) {
    if (!profile) {
      return direction + ': no profile';
    }
    const [from, to] = direction === 'Outgoing' ? [profile.userLanguage, profile.callLanguage] : [profile.callLanguage, profile.userLanguage];
    return direction + ': ' + profile.name + ', ' + sameLanguagePair(profile, from, to, ' to ', langLabel);
  }

  // With a separate profile the chip shows both names, each marked by its direction's icon, as far as its room allows,
  // and both full names in the tooltip and the accessible name.
  function renderProfileHeader(selected, incoming) {
    statusLabel.textContent = incoming ? 'Profiles' : 'Profile';
    active.classList.toggle('is-split', Boolean(incoming));
    if (incoming) {
      active.replaceChildren(
        directionName('is-out', 'i-out', selected ? selected.name : 'No profile'),
        directionName('is-in', 'i-in', incoming.name));
      active.removeAttribute('title');
      activePair.hidden = true;
      activePair.textContent = '';
      const words = governs('Outgoing', selected) + '. ' + governs('Incoming', incoming) + '.';
      profileChip.title = words;
      profileChip.setAttribute('aria-label', 'Profiles. ' + words);
    } else {
      active.textContent = selected?.name ?? 'No profile selected';
      active.title = active.textContent;
      activePair.hidden = !selected;
      activePair.textContent = selected ? sameLanguagePair(selected, selected.userLanguage, selected.callLanguage, ' → ', langCode) : '';
      profileChip.removeAttribute('title');
      profileChip.removeAttribute('aria-label');
    }
  }

  return { renderHeader: renderProfileHeader, refresh: menuControl.refresh };
}
