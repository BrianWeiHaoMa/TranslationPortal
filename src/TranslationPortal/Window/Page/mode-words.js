'use strict';

// What the call hears in each outgoing mode, in the one phrasing the header and Session's Outgoing box share (G6, G26).
const outgoingModeEffects = {
  'off': 'call hears nothing',
  'pass-through': 'call hears your own voice',
  'translating': 'call hears the translation',
  'translating-own-voice': 'call also hears your own voice',
};

function outgoingModeEffect(mode, carriesOwnVoice) {
  return outgoingModeEffects[mode === 'translating' && carriesOwnVoice ? 'translating-own-voice' : mode];
}

// Who listens on the virtual microphone, as Windows' recording sessions on it hint: a session is not proof of what the
// far end hears, so the words say "listening", never "hears". `unused` (nobody, while Outgoing sends something) is the
// one alarm, and only when the list is known and the virtual microphone works; unknown, missing or off say nothing.
function cableListening(vm, mode) {
  const present = Boolean(vm && vm.present);
  const programs = present && Array.isArray(vm.recordingPrograms) ? vm.recordingPrograms : null;
  const sending = mode === 'translating' || mode === 'pass-through';
  const cable = present ? cableShortName(vm) : '';
  return {
    unused: programs !== null && programs.length === 0 && sending,
    programs: programs ?? [],
    warning: 'no app listening on ' + cable,
    named: programs && programs.length > 0 ? programs.join(', ') + ' listening' : '',
  };
}

// The virtual microphone as a call app lists it (G20), without the driver's own parenthesis: "CABLE Output".
function cableShortName(vm) {
  const name = (vm && (vm.name || vm.says)) || 'the virtual microphone';
  return name.replace(/\s*\([^)]*\)\s*$/, '') || name;
}

// The pending-switch words for Outgoing while engine preparation runs (G5, G17): under a same-language profile nothing
// is translated, matching Incoming's own starting wording.
function outgoingStartingWords(view) {
  const profiles = view?.profiles;
  const profile = profiles?.items?.find((item) => item.id === profiles.selectedId);
  return isSameLanguageProfile(profile) ? 'Starting…' : 'Starting translation…';
}

// The header's Outgoing words: the mode's effect, or while a headphone test is on, which it is only in off (G29), the
// test, which only the user hears; while a switch to Translating waits on preparation, "starting…" (keeping live
// own-voice disclosure in pass-through, G5, G6, G26). No longer than the longest effect, so the header's switches never
// move for it; with nobody listening, the warning, cut short in the header's width and whole in its title.
function outgoingHeaderEffect(mode, carriesOwnVoice, testActive, listening, pending = false) {
  if (pending && mode !== 'translating') {
    return mode === 'pass-through'
      ? 'own voice live · starting…'
      : mode === 'off' && testActive ? 'headphone test · starting…' : 'starting…';
  }
  if (listening?.unused) {
    return outgoingListeningWords(mode, carriesOwnVoice, listening);
  }
  return mode === 'off' && testActive ? 'headphone test · only you hear' : outgoingModeEffect(mode, carriesOwnVoice);
}

// The header's full tooltip for Outgoing: keeps who listens and any unused-cable warning beside a pending start.
function outgoingHeaderTitle(mode, carriesOwnVoice, testActive, listening, pending = false) {
  if (pending && mode === 'pass-through') {
    return capitalized(outgoingListeningWords(mode, carriesOwnVoice, listening)) + ' · starting…';
  }
  const effect = outgoingHeaderEffect(mode, carriesOwnVoice, testActive, listening, pending);
  return capitalized(mode === 'off' ? effect : outgoingListeningWords(mode, carriesOwnVoice, listening));
}

// The same phrase opening a line of its own.
function outgoingModeEffectLine(mode, carriesOwnVoice) {
  return capitalized(outgoingModeEffect(mode, carriesOwnVoice));
}

// The mode's effect as Windows' sessions qualify it: with nobody listening the warning, after the own voice's
// disclosure while that is live (G26), since the own voice is on the virtual microphone whoever listens; otherwise
// the effect, after whoever listens.
function outgoingListeningWords(mode, carriesOwnVoice, listening) {
  if (listening.unused) {
    return mode === 'translating' && carriesOwnVoice ? 'own voice live · ' + listening.warning : listening.warning;
  }
  const effect = outgoingModeEffect(mode, carriesOwnVoice);
  return listening.named && mode !== 'off' ? listening.named + ' · ' + effect : effect;
}

function capitalized(words) {
  return words.charAt(0).toUpperCase() + words.slice(1);
}

// Whether any headphone test runs: the ordinary one, or Match my volume's, which stops after one sentence (G29).
function headphoneTestRuns(view) {
  return Boolean(view?.headphoneTest?.active || view?.volumeMatch?.activeToken);
}

// What runs on the selected engine now, named as the act that would stop it says it (G21): an engine's key or models
// removed take away only what runs on that engine. Pass-through translates nothing, so it never stops.
function engineRunsNow(view, engineName) {
  if (!view || view.engine?.name !== engineName) {
    return [];
  }
  return [
    view.outgoing?.mode === 'translating' && 'Translating',
    view.incoming?.on && 'Incoming',
    view.incoming?.listeningActive && 'Listening',
    headphoneTestRuns(view) && 'the headphone test',
  ].filter(Boolean);
}

// Whether anything of the call runs now: a mode other than off, Incoming, Listening or a headphone test.
function callIsLive(view) {
  return Boolean(view) && ((view.outgoing?.mode ?? 'off') !== 'off' || Boolean(view.incoming?.on)
    || Boolean(view.incoming?.listeningActive) || headphoneTestRuns(view));
}

// " Translating and Incoming will stop.", or nothing when nothing would.
function stopsClause(names) {
  if (names.length === 0) {
    return '';
  }
  const list = names.length === 1 ? names[0] : names.slice(0, -1).join(', ') + ' and ' + names[names.length - 1];
  return ' ' + list.charAt(0).toUpperCase() + list.slice(1) + ' will stop.';
}
