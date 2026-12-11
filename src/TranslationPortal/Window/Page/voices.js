'use strict';

// The Voices view: one language's card at a time under a switcher that puts the governing profiles' languages first with
// their roles, each voice by its readable name (the wire keeps the engine's own), in-place state updates preserving
// keyboard focus across choose-voice/sample-voice updates, the sample in progress on its own row, a sample that could not
// play by its row or, while its language is not shown, above the card, what samples say, and the Used now summary
// (G7, G13, G16, G17, G29, P3, P4, N2).
const VOICE_SAMPLE_FACES = [['', 'i-play', 'Sample'], ['preparing', 'i-clock', 'Preparing…'], ['playing', 'i-headphones', 'Playing']];

function makeVoicesView(postIntent, makeEl) {
  const languages = document.getElementById('voice-languages');
  const usedNowTitle = document.getElementById('voices-used-now-title');
  const usedOutgoing = document.getElementById('voices-used-outgoing');
  const usedIncoming = document.getElementById('voices-used-incoming');
  const usedEngine = document.getElementById('voices-used-now-engine');
  const switcher = makeEl('div', 'voice-language-switch');
  switcher.setAttribute('role', 'group');
  switcher.setAttribute('aria-label', 'Voice language');
  // Messages whose language's card is not shown stand here, between the switcher and the card.
  const aside = makeEl('div', 'voice-switch-messages');
  const cards = makeEl('div', 'voice-language-cards');
  languages.replaceChildren(switcher, aside, cards);
  // Map of language code -> its switcher button.
  const choicesByLanguage = new Map();
  let shownOrder = '';
  // The language whose card shows; until the user picks one, the first in the switcher's order.
  let shownLanguage = null;
  let picked = false;
  // The setback occurrence whose language was last opened for it.
  let openedForSetback = null;

  let shownStructure = '';
  let shownEngine = null;
  let latestSample = null;
  let latestSampleArgs = null;
  let headphonesPresent = true;
  // The row whose Sample control shows the sample in progress; the view's voices.sample alone decides it.
  let sampledEntry = null;
  // Map of language code -> Map of voice name -> { row, use, sample, label } for in-place updates.
  const rowsByLanguage = new Map();
  // Map of language code -> { section, head, hint } of its card.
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
      offerSamples();
    }
  }

  // A row is the target's only when it lists that voice of that engine: another engine can name a voice alike.
  function rowOf(target) {
    return target && target.engine === shownEngine ? rowsByLanguage.get(target.language)?.get(target.voice) ?? null : null;
  }

  function cardOf(target) {
    return target ? cardsByLanguage.get(target.language) ?? cardsByLanguage.values().next().value ?? null : null;
  }

  function isShown(card) {
    return Boolean(card) && !card.section.hidden;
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
    const card = cardOf(target);
    if (!isShown(card)) {
      return choicesByLanguage.get(target?.language) ?? choicesByLanguage.get(shownLanguage) ?? null;
    }
    if (row) {
      return row.sample;
    }
    return [...card.section.querySelectorAll('button')].find((control) => !control.disabled && !control.hidden && !control.closest('.voice-sample-message')) ?? null;
  }

  // By the voice's row when it is listed, otherwise at the head of its language's card; above the card while that
  // language's card is not the one shown, so it is never out of sight.
  function placeMessage(kind) {
    const panel = panels[kind];
    const target = panel.hidden ? null : targets[kind];
    const owner = cardOf(target);
    const elsewhere = Boolean(owner) && !isShown(owner);
    const row = elsewhere ? null : rowOf(target);
    const card = row || elsewhere ? null : owner;
    const slot = slots[kind];
    if (elsewhere) {
      if (panel.parentElement !== aside) {
        aside.append(panel);
      }
      slot.remove();
      return;
    }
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
    offerSample(entry);
    entry.sample.setAttribute('aria-label', state === 'playing'
      ? 'Playing a sample of ' + entry.name + ' in ' + entry.label + ' in your headphones'
      : state === 'preparing' ? 'Preparing a sample of ' + entry.name + ' in ' + entry.label : 'Sample ' + entry.name + ' in ' + entry.label);
  }

  // A Sample takes no click without the headphones it plays in, nor while its own sample is being prepared. It stays
  // focusable, so a press that changes this keeps the focus where it was.
  function offerSample(entry) {
    const preparing = entry.sample.dataset.state === 'preparing' || (asked.has(latestSample) && sameVoice(latestSampleArgs, entry.target));
    entry.sample.setAttribute('aria-disabled', String(!headphonesPresent || preparing));
  }

  function offerSamples() {
    for (const voiceMap of rowsByLanguage.values()) {
      for (const entry of voiceMap.values()) {
        offerSample(entry);
      }
    }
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

  function applyRowState(entry, inUse) {
    const wasFocused = document.activeElement === entry.use;
    entry.row.classList.toggle('is-selected', inUse);
    entry.use.hidden = inUse;
    entry.inUse.hidden = !inUse;
    // The chosen voice's Use gives way to words, which take no focus: focus moves to this voice's Sample, not the body.
    if (wasFocused && inUse) {
      entry.sample.focus({ preventScroll: true });
    }
  }

  function shownName(language, voice) {
    return language.names?.[voice] ?? { name: voice, detail: null };
  }

  function buildVoiceRow(engine, language, voice, voiceMap) {
    const suffix = language.language + '-' + encodeURIComponent(voice);
    const { name, detail } = shownName(language, voice);
    const row = makeEl('li', 'voice-row');
    const description = makeEl('div', 'voice-description');
    const nameLine = makeEl('div', 'voice-name-line');
    const nameText = makeEl('span', 'voice-name', name);
    nameText.title = name;
    nameLine.append(nameText);
    if (voice === language.default) {
      nameLine.append(makeEl('span', 'tag is-local', 'Default'));
    }
    description.append(nameLine);
    if (detail) {
      const detailText = makeEl('span', 'voice-detail', detail);
      detailText.title = detail;
      description.append(detailText);
    }

    const args = { engine, language: language.language, voice };
    const use = makeEl('button', 'btn btn-small voice-use', 'Use');
    use.type = 'button';
    use.id = 'use-voice-' + suffix;
    use.setAttribute('aria-label', 'Use ' + name + ' for ' + language.label);
    use.addEventListener('click', () => ask('choose-voice', args));
    const inUse = makeEl('span', 'is-selected-badge voice-in-use', 'In use');
    inUse.id = 'in-use-voice-' + suffix;
    const choice = makeEl('span', 'voice-choice');
    choice.append(use, inUse);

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
    sample.addEventListener('click', () => {
      // Without headphones a sample can only be refused, and one being prepared is already asked for (G29).
      if (sample.getAttribute('aria-disabled') === 'true') {
        return;
      }
      ask('sample-voice', args);
    });

    const entry = { row, use, inUse, sample, voice, name, label: language.label, target: args };
    setSampleState(entry, '');
    voiceMap.set(voice, entry);
    applyRowState(entry, voice === language.inUse);

    const controls = makeEl('div', 'voice-controls');
    controls.append(choice, sample);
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
    const hint = makeEl('p', 'hint voice-sample-hint');
    hint.id = section.id + '-sample-hint';
    cardsByLanguage.set(language.language, { section, head, hint });

    const voiceMap = new Map();
    rowsByLanguage.set(language.language, voiceMap);
    const list = makeEl('ul', 'voice-list');
    list.append(...language.voices.map((voice) => buildVoiceRow(engine, language, voice, voiceMap)));
    section.append(head, hint, list);
    return section;
  }

  // What every sample in the language says: the latest test voiced whole in it that this engine may say, or a stock sentence.
  function sayHint(card, language) {
    card.hint.textContent = language.testText
      ? 'Samples say your last test in ' + language.label + ': \u201c' + language.testText + '\u201d'
      : 'Samples say a short stock sentence until a test in headphones is voiced in ' + language.label + '.';
  }

  function renderSwitcher(catalogue, profiles) {
    const order = voiceLanguageOrder(catalogue, profiles);
    const key = JSON.stringify(order.map(({ language, role }) => [language.language, language.label, role]));
    if (key !== shownOrder) {
      shownOrder = key;
      const focused = [...choicesByLanguage.entries()].find(([, button]) => button === document.activeElement)?.[0];
      choicesByLanguage.clear();
      switcher.replaceChildren(...order.map(({ language, role }) => {
        const button = makeEl('button', 'voice-language-choice');
        button.type = 'button';
        button.id = 'voice-language-' + language.language;
        button.dataset.language = language.language;
        button.append(makeEl('span', 'voice-language-name', language.label));
        if (role) {
          button.append(makeEl('span', 'voice-language-role', '· ' + role));
        }
        button.addEventListener('click', () => pickLanguage(language.language));
        choicesByLanguage.set(language.language, button);
        return button;
      }));
      choicesByLanguage.get(focused)?.focus({ preventScroll: true });
    }
    if (!picked || !choicesByLanguage.has(shownLanguage)) {
      shownLanguage = order[0]?.language.language ?? null;
    }
  }

  function showLanguage() {
    for (const [code, button] of choicesByLanguage) {
      button.setAttribute('aria-pressed', String(code === shownLanguage));
    }
    for (const [code, card] of cardsByLanguage) {
      card.section.hidden = code !== shownLanguage;
    }
  }

  function pickLanguage(code) {
    if (!choicesByLanguage.has(code)) {
      return;
    }
    picked = true;
    shownLanguage = code;
    showLanguage();
    placeMessage('setback');
    placeMessage('refusal');
  }

  // A message newly arrived about a voice of another language, while the view is out of sight, opens that language, so
  // it is read by its voice; in sight, it stands above the card instead, moving nothing the user is looking at.
  function openForMessage(target) {
    if (target && target.engine === shownEngine && target.language !== shownLanguage && cardsByLanguage.has(target.language)
      && languages.closest('[hidden]')) {
      pickLanguage(target.language);
    }
  }

  // Each Used now line's button, kept across views so nothing moves or loses focus when only its words change.
  const usedLinks = new Map();

  // One direction's line: the language and the voice it is voiced in, a button opening that language; or why none.
  function describeDirectionVoice(line, profile, languageCode, voices, separate, voiced) {
    let words;
    let opens = null;
    const entry = voices.languages.find((language) => language.language === languageCode);
    if (!profile) {
      words = 'No profile selected';
    } else if (!voiced) {
      words = 'Not voiced · shown in the transcript';
    } else if (entry) {
      words = entry.label + ' · ' + shownName(entry, entry.inUse).name;
      opens = entry.language;
    } else {
      words = languageCode + ' · not offered by ' + voices.engineLabel;
    }
    if (profile && separate) {
      words += ' (' + profile.name + ')';
    }
    if (!usedLinks.has(line)) {
      const button = makeEl('button', 'voices-used-link');
      button.type = 'button';
      button.addEventListener('click', () => pickLanguage(button.dataset.language));
      usedLinks.set(line, button);
    }
    const button = usedLinks.get(line);
    if (opens) {
      button.dataset.language = opens;
      button.textContent = words;
      if (line.firstChild !== button || line.childNodes.length !== 1) {
        line.replaceChildren(button);
      }
    } else if (line.textContent !== words || line.firstChild === button) {
      line.replaceChildren(words);
    }
  }

  function renderUsedNow(voices, profiles, headphones) {
    const { outgoing, incoming, separate } = voiceProfilesGoverning(profiles);
    usedNowTitle.textContent = !outgoing || separate ? 'Used now' : 'Used now, with ' + outgoing.name;
    // Outgoing voices in callLanguage; Incoming voices in userLanguage (G16), except under a same-language profile (G13).
    describeDirectionVoice(usedOutgoing, outgoing, outgoing?.callLanguage, voices, separate, true);
    describeDirectionVoice(usedIncoming, incoming, incoming?.userLanguage, voices, separate, !isSameLanguageProfile(incoming));
    usedEngine.textContent = 'These are ' + voices.engineLabel + "'s voices; each engine has its own. Samples play in your headphones only."
      + (headphonesPresent ? '' : ' ' + unreadyDeviceWords(headphones, 'headphones'));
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
      aside.replaceChildren();
      rowsByLanguage.clear();
      cardsByLanguage.clear();
      cards.replaceChildren(...catalogue.map((language) => buildLanguageCard(engine, language)));
    } else {
      // Update inUse states in place without replacing DOM nodes so keyboard focus survives choose-voice and sample-voice updates.
      for (const language of catalogue) {
        const voiceMap = rowsByLanguage.get(language.language);
        if (!voiceMap) {
          continue;
        }
        for (const [voice, entry] of voiceMap) {
          applyRowState(entry, voice === language.inUse);
        }
      }
    }
    for (const language of catalogue) {
      sayHint(cardsByLanguage.get(language.language), language);
    }
    renderSwitcher(catalogue, view.profiles);
    showLanguage();

    headphonesPresent = view.headphones?.present !== false;
    renderUsedNow(voices, view.profiles, view.headphones);

    showSampleState(sample ?? null);
    offerSamples();
    if (sample && sameVoice(sample, revealing)) {
      revealing = null;
    }
    // The view carries a setback only for the engine whose voices it lists. A cleared one keeps its target, so a
    // retry that clears it still returns focus to its voice.
    if (problem) {
      targets.setback = { engine, language: problem.language, voice: problem.voice };
      if (openedForSetback !== problem.occurrence) {
        openedForSetback = problem.occurrence;
        openForMessage(targets.setback);
      }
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
        offerSamples();
        const words = answer.coveredBySetback === true ? '' : answer.reason;
        if (words) {
          targets.refusal = latestSampleArgs;
          openForMessage(targets.refusal);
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
