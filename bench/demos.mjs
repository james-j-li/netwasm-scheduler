// The feature demo check: opens the gallery app (src/Scheduling.Gallery) in Chromium and checks every
// demo in src/Scheduling.Demos - a card and a rail entry each, and on its page no console or page
// errors, bars in its box, its controls, its code - then plays one step per group (and one per newer
// demo) with the mouse and sees it tick. Not a benchmark: nothing here is timed, so it runs in CI.
//
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
//   dotnet publish src/Scheduling.Web -c Release -o artifacts/web      # optional: the redirect check
//   node bench/demos.mjs artifacts/gallery [screenshot-dir] [web-dir=artifacts/web]
//
// The gallery is served at /demos/ and the performance demo (when its folder exists) at /, as on GitHub
// Pages. With a screenshot directory, each demo page is saved there as <id>.png (and the index as
// index.png); DARK=1 takes them in dark mode.
// Needs the playwright package (NODE_PATH=$(npm root -g) if it is installed globally).
import { createServer } from 'node:http';
import { readFile, readdir, stat, mkdir } from 'node:fs/promises';
import { extname, join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const root = process.argv[2] ?? 'artifacts/gallery';
const shots = process.argv[3] || undefined;
const webRoot = process.argv[4] ?? 'artifacts/web';
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };

const exists = async (p) => { try { return (await stat(p)).isFile(); } catch { return false; } };
const hasWeb = await exists(join(webRoot, 'index.html'));
const server = createServer(async (req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (path === '/demos') { res.writeHead(301, { location: '/demos/' }).end(); return; }
  if (path.endsWith('/')) path += 'index.html';
  const file = path.startsWith('/demos/') ? join(root, path.slice(6)) : join(webRoot, path);
  if (!(await exists(file))) { res.writeHead(404).end(); return; }
  res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(await readFile(file));
}).listen(0);
const origin = `http://127.0.0.1:${server.address().port}`;
const base = `${origin}/demos`;

// ---- the catalog, from its source: every `new("id", DemoCatalog.Group, ...)` -----------------------
const demosDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'src', 'Scheduling.Demos', 'Demos');
const catalog = [];
const noTimeline = new Set();
for (const file of (await readdir(demosDir)).filter((f) => f.endsWith('.cs')).sort()) {
  const text = await readFile(join(demosDir, file), 'utf8');
  for (const m of text.matchAll(/new\("([a-z0-9-]+)", DemoCatalog\.(\w+),/g)) catalog.push({ id: m[1], group: m[2] });
  // A demo that is only a card (HasTimeline = false) has no box: the id before the flag is its own.
  for (const m of text.matchAll(/HasTimeline = false/g)) {
    const before = [...text.slice(0, m.index).matchAll(/new\("([a-z0-9-]+)", DemoCatalog\./g)].pop();
    if (before) noTimeline.add(before[1]);
  }
}

const checks = [];
const check = (ok, what) => { checks.push(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) process.exitCode = 1; };

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1280, height: 900 }, deviceScaleFactor: 1 });
if (process.env.DARK) await page.addInitScript(() => localStorage.setItem('theme', 'dark'));
let errors = [];
page.on('pageerror', (e) => errors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
if (shots) await mkdir(shots, { recursive: true });

const settle = async () => {
  await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'), null, { timeout: 5000 }).catch(() => {});
};
const open = async (id) => {
  await page.goto(`${base}/?demo=${id}`);
  await page.waitForSelector(`[data-demo-page="${id}"]`, { timeout: 60000 });
  if (!noTimeline.has(id)) await page.waitForSelector('[data-demo-box] .bar', { timeout: 10000 }).catch(() => {});
  await settle();
};
const done = (n) => page.evaluate((n) => document.querySelector(`.g-step[data-step="${n}"]`)?.classList.contains('done') ?? false, n);
const tick = (n) => page.waitForFunction((n) => document.querySelector(`.g-step[data-step="${n}"]`)?.classList.contains('done'), n, { timeout: 5000 }).then(() => true, () => false);
const bar = (name) => page.evaluate((name) => {
  const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => b.getAttribute('aria-label') === name);
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { id: b.dataset.id, x: r.left + r.width / 2, y: r.top + r.height / 2, left: r.left, right: r.right };
}, name);

// ---- the index -------------------------------------------------------------------------------------
check(catalog.length >= 21 && new Set(catalog.map((d) => d.id)).size === catalog.length, `the catalog source lists ${catalog.length} demos, each id once`);
await page.goto(`${base}/?demo=`);
await page.waitForSelector('.g-card', { timeout: 60000 });
const index = await page.evaluate(() => ({
  cards: [...document.querySelectorAll('a.g-card[data-card]')].map((a) => a.dataset.card),
  rail: [...document.querySelectorAll('.g-rail-list a[data-demo]')].map((a) => a.dataset.demo),
  pick: [...document.querySelectorAll('#g-pick option')].map((o) => o.value),
  title: document.title,
}));
const missing = (list) => catalog.filter((d) => !list.includes(d.id)).map((d) => d.id);
check(missing(index.cards).length === 0 && index.cards.length === catalog.length, `every demo has a card on the index (${index.cards.length}; missing: ${missing(index.cards).join(', ') || 'none'})`);
check(missing(index.rail).length === 0 && index.rail.length === catalog.length, `every demo has a rail entry (${index.rail.length}; missing: ${missing(index.rail).join(', ') || 'none'})`);
check(missing(index.pick).length === 0, `every demo is in the narrow-screen select (${index.pick.length} options)`);
check(/Feature demos/.test(index.title), `the index sets the document title (“${index.title}”)`);
check(errors.length === 0, `the index opens with no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);
if (shots) await page.screenshot({ path: join(shots, 'index.png'), fullPage: true });

errors = [];
await page.goto(`${base}/?demo=no-such-demo`);
await page.waitForSelector('.g-card', { timeout: 60000 });
const notice = await page.evaluate(() => document.querySelector('.g-notice')?.textContent ?? '');
check(/no-such-demo/.test(notice), `an unknown id shows the index with a notice (“${notice}”)`);

// ---- every demo ------------------------------------------------------------------------------------
for (const { id } of catalog) {
  errors = [];
  await open(id);
  const p = await page.evaluate(() => {
    const pageEl = document.querySelector('[data-demo-page]');
    return {
      title: document.title,
      h1: document.querySelector('.g-demo h1')?.textContent ?? '',
      bars: document.querySelectorAll('[data-demo-box] .bar').length,
      box: !!document.querySelector('[data-demo-box]'),
      controls: document.querySelectorAll('.g-demo [data-control]').length,
      expected: Number(pageEl?.getAttribute('data-controls') ?? -1),
      code: document.querySelector('.g-code pre code')?.textContent?.trim().length ?? 0,
      steps: document.querySelectorAll('.g-step').length,
      doneAtStart: document.querySelectorAll('.g-step.done').length,
      active: document.querySelector('.g-rail-list a.active')?.dataset.demo,
    };
  });
  const what = [];
  if (errors.length) what.push(`errors: ${errors.join(' | ')}`);
  if (noTimeline.has(id) ? p.box : p.bars === 0) what.push(noTimeline.has(id) ? 'a box it should not have' : 'no bars');
  if (p.controls < p.expected || p.expected < 0) what.push(`${p.controls} of ${p.expected} controls`);
  if (p.code === 0) what.push('no code');
  if (!p.h1 || !p.title.startsWith(p.h1)) what.push(`title “${p.title}”`);
  if (p.doneAtStart > 0) what.push(`${p.doneAtStart} step(s) done before anything was tried`);
  if (p.active !== id) what.push(`rail marks ${p.active}`);
  check(what.length === 0, `${id}: ${p.bars} bars, ${p.controls} controls, ${p.steps} steps, ${p.code} chars of code${what.length ? ' - ' + what.join('; ') : ''}`);
  if (shots) await page.screenshot({ path: join(shots, `${id}.png`), fullPage: true });
}

// ---- one step per group, played ----------------------------------------------------------------------
errors = [];
// Editing: drag across empty space to add an event, Delete it, Ctrl+Z brings it back.
await open('create-delete');
const empty = await page.evaluate(() => {
  for (const row of document.querySelectorAll('[data-demo-box] .tl-row')) {
    const r = row.getBoundingClientRect();
    const y = r.top + r.height / 2;
    for (let x = r.left + 20; x < r.right - 120; x += 20) {
      let clear = true;
      for (let dx = -10; dx <= 110 && clear; dx += 6) {
        const el = document.elementFromPoint(x + dx, y);
        clear = el?.closest('.tl-row') === row && !el.closest('.bar');
      }
      if (clear) return { x, y };
    }
  }
  return null;
});
if (empty) {
  await page.mouse.move(empty.x, empty.y);
  await page.mouse.down();
  await page.mouse.move(empty.x + 80, empty.y, { steps: 8 });
  await page.mouse.up();
}
const created = await tick(1);
await settle();
await page.keyboard.press('Escape');
const target = await bar('Cut panels');
await page.mouse.click(target.x, target.y);
await page.keyboard.press('Delete');
const deleted = await tick(2);
await page.keyboard.press('Control+z');
const undone = await tick(3);
check(empty && created && deleted && undone && !!(await bar('Cut panels')), `Editing (create-delete): a drag on empty space, Delete and Ctrl+Z tick all three steps`);

// Reset: the same page built again, nothing done.
await page.click('#g-reset');
await settle();
check(!(await done(1)) && !(await done(2)) && !!(await bar('Cut panels')), 'Reset demo builds the demo again with no step done');

// Look: Solid bars.
await open('bar-styles');
await page.click('[data-control="bars"] [data-option="Solid"]');
check(await tick(1), 'Look (bar-styles): the Solid option ticks its step');

// Links: the dot at the end of Design dropped on Build.
await open('link-drag');
const design = await bar('Design');
await page.mouse.move(design.x, design.y, { steps: 2 });
await page.waitForFunction((id) => document.querySelector('.tl-link-handle.open')?.dataset.id === id, design.id, { timeout: 3000 }).catch(() => {});
const handle = await page.evaluate(() => { const h = document.querySelector('.tl-link-handle.open'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; });
const build = await bar('Build');
if (handle && build) {
  await page.mouse.move(handle.x, handle.y);
  await page.mouse.down();
  await page.mouse.move(build.x, build.y, { steps: 10 });
  await page.mouse.up();
}
check(!!handle && await tick(1), 'Links (link-drag): dragging the dot of Design onto Build ticks its step');

// Rich events: hide the warning tone.
await open('time-ranges');
await page.click('[data-control="warning"]');
check(await tick(1), 'Rich events (time-ranges): the Warning switch ticks its step');

// Engine: Level.
await open('levelling');
const overlapping = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-conflicts:not(.none)').length);
await page.click('[data-control="level"]');
check(await tick(1), `Engine (levelling): Level ticks its step (${overlapping} rows marked as over-booked before)`);

// Grid: the Role header sorts, then sorts descending.
await open('columns');
await page.click('[data-demo-box] .tl-col-head[data-col="role"] .tl-sort');
const sorted = await tick(1);
await page.click('[data-demo-box] .tl-col-head[data-col="role"] .tl-sort');
check(sorted && await tick(2), 'Grid (columns): clicking the Role header twice ticks sort and descending');

// Navigation: the Months preset.
await open('zoom');
await page.click('[data-control="preset"] [data-option="Months"]');
check(await tick(2), 'Navigation (zoom): the Months preset ticks its step');
// ---- one step for each demo added since the gallery (0.6) -------------------------------------------
// Grid (row-menu): a right-click on a crew's name in the grid calls OnRowContextMenu.
await open('row-menu');
const crewRow = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .tl-labels > .tl-row-label')?.getBoundingClientRect(); return r ? { x: r.left + 30, y: r.top + r.height / 2 } : null; });
if (crewRow) await page.mouse.click(crewRow.x, crewRow.y, { button: 'right' });
check(!!crewRow && await tick(1) && !!(await page.$('.g-popup')), 'Grid (row-menu): a right-click on a crew in the grid ticks its step and opens the page\'s row menu');
await page.keyboard.press('Escape');

// Links (link-types): the start dot of Pour dropped on the left half of Screed makes a start-to-start link.
// The link dots of a bar: its end (side "f") or its start (side "s"), dropped on a quarter of another bar.
const dragDot = async (fromName, side, toName, half) => {
  const from = await bar(fromName);
  if (!from) return false;
  await page.mouse.move(from.x, from.y, { steps: 2 });
  const sel = side === 's' ? '.tl-link-handle.start.open' : '.tl-link-handle.open:not(.start)';
  await page.waitForFunction((sel) => !!document.querySelector(sel), sel, { timeout: 3000 }).catch(() => {});
  const dot = await page.evaluate((sel) => { const h = document.querySelector(sel); if (!h) return null; const r = h.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; }, sel);
  const to = await bar(toName);
  if (!dot || !to) return false;
  await page.mouse.move(dot.x, dot.y);
  await page.mouse.down();
  const x = half === 's' ? to.left + (to.right - to.left) / 4 : to.right - (to.right - to.left) / 4;
  await page.mouse.move(x, to.y, { steps: 10 });
  const pill = await page.evaluate(() => document.querySelector('.tl-pill.open')?.textContent ?? '');
  await page.mouse.up();
  await settle();
  return pill;
};
await open('link-types');
const ssPill = await dragDot('Pour', 's', 'Screed', 's');
check(/^SS/.test(ssPill || '') && await tick(1), `Links (link-types): the start dot of Pour on Screed's left half says SS and ticks its step (${ssPill})`);

// Rules (constraints): Frame dragged a day later; Inspect can no longer start by its date.
const dragBar = async (name, dx, { edge = false, alt = false } = {}) => {
  const b = await bar(name);
  if (!b) return false;
  const x = edge ? b.right - 2 : b.x;
  await page.mouse.move(x, b.y);
  if (alt) await page.keyboard.down('Alt');
  await page.mouse.down();
  await page.mouse.move(x + dx / 2, b.y, { steps: 5 });
  await page.mouse.move(x + dx, b.y, { steps: 5 });
  await page.mouse.up();
  if (alt) await page.keyboard.up('Alt');
  await settle();
  return true;
};
const dayPx = () => page.evaluate(() => Number(document.querySelector('[data-demo-box] .tl-body')?.dataset.pxPerHour ?? 6) * 24);
await open('constraints');
check(await dragBar('Frame', await dayPx()) && await tick(1) && !!(await page.$('[data-demo-box] .bar-cons.violated')), 'Rules (constraints): dragging Frame a day later breaks Inspect\'s date, ticks its step and marks it in the conflict colour');

// Rules (deadlines): Paint made a day longer, past its flag.
await open('deadlines');
check(await dragBar('Paint', await dayPx(), { edge: true }) && await tick(1) && !!(await page.$('[data-demo-box] .bar-deadline.missed')), 'Rules (deadlines): resizing Paint past its flag ticks its step and turns the flag to the conflict colour');

// Rules (pinned): Roof Alt-dragged a day earlier: pinned, the link to it broken and dashed.
await open('pinned');
check(await dragBar('Roof', -(await dayPx()), { alt: true }) && await tick(1) && !!(await page.$('[data-demo-box] .bar-pin')) && (await page.evaluate(() => document.querySelector('[data-demo-box] path.tl-dep.broken')?.getAttribute('d') ?? '')).length > 0,
  'Rules (pinned): an Alt-drag of Roof pins it, ticks its step and draws the broken link dashed');

// Rules (backward): forward, then backward again.
await open('backward');
const startFlag = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-flag.end')?.textContent ?? '');
await page.click('[data-control="direction"] [data-option="Forward"]');
await settle();
await page.click('[data-control="direction"] [data-option="Backward"]');
check(/^Starts/.test(startFlag) && await tick(2), `Rules (backward): the marker names the start (${startFlag}), and switching to forward and back ticks its step`);

// Rules (alap): Order signs back to as soon as possible.
await open('alap');
await page.click('[data-control="order-signs"] [data-option="As soon as possible"]');
check(await tick(2), 'Rules (alap): switching Order signs to as soon as possible ticks its step');

// The rule demos and the 0.6 part 2 ones are drawn so that every bar's name fits (none cut short with an ellipsis).
const cut = [];
for (const id of ['constraints', 'deadlines', 'pinned', 'backward', 'alap', 'conflict-prompts', 'work-hours', 'holidays', 'assignments', 'effort-driven', 'split-events', 'buffers', 'level-options']) {
  await open(id);
  cut.push(...(await page.$$eval('[data-demo-box] .bar:not(.milestone) .bar-label', (ls) => ls.filter((l) => l.scrollWidth > l.clientWidth + 1).map((l) => l.closest('.bar').getAttribute('aria-label')))).map((n) => `${id}: ${n}`));
}
check(cut.length === 0, `Rules and 0.6 part 2: every bar name fits on its bar in the rule, work and calendar demos (cut: ${cut.join(', ') || 'none'})`);

// ---- 0.6 part 2 -------------------------------------------------------------------------------------
// Engine (work-hours): Weld frames made two hours longer; its end skips the lunch hour.
await open('work-hours');
check(await dragBar('Weld frames', (await dayPx()) / 12, { edge: true }) && await tick(1), 'Engine (work-hours): resizing Weld frames ticks its step');
await page.click('[data-control="cure-on-nights"]');
check(await tick(2), 'Engine (work-hours): Cure on nights ticks its step');

// Engine (holidays): the holiday is hatched across the rows, the shutdown inside Plant's; switching it off ticks.
await open('holidays');
const hatched = await page.evaluate(() => [document.querySelectorAll('[data-demo-box] .tl-holiday').length, document.querySelectorAll('[data-demo-box] .tl-row-holiday').length]);
await page.click('[data-control="shutdown"]');
check(hatched[0] > 0 && hatched[1] > 0 && await tick(1), `Engine (holidays): a holiday across the rows and a shutdown in Plant's row are hatched (${hatched.join(', ')}), and switching the shutdown off ticks its step`);
await page.click('[data-control="work-saturday"]');
check(await tick(2) && !!(await page.$('[data-demo-box] .tl-row-worked')), 'Engine (holidays): working the Saturday ticks its step and draws the worked day');

// Work (assignments): hovering Lift beams outlines its bars on the other rows; its Crane bar dragged along moves all
// three; its bar on Ben dropped on Dana moves only that one.
await open('assignments');
const liftBars = () => page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar[aria-label="Lift beams"]')].map((b) => {
  const r = b.getBoundingClientRect();
  return { row: b.dataset.row ?? 'p', x: Math.round(r.left), y: r.top + r.height / 2, cx: r.left + Math.min(30, r.width / 2) };
}));
let lift = await liftBars();
await page.mouse.move(lift[0].cx, lift[0].y);
const outlined = await page.waitForFunction(() => document.querySelectorAll('[data-demo-box] .bar.sibling').length === 2, null, { timeout: 3000 }).then(() => true, () => false);
check(lift.length === 3 && outlined && await tick(1), `Work (assignments): Lift beams has a bar on each of its three rows (${lift.length}), and hovering one outlines the other two and ticks its step`);
const craneBar = lift.find((b) => b.row === '2');
await page.mouse.move(craneBar.cx, craneBar.y);
await page.mouse.down();
await page.mouse.move(craneBar.cx + 30, craneBar.y, { steps: 5 });
await page.mouse.move(craneBar.cx + (await dayPx()) / 2, craneBar.y, { steps: 5 });
await page.mouse.up();
await settle();
const moved = await liftBars();
check(await tick(2) && moved.length === 3 && moved.every((b) => b.x === moved[0].x) && moved[0].x > lift[0].x, `Work (assignments): dragging its Crane bar along moves all three bars together (${lift[0].x} → ${moved.map((b) => b.x).join(', ')}) and ticks its step`);
const benBar = moved.find((b) => b.row === '1');
const danaY = await page.evaluate(() => { const l = [...document.querySelectorAll('[data-demo-box] .tl-row-label')].find((x) => x.innerText.includes('Dana')).getBoundingClientRect(); return l.top + l.height / 2; });
await page.mouse.move(benBar.cx, benBar.y);
await page.mouse.down();
await page.mouse.move(benBar.cx, benBar.y + 20, { steps: 5 });
await page.mouse.move(benBar.cx, danaY, { steps: 5 });
await page.mouse.up();
await settle();
const rows = (await liftBars()).map((b) => b.row).sort().join(',');
check(await tick(3) && rows === '2,3,p', `Work (assignments): its bar on Ben dropped on Dana moves only that one (rows ${rows}) and ticks its step`);

// Work (effort-driven): Jon helps, then half time, then effort-driven off.
await open('effort-driven');
const wiringWidth = async () => (await bar('Wiring'))?.right - (await bar('Wiring'))?.left;
const w0 = await wiringWidth();
await page.click('[data-control="jon-helps"]');
await settle();
const w1 = await wiringWidth();
check(await tick(1) && w1 < w0 * 0.75, `Work (effort-driven): with Jon full time the wiring bar is about half as long (${Math.round(w0)} → ${Math.round(w1)} px) and its step ticks`);
await page.click('[data-control="jon"] [data-option="Half time"]');
check(await tick(2), 'Work (effort-driven): Jon at half time ticks its step');
await page.click('[data-control="effort-driven"]');
check(await tick(3) && (await page.$$('[data-demo-box] .bar[aria-label="Wiring"]')).length === 2, 'Work (effort-driven): switching effort-driven off ticks its step, the wiring still on both rows');

// Work (split-events): the second part dragged later (its pause grows), then back onto the first (they join), then
// the whole event Shift-dragged.
await open('split-events');
const segRect = (k) => page.evaluate((k) => document.querySelector(`[data-demo-box] .tl-seg[data-seg="${k}"]`)?.getBoundingClientRect().toJSON() ?? null, k);
const dragAt = async (x, y, dx, shift = false) => {
  await page.mouse.move(x, y);
  if (shift) await page.keyboard.down('Shift');
  await page.mouse.down();
  await page.mouse.move(x + dx / 3, y, { steps: 4 });
  await page.mouse.move(x + dx, y, { steps: 4 });
  await page.mouse.up();
  if (shift) await page.keyboard.up('Shift');
  await settle();
};
const parts = await page.$$eval('[data-demo-box] .tl-seg', (s) => s.length);
const lanes = await page.evaluate(() => new Set([...document.querySelectorAll('[data-demo-box] .bar')].filter((b) => /Big order|Rush/.test(b.getAttribute('aria-label'))).map((b) => b.style.top)).size);
let seg1 = await segRect(1);
await dragAt(seg1.x + 12, seg1.y + seg1.height / 2, 3 * 14);
check(parts === 2 && lanes === 1 && await tick(1), `Work (split-events): Big order is drawn in ${parts} parts, the rush job in its pause on the same lane (${lanes} lane), and dragging the second part later ticks its step`);
const seg0 = await segRect(0);
seg1 = await segRect(1);
await dragAt(seg1.x + 6, seg1.y + seg1.height / 2, seg0.right - seg1.x - 2);
check(await tick(2) && !(await page.$('[data-demo-box] .tl-seg')), 'Work (split-events): dragging that part back onto the first joins them (one bar again) and ticks its step');
await page.click('[data-control="split-at-13-00"]');
await settle();
const whole = await segRect(0);
await dragAt(whole.x + 10, whole.y + whole.height / 2, 24 * 14, true);
check(await tick(3), 'Work (split-events): Shift-dragging the split event moves the whole of it and ticks its step');

// Work (buffers): its tails are drawn; Level puts Bake B after the cool-down; longer buffers overlap again; two undos.
await open('buffers');
const tails = await page.$$eval('[data-demo-box] .tl-buf', (t) => t.length);
await page.click('[data-control="level"]');
check(tails === 2 && await tick(1), `Work (buffers): Bake A has its two hatched tails (${tails}), and levelling ticks its step`);
await page.click('[data-control="bake-a-buffers"] [data-option="2 h + 3 h"]');
check(await tick(2), 'Work (buffers): longer buffers overlap Bake B again and tick the step');
await page.click('[data-control="undo"]');
await page.click('[data-control="undo"]');
check(await tick(3), 'Work (buffers): two undos tick the last step');

// Engine (level-options): Level with priorities; undo, allow splits, level; undo, Lathe only, level.
await open('level-options');
await page.click('[data-control="level"]');
const listed = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
check(await tick(1) && /Moved:/.test(listed) && !/Repair/.test(listed), `Engine (level-options): levelling with priorities lists what moved, Repair not among them, and ticks its step`);
await page.click('[data-control="undo"]');
await page.click('[data-control="allow-splits"]');
await page.click('[data-control="level"]');
check(await tick(2) && !!(await page.$('[data-demo-box] .bar.split')), 'Engine (level-options): with splits allowed, levelling splits Batch B around Repair and ticks its step');
await page.click('[data-control="undo"]');
await page.click('[data-control="resources"] [data-option="Lathe"]');
await page.click('[data-control="level"]');
check(await tick(3) && (await page.$$('[data-demo-box] .bar.conflict')).length >= 2, 'Engine (level-options): levelling the Lathe only leaves the Mill overlapping and ticks its step');

// Rules (conflict-prompts): each broken rule opens the host's chooser; a fix is picked; undo takes edit and fix back.
await open('conflict-prompts');
const choose = async (label) => {
  await page.waitForSelector('.g-popup .menu-item', { timeout: 3000 }).catch(() => {});
  const items = await page.$$('.g-popup .menu-item');
  for (const item of items) {
    const text = (await item.textContent()).trim();
    if (text.startsWith(label)) { await item.click(); await settle(); return text; }
  }
  return null;
};
const foundations0 = await bar('Foundations');
await dragBar("Foundations", 220, { edge: true });
const pinFix = await choose('Pin it');
check(!!pinFix && await tick(1) && !!(await page.$('[data-demo-box] .bar-pin')), `Rules (conflict-prompts): stretching Foundations into Tuesday asks first; “${pinFix}” pins Frame and ticks its step`);
await page.click('[data-control="undo"]');
await settle();
const foundations1 = await bar('Foundations');
check(Math.abs(foundations1.right - foundations0.right) < 2 && !(await page.$('[data-demo-box] .bar-pin')), 'Rules (conflict-prompts): one undo takes the resize and its fix back');
const loopFix = await dragDot('Inspect', 'f', 'Foundations', 's').then(() => choose('Drop'));
check(!!loopFix && await tick(2), `Rules (conflict-prompts): linking Inspect to Foundations offers “${loopFix}” instead of refusing, and ticks its step`);
const hoist = await bar('Hoist test');
const roofBar = await bar('Lift roof');
await page.mouse.move(hoist.x, hoist.y);
await page.mouse.down();
await page.mouse.move((hoist.x + roofBar.x) / 2, hoist.y, { steps: 5 });
await page.mouse.move(roofBar.x, roofBar.y, { steps: 5 });
await page.mouse.up();
await settle();
const levelFix = await choose('Level');
check(!!levelFix && await tick(3) && (await page.$$('[data-demo-box] .bar.conflict')).length === 0, `Rules (conflict-prompts): Hoist test dropped on Lift roof offers “${levelFix}”; it leaves no overlap and ticks its step`);

check(errors.length === 0, `the played steps raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- in-app navigation: Next, the rail, Back ---------------------------------------------------------
errors = [];
await open('create-delete');
await page.evaluate(() => { window.__sameDocument = true; });
await page.click('#g-next');
await page.waitForSelector('[data-demo-page="rename"]', { timeout: 10000 }).catch(() => {});
await settle();
const afterNext = await page.evaluate(() => ({ search: location.search, bars: document.querySelectorAll('[data-demo-box] .bar').length, title: document.title }));
await page.click('.g-rail-list a[data-demo="levelling"]');
await page.waitForSelector('[data-demo-page="levelling"]', { timeout: 10000 }).catch(() => {});
await settle();
const level2 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar').length);
await page.click('[data-control="level"]');
const levelTicks = await tick(1);
await page.goBack();
await page.waitForSelector('[data-demo-page="rename"]', { timeout: 10000 }).catch(() => {});
await settle();
const back = await page.evaluate(() => ({ search: location.search, bars: document.querySelectorAll('[data-demo-box] .bar').length, same: window.__sameDocument === true }));
check(back.same && afterNext.search === '?demo=rename' && afterNext.bars > 0 && /Rename/.test(afterNext.title) && level2 > 0 && levelTicks && back.search === '?demo=rename' && back.bars > 0 && errors.length === 0,
  `Next, a rail link and Back move between demos without a reload, each timeline live (${afterNext.search}, ${level2} bars on levelling, back to ${back.search})${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- the gallery's own download, and the performance demo's links -------------------------------------
const wasm = (await readdir(join(root, 'browser'))).find((f) => f.endsWith('.wasm'));
const wasmKb = (await stat(join(root, 'browser', wasm))).size / 1024;
// 0.6.0: 1,247 KB (43 demos, the 0.6 rules in the engine and the timeline), plus 2%; 0.6.0 part 2: 1,292 KB at its
// first step (45 demos, richer calendars, the server contract's calendars), plus 2%; 1,471 KB at its end (51 demos:
// assignments, effort, splits, buffers, levelling options and conflict prompts), plus 2%.
const GALLERY_BUDGET_KB = 1500;
check(wasmKb <= GALLERY_BUDGET_KB, `the gallery's WebAssembly download is within its budget (${wasmKb.toFixed(0)} KB of ${GALLERY_BUDGET_KB} KB)`);
if (hasWeb) {
  await page.goto(`${origin}/?resources=40&events=5`);
  await page.waitForSelector('.bar', { timeout: 60000 });
  const href = await page.evaluate(() => document.querySelector('#feature-demos')?.href ?? '');
  check(href === `${origin}/demos/` && !(await page.$('.gallery')), `the performance demo has a Feature demos link to the gallery (${href})`);
  await page.goto(`${origin}/?demo=link-drag`);
  await page.waitForSelector('[data-demo-page="link-drag"]', { timeout: 60000 }).catch(() => {});
  check(page.url() === `${base}/?demo=link-drag`, `an old /?demo=link-drag link lands on the gallery's page (${page.url()})`);
  await open('zoom');
  await page.click('#g-perf');
  await page.waitForSelector('#feature-demos', { timeout: 60000 }).catch(() => {});
  check(page.url() === `${origin}/`, `the gallery's Performance demo link goes back to the performance demo (${page.url()})`);
} else {
  console.log(`(no ${webRoot}/index.html: the performance demo's links are not checked)`);
}

await browser.close();
server.close();
console.log(checks.join('\n'));
const failed = checks.filter((c) => c.startsWith('FAIL')).length;
console.log(`\n${checks.length - failed} of ${checks.length} checks passed (${catalog.length} demos)`);
