// Runs before the page is seen, so that it does not flash in the wrong colours. It reads what the reader has chosen under
// "Reading" and writes nothing.
(() => {
  const page = document.documentElement;
  page.classList.add('js');
  try {
    const chosen = JSON.parse(localStorage.getItem('ternarysim.book') ?? '{}');
    for (const name of ['theme', 'size', 'lines', 'letters']) {
      if (/^[a-z]+$/.test(chosen[name] ?? '')) {
        page.dataset[name] = chosen[name];
      }
    }
  } catch {
    // No storage, or something else in it: the page looks as it comes.
  }
})();
