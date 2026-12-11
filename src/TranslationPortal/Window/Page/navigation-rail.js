'use strict';

(() => {
  const rail = document.querySelector('.rail');
  const header = document.querySelector('header.status');
  let labeled = null;

  // As icons a label stands beside its item, centred on it, clamped below the header and above the window's bottom
  // (the header wins if both cannot hold); it shows only while its item is in the rail's sight. Placed again whenever
  // the rail scrolls or the header, a label or the window resizes.
  function place() {
    if (!labeled) return;
    const item = labeled.getBoundingClientRect();
    const sight = rail.getBoundingClientRect();
    const centre = item.top + item.height / 2;
    const headerBottom = header.getBoundingClientRect().bottom;
    const half = labeled.lastElementChild.getBoundingClientRect().height / 2;
    const gap = Math.min(4, Math.max(0, (window.innerHeight - headerBottom - half * 2) / 2));
    const floor = headerBottom + gap + half;
    const ceiling = window.innerHeight - gap - half;
    rail.style.setProperty('--rail-label-top', Math.max(floor, Math.min(centre, ceiling)) + 'px');
    labeled.toggleAttribute('data-label-open', centre >= sight.top && centre <= sight.bottom);
  }

  function label(button) {
    labeled?.removeAttribute('data-label-open');
    labeled = button;
    place();
  }

  const resize = new ResizeObserver(place);
  resize.observe(header);
  for (const button of rail.querySelectorAll('button')) {
    button.addEventListener('pointerenter', event => {
      if (event.pointerType !== 'touch') label(button);
    });
    button.addEventListener('pointerleave', () => label(rail.querySelector(':focus-visible')));
    button.addEventListener('focus', () => {
      if (button.matches(':focus-visible')) label(button);
    });
    button.addEventListener('blur', () => label(rail.querySelector('button:hover')));
    if (button.lastElementChild) resize.observe(button.lastElementChild);
  }
  rail.addEventListener('scroll', place);
  window.addEventListener('resize', place);
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape') label(null);
  });
})();
