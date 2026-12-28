'use strict';
// Draws the guide from the database branch itself: standards/usb-standards.yaml, its pictures, the newest USB-Helper
// philosophy and proav.yaml. No text of the guide is written here.
const REPO = 'klangche/USB-helper';
const RAW = `https://raw.githubusercontent.com/${REPO}/database/`;
const FALLBACK_GUIDE = 'v6/guides/usb-helper-2026-12-08.yaml';
const COLOURS = { power: '#E5484D', ground: '#4A4F58', setup: '#A86400', usb2: '#0062CC', usb3: '#0E7C66', extra: '#8E4EC6', router: '#A85800' };
const SELF = 'https://klangche.github.io/USB-helper'; // the app's link to this page is left out here
const DATA = window.PREVIEW; // set only in a preview file that carries everything inside it

const el = (tag, attrs = {}, ...kids) => {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) node.setAttribute(key, value);
  node.append(...kids.filter(kid => kid != null));
  return node;
};
const esc = text => String(text).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const safe = url => /^https:/.test(url) ? url : '#';
const picture = name => DATA ? DATA.pictures[name] : `${RAW}standards/pictures/${name}.webp`;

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

function table(rows, widths) {
  const columns = (widths || rows[0].map(() => '*').join(',')).split(',')
    .map(w => `minmax(0,${parseFloat(w) || 1}fr)`).join(' ');
  const box = el('div', { class: rows[0].length > 2 ? 'table wide' : 'table' });
  rows.forEach((row, r) => {
    const line = el('div', { class: r ? 'tr' : 'tr head', style: `grid-template-columns:${columns}` });
    row.forEach((cell, c) => line.append(el('div', r && rows[0][c] ? { 'data-label': rows[0][c] } : {}, String(cell))));
    box.append(line);
  });
  return box;
}

const lead = map => { const [[head, rest]] = Object.entries(map); return el('p', {}, el('strong', {}, head + ' '), rest); };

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

const lanes = list => el('div', {}, ...list.map(map => {
  const [[text, colour]] = Object.entries(map);
  return el('div', { class: 'lane' }, el('i', { style: `background:${COLOURS[colour]}` }), text);
}));
const cableLanes = list => el('div', {}, ...list.map((map, i) => {
  const [[text, colour]] = Object.entries(map);
  return el('div', { class: 'cable' }, el('small', {}, i < 4 ? `Lane ${i + 1}` : 'Pair'),
    el('i', { style: `background:${COLOURS[colour]}` }), el('span', {}, text));
}));

const dialog = document.body.appendChild(el('dialog'));
dialog.addEventListener('click', () => dialog.close());

function drawn(part) {
  if (part.picture) return el('img', { src: picture(part.picture), alt: part.title, width: part.width });
  if (part.lanes) return lanes(part.lanes);
  if (part['cable lanes']) return cableLanes(part['cable lanes']);
  if (part['usb-c plug']) return usbC(part['usb-c plug'], part['open pins']);
  if (part['plug in socket']) return socket(part['plug in socket']);
  if (part['usb-a plug']) return usbA(part['usb-a plug']);
  return null;
}

function drawing(part) {
  const small = drawn(part);
  if (!small) return null;
  const box = el('div', { class: 'zoom', tabindex: 0, role: 'button', 'aria-label': `Enlarge: ${part.title}` }, small);
  const enlarge = () => {
    dialog.replaceChildren(...[el('h3', {}, part.title), drawn(part), part.note ? el('p', {}, part.note) : null].filter(Boolean));
    dialog.showModal();
  };
  box.addEventListener('click', enlarge);
  box.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); enlarge(); } });
  return box;
}

function node(map, colour) {
  const [[title, sub]] = Object.entries(map).filter(([key]) => key !== 'colour');
  return el('div', { class: 'node', style: `border-color:${COLOURS[colour || map.colour || 'usb2']}` }, el('strong', {}, title), el('small', {}, sub));
}

const slug = name => name.toLowerCase().replace(/[^a-z0-9]+/g, '-');

function block(b) {
  const [[kind, value]] = Object.entries(b);
  switch (kind) {
    case 'text': return el('p', {}, value);
    case 'heading': return el('h3', {}, value);
    case 'lead': return lead(value);
    case 'table': return table(value.rows, value.columns);
    case 'legend': return el('div', { class: 'legend' }, ...Object.entries(value).map(([text, colour]) =>
      el('span', {}, el('i', { style: `background:${COLOURS[colour]}` }), text)));
    case 'parts': return el('div', { class: 'parts', style: `--n:${value['per row']}` }, ...value.items.map(part =>
      el('div', { class: 'part' }, el('h4', {}, part.title), drawing(part), part.note ? el('p', {}, part.note) : null)));
    case 'tree': return el('div', { class: 'tree' }, node(value.top), el('div', { class: 'down' }), node(value.middle),
      el('div', { class: 'down' }), el('div', { class: 'fork' }, ...value.below.map(leaf =>
        el('div', {}, el('div', {}, el('div', { class: 'down' }), node(leaf))))));
    case 'link': { const [[text, href]] = Object.entries(value); if (href.startsWith(SELF)) return null; return el('p', {}, el('a', { href: safe(href) }, text)); }
    case 'go to': { const [[text, name]] = Object.entries(value); return el('p', {}, el('a', { href: '#' + slug(name) }, text)); }
    default: return null; // a kind added later: the rest of the guide still shows
  }
}

const numbersFrom = limits => ({ av: Math.min(limits.cameras.recommended, limits.audio.recommended), other: limits.recommended, max: limits.max });
const filler = numbers => value => String(value).replace(/\{(av|other|max)\}/g, (_, key) => numbers[key]);

function hero(text, numbers) {
  const fill = filler(numbers);
  return el('div', { class: 'hero' },
    el('h1', {}, 'USB guide for pro AV'),
    el('p', {}, text.hero),
    el('div', { class: 'stats' }, ...text.stats.map(([n, label], i) =>
      el('div', { class: `stat s${i}` }, el('b', {}, fill(n)), el('span', {}, fill(label))))),
    el('p', { class: 'by' }, el('a', { href: `https://github.com/${REPO}` }, 'USB-Helper')));
}

function proAv(text, numbers) {
  const fill = filler(numbers);
  return el('section', { class: 'proav', id: 'pro-av' },
    el('h2', {}, fill(text.title)),
    table(text.table.map(row => row.map(fill))),
    el('h3', {}, 'Because'),
    ...text.because.map(([head, rest]) => lead({ [fill(head)]: fill(rest) })),
    el('p', { class: 'source' }, fill(text.note)));
}

// A device in the computer's own port is on tier 2 and each hub adds one (base.yaml, tiers).
function tryIt(text, numbers) {
  const words = text.levels;
  const level = (tier, recommended) => tier > numbers.max ? 'fault' : tier > recommended ? 'warn' : 'ok';
  const hubs = el('input', { type: 'range', min: 0, max: numbers.max - 1, value: 2, id: 'hubs' });
  const count = el('output', { for: 'hubs' });
  const laptop = el('input', { type: 'checkbox', id: 'laptop' });
  const chain = el('ol', { class: 'chain' });
  const verdicts = el('div', { class: 'verdicts', 'aria-live': 'polite' });
  const draw = () => {
    const own = laptop.checked ? 1 : 0, outside = Number(hubs.value), tier = 2 + own + outside;
    count.value = outside;
    const steps = ['Computer', ...(own ? ['Built-in hub'] : []), ...Array(outside).fill('Hub'), 'Device'];
    chain.replaceChildren(...steps.map((name, i) =>
      el('li', { class: level(i + 1, numbers.av) }, el('b', {}, String(i + 1)), name)));
    verdicts.replaceChildren(...[['Camera and audio', numbers.av], ['Everything else', numbers.other]].map(([what, recommended]) => {
      const state = level(tier, recommended);
      return el('div', { class: `verdict ${state}` }, el('span', {}, `${what}, tier ${tier}`), el('strong', {}, words[state]));
    }));
  };
  hubs.addEventListener('input', draw);
  laptop.addEventListener('change', draw);
  draw();
  return el('section', { id: 'try' },
    el('h2', {}, text.title), el('p', {}, text.text),
    el('label', { class: 'field', for: 'hubs' }, el('span', {}, text.hubs + ': ', count), hubs),
    el('label', { class: 'check' }, laptop, text.laptop),
    chain, verdicts);
}

// The lines of one key and everything under it, comments included, exactly as the file has them.
function excerpt(source, key, indent = 0) {
  const lines = source.split('\n');
  const from = lines.findIndex(line => line.startsWith(' '.repeat(indent) + key + ':'));
  if (from < 0) return null;
  let to = from + 1;
  while (to < lines.length && (!lines[to].trim() || lines[to].search(/\S/) > indent)) to++;
  return lines.slice(from, to).map(line => line.slice(indent)).join('\n').trimEnd();
}

function code(yaml) {
  if (!yaml) return null;
  const pre = el('pre');
  for (const line of yaml.split('\n')) {
    const at = line.search(/(^|\s)#/);
    const body = at < 0 ? line : line.slice(0, at);
    const key = body.match(/^(\s*)([^:#]+:)(.*)$/);
    if (key) pre.append(key[1], el('span', { class: 'k' }, key[2]), el('span', { class: 'v' }, key[3]));
    else pre.append(body);
    if (at >= 0) pre.append(el('span', { class: 'c' }, line.slice(at)));
    pre.append('\n');
  }
  return pre;
}

function rules(text, source, base, guide, path) {
  const url = `https://github.com/${REPO}/blob/database/${path}`;
  const notes = guide.notes || [];
  const note = marker => notes.find(n => n.includes(marker));
  const rule = (title, why, ...yaml) => el('div', { class: 'rule' }, el('h3', {}, title),
    why ? el('p', {}, el('strong', {}, 'Why: '), why) : null, ...yaml.map(code));
  return el('section', { id: 'rules' },
    el('p', { class: 'where' }, `${guide.name} philosophy, signed off ${new Date(guide['signed off'].date).toISOString().slice(0, 10)}`),
    el('h2', {}, text.title), el('p', {}, text.text),
    el('p', {}, el('a', { class: 'button', href: url }, text.link)),
    rule('Cameras and audio', note('cameras and audio get'), excerpt(source, 'cameras', 4), excerpt(source, 'audio', 4)),
    rule('Every device', null, excerpt(source, 'tiers', 2)?.split('\n').slice(0, 3).join('\n')),
    rule('What a tier is', null, excerpt(base, 'max_tiers', 2), excerpt(base, 'tiers', 2)),
    rule("The computer's own hubs", note('Changed on 2026-12-01 by the owner (#457)'), excerpt(source, 'computer_hubs')),
    el('details', {}, el('summary', {}, `Every change and why (${notes.length} notes)`), ...notes.map(n => el('p', {}, n))),
    el('details', {}, el('summary', {}, 'The whole file'), code(source)));
}

function show(standards, proav, guide, base, source, path) {
  const links = standards.links || {};
  const main = document.getElementById('page');
  const goto = document.getElementById('goto');
  const numbers = numbersFrom(guide.limits.tiers);
  document.getElementById('hero').replaceChildren(hero(proav, numbers));
  main.replaceChildren(proAv(proav, numbers), tryIt(proav.try, numbers), rules(proav.rules, source, base, guide, path));
  goto.replaceChildren(new Option('Go to section', ''), new Option('Pro AV limits', 'pro-av'), new Option(proav.try.title, 'try'), new Option('The rules', 'rules'));
  const groups = {};
  for (const s of standards.sections) {
    const group = groups[s.group] ||= goto.appendChild(el('optgroup', { label: s.group }));
    group.append(new Option(s.name, slug(s.name)));
    main.append(el('section', { id: slug(s.name) },
      el('p', { class: 'where' }, s.group === s.name ? s.group : `${s.group} · ${s.name}`),
      el('h2', {}, s.title),
      ...s.blocks.map(block),
      el('p', { class: 'source' }, 'Source: ', ...Object.entries(s.sources).map(([text, key]) => el('a', { href: safe(links[key] || key) }, text)))));
  }
  goto.onchange = () => { if (goto.value) location.hash = goto.value; goto.value = ''; };
  if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView();
}

// Cards rise gently into view; nothing moves when the system asks for reduced motion.
function reveal() {
  if (matchMedia('(prefers-reduced-motion: reduce)').matches || !('IntersectionObserver' in window)) return;
  const seen = new IntersectionObserver(entries => entries.forEach(entry => {
    if (entry.isIntersecting) { entry.target.classList.remove('below'); seen.unobserve(entry.target); }
  }));
  for (const card of document.querySelectorAll('main section')) {
    if (card.getBoundingClientRect().top > innerHeight) { card.classList.add('below'); seen.observe(card); }
  }
}

(async () => {
  try {
    let parts = DATA && [DATA.standards, DATA.proav, DATA.guide, DATA.base, DATA.path];
    if (!parts) {
      const path = await newestGuide();
      parts = [...await Promise.all([read(RAW + 'standards/usb-standards.yaml'), read('proav.yaml'), read(RAW + path),
        read(RAW + path.replace(/guides\/.*/, 'base.yaml'))]), path];
    }
    const [standards, proav, guide, base, path] = parts;
    show(jsyaml.load(standards), jsyaml.load(proav), jsyaml.load(guide), base, guide, path);
    reveal();
  } catch (error) {
    console.error(error);
    document.getElementById('page').replaceChildren(el('p', {}, 'The guide could not be loaded. Try again in a moment.'));
  }
})();
