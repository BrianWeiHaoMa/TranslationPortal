'use strict';

function makeAudioDevicesView(postIntent) {
  const test = document.getElementById('headphone-test');
  const feedback = document.getElementById('device-feedback');
  const microphone = chooser('microphone', 'Choose a microphone', 'No microphones found');
  const headphones = chooser('headphones', 'Choose headphones', 'No playback devices found');
  let pending = null;

  function showFeedback(message, error = false) {
    feedback.hidden = !message;
    feedback.textContent = message;
    feedback.classList.toggle('is-error', error);
  }

  function disableWhilePending() {
    microphone.disable(Boolean(pending));
    headphones.disable(Boolean(pending));
    test.disabled = Boolean(pending);
  }

  function ask(name, args, playingTest = false) {
    if (pending) {
      return;
    }
    pending = { id: postIntent(name, args), playingTest };
    showFeedback(playingTest ? '' : 'Saving…');
    disableWhilePending();
  }

  function chooser(kind, emptyLabel, noOptionsLabel) {
    const select = document.getElementById(kind + '-choice');
    const status = document.getElementById(kind + '-status');
    let selected = '';
    let hasOptions = false;
    let renderedOptions = '';

    select.addEventListener('change', () => {
      const requested = select.value;
      // A saved choice is only shown once the host sends it in the view.
      select.value = selected;
      if (requested && requested !== selected) {
        ask('choose-' + kind, { endpointId: requested });
      }
    });

    return {
      show(device) {
        selected = device.endpointId || '';
        hasOptions = device.options.length > 0;
        const missing = device.name !== null && !device.present;
        const placeholder = device.name !== null && !selected ? device.name : hasOptions ? emptyLabel : noOptionsLabel;
        const listing = JSON.stringify([placeholder, device.options]);
        if (listing !== renderedOptions) {
          const empty = new Option(placeholder, '');
          empty.disabled = true;
          select.replaceChildren(empty, ...deviceOptions(device.options));
          renderedOptions = listing;
        }
        select.value = selected;
        status.textContent = missing ? 'Missing · check the connection or choose another device' : device.present ? 'Connected' : '';
        status.classList.toggle('is-missing', missing);
      },
      disable(waiting) {
        select.disabled = waiting || !hasOptions;
      },
    };
  }

  function deviceOptions(choices) {
    const counts = new Map();
    const numbers = new Map();
    for (const choice of choices) {
      counts.set(choice.name, (counts.get(choice.name) || 0) + 1);
    }
    return choices.map(({ id, name }) => {
      const number = (numbers.get(name) || 0) + 1;
      numbers.set(name, number);
      const label = counts.get(name) > 1 ? name + ' (' + number + ' of ' + counts.get(name) + ')' : name;
      return new Option(label, id);
    });
  }

  test.addEventListener('click', () => ask('play-headphone-test', {}, true));

  return {
    show(view) {
      microphone.show(view.microphone);
      headphones.show(view.headphones);
      disableWhilePending();
    },
    answer(answer) {
      if (pending?.id !== answer.id) {
        return false;
      }
      if (pending.playingTest) {
        showFeedback(answer.accepted ? 'Test sound started.' : answer.reason, !answer.accepted);
      } else {
        showFeedback('');
      }
      pending = null;
      disableWhilePending();
      return true;
    },
  };
}
