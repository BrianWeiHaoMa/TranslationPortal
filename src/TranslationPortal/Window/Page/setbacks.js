'use strict';

// The web address the host supplied with its words, when it is one the page may offer; null otherwise.
function webAddressOf(words) {
  return typeof words.address === 'string' && /^https?:/i.test(words.address) ? words.address : null;
}

// Keep the host's wording as text, with its supplied web address as the only link.
function fillRemedy(target, words) {
  const remedy = words.remedy ?? '';
  const address = webAddressOf(words) ?? '';
  // Words already shown stay the same nodes, so a focused link keeps focus through the next view message.
  if (target.textContent === remedy && (target.querySelector('a')?.getAttribute('href') ?? '') === address) return;
  const at = address ? remedy.indexOf(address) : -1;
  if (at < 0) {
    target.textContent = remedy;
    return;
  }
  const link = document.createElement('a');
  link.textContent = address;
  link.href = address;
  target.replaceChildren(remedy.slice(0, at), link, remedy.slice(at + address.length));
}

// A language the selected engine lacks is fixed on Engines when `offeredBy` names an engine offering it, else by
// another profile.
function fixingView(lack, offeredBy = null) {
  switch (lack) {
    // The call app is chosen on Audio, beside the devices and the virtual microphone it is set up with.
    case 'call-app-not-chosen':
    case 'call-app-not-running':
    case 'call-app-started-translation-portal':
    case 'call-app-unverified':
    case 'microphone':
    case 'virtual-microphone':
    case 'headphones':
      return ['audio-devices-view', 'Audio'];
    // Capture is retried by switching Incoming or Listening again; Listening's switch is on Settings → Incoming.
    case 'call-app-capture-failed':
      return ['incoming-view', 'Settings → Incoming'];
    case 'engine-language':
      return offeredBy ? ['engines-view', 'Engines'] : ['profiles-view', 'Profiles'];
    case 'profile':
      return ['profiles-view', 'Profiles'];
    case 'engine-not-ready':
      return ['engines-view', 'Engines'];
    default:
      return null;
  }
}

// The controls that fix a lack on its view, in the order worth trying, as the view stands: the first the user can reach
// is the one. With no VB-CABLE listed, that is the link to VB-CABLE's page in Audio's words; an engine not ready is
// readied in the selected engine's own detail; a language the engine lacks, on the Select of the engine offering it, or
// its key field or download while it is not ready; on Profiles, New profile with none saved, the card's picker with
// none chosen, and the governing profile's Edit for a language no other engine offers.
function fixingControlSelectors(lack, offeredBy = null) {
  switch (lack) {
    case 'call-app-unverified':
      return ['#call-app-refresh', '#call-app-choice', '#call-app-title'];
    case 'call-app-not-chosen':
    case 'call-app-not-running':
    case 'call-app-started-translation-portal':
      return ['#call-app-choice', '#call-app-title'];
    case 'microphone':
      return ['#microphone-choice'];
    case 'headphones':
      return ['#headphones-choice'];
    case 'virtual-microphone':
      return ['#audio-virtual-mic-remedy a[href]', '#virtual-microphone-heading'];
    case 'call-app-capture-failed':
      return ['#listening'];
    case 'profile':
      return ['#active-profile-outgoing', '#new-profile'];
    case 'engine-language':
      if (offeredBy) return ['#select-' + offeredBy, '#' + offeredBy + '-key', '#retry-' + offeredBy + '-key', '#download-' + offeredBy + '-models', '#engines-view'];
      return ['#profile-list li:has(.governs.out, .governs.both) [id^="edit-profile-"]',
        '#profile-list li:has(.governs.in) [id^="edit-profile-"]', '#new-profile'];
    case 'engine-not-ready':
      return ['.engine-card.is-selected .cloud-key-form input', '.engine-card.is-selected [id^="retry-"][id$="-key"]',
        '.engine-card.is-selected [id^="replace-"][id$="-key"]',
        // A download under way has nothing to press but its cancel, which no press should land on.
        '#local-engine-card.is-selected #download-local-models', '#engines-view'];
    default:
      return [];
  }
}

// The first of `selectors` the user can reach now, brought into sight and focused; false when none can be. Centred, so a
// field's label above it and a card's control below its heading show with it.
// A control in an engine's detail that is not shown counts once its detail is shown, as the lead then shows it.
function focusFirstControl(selectors, block = 'center') {
  const reachable = (element) => {
    if (!element || element.disabled) return false;
    const restore = window.tpEngineDetails?.reveal(element) ?? (() => {});
    if (element.getClientRects().length) return true;
    restore();
    return false;
  };
  const control = selectors.map(selector => document.querySelector(selector)).find(reachable);
  if (!control) return false;
  control.focus({ preventScroll: true });
  control.scrollIntoView({ block });
  return true;
}

// Opens `view` and focuses the first reachable of `selectors`, else the view's rail item.
// Like every press that leaves the view, it waits whole for a changed profile draft to be let go.
function openViewAtControl(view, selectors, block, setupLine = null) {
  window.tpShell.leaveView(() => {
    window.tpShell.openView(view, false, true, setupLine);
    if (!focusFirstControl(selectors, block)) {
      document.querySelector(`[data-view="${view}"][aria-current="page"]`)?.focus();
    }
  });
}

// The press that leads to a lack's fix: its view opened, or kept when it is the one in sight, and its control focused.
function openFix(lack, offeredBy = null) {
  const [view] = fixingView(lack, offeredBy) ?? [];
  if (view) openViewAtControl(view, fixingControlSelectors(lack, offeredBy), undefined, setupLineOfLack(lack));
}

// A ready virtual microphone still has its step in the call app, which Audio's steps tell (N1: they only instruct).
function openCallAppSteps() {
  openViewAtControl('audio-devices-view', ['#virtual-microphone-heading'], 'start', 'virtual-microphone');
}

// A target inside the view (a card's heading) is brought into sight and focused, so the user lands on what fixes the
// lack and not on what is above it.
function openMessageView(view, targetId) {
  openViewAtControl(view, targetId ? ['#' + targetId] : [], 'start');
}

// The view in sight.
function shownViewName() {
  return document.querySelector('[data-panel]:not([hidden])')?.dataset.panel ?? null;
}

// A lack's button names its view while another view shows; on the fixing view itself it leads to the control instead,
// so it never offers to open the view in sight. Worded again whenever the view changes.
function wordFixButton(button) {
  const lack = button.dataset.fixLack;
  const [view, label] = fixingView(lack, button.dataset.offeredBy || null) ?? [];
  const says = button.closest('li')?.querySelector('.says')?.textContent ?? '';
  const words = view === shownViewName() ? 'Go to fix' : 'Open ' + label;
  if (button.textContent !== words) button.textContent = words;
  button.setAttribute('aria-label', words + ' · ' + says);
}

function wordFixButtons() {
  for (const button of document.querySelectorAll('button[data-fix-lack]')) wordFixButton(button);
}

function setbackItem(item, missing) {
  const row = document.createElement('li');
  row.className = 'lack';
  if (item.lack) {
    row.dataset.lack = item.lack;
  }
  const says = document.createElement('span');
  says.className = 'says';
  says.textContent = item.says;
  row.append(says);
  if (missing) {
    const remedy = document.createElement('span');
    remedy.className = 'remedy';
    fillRemedy(remedy, item);
    row.append(' ', remedy);
  }
  if (missing && fixingView(item.lack)) {
    const fix = messageButton('');
    fix.dataset.fixLack = item.lack;
    if (item.offeredBy) fix.dataset.offeredBy = item.offeredBy;
    fix.addEventListener('click', () => openFix(item.lack, item.offeredBy ?? null));
    row.append(' ', fix);
    wordFixButton(fix);
  }
  return row;
}

// Each banner that can give way to Session's setup list re-fits when the list, the view, or the transcript changes.
const setbackRefits = [];
function refitSetbacks() {
  wordFixButtons();
  for (const refit of setbackRefits) refit();
}

// The unready rows of Session's setup list naming every lack, or null unless Session's own pane shows the list (not the
// dock other views and dialogs use) and each lack has its row there.
function setupRowsNaming(lacks, setupLine) {
  const readiness = document.getElementById('session-readiness');
  if (!readiness?.getClientRects().length || readiness.closest('#live-transcript-dock')) return null;
  const rows = [];
  for (const lack of lacks) {
    const line = lack ? setupLine(lack) : null;
    const row = line ? document.getElementById('setup-' + line)?.closest('li') : null;
    if (!row || row.classList.contains('is-ready')) return null;
    rows.push(row);
  }
  return rows.length ? rows : null;
}

// Marks the rows a refusal named, briefly, and brings the first into sight: the banner points below to it.
function flagSetupRows(rows) {
  clearSetupFlags();
  rows[0].scrollIntoView({ block: 'nearest', container: 'nearest' });
  for (const row of rows) {
    row.classList.remove('is-named');
    void row.offsetWidth;
    row.classList.add('is-named');
    row.addEventListener('animationend', () => row.classList.remove('is-named'), { once: true });
  }
}

// A mark the list's hiding cut short never replays on a row it no longer names.
function clearSetupFlags() {
  for (const row of document.querySelectorAll('#session-readiness li.is-named')) row.classList.remove('is-named');
}

function makeSetback(id, label, options) {
  const panel = document.getElementById(id);
  const title = panel.querySelector('.refusal-title');
  const list = panel.querySelector('.lacks');
  const retry = messageButton('');
  retry.classList.add('message-retry');
  retry.hidden = true;
  list.after(retry);
  // Said once on Session: the setup list right below names each lack with its fix (G21).
  const givesWay = document.createElement('p');
  givesWay.className = 'gives-way';
  givesWay.textContent = 'Finish the setup below';
  givesWay.hidden = true;
  list.after(givesWay);
  const message = makeMessage(panel, label, options);
  let prior = null;
  let rendered;
  let runRetry;
  let fitted = null;
  let namingRows = null;
  retry.addEventListener('click', () => runRetry?.());

  function fitToSetup() {
    const rows = fitted ? setupRowsNaming(fitted.lacks, fitted.setupLine) : null;
    const gaveWay = Boolean(namingRows);
    namingRows = rows;
    if (Boolean(rows) !== gaveWay) {
      if (!rows) clearSetupFlags();
      list.hidden = Boolean(rows);
      givesWay.hidden = !rows;
      if (rows && list.contains(document.activeElement)) panel.querySelector('.message-close').focus({ preventScroll: true });
    }
    return rows && !gaveWay;
  }
  setbackRefits.push(() => {
    if (fitToSetup() && !panel.hidden) flagSetupRows(namingRows);
  });

  return function show(setback, { currentLacks, restoredTitle, retryAction, setupLine } = {}) {
    if (!setback) {
      message.show(false);
      fitted = null;
      fitToSetup();
      if (rendered !== undefined) {
        list.replaceChildren();
        title.textContent = '';
        retry.hidden = true;
        runRetry = null;
        rendered = undefined;
      }
      // Another engine can temporarily hide this same sample occurrence.
      if (prior?.occurrence == null) {
        prior = null;
      }
      return false;
    }
    const items = setback.items ?? [];
    // A synthesis failure has no prerequisite key.
    const missing = items.map((item) => !item.lack
      || (item.missing ?? currentLacks?.includes(item.lack) ?? true));
    const lacks = new Set(items.filter((item, index) => missing[index]).map((item) => item.lack));
    const alarm = lacks.size > 0;
    const canRetry = Boolean(retryAction) && [...lacks].every((lack) => !lack || lack === 'call-app-capture-failed');
    const renew = prior === null || setback.occurrence !== prior.occurrence
      || [...lacks].some((lack) => !prior.lacks.has(lack));
    prior = { occurrence: setback.occurrence, lacks };

    const focused = document.activeElement;
    const retryLostFocus = !canRetry && focused === retry;
    const heading = alarm ? setback.title : restoredTitle ?? setback.title;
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
    retry.hidden = !canRetry;
    runRetry = canRetry ? retryAction.run : null;
    if (canRetry && retry.textContent !== retryAction.label) {
      retry.textContent = retryAction.label;
    }

    const signature = JSON.stringify([items, missing]);
    const focusedRow = list.contains(focused) ? focused.closest('li') : null;
    let newFocus = retryLostFocus ? panel.querySelector('.message-close') : null;
    if (signature !== rendered) {
      const rows = items.map((item, index) => setbackItem(item, missing[index]));
      list.replaceChildren(...rows);
      rendered = signature;
      if (focusedRow) {
        const row = rows.find((candidate) => candidate.dataset.lack === focusedRow.dataset.lack);
        newFocus = row?.querySelector(focused.tagName === 'A' ? 'a' : 'button')
          ?? (canRetry ? retry : panel.querySelector('.message-close'));
      }
    }
    // A capture that failed is retried by the banner's own button; another view's switch would retry something else.
    for (const fix of list.querySelectorAll('button[data-fix-lack="call-app-capture-failed"]')) fix.hidden = canRetry;
    // Focus on a button just hidden, kept or newly given, goes to the banner's retry or close instead.
    const keptFocus = newFocus ?? (list.contains(focused) ? focused : null);
    if (keptFocus?.hidden) newFocus = canRetry ? retry : panel.querySelector('.message-close');
    fitted = alarm && setupLine ? { lacks, setupLine } : null;
    fitToSetup();
    if (namingRows && list.contains(newFocus)) newFocus = panel.querySelector('.message-close');
    const visible = message.show(true, renew);
    if (visible) {
      if (renew && namingRows) flagSetupRows(namingRows);
      newFocus?.focus({ preventScroll: true });
      const region = panel.parentElement;
      if (renew && alarm && region.id === 'setbacks') {
        region.hidden = false;
        // On a clamped monitor the shell's messages share one scrolling area.
        const owner = getComputedStyle(region).overflowY === 'visible' ? region.parentElement : region;
        if (owner.contains(document.activeElement) && !panel.contains(document.activeElement)) return visible;
        const bounds = owner.getBoundingClientRect();
        const heading = title.getBoundingClientRect();
        if (heading.top < bounds.top || heading.bottom > bounds.bottom) {
          owner.scrollTop += panel.getBoundingClientRect().top - bounds.top;
        }
      }
    } else if (newFocus) {
      focusMessageReturn(options?.focusReturn);
    }
    return visible;
  };
}
