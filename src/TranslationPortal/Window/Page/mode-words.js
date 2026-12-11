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

// The header's Outgoing words: the mode's effect, or while a headphone test is on, which it is only in off (G29), the
// test, which only the user hears. No longer than the longest effect, so the header's switches never move for it.
function outgoingHeaderEffect(mode, carriesOwnVoice, testActive) {
  return mode === 'off' && testActive ? 'headphone test · only you hear' : outgoingModeEffect(mode, carriesOwnVoice);
}

// The same phrase opening a line of its own.
function outgoingModeEffectLine(mode, carriesOwnVoice) {
  const words = outgoingModeEffect(mode, carriesOwnVoice);
  return words.charAt(0).toUpperCase() + words.slice(1);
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
    view.headphoneTest?.active && 'the headphone test',
  ].filter(Boolean);
}

// Whether anything of the call runs now: a mode other than off, Incoming, Listening or a headphone test.
function callIsLive(view) {
  return Boolean(view) && ((view.outgoing?.mode ?? 'off') !== 'off' || Boolean(view.incoming?.on)
    || Boolean(view.incoming?.listeningActive) || Boolean(view.headphoneTest?.active));
}

// " Translating and Incoming will stop.", or nothing when nothing would.
function stopsClause(names) {
  if (names.length === 0) {
    return '';
  }
  const list = names.length === 1 ? names[0] : names.slice(0, -1).join(', ') + ' and ' + names[names.length - 1];
  return ' ' + list.charAt(0).toUpperCase() + list.slice(1) + ' will stop.';
}
