'use strict';

// What Session shows beside headphone-test entries before any call utterance arrives (G6, G18, G21, G29):
// the same #session-readiness list (showing only its unready rows), #start-call (with #setup-call-app) and
// #incoming-key-line move out of #transcript-empty into a compact bar above #transcript on Session, and move back if the
// last entry is withdrawn.
// Kept hidden once an ordinary call entry is in the transcript, and hidden in the live transcript dock on other views.
function makeSessionEntriesBar(onLayout) {
  const testStatus = document.getElementById('headphone-test-status');
  const emptyHint = document.getElementById('transcript-empty-hint');
  const emptyActions = document.getElementById('transcript-empty-actions');
  const testReason = document.getElementById('start-headphone-test-reason');
  const readiness = document.getElementById('session-readiness');
  const startCall = document.getElementById('start-call');
  const callAppSteps = document.getElementById('setup-call-app');
  const keyLine = document.getElementById('incoming-key-line');

  const bar = document.createElement('div');
  bar.className = 'session-entries-bar';
  bar.id = 'session-entries-bar';
  bar.hidden = true;

  const setupSection = document.createElement('div');
  setupSection.className = 'session-entries-setup';
  setupSection.id = 'session-entries-setup';
  setupSection.hidden = true;

  const heading = document.createElement('p');
  heading.className = 'session-entries-heading';
  heading.id = 'session-entries-setup-heading';
  heading.textContent = 'Remaining setup';
  setupSection.append(heading);

  const startSection = document.createElement('div');
  startSection.className = 'session-entries-start';
  startSection.id = 'session-entries-start';
  startSection.hidden = true;

  bar.append(setupSection, startSection);
  testStatus.parentElement.after(bar);

  let isEmpty = true;
  let onSession = true;
  let hasCallEntry = false;

  function sync(nextEmpty = isEmpty, nextOnSession = onSession, nextHasCallEntry = hasCallEntry, preservedFocus = null) {
    const active = preservedFocus ?? document.activeElement;
    const tracked = active && (readiness.contains(active) || active === startCall || active === callAppSteps || keyLine.contains(active)) ? active : null;
    const emptyChanged = nextEmpty !== isEmpty;
    isEmpty = nextEmpty;
    onSession = nextOnSession;
    hasCallEntry = nextHasCallEntry;
    if (emptyChanged) {
      if (isEmpty) {
        emptyHint.after(readiness);
        emptyActions.prepend(startCall, callAppSteps);
        testReason.after(keyLine);
      } else {
        setupSection.append(readiness);
        startSection.append(startCall, callAppSteps, keyLine);
      }
    }
    if (isEmpty || hasCallEntry || !onSession) {
      setupSection.hidden = true;
      startSection.hidden = true;
      bar.hidden = true;
    } else {
      setupSection.hidden = readiness.hidden;
      startSection.hidden = startCall.hidden && keyLine.hidden;
      bar.hidden = setupSection.hidden && startSection.hidden;
    }
    if (tracked && tracked.isConnected && !tracked.disabled && !tracked.closest('[hidden]') && document.activeElement !== tracked) {
      tracked.focus({ preventScroll: true });
    }
    onLayout?.();
  }

  return { sync };
}
