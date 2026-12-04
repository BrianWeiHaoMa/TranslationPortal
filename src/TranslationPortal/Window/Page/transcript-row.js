'use strict';

// One transcript entry's row, in every form it takes (Session's wide and narrow panes, the dock on other views): its
// direction, its texts each marked with the language they are in, and one line holding its outcome or stage, its delay
// and its Copy icon (G18). Its words come from transcript-text.js; page.js puts the row in the document.
function buildTranscriptRow(entry, copyText, copy, makeEl) {
  function makeIcon(name) {
    const el = makeEl('i', 'icon ' + name);
    el.setAttribute('aria-hidden', 'true');
    return el;
  }

  const id = 'entry-' + entry.number;
  const isOut = entry.direction === 'outgoing';
  const row = makeEl('li', 'entry ' + (isOut ? 'out' : 'in') + (entry.outcome ? '' : ' is-active'));
  row.id = id;
  row.dataset.number = String(entry.number);
  row.dataset.revision = String(entry.revision);
  const dir = makeEl('div', 'entry-dir');
  const dirWords = makeEl('span', 'entry-dir-words');
  dirWords.append(makeIcon(isOut ? 'i-out' : 'i-in'), transcriptDirectionWords(entry));
  dir.append(dirWords);
  // The test mark sits with the direction, which it qualifies, so the outcome line never has to hold it.
  if (entry.isTest) {
    const test = makeEl('span', 'test-marker', transcriptTestWords);
    test.id = id + '-test';
    dir.append(test);
  }
  row.append(dir);

  const texts = makeEl('div', 'entry-texts');
  // Each text is in its own language (the utterance's stamp), so CJK text takes that language's glyph shapes (G4).
  for (const [part, text, language] of [
    ['recognized', entry.recognized, entry.recognizedLanguage],
    ['translated', entry.translated, entry.translatedLanguage]]) {
    if (text !== null) {
      // page.js reveals the voiced line before it acknowledges the entry (G18).
      const line = makeEl('p', 'line ' + part + (part === transcriptVoicedPart(entry) ? ' voiced-text' : ''), text);
      line.id = id + '-' + part;
      if (language) {
        line.lang = language;
      }
      texts.append(line);
    }
  }
  const placeholder = transcriptPlaceholderWords(entry);
  if (placeholder) {
    const waiting = makeEl('p', 'entry-placeholder', placeholder);
    waiting.id = id + '-placeholder';
    texts.append(waiting);
  }
  if (entry.failure) {
    const causeName = makeEl('p', 'cause-name', transcriptCauseName(entry.failure));
    causeName.id = id + '-cause-name';
    const causeRow = makeEl('p', 'cause-row');
    const cause = makeEl('span', 'cause', entry.failure.sentence);
    cause.id = id + '-cause';
    causeRow.append(makeIcon('i-alert'), cause);
    texts.append(causeName, causeRow);
  }
  row.append(texts);

  const meta = makeEl('div', 'entry-meta');
  const outcomeKind = entry.outcome || 'pending';
  const outcome = makeEl('span', 'outcome ' + outcomeKind);
  const outcomeIcon = outcomeKind === 'voiced' ? 'i-check'
    : outcomeKind === 'heard' ? 'i-ear'
    : (outcomeKind === 'cut-short' || outcomeKind === 'failed') ? 'i-alert'
    : null;
  if (outcomeIcon) {
    outcome.append(makeIcon(outcomeIcon));
  }
  const outcomeText = makeEl('span', null, transcriptProgressWords(entry));
  outcomeText.id = id + '-outcome';
  outcome.append(outcomeText);
  meta.append(outcome);
  if (entry.delayMilliseconds !== null) {
    const delay = makeEl('span', 'delay');
    const delayText = makeEl('span', null, transcriptDelayWords(entry));
    delayText.id = id + '-delay';
    delay.append(makeIcon('i-clock'), delayText);
    meta.append(delay);
  }
  // Keep the button a pending clipboard write will report to when this entry gains a revision.
  if (!copy) {
    copy = makeEl('button', 'btn btn-small btn-ghost entry-copy');
    copy.type = 'button';
    copy.id = id + '-copy';
    copy.dataset.copyAction = 'Copy this entry';
    copy.setAttribute('aria-label', copy.dataset.copyAction);
    copy.title = copy.dataset.copyAction;
    copy.append(makeIcon('i-copy'));
  }
  copy.onclick = () => copyText(copy, transcriptEntryText(entry));
  meta.append(copy);
  row.append(meta);
  return row;
}
