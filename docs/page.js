'use strict';
// Draws the discussion paper from the database branch itself: proav.yaml, standards/usb-standards.yaml with its pictures,
// and the newest USB-Helper philosophy. No text of the paper is written here.
const REPO = 'klangche/USB-helper';
const RAW = `https://raw.githubusercontent.com/${REPO}/database/`;
const FALLBACK_GUIDE = 'v6/guides/usb-helper-2026-12-08.yaml';
const COLOURS = { power: '#E5484D', ground: '#4A4F58', setup: '#A86400', usb2: '#0062CC', usb3: '#0E7C66', extra: '#8E4EC6', router: '#A85800' };
const DATA = window.PREVIEW; // set only in a preview file that carries everything inside it

const el = (tag, attrs = {}, ...kids) => {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, value);
  node.append(...kids.filter(kid => kid != null));
  return node;
};
const USB_IF = { typec: 'USB Type-C Cable and Connector 2.5', usb20: 'USB 2.0', usb32: 'USB 3.2', legacy: 'USB 3.1 Legacy Cable and Connector',
  usb4: 'USB4 2.0', pd: 'USB Power Delivery', charging: 'Battery Charging 1.2', 'audio-class': 'USB Audio 2.0', 'naming-2024': 'USB naming guidelines, 2024',
  'naming-32': 'USB 3.2 naming guidelines', 'naming-31': 'USB 3.1 naming guidelines' };
const picture = name => DATA ? DATA.pictures[name] : `${RAW}standards/pictures/${name}.webp`;
const safe = url => /^https:/.test(url) ? url : '#';

async function read(url) {
  const reply = await fetch(url, { cache: 'no-cache' });
  if (!reply.ok) throw new Error(`${reply.status} ${url}`);
  return reply.text();
}

async function newestGuide() {
  try {
    const list = JSON.parse(await read(`https://api.github.com/repos/${REPO}/contents/v6/guides?ref=database`));
    const names = list.map(file => file.name).filter(name => /^usb-helper-\d{4}-\d\d-\d\d\.yaml$/.test(name)).sort();
    if (names.length) return `v6/guides/${names.at(-1)}`;
  } catch { /* GitHub's rate limit: the known file is used */ }
  return FALLBACK_GUIDE;
}

// The lines of one key and everything under it, comments included, exactly as the file has them.
function excerpt(source, key, indent) {
  const lines = source.split('\n');
  const from = lines.findIndex(line => line.startsWith(' '.repeat(indent) + key + ':'));
  if (from < 0) return null;
  let to = from + 1;
  while (to < lines.length && (!lines[to].trim() || lines[to].search(/\S/) > indent)) to++;
  return lines.slice(from, to).map(line => line.slice(indent)).join('\n').trimEnd();
}

function paper(text, standards, guide, source, path) {
  const limits = guide.limits.tiers;
  const av = Math.min(limits.cameras.recommended, limits.audio.recommended);
  // A device in the computer's own port is on tier 2 and each hub adds one (base.yaml).
  const numbers = { av, other: limits.recommended, max: limits.max, avHubs: av - 2, otherHubs: limits.recommended - 2, maxHubs: limits.max - 2 };
  const fill = value => String(value).replace(/\{(\w+)\}/g, (all, key) => key in numbers ? numbers[key] : all);
  let tables = 0, figures = 0;

  const table = (rows, caption) => {
    const box = el('table', {}, caption ? el('caption', {}, `Table ${++tables}. ${caption}`) : null);
    rows.forEach((row, r) => box.append(el('tr', {}, ...row.map((cell, c) =>
      el(r ? 'td' : 'th', r && rows[0][c] ? { 'data-label': fill(rows[0][c]) } : {}, fill(cell))))));
    if (rows[0].length > 2) box.classList.add('wide');
    return box;
  };
  const figure = (content, caption) => el('figure', {}, content, el('figcaption', {}, `Figure ${++figures}. ${caption}`));
  const lead = (head, rest) => el('p', {}, el('strong', {}, fill(head) + ' '), fill(rest));

  const lanes = list => el('div', {}, ...list.map(map => {
    const [[name, colour]] = Object.entries(map);
    return el('div', { class: 'lane' }, el('i', { style: `background:${COLOURS[colour]}` }), name);
  }));
  const node = map => {
    const [[title, sub]] = Object.entries(map).filter(([key]) => key !== 'colour');
    return el('div', { class: 'node' }, el('strong', {}, title), el('small', {}, sub));
  };
  const box = part => el('div', { class: 'part' }, el('h4', {}, part.title),
    part.picture ? el('img', { src: picture(part.picture), alt: part.title, width: part.width }) : null,
    part.lanes || part['cable lanes'] ? lanes(part.lanes || part['cable lanes']) : null,
    part.note ? el('p', {}, part.note) : null);

  // A block of the standards page, taken as it is.
  function taken({ section, kind, match }, caption) {
    const from = standards.sections.find(s => s.name === section);
    // "parts" may be several blocks in a row; the one holding the match is taken.
    const value = from?.blocks.find(b => kind in b && JSON.stringify(b[kind]).includes(match))?.[kind];
    if (value == null) { console.warn(`Not found: ${section}, ${kind}, ${match}`); return null; }
    switch (kind) {
      case 'text': return el('p', {}, value);
      case 'lead': { const [[head, rest]] = Object.entries(value); return lead(head, rest); }
      case 'link': { const [[name, href]] = Object.entries(value); return el('p', {}, el('a', { href: safe(href) }, name)); }
      case 'table': return table(value.rows, caption);
      case 'parts': return figure(el('div', { class: 'parts', style: `--n:${Math.min(value['per row'], 2)}` }, ...value.items.map(box)), caption);
      case 'tree': return figure(el('div', { class: 'tree' }, node(value.top), el('div', { class: 'down' }), node(value.middle),
        el('div', { class: 'down' }), el('div', { class: 'below' }, ...value.below.map(node))), caption);
      default: return null;
    }
  }

  function block(b) {
    if (b.use) return taken(b.use, b.caption);
    const [[kind, value]] = Object.entries(b);
    switch (kind) {
      case 'text': return el('p', {}, fill(value));
      case 'lead': return lead(...value);
      case 'list': return el('ol', {}, ...value.map(item => el('li', {}, fill(item))));
      case 'table': return table(value.rows, value.caption);
      case 'tiers': {
        const grade = tier => tier > limits.max ? `${tier} (over the USB limit)` : tier > av ? `${tier} (over ${av})` : String(tier);
        const rows = [value.head];
        for (let n = 0; n <= limits.max - 2; n++) rows.push([`${n} ${n === 1 ? 'hub' : 'hubs'}`, grade(n + 2), grade(n + 3)]);
        return table(rows, value.caption);
      }
      case 'tree': return figure(el('div', { class: 'devices' }, ...value.rows.map(([depth, name, tier, live]) => {
        const mac = tier ? tier + 1 : 0;
        return el('div', { class: live && mac > av ? 'device over' : 'device', style: `padding-left:${depth * 14}px` },
          el('span', {}, name), el('b', {}, tier ? `${tier} / ${mac}` : ''));
      })), value.caption);
      case 'pictures': return figure(el('div', { class: 'pictures' }, ...value.items.map(([file, name]) =>
        el('div', {}, el('img', { src: picture(file), alt: name }), el('small', {}, name)))), value.caption);
      case 'link': { const [[name, href]] = Object.entries(value); return el('p', {}, el('a', { href: safe(href) }, name)); }
      case 'rules': return el('div', {},
        el('pre', {}, ['limits'].map(key => excerpt(source, key, 0)).filter(Boolean).join('\n\n')),
        el('p', {}, el('a', { href: `https://github.com/${REPO}/blob/database/${path}` },
          `The whole file: ${guide.name} philosophy, signed off ${new Date(guide['signed off'].date).toISOString().slice(0, 10)}`)),
        el('p', {}, el('a', { href: `https://github.com/${REPO}/blob/database/${path.replace(/guides\/.*/, 'base.yaml')}` },
          'The facts from the USB specification: base.yaml')));
      default: return null;
    }
  }

  const slug = name => name.toLowerCase().replace(/[^a-z0-9]+/g, '-');
  const chapters = text.chapters.map((c, i) => el('section', { id: slug(c.title) },
    el('h2', {}, `${i + 1}. ${c.title}`), ...c.blocks.map(block)));
  return [
    el('header', {}, el('p', { class: 'kicker' }, text.publisher), el('h1', {}, text.title), el('p', { class: 'sub' }, text.subtitle)),
    el('nav', { 'aria-label': 'Contents' }, el('ol', {}, ...text.chapters.map(c => el('li', {}, el('a', { href: '#' + slug(c.title) }, c.title))))),
    ...chapters,
    el('section', { class: 'refs' }, el('h2', {}, 'USB-IF documents'),
      el('ul', {}, ...Object.entries(standards.links).filter(([key]) => key in USB_IF).map(([key, href]) =>
        el('li', {}, el('a', { href: safe(href) }, USB_IF[key]))))),
    el('section', { class: 'refs' }, el('h2', {}, 'References'),
      el('ol', {}, ...Object.entries(text.refs).map(([name, href]) => el('li', {}, el('a', { href: safe(href) }, name))))),
  ];
}

(async () => {
  const main = document.getElementById('page');
  try {
    let parts = DATA && [DATA.proav, DATA.standards, DATA.guide, DATA.path];
    if (!parts) {
      const path = await newestGuide();
      parts = [...await Promise.all([read('proav.yaml'), read(RAW + 'standards/usb-standards.yaml'), read(RAW + path)]), path];
    }
    const [proav, standards, guide, path] = parts;
    main.replaceChildren(...paper(jsyaml.load(proav), jsyaml.load(standards), jsyaml.load(guide), guide, path));
    if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView();
  } catch (error) {
    console.error(error);
    main.replaceChildren(el('p', {}, 'The paper could not be loaded. Try again in a moment.'));
  }
})();
