'use strict';

// Match my volume, beside Translated voice on Settings → Outgoing (G7, G26, G29): one spoken sentence, translated and
// heard in the headphones only, gives a level for the translated voice that sits with the user's own. The panel says
// which engine the test uses, and that a cloud one can cost money, before anything is recorded. Session offers the way
// here after an ordinary spoken test. Every act carries the token the view gave for it, so Directions refuses one asked
// from a page that shows an earlier engine, result or volume; what is shown changes only with a view (State: Settings).
// `sync` hears that the panel's Cancel or Stop came into sight or left it; `clearNote` takes back words the shell showed.
function makeVolumeMatch(postIntent, pushToTalkWords, { sync, clearNote }) {
  const lead = document.getElementById('session-volume-match');
  const session = document.getElementById('session-view');
  const label = document.getElementById('outgoing-voice-volume-label');
  const make = (tag, id, className, text = '') => Object.assign(document.createElement(tag), { id, className, textContent: text });
  const button = (id, className, text) => Object.assign(make('button', id, 'btn btn-small' + className, text), { type: 'button' });

  const toggle = button('open-volume-match', '', 'Match my volume');
  toggle.setAttribute('aria-controls', 'volume-match-panel');
  const head = make('div', '', 'volume-match-head');
  label.before(head);
  head.append(label, toggle);

  const panel = make('div', 'volume-match-panel', 'volume-match-panel');
  panel.setAttribute('role', 'group');
  panel.setAttribute('aria-label', 'Match my volume');
  // Takes the focus when a step replaces the control in use, so a repeated key never starts a paid test or undoes one.
  const status = make('p', 'volume-match-status', 'volume-match-status');
  status.setAttribute('role', 'status');
  status.tabIndex = -1;
  const refusalNote = make('p', 'volume-match-refusal', 'hint is-error');
  refusalNote.setAttribute('role', 'status');
  const about = make('p', 'volume-match-about', 'hint');
  const blocked = make('p', 'volume-match-blocked', 'hint dim');
  const engine = make('p', 'volume-match-engine', 'hint dim');
  const actions = make('div', '', 'volume-match-actions');
  const buttons = {
    cancel: button('volume-match-cancel', '', 'Cancel'),
    preview: button('volume-match-preview', '', 'Preview in headphones'),
    stop: button('volume-match-stop', '', 'Stop preview'),
    apply: button('volume-match-apply', ' btn-primary', 'Apply'),
    undo: button('volume-match-undo', '', 'Undo'),
    start: button('volume-match-start', '', 'Test in headphones'),
    fix: button('volume-match-fix', '', ''),
  };
  buttons.start.setAttribute('aria-describedby', 'volume-match-engine volume-match-blocked');
  actions.append(...Object.values(buttons));
  panel.append(status, refusalNote, about, engine, blocked, actions);
  document.getElementById('outgoing-voice-slider-wrap').after(panel);

  const note = 'A different voice, microphone or distance from it can need another test.';
  let view = null;
  let opened = false;
  // What each act not yet answered asked for, by request.
  const asked = new Map();
  let refusal = null;
  let shellNote = null;

  const percent = (fraction) => sessionPercentWords(inUnits(fraction, 2));
  const key = () => pushToTalkWords() || 'your push-to-talk key';

  function activeWords(match) {
    const openMic = view.outgoingSettings?.effectiveCaptureStyle === 'open-mic';
    if (view.microphoneMeter?.capturing) return openMic ? 'Listening. Pause to end.' : 'Listening. Release ' + key() + ' to end.';
    if (match.sentenceBegun) return 'Translating your sentence. Only you will hear it.';
    if (match.releaseHoldFirst) return 'Release ' + key() + ', then hold it again.';
    if (match.awaitingHold) return 'Hold ' + key() + ' and say one sentence at your normal call volume.';
    if (match.awaitingSpeech) return 'Say one sentence at your normal call volume, then pause.';
    return 'Getting the headphone test ready.';
  }

  function resultWords({ before, original, suggested, applied }) {
    if (applied) return 'Translated voice is now ' + percent(suggested) + '. It was ' + percent(before) + '.';
    const reference = original > 0 ? 'Match your mic at ' + percent(original) : 'Match your normal pass-through voice';
    return reference + ' · Translated voice ' + percent(before) + ' → ' + percent(suggested);
  }

  // Why no test can start now, with the lack to fix when there is one. Never an offer to leave a live call (G6).
  function whyBlocked() {
    const { outgoing, headphoneTest: test, volumeMatch: match } = view;
    if (outgoing.mode !== 'off' || outgoing.translatingPending) return ['Switch Outgoing to Off to test. Matching never ends a call for you.'];
    if (test.active) {
      return [match.offer ? 'The headphone test is on. Say another sentence to try again.' : 'The headphone test is on. The result of your next sentence shows here.'];
    }
    if (test.lacks.includes('engine-not-ready')) {
      const { notReady, readiedBy } = engineStates.find(view.engine.name) ?? {};
      return [[notReady ?? 'The engine is not ready.', readiedBy].filter(Boolean).join(' '), 'engine-not-ready'];
    }
    if (test.lacks.length) return [headphoneTestReason(view), test.lacks[0]];
    return match.startToken ? [''] : ['Getting the selected engine ready.'];
  }

  function engineWords() {
    const goes = engineStates.find(view.engine.name)?.rows?.privacyInBrief ?? (view.engine.isLocal ? 'Stays on this PC' : 'Sent to its provider');
    return 'Test uses ' + view.engine.label + ' · ' + goes + ' · ' + (view.engine.isLocal ? 'Free' : 'Each test can cost money');
  }

  function render() {
    if (!view?.volumeMatch) return;
    const match = view.volumeMatch;
    const offer = match.offer;
    const active = Boolean(match.activeToken);
    // A running test keeps its Cancel in sight, and its result after it.
    opened ||= active;
    const focused = document.activeElement;
    const [why, lack] = active ? [''] : whyBlocked();
    panel.hidden = !opened;
    toggle.setAttribute('aria-expanded', String(opened));

    say(status, active ? activeWords(match) : offer ? resultWords(offer)
      : match.reason ?? 'Say one sentence at your normal call volume to match the translated voice to it.');
    say(refusalNote, refusal && refusal.words !== status.textContent ? refusal.words : '');
    say(about, active || !offer ? '' : (offer.original > 0 ? '' : 'Your mic stays off while translating. ') + note);
    say(engine, engineWords());
    say(blocked, why);
    offerButton('cancel', active);
    offerButton('preview', !active && offer && !offer.applied && !match.previewToken);
    offerButton('stop', !active && Boolean(match.previewToken));
    offerButton('apply', !active && offer && !offer.applied);
    offerButton('undo', !active && Boolean(offer?.applied));
    offerButton('start', !active);
    buttons.start.disabled = Boolean(why);
    buttons.start.textContent = offer || match.reason ? 'Try again' : 'Test in headphones';
    offerButton('fix', Boolean(lack));
    if (lack) {
      buttons.fix.dataset.lack = lack;
      buttons.fix.textContent = 'Open ' + (fixingView(lack, offeredBy(lack))?.[1] ?? 'Session');
    }
    if (actions.contains(focused) && (focused.hidden || focused.disabled)) focusStatus();
    const leadHeldFocus = document.activeElement === lead;
    lead.hidden = !active && (!offer || offer.applied);
    if (leadHeldFocus && lead.hidden) {
      // The keyboard's place stays with the transcript the action stood over.
      session.tabIndex = -1;
      session.focus({ preventScroll: true });
    }
    sync();
  }

  // The engine that offers a language the selected one lacks, as Session's setup lines name it.
  function offeredBy(lack) {
    return setupLines(view).find((line) => line.lack === lack)?.offeredBy ?? null;
  }

  // The same words are left alone, so a screen reader hears each once.
  function say(part, words) {
    part.hidden = !words;
    if (part.textContent !== words) part.textContent = words;
  }

  function offerButton(name, offered) {
    buttons[name].hidden = !offered;
  }

  function focusStatus() {
    status.focus({ preventScroll: true });
    panel.scrollIntoView({ block: 'nearest', container: 'nearest' });
  }

  function ask(action, token) {
    // One act at a time, since a second press before the answer could only meet a token already used; but an end always
    // goes through, as the view that offers it can come before the answer to what it ends.
    const ends = action === 'cancel' || action === 'stop';
    if (!token || (!ends && asked.size)) return;
    asked.set(postIntent('volume-match', { action, token }), { action, offer: view.volumeMatch.offer });
    if (ends) return;
    // A preview or another test saves nothing, so a change still unsaved stays told.
    if (action === 'apply' || action === 'undo') {
      refusal = null;
      takeBackNote();
    } else if (!refusal?.unsaved) {
      refusal = null;
    }
    render();
  }

  function takeBackNote() {
    if (shellNote) clearNote(shellNote.words);
    shellNote = null;
  }

  function openHere() {
    window.tpShell.leaveView(() => {
      opened = true;
      window.tpShell.openView('outgoing-view', false, true);
      render();
      focusStatus();
    });
  }

  buttons.start.addEventListener('click', () => ask('start', view.volumeMatch.startToken));
  buttons.preview.addEventListener('click', () => ask('preview', view.volumeMatch.offer?.token));
  buttons.stop.addEventListener('click', () => ask('stop', view.volumeMatch.previewToken));
  buttons.apply.addEventListener('click', () => ask('apply', view.volumeMatch.offer?.token));
  buttons.undo.addEventListener('click', () => ask('undo', view.volumeMatch.offer?.token));
  buttons.cancel.addEventListener('click', () => ask('cancel', view.volumeMatch.activeToken));
  buttons.fix.addEventListener('click', () => {
    const { lack } = buttons.fix.dataset;
    openFix(lack, offeredBy(lack));
  });
  toggle.addEventListener('click', () => {
    opened = panel.hidden;
    if (!opened) refusal = null;
    render();
    if (opened) panel.scrollIntoView({ block: 'nearest', container: 'nearest' });
  });
  lead.addEventListener('click', openHere);

  return {
    show(next) {
      view = next;
      // A change that could not be saved is still unsaved until its result goes; other refusals speak of the moment.
      const offered = next.volumeMatch?.offer?.token;
      if (refusal?.unsaved && offered !== refusal.unsaved) refusal = null;
      if (shellNote && offered !== shellNote.unsaved) takeBackNote();
      render();
    },
    refresh: render,
    open: openHere,
    // The panel's own Cancel or Stop can be pressed, and ends the same work as the shell's Cancel speech. A dialog over
    // the view leaves it in place but inert.
    showsCancel: () => [buttons.cancel, buttons.stop].some((end) => end.checkVisibility() && !end.closest('[inert]')),
    // What its running test asks for, for the shell to say while the panel does not.
    prompt: () => (view?.volumeMatch?.activeToken ? activeWords(view.volumeMatch) : ''),
    // Leaving the view ends what a refusal said about it, but never that a change was not saved.
    leave() {
      if (!refusal?.unsaved) refusal = null;
      render();
    },
    // One refusal, in one place: here, or for a change not saved after the user has left, the shell's own note.
    answer(answer) {
      if (!asked.has(answer.id)) return false;
      const { action, offer } = asked.get(answer.id);
      asked.delete(answer.id);
      // An end is refused only when its test or preview is already over, which is what the press asked for.
      if (action === 'cancel' || action === 'stop') return true;
      if (answer.accepted) {
        if (action === 'undo') window.tpToasts.show('volume-match', 'Translated voice is back to ' + percent(offer.before) + '.');
        return true;
      }
      if (answer.coveredBySetback) return true;
      const unsaved = !answer.visitOnly && (action === 'apply' || action === 'undo');
      if (!panel.checkVisibility()) {
        if (unsaved) shellNote = { words: answer.reason, unsaved: offer.token };
        return !unsaved;
      }
      refusal = { words: answer.reason, unsaved: unsaved ? offer.token : null };
      render();
      refusalNote.scrollIntoView({ block: 'nearest', container: 'nearest' });
      return true;
    },
  };
}
