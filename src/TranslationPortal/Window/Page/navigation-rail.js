'use strict';

(() => {
  const rail = document.querySelector('.rail');
  let labeled = null;

  function label(button) {
    labeled?.removeAttribute('data-label-open');
    labeled = button;
    labeled?.setAttribute('data-label-open', '');
  }

  for (const button of rail.querySelectorAll('button')) {
    button.addEventListener('pointerenter', event => {
      if (event.pointerType !== 'touch') label(button);
    });
    button.addEventListener('pointerleave', () => label(rail.querySelector(':focus-visible')));
    button.addEventListener('focus', () => {
      if (button.matches(':focus-visible')) label(button);
    });
    button.addEventListener('blur', () => label(rail.querySelector('button:hover')));
  }
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape') label(null);
  });
})();
