'use strict';

// The Voices view's language order and the profiles it comes from (G13, G16, G17), apart from the view that draws it.

// Who governs each direction (G16): the incoming direction's own profile, or else the one selected.
function voiceProfilesGoverning(profiles) {
  const items = profiles?.items ?? [];
  const outgoing = items.find((p) => p.id === profiles?.selectedId) ?? null;
  const incoming = (profiles?.incomingId ? items.find((p) => p.id === profiles.incomingId) : null) ?? outgoing;
  return { outgoing, incoming, separate: Boolean(profiles?.incomingId && incoming && outgoing && incoming.id !== outgoing.id) };
}

// The switcher's order: the language the call hears you in, then the one you hear the call in, then the governing
// profiles' other languages, then the rest in the engine's order. Under a same-language incoming profile the call is
// shown, not voiced (G13), so its language takes no role.
function voiceLanguageOrder(catalogue, profiles) {
  const { outgoing, incoming } = voiceProfilesGoverning(profiles);
  const roles = new Map();
  const order = [];
  const add = (code, role) => {
    if (!code || !catalogue.some((language) => language.language === code)) {
      return;
    }
    if (role) {
      const before = roles.get(code);
      roles.set(code, before && before !== role ? 'both directions' : role);
    }
    if (!order.includes(code)) {
      order.push(code);
    }
  };
  add(outgoing?.callLanguage, 'the call hears you');
  if (incoming && !isSameLanguageProfile(incoming)) {
    add(incoming.userLanguage, 'you hear the call');
  }
  for (const profile of [outgoing, incoming]) {
    add(profile?.userLanguage, null);
    add(profile?.callLanguage, null);
  }
  for (const language of catalogue) {
    add(language.language, null);
  }
  return order.map((code) => ({ language: catalogue.find((each) => each.language === code), role: roles.get(code) ?? null }));
}
