// Builds the scheduler's website: the home page (index.html), the documentation (/docs/, made from
// README.md and docs/server-rendering.md, so it never says anything else than they do), the performance
// demo (/performance/) and the feature demos (/demos/).
//
//   npm ci --prefix site
//   node site/build.mjs <out> [--web=artifacts/web] [--gallery=artifacts/gallery] [--ui=<url of the Blaizio UI site>]
//
// Every link inside the site is relative, so it works from any folder. A heading, a page or a link that is
// no longer there stops the build.
import { cp, mkdir, readFile, readdir, rm, writeFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Marked } from 'marked';

const here = dirname(fileURLToPath(import.meta.url));
const root = dirname(here);
const args = process.argv.slice(2);
const option = (name, fallback) => args.find((a) => a.startsWith(`--${name}=`))?.slice(name.length + 3) ?? fallback;
const out = args.find((a) => !a.startsWith('--'));
if (!out) throw new Error('Usage: node site/build.mjs <out> [--web=dir] [--gallery=dir] [--ui=url]');
const web = option('web', 'artifacts/web');
const gallery = option('gallery', 'artifacts/gallery');
const ui = option('ui', 'https://james-j-li.github.io/blaizio-netwasm/').replace(/\/*$/, '/');
const repository = 'https://github.com/james-j-li/netwasm-scheduler';

const escape = (s) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
const read = (...path) => readFile(join(root, ...path), 'utf8');

// ---- the documentation's pages ------------------------------------------------------------------------
// `sections` are README.md's own "## " headings, in order; a `file` is a whole document.
const pages = [
  { slug: 'install', group: 'Start', title: 'Install and use', blurb: 'The packages, a timeline in a NetWasm.UI app, and the engine on a server.', sections: ['Use it'] },
  { slug: 'features', group: 'Start', title: 'What it does', blurb: 'Every feature of the timeline and the engine in one list.', sections: ['What it does'] },
  { slug: 'touch', group: 'Start', title: 'Phones and touch', blurb: 'What a finger does, and how to offer it in your own menus.', sections: ['Phones and touch'] },
  { slug: 'callbacks', group: 'Timeline', title: 'Callbacks', blurb: 'Clicks, drags, selection and the visible range.', sections: ['Callbacks'] },
  { slug: 'edit-rules', group: 'Timeline', title: 'Edit rules and the time axis', blurb: 'Who may change what, and which hours and days are shown.', sections: ['Edit rules and the time axis'] },
  { slug: 'data', group: 'Timeline', title: 'Data in and out', blurb: 'Lazy loading, drag in, calendar files, CSV, pictures and print.', sections: ['Data in and out'] },
  { slug: 'repeating', group: 'Timeline', title: 'Repeating, time zones, languages', blurb: 'Series, daylight saving, ten languages and right to left.', sections: ['Repeating, time zones and languages'] },
  { slug: 'calendar', group: 'More views', title: 'Calendar', blurb: 'Day, week, month, list, year and resource columns.', sections: ['Calendar'] },
  { slug: 'my-schedule', group: 'More views', title: 'My schedule', blurb: 'One person\'s own schedule on a phone.', sections: ['My schedule'] },
  { slug: 'assistant', group: 'More views', title: 'Assistant', blurb: 'Questions, previewed proposals and tools for a model.', sections: ['Assistant'] },
  { slug: 'performance', group: 'Under the hood', title: 'Benchmarks and design', blurb: 'What was measured, how the work is divided, what we learned.', sections: ['Results', 'What it found', 'What is in it'] },
  { slug: 'server-rendering', group: 'Under the hood', title: 'Server rendering', blurb: 'The timeline and the calendar rendered per request.', file: 'docs/server-rendering.md' },
  { slug: 'contributing', group: 'Under the hood', title: 'Build, test, release', blurb: 'Run the repository, its tests, and the skills for AI coding tools.', sections: ['Next', 'Build with AI', 'In the family', 'Run it', 'Releasing', 'Special thanks', 'Licence'] },
];

// README.md by its "## " headings (not the ones inside a code block).
function sectionsOf(markdown) {
  const sections = new Map();
  let name = '', fenced = false;
  for (const line of markdown.split('\n')) {
    if (/^\s*(```|~~~)/.test(line)) fenced = !fenced;
    const heading = !fenced && /^## (.+)$/.exec(line);
    if (heading) name = heading[1].trim();
    sections.set(name, (sections.get(name) ?? '') + line + '\n');
  }
  return sections;
}

const plain = (html) => html.replace(/<[^>]+>/g, '').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&#39;/g, "'").replace(/&amp;/g, '&');
// The id GitHub gives a heading, so README's own links keep working.
const slugOf = (text) => text.toLowerCase().trim().replace(/[^\p{L}\p{N}\s_-]/gu, '').replace(/\s/g, '-');

const problems = [];
const readme = await read('README.md');
const sections = sectionsOf(readme);
const placed = new Set(['', 'Feature demos', ...pages.flatMap((p) => p.sections ?? [])]);
for (const name of sections.keys()) if (!placed.has(name)) problems.push(`README.md "## ${name}" is on no documentation page: add it to \`pages\``);

for (const page of pages) {
  const parts = page.file ? [await read(page.file)] : page.sections.map((name) => {
    if (!sections.has(name)) problems.push(`README.md has no "## ${name}" (page ${page.slug})`);
    return sections.get(name) ?? '';
  });
  page.source = parts.join('\n');
  page.headings = [];
}

// First pass: which page has which heading. Second: the HTML, with README's links pointed at the site.
const anchors = new Map([['feature-demos', '../demos/']]);
function render(page, resolve) {
  const seen = new Map();
  page.headings = [];
  const marked = new Marked({
    gfm: true,
    renderer: {
      heading({ tokens, depth }) {
        const html = this.parser.parseInline(tokens);
        const base = slugOf(plain(html));
        const n = seen.get(base) ?? 0;
        seen.set(base, n + 1);
        const id = n ? `${base}-${n}` : base;
        page.headings.push({ id, depth, text: plain(html) });
        // A page's title is its own h1: a lone section's heading would only say it again.
        if (depth === 1 || (depth === 2 && page.sections?.length === 1)) return `<span id="${id}"></span>\n`;
        return `<h${depth} id="${id}">${html} <a class="anchor" href="#${id}" aria-label="Link to this section">#</a></h${depth}>\n`;
      },
      link({ href, title, tokens }) {
        return `<a href="${escape(resolve(href, page))}"${title ? ` title="${escape(title)}"` : ''}>${this.parser.parseInline(tokens)}</a>`;
      },
      image({ href, text }) {
        return `<img src="${escape(resolve(href, page, true))}" alt="${escape(text)}" loading="lazy">`;
      },
      table(token) {
        const cell = (c, tag) => `<${tag}>${this.parser.parseInline(c.tokens)}</${tag}>`;
        const head = token.header.some((c) => c.text) ? `<thead><tr>${token.header.map((c) => cell(c, 'th')).join('')}</tr></thead>` : '';
        return `<div class="table" tabindex="0"><table>${head}<tbody>${token.rows.map((r) => `<tr>${r.map((c) => cell(c, 'td')).join('')}</tr>`).join('\n')}</tbody></table></div>\n`;
      },
    },
  });
  return marked.parse(page.source);
}
for (const page of pages) {
  render(page, (href) => href);
  for (const h of page.headings) if (!anchors.has(h.id)) anchors.set(h.id, `${page.slug}.html#${h.id}`);
}

const live = 'https://(?:james-j-li\\.github\\.io/netwasm-scheduler|jamesli\\.app/scheduler)/';
const liveUi = 'https://(?:james-j-li\\.github\\.io/blaizio-netwasm|jamesli\\.app/ui)/';
function resolve(href, page, image) {
  if (href.startsWith('#')) {
    const id = href.slice(1);
    if (page.headings.some((h) => h.id === id)) return href;
    if (!anchors.has(id)) problems.push(`${page.slug}: the link ${href} leads to no heading`);
    return anchors.get(id) ?? href;
  }
  // The live sites' own addresses stay on the copy of the site being read.
  const own = new RegExp(`^${live}(.*)$`).exec(href);
  if (own) return `../${own[1]}`;
  const theirs = new RegExp(`^${liveUi}(.*)$`).exec(href);
  if (theirs) return ui + theirs[1];
  if (/^[a-z]+:/i.test(href)) return href;
  // A file of the repository, relative to the document it is linked from.
  const file = new URL(href, `http://x/${page.file ?? 'README.md'}`);
  const path = file.pathname.slice(1);
  if (!existsSync(join(root, path))) problems.push(`${page.slug}: ${href} is not in the repository`);
  if (path === 'docs/server-rendering.md') return `server-rendering.html${file.hash}`;
  return image ? `https://raw.githubusercontent.com/james-j-li/netwasm-scheduler/HEAD/${path}` : `${repository}/blob/HEAD/${path}${file.hash}`;
}

// ---- the pages around it ------------------------------------------------------------------------------

const version = /<Version>([^<]+)<\/Version>/.exec(await read('Directory.Build.props'))[1];
const demos = new Set([...readme.matchAll(/\/demos\/\?demo=([a-z0-9-]+)/g)].map((m) => m[1]));
const partial = {};
for (const name of ['head', 'header', 'footer']) partial[name] = await readFile(join(here, 'partials', `${name}.html`), 'utf8');

// {{name}} in a template; {{> name}} is a partial. `up` leads from the page to the site's root.
function fill(template, values) {
  const html = template.replace(/\{\{> (\w+)\}\}/g, (_, name) => partial[name]);
  return html.replace(/\{\{(\w+)\}\}/g, (_, name) => {
    if (!(name in values)) throw new Error(`Nothing to fill {{${name}}} with`);
    return values[name];
  });
}
const common = { version, demos: String(demos.size), ui, repository };

await rm(out, { recursive: true, force: true });
await mkdir(join(out, 'docs'), { recursive: true });
await cp(web, join(out, 'performance'), { recursive: true });
await cp(gallery, join(out, 'demos'), { recursive: true });
await cp(join(here, 'img'), join(out, 'img'), { recursive: true });
for (const file of ['site.css', 'site.js', 'icon.svg']) await cp(join(here, file), join(out, file));

const home = fill(await readFile(join(here, 'index.html'), 'utf8'), {
  ...common, up: './', onHome: ' aria-current="page"', onDocs: '',
  title: 'NetWasm Scheduler: a resource timeline and calendar in C#',
  description: 'A resource timeline, a calendar and a scheduling engine in C#. It runs as WebAssembly in the browser and scrolls 100,000 events at 60 frames a second.',
});
for (const [, id] of home.matchAll(/demos\/\?demo=([a-z0-9-]+)/g)) if (!demos.has(id)) problems.push(`index.html: there is no demo "${id}"`);
await writeFile(join(out, 'index.html'), home);

const template = await readFile(join(here, 'docs.html'), 'utf8');
const groups = [...new Set(pages.map((p) => p.group))];
const nav = (current) => groups.map((g) => `<h2>${g}</h2><ul>${pages.filter((p) => p.group === g)
  .map((p) => `<li><a href="${p.slug}.html"${p === current ? ' aria-current="page"' : ''}>${escape(p.title)}</a></li>`).join('')}</ul>`).join('\n');
const docsPage = (page, body, toc, pager) => fill(template, {
  ...common, up: '../', onHome: '', onDocs: ' aria-current="page"',
  title: `${escape(page.title)} · NetWasm Scheduler docs`, description: escape(page.blurb),
  heading: escape(page.title), lead: escape(page.blurb), nav: nav(page), body, toc, pager,
});
for (const [i, page] of pages.entries()) {
  const body = render(page, resolve);
  const top = page.sections?.length === 1 || page.file ? [2, 3] : [2];
  const inPage = page.headings.filter((h) => top.includes(h.depth) && !(h.depth === 2 && page.sections?.length === 1));
  const toc = inPage.length > 1 ? `<nav class="toc" aria-label="On this page"><h2>On this page</h2><ul>${inPage.map((h) => `<li class="d${h.depth}"><a href="#${h.id}">${escape(h.text)}</a></li>`).join('')}</ul></nav>` : '';
  const step = (p, word, cls) => (p ? `<a class="${cls}" href="${p.slug}.html"><span>${word}</span>${escape(p.title)}</a>` : '');
  await writeFile(join(out, 'docs', `${page.slug}.html`), docsPage(page, body, toc, step(pages[i - 1], 'Previous', 'prev') + step(pages[i + 1], 'Next', 'next')));
}
const cards = groups.map((g) => `<h2>${g}</h2><div class="doc-cards">${pages.filter((p) => p.group === g)
  .map((p) => `<a href="${p.slug}.html"><strong>${escape(p.title)}</strong><span>${escape(p.blurb)}</span></a>`).join('')}</div>`).join('\n');
await writeFile(join(out, 'docs', 'index.html'), docsPage({ title: 'Documentation', blurb: 'How to install the scheduler, what it can do, and how it works inside.' }, cards, '', ''));

if (problems.length) {
  console.error([...new Set(problems)].join('\n'));
  process.exit(1);
}
console.log(`${out}: the home page, ${pages.length + 1} documentation pages, /performance/ and /demos/ (${demos.size} demos, v${version}; Blaizio UI at ${ui}; ${(await readdir(out)).join(', ')})`);
