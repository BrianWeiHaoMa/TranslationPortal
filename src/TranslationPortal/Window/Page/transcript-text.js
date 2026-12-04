'use strict';

// The words a transcript entry is shown in, and the same words as the text the copy controls put on the clipboard
// (G18): the clipboard text says what the entry shows and nothing else, its texts exactly as the host sent them.

const transcriptOutcomeWords = {
  'voiced': 'Voiced',
  'cut-short': 'Cut short',
  'not-voiced': 'Not voiced',
  'heard': 'Heard',
  'failed': 'Failed',
};

// The mark a headphone test's entry carries (G29).
const transcriptTestWords = 'Test';

function transcriptDirectionWords(entry) {
  return entry.direction === 'outgoing' ? 'Outgoing' : 'Incoming';
}

function transcriptProgressWords(entry) {
  if (entry.outcome) {
    return transcriptOutcomeWords[entry.outcome];
  }
  if (entry.delayMilliseconds !== null) {
    return 'Voicing';
  }
  if (entry[transcriptVoicedPart(entry)] !== null) {
    return 'Waiting to be voiced';
  }
  return entry.recognized !== null ? 'Translating' : 'Recognizing';
}

// Which of an entry's texts is the one voiced: its translation, or for an outgoing entry under a same-language profile
// its recognized text, since nothing is translated (G17, G18). An incoming one there is heard, never voiced.
function transcriptVoicedPart(entry) {
  return entry.direction === 'outgoing' && isSameLanguageEntry(entry) ? 'recognized' : 'translated';
}

// Shown where the texts will be while an utterance has neither text nor outcome; never copied, since it is not a text.
function transcriptPlaceholderWords(entry) {
  return entry.recognized === null && entry.translated === null && !entry.outcome ? 'Recognizing…' : null;
}

function transcriptCauseName(failure) {
  return failure.cause.charAt(0).toUpperCase() + failure.cause.slice(1);
}

function transcriptDelayWords(entry) {
  return (entry.delayMilliseconds / 1000).toFixed(1) + ' s delay';
}

function transcriptEntryText(entry) {
  const lines = [transcriptDirectionWords(entry) + (entry.isTest ? ' · ' + transcriptTestWords : '')];
  if (entry.recognized !== null) {
    lines.push('Recognized: ' + entry.recognized);
  }
  if (entry.translated !== null) {
    lines.push('Translated: ' + entry.translated);
  }
  if (entry.failure) {
    lines.push(transcriptCauseName(entry.failure) + ': ' + entry.failure.sentence);
  }
  lines.push(transcriptProgressWords(entry) + (entry.delayMilliseconds !== null ? ' · ' + transcriptDelayWords(entry) : ''));
  return lines.join('\n');
}

function transcriptText(entries) {
  return entries.map(transcriptEntryText).join('\n\n');
}
