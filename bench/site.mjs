// The website check: the site as site/build.mjs builds it, served from a subfolder as it is when live
// (/scheduler/). Every link and anchor inside it leads somewhere; the home page opens both apps and the
// documentation, and they link back; old addresses are sent on; no page is wider than a phone; the theme is kept.
//
//   node site/build.mjs artifacts/site
//   node bench/site.mjs artifacts/site [screenshot-dir]
//
// Needs the playwright package (NODE_PATH=$(npm root -g) if it is installed globally).
import { createServer } from 'node:http';
import { mkdir, readFile, readdir, stat } from 'node:fs/promises';
import { extname, join } from 'node:path';
import { createRequire } from 'node:module';

const { chromium } = createRequire(import.meta.url)('playwright');
const root = process.argv[2] ?? 'artifacts/site';
const shots = process.argv[3];
if (shots) await mkdir(shots, { recursive: true });
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.svg': 'image/svg+xml', '.webp': 'image/webp' };
const exists = async (p) => { try { return (await stat(p)).isFile(); } catch { return false; } };
const fileOf = (pathname) => pathname.startsWith('/scheduler/') && join(root, pathname.slice(11) + (pathname.endsWith('/') ? 'index.html' : ''));
const server = createServer(async (req, res) => {
  const file = fileOf(decodeURIComponent(new URL(req.url, 'http://x').pathname));
  if (!file || !(await exists(file))) { res.writeHead(404).end(); return; }
  res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(await readFile(file));
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}/scheduler/`;

const checks = [];
const check = (ok, text) => checks.push(`${ok ? 'ok  ' : 'FAIL'} ${text}`);

// ---- every link of the plain pages ----
const pages = ['', 'docs/', ...(await readdir(join(root, 'docs'))).filter((f) => f !== 'index.html').map((f) => `docs/${f}`)];
const html = new Map();
const load = async (pathname) => {
  if (!html.has(pathname)) { const f = fileOf(pathname); html.set(pathname, f && (await exists(f)) ? await readFile(f, 'utf8') : null); }
  return html.get(pathname);
};
const broken = [];
let links = 0;
for (const page of pages) {
  const url = new URL(page, base);
  for (const [, raw] of (await load(url.pathname)).replace(/<pre>[\s\S]*?<\/pre>/g, '').matchAll(/\s(?:href|src)="([^"]*)"/g)) {
    const to = new URL(raw.replace(/&amp;/g, '&'), url);
    // Another site, or the Blaizio UI site beside this one (--ui=/ui/).
    if (to.origin !== url.origin || raw.startsWith('/')) continue;
    links++;
    const target = await load(to.pathname);
    if (target === null) broken.push(`${page || '/'} -> ${raw}`);
    else if (to.hash && !target.includes(`id="${decodeURIComponent(to.hash.slice(1))}"`)) broken.push(`${page || '/'} -> ${raw} (no such heading)`);
  }
}
check(links > 100 && broken.length === 0, `${links} links on ${pages.length} pages lead somewhere${broken.length ? `: not ${broken.join(', ')}` : ''}`);

// ---- in a browser ----
const browser = await chromium.launch();
const context = await browser.newContext({ viewport: { width: 1280, height: 860 }, colorScheme: 'light' });
const page = await context.newPage();
const errors = [];
page.on('pageerror', (e) => errors.push(e.message));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
const at = async (path, selector, text) => {
  await page.waitForURL(base + path, { timeout: 60000 }).catch(() => {});
  const found = await page.waitForSelector(selector, { timeout: 60000 }).then(() => true, () => false);
  check(found && page.url() === base + path, `${text} (${page.url().slice(base.length - 1)})`);
};
await page.goto(base);
await page.click('.hero a:has-text("performance demo")');
await at('performance/', '.bar', 'the home page opens the performance demo');
await page.click('#feature-demos');
await at('demos/', '.g-card', 'the performance demo links to the feature demos');
await page.click('#g-perf');
await at('performance/', '.bar', 'the feature demos link to the performance demo');
await page.click('#home');
await at('', '.hero', 'the performance demo links home');
await page.click('.top a:has-text("Demos")');
await at('demos/', '.g-card', 'the home page opens the feature demos');
await page.click('#g-docs');
await at('docs/', '.doc-cards', 'the feature demos link to the documentation');
await page.goto(`${base}demos/`);
await page.click('#g-home');
await at('', '.hero', 'the feature demos link home');
for (const [from, to, selector] of [
  ['?demo=link-drag', 'demos/?demo=link-drag', '[data-demo-page="link-drag"]'],
  ['?resources=40&events=5', 'performance/?resources=40&events=5', '.bar'],
]) {
  await page.goto(base + from).catch(() => {});
  await at(to, selector, `an old /${from} link is sent on`);
}

// The theme: chosen on the home page, kept in the documentation and in the feature demos.
await page.goto(base);
await page.click('#theme');
const dark = () => page.evaluate(() => getComputedStyle(document.body).backgroundColor);
const home = await dark();
await page.goto(`${base}docs/install.html`);
const docs = await dark();
await page.goto(`${base}demos/`);
const kept = await page.waitForSelector('.gallery.dark', { timeout: 60000 }).then(() => true, () => false);
check(home === 'rgb(15, 14, 21)' && docs === home && kept, `dark, chosen on the home page, is kept in the documentation and the demos (${home}, ${docs}, ${kept})`);
check(errors.length === 0, `no page errors${errors.length ? `: ${errors.join(' | ')}` : ''}`);

// ---- the layout: nothing wider than the screen, links tall enough for a finger ----
for (const [name, options] of [['desktop', { viewport: { width: 1280, height: 860 } }], ['phone', { viewport: { width: 360, height: 740 }, isMobile: true, hasTouch: true }]]) {
  for (const colorScheme of ['light', 'dark']) {
    const c = await browser.newContext({ ...options, colorScheme, deviceScaleFactor: shots ? 2 : 1 });
    const p = await c.newPage();
    const wide = [], small = [];
    for (const path of pages) {
      await p.goto(base + path);
      const seen = await p.evaluate(() => ({
        width: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        small: [...document.querySelectorAll('.top a, .top button, .button, .doc-cards a, .docs-menu summary, .pager a')].filter((e) => e.offsetParent && e.getBoundingClientRect().height < 44).map((e) => e.textContent.trim()),
      }));
      if (seen.width > 0) wide.push(`${path || '/'} by ${seen.width} px`);
      if (name === 'phone' && seen.small.length) small.push(`${path || '/'}: ${seen.small.join(', ')}`);
      if (shots && ['', 'docs/', 'docs/calendar.html', 'docs/performance.html'].includes(path)) {
        await p.evaluate(async () => { document.querySelectorAll('img').forEach((i) => { i.loading = 'eager'; }); await Promise.all([...document.images].map((i) => i.decode().catch(() => {}))); });
        await p.screenshot({ path: join(shots, `${name}-${colorScheme}-${path.replace(/\W+/g, '-') || 'home'}.png`), fullPage: path === '' });
      }
    }
    check(wide.length === 0, `${name}, ${colorScheme}: no page is wider than the screen${wide.length ? `: ${wide.join(', ')}` : ''}`);
    if (name === 'phone') check(small.length === 0, `${name}, ${colorScheme}: buttons are at least 44 px tall${small.length ? `: not ${small.join('; ')}` : ''}`);
    await c.close();
  }
}

await browser.close();
server.close();
console.log(checks.join('\n'));
const failed = checks.filter((c) => c.startsWith('FAIL')).length;
console.log(`\n${checks.length - failed} of ${checks.length} checks passed`);
process.exit(failed ? 1 : 0);
