'use strict';

// The Voices view: scrollable stock voice cards per language, in-place state updates preserving
// keyboard focus across choose-voice/sample-voice updates, sample feedback, and Used now summary (G7, G13, G16, G29, P3, P4, N2).
function makeVoicesView(postIntent, makeEl) {
  const title = document.getElementById('voices-title');
  const languages = document.getElementById('voice-languages');
  const status = document.getElementById('voice-sample-status');
  const setback = document.getElementById('voice-sample-setback');
  const setbackTitle = document.getElementById('voice-sample-setback-title');
  const setbackItems = document.getElementById('voice-sample-setback-items');
  const refusal = document.getElementById('voice-sample-refusal');
  const usedNowTitle = document.getElementById('voices-used-now-title');
  const usedOutgoing = document.getElementById('voices-used-outgoing');
  const usedIncoming = document.getElementById('voices-used-incoming');
  const usedEngine = document.getElementById('voices-used-now-engine');

  let shownStructure = '';
  let shownSetback = '';
  let latestSample = null;
  // Map of language code -> Map of voice name -> { row, use, sample, label } for in-place updates.
  const rowsByLanguage = new Map();
  // Intents asked here: a choice's refusal reaches the page's save feedback, a sample's is shown beside the voices.
  const asked = new Set();

  function showLine(line, words) {
    line.textContent = words;
    line.hidden = !words;
  }

  function ask(name, args) {
    if (name === 'sample-voice') {
      showLine(refusal, '');
    }
    const id = postIntent(name, args);
    asked.add(id);
    if (name === 'sample-voice') {
      latestSample = id;
    }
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
    sample.setAttribute('aria-label', 'Sample ' + voice + ' in ' + language.label);
    const playIcon = makeEl('i', 'icon i-play');
    playIcon.setAttribute('aria-hidden', 'true');
    sample.append(playIcon, 'Sample');
    sample.addEventListener('click', () => ask('sample-voice', args));

    const entry = { row, use, sample, label: language.label };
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
      rowsByLanguage.clear();
      title.textContent = 'Voices · ' + engineLabel;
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

    const words = sample?.playing
      ? 'Playing a sample of ' + sample.voice + ' in your headphones'
      : sample ? 'Preparing a sample of ' + sample.voice + '…' : '';
    if (status.textContent !== words) {
      showLine(status, words);
    }

    const setbackKey = JSON.stringify(problem);
    if (setbackKey === shownSetback) {
      return;
    }
    shownSetback = setbackKey;
    setback.hidden = !problem;
    setbackTitle.textContent = problem?.title ?? '';
    setbackItems.replaceChildren(...(problem?.items ?? []).map((item) => {
      const row = makeEl('li', '', item.says + ' ');
      row.append(makeEl('span', 'remedy', item.remedy));
      return row;
    }));
  }

  return {
    show,
    answer(answer) {
      if (!asked.delete(answer.id)) {
        return false;
      }
      if (answer.id === latestSample && !answer.accepted) {
        showLine(refusal, answer.reason);
      }
      return true;
    },
  };
}
