// What moves in the book. It works from a folder without a server, asks nobody for anything, and stores one thing: what
// the reader chooses under "Reading" (docs/COMPLIANCE.md). Texts go into the page as text, never as markup.
(() => {
  'use strict';
  const page = document.documentElement;
  const root = page.dataset.root;
  const KEY = 'ternarysim.book';
  const all = (selector, from = document) => [...from.querySelectorAll(selector)];

  /** make('p', { class: 'x' }, 'text', child) */
  const make = (tag, attributes = {}, ...children) => {
    const node = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) {
      if (typeof value === 'function') {
        node.addEventListener(name, value);
      } else if (value !== false) {
        node.setAttribute(name, value === true ? '' : value);
      }
    }
    node.append(...children);
    return node;
  };

  // ---- What the reader chose ----
  const read = () => {
    try {
      const found = JSON.parse(localStorage.getItem(KEY) ?? '{}');
      return found && typeof found === 'object' ? found : {};
    } catch {
      return {};
    }
  };
  const keep = (change) => {
    const now = { ...read(), ...change };
    for (const name of Object.keys(now)) {
      if (now[name] === undefined) {
        delete now[name];
      }
    }
    try {
      if (Object.keys(now).length === 0) {
        localStorage.removeItem(KEY);
      } else {
        localStorage.setItem(KEY, JSON.stringify(now));
      }
    } catch {
      // Private windows may refuse. The choice then lasts until the page is left.
    }
  };
  /** Only pages of this book, whatever stands in the storage. */
  const isPlace = (place) => typeof place?.url === 'string' && /^[\w-][\w./-]*\.html(#[\w%-]*)?$/.test(place.url) && !place.url.includes('..');

  const CHOICES = [
    ['theme', 'Colours', [['', 'As the computer'], ['light', 'Light'], ['dark', 'Dark']]],
    ['size', 'Size of the letters', [['small', 'Small'], ['', 'Normal'], ['large', 'Large'], ['huge', 'Very large']]],
    ['lines', 'Room between lines and words', [['', 'Normal'], ['wide', 'Wide']]],
    ['letters', 'Letters', [['', 'Of the book'], ['plain', 'Plain and wide']]],
  ];

  const dialog = (name, title, ...children) => {
    const box = make('dialog', { class: name, 'aria-label': title }, make('header', {}, make('h2', {}, title), make('button', { type: 'button', class: 'close', click: () => box.close() }, 'Close')), ...children);
    box.addEventListener('click', (event) => event.target === box && box.close());
    document.body.append(box);
    return box;
  };

  let settings;
  const openSettings = () => {
    settings?.remove();
    const groups = CHOICES.map(([name, words, values]) => make('fieldset', {}, make('legend', {}, words), ...values.map(([value, label]) =>
      make('label', {}, make('input', {
        type: 'radio', name: `choice-${name}`, value, checked: (page.dataset[name] ?? '') === value,
        change: () => {
          if (value === '') {
            delete page.dataset[name];
          } else {
            page.dataset[name] = value;
          }
          keep({ [name]: value || undefined });
        },
      }), make('span', {}, label)))));
    const mark = make('div', { class: 'mark' });
    const showMark = () => {
      const { place } = read();
      mark.replaceChildren(
        make('button', { type: 'button', click: () => { keep({ place: herePlace() }); showMark(); } }, 'Put a bookmark here'),
        ...(isPlace(place) ? [make('a', { href: root + place.url }, `Go to the bookmark: ${String(place.title).slice(0, 80)}`), make('button', { type: 'button', click: () => { keep({ place: undefined }); showMark(); } }, 'Take it out')] : []),
      );
    };
    showMark();
    settings = dialog('settings', 'Reading', ...groups, make('section', {}, make('h3', {}, 'Bookmark'), mark),
      make('p', { class: 'small' }, 'What you choose here stays in this browser on this computer. Nothing is stored before you choose, and nothing is sent. ',
        make('button', { type: 'button', class: 'link', click: () => { keep({ theme: undefined, size: undefined, lines: undefined, letters: undefined, place: undefined }); CHOICES.forEach(([name]) => delete page.dataset[name]); settings.close(); } }, 'Forget everything')));
    settings.showModal();
  };

  const herePlace = () => {
    const steps = location.pathname.split('/');
    const url = steps.slice(steps.length - 1 - (root.match(/\.\.\//g) ?? []).length).join('/') || 'index.html';
    const heading = all('main h2[id], main h3[id]').filter((one) => one.getBoundingClientRect().top < innerHeight / 2).at(-1);
    return { url: (url.endsWith('/') ? `${url}index.html` : url) + (heading ? `#${encodeURIComponent(heading.id)}` : ''), title: (document.querySelector('h1')?.textContent ?? '') + (heading ? `, ${nameOf(heading)}` : '') };
  };
  const nameOf = (heading) => [...heading.childNodes].filter((node) => !(node instanceof Element && node.classList.contains('here'))).map((node) => node.textContent).join('');

  // ---- Search ----
  let search;
  let index;
  const loadIndex = () => new Promise((done, failed) => {
    if (self.ternBookIndex) {
      done(self.ternBookIndex);
      return;
    }
    document.head.append(make('script', { src: `${root}theme/index.js`, load: () => done(self.ternBookIndex), error: failed }));
  });
  const simple = (text) => text.toLowerCase().normalize('NFD').replace(/[\u0300-\u036f]/g, '');

  const find = (question) => {
    const words = simple(question).split(/\s+/).filter(Boolean);
    if (words.length === 0) {
      return [];
    }
    const whole = words.join(' ');
    const found = [];
    for (const place of index.places) {
      const [at, id, name, text] = place;
      place.simple ??= [simple(name), simple(text), simple(index.pages[at][1])];
      const [heading, body, title] = place.simple;
      if (!words.every((word) => heading.includes(word) || body.includes(word) || title.includes(word))) {
        continue;
      }
      let points = index.pages[at][3] === 'reference' ? 0 : 3;
      points += heading === whole ? 40 : heading.startsWith(whole) ? 20 : heading.includes(whole) ? 12 : 0;
      points += title.includes(whole) && id === '' ? 25 : 0;
      points += body.includes(whole) ? 6 : 0;
      for (const word of words) {
        points += (heading.includes(word) ? 5 : 0) + Math.min(4, body.split(word).length - 1);
      }
      found.push({ at, id, name, text, body, points, words });
    }
    return found.sort((a, b) => b.points - a.points).slice(0, 40);
  };

  /** A piece of the text around the first word that was found, with the words marked. */
  const piece = ({ text, body, words }) => {
    const first = Math.min(...words.map((word) => body.indexOf(word)).filter((at) => at >= 0), text.length);
    const from = first > 60 ? text.indexOf(' ', first - 60) + 1 : 0;
    const part = text.slice(from, from + 170);
    const pattern = new RegExp(`(${words.map((word) => word.replace(/[.*+?^${}()|[\]\\/]/g, '\\$&')).join('|')})`, 'giu');
    return make('span', { class: 'piece' }, from > 0 ? '… ' : '', ...part.split(pattern).map((some, i) => (i % 2 ? make('mark', {}, some) : some)), from + 170 < text.length ? ' …' : '');
  };

  const openSearch = async () => {
    if (!search) {
      const input = make('input', { type: 'search', 'aria-label': 'Words to look for', placeholder: 'For example: carry, MEM, mutex', autocomplete: 'off', spellcheck: 'false' });
      const said = make('p', { class: 'small', role: 'status' });
      const list = make('ol', { class: 'results' });
      const show = () => {
        const found = index ? find(input.value) : [];
        said.textContent = !index ? 'Opening the index …' : input.value.trim() === '' ? 'Type a word. The search stays on this computer.' : found.length === 0 ? 'Nothing found. Try one word, or a part of it.' : found.length === 40 ? 'The 40 best places' : `${found.length} ${found.length === 1 ? 'place' : 'places'}`;
        list.replaceChildren(...found.map((one) => {
          const [url, title, part] = index.pages[one.at];
          return make('li', {}, make('a', { href: `${root}${encodeURI(url)}${one.id ? `#${encodeURIComponent(one.id)}` : ''}`, click: () => search.close() },
            make('b', {}, one.name), make('small', {}, one.name === title ? part : `${part}, ${title}`), piece(one)));
        }));
      };
      input.addEventListener('input', show);
      input.addEventListener('keydown', (event) => {
        if (event.key === 'Enter') {
          list.querySelector('a')?.click();
        } else if (event.key === 'ArrowDown') {
          event.preventDefault();
          list.querySelector('a')?.focus();
        }
      });
      list.addEventListener('keydown', (event) => {
        const links = all('a', list);
        const at = links.indexOf(document.activeElement) + (event.key === 'ArrowDown' ? 1 : event.key === 'ArrowUp' ? -1 : NaN);
        if (!Number.isNaN(at)) {
          event.preventDefault();
          (at < 0 ? input : (links[at] ?? links.at(-1))).focus();
        }
      });
      search = dialog('search', 'Search the book', input, said, list);
      search.input = input;
      show();
      loadIndex().then((loaded) => { index = loaded; show(); }, () => { said.textContent = 'The index of the book (theme/index.js) is not there. Build the book again.'; });
    }
    search.showModal();
    search.input.select();
  };

  document.getElementById('tern-frame-settings')?.addEventListener('click', openSettings);
  document.getElementById('tern-frame-search')?.addEventListener('click', () => void openSearch());
  document.addEventListener('keydown', (event) => {
    const typing = event.target instanceof HTMLElement && event.target.matches('input, textarea, select');
    if (event.key === '/' && !typing && !event.ctrlKey && !event.altKey && !event.metaKey && !document.querySelector('dialog[open]')) {
      event.preventDefault();
      void openSearch();
    }
  });
  // Served by the machine itself, the book can lead back to it.
  if (/^http/.test(location.protocol) && location.pathname.startsWith('/book/')) {
    document.getElementById('tern-frame-machine').hidden = false;
  }

  // ---- Words of the glossary ----
  const card = make('div', { class: 'meaning', hidden: true });
  document.body.append(card);
  let shown = null;
  let timer = 0;
  const hide = () => {
    card.hidden = true;
    shown = null;
  };
  const show = (word) => {
    clearTimeout(timer);
    const meaning = document.getElementById(word.getAttribute('aria-describedby'));
    if (!meaning || shown === word) {
      return;
    }
    shown = word;
    card.replaceChildren(...[...meaning.cloneNode(true).childNodes], ' ', make('a', { href: word.getAttribute('href') }, 'More in the glossary'));
    card.hidden = false;
    const at = word.getBoundingClientRect();
    const size = card.getBoundingClientRect();
    const left = Math.max(8, Math.min(at.left, page.clientWidth - size.width - 8));
    const top = at.bottom + size.height + 12 < innerHeight ? at.bottom + 4 : at.top - size.height - 4;
    card.style.left = `${left + scrollX}px`;
    card.style.top = `${top + scrollY}px`;
  };
  const later = () => {
    clearTimeout(timer);
    timer = setTimeout(hide, 250);
  };
  for (const word of all('a.term')) {
    let touched = false;
    word.addEventListener('pointerdown', (event) => (touched = event.pointerType === 'touch'));
    word.addEventListener('pointerenter', (event) => event.pointerType !== 'touch' && show(word));
    word.addEventListener('pointerleave', (event) => event.pointerType !== 'touch' && later());
    word.addEventListener('focus', () => !touched && show(word));
    word.addEventListener('blur', later);
    word.addEventListener('click', (event) => {
      // A finger cannot hover: the first touch shows the meaning, the link stands in it.
      if (touched) {
        event.preventDefault();
        if (shown === word) {
          hide();
        } else {
          show(word);
        }
      }
    });
  }
  card.addEventListener('pointerenter', () => clearTimeout(timer));
  card.addEventListener('pointerleave', later);
  card.addEventListener('focusin', () => clearTimeout(timer));
  card.addEventListener('focusout', later);
  document.addEventListener('keydown', (event) => event.key === 'Escape' && hide());
  document.addEventListener('pointerdown', (event) => shown && !card.contains(event.target) && event.target !== shown && hide());

  // ---- Code ----
  const copied = async (text, from) => {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      // Without a server some browsers refuse. Then the text is marked, and Ctrl+C does the rest.
      const range = document.createRange();
      range.selectNodeContents(from);
      getSelection().removeAllRanges();
      getSelection().addRange(range);
      return false;
    }
  };
  for (const button of all('button.copy')) {
    const code = button.closest('.code').querySelector('pre code');
    const [words] = button.childNodes;
    button.addEventListener('click', async () => {
      const done = await copied(button.dataset.copy ?? code.textContent, code);
      words.textContent = done ? 'Copied' : 'Press Ctrl+C';
      setTimeout(() => (words.textContent = 'Copy'), 2000);
    });
  }

  // ---- Answers and questions ----
  for (const button of all('button.open-answers')) {
    button.addEventListener('click', () => {
      const open = button.getAttribute('aria-pressed') !== 'true';
      all('main details.answer').forEach((one) => (one.open = open));
      button.setAttribute('aria-pressed', String(open));
      button.textContent = open ? 'Close all answers' : 'Open all answers';
    });
  }
  for (const field of all('fieldset.choices[data-right]')) {
    field.addEventListener('change', (event) => {
      const right = event.target.value === field.dataset.right;
      field.dataset.verdict = right ? 'right' : 'wrong';
      field.querySelector('.verdict').textContent = right ? 'Yes, that is it.' : 'Not this one. Think again, or open the answer.';
      const answer = field.parentElement.querySelector('details.answer');
      if (right && answer) {
        answer.open = true;
      }
    });
  }
  all('button.print').forEach((button) => button.addEventListener('click', () => print()));

  // Whoever uses the keyboard must be able to move what is wider than the page.
  const wide = () => all('.scroll, pre').forEach((one) => {
    if (one.scrollWidth > one.clientWidth + 1) {
      one.tabIndex = 0;
      one.setAttribute('role', 'region');
      one.setAttribute('aria-label', one.matches('pre') ? 'Program or output, wider than the page' : 'Table or drawing, wider than the page');
    } else if (one.getAttribute('role') === 'region') {
      one.removeAttribute('tabindex');
      one.removeAttribute('role');
      one.removeAttribute('aria-label');
    }
  });
  wide();
  addEventListener('resize', wide);
  document.fonts?.ready.then(wide);

  // The place in the list "On this page"
  const places = new Map(all('.places a').map((link) => [decodeURIComponent(link.hash.slice(1)), link]));
  if (places.size && 'IntersectionObserver' in self) {
    const watch = new IntersectionObserver((seen) => {
      const now = seen.filter((one) => one.isIntersecting).at(0);
      if (now) {
        places.forEach((link) => link.removeAttribute('aria-current'));
        places.get(now.target.id)?.setAttribute('aria-current', 'location');
      }
    }, { rootMargin: '-10% 0px -70% 0px' });
    all('main h2[id]').forEach((heading) => watch.observe(heading));
  }
  // Only the list moves, not the page: that may be on its way to a place in it.
  const list = document.querySelector('.contents');
  const mine = list?.querySelector('[aria-current]');
  if (mine && list.scrollHeight > list.clientHeight) {
    list.scrollTop = mine.offsetTop - list.clientHeight / 2;
  }
})();
