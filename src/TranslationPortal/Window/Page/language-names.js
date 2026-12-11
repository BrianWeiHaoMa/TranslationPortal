'use strict';

// The one place the page turns a language's stored name into words: the names the host sends with every language some
// engine offers (the view's profiles.languages), never a name of the page's own (G4).
function languageWords(languages, code) {
  return languages?.find((language) => language.id === code)?.label ?? String(code || '');
}

// A language's short form on chips: its stored name in capitals.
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
