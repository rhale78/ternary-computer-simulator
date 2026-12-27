// Shows the sections of a page as slides. Without this program they stand below each other, with their notes.
(() => {
  'use strict';
  const slides = [...document.querySelectorAll('.slide')];
  const page = document.documentElement;
  const place = document.getElementById('tern-frame-slide-place');
  const notes = document.getElementById('tern-frame-notes');
  const show = document.getElementById('tern-frame-show');
  let at = 0;

  const turn = (to) => {
    at = Math.max(0, Math.min(slides.length - 1, to));
    slides.forEach((slide, i) => slide.classList.toggle('now', i === at));
    if (page.classList.contains('showing')) {
      history.replaceState(null, '', `#tern-frame-slide-${at + 1}`);
      place.textContent = `Slide ${at + 1} of ${slides.length}: ${slides[at].querySelector('h1, h2')?.textContent ?? ''}`;
      page.dataset.slide = `${at + 1} / ${slides.length}`;
    }
  };
  const start = () => {
    page.classList.add('showing');
    turn(Math.max(0, slides.findIndex((slide) => `#${slide.id}` === location.hash)));
    // Not every browser or frame allows the whole screen; the slides work without it.
    page.requestFullscreen?.().catch(() => {});
    show.blur();
  };
  const stop = () => {
    page.classList.remove('showing');
    if (document.fullscreenElement) {
      void document.exitFullscreen();
    }
    slides[at].scrollIntoView();
    show.focus({ preventScroll: true });
  };
  const turnNotes = () => {
    const on = notes.getAttribute('aria-pressed') !== 'true';
    notes.setAttribute('aria-pressed', String(on));
    page.classList.toggle('no-notes', !on);
  };

  show.addEventListener('click', start);
  notes.addEventListener('click', turnNotes);
  document.addEventListener('fullscreenchange', () => !document.fullscreenElement && page.classList.contains('showing') && stop());
  document.addEventListener('keydown', (event) => {
    if (event.ctrlKey || event.altKey || event.metaKey || document.querySelector('dialog[open]')) {
      return;
    }
    if (event.key === 'n' || event.key === 'N') {
      turnNotes();
      return;
    }
    if (!page.classList.contains('showing')) {
      return;
    }
    const step = { ArrowRight: 1, ArrowDown: 1, PageDown: 1, ' ': 1, ArrowLeft: -1, ArrowUp: -1, PageUp: -1 }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      turn(at + step);
    } else if (event.key === 'Home' || event.key === 'End') {
      event.preventDefault();
      turn(event.key === 'Home' ? 0 : slides.length - 1);
    } else if (event.key === 'Escape') {
      stop();
    }
  });
  // A finger or the mouse: the right part of the screen goes on, the left part goes back.
  document.querySelector('.deck').addEventListener('click', (event) => {
    if (page.classList.contains('showing') && !event.target.closest('a, button, summary, details, input, label')) {
      turn(at + (event.clientX < innerWidth / 3 ? -1 : 1));
    }
  });
})();
