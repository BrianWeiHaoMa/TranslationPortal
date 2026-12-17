'use strict';

// The page's one place for profile name normalization, distinct new-profile name suggestions, and disambiguated
// labels when two or more saved profiles share the same HTML-whitespace-normalized name and language pair (G16).

// Collapses Unicode whitespace runs and trims ends, matching HTML rendering and SettingsComparison.
function normalizeProfileName(name) {
  return String(name ?? '').trim().replace(/\s+/g, ' ');
}

// Suggests `<User> → <Call>` when unused, or `<User> → <Call> (2)`, `(3)`, … when that name (or earlier numbers)
// already exists under HTML-whitespace-collapsed comparison (G16).
function suggestDistinctProfileName(items, baseName) {
  if (!baseName) {
    return '';
  }
  const taken = new Set((items ?? []).map((profile) => normalizeProfileName(profile.name)));
  if (!taken.has(normalizeProfileName(baseName))) {
    return baseName;
  }
  let number = 2;
  while (taken.has(normalizeProfileName(baseName + ' (' + number + ')'))) {
    number++;
  }
  return baseName + ' (' + number + ')';
}

// Maps each profile id in `items` to its display label: the profile's own name when its HTML-whitespace-normalized
// name and language pair are unique, or `<name> #1`, `<name> #2`, … in list order when two or more collide (G16).
// Reserves existing names across all pairs so generated suffixes never collide with another profile in confirmations.
function profileDisplayLabels(items) {
  const labels = new Map();
  const list = items ?? [];
  const groups = new Map();
  const usedNames = new Set();
  for (const profile of list) {
    const normalized = normalizeProfileName(profile.name);
    usedNames.add(normalized);
    const groupKey = normalized + '\0' + profile.userLanguage + '\0' + profile.callLanguage;
    let group = groups.get(groupKey);
    if (!group) {
      group = [];
      groups.set(groupKey, group);
    }
    group.push(profile);
  }
  for (const group of groups.values()) {
    if (group.length === 1) {
      labels.set(group[0].id, group[0].name);
      continue;
    }
    let number = 1;
    for (const profile of group) {
      const base = profile.name.trim();
      while (usedNames.has(normalizeProfileName(base + ' #' + number))) {
        number++;
      }
      const label = base + ' #' + number;
      labels.set(profile.id, label);
      usedNames.add(normalizeProfileName(label));
      number++;
    }
  }
  return labels;
}

function profileDisplayLabel(items, profile) {
  if (!profile) {
    return '';
  }
  return profileDisplayLabels(items).get(profile.id) ?? profile.name;
}
