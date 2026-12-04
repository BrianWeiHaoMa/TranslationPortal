'use strict';

// The Voices view: stock voice cards per language inside the pane's one scroller, in-place state updates preserving
// keyboard focus across choose-voice/sample-voice updates, the sample in progress on its own row, a sample that could not
// play in its language's card, and the Used now summary (G7, G13, G16, G29, P3, P4, N2).
const VOICE_SAMPLE_FACES = [['', 'i-play', 'Sample'], ['preparing', 'i-clock', 'Preparing…'], ['playing', 'i-headphones', 'Playing']];

function makeVoicesView(postIntent, makeEl) {
  const languages = document.getElementById('voice-languages');
  const usedNowTitle = document.getElementById('voices-used-now-title');
  const usedOutgoing = document.getElementById('voices-used-outgoing');
  const usedIncoming = document.getElementById('voices-used-incoming');
  const usedEngine = document.getElementById('voices-used-now-engine');

  let shownStructure = '';
  let shownEngine = null;
  let latestSample = null;
  let latestSampleArgs = null;
  // The row whose Sample control shows the sample in progress; the view's voices.sample alone decides it.
  let sampledEntry = null;
  // Map of language code -> Map of voice name -> { row, use, sample, label } for in-place updates.
  const rowsByLanguage = new Map();
  // Map of language code -> { section, head } of its card.
  const cardsByLanguage = new Map();
  // Intents asked here: a choice's refusal reaches the page's save feedback, a sample's is shown in its language's card.
  const asked = new Set();
  // Each message's place: the sampled voice's { engine, language, voice }.
  const targets = { setback: null, refusal: null };
  const holder = document.getElementById('voice-sample-messages');
  const panels = { setback: document.getElementById('voice-sample-setback'), refusal: document.getElementById('voice-sample-refusal') };
  // A message by a row takes a list item of its own spanning the list's columns, right after that row.
  const slots = { setback: makeEl('li', 'voice-sample-message-slot'), refusal: makeEl('li', 'voice-sample-message-slot') };
  // The sample this page last asked for, until it plays or its message is shown: only that message is scrolled into view.
  let revealing = null;
  const showRefusal = makeFeedback('voice-sample-refusal', 'voice sample answer', {
    focusReturn: () => returnControl(targets.refusal),
    onDismiss: () => placeMessage('refusal'),
  });
  const showSetback = makeSetback('voice-sample-setback', 'voice sample message', {
    focusReturn: () => returnControl(targets.setback),
    onDismiss: () => placeMessage('setback'),
  });

  function ask(name, args) {
    if (name === 'sample-voice') {
      showRefusal('');
      placeMessage('refusal');
      revealing = args;
    }
    const id = postIntent(name, args);
    asked.add(id);
    if (name === 'sample-voice') {
      latestSample = id;
      latestSampleArgs = args;
    }
  }

  // A row is the target's only when it lists that voice of that engine: another engine can name a voice alike.
  function rowOf(target) {
    return target && target.engine === shownEngine ? rowsByLanguage.get(target.language)?.get(target.voice) ?? null : null;
  }

  function cardOf(target) {
    return target ? cardsByLanguage.get(target.language) ?? cardsByLanguage.values().next().value ?? null : null;
  }

  function sameVoice(one, other) {
    return Boolean(one && other) && one.engine === other.engine && one.language === other.language && one.voice === other.voice;
  }

  // A message the user's own Sample brought, arriving outside the pane's view, is scrolled just into it.
  function reveal(kind) {
    const panel = panels[kind];
    const scroller = panel.closest('.page');
    if (panel.hidden || !sameVoice(targets[kind], revealing) || !scroller) {
      return;
    }
    revealing = null;
    const top = scroller.getBoundingClientRect().top + scroller.clientTop;
    const bottom = top + scroller.clientHeight;
    const edges = panel.getBoundingClientRect();
    if (edges.bottom > bottom) {
      scroller.scrollTop += Math.min(edges.bottom - bottom, edges.top - top);
    } else if (edges.top < top) {
      scroller.scrollTop -= top - edges.top;
    }
  }

  function returnControl(target) {
    const row = rowOf(target);
    if (row) {
      return row.sample;
    }
    const card = cardOf(target);
    return card ? [...card.section.querySelectorAll('button, input')].find((control) => !control.disabled && !control.closest('.voice-sample-message')) : null;
  }

  // By the voice's row when it is listed, otherwise at the head of its language's card; never above the cards.
  function placeMessage(kind) {
    const panel = panels[kind];
    const target = panel.hidden ? null : targets[kind];
    const row = rowOf(target);
    const card = row ? null : cardOf(target);
    const slot = slots[kind];
    if (row) {
      if (slot.previousElementSibling !== row.row) {
        row.row.after(slot);
      }
      if (panel.parentElement !== slot) {
        slot.append(panel);
      }
      return;
    }
    if (card) {
      if (panel.parentElement !== card.section) {
        card.head.after(panel);
      }
    } else if (panel.parentElement !== holder) {
      holder.append(panel);
    }
    slot.remove();
  }

  function setSampleState(entry, state) {
    entry.sample.dataset.state = state;
    entry.sample.setAttribute('aria-label', state === 'playing'
      ? 'Playing a sample of ' + entry.voice + ' in ' + entry.label + ' in your headphones'
      : state === 'preparing' ? 'Preparing a sample of ' + entry.voice + ' in ' + entry.label : 'Sample ' + entry.voice + ' in ' + entry.label);
  }

  function showSampleState(sample) {
    const entry = sample ? rowOf(sample) : null;
    if (sampledEntry && sampledEntry !== entry) {
      setSampleState(sampledEntry, '');
    }
    if (entry) {
      setSampleState(entry, sample.playing ? 'playing' : 'preparing');
    }
    sampledEntry = entry;
  }

  function applyRowState(entry, voice, inUse) {
    const wasFocused = document.activeElement === entry.use;
    entry.row.classList.toggle('is-selected', inUse);
    entry.use.value = inUse ? 'In use' : 'Use';
    entry.use.setAttribute('aria-pressed', String(inUse));
    entry.use.setAttribute('aria-label', inUse ? voice + ' in use for ' + entry.label : 'Use ' + voice + ' for ' + entry.label);
    entry.use.disabled = inUse;
    // A disabled button cannot retain focus in Chromium; move focus to this voice's Sample button instead of dropping to body.
    if (wasFocused && inUse) {
      entry.sample.focus({ preventScroll: true });
    }
  }

  function buildVoiceRow(engine, language, voice, voiceMap) {
    const suffix = language.language + '-' + encodeURIComponent(voice);
    const row = makeEl('li', 'voice-row');
    const description = makeEl('div', 'voice-description');
    description.append(makeEl('span', '', voice));
    if (voice === language.default) {
      description.append(makeEl('span', 'tag is-local', 'Default'));
    }

    const args = { engine, language: language.language, voice };
    const use = makeEl('input', 'btn btn-small voice-use');
    use.type = 'button';
    use.id = 'use-voice-' + suffix;
    use.addEventListener('click', () => ask('choose-voice', args));

    const sample = makeEl('button', 'btn btn-small btn-ghost voice-sample');
    sample.type = 'button';
    sample.id = 'sample-voice-' + suffix;
    // Every face sits in one grid cell, so the control keeps the widest face's size whichever one shows.
    const faces = makeEl('span', 'voice-sample-faces');
    faces.setAttribute('aria-hidden', 'true');
    for (const [state, iconName, words] of VOICE_SAMPLE_FACES) {
      const face = makeEl('span', 'voice-sample-face');
      face.dataset.face = state;
      const icon = makeEl('i', 'icon ' + iconName);
      face.append(icon, words);
      faces.append(face);
    }
    sample.append(faces);
    sample.addEventListener('click', () => ask('sample-voice', args));

    const entry = { row, use, sample, voice, label: language.label };
    setSampleState(entry, '');
    voiceMap.set(voice, entry);
    applyRowState(entry, voice, voice === language.inUse);

    const controls = makeEl('div', 'voice-controls');
    controls.append(use, sample);
    row.append(description, controls);
    return row;
  }

  function buildLanguageCard(engine, language) {
    const section = makeEl('section', 'card voice-language');
    section.id = 'voices-' + language.language;
    const head = makeEl('div', 'card-head');
    const icon = makeEl('i', 'icon i-sound');
    icon.setAttribute('aria-hidden', 'true');
    const heading = makeEl('h2', '', language.label);
    heading.id = section.id + '-title';
    section.setAttribute('aria-labelledby', heading.id);
    const end = makeEl('span', 'end');
    end.append(makeEl('span', 'muted voice-count', language.voices.length + (language.voices.length === 1 ? ' voice' : ' voices')));
    head.append(icon, heading, end);
    cardsByLanguage.set(language.language, { section, head });

    const voiceMap = new Map();
    rowsByLanguage.set(language.language, voiceMap);
    const list = makeEl('ul', 'voice-list');
    list.append(...language.voices.map((voice) => buildVoiceRow(engine, language, voice, voiceMap)));
    section.append(head, list);
    return section;
  }

  function describeDirectionVoice(profile, languageCode, catalogue, engineLabel, includeProfileName) {
    if (!profile) {
      return 'No profile selected';
    }
    const entry = catalogue.find((lang) => lang.language === languageCode);
    const base = entry ? entry.label + ' · ' + entry.inUse : languageCode + ' · not offered by ' + engineLabel;
    return includeProfileName ? base + ' (' + profile.name + ')' : base;
  }

  function renderUsedNow(voices, profiles) {
    const items = profiles?.items ?? [];
    const outProfile = items.find((p) => p.id === profiles?.selectedId) ?? null;
    const inProfile = (profiles?.incomingId ? items.find((p) => p.id === profiles.incomingId) : null) ?? outProfile;
    const separate = Boolean(profiles?.incomingId && inProfile && outProfile && inProfile.id !== outProfile.id);

    usedNowTitle.textContent = !outProfile || separate ? 'Used now' : 'Used now, with ' + outProfile.name;
    // Outgoing voices in callLanguage; Incoming voices in userLanguage (G16).
    usedOutgoing.textContent = describeDirectionVoice(outProfile, outProfile?.callLanguage, voices.languages, voices.engineLabel, separate);
    usedIncoming.textContent = describeDirectionVoice(inProfile, inProfile?.userLanguage, voices.languages, voices.engineLabel, separate);
    usedEngine.textContent = 'These are ' + voices.engineLabel + "'s voices; each engine has its own. Samples play in your headphones only.";
  }

  function show(view) {
    const voices = view?.voices;
    if (!voices) {
      return;
    }
    const { engine, engineLabel, languages: catalogue, sample, setback: problem } = voices;
    const structureKey = JSON.stringify([engine, engineLabel, catalogue.map((l) => [l.language, l.label, l.default, l.voices])]);
    if (structureKey !== shownStructure) {
      shownStructure = structureKey;
      shownEngine = engine;
      sampledEntry = null;
      holder.append(panels.setback, panels.refusal);
      slots.setback.remove();
      slots.refusal.remove();
      rowsByLanguage.clear();
      cardsByLanguage.clear();
      languages.replaceChildren(...catalogue.map((language) => buildLanguageCard(engine, language)));
    } else {
      // Update inUse states in place without replacing DOM nodes so keyboard focus survives choose-voice and sample-voice updates.
      for (const language of catalogue) {
        const voiceMap = rowsByLanguage.get(language.language);
        if (!voiceMap) {
          continue;
        }
        for (const [voice, entry] of voiceMap) {
          applyRowState(entry, voice, voice === language.inUse);
        }
      }
    }

    renderUsedNow(voices, view.profiles);

    showSampleState(sample ?? null);
    if (sample && sameVoice(sample, revealing)) {
      revealing = null;
    }
    // The view carries a setback only for the engine whose voices it lists. A cleared one keeps its target, so a
    // retry that clears it still returns focus to its voice.
    if (problem) {
      targets.setback = { engine, language: problem.language, voice: problem.voice };
    }
    const sampleControl = problem ? rowOf(targets.setback)?.sample : null;
    showSetback(problem, {
      restoredTitle: 'The voice sample is ready to try again',
      retryAction: sampleControl && !sample
        ? { label: 'Try the sample again', run: () => sampleControl.click() }
        : null,
    });
    placeMessage('setback');
    placeMessage('refusal');
    reveal('setback');
  }

  return {
    show,
    answer(answer) {
      if (!asked.delete(answer.id)) {
        return false;
      }
      if (answer.id === latestSample) {
        const words = answer.coveredBySetback === true ? '' : answer.reason;
        if (words) {
          targets.refusal = latestSampleArgs;
        }
        showRefusal(words, {
          error: !answer.accepted,
          occurrence: answer.id,
        });
        placeMessage('refusal');
        reveal('refusal');
      }
      return true;
    },
  };
}
