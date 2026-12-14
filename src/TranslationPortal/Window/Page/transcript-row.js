'use strict';

// One transcript entry's row, in every form it takes (Session's wide and narrow panes, the dock on other views): its
// direction, its texts each marked with the language they are in, its outcome or stage with its delay, its Replay
// (transcript-replay.js) and its Copy icon (G18). Narrow, the outcome, delay, Replay and Copy share one line; wide,
// transcript.css puts the outcome and delay under the direction and Copy, with Replay under it, in a column of its own. Its words come from transcript-text.js, its Copy from
// transcript-copy.js and its delay from transcript-delay.js (each keeps one button per entry across revisions, taken
// from the entry's previous row); page.js puts the row in the document.
function buildTranscriptRow(entry, controls, previous, makeEl) {
  function makeIcon(name) {
    const el = makeEl('i', 'icon ' + name);
    el.setAttribute('aria-hidden', 'true');
    return el;
  }

  const id = 'entry-' + entry.number;
  const isOut = entry.direction === 'outgoing';
  // Text the call never heard (failed, not voiced) is drawn apart from text it did (G18), in every form of the row.
  const unvoiced = entry.outcome === 'failed' || entry.outcome === 'not-voiced';
  const row = makeEl('li', 'entry ' + (isOut ? 'out' : 'in') + (entry.outcome ? '' : ' is-active') + (unvoiced ? ' is-unvoiced' : ''));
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
      // Each line takes its own text's direction.
      line.dir = 'auto';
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
    // The Failed mark carries the row's one alert icon.
    const causeRow = makeEl('p', 'cause-row');
    const cause = makeEl('span', 'cause', entry.failure.sentence);
    cause.id = id + '-cause';
    causeRow.append(cause);
    texts.append(causeName, causeRow);
  }
  const reason = transcriptNotVoicedReasonWords(entry);
  if (reason) {
    const why = makeEl('p', 'not-voiced-reason', reason);
    why.id = id + '-reason';
    texts.append(why);
  }
  row.append(texts);

  const meta = makeEl('div', 'entry-meta');
  const status = makeEl('div', 'entry-status');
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
  status.append(outcome);
  if (entry.delayMilliseconds !== null) {
    status.append(controls.rowDelay(entry, previous?.querySelector('.delay')));
  }
  meta.append(status, controls.rowReplay(entry, previous?.querySelector('.entry-replay')), controls.rowCopy(entry, previous?.querySelector('.entry-copy')));
  row.append(meta);
  return row;
}
