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

const esc = text => String(text).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
// The face of a USB-C plug: a metal shell with a row of contacts above and below, as in the app.
const TOP = [['A12','GND'],['A11','RX+'],['A10','RX−'],['A9','V+'],['A8','SBU'],['A7','D−'],['A6','D+'],['A5','CC'],['A4','V+'],['A3','TX−'],['A2','TX+'],['A1','GND']];
const BOTTOM = [['B1','GND'],['B2','TX+'],['B3','TX−'],['B4','V+'],['B5','VCONN'],['B6','D+'],['B7','D−'],['B8','SBU'],['B9','V+'],['B10','RX−'],['B11','RX+'],['B12','GND']];
const SIGNAL = { GND: 'ground', 'V+': 'power', CC: 'setup', VCONN: 'setup', 'D+': 'usb2', 'D−': 'usb2', SBU: 'extra' };

const svg = (w, h, body, label) => {
  const box = el('div');
  box.innerHTML = `<svg viewBox="0 0 ${w} ${h}" width="${w}" role="img" aria-label="${esc(label)}">${body}</svg>`;
  return box.firstChild;
};
const word = (x, y, text, size, dim) =>
  `<text x="${x}" y="${y}" font-size="${size}" font-weight="600" text-anchor="middle" fill="currentColor" opacity="${dim ? .6 : 1}">${esc(text)}</text>`;
const contact = (x, y, w, h, colour, edge, width = 2) =>
  `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="3" fill="${colour || '#2C3038'}" stroke="${edge}" stroke-width="${width}"/>`;

function cPlug(has, open = () => false, idle = () => false, label) {
  let body = '<rect x="0" y="32" width="512" height="106" rx="30" fill="#B9C0C9"/><rect x="8" y="40" width="496" height="90" rx="24" fill="#1B1E24"/>';
  [[TOP, 46, 25, 12], [BOTTOM, 94, 153, 165]].forEach(([pins, y, nameY, numberY]) => pins.forEach(([pin, name], i) => {
    const x = 34 + i * 37;
    const loose = open(pin), used = has(pin);
    const shown = used || loose || idle(pin);
    body += word(x + 18.5, nameY, loose ? 'open' : shown ? name : '–', name === 'VCONN' || loose ? 8 : 12, !used || name === 'GND');
    body += word(x + 18.5, numberY, pin, 8, true);
    body += contact(x + 5.5, y, 26, 30, used ? COLOURS[SIGNAL[name] || 'usb3'] : null,
      loose || idle(pin) || used ? '#E7C873' : COLOURS.ground, loose ? 4 : 2);
  }));
  return svg(512, 170, body, label);
}

const POWER = ['A1','A4','A9','A12','B1','B4','B9','B12','A5'];
const TWO = [...POWER, 'A6','A7','B5'];
const FULL = [...TWO, 'A2','A3','A8','A10','A11','B2','B3','B8','B10','B11'];
const usbC = (kind, open = []) => {
  const set = { 'power only': POWER, 'usb 2.0': TWO, 'full-featured': FULL }[kind];
  return cPlug(pin => !set || set.includes(pin), pin => open.includes(pin), undefined, `USB-C plug, ${kind}`);
};
const socket = way => {
  const turned = way === 'turned over';
  const lit = turned ? ['B6','B7'] : ['A6','A7'], waits = turned ? ['A6','A7'] : ['B6','B7'];
  return cPlug(pin => lit.includes(pin), undefined, pin => waits.includes(pin), `USB-C socket, plug ${way}`);
};

function usbA(kind) {
  const data = kind !== 'charging only', fast = kind === 'usb 3';
  const front = [['4','GND','ground'],['3', data ? 'D+' : '–', data && 'usb2'],['2', data ? 'D−' : '–', data && 'usb2'],['1','V+','power']];
  const back = [['5','RX−','usb3'],['6','RX+','usb3'],['7','GND','ground'],['8','TX−','usb3'],['9','TX+','usb3']];
  let body = '<rect x="0" y="18" width="320" height="120" rx="6" fill="#B9C0C9"/><rect x="14" y="32" width="292" height="92" fill="#1B1E24"/>';
  body += `<rect x="20" y="78" width="280" height="42" fill="${fast ? COLOURS.usb2 : '#2C3038'}"/>`;
  front.forEach(([pin, name, colour], i) => {
    body += contact(24 + i * 68 + 11, 84, 42, 30, colour ? COLOURS[colour] : null, colour ? '#E7C873' : COLOURS.ground);
    body += word(24 + i * 68 + 32, 155, `${pin} ${name}`, 12, name === 'GND');
  });
  if (fast) back.forEach(([pin, name, colour], i) => {
    body += contact(35 + i * 50 + 12, 44, 26, 22, COLOURS[colour], '#E7C873');
    body += word(35 + i * 50 + 25, 12, `${pin} ${name}`, 11, name === 'GND');
  });
  return svg(320, 162, body, `USB-A plug, ${kind}`);
}

function plug(part) {
  if (part['usb-c plug']) return usbC(part['usb-c plug'], part['open pins']);
  if (part['usb-a plug']) return usbA(part['usb-a plug']);
  return null;
}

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
    plug(part),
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
      case 'legend': return el('div', { class: 'legend' }, ...Object.entries(value).map(([name, colour]) =>
        el('span', {}, el('i', { style: `background:${COLOURS[colour]}` }), name)));
      case 'heading': return el('h3', {}, value);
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
    ...(text.notice ? [el('p', { class: 'notice' }, text.notice)] : []),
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
