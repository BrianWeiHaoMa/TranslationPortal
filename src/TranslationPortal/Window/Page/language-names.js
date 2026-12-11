'use strict';

// The one place the page turns a language's stored name into words: the names the host sends with every language some
// engine offers (the view's profiles.languages), never a name of the page's own (G4).
function languageWords(languages, code) {
  return languages?.find((language) => language.id === code)?.label ?? String(code || '');
}

// A language's short form on chips: its stored name in capitals.
// The languages an engine offers, by name in its own order: one list wherever an engine's languages are shown.
function engineLanguageList(languages, codes) {
  return codes.map((code) => languageWords(languages, code)).join(', ');
}

function languageChipCode(code) {
  return String(code || '').toUpperCase();
}

// Which engine offers each chosen language the selected engine lacks, in the host's names for both: one sentence per
// offering engine, or '' when the selected engine offers every chosen language.
function lackingLanguagesWords(languages, engineLanguages, selectedEngine, chosen) {
  const selected = engineLanguages.find((engine) => engine.name === selectedEngine);
  const byEngine = new Map();
  for (const code of new Set(chosen)) {
    const language = languages.find((each) => each.id === code);
    const offering = language && language.offered === false
      ? engineLanguages.find((engine) => engine.name !== selectedEngine && engine.languages.includes(code)) : null;
    if (offering) {
      byEngine.set(offering.label, [...(byEngine.get(offering.label) ?? []), language.label]);
    }
  }
  return [...byEngine].map(([engine, names]) => engine + ' offers ' + names.join(' and ')
    + (selected ? '; ' + selected.label + ' does not.' : '.')).join(' ');
}

// What a route ('outgoing', 'incoming' or 'listening') lacks of its governing profile's languages under the selected
// engine, from the host's view: the languages in words, the short form every page surface says ("Local engine lacks
// Korean"), and the engine offering them by the host's name and label, both null when none does; null while the route
// lacks none. The page's one home for the lack `engine-language`.
function languageLackOf(view, route) {
  const lack = view?.languageLacks?.[route];
  if (!lack) return null;
  const names = lack.languages.map((language) => languageWords(lack.languages, language.id));
  const words = names.length < 2 ? names.join('') : names.slice(0, -1).join(', ') + ' and ' + names.at(-1);
  const offering = (view.engines ?? []).find((engine) => engine.name === lack.offeredBy) ?? null;
  return { words, lacks: view.engine.label + ' lacks ' + words, offeredBy: offering?.name ?? null, offeredByLabel: offering?.label ?? null };
}
