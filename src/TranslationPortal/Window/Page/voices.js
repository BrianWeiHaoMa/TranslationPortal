'use strict';

// The Voices view: the selected engine's voices for each language, the one in use, choosing one, and its samples.
function makeVoicesView(postIntent) {
  const title = document.getElementById('voices-title');
  const languages = document.getElementById('voice-languages');
  const status = document.getElementById('voice-sample-status');
  const setback = document.getElementById('voice-sample-setback');
  const setbackTitle = document.getElementById('voice-sample-setback-title');
  const setbackItems = document.getElementById('voice-sample-setback-items');
  const refusal = document.getElementById('voice-sample-refusal');
  let shownCatalogue;
  let shownSetback;
  let latestSample;
  // Intents asked here: a choice's refusal reaches the page's save feedback, a sample's is shown beside the voices.
  const asked = new Set();

  function element(tag, className, words) {
    const node = document.createElement(tag);
    node.className = className;
    node.textContent = words;
    return node;
  }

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

  function voiceRow(engine, language, voice) {
    const suffix = language.language + '-' + encodeURIComponent(voice);
    const row = element('li', 'voice-row', '');
    const description = element('div', 'voice-description', '');
    description.append(element('span', '', voice));
    if (voice === language.default) {
      description.append(element('span', 'tag is-local', 'Default'));
    }

    const args = { engine, language: language.language, voice };
    const inUse = voice === language.inUse;
    const use = element('input', 'button', '');
    use.type = 'button';
    use.id = 'use-voice-' + suffix;
    use.value = inUse ? 'In use' : 'Use';
    use.setAttribute('aria-pressed', String(inUse));
    use.setAttribute('aria-label', inUse ? voice + ' in use for ' + language.label : 'Use ' + voice + ' for ' + language.label);
    use.disabled = inUse;
    use.addEventListener('click', () => ask('choose-voice', args));

    const sample = element('button', 'button', 'Sample');
    sample.type = 'button';
    sample.id = 'sample-voice-' + suffix;
    sample.setAttribute('aria-label', 'Sample ' + voice + ' in ' + language.label);
    sample.addEventListener('click', () => ask('sample-voice', args));

    const controls = element('div', 'voice-controls', '');
    controls.append(use, sample);
    row.append(description, controls);
    return row;
  }

  function languageCard(engine, language) {
    const section = element('section', 'voice-language', '');
    section.id = 'voices-' + language.language;
    const heading = element('h2', '', language.label);
    heading.id = section.id + '-title';
    section.setAttribute('aria-labelledby', heading.id);
    const list = element('ul', 'voice-list', '');
    list.append(...language.voices.map((voice) => voiceRow(engine, language, voice)));
    section.append(heading, list);
    return section;
  }

  function show(voices) {
    if (!voices) {
      return;
    }
    const { engine, engineLabel, languages: catalogue, sample, setback: problem } = voices;
    const catalogueKey = JSON.stringify([engine, engineLabel, catalogue]);
    // Full view messages can arrive while a voice button has focus.
    if (catalogueKey !== shownCatalogue) {
      shownCatalogue = catalogueKey;
      title.textContent = 'Voices · ' + engineLabel;
      languages.replaceChildren(...catalogue.map((language) => languageCard(engine, language)));
    }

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
      const row = element('li', '', item.says + ' ');
      row.append(element('span', 'remedy', item.remedy));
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
