'use strict';

// The Outgoing card's word that the newest outgoing utterance, a headphone test's included, had no words (G19). Directions
// says so in the view until the next outgoing utterance begins; the page infers it from nothing. Empty while a capture
// is under way, whose own line the card shows.
function noSpeechHeardLine(view, capturing) {
  return !capturing && view.outgoing?.noSpeechHeard ? 'No speech heard' : '';
}
