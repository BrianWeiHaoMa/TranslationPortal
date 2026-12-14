'use strict';

// A language card's filter bar in the Voices view, for a card with more voices than a glance takes in: Accent chips
// while its voices carry more than one accent the page recognizes, Voice chips while they carry more than one gender,
// and a search over each voice's shown name and description (G7, G29, P3, P4). Rows are hidden in place, never rebuilt,
// so focus, In use, a sample's state and a message keep their elements. Each card's filter is kept by engine and
// language, so a rebuilt card or a language switched away and back shows the voices it showed.
const VOICE_FILTERS_ABOVE = 6;
const VOICE_FILTER_ACCENTS = [['american', 'American'], ['british', 'British']];
const VOICE_FILTER_GENDERS = [['female', 'Female'], ['male', 'Male']];
const voiceFilterStates = new Map();

// The recognized accent and gender among the words of a voice's description ("British · male", "Warm · female"); a
// style word is neither.
function voiceFilterTraits(detail) {
  const words = (detail ?? '').split(' · ').map((word) => word.trim().toLowerCase());
  const among = (choices) => choices.map(([value]) => value).find((value) => words.includes(value)) ?? null;
  return { accent: among(VOICE_FILTER_ACCENTS), gender: among(VOICE_FILTER_GENDERS) };
}

// One labelled chip group, All first, each chip calling pick with its value; null with fewer than two choices.
function makeVoiceFilterChips(makeEl, idPrefix, kind, title, choices, pick) {
  if (choices.length < 2) {
    return null;
  }
  const group = makeEl('div', 'voice-filter-group');
  const name = makeEl('span', 'voice-filter-label', title);
  name.id = idPrefix + '-' + kind + '-label';
  const set = makeEl('span', 'segmented small');
  set.setAttribute('role', 'group');
  set.setAttribute('aria-labelledby', name.id);
  const chips = [['all', 'All'], ...choices].map(([value, words]) => {
    const chip = makeEl('button', 'seg', words);
    chip.type = 'button';
    chip.id = idPrefix + '-' + kind + '-' + value;
    chip.dataset.value = value;
    chip.addEventListener('click', () => pick(value));
    return chip;
  });
  set.append(...chips);
  group.append(name, set);
  return { group, chips };
}

// entries: each voice's { row, name, detail } in the card's order. count: the card's voice count, which says how many
// show while a filter holds. onChange: called after rows were shown or hidden. Returns the nodes to place above and
// below the list (none for a short card) and reveal(entry), which shows every voice when that entry's row is hidden
// and says whether it did.
function makeVoiceFilters(makeEl, { key, idPrefix, label, entries, count, onChange }) {
  if (entries.length <= VOICE_FILTERS_ABOVE) {
    return { above: [], below: [], reveal: () => false };
  }
  const traits = entries.map((entry) => voiceFilterTraits(entry.detail));
  const state = voiceFilterStates.get(key) ?? { accent: 'all', gender: 'all', query: '' };
  voiceFilterStates.set(key, state);
  const total = count.textContent;
  count.setAttribute('aria-live', 'polite');

  const bar = makeEl('div', 'voice-filters');
  const groups = {};
  for (const [kind, title, choices] of [['accent', 'Accent', VOICE_FILTER_ACCENTS], ['gender', 'Voice', VOICE_FILTER_GENDERS]]) {
    const offered = choices.filter(([value]) => traits.some((each) => each[kind] === value));
    const made = makeVoiceFilterChips(makeEl, idPrefix, kind, title, offered, (value) => {
      state[kind] = value;
      apply();
    });
    // A choice this card does not offer (kept from another build of it) filters nothing.
    if (!made || !offered.some(([value]) => value === state[kind])) {
      state[kind] = 'all';
    }
    if (made) {
      groups[kind] = made.chips;
      bar.append(made.group);
    }
  }

  const search = makeEl('input', 'input voice-filter-search');
  search.type = 'search';
  search.id = idPrefix + '-filter';
  search.placeholder = 'Filter by name or style…';
  search.autocomplete = 'off';
  search.spellcheck = false;
  search.setAttribute('aria-label', 'Filter ' + label + ' voices by name or style');
  search.value = state.query;
  search.addEventListener('input', () => {
    state.query = search.value;
    apply();
  });
  bar.append(search);

  const empty = makeEl('p', 'voice-filter-empty');
  const showAll = makeEl('button', 'btn btn-small', 'Show all');
  showAll.type = 'button';
  showAll.id = idPrefix + '-show-all';
  empty.append(makeEl('span', '', 'No voices match that filter.'), showAll);
  showAll.addEventListener('click', () => {
    clear();
    search.focus({ preventScroll: true });
  });

  function clear() {
    Object.assign(state, { accent: 'all', gender: 'all', query: '' });
    search.value = '';
    apply();
  }

  function apply(notify = true) {
    const query = state.query.trim().toLowerCase();
    let shown = 0;
    entries.forEach((entry, index) => {
      const matches = (state.accent === 'all' || traits[index].accent === state.accent)
        && (state.gender === 'all' || traits[index].gender === state.gender)
        && (!query || (entry.name + ' ' + (entry.detail ?? '')).toLowerCase().includes(query));
      entry.row.hidden = !matches;
      shown += matches ? 1 : 0;
    });
    for (const [kind, chips] of Object.entries(groups)) {
      for (const chip of chips) {
        chip.setAttribute('aria-pressed', String(chip.dataset.value === state[kind]));
      }
    }
    count.textContent = shown < entries.length ? shown + ' of ' + entries.length + ' voices' : total;
    empty.hidden = shown > 0;
    // A control whose row the filter just hid gives its focus to the search, which is never hidden.
    if (bar.isConnected && document.activeElement?.closest('.voice-row[hidden], .voice-filter-empty[hidden]')) {
      search.focus({ preventScroll: true });
    }
    if (notify) {
      onChange();
    }
  }

  apply(false);
  return {
    above: [bar],
    below: [empty],
    reveal(entry) {
      if (!entry?.row.hidden) {
        return false;
      }
      clear();
      return true;
    },
  };
}
