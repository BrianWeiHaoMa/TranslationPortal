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

// Why an entry was not voiced, as Directions says it on the entry (G18): its outcome stays "Not voiced", and these
// words follow it on the row, in the copy as shown and in what a screen reader is told. An entry that gives no reason,
// or one this page does not know, says "Not voiced" alone.
function transcriptNotVoicedReasonWords(entry) {
  if (entry.outcome !== 'not-voiced') return null;
  switch (entry.notVoicedReason) {
    case 'cancelled': return 'Cancelled';
    case 'lag-limit': return 'Past the lag limit';
    case 'ended': return entry.isTest ? 'Test stopped' : entry.direction === 'outgoing' ? 'Translating stopped' : 'Incoming stopped';
    default: return null;
  }
}

// The mark a headphone test's entry carries (G29).
const transcriptTestWords = 'Test';

function transcriptDirectionWords(entry) {
  return entry.direction === 'outgoing' ? 'Outgoing' : 'Incoming';
}

function transcriptProgressWords(entry) {
  if (entry.outcome) {
    return transcriptOutcomeWords[entry.outcome];
  }
  // Directions says whether the sound is still being captured; the page never guesses it from keys or the meter.
  if (entry.capturing) {
    return 'Capturing';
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
  if (entry.recognized !== null || entry.translated !== null || entry.outcome) return null;
  return entry.capturing ? 'Capturing…' : 'Recognizing…';
}

function transcriptCauseName(failure) {
  return failure.cause.charAt(0).toUpperCase() + failure.cause.slice(1);
}

function transcriptSeconds(milliseconds) {
  return (milliseconds / 1000).toFixed(1) + ' s';
}

function transcriptDelaySeconds(entry) {
  return transcriptSeconds(entry.delayMilliseconds);
}

function transcriptDelayWords(entry) {
  return transcriptDelaySeconds(entry) + ' delay';
}

// One finished outcome as a screen reader says it: direction, a test's mark and the outcome, then what was voiced, cut
// short or heard, in its own language, a failure's cause sentence, or why it was not voiced (G17, G18, G19, G29).
function transcriptOutcomeAnnouncement(entry) {
  const opening = transcriptDirectionWords(entry) + (entry.isTest ? ' test ' : ' ') + transcriptOutcomeWords[entry.outcome].toLowerCase();
  if (entry.outcome === 'failed') {
    return { opening, text: entry.failure?.sentence ?? null, language: null };
  }
  if (entry.outcome === 'not-voiced') {
    return { opening, text: transcriptNotVoicedReasonWords(entry), language: null };
  }
  const part = entry.outcome === 'heard' ? 'recognized' : transcriptVoicedPart(entry);
  return { opening, text: entry[part], language: entry[part + 'Language'] || null };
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
  const reason = transcriptNotVoicedReasonWords(entry);
  lines.push(transcriptProgressWords(entry) + (reason ? ' · ' + reason : '')
    + (entry.delayMilliseconds !== null ? ' · ' + transcriptDelayWords(entry) : ''));
  return lines.join('\n');
}

function transcriptText(entries) {
  return entries.map(transcriptEntryText).join('\n\n');
}

// The copy controls' plain text: an entry's texts with nothing added, each with the language its utterance's stamp
// gives it, recognized then translated; a same-language entry's one text once (G17). A text not yet produced is absent.
function transcriptLanguageLines(entry) {
  const lines = [];
  if (entry.recognized !== null) {
    lines.push({ language: entry.recognizedLanguage || null, text: entry.recognized });
  }
  if (entry.translated !== null && !(isSameLanguageEntry(entry) && entry.translated === entry.recognized)) {
    lines.push({ language: entry.translatedLanguage || null, text: entry.translated });
  }
  return lines;
}

// An entry's plain lines: its texts, then a failed entry's cause sentence (G19); never a label, stage or placeholder.
function transcriptPlainLines(entry) {
  const lines = transcriptLanguageLines(entry).map((line) => line.text);
  if (entry.failure) {
    lines.push(entry.failure.sentence);
  }
  return lines;
}

// The run as plain text: each entry's plain lines, a blank line between entries, entries without text left out.
function transcriptPlainText(entries) {
  return entries.map((entry) => transcriptPlainLines(entry).join('\n')).filter((text) => text !== '').join('\n\n');
}

// One line per entry that has a text in this language, in entry order, whichever of its texts that is; a text the
// engine broke over lines is joined into one, so each entry stays one line.
function transcriptLanguageText(entries, language) {
  return entries.flatMap((entry) => transcriptLanguageLines(entry).filter((line) => line.language === language).slice(0, 1))
    .map((line) => line.text.trim().replace(/\s*[\r\n]+\s*/g, ' ')).join('\n');
}
