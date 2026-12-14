'use strict';

// Hotkeys & sounds → the Sounds card: Sound effects silences every product sound but the headphones' test sound and
// voice samples; Cue volume sets how loud they play, never silent; three switches each silence one group (G30). Each
// control shows only what the host's view says is saved, so a refused save leaves the saved choice shown. While Sound
// effects is off the volume and the three groups keep their saved values, unusable, under a note that says why.
// Test plays one cue at the saved volume, and the host plays one after each save that changed it, so the user hears
// what they chose; both need the headphones, so Test waits for them.
function makeSoundsCard(postIntent, container) {
  const groups = [
    { key: 'modeSoundsSilenced', intent: 'set-mode-sounds-silenced', id: 'mode-sounds', title: 'Mode &amp; cancel cues',
      hint: 'Translating, Pass-through, Off, Incoming on and off, Cancel, and Clear conversation memory.' },
    { key: 'pressSoundSilenced', intent: 'set-press-sound-silenced', id: 'press-sound', title: 'Push-to-talk outside Translating',
      hint: 'The Off or Pass-through sound once per hold, so you know your voice is not being translated.' },
    { key: 'warningSoundsSilenced', intent: 'set-warning-sounds-silenced', id: 'warning-sounds', title: 'Warnings &amp; failures',
      hint: 'Refused switches, a direction turned off, and failed utterances.' },
  ];
  const switchRow = (id, title, hint) => '<div class="toggle-row"><div class="text"><div class="title" id="' + id + '-label">' + title
    + '</div><p class="sub" id="' + id + '-hint">' + hint + '</p></div><button type="button" class="switch-track" id="' + id
    + '-switch" role="switch" aria-checked="false" aria-labelledby="' + id + '-label" aria-describedby="' + id + '-hint" disabled></button></div>';

  const card = document.createElement('section');
  card.className = 'card hotkeys-card sounds-card';
  card.setAttribute('aria-labelledby', 'sounds-title');
  card.innerHTML = '<div class="card-head"><i class="icon i-sound" aria-hidden="true"></i><h2 id="sounds-title">Sounds</h2></div>'
    + switchRow('sound-effects', 'Sound effects', 'Short cues in your headphones only. Never sent to the call.')
    + '<p class="sounds-off-note" id="sounds-off-note" hidden>Sound effects are off, so none of these play. '
    + 'Turn Sound effects on to use them.</p>'
    + '<div class="sounds-volume-row"><div class="cue-volume-text"><label class="title" id="cue-volume-label" for="cue-volume">Cue volume</label>'
    + '<p class="sub" id="cue-volume-hint"></p></div>'
    + '<div class="slider"><input type="range" class="slider-range" id="cue-volume" step="5" aria-labelledby="cue-volume-label" disabled>'
    + '<span class="slider-readout" id="cue-volume-value" aria-hidden="true"></span></div>'
    + '<button type="button" class="btn btn-small" id="preview-cue-volume" aria-label="Test cue volume" aria-describedby="cue-volume-hint" disabled>Test</button></div>'
    + '<div class="sounds-groups">' + groups.map((group) => switchRow(group.id, group.title, group.hint)).join('') + '</div>';
  container.append(card);

  const master = { key: 'soundEffectsSilenced', intent: 'set-sound-effects-silenced', toggle: card.querySelector('#sound-effects-switch') };
  for (const group of groups) {
    group.toggle = card.querySelector('#' + group.id + '-switch');
  }
  const note = card.querySelector('#sounds-off-note');
  const slider = card.querySelector('#cue-volume');
  const readout = card.querySelector('#cue-volume-value');
  const test = card.querySelector('#preview-cue-volume');
  const hint = card.querySelector('#cue-volume-hint');
  let saved = null;
  let headphonesPresent = false;
  // Each Test asked and not yet answered: every press plays, and a refusal says why.
  const testing = new Set();
  // The intent awaiting an answer, by its number, for each choice.
  const pending = new Map();
  // A volume asked for while another was being saved: sent once that answer comes.
  let queuedVolume = null;

  const percent = (volume) => Math.round(volume * 100);

  function syncSwitch(choice, unusable) {
    const { toggle, key } = choice;
    const waiting = pending.has(key);
    toggle.setAttribute('aria-checked', String(saved !== null && !saved[key]));
    // Native disabling blurs a focused control: while saving it stays enabled, and the request guard rejects repeats.
    toggle.disabled = saved === null || unusable || (waiting && toggle !== document.activeElement);
    toggle.setAttribute('aria-disabled', String(saved === null || unusable || waiting));
  }

  function sync() {
    const off = saved !== null && saved.soundEffectsSilenced;
    syncSwitch(master, false);
    for (const group of groups) {
      syncSwitch(group, off);
      group.toggle.setAttribute('aria-describedby', group.id + '-hint' + (off ? ' sounds-off-note' : ''));
    }
    note.hidden = !off;
    card.classList.toggle('is-silenced', off);
    if (saved !== null) {
      slider.min = String(percent(saved.cueVolumeMin));
      slider.max = String(percent(saved.cueVolumeMax));
      hint.textContent = 'Default: ' + percent(saved.cueVolumeDefault) + '%';
      // A thumb the pointer still holds keeps where the user put it until its release saves it.
      if (!pending.has('cueVolume') && queuedVolume === null && !slider.matches(':active')) {
        slider.value = String(percent(saved.cueVolume));
      }
    }
    const shown = Number(slider.value);
    readout.textContent = saved === null ? '' : shown + '%';
    slider.setAttribute('aria-valuetext', saved === null ? '' : shown + '%');
    setSliderFill(slider, shown);
    slider.disabled = saved === null || off;
    slider.setAttribute('aria-describedby', 'cue-volume-hint' + (off ? ' sounds-off-note' : ''));
    test.disabled = saved === null || off || !headphonesPresent;
    test.setAttribute('aria-describedby', 'cue-volume-hint' + (off ? ' sounds-off-note' : ''));
  }

  function ask(choice, value) {
    pending.set(choice.key, postIntent(choice.intent, { value: String(value) }));
    sync();
  }

  for (const choice of [master, ...groups]) {
    choice.toggle.addEventListener('click', () => {
      if (saved === null || pending.has(choice.key) || choice.toggle.getAttribute('aria-disabled') === 'true') {
        return;
      }
      ask(choice, !saved[choice.key]);
    });
  }

  // The readout follows the thumb while it moves; the volume is saved once it settles (a pointer's release, a key).
  slider.addEventListener('input', () => {
    readout.textContent = slider.value + '%';
    setSliderFill(slider, Number(slider.value));
  });
  slider.addEventListener('change', () => {
    if (saved === null || slider.disabled) {
      return;
    }
    const asked = Number(slider.value) / 100;
    if (pending.has('cueVolume')) {
      queuedVolume = asked;
      return;
    }
    if (asked !== saved.cueVolume) {
      ask({ key: 'cueVolume', intent: 'set-cue-volume' }, asked);
    }
  });

  test.addEventListener('click', () => {
    if (!test.disabled) {
      testing.add(postIntent('preview-cue-volume', {}));
    }
  });

  sync();
  return {
    showHeadphones(present) {
      if (headphonesPresent !== Boolean(present)) {
        headphonesPresent = Boolean(present);
        sync();
      }
    },
    show(view) {
      if (typeof view.soundEffectsSilenced === 'boolean' && typeof view.cueVolume === 'number') {
        saved = view;
        sync();
      }
    },
    answer(answer) {
      if (testing.delete(answer.id)) {
        if (!answer.accepted) {
          window.tpToasts.show('cue-preview', answer.reason);
        }
        return true;
      }
      for (const [key, id] of pending) {
        if (id === answer.id) {
          pending.delete(key);
          if (key === 'cueVolume' && queuedVolume !== null) {
            const next = queuedVolume;
            queuedVolume = null;
            if (saved !== null && next !== saved.cueVolume && !slider.disabled) {
              ask({ key: 'cueVolume', intent: 'set-cue-volume' }, next);
              return true;
            }
          }
          sync();
          return true;
        }
      }
      return false;
    },
  };
}
