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

// The same phrase opening a line of its own.
function outgoingModeEffectLine(mode, carriesOwnVoice) {
  const words = outgoingModeEffect(mode, carriesOwnVoice);
  return words.charAt(0).toUpperCase() + words.slice(1);
}
