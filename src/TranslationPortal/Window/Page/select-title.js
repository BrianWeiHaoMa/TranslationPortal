'use strict';

// A list box (.select) cuts its choice with an ellipsis where it lacks room (controls.css), so its title is always the
// choice's whole text: every script that sets such a list box's options or value calls tpSelectTitle after, a pick is
// followed here, and the pointer arriving refreshes it with each choice's own title for the open list's cut rows.
// Stepper lists never cut their short values and carry no title.
(() => {
  function selectTitle(select) {
    const option = select.options[select.selectedIndex];
    select.title = option ? option.text : '';
  }

  function isCutList(target) {
    return target instanceof HTMLSelectElement && target.classList.contains('select');
  }

  // After the list box's own listener, which may put back the saved choice until the host confirms another.
  document.addEventListener('change', (event) => {
    if (isCutList(event.target)) {
      selectTitle(event.target);
    }
  });

  document.addEventListener('pointerover', (event) => {
    if (isCutList(event.target)) {
      selectTitle(event.target);
      for (const option of event.target.options) {
        option.title = option.text;
      }
    }
  });

  window.tpSelectTitle = selectTitle;
})();
