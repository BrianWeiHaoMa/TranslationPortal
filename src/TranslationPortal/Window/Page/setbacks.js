'use strict';

// Keep the host's wording as text, with its supplied web address as the only link.
function fillRemedy(target, words) {
  const remedy = words.remedy ?? '';
  const address = typeof words.address === 'string' && /^https?:/i.test(words.address) ? words.address : '';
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

function fixingView(lack) {
  switch (lack) {
    // The call app is chosen on Audio, beside the devices and the virtual microphone it is set up with.
    case 'call-app-not-chosen':
    case 'call-app-not-running':
    case 'call-app-started-translation-portal':
      return ['audio-devices-view', 'Audio', 'call-app-title'];
    case 'microphone':
    case 'virtual-microphone':
    case 'headphones':
      return ['audio-devices-view', 'Audio'];
    // Capture is retried by switching Incoming or Listening again; Listening's switch is on Settings → Incoming.
    case 'call-app-capture-failed':
      return ['incoming-view', 'Settings → Incoming'];
    case 'profile':
    case 'engine-language':
      return ['profiles-view', 'Profiles'];
    case 'engine-not-ready':
      return ['engines-view', 'Engines'];
    default:
      return null;
  }
}

// A target inside the view (a card's heading) is brought into sight and focused, so the user lands on what fixes the
// lack and not on what is above it.
function openMessageView(view, targetId) {
  window.tpShell.openView(view);
  const target = targetId ? document.getElementById(targetId) : null;
  if (target) {
    target.focus({ preventScroll: true });
    target.scrollIntoView({ block: 'start' });
    return;
  }
  document.querySelector(`[data-view="${view}"][aria-current="page"]`)?.focus();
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
  const destination = missing ? fixingView(item.lack) : null;
  if (destination) {
    const [view, label, targetId] = destination;
    const fix = messageButton('Open ' + label);
    fix.setAttribute('aria-label', 'Open ' + label + ' · ' + says.textContent);
    fix.addEventListener('click', () => openMessageView(view, targetId));
    row.append(' ', fix);
  }
  return row;
}

function makeSetback(id, label, options) {
  const panel = document.getElementById(id);
  const title = panel.querySelector('.refusal-title');
  const list = panel.querySelector('.lacks');
  const retry = messageButton('');
  retry.classList.add('message-retry');
  retry.hidden = true;
  list.after(retry);
  const message = makeMessage(panel, label, options);
  let prior = null;
  let rendered;
  let runRetry;
  retry.addEventListener('click', () => runRetry?.());

  return function show(setback, { currentLacks, restoredTitle, retryAction } = {}) {
    if (!setback) {
      message.show(false);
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
    const visible = message.show(true, renew);
    if (visible) {
      newFocus?.focus({ preventScroll: true });
      const region = panel.parentElement;
      if (renew && alarm && region.id === 'setbacks') {
        region.hidden = false;
        // On a clamped monitor the messages and Settings tabs share the scrolling area.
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
