// Apply the host-resolved theme query before stylesheets paint so light startup and recovery never flash dark (G32).
(function () {
  const theme = new URLSearchParams(location.search).get('theme');
  if (theme === 'light' || theme === 'dark') {
    document.documentElement.dataset.theme = theme;
  }
}());
