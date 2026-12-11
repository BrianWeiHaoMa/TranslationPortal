'use strict';

// Audio's "Your call app" card: the call-app chooser (G13, G21, P2), the virtual microphone's state (G20), and the
// steps that point the chosen call app at it by hand (N1), with a Pass-through check. The rail's foot says the same
// virtual-microphone state.

// Who records from the virtual microphone, as Windows' sessions on it say: "In use by …" whenever a program does, in
// any mode, and "Not in use by any program" only while translating, when a call app not listening means the call hears
// nothing; nothing while that is unknown or the virtual microphone is not working.
function virtualMicrophoneUse(vm, mode) {
  const programs = vm && vm.present ? vm.recordingPrograms : null;
  if (!Array.isArray(programs)) {
    return { text: '', unused: false };
  }
  if (programs.length > 0) {
    return { text: 'In use by ' + programs.join(', '), unused: false };
  }
  return mode === 'translating' ? { text: 'Not in use by any program', unused: true } : { text: '', unused: false };
}

// Each running program by its name, and by its place as well where two share a name; Session's call-app menu says the same.
function callAppLabels(choices) {
  const counts = new Map();
  for (const choice of choices) {
    counts.set(choice.name, (counts.get(choice.name) || 0) + 1);
  }
  return choices.map(({ path, name }) => (counts.get(name) > 1 ? name + ' (' + path + ')' : name));
}

function callAppOptions(choices) {
  const labels = callAppLabels(choices);
  return choices.map(({ path }, index) => new Option(labels[index], path));
}

function renderCallAppStatus(callApp, callAppStatus) {
  let statusText = '';
  let missing = false;
  if (callApp.name === null) {
    statusText = 'No call app chosen. Start your call app and choose it here.';
  } else if (callApp.state === 'present') {
    statusText = 'Running';
  } else if (callApp.state === 'not-running') {
    statusText = 'Not running · start ' + callApp.name + ' or choose another running program.';
    missing = true;
  } else if (callApp.state === 'started-translation-portal') {
    statusText = 'Started TranslationPortal · start TranslationPortal outside ' + callApp.name + ', or choose another running program.';
    missing = true;
  }
  callAppStatus.textContent = statusText;
  callAppStatus.classList.toggle('is-missing', missing);
}

// Discord's own menu paths only when Discord is the chosen app, by the name the chooser shows (a Discord Canary at the
// same path keeps its own name); any other app is named in general words.
function callAppStepWords(callApp) {
  if (callApp?.name === 'Discord') {
    return {
      app: 'Discord',
      chooseWhere: 'User Settings → Voice & Video → Input Device',
      activity: 'Set Discord to voice activity, so translations can play after you stop speaking.',
      activityWhere: 'User Settings → Voice & Video → Input Mode → Voice Activity',
    };
  }
  const app = callApp?.name || '';
  const named = app || 'your call app';
  return {
    app: named,
    chooseWhere: 'Look in ' + (app ? app + "'s" : "your call app's") + ' audio or voice settings.',
    activity: 'Turn off ' + (app ? app + "'s" : "your call app's") + ' own push-to-talk and use voice activity or an open microphone, so translations can play after you stop speaking.',
    activityWhere: '',
  };
}

function makeCallAppCard(postIntent, fillRemedy, copyToClipboard) {
  const callAppSelect = document.getElementById('call-app-choice');
  const callAppStatus = document.getElementById('call-app-status');
  const railMicrophone = document.getElementById('virtual-microphone-rail');
  const railState = document.getElementById('rail-microphone-state');
  const railUse = document.getElementById('rail-microphone-use');
  const vmUse = document.getElementById('audio-virtual-mic-use');
  const vmState = document.getElementById('audio-virtual-mic-state');
  const steps = document.getElementById('audio-virtual-mic-present-box');
  const vmMissingBox = document.getElementById('audio-virtual-mic-missing-box');
  const vmMissingSays = document.getElementById('audio-virtual-mic-missing-says');
  const vmRemedy = document.getElementById('audio-virtual-mic-remedy');
  const vmCopy = document.getElementById('copy-virtual-mic-name');
  const copyFeedback = makeActionFeedback('copy-virtual-mic-feedback');
  const stepChoose = document.getElementById('call-app-step-choose');
  const stepChooseWhere = document.getElementById('call-app-step-choose-where');
  const stepActivity = document.getElementById('call-app-step-activity');
  const stepActivityWhere = document.getElementById('call-app-step-activity-where');
  const stepCheck = document.getElementById('call-app-step-check');
  const check = document.getElementById('call-app-check-pass-through');
  const checkLabel = document.getElementById('call-app-check-label');
  // Beside the check: why it waits for the microphone (G21), or, while translating, that it puts your own voice on the
  // call. Its slot keeps its space, so nothing moves when the words come and go.
  const checkWords = document.createElement('p');
  checkWords.className = 'action-feedback';
  checkWords.id = 'call-app-check-feedback';
  checkWords.setAttribute('role', 'status');
  check.after(checkWords);
  const checkFeedback = makeActionFeedback(checkWords.id);
  const vmName = document.createElement('b');
  vmName.id = 'audio-virtual-mic-name';

  let choosingCallApp = null;
  let selectedCallAppPath = '';
  let hasCallAppOptions = false;
  let renderedCallAppOptions = '';
  let currentVirtualMicName = '';
  let renderedSteps = '';

  function showCallApp(callApp) {
    // Only treat the running option as selected when Audio confirmed the saved identity is present (P2, G31).
    const matched = callApp.path === null || callApp.state !== 'present'
      ? null
      : callApp.options.find((option) => option.path.toLowerCase() === callApp.path.toLowerCase()) ?? null;
    selectedCallAppPath = matched ? matched.path : '';
    hasCallAppOptions = callApp.options.length > 0;
    const placeholder = callApp.name !== null && !selectedCallAppPath
      ? callApp.name
      : hasCallAppOptions ? 'Choose a running call app' : 'No running programs found';
    const listing = JSON.stringify([placeholder, callApp.options]);
    if (listing !== renderedCallAppOptions) {
      const empty = new Option(placeholder, '');
      empty.disabled = true;
      callAppSelect.replaceChildren(empty, ...callAppOptions(callApp.options));
      renderedCallAppOptions = listing;
    }
    callAppSelect.value = selectedCallAppPath;
    window.tpSelectTitle(callAppSelect);
    callAppSelect.disabled = choosingCallApp !== null || !hasCallAppOptions;
    renderCallAppStatus(callApp, callAppStatus);
  }

  function showSteps(callApp, view) {
    const mode = view.outgoing?.mode;
    const words = callAppStepWords(callApp);
    const app = words.app;
    const signature = JSON.stringify([words, currentVirtualMicName]);
    if (signature !== renderedSteps) {
      vmName.textContent = currentVirtualMicName;
      stepChoose.replaceChildren((app === 'your call app' ? 'In your call app' : 'In ' + app) + ', choose ', vmName, ' as the input device.');
      stepChooseWhere.textContent = words.chooseWhere;
      stepActivity.textContent = words.activity;
      stepActivityWhere.textContent = words.activityWhere;
      stepActivityWhere.hidden = !words.activityWhere;
      stepCheck.textContent = 'Check it: switch to Pass-through and speak; ' + (app === 'your call app' ? "your call app's" : app + "'s") + ' input bar should move.';
      renderedSteps = signature;
    }
    const passing = mode === 'pass-through';
    const translating = mode === 'translating';
    // Pass-through without its microphone can only be refused: the check waits for it, as the test sound waits for the
    // headphones, by Directions' own account of what pass-through lacks.
    const noMicrophone = !passing && Boolean(view.outgoing?.passThroughLacks?.includes('microphone'));
    check.disabled = passing || noMicrophone;
    checkLabel.textContent = passing ? 'In Pass-through · speak now' : translating ? 'Switch to Pass-through' : 'Pass-through';
    checkFeedback.noted(noMicrophone ? unreadyDeviceWords(view.microphone, 'microphone')
      : translating ? 'The call will hear your own voice.' : '');
  }

  function showVirtualMicrophone(vm) {
    const present = Boolean(vm && vm.present);
    const displayName = (vm && (vm.name || vm.says)) || '';
    currentVirtualMicName = present ? displayName : '';
    const state = present ? 'Installed' : vm?.cableListed ? 'Not working' : 'Missing';
    railState.textContent = state;
    railMicrophone.dataset.state = state;
    vmState.textContent = state;
    vmState.className = 'state ' + (present ? 'ok' : 'bad');
    // Without a virtual microphone the steps have nothing to name: its install remedy stands in their place, and the
    // chooser above stays usable.
    steps.hidden = !present;
    vmMissingBox.hidden = present;
    if (present) {
      vmCopy.disabled = !currentVirtualMicName;
    } else if (vm) {
      vmMissingSays.textContent = vm.says || '';
      fillRemedy(vmRemedy, vm);
      copyFeedback.clear();
    }
  }

  function showVirtualMicrophoneUse(vm, mode) {
    const use = virtualMicrophoneUse(vm, mode);
    for (const line of [railUse, vmUse]) {
      line.textContent = use.text;
      line.classList.toggle('is-unused', use.unused);
    }
    // The rail's line can be cut short; its whole text stays readable on hover and in the button's name.
    railUse.hidden = !use.text;
    railMicrophone.title = use.text;
  }

  callAppSelect.addEventListener('change', () => {
    const requested = callAppSelect.value;
    callAppSelect.value = selectedCallAppPath;
    window.tpSelectTitle(callAppSelect);
    if (requested && requested !== selectedCallAppPath && choosingCallApp === null) {
      choosingCallApp = postIntent('choose-call-app', { path: requested });
      callAppSelect.disabled = true;
    }
  });
  vmCopy.addEventListener('click', () => {
    if (!currentVirtualMicName) {
      return;
    }
    copyToClipboard(currentVirtualMicName, 'Name copied.', (words, failed, reason) => {
      if (failed) {
        copyFeedback.failed(words + ' ' + reason);
      } else {
        copyFeedback.succeeded(words);
      }
    });
  });
  // The same switch as the header's: refusals (G21), the end of a headphone test (G29) and the mode's sound (G30)
  // all come with it.
  check.addEventListener('click', () => postIntent('outgoing-mode', { mode: 'pass-through' }));

  return {
    show(view) {
      showVirtualMicrophone(view.virtualMicrophone);
      showVirtualMicrophoneUse(view.virtualMicrophone, view.outgoing?.mode);
      const callApp = view.incoming?.callApp ?? null;
      if (callApp) {
        showCallApp(callApp);
      }
      showSteps(callApp, view);
    },
    answer(answer) {
      if (choosingCallApp !== answer.id) {
        return false;
      }
      choosingCallApp = null;
      callAppSelect.disabled = !hasCallAppOptions;
      return true;
    },
  };
}
