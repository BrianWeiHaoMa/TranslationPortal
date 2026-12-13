'use strict';

// An entry's delay (G18) and where its seconds went: once voicing starts, the delay is a button opening a popover with
// each step's time (Recognizing, Translating unless nothing was translated, Voicing), the time waited outside them,
// and one hint for whatever took the largest share, told by the engine the utterance was stamped with and where the
// local models served it. The button keeps the delay's compact text, so the row's columns never move; one button per
// entry is kept across revisions, so keyboard focus stays on it (page.js). The popover is a shell-overlays.js popover
// in the body, outside the transcript pane, which any arriving entry closes before it is acknowledged (page.js).
function makeTranscriptDelay(element) {
  function makeIcon(name) {
    const icon = element('i', 'icon ' + name);
    icon.setAttribute('aria-hidden', 'true');
    return icon;
  }

  // The steps in the order they ran; translation only when the utterance was translated (G17).
  function stepParts(steps) {
    return [
      ['Recognizing', steps.recognizeMilliseconds],
      ...(steps.translateMilliseconds === null ? [] : [['Translating', steps.translateMilliseconds]]),
      ['Voicing', steps.synthesizeMilliseconds],
    ];
  }

  function largestShare(steps) {
    return [...stepParts(steps), ['Waited', steps.waitedMilliseconds]]
      .reduce((largest, part) => (part[1] > largest[1] ? part : largest))[0];
  }

  function transcriptDelayHint(entry) {
    const steps = entry.steps;
    const largest = largestShare(steps);
    if (largest === 'Waited') {
      return 'Most of it was spent waiting to be voiced, usually behind other speech. Speaking in shorter turns lets each one start sooner.';
    }
    // A provider's steps are its service's and the network's: said with its maker and name as its description gives them.
    const provider = engineStates.find(entry.engine);
    if (provider?.provider) {
      return provider.provider.maker + '\'s service and your network set how long ' + provider.label + '\'s steps take.';
    }
    // The voice model runs on the processor with any hardware, so only recognition or translation is the card's to speed.
    if (largest === 'Voicing') {
      return 'Shorter turns are recognized and voiced sooner.';
    }
    // Told from where this entry's own steps ran, never from the latest load, so a later load rewords no earlier entry.
    // Said of "the models", true whether or not anything was translated (G17).
    if (steps.hardware === 'processor-chosen') {
      return 'The models ran on the processor by your choice.';
    }
    if (steps.hardware === 'processor-card-failed') {
      return 'The models ran on the processor because the graphics card could not be used. After such a fallback, Engines offers Try card on next load.';
    }
    if (steps.hardware === 'processor-no-card') {
      return 'The models ran on the processor, as no supported graphics card was found, which is slower.';
    }
    if (largest === 'Translating') {
      return 'A shorter conversation memory can make translating faster.';
    }
    return 'Shorter turns are recognized and voiced sooner.';
  }

  function renderSteps(popover, entry) {
    const steps = entry.steps;
    const title = element('p', 'delay-steps-title', 'Where ' + transcriptSeconds(entry.delayMilliseconds) + ' went');
    const list = element('p', 'delay-steps-list',
      stepParts(steps).map(([name, milliseconds]) => name + ' ' + transcriptSeconds(milliseconds)).join(' · '));
    list.id = popover.id + '-list';
    const parts = [title, list];
    // Said only when it rounds above zero, so a wait of a few milliseconds is not shown as "0.0 s".
    if (Math.round(steps.waitedMilliseconds / 100) > 0) {
      const waited = element('p', 'delay-steps-waited', 'Waited ' + transcriptSeconds(steps.waitedMilliseconds) + ' before voicing');
      waited.id = popover.id + '-waited';
      parts.push(waited);
    }
    const hint = element('p', 'delay-steps-hint', transcriptDelayHint(entry));
    hint.id = popover.id + '-hint';
    parts.push(hint);
    popover.replaceChildren(...parts);
  }

  function fillDelay(delay, entry) {
    const words = element('span', 'delay-words', transcriptDelayWords(entry));
    words.id = 'entry-' + entry.number + '-delay';
    // The wide row's first column holds "Cut short" beside "123.4 s" but not beside "123.4 s delay": there the short
    // form is shown and the words are read, so no outcome widens the column or moves the texts.
    const short = element('span', 'delay-short', transcriptDelaySeconds(entry));
    short.setAttribute('aria-hidden', 'true');
    delay.replaceChildren(makeIcon('i-clock'), words, short);
  }

  function makeDelayButton(entry) {
    const button = element('button', 'delay');
    button.type = 'button';
    button.id = 'entry-' + entry.number + '-delay-button';
    button.title = 'Where the time went';
    const popover = element('div', 'info-popover delay-popover');
    popover.id = 'entry-' + entry.number + '-delay-steps';
    popover.setAttribute('role', 'group');
    popover.setAttribute('aria-label', 'Where the time went');
    popover.hidden = true;
    document.body.append(popover);
    button.setAttribute('aria-expanded', 'false');
    button.setAttribute('aria-controls', popover.id);
    // Focus stays on the button, so the steps are its description, kept current with each revision even while hidden.
    button.setAttribute('aria-describedby', popover.id);
    window.tpOverlays.bindPopover(button, popover);
    return button;
  }

  // The delay of an entry whose voicing started: a button once the host says where its time went, otherwise its text.
  function rowDelay(entry, existing) {
    if (!entry.steps) {
      const delay = element('span', 'delay');
      fillDelay(delay, entry);
      return delay;
    }
    const button = existing instanceof HTMLButtonElement ? existing : makeDelayButton(entry);
    fillDelay(button, entry);
    renderSteps(document.getElementById(button.getAttribute('aria-controls')), entry);
    return button;
  }

  // A row that left the list (G18) takes its steps out of the body with it, closed first if they were open.
  function rowDelayGone(row) {
    const button = row.querySelector('button.delay');
    const popover = button && document.getElementById(button.getAttribute('aria-controls'));
    if (!popover) return;
    if (!popover.hidden) window.tpOverlays.closeChipMenus();
    popover.remove();
  }

  return { rowDelay, rowDelayGone };
}
