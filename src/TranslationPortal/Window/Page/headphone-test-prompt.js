'use strict';

// The headphone test's prompt (G29): the test stays on for every utterance until it is turned off. The push-to-talk
// key is said in the words the `hotkeys` message last carried (G11); before any arrive, the prompt names it generically.
function headphoneTestPrompt(test, settings, pushToTalkWords) {
  if (!test.active) {
    return '';
  }
  if ((test.awaitingHold || test.awaitingSpeech) && settings && settings.effectiveCaptureStyle !== settings.captureStyle) {
    return 'Switching to ' + captureStyleName(settings.captureStyle) + '. Wait for the test prompt.';
  }
  if (test.awaitingSpeech) {
    return 'Speak. The test plays in your headphones.';
  }
  if (test.awaitingHold) {
    return 'Hold ' + (pushToTalkWords || 'your push-to-talk key') + ' and speak. The test plays in your headphones.';
  }
  return 'Getting the headphone test ready.';
}
