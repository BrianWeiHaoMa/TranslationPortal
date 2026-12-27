'use strict';

// One cloud provider's detail in Engines: its words, its Select and its API key (G3). Each provider has its own detail,
// so a key typed, a Replace form, a removal question or a refusal stays with the provider it belongs to. Ids carry the
// engine's stored name (`<name>-key`, `replace-<name>-key`, …); every word the host sends is set as text.
function makeCloudKeyCard(engine, postIntent, { makeRemovalQuestion, onChange }) {
  const name = engine.name;
  const maker = engine.provider?.maker ?? engine.label;
  const keySource = engine.provider?.keySource ?? engine.label;
  const card = document.createElement('section');
  card.className = 'card engine-card';
  card.id = name + '-engine-card';
  card.dataset.engine = name;
  card.setAttribute('aria-labelledby', name + '-title');
  card.hidden = true;
  card.innerHTML = `
    <div class="card-head"><i class="icon i-cloud" aria-hidden="true"></i><h2 id="${name}-title"></h2><span class="tag tag-cloud">Cloud</span><span class="state warn" id="${name}-engine-readiness">Not ready</span><span class="end"><button type="button" class="btn" id="select-${name}" hidden disabled>Select</button></span></div>
    <p class="dim engine-about"></p>
    <div class="divider"></div>
    <dl class="engine-compare">
      <div><dt>Languages</dt><dd id="${name}-engine-languages"></dd></div>
      <div><dt>Models</dt><dd data-engine-row="models"></dd></div>
      <div><dt>Get ready</dt><dd data-engine-row="getReady"></dd></div>
      <div><dt>Speed</dt><dd data-engine-row="speed"></dd></div>
      <div><dt>Cost</dt><dd data-engine-row="cost"></dd></div>
      <div><dt>What leaves this PC</dt><dd data-engine-row="privacy"></dd></div>
    </dl>
    <div class="divider"></div>
    <div class="engine-details">
      <div class="field" id="${name}-stored-key-box" hidden>
        <span class="field-label">Stored API key</span>
        <div class="row stored-key-row"><div class="input grow stored-key-display"><i class="icon i-lock" aria-hidden="true"></i><span class="secret" id="${name}-key-mask"></span></div></div>
        <span class="hint dim">Your saved key is readable only by your Windows account.</span>
      </div>
      <div class="engine-confirm" id="${name}-remove-confirm" role="group" aria-labelledby="${name}-remove-question" hidden>
        <p id="${name}-remove-question"></p>
        <div class="row"><button type="button" class="btn" id="keep-${name}-key">Keep key</button><button type="button" class="btn btn-danger-solid" id="confirm-remove-${name}-key"><i class="icon i-trash" aria-hidden="true"></i>Remove key</button></div>
      </div>
      <p class="cloud-key-status" id="${name}-key-status" role="status">Loading API key status…</p>
      <p class="banner note" id="${name}-key-feedback" role="status" hidden></p>
      <form class="cloud-key-form" id="${name}-key-form" autocomplete="off">
        <div class="field"><label class="field-label" for="${name}-key" id="${name}-key-label"></label><input class="input" id="${name}-key" type="password" autocomplete="off" spellcheck="false" placeholder="Paste your API key" required disabled aria-describedby="${name}-key-source"><span class="hint" id="${name}-key-source"></span></div>
      </form>
    </div>
    <div class="row engine-actions">
      <button type="submit" form="${name}-key-form" class="btn" id="save-${name}-key" disabled>Check and save key</button>
      <button type="button" class="btn btn-ghost" id="open-${name}-key-page" hidden></button>
      <button type="button" class="btn btn-ghost" id="cancel-${name}-key-replacement" hidden>Cancel</button>
      <button type="button" class="btn" id="check-${name}-key" hidden>Check again</button>
      <button type="button" class="btn" id="retry-${name}-key" hidden>Retry</button>
      <button type="button" class="btn" id="replace-${name}-key" disabled>Replace</button>
      <button type="button" class="btn btn-ghost engine-action-end" id="remove-${name}-key" hidden disabled><i class="icon i-trash" aria-hidden="true"></i>Remove</button>
    </div>`;
  const part = (id) => card.querySelector('#' + id);
  part(name + '-title').textContent = engine.label;
  card.querySelector('.engine-compare').setAttribute('aria-label', engine.label + ' at a glance');
  part(name + '-key-source').textContent = [engine.provider?.keyHowTo, `It is checked with ${maker} when you save.`].filter(Boolean).join(' ');
  const readiness = part(name + '-engine-readiness');
  const storedKeyBox = part(name + '-stored-key-box');
  const storedKeyMask = part(name + '-key-mask');
  const form = part(name + '-key-form');
  const input = part(name + '-key');
  const inputLabel = part(name + '-key-label');
  const save = part('save-' + name + '-key');
  const recheck = part('check-' + name + '-key');
  const retry = part('retry-' + name + '-key');
  const replace = part('replace-' + name + '-key');
  const cancelReplacement = part('cancel-' + name + '-key-replacement');
  const remove = part('remove-' + name + '-key');
  // The provider's own key page, from the host's words: the page holds no address of its own (R3), and nothing typed
  // goes with it (G3).
  const keyPage = part('open-' + name + '-key-page');
  const keyAddress = webAddressOf({ address: engine.provider?.keyAddress });
  keyPage.textContent = 'Open ' + keySource;
  keyPage.setAttribute('aria-label', 'Open ' + keySource + ' in your browser');
  const status = part(name + '-key-status');
  const keyNotice = part(name + '-key-feedback');
  const removalQuestion = part(name + '-remove-question');
  const removalWords = `Remove the stored ${engine.label} key? Using ${engine.label} again needs the key pasted again.`;
  // Built before the card joins the page, so the question and the notice are found inside the card itself.
  const removal = makeRemovalQuestion(part(name + '-remove-confirm'), part('keep-' + name + '-key'), part('confirm-remove-' + name + '-key'), () => remove);
  let showFeedback = null;

  let key = null;
  let changingKey = null;
  let changingKeyName = null;
  let replacing = false;
  let unreadVerdict = false;
  let shownView = null;

  function revealVerdict() {
    if (unreadVerdict && keyNotice.getClientRects().length) {
      keyNotice.scrollIntoView({ block: 'nearest' });
      unreadVerdict = false;
    }
  }

  // The entry form stands open with no key stored; with one stored it opens only when asked for, while a check runs, or
  // after a rejection, so the replacement and its reason stay in front of the user.
  function showControls() {
    const busy = changingKey !== null || key?.busy === true;
    const stored = Boolean(key?.stored);
    const unreadable = Boolean(key?.unreadable);
    const saved = stored || unreadable;
    // A re-check of the stored key, like a removal, runs with the form closed.
    const keyAsked = changingKeyName === 'remove-cloud-key' || changingKeyName === 'check-cloud-key';
    const formOpen = !saved || replacing || (stored && busy && !keyAsked);
    input.disabled = key === null || busy || !formOpen;
    save.disabled = input.disabled || input.value === '';
    storedKeyBox.hidden = !stored;
    form.hidden = !formOpen;
    retry.hidden = !unreadable || formOpen;
    retry.disabled = busy;
    replace.hidden = !saved || formOpen;
    replace.disabled = busy;
    // All key actions sit in the detail's footer row beside local models' actions; hide it only when nothing stands in it.
    save.hidden = !formOpen;
    keyPage.hidden = !formOpen || !keyAddress;
    cancelReplacement.hidden = !saved || !formOpen;
    cancelReplacement.disabled = busy;
    remove.hidden = !saved || removal.isOpen();
    remove.disabled = busy;
    // Replacing and removing are two answers to one key: the open form ends the removal question.
    if (!saved || busy || formOpen) {
      removal.close(false);
    }
    recheck.hidden = !stored || key.checked || formOpen;
    recheck.disabled = busy;
    recheck.textContent = busy && changingKeyName === 'check-cloud-key' ? `Checking with ${maker}…` : 'Check again';
    save.textContent = busy && formOpen ? `Checking with ${maker}…` : 'Check and save key';
    // Only the last four characters are ever shown, once, and never cut: the stylesheet's bullets give way first (G3).
    storedKeyMask.textContent = stored ? key.lastFour || '' : '';
    const caution = engineStates.caution(name);
    const ready = engineStates.isReady(name);
    readiness.textContent = ready ? caution || 'Ready' : 'Not ready';
    readiness.className = 'state ' + (!ready ? 'warn' : caution ? 'caution' : 'ok');
    inputLabel.textContent = (saved ? 'Replacement ' : '') + keySource + ' API key';
    if (key !== null) {
      // The pill above says Unchecked; this line says why, so the card says the word once.
      status.textContent = unreadable ? "Windows can't read the saved key. Retry reads it on this PC without contacting " + maker + '.'
        : stored ? (key.checked ? `Checked with ${maker}` : `${maker} could not confirm this key`) : 'No API key stored.';
      status.className = 'cloud-key-status' + (stored ? (key.checked ? ' state ok' : ' state unchecked') : ' dim');
    }
    onChange();
  }

  function ask(intent, args) {
    changingKey = postIntent(intent, { engine: name, ...args });
    changingKeyName = intent;
    showControls();
  }

  input.addEventListener('input', showControls);
  replace.addEventListener('click', () => {
    replacing = true;
    showControls();
    input.focus();
  });
  cancelReplacement.addEventListener('click', () => {
    replacing = false;
    input.value = '';
    showControls();
    replace.focus();
  });
  form.addEventListener('submit', (event) => {
    event.preventDefault();
    if (save.disabled) {
      return;
    }
    const entered = input.value;
    // Keep the typed value out of the document before the host receives it (G3).
    input.value = '';
    ask(key.unreadable ? 'replace-cloud-key' : 'enter-cloud-key', { key: entered });
  });
  remove.addEventListener('click', () => {
    replacing = false;
    input.value = '';
    removal.open(showControls);
  });
  recheck.addEventListener('click', () => ask('check-cloud-key', {}));
  retry.addEventListener('click', () => ask('retry-cloud-key', {}));
  keyPage.addEventListener('click', () => window.open(keyAddress, '_blank', 'noopener'));
  removal.onConfirm(() => {
    input.value = '';
    ask('remove-cloud-key', {});
  });

  return {
    card,
    select: part('select-' + name),
    field: input,
    // Called once the card is in the page: its notice binds by id.
    attach() {
      showFeedback = makeFeedback(name + '-key-feedback', engine.label + ' key feedback', { focusReturn: () => (form.hidden ? replace : input) });
      showControls();
    },
    // An entry typed and not saved goes when the user leaves this detail or the view (G3).
    clearEntry() {
      input.value = '';
      showControls();
    },
    refresh: showControls,
    setPrimary(primary) {
      save.classList.toggle('btn-primary', Boolean(primary));
      retry.classList.toggle('btn-primary', Boolean(primary) && !retry.hidden);
    },
    revealVerdict,
    // Each removal question says what it would stop on the call, from the latest view while it stays open (G21).
    sayRemovalEffects(view) {
      shownView = view ?? shownView;
      removalQuestion.textContent = removalWords + stopsClause(engineRunsNow(shownView, name));
    },
    // Opens the key's entry as its Replace opens it, and gives its field.
    openEntry() {
      if (key?.unreadable && !replacing) return retry;
      if (key?.stored && !replacing) {
        replacing = true;
        showControls();
      }
      return input;
    },
    showKey(state) {
      const newVerdict = Boolean(state.feedback) && !key?.feedback;
      // A page reloaded during a check did not ask for it, but a rejection must still leave the form beside its reason.
      const wasChecking = changingKey === null && key?.busy === true;
      key = state;
      // A refusal stays in the card; a confirmation is a toast for the page that asked, so a replayed one leaves nothing
      // behind. An unchecked key is told by the card's status line.
      const inCard = key.feedback?.accepted === false ? key.feedback.text : '';
      unreadVerdict = Boolean(inCard) && (unreadVerdict || newVerdict);
      if (newVerdict && wasChecking && key.feedback.accepted === false && key.stored) {
        replacing = true;
      }
      showControls();
      showFeedback?.(inCard, { error: true });
      revealVerdict();
    },
    answer(answer) {
      if (changingKey !== answer.id) {
        return false;
      }
      const removing = changingKeyName === 'remove-cloud-key';
      changingKey = null;
      changingKeyName = null;
      if (answer.accepted) {
        replacing = false;
        input.value = '';
      }
      showControls();
      if (!key?.feedback && !answer.accepted) {
        showFeedback?.(answer.reason, { error: true, occurrence: answer.id });
      }
      if (answer.accepted) {
        window.tpToasts.show('cloud-key', answer.reason);
      }
      // The disabled or folded control that held focus gave it up; hand it to what the card now offers.
      const active = document.activeElement;
      if (!active || active === document.body || (card.contains(active) && (active.disabled || !active.getClientRects().length))) {
        (!form.hidden ? input : removing ? remove : !retry.hidden ? retry : replace).focus();
      }
      return true;
    },
  };
}
