'use strict';

// Session's direction cards beyond their sliders: the in-call key reminders, each a chip that opens its Hotkeys & sounds
// row waiting for a new key, an optional key unassigned until the user assigns it (G11); Incoming's status box, led by
// Incoming's state with a fault only for what Incoming or Listening itself lacks (G13, G21, G25); each box's governing
// language pair (G16, G17); and Incoming's call-app menu of running programs (G13, P2).

// The Hotkeys row's own Assign runs the capture, so Stop, leaving the view and a duplicate's refusal behave as there.
// One act with leaving Session: held whole while a changed profile draft waits on its question.
function assignHotkeyFromSession(hotkey) {
  window.tpShell.leaveView(() => {
    openMessageView('hotkeys-view');
    const assign = document.getElementById('assign-' + hotkey + '-hotkey');
    document.querySelector(`[data-hotkey-row="${hotkey}"]`).scrollIntoView({ block: 'nearest' });
    if (!assign.disabled) {
      assign.click();
    }
  });
}

// The pair a direction translates under its governing profile, or a same-language profile's one language and what it
// does there: Outgoing re-voices, Incoming only shows (G13, G16, G17). Null with no profile.
function sessionLanguagePair(view, direction, code, label) {
  const profiles = view.profiles;
  const id = direction === 'incoming' ? profiles.incomingId ?? profiles.selectedId : profiles.selectedId;
  const profile = profiles.items.find(item => item.id === id);
  if (!profile) {
    return null;
  }
  const [from, to] = direction === 'incoming'
    ? [profile.callLanguage, profile.userLanguage] : [profile.userLanguage, profile.callLanguage];
  if (isSameLanguageProfile(profile)) {
    const mark = direction === 'incoming' ? sameLanguageIncomingMark : sameLanguageMark;
    return { shown: code(from) + ' · ' + mark, words: label(from) + ' · ' + mark };
  }
  return { shown: code(from) + ' → ' + code(to), words: label(from) + ' to ' + label(to) };
}

// Incoming's box title for what it lacks, or null: a chosen call app that is absent or cannot be captured, or the
// headphones. Listening needs no headphones and is judged by its own lacks (G25).
function incomingFaultWords(view) {
  const incoming = view.incoming;
  if (incoming.settings.listening && !incoming.on) {
    const lack = incoming.listeningBlocked ? incoming.listeningLacks[0] : null;
    const words = lack ? incomingLackWords(view, lack) : null;
    if (!words) return null;
    // An engine's name keeps its capital.
    return 'Listening: ' + (lack === 'engine-language' ? words : words.charAt(0).toLowerCase() + words.slice(1));
  }
  if (!incoming.callApp.path) {
    return null;
  }
  const lack = ['call-app-started-translation-portal', 'call-app-unverified', 'call-app-not-running', 'call-app-capture-failed', 'headphones']
    .find(each => incoming.lacks.includes(each));
  return lack ? incomingLackWords(view, lack) : null;
}

// The state leads: the call app's name, however long, is the line under the title.
function incomingLackWords(view, lack) {
  switch (lack) {
    case 'call-app-not-chosen':
      return 'No call app chosen';
    case 'call-app-not-running':
      return 'Call app not running';
    case 'call-app-unverified':
      return unverifiedApp;
    case 'call-app-started-translation-portal':
      return 'Call app started TranslationPortal';
    case 'call-app-capture-failed':
      return 'Call app not captured';
    case 'engine-language':
      return languageLackOf(view, 'listening')?.lacks ?? view.engine.label + ' lacks the call language';
    default:
      return setupLackWords(view, lack, false);
  }
}

function makeSessionCards(postIntent, postConfirmedSetting, languageCode, languageLabel) {
  const outKeys = document.getElementById('session-outgoing-keys');
  const inKeys = document.getElementById('session-incoming-keys');
  const outPair = document.getElementById('session-outgoing-pair');
  const outTitle = document.getElementById('session-outgoing-speak-title');
  const inPair = document.getElementById('session-incoming-pair');
  const inSpeak = document.getElementById('session-incoming-speak');
  const inSpeakIcon = document.getElementById('session-incoming-speak-icon');
  const activity = document.getElementById('incoming-summary-activity');
  const callAppButton = document.getElementById('incoming-summary-call-app');
  const callAppName = document.getElementById('incoming-summary-call-app-name');
  const sound = document.getElementById('incoming-summary-sound');
  const sessionListening = document.getElementById('session-listening');
  let view = null;
  let choosing = null;
  let renderedMenuSignature = null;
  const optionRows = new Map();
  let menuBox = null;
  let menuHeading = null;
  let menuRule = null;
  let menuSettings = null;

  if (sessionListening) {
    bindListeningSwitch(sessionListening, () => view?.incoming?.settings?.listening, postConfirmedSetting);
  }

  // A chip names its hotkey as its Hotkeys & sounds row does, and shows the key in the host's words, whole.
  function keyChip(hotkey, words, label) {
    const chip = document.createElement('button');
    chip.type = 'button';
    chip.dataset.assignHotkey = hotkey;
    chip.addEventListener('click', () => assignHotkeyFromSession(hotkey));
    if (!words) {
      chip.className = 'key-unset';
      chip.textContent = label + ' · set a key';
      chip.title = label + ' has no key. Set one in Settings → Hotkeys & sounds.';
      return chip;
    }
    chip.className = 'key-assigned';
    const kbd = document.createElement('span');
    kbd.className = 'kbd';
    kbd.textContent = words;
    const name = document.createElement('span');
    name.className = 'key-label';
    name.textContent = label;
    chip.append(kbd, name);
    chip.title = words + ' · ' + label + '. Change it in Settings → Hotkeys & sounds.';
    return chip;
  }

  // Until the first `hotkeys` message nothing shows: an optional key may well be assigned.
  function showHotkeys(message) {
    const rows = Array.isArray(message?.rows) ? message.rows : [];
    const words = hotkey => rows.find(row => row.hotkey === hotkey)?.words ?? null;
    const outChips = [];
    if (words('pass-through')) {
      const chip = keyChip('pass-through', words('pass-through'), 'Translate on/off');
      chip.classList.add('key-pass-through');
      outChips.push(chip);
    }
    outChips.push(keyChip('off', words('off'), 'Off'), keyChip('cancel', words('cancel'), 'Cancel'));
    outKeys.replaceChildren(...outChips);
    outKeys.hidden = false;
    inKeys.replaceChildren(keyChip('incoming', words('incoming'), 'Incoming'));
    inKeys.hidden = false;
  }

  function showPair(element, pair) {
    element.hidden = pair === null;
    element.textContent = pair?.shown ?? '';
    element.title = pair?.words ?? '';
  }

  // Outgoing's box has three lines: a title that would take a third beside the pair takes the pair's room instead.
  function fitOutgoingPair() {
    outPair.classList.remove('is-yielding');
    if (!outPair.hidden && outTitle.getBoundingClientRect().height > 2.5 * parseFloat(getComputedStyle(outTitle).lineHeight)) {
      outPair.classList.add('is-yielding');
    }
  }

  function incomingState(incoming) {
    if (incoming.on) {
      return incoming.sameLanguage ? 'Call shown · not voiced' : 'Translating in headphones';
    }
    if (incoming.pending) {
      return incoming.sameLanguage ? 'Starting…' : 'Starting translation…';
    }
    if (incoming.listeningActive) {
      return 'Listening · conversation memory';
    }
    if (incoming.listeningPending) {
      return 'Starting listening…';
    }
    return incoming.settings.listening ? 'Off · listening after first switch' : 'Off';
  }

  function showIncoming() {
    const incoming = view.incoming;
    const callApp = incoming.callApp;
    const live = incoming.on || incoming.listeningActive;
    const fault = live ? null : incomingFaultWords(view);
    activity.textContent = fault ?? incomingState(incoming);
    activity.title = fault ? fault + ' · ' + incomingState(incoming) : activity.textContent;
    activity.classList.toggle('is-missing', fault !== null);
    inSpeak.className = 'speak' + (live ? ' is-in' : fault ? ' is-missing' : '');
    inSpeakIcon.className = 'icon ' + (fault ? 'i-alert' : live && (!incoming.on || incoming.sameLanguage) ? 'i-ear' : 'i-headphones');

    const name = callApp.name ?? 'No call app chosen';
    const absent = callApp.name !== null && ['not-running', 'started-translation-portal', 'unverified'].includes(callApp.state);
    callAppName.textContent = name;
    callAppButton.title = name + ' · choose the call app';
    callAppButton.setAttribute('aria-label', 'Call app: ' + name + (absent ? ', ' + incomingLackWords(view, 'call-app-' + callApp.state) : ''));
    callAppButton.classList.toggle('is-missing', absent);
    // The call app's own sound is unchanged only while it runs to make one (G14).
    sound.hidden = callApp.name === null || ['not-running', 'unverified'].includes(callApp.state);
    if (sessionListening) {
      sessionListening.checked = Boolean(incoming.settings.listening);
      sessionListening.disabled = false;
    }
  }

  // The running programs as Audio lists them (P2): the chosen one checked, or named with why it cannot serve when it
  // is not among them. The host checks the path again when it answers. Unchanged renders are skipped and live list
  // changes reconcile rows in place so wheel scroll position and pointer presses stay steady across unrelated updates.
  function renderMenu() {
    const callApp = view?.incoming?.callApp;
    if (!callApp) {
      return false;
    }
    const signature = JSON.stringify([
      callApp.path,
      callApp.name,
      callApp.state,
      callApp.unverified,
      callApp.verificationFailed,
      choosing !== null,
      callApp.options,
    ]);
    if (signature === renderedMenuSignature && menuBox && menu.contains(menuBox)) {
      return false;
    }
    renderedMenuSignature = signature;
    if (!menuBox) {
      menuBox = document.createElement('div');
      menuBox.className = 'menu';
      menuHeading = document.createElement('div');
      menuHeading.className = 'menu-label';
      menuHeading.textContent = 'Running programs';
      menuRule = document.createElement('div');
      menuRule.className = 'menu-rule';
      menuSettings = menuItem('call-app-menu-settings', 'i-settings', 'Call app settings…', false, false, () => {
        menuControl.close(false);
        openMessageView('audio-devices-view', 'call-app-title');
      });
      menu.replaceChildren(menuBox);
    }
    const chosen = path => callApp.path !== null && path.toLowerCase() === callApp.path.toLowerCase();
    // Another program can take the path of a saved program that's no longer running.
    const options = callApp.options.filter(option =>
      callApp.state === 'present' || callApp.state === 'not-running' || !chosen(option.path));
    const labels = callAppLabels(options);
    const desired = [menuHeading];
    const activeKeys = new Set();
    options.forEach((option, index) => {
      const selected = chosen(option.path) && callApp.state === 'present';
      const pathKey = option.path;
      activeKeys.add(pathKey);
      let row = optionRows.get(pathKey);
      if (!row) {
        row = menuItem('call-app-menu-' + index, selected ? 'i-check' : 'i-app', labels[index], selected,
          selected, () => choose(row.dataset.focusKey), option.path, choosing !== null);
        optionRows.set(pathKey, row);
      } else {
        updateMenuItem(row, 'call-app-menu-' + index, selected ? 'i-check' : 'i-app', labels[index], selected,
          selected, option.path, choosing !== null);
      }
      desired.push(row);
    });
    for (const pathKey of Array.from(optionRows.keys())) {
      if (!activeKeys.has(pathKey)) {
        optionRows.delete(pathKey);
      }
    }
    if (callApp.name !== null && callApp.state !== 'present') {
      const item = menuItem('call-app-menu-chosen', 'i-alert', callApp.name, true, true, null, callApp.path);
      const cause = document.createElement('span');
      cause.className = 'menu-cause';
      cause.textContent = callApp.state === 'unverified' ? unverifiedApp
        : callApp.state === 'not-running' ? 'Not running' : 'Started TranslationPortal';
      item.append(cause);
      desired.push(item);
    }
    if (canRefreshCallApps(callApp)) {
      desired.push(menuItem('call-app-menu-refresh', 'i-app', 'Refresh', false, false, () => postIntent('refresh-call-apps', {}), 'refresh'));
      for (const [index, app] of (callApp.unverified ?? []).entries()) {
        if (!chosen(app.path)) {
          desired.push(menuItem('call-app-blocked-' + index, 'i-alert', app.name + ' · ' + unverifiedApp, false, true, null, app.path));
        }
      }
    } else if (options.length === 0) {
      const note = document.createElement('p');
      note.className = 'menu-note';
      note.textContent = 'No running program to choose.';
      desired.push(note);
    }
    desired.push(menuRule, menuSettings);
    const keep = new Set(desired);
    for (const child of Array.from(menuBox.children)) {
      if (!keep.has(child)) {
        child.remove();
      }
    }
    let cursor = menuBox.firstElementChild;
    for (const node of desired) {
      if (node === cursor) {
        cursor = cursor.nextElementSibling;
      } else {
        menuBox.insertBefore(node, cursor);
      }
    }
    return true;
  }

  function updateMenuItem(item, id, icon, text, selected, disabled, focusKey, waiting) {
    item.id = id;
    item.className = 'menu-item' + (selected ? ' is-selected' : '');
    item.disabled = disabled && !waiting;
    if (waiting) {
      item.setAttribute('aria-disabled', 'true');
    } else {
      item.removeAttribute('aria-disabled');
    }
    if (focusKey) {
      item.dataset.focusKey = focusKey;
    } else {
      delete item.dataset.focusKey;
    }
    item.querySelector('.icon').className = 'icon ' + icon;
    item.querySelector('.menu-item-name').textContent = text;
    item.title = text;
  }

  // `waiting`: a choice's save is running; the item stays focusable but does nothing (tpOverlays.bindChipMenu's rule).
  function menuItem(id, icon, text, selected, disabled, onClick, focusKey, waiting = false) {
    const item = document.createElement('button');
    item.type = 'button';
    item.setAttribute('role', 'menuitem');
    const glyph = document.createElement('i');
    glyph.className = 'icon';
    glyph.setAttribute('aria-hidden', 'true');
    const name = document.createElement('span');
    name.className = 'menu-item-name';
    item.append(glyph, name);
    updateMenuItem(item, id, icon, text, selected, disabled, focusKey, waiting);
    if (onClick) {
      item.addEventListener('click', onClick);
    }
    return item;
  }

  // A choice keeps the menu open; its items wait while the host saves it, and the tick moves with the host's view.
  function choose(path) {
    choosing = postIntent('choose-call-app', callAppPick(view.incoming.callApp.options, path));
    menuControl.refresh();
  }

  const menu = document.createElement('div');
  menu.className = 'chip-menu';
  menu.id = 'incoming-call-app-menu';
  menu.setAttribute('role', 'menu');
  menu.setAttribute('aria-label', 'Call app menu');
  menu.hidden = true;
  document.body.append(menu);
  const menuControl = window.tpOverlays.bindChipMenu(callAppButton, menu, renderMenu);

  new ResizeObserver(fitOutgoingPair).observe(document.getElementById('session-outgoing-speak'));

  return {
    showHotkeys,
    fitOutgoingPair,
    show(next) {
      view = next;
      showPair(outPair, sessionLanguagePair(view, 'outgoing', languageCode, languageLabel));
      fitOutgoingPair();
      showPair(inPair, sessionLanguagePair(view, 'incoming', languageCode, languageLabel));
      if (view.incoming) {
        showIncoming();
        menuControl.refresh();
      }
    },
    // A choice's answer is a save: its refusal shows once, as Not saved, through the save's own feedback.
    answer(answer) {
      if (choosing === null || answer.id !== choosing) {
        return false;
      }
      choosing = null;
      menuControl.refresh();
      return true;
    },
  };
}
