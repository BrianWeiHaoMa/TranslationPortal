'use strict';

(() => {
  const rail = document.querySelector('.rail');
  const header = document.querySelector('header.status');
  let labeled = null;

  // As icons a label stands beside its item, centred on it, but never higher than just below the header; it shows
  // only while its item is in the rail's sight. Placed again whenever the rail scrolls or the header or window resizes.
  function place() {
    if (!labeled) return;
    const item = labeled.getBoundingClientRect();
    const sight = rail.getBoundingClientRect();
    const centre = item.top + item.height / 2;
    const floor = header.getBoundingClientRect().bottom + 4 + labeled.lastElementChild.offsetHeight / 2;
    rail.style.setProperty('--rail-label-top', Math.max(centre, floor) + 'px');
    labeled.toggleAttribute('data-label-open', centre >= sight.top && centre <= sight.bottom);
  }

  function label(button) {
    labeled?.removeAttribute('data-label-open');
    labeled = button;
    place();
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
  rail.addEventListener('scroll', place);
  new ResizeObserver(place).observe(header);
  window.addEventListener('resize', place);
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape') label(null);
  });
})();
