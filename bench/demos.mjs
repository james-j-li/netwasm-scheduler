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
//
//   PHONE=1 node bench/demos.mjs artifacts/gallery [screenshot-dir]
//
// The phone pass (0.6.1): an iPhone 13 and a Pixel 7 (Playwright's devices), touch only through CDP touch
// events: every demo with no errors, no sideways scroll and its timeline on screen, then one step per group
// played with a finger. Screenshots are the iPhone's. PHONE=steps plays the steps only.
// Needs the playwright package (NODE_PATH=$(npm root -g) if it is installed globally).
import { createServer } from 'node:http';
import { readFile, readdir, stat, mkdir, writeFile } from 'node:fs/promises';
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

// 0.10.0 (initial-viewport): the demo's timeline opens on Monday 08:00 (TimelineViewport.Start). Live, timeline.mjs scrolled
// there as it attached: the time a third of the way across, no data-opening left. Then the page is put back in the state a
// prerender or a server render leaves before any script (scroll 0, data-opening and the offset's variables; on a phone
// data-initial too, which narrows the grid): the bars around Monday are in view from the stylesheet alone; and attach's own
// steps (the offset read from the body's transform, the attribute taken away, scrollLeft set) leave every bar where it was.
async function openingCheck(page, tag, phone) {
  const log = await page.evaluate(() => document.querySelector('#g-log')?.textContent ?? '');
  const x = Number(/opens at x (\d+)/.exec(log)?.[1] ?? NaN);
  const r = await page.evaluate(({ x, phone }) => {
    const vp = document.querySelector('[data-demo-box] .tl-viewport');
    const body = vp.querySelector('.tl-body');
    const live = { left: vp.scrollLeft, opening: vp.hasAttribute('data-opening'), initial: vp.hasAttribute('data-initial') };
    const gridOf = () => parseFloat(getComputedStyle(vp).getPropertyValue('--tl-grid-width')) || 0;
    const visible = () => vp.clientWidth - gridOf();
    const aim = Math.max(0, Math.min(x - visible() / 3, body.offsetWidth - visible()));
    const bars = () => [...vp.querySelectorAll('.tl-body .bar')].map((b) => [b, b.getBoundingClientRect().left]);
    const onScreen = () => {
      const v = vp.getBoundingClientRect(), g = v.left + gridOf();
      return [...vp.querySelectorAll('.tl-body .bar')].filter((b) => { const q = b.getBoundingClientRect(); return q.right > g && q.left < v.right; }).length;
    };
    const timeAt = () => body.getBoundingClientRect().left + x - vp.getBoundingClientRect().left - gridOf();
    // Before any script: as the server's HTML is (rendered at a desktop's size: no folded grid's class yet).
    const style = vp.getAttribute('style');
    const narrow = vp.classList.contains('tl-narrow');
    const labels = () => vp.querySelector('.tl-labels')?.getBoundingClientRect().width ?? NaN;
    const grid = { live: labels(), first: NaN };
    vp.scrollLeft = 0;
    if (phone) {
      vp.setAttribute('data-initial', '');
      vp.classList.remove('tl-narrow');
      grid.first = labels();
      vp.classList.toggle('tl-narrow', narrow);
    }
    vp.setAttribute('data-opening', '');
    vp.setAttribute('style', style + `;--tl-open:${x}px;--tl-open-at:0.3333;--tl-open-end:${body.offsetWidth}px`);
    const before = bars();
    const pre = { inView: onScreen(), at: timeAt() / visible() };
    // attach's steps (timeline.mjs, opened()).
    const m = getComputedStyle(body).transform;
    const offset = m && m !== 'none' ? -new DOMMatrixReadOnly(m).m41 : 0;
    vp.removeAttribute('data-opening');
    vp.scrollLeft = offset;
    let moved = 0;
    for (const [b, l] of before) moved = Math.max(moved, Math.abs(b.getBoundingClientRect().left - l));
    const post = { inView: onScreen(), at: timeAt() / visible() };
    // Back as it was.
    if (!live.initial) vp.removeAttribute('data-initial');
    vp.setAttribute('style', style);
    vp.scrollLeft = live.left;
    return { live, aim, pre, post, moved, bars: before.length, grid, box: vp.clientWidth, screen: innerWidth };
  }, { x, phone });
  // 0.10.1: on a phone the stylesheet's first grid is the width the model then measures (a third of the box, whole pixels),
  // not a third of the screen: the names column does not move as the app starts.
  if (phone) {
    check(Math.abs(r.grid.first - r.grid.live) <= 0.5,
      `${tag} (initial-viewport) the first render's compact grid is ${r.grid.first.toFixed(2)} px, the measured one ${r.grid.live.toFixed(2)} px (box ${r.box} px of a ${r.screen} px screen)`);
  }
  check(Number.isFinite(x) && !r.live.opening && Math.abs(r.live.left - r.aim) <= (phone ? 40 : 1) && r.pre.inView > 0 && r.pre.at > 0.2 && r.pre.at < 0.45
    && r.moved <= 1 && r.post.inView === r.pre.inView,
    `${tag} (initial-viewport) opened on Monday 08:00: scrolled to ${r.live.left.toFixed(0)} px (GoTo's aim ${r.aim.toFixed(0)}), no data-opening left; as the HTML before scripts ${r.pre.inView} bars in view, the time ${(r.pre.at * 100).toFixed(0)}% across; attach moved no bar (${r.moved.toFixed(1)} px of ${r.bars})`);
}

// ---- PHONE=1: the phone pass ---------------------------------------------------------------------------
// At an iPhone 13's and a Pixel 7's size, by touch (CDP touch events; no mouse): every demo opens with no errors,
// no sideways scroll and its timeline on screen, and one step per group is played with a finger.
if (process.env.PHONE) {
  const { devices } = require('playwright');
  if (shots) await mkdir(shots, { recursive: true });
  const browser = await chromium.launch();
  for (const name of ['iPhone 13', 'Pixel 7']) {
    const device = devices[name];
    const context = await browser.newContext({ ...device });
    if (process.env.DARK) await context.addInitScript(() => localStorage.setItem('theme', 'dark'));
    const page = await context.newPage();
    const cdp = await context.newCDPSession(page);
    let errors = [];
    page.on('pageerror', (e) => errors.push(String(e)));
    page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
    const width = device.viewport.width;
    const wait = (ms) => page.waitForTimeout(ms);
    const touch = (type, pts) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
    const tap = async ({ x, y }) => { await touch('touchStart', [{ x, y, id: 1 }]); await wait(40); await touch('touchEnd', []); await wait(120); };
    // A long press (held past the delay) and, if a path is given, a drag along it while still down.
    const press = async ({ x, y }, path = [], hold = 650) => {
      await touch('touchStart', [{ x, y, id: 1 }]);
      await wait(hold);
      let cx = x, cy = y;
      for (const [tx, ty] of path) {
        for (let i = 1; i <= 10; i++) { await touch('touchMove', [{ x: cx + ((tx - cx) * i) / 10, y: cy + ((ty - cy) * i) / 10, id: 1 }]); await wait(16); }
        cx = tx; cy = ty;
      }
      await touch('touchEnd', []);
      await wait(150);
    };
    // A handle or dot (touch-action: none): a drag with no hold.
    const drag = async ({ x, y }, { x: tx, y: ty }) => {
      await touch('touchStart', [{ x, y, id: 1 }]); await wait(30);
      for (let i = 1; i <= 12; i++) { await touch('touchMove', [{ x: x + ((tx - x) * i) / 12, y: y + ((ty - y) * i) / 12, id: 1 }]); await wait(16); }
      await touch('touchEnd', []); await wait(150);
    };
    const pinch = async ({ x, y }, d0, d1) => {
      await touch('touchStart', [{ x: x - d0, y, id: 1 }, { x: x + d0, y, id: 2 }]); await wait(20);
      for (let i = 1; i <= 10; i++) { const d = d0 + ((d1 - d0) * i) / 10; await touch('touchMove', [{ x: x - d, y, id: 1 }, { x: x + d, y, id: 2 }]); await wait(16); }
      await touch('touchEnd', []); await wait(300);
    };
    const settle = async () => {
      await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
      await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'), null, { timeout: 5000 }).catch(() => {});
    };
    const open = async (id) => {
      await page.goto(`${base}/?demo=${id}`);
      await page.waitForSelector(`[data-demo-page="${id}"]`, { timeout: 60000 });
      if (!noTimeline.has(id)) await page.waitForSelector('[data-demo-box] .bar, [data-demo-box] .cal-ev, [data-demo-box] .my-item', { timeout: 10000 }).catch(() => {});
      await settle();
    };
    // The middle of an element, scrolled to the middle of the screen first.
    const at = (selector) => page.evaluate((sel) => {
      const el = document.querySelector(sel);
      if (!el) return null;
      el.scrollIntoView({ block: 'center', inline: 'nearest' });
      const r = el.getBoundingClientRect();
      return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) };
    }, selector);
    // The demo's box in the middle of the screen and the bar (by name) scrolled into the timeline's visible part (a
    // finger would swipe there first); its middle, or null.
    // With lead, it is scrolled to that far right of the grid whether it shows or not (away from the edge that scrolls on
    // its own while a bar is held near it).
    const bar = async (name, lead) => {
      await page.evaluate(() => document.querySelector('[data-demo-box]')?.scrollIntoView({ block: 'center' }));
      await wait(100);
      // 0.7.0 part 3: only the time near the screen is drawn (columns of 300 px and one each side): a bar further on is
      // looked for a screen at a time, as a finger would swipe there.
      for (let i = 0; i < 12; i++) {
        const found = await page.evaluate((name) => !![...document.querySelectorAll('[data-demo-box] .bar')].find((b) => b.getAttribute('aria-label') === name), name);
        if (found) break;
        await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport'); v.scrollLeft += Math.round(v.clientWidth * 0.8); });
        await wait(120);
      }
      await page.evaluate(([name, lead]) => {
        const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => b.getAttribute('aria-label') === name);
        if (!b) return;
        const v = b.closest('.tl-viewport');
        const body = v.querySelector('.tl-body').getBoundingClientRect();
        const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? body.left;
        const r = b.getBoundingClientRect();
        const right = Math.min(v.getBoundingClientRect().right, innerWidth);
        if (r.left < grid + 4 || r.right > right - 4 || lead != null) v.scrollLeft += r.left - grid - (lead ?? 24);
      }, [name, lead]);
      await wait(250);
      return page.evaluate((name) => {
        const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => b.getAttribute('aria-label') === name);
        if (!b) return null;
        const v = b.closest('.tl-viewport');
        const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
        const r = b.getBoundingClientRect();
        const left = Math.max(r.left, grid + 4), right = Math.min(r.right, v.getBoundingClientRect().right - 4, innerWidth - 4);
        return { x: Math.round((left + right) / 2), y: Math.round(r.top + r.height / 2), left: r.left, right: r.right, top: r.top, bottom: r.bottom, w: right - left };
      }, name);
    };
    // A spot on a row with no bar for 90 px to its right.
    const empty = async () => {
      await page.evaluate(() => document.querySelector('[data-demo-box]')?.scrollIntoView({ block: 'center' }));
      await wait(100);
      return page.evaluate(() => {
        for (const row of document.querySelectorAll('[data-demo-box] .tl-row')) {
          const r = row.getBoundingClientRect();
          const body = row.closest('.tl-viewport').querySelector('.tl-body').getBoundingClientRect();
          const y = Math.round(r.top + r.height / 2);
          if (y < Math.max(body.top, 0) + 10 || y > Math.min(body.bottom, innerHeight) - 10) continue;
          for (let x = Math.max(r.left, body.left) + 16; x < Math.min(r.right, innerWidth) - 100; x += 12) {
            let clear = true;
            for (let dx = -8; dx <= 96 && clear; dx += 6) {
              const el = document.elementFromPoint(x + dx, y);
              clear = el?.closest('.tl-row') === row && !el.closest('.bar');
            }
            if (clear) return { x: Math.round(x), y };
          }
        }
        return null;
      });
    };
    // The first n bars with 30 px or more on screen: the middle of what shows of each.
    const visible = async (n) => {
      await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'center' }));
      await wait(100);
      return page.evaluate((n) => {
        const v = document.querySelector('[data-demo-box] .tl-viewport');
        const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
        const vr = v.getBoundingClientRect();
        const lo = grid + 4, hi = Math.min(vr.right, innerWidth) - 4;
        return [...document.querySelectorAll('[data-demo-box] .bar')].map((e) => e.getBoundingClientRect())
          .filter((r) => Math.min(r.right, hi) - Math.max(r.left, lo) >= 30 && r.top > Math.max(vr.top, 0) && r.bottom < Math.min(vr.bottom, innerHeight))
          .slice(0, n).map((r) => ({ x: Math.round((Math.max(r.left, lo) + Math.min(r.right, hi)) / 2), y: Math.round(r.top + r.height / 2) }));
      }, n);
    };
    // The middle of the timeline's visible bars area (for a pinch).
    const mid = async () => {
      await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'center' }));
      await wait(100);
      return page.evaluate(() => {
        const v = document.querySelector('[data-demo-box] .tl-viewport');
        const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
        const r = v.querySelector('.tl-body').getBoundingClientRect();
        const right = Math.min(v.getBoundingClientRect().right, innerWidth);
        return { x: Math.round((grid + right) / 2), y: Math.round(Math.max(r.top, 0) + Math.min(r.height, 160) / 2) };
      });
    };
    const tick = (n) => page.waitForFunction((n) => document.querySelector(`.g-step[data-step="${n}"]`)?.classList.contains('done'), n, { timeout: 5000 }).then(() => true, () => false);
    const button = async (key, option) => { const p = await at(`[data-control="${key}"]${option ? ` [data-option="${option}"]` : ''}`); if (p) await tap(p); return !!p; };
    const sideways = () => page.evaluate(() => Math.max(document.documentElement.scrollWidth, document.body.scrollWidth));
    const tag = `${name}:`;

    // The index: the rail is a select, nothing wider than the screen.
    errors = [];
    await page.goto(`${base}/?demo=`);
    await page.waitForSelector('.g-card', { timeout: 60000 });
    const idx = await page.evaluate(() => ({ pick: getComputedStyle(document.querySelector('#g-pick')).display !== 'none', rail: document.querySelector('.g-rail-list')?.getBoundingClientRect().width ?? 0 }));
    const indexWidth = await sideways();
    check(errors.length === 0 && indexWidth <= width && idx.pick, `${tag} the index fits (${indexWidth} px for ${width}), its demos are a select${errors.length ? ': ' + errors.join(' | ') : ''}`);
    if (shots && name === 'iPhone 13') await page.screenshot({ path: join(shots, 'index.png'), fullPage: false });

    // Every demo: no errors, no sideways scroll, its timeline on screen and a sensible height.
    const bad = [];
    for (const { id } of process.env.PHONE === 'steps' ? [] : catalog) {
      errors = [];
      await open(id);
      const w = await sideways();
      const box = noTimeline.has(id) ? null : await page.evaluate(() => {
        // 0.8.0: a calendar demo's box holds a calendar (.cal-viewport, its events .cal-ev) in place of the timeline.
        // 0.9.0: a My schedule demo's box holds .my-root (its events .my-item).
        const v = document.querySelector('[data-demo-box] .tl-viewport, [data-demo-box] .cal-viewport, [data-demo-box] .my-root');
        if (!v) return null;
        const r = v.getBoundingClientRect();
        return { left: r.left, right: r.right, height: r.height, bars: document.querySelectorAll('[data-demo-box] .bar, [data-demo-box] .cal-ev, [data-demo-box] .cal-dot, [data-demo-box] .cal-lrow, [data-demo-box] .cal-yday, [data-demo-box] .my-item').length };
      });
      const what = [];
      if (errors.length) what.push(`errors: ${errors.join(' | ')}`);
      if (w > width) what.push(`${w} px wide`);
      if (!noTimeline.has(id) && (!box || box.bars === 0 || box.left < 0 || box.right > width + 0.5 || box.height < 100 || box.height > device.viewport.height)) {
        what.push(box ? `timeline ${box.left.toFixed(0)}-${box.right.toFixed(0)} px, ${box.height.toFixed(0)} px high, ${box.bars} bars` : 'no timeline');
      }
      if (what.length) bad.push(`${id} (${what.join('; ')})`);
      if (shots && name === 'iPhone 13') await page.screenshot({ path: join(shots, `${id}.png`) });
    }
    check(bad.length === 0, `${tag} all ${catalog.length} demos open with no errors, no sideways scroll and their timeline on screen${bad.length ? ': ' + bad.join(', ') : ''}`);
    if (process.env.PHONE !== 'steps') {
      await open('initial-viewport');
      await openingCheck(page, tag, true);
    }

    // One step per group, by touch.
    errors = [];
    // Editing: hold empty space and drag (a new event), tap a bar and Delete selected, Undo.
    await open('create-delete');
    const spot = await empty();
    if (spot) await press(spot, [[spot.x + 70, spot.y]]);
    const made = await tick(1);
    await page.keyboard.press('Escape').catch(() => {});
    await settle();
    let b = await bar('Cut panels');
    if (b) await tap(b);
    await button('delete-selected');
    const gone = await tick(2);
    await button('undo');
    check(!!spot && made && gone && await tick(3), `${tag} Editing (create-delete): hold and drag on empty space, tap and Delete selected, Undo tick all three`);

    // Look: a choice tapped.
    await open('bar-styles');
    await button('bars', 'Solid');
    check(await tick(1), `${tag} Look (bar-styles): tapping Solid ticks its step`);

    // Links: tap Design, drag its end dot onto Build.
    await open('link-drag');
    b = await bar('Design');
    if (b) await tap(b);
    const dot = await page.evaluate(() => { const h = document.querySelector('[data-demo-box] .tl-link-handle.open.touch:not(.start)'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; });
    let other = null;
    if (dot) {
      // Build is off screen to the right: the dot is held at the edge (the timeline scrolls itself), then dropped on Build.
      const edge = await page.evaluate(() => Math.round(Math.min(document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect().right, innerWidth) - 12));
      await touch('touchStart', [{ x: dot.x, y: dot.y, id: 1 }]); await wait(30);
      for (let i = 1; i <= 10; i++) { await touch('touchMove', [{ x: dot.x + ((edge - dot.x) * i) / 10, y: dot.y, id: 1 }]); await wait(16); }
      for (let i = 0; i < 40; i++) {
        await touch('touchMove', [{ x: edge, y: dot.y + (i % 2), id: 1 }]); await wait(16);
        other = await page.evaluate(() => { const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => b.getAttribute('aria-label') === 'Build'); const r = b?.getBoundingClientRect(); return r && r.left + 30 < innerWidth - 50 ? { x: Math.round(r.left + 20), y: Math.round(r.top + r.height / 2) } : null; });
        if (other) break;
      }
      if (other) for (let i = 1; i <= 8; i++) { await touch('touchMove', [{ x: edge + ((other.x - edge) * i) / 8, y: dot.y + ((other.y - dot.y) * i) / 8, id: 1 }]); await wait(16); }
      await touch('touchEnd', []); await wait(150);
    }
    check(!!dot && !!other && await tick(1), `${tag} Links (link-drag): Design's end dot dragged past the edge (the timeline scrolls) and onto Build by a finger ticks its step`);

    // Rules: hold Frame and drag it later.
    await open('constraints');
    b = await bar('Frame');
    if (b) await press(b, [[b.x + 90, b.y]]);
    check(!!b && await tick(1), `${tag} Rules (constraints): Frame held and dragged later ticks its step`);

    // Rich events: a long press starts selection mode, a tap adds a second bar.
    await open('multi-select');
    const two = await visible(2);
    if (two.length === 2) { await press(two[0]); await tap(two[1]); }
    check(two.length === 2 && await tick(1), `${tag} Rich events (multi-select): a long press and a tap select two`);

    // Work: hold the second part of Big order and drag it later.
    await open('split-events');
    await bar('Big order');
    const part = await page.evaluate(() => {
      const v = document.querySelector('[data-demo-box] .tl-viewport');
      const seg = document.querySelector('[data-demo-box] .tl-seg[data-seg="1"]');
      if (!seg) return null;
      v.scrollLeft += seg.getBoundingClientRect().left - v.querySelector('.tl-labels').getBoundingClientRect().right - 40;
      return true;
    });
    await wait(250);
    const seg = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .tl-seg[data-seg="1"]')?.getBoundingClientRect(); return r ? { x: Math.round(r.left + 12), y: Math.round(r.top + r.height / 2) } : null; });
    if (part && seg) await press(seg, [[seg.x + 50, seg.y]]);
    check(!!part && await tick(1), `${tag} Work (split-events): the second part held and dragged later ticks its step`);

    // Engine: Level tapped.
    await open('levelling');
    await button('level');
    check(await tick(1), `${tag} Engine (levelling): tapping Level ticks its step`);

    // Grid: open the compact grid with its handle, tap the Role header.
    await open('columns');
    const toggle = await at('[data-demo-box] .tl-grid-toggle');
    if (toggle) await tap(toggle);
    await settle();
    // 0.7.0: six columns keep their widths; a swipe over the grid brings Role clear of its edge first.
    const roleOff = await page.evaluate(() => {
      const corner = document.querySelector('[data-demo-box] .tl-corner').getBoundingClientRect();
      const role = document.querySelector('[data-demo-box] .tl-col-head[data-col="role"]').getBoundingClientRect();
      const cell = document.querySelector('[data-demo-box] .tl-labels .tl-row-label .tl-cell.c1').getBoundingClientRect();
      return { over: Math.max(0, role.right - (corner.right - 34)), y: Math.round(cell.top + cell.height / 2), x: Math.round(corner.right - 60) };
    });
    if (roleOff.over > 0) await drag({ x: roleOff.x, y: roleOff.y }, { x: roleOff.x - Math.ceil(roleOff.over) - 10, y: roleOff.y });
    await settle();
    const sort = await at('[data-demo-box] .tl-col-head[data-col="role"] .tl-sort');
    if (sort) await tap(sort);
    check(!!toggle && !!sort && await tick(1), `${tag} Grid (columns): › opens the compact grid, a swipe brings Role into view (${Math.round(roleOff.over)} px) and tapping it sorts`);

    // Navigation: a pinch apart over the bars.
    await open('zoom');
    await pinch(await mid(), 30, 110);
    check(await tick(1), `${tag} Navigation (zoom): a pinch apart zooms in and ticks its step`);

    // Touch: tap, hold and drag a bar, hold and drag empty space.
    await open('touch-gestures');
    b = await bar('Prep');
    if (b) await tap(b);
    const selected = await tick(1);
    b = await bar('Prep');
    if (b) await press(b, [[b.x + 80, b.y]]);
    const moved = await tick(2);
    const room = await empty();
    if (room) await press(room, [[room.x + 70, room.y]]);
    check(selected && moved && !!room && await tick(3), `${tag} Touch (touch-gestures): a tap, a held drag of a bar and a held drag on empty space tick all three`);
    await open('compact-grid');
    const open1 = await tick(1);
    const handleAt = await at('[data-demo-box] .tl-grid-toggle');
    if (handleAt) await tap(handleAt);
    // 0.7.0: six columns, so the open grid scrolls sideways under a finger.
    const gridAt = await page.evaluate(() => {
      const cell = document.querySelector('[data-demo-box] .tl-labels .tl-row-label .tl-cell.c2');
      const r = cell?.getBoundingClientRect();
      return r ? { x: Math.round(Math.min(r.left + r.width / 2, innerWidth - 40)), y: Math.round(r.top + r.height / 2) } : null;
    });
    if (gridAt) await drag(gridAt, { x: gridAt.x - 140, y: gridAt.y });
    const gridX = await page.evaluate(() => parseFloat(document.querySelector('[data-demo-box] .tl-viewport').style.getPropertyValue('--tl-grid-x')) || 0);
    check(open1 && !!handleAt && await tick(2) && gridX > 0 && await tick(3), `${tag} Touch (compact-grid): compact on a phone, › opens the grid, and a swipe scrolls its six columns (${gridX} px)`);
    await open('multi-select-mode');
    const three = await visible(3);
    if (three.length === 3) { await press(three[0]); }
    const mode = await tick(1);
    if (three.length === 3) { await tap(three[1]); await tap(three[2]); }
    check(three.length === 3 && mode && await tick(2), `${tag} Touch (multi-select-mode): a long press starts selection mode and two taps make three`);
    await open('long-press-settings');
    await button('on-a-bar', '800 ms');
    check(await tick(1), `${tag} Touch (long-press-settings): tapping 800 ms ticks its step`);
    // Callbacks (0.7.0): a tap is a click, a tap on the selected bar a double-click, a tap on empty space lets it go
    // (hover false); a tap on empty space is a date click; a long press and a drag draws a range and opens the form.
    await open('click-hover');
    b = await bar('Podcast record');
    if (b) { await tap(b); await wait(500); await tap(b); }
    const cbTaps = await tick(1) && await tick(2);
    let room2 = await empty();
    if (room2) await tap(room2);
    check(!!b && cbTaps && await tick(3), `${tag} Callbacks (click-hover): a tap, a tap on the selected bar and a tap on empty space tick all three (touch)`);
    await open('date-click');
    room2 = await empty();
    if (room2) await tap(room2);
    const dateTap = await tick(1);
    await button('add-2-h-here');
    check(!!room2 && dateTap && await tick(3), `${tag} Callbacks (date-click): a tap on empty space and Add 2 h here tick their steps`);
    await open('range-select');
    room2 = await empty();
    if (room2) await press(room2, [[room2.x + 70, room2.y]]);
    await settle();
    const touchForm = !!(await page.$('.g-popup')) && !!(await page.$('[data-demo-box] .tl-new.kept'));
    check(!!room2 && touchForm && await tick(1), `${tag} Callbacks (range-select): a long press and a drag on empty space keeps the range and opens the form`);
    // Drag lifecycle: a held drag of a bar commits; one put back where it began does not; Revert last.
    await open('drag-lifecycle');
    b = await bar('Band session');
    if (b) await press(b, [[b.x + 90, b.y]]);
    const dragged = await tick(1);
    b = await bar('Rough cut');
    if (b) await press(b, [[b.x + 50, b.y], [b.x, b.y]]);
    const putBack = await tick(2);
    await button('revert-last');
    check(!!b && dragged && putBack && await tick(3), `${tag} Callbacks (drag-lifecycle): a held drag commits, one put back does not, Revert last ticks all three (${dragged}, ${putBack})`);
    // Selection and visible range: a long press and a tap select two; a swipe reports the range; empty space, twice, none.
    await open('selection-range');
    const twoBars = await visible(2);
    if (twoBars.length === 2) {
      await press(twoBars[0]);
      await wait(300);
      // The second bar where nothing of the first one's handles covers it.
      const free = await page.evaluate(([x, y]) => {
        const bar = document.elementFromPoint(x, y)?.closest('.bar') ?? [...document.querySelectorAll('[data-demo-box] .bar:not(.selected)')].find((b) => { const r = b.getBoundingClientRect(); return r.left <= x && r.right >= x && r.top <= y && r.bottom >= y; });
        if (!bar) return { x, y };
        const r = bar.getBoundingClientRect();
        for (let px = Math.min(r.right, innerWidth) - 6; px > r.left; px -= 6) if (document.elementFromPoint(px, y)?.closest('.bar') === bar) return { x: Math.round(px), y };
        return { x, y };
      }, [twoBars[1].x, twoBars[1].y]);
      await tap(free);
    }
    const several = await tick(1);
    const swipeAt = await empty();
    if (swipeAt) await drag({ x: swipeAt.x + 90, y: swipeAt.y }, { x: swipeAt.x - 30, y: swipeAt.y });
    await wait(500);
    const ranged = await tick(2);
    room2 = await empty();
    if (room2) { await tap(room2); await wait(300); await tap(room2); }
    check(twoBars.length === 2 && several && ranged && await tick(3), `${tag} Callbacks (selection-range): a long press and a tap select two, a swipe reports the range, taps on empty space clear (touch; ${twoBars.length}, ${several}, ${ranged}, ${!!room2})`);
    // Resources: Add, then a tapped bar's row removed, then Undo.
    await open('resources');
    await button('add-resource');
    const addedRow = await tick(1);
    b = await bar('Rough cut');
    if (b) await tap(b);
    await button('remove-its-row');
    const removedRow = await tick(2);
    await button('undo');
    check(!!b && addedRow && removedRow && await tick(3), `${tag} Callbacks (resources): Add resource, Remove its row and Undo tick all three`);
    // Limits: a tap on Audit selects it (locked); a held drag of Mixdown; Booked slot's end handle.
    await open('edit-flags');
    b = await bar('Audit');
    if (b) await tap(b);
    const pf1 = await tick(1);
    b = await bar('Mixdown');
    if (b) await press(b, [[b.x + 80, b.y + 30]]);
    const pf2 = await tick(2);
    // Empty space first: Audit's link dots sit below it (it is on the top row), over Booked slot.
    const clear = await empty();
    if (clear) await tap(clear);
    b = await bar('Booked slot', 40);
    if (b) await tap(b);
    const noStartGrip = await page.evaluate(() => !document.querySelector('.tl-touch-grip.start.open'));
    const endGrip = await at('.tl-touch-grip:not(.start).open');
    if (endGrip) await drag(endGrip, { x: endGrip.x + 60, y: endGrip.y });
    check(pf1 && pf2 && noStartGrip && !!endGrip && await tick(3), `${tag} Limits (edit-flags): a tap on Audit, a held drag of Mixdown, and Booked slot's end handle (no start handle: ${noStartGrip}) tick all three (${pf1}, ${pf2}, ${!!endGrip})`);
    await open('no-overlap');
    // Demo starts when Live show does: straight up onto its row. Then along its own row, later.
    b = await bar('Demo', 30);
    let live = await bar('Live show');
    if (b && live) await press(b, [[b.x, live.y]]);
    const pn1 = await tick(1);
    b = await bar('Demo', 30);
    if (b) await press(b, [[b.x + 60, b.y]]);
    const pn2 = await tick(2);
    check(pn1 && pn2, `${tag} Limits (no-overlap): a held drag onto Live show is refused, one beside it lands`);
    await open('constrain-to');
    b = await bar('Fitting');
    if (b) await press(b, [[b.x + 40, b.y]]);
    const pc1 = await tick(1);
    await button('lift-the-limit');
    check(pc1 && await tick(3), `${tag} Limits (constrain-to): a held drag inside the area lands, and Lift the limit ticks`);
    // Valid range: swipes to the left until it stops at the hatch; Today; Open the end.
    await open('valid-range');
    let lastLeft = -1, swipes = 0;
    for (; swipes < 14; swipes++) {
      const sp = await empty();
      if (!sp) break;
      await drag({ x: sp.x + 90, y: sp.y }, { x: sp.x - 60, y: sp.y });
      await wait(250);
      const left = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-viewport').scrollLeft);
      if (Math.abs(left - lastLeft) < 1) break;
      lastLeft = left;
    }
    await wait(300);
    const pv1 = await tick(1);
    await button('today');
    const pv2 = await tick(2);
    await button('open-the-end');
    check(pv1 && pv2 && await tick(3), `${tag} Limits (valid-range): swipes stop at the end of the range (${swipes} swipes), Today and Open the end tick all three`);
    // Hidden days: a tap on the seam mark; a held drag of Wrap-up a day on; the toggle.
    await open('hidden-days');
    b = await bar('Weekend delivery', 60);
    if (b) await tap(b);
    const ph1 = await tick(1);
    const clearH = await empty();
    if (clearH) await tap(clearH);
    // Held near its start: Wrap-up runs on over the weekend, and its middle would drag into the edge scroll.
    b = await bar('Wrap-up', 30);
    if (b) await press({ x: b.left + 15, y: b.y }, [[b.left + 165, b.y]]);
    const ph2 = await tick(2);
    await button('hide-the-weekend');
    check(ph1 && ph2 && await tick(3), `${tag} Limits (hidden-days): a tap on the seam mark, a held drag of Wrap-up past it and the toggle tick all three (${ph1}, ${ph2})`);
    // Visible hours: Hours; a held drag of Late call past 18:00; 06–22.
    await open('visible-hours');
    await button('hours');
    const pw1 = await tick(1);
    b = await bar('Late call', 20);
    if (b) await press(b, [[b.x + 160, b.y]]);
    const pw2 = await tick(2);
    await button('visible-hours', '06–22');
    check(pw1 && pw2 && await tick(3), `${tag} Limits (visible-hours): Hours, a held drag of Late call past the fold and 06–22 tick all three (${pw1}, ${pw2})`);
    // 0.7.0 part 2, sources: swipes ask for more, a held drag moves a loaded job, taps on the buttons.
    const swipe = async (n, dx = 200) => {
      for (let i = 0; i < n; i++) {
        const m = await mid();
        await drag({ x: m.x + dx / 2, y: m.y }, { x: m.x - dx / 2, y: m.y });
        await wait(200);
      }
    };
    const slider = async (key, fraction) => {
      const r = await page.evaluate((key) => { const el = document.querySelector(`[data-control="${key}"] input`); el.scrollIntoView({ block: 'center' }); const r = el.getBoundingClientRect(); return { left: r.left, width: r.width, y: r.top + r.height / 2 }; }, key);
      await tap({ x: Math.round(r.left + 8 + (r.width - 16) * fraction), y: Math.round(r.y) });
    };
    await open('function-source');
    await swipe(4);
    await wait(400);
    const sf1 = await tick(1);
    let lb = (await visible(1))[0];
    if (lb) await press(lb, [[lb.x + 20, lb.y + 64]]);
    const sf2 = await tick(2);
    await button('refetch');
    check(sf1 && sf2 && await tick(3), `${tag} Sources (function-source): swipes ask for the new days, a held drag moves a loaded job to another crew, Refetch tick all three (${sf1}, ${sf2})`);
    await open('lazy-loading');
    await swipe(5);
    await wait(800);
    const sl1 = await tick(1);
    await slider('delay', 0.65);
    await swipe(5);
    await wait(1800);
    check(sl1 && await tick(2), `${tag} Sources (lazy-loading): swipes load the next weeks, and again with a delay of a second or more (${await page.evaluate(() => document.querySelector('[data-control="delay"] .g-field-value')?.textContent)})`);
    await open('load-retry');
    await swipe(6);
    await wait(500);
    const sr1b = await tick(1);
    await button('server-down');
    await button('retry');
    await wait(400);
    check(sr1b && await tick(2), `${tag} Sources (load-retry): swipes reach time that fails, Server down off and Retry load it`);
    await open('several-sources');
    await button('deliveries');
    const sv1 = await tick(1);
    await button('deliveries');
    await wait(500);
    const sv2 = await tick(2);
    const findDelivery = () => page.evaluate(() => {
      document.querySelector('[data-demo-box]').scrollIntoView({ block: 'center' });
      const v = document.querySelector('[data-demo-box] .tl-viewport');
      const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
      const right = Math.min(v.getBoundingClientRect().right, innerWidth) - 4;
      const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => { const r = b.getBoundingClientRect(); return (b.getAttribute('aria-label') ?? '').startsWith('Delivery') && r.left > grid + 2 && r.right < right; });
      if (!b) return null;
      const r = b.getBoundingClientRect();
      return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) };
    });
    let del = await findDelivery();
    for (let i = 0; i < 8 && !del; i++) { await swipe(1, 120); await wait(300); del = await findDelivery(); }
    if (del) await tap(del);
    check(sv1 && sv2 && !!del && await tick(3), `${tag} Sources (several-sources): Deliveries off and on, a tap on a delivery tick all three (${sv1}, ${sv2}, ${!!del})`);
    await open('load-edit-save');
    lb = (await visible(1))[0];
    if (lb) await press(lb, [[lb.x + 60, lb.y]]);
    const se1 = await tick(1);
    const spare = await empty();
    if (spare) await press(spare, [[spare.x + 70, spare.y]]);
    await settle();
    await page.keyboard.press('Escape').catch(() => {});
    const se2 = await tick(2);
    await button('save');
    check(se1 && se2 && await tick(3), `${tag} Sources (load-edit-save): a held drag, a held drag on empty space and Save tick all three (${se1}, ${se2})`);
    // 0.7.0 part 2, drag in: a swipe on the list scrolls it (nothing picked up); a long press on a job and a drag onto a crew
    // drops it; on two timelines, a held booking dragged from one into the other.
    await open('drag-from-list');
    const listAt = await at('.g-items');
    let listScrolled = 0;
    if (listAt) {
      await drag({ x: listAt.x, y: listAt.y + 20 }, { x: listAt.x, y: listAt.y - 40 });
      listScrolled = await page.evaluate(() => document.querySelector('.g-items').scrollTop);
      await page.evaluate(() => { document.querySelector('.g-items').scrollTop = 0; });
    }
    const pickedBySwipe = await tick(1);
    const job = await at('.g-items [data-drag-key="job-3"]');
    const crew = await page.evaluate(() => {
      const l = [...document.querySelectorAll('[data-demo-box] .tl-row-name')].find((e) => e.textContent === 'South crew');
      const v = document.querySelector('[data-demo-box] .tl-viewport');
      const g = v.querySelector('.tl-labels').getBoundingClientRect().right, r = l.getBoundingClientRect();
      return { x: Math.round(g + 60), y: Math.round(r.top + r.height / 2) };
    });
    if (job) await press(job, [[job.x, job.y + 40], [crew.x, crew.y]]);
    check(listScrolled > 0 && !pickedBySwipe && !!job && await tick(1), `${tag} Drag in (drag-from-list): a swipe scrolls the list (${listScrolled} px) and picks nothing up, a long press and a drag drops a job on a crew`);
    await open('two-timelines');
    const held = await page.evaluate(() => {
      document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' });
      const e = document.querySelector('[data-demo-box] .bar');
      const r = e.getBoundingClientRect();
      return { x: Math.round(r.left + Math.min(r.width / 2, 30)), y: Math.round(r.top + r.height / 2) };
    });
    await wait(300);
    const into = await page.evaluate(() => {
      const l = [...document.querySelectorAll('[data-demo-box2] .tl-row-name')].find((e) => e.textContent === 'South crew');
      const v = document.querySelector('[data-demo-box2] .tl-viewport');
      const g = v.querySelector('.tl-labels').getBoundingClientRect().right, r = l.getBoundingClientRect();
      return { x: Math.round(g + 80), y: Math.round(r.top + r.height / 2) };
    });
    if (into.y < device.viewport.height - 10) await press(held, [[held.x + 5, held.y + 30], [into.x, into.y]]);
    check(into.y < device.viewport.height - 10 && await tick(1), `${tag} Drag in (two-timelines): a held booking dragged out of Requests lands in Plan`);
    // 0.7.0 part 2, iCalendar: Import the sample and a held drag of the stand-up; a file picked; on export, a held drag
    // changes the preview, X- property, and Download.
    await open('import-ics');
    await button('import-the-sample');
    await settle();
    const pi1 = await tick(1);
    const su = await bar('Weekly stand-up');
    if (su) await press(su, [[su.x + 50, su.y]]);
    const pi2 = await tick(2);
    const pickAt = await at('[data-control="pick-a-ics-file"]');
    const [phoneChooser] = await Promise.all([page.waitForEvent('filechooser', { timeout: 5000 }).catch(() => null), pickAt ? tap(pickAt) : Promise.resolve()]);
    if (phoneChooser) await phoneChooser.setFiles({ name: 'mine.ics', mimeType: 'text/calendar', buffer: Buffer.from('BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:p1\r\nDTSTART:20300101T090000Z\r\nDURATION:PT1H\r\nSUMMARY:Phone file\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n') });
    await settle();
    check(pi1 && !!su && pi2 && !!phoneChooser && await tick(3), `${tag} Import and export (import-ics): Import the sample, a held drag of the stand-up, a file picked tick all three (${pi1}, ${pi2})`);
    await open('export-ics');
    const before = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
    const ej = await bar('Survey loft');
    if (ej) await press(ej, [[ej.x + 90, ej.y]]);
    const pe1 = await tick(1) && (await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '')) !== before;
    await button('resource-as', 'X- property');
    const pe2 = await tick(2);
    const dlAt = await at('[data-control="download-ics"]');
    const [phoneDownload] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), dlAt ? tap(dlAt) : Promise.resolve()]);
    check(pe1 && pe2 && phoneDownload?.suggestedFilename() === 'crew-plan.ics' && await tick(3), `${tag} Import and export (export-ics): a held drag changes the preview, X- property, Download tick all three (${pe1}, ${pe2})`);
    // 0.7.0 part 2, export: Rows as shown, a held drag, Download CSV; a held drag redraws the picture, 1x, Download PNG;
    // Pages wide 2, Portrait, Print.
    await open('export-csv');
    await button('what', 'Rows as shown');
    const xpc1 = await tick(1);
    const xcj = await bar('Survey');
    if (xcj) await press(xcj, [[xcj.x + 60, xcj.y]]);
    const xpc2 = await tick(2);
    const csvAt = await at('[data-control="download-csv"]');
    const [phoneCsv] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), csvAt ? tap(csvAt) : Promise.resolve()]);
    check(xpc1 && xpc2 && phoneCsv?.suggestedFilename() === 'crews.csv' && await tick(3), `${tag} Import and export (export-csv): Rows as shown, a held drag, Download tick all three (${xpc1}, ${xpc2})`);
    await open('export-png');
    const xpj = await bar('Survey');
    if (xpj) await press(xpj, [[xpj.x + 60, xpj.y]]);
    await wait(300);
    const xpp1 = await tick(1);
    await button('scale', '1x');
    const xpp2 = await tick(2);
    const pngAt = await at('[data-control="download-png"]');
    const [phonePng] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), pngAt ? tap(pngAt) : Promise.resolve()]);
    const pngWide = await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth);
    check(xpp1 && xpp2 && /^crew-plan/.test(phonePng?.suggestedFilename() ?? '') && pngWide && await tick(3), `${tag} Import and export (export-png): a held drag redraws, 1x, Download tick all three, the preview fits the screen (${xpp1}, ${xpp2})`);
    await open('print-pdf');
    await page.evaluate(() => { window.print = () => { window.__printed = true; }; });
    await button('pages-wide', '2');
    const xpr1 = await tick(1);
    await button('orientation', 'Portrait');
    const xpr2 = await tick(2);
    await button('print-or-save-as-pdf');
    const printWide = await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth);
    check(xpr1 && xpr2 && printWide && await tick(3), `${tag} Import and export (print-pdf): Pages wide 2, Portrait, Print tick all three, the page preview fits the screen (${xpr1}, ${xpr2})`);
    // 0.7.0 part 3, repeating: swipes a week ahead and a tap on a walk; Last Friday; a held drag of a stand-up asks and
    // This one is tapped in the chooser; Import the sample and a held drag of a stand-up.
    await open('weekly-pattern');
    const repSwipe = await empty();
    if (repSwipe) for (let i = 0; i < 8; i++) await drag({ x: width - 20, y: repSwipe.y }, { x: 40, y: repSwipe.y });
    await wait(400);
    const repRp1 = await tick(1);
    const repWalk = await bar('Site walk');
    if (repWalk) await tap(repWalk);
    check(repRp1 && !!repWalk && await tick(3), `${tag} Repeating (weekly-pattern): swipes a week ahead and a tap on a walk tick their steps (${repRp1}, ${!!repWalk})`);
    await open('rules-and-exclusions');
    await button('rule', 'Last Friday');
    check(await tick(1), `${tag} Repeating (rules-and-exclusions): Last Friday ticks its step`);
    await open('edit-one-or-all');
    const repStand = await bar('Stand-up');
    if (repStand) await press(repStand, [[repStand.x + 40, repStand.y]]);
    await page.waitForSelector('.g-popup .menu-item', { timeout: 3000 }).catch(() => {});
    const repItems = await page.evaluate(() => [...document.querySelectorAll('.g-popup .menu-item')].map((e) => e.textContent.trim()));
    const repOne = await at('.g-popup .menu-item');
    if (repOne) await tap(repOne);
    check(!!repStand && repItems[0] === 'This one' && repItems.includes('All') && await tick(1), `${tag} Repeating (edit-one-or-all): a held drag of a stand-up opens the chooser (${repItems.join(', ')}), This one tapped ticks its step`);
    await open('ics-repeats');
    await button('import-the-sample');
    await settle();
    const repIp1 = await tick(1);
    const repCrew = await bar('Crew stand-up');
    if (repCrew) await press(repCrew, [[repCrew.x + 40, repCrew.y]]);
    check(repIp1 && !!repCrew && await tick(2), `${tag} Repeating (ics-repeats): Import the sample and a held drag of a stand-up tick their steps (${repIp1}, ${!!repCrew})`);
    // 0.7.0 part 3, time zones: New York tapped and a bar tapped (its card); Tokyo; swipes on to the day of 23 h and a held
    // drag of Night check.
    await open('display-time-zone');
    await button('show-in', 'New York');
    const tzP1 = await tick(1);
    const tzRel = await bar('Release notes');
    if (tzRel) await tap(tzRel);
    check(tzP1 && !!tzRel && await tick(2), `${tag} Time and language (display-time-zone): New York and a tap on a bar tick their steps (${tzP1}, ${!!tzRel})`);
    await open('two-zones');
    await button('second-zone', 'Tokyo');
    const tzRow = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-tick.zone2').length);
    check(tzRow > 0 && await tick(1), `${tag} Time and language (two-zones): Tokyo ticks its step, the second zone's row shows (${tzRow} ticks)`);
    await open('dst-day');
    const tzSwipe = await empty();
    let tzSeen = false;
    if (tzSwipe) for (let i = 0; i < 16 && !tzSeen; i++) { await drag({ x: width - 20, y: tzSwipe.y }, { x: Math.round(width / 2), y: tzSwipe.y }); await wait(700); tzSeen = await page.evaluate(() => document.querySelector('.g-step[data-step="1"]')?.classList.contains('done')); }
    const tzP3 = await tick(1);
    const tzNight = await bar('Night check');
    if (tzNight) await press(tzNight, [[tzNight.x + 40, tzNight.y]]);
    check(tzP3 && !!tzNight && await tick(2), `${tag} Time and language (dst-day): swipes on to the day of 23 h and a held drag of Night check tick their steps (${tzP3}, ${!!tzNight})`);
    // 0.7.0 part 3, languages: Deutsch tapped; Sunday tapped; right to left, a held drag of a bar to the left (later).
    await open('languages');
    await button('language', 'Deutsch');
    check(await tick(1), `${tag} Time and language (languages): Deutsch ticks its step`);
    await open('plural-forms');
    await button('count', '1');
    const pfP1 = await tick(1);
    await button('language', 'العربية');
    await button('count', '2');
    check(pfP1 && await tick(2), `${tag} Time and language (plural-forms): 1 and then Arabic's 2 tapped tick their steps`);
    await open('first-day-and-clock');
    await button('week-starts', 'Sunday');
    check(await tick(1), `${tag} Time and language (first-day-and-clock): Sunday ticks its step`);
    await open('right-to-left');
    // A mirrored timeline has its names on the right: a bar between the left edge and them.
    await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'center' }));
    await wait(100);
    const rtlTouch = await page.evaluate(() => {
      const v = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect();
      const names = document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect();
      const b = [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.getBoundingClientRect())
        .find((r) => r.width >= 24 && r.left + r.width / 2 > v.left + 90 && r.right < names.left - 4 && r.top > Math.max(v.top, 0) + 50 && r.bottom < Math.min(v.bottom, innerHeight));
      return b ? [{ x: Math.round(b.left + b.width / 2), y: Math.round(b.top + b.height / 2) }] : [];
    });
    if (rtlTouch.length) await press(rtlTouch[0], [[rtlTouch[0].x - 70, rtlTouch[0].y]]);
    const rtlNamesRight = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect(); const l = document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect(); return l.left > v.left + v.width / 3; });
    check(rtlTouch.length === 1 && rtlNamesRight && await tick(1), `${tag} Time and language (right-to-left): mirrored (the names on the right), a held drag of a bar to the left is later and ticks its step`);
    // 0.8.0, the calendar by touch: a swipe changes the days, a tap selects, a long press lifts and moves or draws, the
    // round handles of a selected event resize, the month's day lists; 44 px targets and no sideways scroll at this width.
    const calMid = async (sel, box = 'data-demo-box') => {
      await page.evaluate((box) => document.querySelector(`[${box}]`)?.scrollIntoView({ block: 'start' }), box);
      await wait(150);
      return page.evaluate(([sel, box]) => {
        const all = [...document.querySelectorAll(`[${box}] ${sel}`)].map((e) => e.getBoundingClientRect()).filter((r) => r.height >= 16 && r.top > 120 && r.bottom < innerHeight - 10 && r.left >= 0 && r.right <= innerWidth);
        const r = all[0];
        return r ? { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(r.height / 2, 12)), top: r.top, bottom: r.bottom, left: r.left, right: r.right } : null;
      }, [sel, box]);
    };
    const calTitle = () => page.evaluate(() => document.querySelector('.g-cal-title')?.textContent ?? '');
    await open('calendar-week');
    const cwDays = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-dayhead').length);
    const cwT0 = await calTitle();
    const cwGrid = await page.evaluate(() => !!document.querySelector('[data-demo-box] .cal-grid'));
    // The calendar on screen first (on an iPhone 13 it starts below the fold, under the demo's controls).
    await page.evaluate(() => document.querySelector('[data-demo-box]')?.scrollIntoView({ block: 'start' }));
    await wait(150);
    const cwBody = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-scroll').getBoundingClientRect(); return { y: Math.round(Math.min(r.bottom, innerHeight) - 60) }; });
    await drag({ x: width - 30, y: cwBody.y }, { x: Math.round(width / 2) - 40, y: cwBody.y });
    await wait(400);
    const cwT1 = await calTitle();
    const cwSwiped = await tick(1);
    const cwEv = await calMid('.cal-block');
    if (cwEv) await tap(cwEv);
    const cwSel = await tick(2);
    const cwEv2 = await calMid('.cal-block:not(.selected)');
    if (cwEv2) await press(cwEv2, [[cwEv2.x, cwEv2.y + 60]]);
    const cwMoved = await tick(3);
    check(cwDays === 3 && !!cwGrid && cwT0 !== cwT1 && cwSwiped && !!cwEv && cwSel && !!cwEv2 && cwMoved,
      `${tag} Calendar (calendar-week): ${cwDays} days on a phone, a swipe goes on (“${cwT0}” to “${cwT1}”), a tap selects, a long press lifts and moves; each ticks its step (${[!!cwGrid, cwSwiped, !!cwEv, cwSel, !!cwEv2, cwMoved].map(Number).join('')})`);
    await open('calendar-create-move');
    const ccFree = () => page.evaluate(() => {
      document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' });
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const r = g.getBoundingClientRect(), w = +g.dataset.colW;
      // A working day's column (the three days start at today, so a weekend can be among them) and a half hour between
      // 08:30 and 16:00 with an hour and a half free below it: room to draw 30 minutes and pull the end down 45 more.
      const heads = [...document.querySelectorAll('[data-demo-box] .cal-dayhead')];
      const evs = [...document.querySelectorAll('[data-demo-box] .cal-ev')].map((e) => e.getBoundingClientRect());
      const hour = +g.dataset.hourPx;
      const first = [...document.querySelectorAll('[data-demo-box] .cal-ev')].find((e) => /09:00/.test(e.getAttribute('aria-label') ?? ''))?.getBoundingClientRect().top;
      if (first === undefined) return null; // every working day has a 09:00 standup
      const nine = first;
      for (let h = 8.5; h <= 16; h += 0.5) {
        const y = nine + (h - 9) * hour;
        if (y < 150 || y + 1.5 * hour > innerHeight - 90) continue;
        for (let c = 0; c < +g.dataset.cols; c++) {
          if (heads[c]?.classList.contains('off')) continue;
          const left = r.left + c * w, right = left + w;
          if (evs.every((e) => e.right <= left + 2 || e.left >= right - 2 || e.bottom <= y - 1 || e.top >= y + 1.5 * hour - 1)) return { x: Math.round(left + w / 2), y: Math.round(y + 3) };
        }
      }
      return null;
    });
    // A Friday's three days are Friday (no hour and a half free on screen) and the weekend: go on to Monday's three.
    let ccEmpty = await ccFree();
    if (!ccEmpty) {
      const nx = await at('.g-cal-next');
      if (nx) { await tap(nx); await settle(); ccEmpty = await ccFree(); }
    }
    if (ccEmpty) await press(ccEmpty, [[ccEmpty.x, ccEmpty.y + 24]]);
    const ccDrawn = await tick(1);
    const ccSelEv = await calMid('.cal-block.selected');
    const ccHandle = await page.evaluate(() => { const h = document.querySelector('[data-demo-box] .cal-block.selected .cal-edge.bottom'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), w: r.width, h: r.height }; });
    if (ccHandle) await drag(ccHandle, { x: ccHandle.x, y: ccHandle.y + 36 });
    const ccResized = await tick(2);
    await button('undo');
    const ccUndone = await tick(3);
    check(!!ccEmpty && ccDrawn && !!ccSelEv && !!ccHandle && ccHandle.w >= 44 && ccHandle.h >= 44 && ccResized && ccUndone,
      `${tag} Calendar (calendar-create-move): a long press draws an event, its handle (${ccHandle?.w}x${ccHandle?.h} px) resizes it, Undo; each ticks its step (${[!!ccEmpty, ccDrawn, !!ccSelEv, !!ccHandle, ccResized, ccUndone].map(Number).join('')} at ${ccEmpty?.x},${ccEmpty?.y}; handle ${ccHandle?.x},${ccHandle?.y})`);
    await open('calendar-month');
    const cmDots = await page.evaluate(() => ({ dots: document.querySelectorAll('[data-demo-box] .cal-dots .cal-dot').length, bars: document.querySelectorAll('[data-demo-box] .cal-ev').length }));
    const cmCell = await calMid('.cal-cell:not(.quiet):has(.cal-dot) .cal-daynum');
    if (cmCell) await tap(cmCell);
    const cmList = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-daylist .cal-pop-item').length);
    const cmListed = await tick(2);
    const cmT0 = await calTitle();
    const cmBody = await calMid('.cal-cell.today, .cal-cell:not(.quiet)');
    if (cmBody) await drag({ x: width - 30, y: cmBody.y }, { x: 40, y: cmBody.y });
    await wait(400);
    const cmT1 = await calTitle();
    const cmSwiped = await tick(1);
    check(cmDots.dots > 10 && cmDots.bars === 0 && cmT0 !== cmT1 && cmSwiped && cmListed && cmList > 0,
      `${tag} Calendar (calendar-month): dots (${cmDots.dots}) for bars, a swipe changes the month (“${cmT0}” to “${cmT1}”), a tap lists the day (${cmList} events); each ticks its step`);
    await open('calendar-more');
    const mmCell = await page.evaluate(() => { const c = [...document.querySelectorAll('[data-demo-box] .cal-cell')].find((c) => c.querySelector('.cal-count')); if (!c) return null; c.scrollIntoView({ block: 'center' }); const r = c.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), w: r.width, h: r.height }; });
    if (mmCell) await tap(mmCell);
    const mmSheet = await page.evaluate(() => { const s = document.querySelector('[data-demo-box] .cal-pop.cal-sheet'); if (!s) return null; const r = s.getBoundingClientRect(); const i = s.querySelector('.cal-pop-item')?.getBoundingClientRect(); return { bottom: Math.round(r.bottom), item: i ? Math.round(i.height) : 0 }; });
    const mmOpen = await tick(1);
    const mmItem = await page.evaluate(() => { const i = document.querySelector('[data-demo-box] .cal-sheet .cal-pop-item'); if (!i) return null; const r = i.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; });
    if (mmItem) await tap(mmItem);
    const mmPicked = await tick(2);
    check(!!mmCell && !!mmSheet && mmSheet.item >= 44 && mmOpen && mmPicked, `${tag} Calendar (calendar-more): a tap on a busy day opens a bottom panel (items ${mmSheet?.item} px high), a tap on an item picks it; each ticks its step`);
    await open('calendar-and-timeline');
    const ctStack = await page.evaluate(() => { const a = document.querySelector('[data-demo-box]').getBoundingClientRect(), b = document.querySelector('[data-demo-box2]').getBoundingClientRect(); return b.top >= a.bottom - 1 && Math.abs(a.width - b.width) < 2; });
    const ctEv = await calMid('.cal-block');
    if (ctEv) await tap(ctEv);
    const ctSel = await tick(1);
    check(ctStack && !!ctEv && ctSel, `${tag} Calendar (calendar-and-timeline): the calendar and the timeline stack, a tap in the calendar selects in both`);
    // 0.8.0 part 2: the agenda list by touch: 44 px rows or more, a tap selects, a swipe changes the week.
    await open('calendar-list');
    const lpRow = await calMid('.cal-lrow');
    const lpH = await page.evaluate(() => Math.round(document.querySelector('[data-demo-box] .cal-lrow')?.getBoundingClientRect().height ?? 0));
    if (lpRow) await tap(lpRow);
    const lpSel = await tick(1);
    const lpT0 = await calTitle();
    const lpY = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-list-scroll').getBoundingClientRect(); return Math.round(Math.max(r.top, 0) + Math.min(r.height, innerHeight - Math.max(r.top, 0)) / 2); });
    await drag({ x: width - 30, y: lpY }, { x: 40, y: lpY });
    await wait(400);
    const lpT1 = await calTitle();
    const lpNext = await tick(2);
    check(!!lpRow && lpH >= 44 && lpSel && lpT0 !== lpT1 && lpNext, `${tag} Calendar (calendar-list): rows ${lpH} px high, a tap selects, a swipe goes on (“${lpT0}” to “${lpT1}”); each ticks its step`);
    // 0.8.0 part 2: the year by touch: a long press then a drag picks days, a swipe changes the year, a tap opens a day.
    await open('calendar-year');
    const ypDay = await calMid('.cal-yday');
    const ypSize = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-yday').getBoundingClientRect(); return Math.round(Math.min(r.width, r.height)); });
    const ypWide = await page.evaluate(() => document.documentElement.scrollWidth);
    if (ypDay) await press(ypDay, [[Math.min(width - 20, ypDay.x + ypSize * 2), ypDay.y]]);
    const ypPick = await tick(1);
    const ypT0 = await calTitle();
    const ypY = ypDay?.y ?? 400;
    await drag({ x: width - 30, y: ypY }, { x: 40, y: ypY });
    await wait(400);
    const ypT1 = await calTitle();
    const ypNext = await tick(2);
    const ypDay2 = await calMid('.cal-yday');
    if (ypDay2) await tap(ypDay2);
    await wait(200);
    const ypView = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-viewport')?.dataset.view);
    check(!!ypDay && ypSize >= 44 && ypWide <= width && ypPick && ypT0 !== ypT1 && ypNext && ypView === 'day' && await tick(3),
      `${tag} Calendar (calendar-year): days ${ypSize} px, a held drag picks days, a swipe goes from ${ypT0} to ${ypT1}, a tap opens the day (${ypView}); each ticks its step`);
    // 0.8.0 part 2: resource columns by touch: two people's columns, a long press moves an event into the other one, a long
    // press draws in a column, Undo; a swipe shows the next people.
    await open('calendar-resources');
    await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }));
    await wait(150);
    const rpNames0 = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .cal-resname')].map((x) => x.textContent));
    const rpFind = () => page.evaluate(() => (() => {
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const sc = g.closest('.cal-scroll').getBoundingClientRect(), w = +g.dataset.colW;
      const b = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 20 && r.top > Math.max(sc.top, 0) + 100 && r.top + 24 < Math.min(sc.bottom, innerHeight) - 10 && +x.dataset.col < +g.dataset.cols - 1 && r.left + r.width / 2 + w < Math.min(sc.right, innerWidth) - 4; });
      if (!b) return null;
      const r = b.getBoundingClientRect();
      return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(12, r.height / 2)), w, id: b.dataset.id, col: +b.dataset.col };
    })());
    const rpBlock = await rpFind();
    if (rpBlock) await press(rpBlock, [[rpBlock.x + rpBlock.w, rpBlock.y]]);
    const rpMoved = await tick(1);
    const rpFree = await page.evaluate(() => (() => {
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const r = g.getBoundingClientRect(), w = +g.dataset.colW, hour = +g.dataset.hourPx;
      const sc = g.closest('.cal-scroll').getBoundingClientRect();
      const heads = [...document.querySelectorAll('[data-demo-box] .cal-dayhead')];
      const evs = [...document.querySelectorAll('[data-demo-box] .cal-ev')].map((e) => e.getBoundingClientRect());
      const top = Math.max(sc.top, 0) + 110, bottom = Math.min(sc.bottom, innerHeight) - 20;
      for (let y = top; y + 1.5 * hour < bottom; y += 12) {
        for (let c = 0; c < +g.dataset.cols; c++) {
          if (heads[c]?.classList.contains('off')) continue;
          const left = r.left + c * w, right = left + w;
          if (left < sc.left + 40 || right > Math.min(sc.right, innerWidth)) continue;
          if (evs.every((e) => e.right <= left + 2 || e.left >= right - 2 || e.bottom <= y - 1 || e.top >= y + 1.5 * hour - 1)) return { x: Math.round(left + w / 2), y: Math.round(y + 3), col: c };
        }
      }
      return null;
    })());
    if (rpFree) await press(rpFree, [[rpFree.x, rpFree.y + 40]]);
    const rpDrawn = await tick(2);
    await button('undo');
    const rpUndone = await tick(3);
    const rpY = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-scroll').getBoundingClientRect(); return Math.round(Math.min(r.bottom, innerHeight) - 80); });
    await drag({ x: width - 30, y: rpY }, { x: 40, y: rpY });
    await wait(400);
    const rpNames1 = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .cal-resname')].map((x) => x.textContent));
    const rpWide = await page.evaluate(() => document.documentElement.scrollWidth);
    check(rpNames0.length === 2 && !!rpBlock && rpMoved && !!rpFree && rpDrawn && rpUndone && rpNames1[0] !== rpNames0[0] && rpWide <= width,
      `${tag} Calendar (calendar-resources): ${rpNames0.join(', ')}; a held drag into the other column, a held draw and Undo tick the steps; a swipe shows ${rpNames1.join(', ')}`);
    // 0.9.1: on a 316 px screen (a small phone, or a phone's split screen: the calendar 282 px wide) two narrow columns still
    // show (from a 300 px screen), the names cut short, so that a held drag reaches the other person.
    const rpSize = page.viewportSize();
    await page.setViewportSize({ width: 316, height: rpSize.height });
    await open('calendar-resources');
    await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }));
    await wait(200);
    const rnNames = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .cal-resname')].map((x) => ({ t: x.textContent, cut: x.scrollWidth > x.clientWidth + 1 })));
    const rnBlock = await rpFind();
    if (rnBlock) await press(rnBlock, [[rnBlock.x + rnBlock.w, rnBlock.y]]);
    const rnMoved = await tick(1);
    const rnWide = await page.evaluate(() => document.documentElement.scrollWidth);
    await page.setViewportSize(rpSize);
    check(rnNames.length === 2 && !!rnBlock && rnBlock.w >= 110 && rnMoved && rnWide <= 316,
      `${tag} Calendar (calendar-resources) at 316 px: two columns of ${rnBlock?.w} px (${rnNames.map((n) => n.t + (n.cut ? ', cut' : '')).join(' | ')}); a held drag moves an event into the other one and ticks the step`);
    await open('calendar-days');
    await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }));
    await wait(150);
    const dpT0 = await calTitle();
    const dpY = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-scroll').getBoundingClientRect(); return Math.round(Math.min(r.bottom, innerHeight) - 80); });
    await drag({ x: width - 30, y: dpY }, { x: 60, y: dpY });
    await wait(400);
    const dpT1 = await calTitle();
    const dpNext = await tick(1);
    const dpBlock = await page.evaluate(() => (() => {
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const sc = g.closest('.cal-scroll').getBoundingClientRect(), w = +g.dataset.colW;
      const b = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 20 && r.top > Math.max(sc.top, 0) + 100 && r.top + 24 < Math.min(sc.bottom, innerHeight) - 10; });
      if (!b) return null;
      const r = b.getBoundingClientRect();
      return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(12, r.height / 2)), w, id: b.dataset.id, col: +b.dataset.col };
    })());
    if (dpBlock) await press(dpBlock, [[dpBlock.x, dpBlock.y + 48]]);
    const dpMoved = await tick(2);
    await button('undo');
    check(dpT0 !== dpT1 && dpNext && !!dpBlock && dpMoved && await tick(3), `${tag} Calendar (calendar-days): a swipe goes from “${dpT0}” to “${dpT1}”, a held drag moves an event, Undo; each ticks its step`);
    await open('calendar-weeks');
    const wpT0 = await calTitle();
    const wpCell = await calMid('.cal-cell');
    const wpY = wpCell?.y ?? 400;
    await drag({ x: width - 30, y: wpY }, { x: 40, y: wpY });
    await wait(400);
    const wpT1 = await calTitle();
    const wpNext = await tick(1);
    // A day with dots: a tap lists its events under the weeks; a long press on an empty day and a drag adds an event.
    const wpDay = await calMid('.cal-cell:has(.cal-dots)');
    if (wpDay) await tap(wpDay);
    const wpListed = await tick(2) && await page.evaluate(() => !!document.querySelector('[data-demo-box] .cal-daylist'));
    const wpEmpty = await page.evaluate(() => {
      const cells = [...document.querySelectorAll('[data-demo-box] .cal-cell:not(:has(.cal-dots))')].map((c) => c.getBoundingClientRect()).filter((r) => r.top > 100 && r.bottom < innerHeight - 10);
      for (let i = 0; i + 1 < cells.length; i++) if (Math.abs(cells[i].top - cells[i + 1].top) < 2 && Math.abs(cells[i].right - cells[i + 1].left) < 2) return { x: Math.round(cells[i].left + cells[i].width / 2), y: Math.round(cells[i].top + cells[i].height / 2), x2: Math.round(cells[i + 1].left + cells[i + 1].width / 2) };
      return null;
    });
    if (wpEmpty) await press(wpEmpty, [[wpEmpty.x2, wpEmpty.y]]);
    const wpWide = await page.evaluate(() => document.documentElement.scrollWidth);
    check(wpT0 !== wpT1 && wpNext && !!wpDay && wpListed && !!wpEmpty && await tick(3) && wpWide <= width,
      `${tag} Calendar (calendar-weeks): a swipe goes from “${wpT0}” to “${wpT1}”, a tap lists a day, a held drag across two empty days adds an event; each ticks its step`);
    // 0.8.0 part 2: Sync: a swipe on the timeline moves the calendar on, taps on ‹ in the calendar scroll the timeline back.
    await open('calendar-sync');
    await page.evaluate(() => document.querySelector('[data-demo-box2]').scrollIntoView({ block: 'center' }));
    await wait(600);
    const syL = () => page.evaluate(() => document.querySelector('[data-demo-box2] .tl-viewport')?.scrollLeft);
    const syDone = (n) => page.evaluate((n) => document.querySelector(`.g-step[data-step="${n}"]`)?.classList.contains('done'), n);
    const syT0 = await calTitle();
    const syVp = await page.evaluate(() => { const r = document.querySelector('[data-demo-box2] .tl-viewport').getBoundingClientRect(); return { x: Math.round(r.left + r.width * 0.85), y: Math.round(r.top + Math.min(r.height / 2, 70)), l: Math.round(r.left + r.width * 0.15) }; });
    for (let i = 0; i < 4 && !(await syDone(1)); i++) { await drag(syVp, { x: syVp.l, y: syVp.y }); await wait(500); }
    const syNext = await tick(1);
    // The swipe's fling ends first (until then the timeline still moves on, and the calendar with it, as it should).
    const syStill = async () => { for (let i = 0, last = -1; i < 20; i++) { const l = await syL(); if (l === last) return; last = l; await wait(150); } };
    await syStill();
    const syT1 = await calTitle(), syL1 = await syL();
    for (let i = 0; i < 6 && !(await syDone(2)); i++) { const p = await at('.g-cal-prev'); if (p) await tap(p); await wait(400); await syStill(); }
    const syBack = await tick(2);
    const syT2 = await calTitle(), syL2 = await syL();
    const syWide = await page.evaluate(() => document.documentElement.scrollWidth);
    check(syT1 !== syT0 && syNext && syBack && syL2 < syL1 && syWide <= width,
      `${tag} Calendar (calendar-sync): a swipe on the timeline takes the calendar from “${syT0}” to “${syT1}”, taps on ‹ take it to “${syT2}” and the timeline back (${syL1} to ${syL2} px); each ticks its step`);
    // 0.8.0 part 2: a calendar printed: Week, Portrait and Print by touch; the preview fits the screen.
    await open('calendar-print');
    await page.evaluate(() => { window.print = () => { window.__printed = true; }; });
    await button('print', 'Week');
    const cpr1 = await tick(1);
    await button('orientation', 'Portrait');
    const cpr2 = await tick(2);
    await button('print-or-save-as-pdf');
    const cprWide = await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth && !!window.__printed);
    check(cpr1 && cpr2 && cprWide && await tick(3), `${tag} Calendar (calendar-print): Week, Portrait, Print tick all three, the page preview fits the screen`);
    // 0.8.0 part 2: drag between the calendar and the timeline by touch: a held bar of the timeline up onto the calendar's
    // grid, a held block of the calendar down onto its own row of the timeline, Undo. Whatever the weekday: the bar and the
    // block are the first open ones on screen, the rows are found by their names.
    await open('calendar-timeline-drag');
    await page.evaluate(() => { const r = document.querySelector('[data-demo-box2]').getBoundingClientRect(); scrollBy(0, r.top + 160 - innerHeight); });
    await wait(400);
    const xdTip = (id) => page.evaluate((id) => document.querySelector(`[data-demo-box2] .bar[data-id="${id}"]`)?.dataset.tip?.split('\n')[2] ?? null, id);
    const xdBar = await page.evaluate(() => {
      const v = document.querySelector('[data-demo-box2] .tl-viewport'), vr = v.getBoundingClientRect();
      const lo = v.querySelector('.tl-labels').getBoundingClientRect().right + 4, hi = Math.min(vr.right, innerWidth) - 4;
      for (const b of document.querySelectorAll('[data-demo-box2] .bar:not(.locked)')) {
        const r = b.getBoundingClientRect(), l = Math.max(r.left, lo), rr = Math.min(r.right, hi);
        if (rr - l >= 12 && r.top > vr.top && r.bottom < Math.min(vr.bottom, innerHeight)) return { id: b.dataset.id, x: Math.round((l + rr) / 2), y: Math.round(r.top + r.height / 2) };
      }
      return null;
    });
    const xdCal = await page.evaluate(() => {
      const sc = document.querySelector('[data-demo-box] .cal-scroll'), s = sc.getBoundingClientRect();
      const top = Math.max(sc.querySelector('.cal-head').getBoundingClientRect().bottom, s.top, 0) + 20, bottom = Math.min(s.bottom, innerHeight) - 20;
      const g = document.querySelector('[data-demo-box] .cal-grid').getBoundingClientRect();
      return { x: Math.round(g.left + g.width / 2), y: Math.round((top + bottom) / 2) };
    });
    const xdT0 = xdBar && await xdTip(xdBar.id);
    if (xdBar) await press(xdBar, [[xdBar.x, xdBar.y - 60], [xdCal.x, xdCal.y]]);
    const xd1 = await tick(1);
    const xdT1 = xdBar && await xdTip(xdBar.id);
    const xdBlock = await page.evaluate(() => {
      const s = document.querySelector('[data-demo-box] .cal-scroll').getBoundingClientRect();
      const head = document.querySelector('[data-demo-box] .cal-head').getBoundingClientRect().bottom;
      const v = document.querySelector('[data-demo-box2] .tl-viewport'), vr = v.getBoundingClientRect(), lo = v.querySelector('.tl-labels').getBoundingClientRect().right;
      for (const b of document.querySelectorAll('[data-demo-box] .cal-ev:not(.locked)')) {
        const r = b.getBoundingClientRect(), bar = document.querySelector(`[data-demo-box2] .bar[data-id="${b.dataset.id}"]`);
        if (!bar || r.top < Math.max(head, 0) + 2 || r.top + 16 > Math.min(s.bottom, innerHeight)) continue;
        const who = bar.dataset.tip.split('\n')[1];
        const l = [...document.querySelectorAll('[data-demo-box2] .tl-row-label')].find((l) => l.textContent.trim() === who)?.getBoundingClientRect();
        if (!l || l.bottom > innerHeight) continue;
        return { id: b.dataset.id, x: Math.round(r.left + Math.min(r.width / 2, 60)), y: Math.round(r.top + 10), tx: Math.round((lo + Math.min(vr.right, innerWidth)) / 2), ty: Math.round(l.top + l.height / 2) };
      }
      return null;
    });
    const xdB0 = xdBlock && await xdTip(xdBlock.id);
    if (xdBlock) await press(xdBlock, [[xdBlock.x, xdBlock.y + 40], [xdBlock.tx, xdBlock.ty]]);
    const xd2 = await tick(2);
    const xdB1 = xdBlock && await xdTip(xdBlock.id);
    await button('undo');
    const xdWide = await page.evaluate(() => document.documentElement.scrollWidth);
    check(!!xdBar && xd1 && xdT1 !== xdT0 && !!xdBlock && xd2 && xdB1 !== xdB0 && await tick(3) && xdWide <= width,
      `${tag} Calendar (calendar-timeline-drag): a held bar dragged up into the calendar (${xdT0} to ${xdT1}), a held block dragged down onto its row of the timeline (${xdB0} to ${xdB1}), Undo; each ticks its step`);
    // 0.9.0: the Assistant demos by touch: a tap asks, a tap on a result selects it; results are 44 px buttons; no sideways scroll.
    const tapOn = async (sel) => { const p = await at(sel); if (p) await tap(p); await settle(); return !!p; };
    const resultH = () => page.evaluate(() => Math.min(...[...document.querySelectorAll('.g-result')].map((r) => r.getBoundingClientRect().height)));
    const wide = () => page.evaluate(() => document.documentElement.scrollWidth);
    await open('assistant-ask');
    await button('ask'); await settle();
    const aqN = await page.evaluate(() => document.querySelectorAll('.g-result').length);
    const aqH = await resultH();
    await tapOn('.g-result');
    await button('another-question');
    check(aqN > 0 && aqH >= 44 && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} Assistant (assistant-ask): a tap on Ask lists ${aqN} results (${aqH} px high), a tap on one selects it, Another question asks again; each ticks its step`);
    await open('assistant-load');
    await button('range', 'This week');
    await tapOn('.g-result[data-result^="c"]');
    await tapOn('[data-result^="l"]');
    check(await tick(1) && await tick(2) && await tick(3) && await wide() <= width, `${tag} Assistant (assistant-load): a range, a conflict and a person tapped tick the three steps`);
    await open('assistant-free');
    await button('ben'); await button('length', '1 h');
    const afN = await page.evaluate(() => document.querySelectorAll('.g-result').length);
    await tapOn('.g-result');
    const afBand = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-range').length);
    check(afN > 0 && afBand > 0 && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} Assistant (assistant-free): two people and a length give ${afN} slots, a tap on one shows it as a band; each ticks its step`);
    await open('assistant-explain');
    const exBar = (await visible(1))[0];
    if (exBar) await tap(exBar);
    await settle();
    const exN = await page.evaluate(() => document.querySelectorAll('.g-result').length);
    await button('explain-testing');
    await tapOn('.g-result:has(.g-result-detail)');
    check(!!exBar && exN > 0 && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} Assistant (assistant-explain): a tapped bar is explained in ${exN} facts, a tap on a fact that names another event goes to it; each ticks its step`);
    await open('assistant-preview');
    await button('propose-a-fix');
    const pvG = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length);
    await button('accept'); await settle();
    const pvG2 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length);
    await button('undo');
    check(pvG > 0 && pvG2 === 0 && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} Assistant (assistant-preview): Propose a fix draws ${pvG} ghosts, Accept applies them, Undo takes it back; each ticks its step`);
    // 0.9.1: by touch, a year of work added and the whole plan levelled a slice a frame, then accepted.
    await button('add-a-year-of-work'); await settle();
    await button('level-the-whole-plan');
    const lwG = await page.waitForFunction(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length, null, { timeout: 30000 }).then((h) => h.jsonValue(), () => 0);
    await button('accept'); await settle();
    const lwG2 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length);
    check(lwG > 0 && lwG2 === 0 && await wide() <= width,
      `${tag} Assistant (assistant-preview, 0.9.1): taps add a year of work and level the whole plan (${lwG} ghosts near the screen); a tap on Accept applies it`);
    await open('assistant-tools');
    await tapOn('[data-result="tpropose_move"]'); await button('run');
    await tapOn('[data-result="taccept_proposal"]'); await button('run');
    const tlLog = await page.evaluate(() => document.querySelector('#g-log').textContent);
    check(/waiting_for_person/.test(tlLog) && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} Assistant (assistant-tools): propose_move then accept_proposal by touch answers “waiting_for_person”; each ticks its step`);
    // 0.9.0: My schedule by touch: a tap opens an event's panel (a bottom sheet), its buttons are 44 px, a swipe moves the
    // week strip; no sideways scroll at the phone's width. Each demo's three steps played with a finger.
    const myTap = async (sel) => { const pt = await at(sel); if (pt) { await tap(pt); await settle(); } return !!pt; };
    const minH = (sel) => page.evaluate((sel) => Math.min(...[...document.querySelectorAll(sel)].map((b) => b.getBoundingClientRect().height)), sel);
    await open('my-day');
    const mdOpen = await myTap('[data-demo-box] .my-next-main');
    const mdSheet = await page.evaluate(() => !!document.querySelector('[data-demo-box] .my-sheet'));
    const mdBtn = await minH('[data-demo-box] .my-sheet .my-btn');
    await myTap('[data-demo-box] .my-sheet [data-my-action="start"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="close"]');
    await myTap('[data-demo-box] [data-my-tab="week"]');
    const mdTabH = await minH('[data-demo-box] .my-tab');
    check(mdOpen && mdSheet && mdBtn >= 44 && mdTabH >= 44 && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} My schedule (my-day): a tap on next up opens a bottom sheet (buttons ${mdBtn} px), Start marks it started, the Week tab (${mdTabH} px) opens; each ticks its step`);
    await open('my-week');
    await page.waitForSelector('[data-demo-box] .my-chipday', { timeout: 10000 }).catch(() => {});
    await myTap('[data-demo-box] .my-chipday:not(.selected)');
    const mwStrip = await at('[data-demo-box] .my-strip');
    const mwBefore = await page.evaluate(() => document.querySelector('[data-demo-box] .my-chipday')?.dataset.day);
    // A finger that takes over 900 ms is not a swipe to the page (myschedule.mjs): a swipe this script was slow with on a busy
    // runner (over 900 ms) and that moved nothing is made again, as bench/assistant.mjs does; a faster one that moves nothing
    // still fails.
    const mwDay = () => page.evaluate(() => document.querySelector('[data-demo-box] .my-chipday')?.dataset.day);
    for (let attempt = 0; mwStrip && attempt < 3; attempt++) {
      const t = Date.now();
      await drag({ x: mwStrip.x + 100, y: mwStrip.y }, { x: mwStrip.x - 100, y: mwStrip.y });
      const took = Date.now() - t - 150; // drag waits 150 ms after the finger lifts
      // The page's answer is waited for: a slow page that did take the swipe must not get a second one.
      const moved = await page.waitForFunction((b) => document.querySelector('[data-demo-box] .my-chipday')?.dataset.day !== b, mwBefore, { timeout: 1500 }).then(() => true, () => false);
      await settle();
      if (moved || took <= 900) break;
    }
    const mwAfter = await mwDay();
    await myTap('[data-demo-box] [data-my-view="three"]');
    const mwCal = await page.evaluate(() => !!document.querySelector('[data-demo-box] .cal-viewport'));
    const mwTicks = [await tick(1), await tick(2), await tick(3)];
    const mwWide = await wide();
    check(!!mwStrip && mwAfter > mwBefore && mwCal && mwTicks.every(Boolean) && mwWide <= width,
      `${tag} My schedule (my-week): a tap picks a day, a swipe moves the strip a week on (${mwBefore} to ${mwAfter}), 3 days shows the calendar's grid; each ticks its step`
      + (mwCal && mwTicks.every(Boolean) && mwWide <= width ? '' : ` (grid ${mwCal}, steps ${mwTicks.join('/')}, page ${mwWide} px)`));
    await open('my-progress');
    await myTap('[data-demo-box] .my-item:not(.past)');
    await myTap('[data-demo-box] .my-sheet [data-my-action="start"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="done"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="close"]');
    await button('undo'); await settle();
    check(await tick(1) && await tick(2) && await tick(3) && await wide() <= width, `${tag} My schedule (my-progress): Start, Done and Undo by touch tick the three steps`);
    await open('my-swap');
    await myTap('[data-demo-box] .my-item:not(.past)');
    await myTap('[data-demo-box] .my-sheet [data-my-action="swap"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="close"]');
    await button('approve'); await settle();
    await myTap('[data-demo-box] .my-item:not(.past):not([data-id="' + (await page.evaluate(() => document.querySelector('[data-demo-box] .my-item:not(.past)')?.dataset.id)) + '"])');
    await myTap('[data-demo-box] .my-sheet [data-my-action="swap"]');
    check(await tick(1) && await tick(2) && await tick(3) && await wide() <= width, `${tag} My schedule (my-swap): ask, the planner's answer, ask again, by touch; each ticks its step`);
    await open('my-time-off');
    await myTap('[data-demo-box] [data-my-action="time-off"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="send-time-off"]');
    await button('approve'); await settle();
    const toNotes = await page.evaluate(() => document.querySelector('#g-notes').textContent);
    check(/^0 waiting · 2 approved/.test(toNotes) && await tick(1) && await tick(2) && await tick(3) && await wide() <= width,
      `${tag} My schedule (my-time-off): the form, Send and the planner's Approve by touch (“${toNotes}”); each ticks its step`);
    await open('my-changes');
    await myTap('[data-demo-box] .my-change[data-id]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="acknowledge"]');
    await myTap('[data-demo-box] .my-sheet [data-my-action="close"]');
    await button('planner-moves-an-event'); await settle();
    await myTap('[data-demo-box] [data-my-action="mark-seen"]');
    check(await tick(1) && await tick(2) && await tick(3) && await wide() <= width, `${tag} My schedule (my-changes): Got it, the planner's move and Mark all seen by touch; each ticks its step`);
    check(errors.length === 0, `${tag} the played steps raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);
    await context.close();
  }
  await browser.close();
  server.close();
  console.log(checks.join('\n'));
  const failed = checks.filter((c) => c.startsWith('FAIL')).length;
  console.log(`\n${checks.length - failed} of ${checks.length} phone checks passed (${catalog.length} demos)`);
  process.exit(process.exitCode ?? 0);
}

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
  if (!noTimeline.has(id)) await page.waitForSelector('[data-demo-box] .bar, [data-demo-box] .cal-ev, [data-demo-box] .my-item', { timeout: 10000 }).catch(() => {});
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
      bars: document.querySelectorAll('[data-demo-box] .bar, [data-demo-box] .cal-ev, [data-demo-box] .cal-lrow, [data-demo-box] .cal-yday, [data-demo-box] .my-item').length,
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

// 0.9.3, Engine (initial-viewport): the first render with InitialViewport has rows, ticks and bars (without it, none); the phone
// size folds the grid; at Weeks the bars wait for the canvas.
await open('initial-viewport');
const ivLog = () => page.evaluate(() => document.querySelector('#g-log')?.textContent ?? '');
const iv0 = await ivLog();
const ivWith = /With InitialViewport[^:]*: (\d+) rows, (\d+) header ticks, (\d+) bars, the full grid/.exec(iv0);
const ivWithout = /Without it: 0 rows, (\d+) header ticks, 0 bars/.exec(iv0);
await page.click('[data-control="initial-size"] [data-option="Phone 360 x 740"]');
const iv1 = await ivLog();
const ivPhone = /With InitialViewport \(Phone[^:]*: (\d+) rows, \d+ header ticks, (\d+) bars, the compact grid/.exec(iv1);
await page.click('[data-control="zoom"] [data-option="Weeks"]');
const iv2 = await ivLog();
check(!!ivWith && Number(ivWith[1]) > 0 && Number(ivWith[3]) > 0 && !!ivWithout && !!ivPhone && Number(ivPhone[2]) > 0 && /Weeks: \d+ bars wait for the canvas/.test(iv2) && await tick(1) && await tick(2),
  `Engine (initial-viewport): the first render with InitialViewport has ${ivWith?.[1]} rows and ${ivWith?.[3]} bars (without it 0), the phone size ${ivPhone?.[2]} bars and the compact grid, Weeks leaves the bars to the canvas; both steps tick`);

await open('initial-viewport');
await openingCheck(page, 'Engine', false);
await page.click('[data-control="opens-on"] [data-option="The axis start"]');
const iv3 = await ivLog();
check(await tick(3) && !/opens at x/.test(iv3) && /With InitialViewport[^:]*: \d+ rows, \d+ header ticks, \d+ bars/.test(iv3),
  'Engine (initial-viewport): the axis start opens without an offset and ticks its step');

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

// ---- 0.7.0: the callbacks -------------------------------------------------------------------------------
// A spot on a row with `room` px clear to its right (optionally on a weekend or after hours).
const spotAt = (room = 110) => page.evaluate((room) => {
  for (const row of document.querySelectorAll('[data-demo-box] .tl-row')) {
    const r = row.getBoundingClientRect();
    const body = row.closest('.tl-viewport').querySelector('.tl-labels')?.getBoundingClientRect().right ?? r.left;
    const y = r.top + r.height / 2;
    for (let x = Math.max(r.left, body) + 20; x < r.right - room; x += 10) {
      let clear = true;
      for (let dx = -10; dx <= room && clear; dx += 6) {
        const el = document.elementFromPoint(x + dx, y);
        clear = el?.closest('.tl-row') === row && !el.closest('.bar');
      }
      if (clear) return { x, y };
    }
  }
  return null;
}, room);
const logText = () => page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
// Callbacks (click-hover): a click, a double-click (Handled: no rename box), pointing at a bar and away.
await open('click-hover');
let cb = await bar('Podcast record');
await page.mouse.move(cb.x, cb.y, { steps: 3 });
await page.mouse.click(cb.x, cb.y);
const clicked = await tick(1);
await page.waitForTimeout(500);
await page.mouse.dblclick(cb.x, cb.y);
const doubled = await tick(2) && !(await page.$('.tl-rename'));
await page.mouse.move(cb.x, cb.y - 120, { steps: 4 });
check(clicked && doubled && await tick(3) && /Entered = false/.test(await logText()), `Callbacks (click-hover): a click, a double-click (handled: no rename box) and pointing away tick all three; the log shows the calls`);
// Callbacks (date-click): a click on empty space, then one at the weekend; Add 2 h here makes a booking there.
await open('date-click');
let spot = await spotAt(40);
if (spot) await page.mouse.click(spot.x, spot.y);
const dated = await tick(1);
const weekend = await page.evaluate(() => {
  const t = [...document.querySelectorAll('[data-demo-box] .tl-tick.weekend')][0]?.getBoundingClientRect();
  const row = document.querySelector('[data-demo-box] .tl-row')?.getBoundingClientRect();
  return t && row ? { x: t.left + t.width / 2, y: row.top + row.height / 2 } : null;
});
if (weekend) {
  await page.evaluate((x) => { const v = document.querySelector('[data-demo-box] .tl-viewport'); const g = v.querySelector('.tl-labels').getBoundingClientRect().right; if (x > v.getBoundingClientRect().right - 20) v.scrollLeft += x - g - 200; }, weekend.x);
  await settle();
}
const we = await page.evaluate(() => {
  const t = [...document.querySelectorAll('[data-demo-box] .tl-tick.weekend')].map((e) => e.getBoundingClientRect()).find((r) => r.left > document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect().right);
  const row = [...document.querySelectorAll('[data-demo-box] .tl-row')][2]?.getBoundingClientRect();
  return t && row ? { x: t.left + t.width / 2, y: row.top + row.height / 2 } : null;
});
if (we) await page.mouse.click(we.x, we.y);
const off = await tick(2);
await page.click('[data-control="add-2-h-here"]');
check(!!spot && dated && !!we && off && await tick(3), `Callbacks (date-click): clicks on empty space and at the weekend, and Add 2 h here, tick all three (${(await logText()).split('\n')[0]})`);
// Callbacks (range-select): a drag draws a range and the page's form opens by it; over a weekend it is refused; Book.
await open('range-select');
spot = await spotAt(90);
if (spot) { await page.mouse.move(spot.x, spot.y); await page.mouse.down(); await page.mouse.move(spot.x + 80, spot.y, { steps: 8 }); await page.mouse.up(); }
await settle();
const kept = await page.evaluate(() => !!document.querySelector('[data-demo-box] .tl-new.kept'));
const formOpen = !!(await page.$('.g-popup'));
const selected = await tick(1);
await page.keyboard.press('Escape');
await settle();
const cleared = !(await page.$('[data-demo-box] .tl-new.kept'));
const sat = await page.evaluate(() => {
  const t = [...document.querySelectorAll('[data-demo-box] .tl-tick.weekend')].map((e) => e.getBoundingClientRect())[0];
  const row = document.querySelector('[data-demo-box] .tl-row')?.getBoundingClientRect();
  return t && row ? { x: t.left - 40, y: row.top + row.height - 6 } : null;
});
let refusedDrawn = false;
if (sat) {
  await page.evaluate((x) => { const v = document.querySelector('[data-demo-box] .tl-viewport'); const g = v.querySelector('.tl-labels').getBoundingClientRect().right; v.scrollLeft += x - g - 100; }, sat.x);
  await settle();
  const s2 = await page.evaluate(() => {
    const t = [...document.querySelectorAll('[data-demo-box] .tl-tick.weekend')].map((e) => e.getBoundingClientRect()).find((r) => r.left > document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect().right + 60);
    const row = document.querySelector('[data-demo-box] .tl-row')?.getBoundingClientRect();
    return t && row ? { x: t.left - 50, y: row.top + row.height - 5 } : null;
  });
  if (s2) {
    await page.mouse.move(s2.x, s2.y); await page.mouse.down(); await page.mouse.move(s2.x + 110, s2.y, { steps: 10 });
    refusedDrawn = await page.evaluate(() => !!document.querySelector('[data-demo-box] .tl-new.refused'));
    await page.mouse.up();
  }
}
await settle();
const vetoed = await tick(2) && !(await page.$('.g-popup'));
await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft = 0; });
await settle();
spot = await spotAt(90);
if (spot) { await page.mouse.move(spot.x, spot.y); await page.mouse.down(); await page.mouse.move(spot.x + 80, spot.y, { steps: 8 }); await page.mouse.up(); }
await settle();
await page.fill('.g-popup input', 'Mixdown').catch(() => {});
await page.click('.g-popup [data-control="book"]').catch(() => {});
await settle();
check(kept && formOpen && selected && cleared && refusedDrawn && vetoed && await tick(3) && !!(await bar('Mixdown')), `Callbacks (range-select): a drag keeps its range and opens the form, Escape clears it, a weekend range is drawn refused and opens nothing, Book makes “Mixdown” (kept ${kept}, form ${formOpen}, cleared ${cleared}, refused ${refusedDrawn})`);

// Callbacks (drag-lifecycle): a drag commits; Escape during one does not; Revert last.
await open('drag-lifecycle');
cb = await bar('Band session');
if (cb) { await page.mouse.move(cb.left + 20, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 140, cb.y, { steps: 10 }); await page.mouse.up(); }
await settle();
const dl1 = await tick(1);
cb = await bar('Rough cut');
if (cb) { await page.mouse.move(cb.left + 20, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 90, cb.y, { steps: 8 }); await page.keyboard.press('Escape'); await page.mouse.up(); }
await settle();
const dl2 = await tick(2);
await page.click('[data-control="revert-last"]').catch(() => {});
await settle();
check(dl1 && dl2 && await tick(3) && /Revert\(\)/.test(await logText()), `Callbacks (drag-lifecycle): a drag, an Escaped drag and Revert last tick all three (${(await logText()).split('\n')[0]})`);
// Callbacks (selection-range): a click and a Ctrl+click, a scroll, a click on empty space.
await open('selection-range');
cb = await bar('Podcast record');
if (cb) await page.mouse.click(cb.left + 20, cb.y);
cb = await bar('Band session');
if (cb) { await page.keyboard.down('Control'); await page.mouse.click(cb.left + 20, cb.y); await page.keyboard.up('Control'); }
const sr1 = await tick(1);
await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += 300; });
await page.waitForTimeout(400);
const sr2 = await tick(2);
spot = await spotAt(40);
if (spot) await page.mouse.click(spot.x, spot.y);
check(sr1 && sr2 && await tick(3), `Callbacks (selection-range): selecting two, scrolling and clicking empty space tick all three (${(await logText()).split('\n')[0]})`);
// Callbacks (resources): Add resource, Remove its row (a bar selected), Undo.
await open('resources');
await page.click('[data-control="add-resource"]').catch(() => {});
const rs1 = await tick(1);
cb = await bar('Rough cut');
if (cb) await page.mouse.click(cb.left + 20, cb.y);
await page.click('[data-control="remove-its-row"]').catch(() => {});
await settle();
const rs2 = await tick(2) && !(await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-row-name')].some((e) => e.textContent === 'Edit suite')));
await page.click('[data-control="undo"]').catch(() => {});
await settle();
const rs3 = await tick(3) && await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-row-name')].some((e) => e.textContent === 'Edit suite'));
check(rs1 && rs2 && rs3, `Callbacks (resources): Add resource, Remove its row (the row goes, its events move) and Undo (it comes back) tick all three`);

// Limits (edit-flags): Audit selected shows its lock; Mixdown dragged along its row; Booked slot's end dragged longer.
await open('edit-flags');
cb = await bar('Audit');
if (cb) { await page.mouse.move(cb.left + 20, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 120, cb.y + 30, { steps: 8 }); await page.mouse.up(); }
await settle();
const lockShown = await page.evaluate(() => { const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((e) => e.getAttribute('aria-label') === 'Audit'); return !!b && b.classList.contains('locked') && b.classList.contains('selected') && getComputedStyle(b, '::after').display === 'block' && getComputedStyle(b).cursor === 'not-allowed'; });
const ef1 = await tick(1);
cb = await bar('Mixdown');
if (cb) { await page.mouse.move(cb.left + 20, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 130, cb.y + 40, { steps: 10 }); await page.mouse.up(); }
await settle();
const ef2 = await tick(2);
cb = await bar('Booked slot');
const startHandle = await page.evaluate(() => { const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((e) => e.getAttribute('aria-label') === 'Booked slot'); return b ? getComputedStyle(b, '::before').display : 'none'; });
if (cb) { await page.mouse.move(cb.right - 3, cb.y); await page.mouse.down(); await page.mouse.move(cb.right + 60, cb.y, { steps: 8 }); await page.mouse.up(); }
await settle();
check(lockShown && ef1 && ef2 && startHandle === 'none' && await tick(3), `Limits (edit-flags): Audit shows a lock and does not move, Mixdown moves along its row, Booked slot has no start handle and its end resizes (lock ${lockShown}, start handle ${startHandle})`);
// Limits (no-overlap): Demo dropped onto Live show is refused; beside it is fine; with overlap allowed, onto it.
await open('no-overlap');
const dropOn = async (name, target, dx = 0) => {
  const d = await bar(name);
  const t = await bar(target);
  if (!d || !t) return false;
  await page.mouse.move(d.left + 15, d.y); await page.mouse.down();
  await page.mouse.move(t.left + 15 + dx, t.y, { steps: 12 }); await page.mouse.up();
  await settle();
  return true;
};
await dropOn('Demo', 'Live show');
const no1 = await tick(1);
const shook = /would overlap/.test(await page.evaluate(() => document.querySelector('#g-notes')?.textContent ?? ''));
const lb = await bar('Live show');
await dropOn('Demo', 'Live show', lb ? lb.right - lb.left + 40 : 300);
const no2 = await tick(2);
await page.click('[data-control="live-show-may-overlap"]').catch(() => {});
await settle();
await dropOn('Demo', 'Live show');
check(no1 && shook && no2 && await tick(3), `Limits (no-overlap): a drop onto Live show is refused with the reason, beside it is fine, allowed it overlaps`);
// Limits (constrain-to): the area tinted while Fitting is dragged; inside moves, outside refused; Lift the limit.
await open('constrain-to');
cb = await bar('Fitting');
let tinted = false;
if (cb) {
  await page.mouse.move(cb.left + 15, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 75, cb.y, { steps: 8 });
  tinted = await page.evaluate(() => { const a = document.querySelector('[data-demo-box] .tl-area'); return !!a && !!a.querySelector('.tl-area-in')?.getAttribute('d')?.includes('M'); });
  await page.mouse.up();
}
await settle();
const ct1 = await tick(1) && !(await page.$('[data-demo-box] .tl-area'));
cb = await bar('Fitting');
const shop = await page.evaluate(() => { const r = [...document.querySelectorAll('[data-demo-box] .tl-row')][2]?.getBoundingClientRect(); return r ? r.top + r.height / 2 : null; });
if (cb && shop) { await page.mouse.move(cb.left + 15, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 15, shop, { steps: 10 }); await page.mouse.up(); }
await settle();
const ct2 = await tick(2);
await page.click('[data-control="lift-the-limit"]').catch(() => {});
check(tinted && ct1 && ct2 && await tick(3), `Limits (constrain-to): the area is tinted while Fitting is dragged (${tinted}), a move inside lands, one onto Workshop is refused, Lift the limit`);
// 0.7.0 polish: the compact grid's six columns scroll sideways (Shift+wheel); range names sit in the header with no groups;
// an Escape the page has handled is not the timeline's.
await open('compact-grid');
await page.click('[data-control="narrow-360-px"]').catch(() => {});
await settle();
await page.click('[data-demo-box] .tl-grid-toggle').catch(() => {});
await settle();
const cgCell = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .tl-labels .tl-row-label .tl-cell.c1')?.getBoundingClientRect(); return r ? { x: r.left + r.width / 2, y: r.top + r.height / 2 } : null; });
if (cgCell) { await page.mouse.move(cgCell.x, cgCell.y); await page.keyboard.down('Shift'); await page.mouse.wheel(0, 120); await page.keyboard.up('Shift'); }
await page.waitForTimeout(300);
const cgWide = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport'); return { wide: v.classList.contains('tl-grid-wide'), x: parseFloat(v.style.getPropertyValue('--tl-grid-x')) || 0 }; });
check(cgWide.wide && cgWide.x > 0 && await tick(3), `Touch (compact-grid): open with six columns the grid scrolls sideways (Shift+wheel: ${cgWide.x} px) and ticks its step`);
await open('time-ranges');
const inHead = await page.evaluate(() => {
  const head = document.querySelector('[data-demo-box] .tl-header').getBoundingClientRect();
  const labels = [...document.querySelectorAll('[data-demo-box] .tl-range-label')];
  return { n: labels.length, inside: labels.filter((l) => l.classList.contains('in-head') && l.querySelector('span').getBoundingClientRect().bottom <= head.bottom + 0.5).length };
});
check(inHead.n > 0 && inHead.inside === inHead.n, `time-ranges: with no groups every range name sits inside the header (${inHead.inside} of ${inHead.n}), not over the first row's bars`);
cb = await bar('Batch 41');
if (cb) await page.mouse.click(cb.x, cb.y);
await settle();
await page.evaluate(() => { window.__escTaken = (e) => { if (e.key === 'Escape') e.preventDefault(); }; document.addEventListener('keydown', window.__escTaken); });
await page.keyboard.press('Escape');
await settle();
const keptSelection = await page.evaluate(() => !!document.querySelector('[data-demo-box] .bar.selected'));
await page.evaluate(() => document.removeEventListener('keydown', window.__escTaken));
await page.keyboard.press('Escape');
await settle();
const escCleared = await page.evaluate(() => !document.querySelector('[data-demo-box] .bar.selected'));
check(!!cb && keptSelection && escCleared, `Escape that the page handled (defaultPrevented) leaves the selection; a plain Escape clears it (${keptSelection}, ${escCleared})`);
// Limits (valid-range): scrolled far right it stops at the hatch; Today is refused; Open the end lets it scroll on.
await open('valid-range');
const vrBefore = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport'); return { left: v.scrollLeft, valid: v.querySelector('.tl-body').dataset.valid }; });
await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft = 1e9; });
await page.waitForTimeout(400);
const vrEnd = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport'); const grid = parseFloat(v.style.getPropertyValue('--tl-grid-width')) || 0; return { left: v.scrollLeft, max: v.scrollWidth - v.clientWidth, hi: Number(v.querySelector('.tl-body').dataset.valid.split(',')[1]) - (v.clientWidth - grid), hatch: getComputedStyle(v.querySelector('.tl-out-of-range')).display !== 'none' }; });
const vr1 = await tick(1);
await page.click('[data-control="today"]').catch(() => {});
const vr2 = await tick(2);
await page.click('[data-control="open-the-end"]').catch(() => {});
await settle();
const vrOpen = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-body').dataset.valid);
check(vr1 && vr2 && Math.abs(vrEnd.left - vrEnd.hi) <= 2 && vrEnd.left < vrEnd.max && vrEnd.hatch && vrBefore.left > 0 && await tick(3) && vrOpen !== vrBefore.valid,
  `Limits (valid-range): the scroll starts at the range (${vrBefore.left}) and stops at its end (${vrEnd.left.toFixed(0)} of ${vrEnd.max}), the hatch shows, Today is refused, Open the end ticks all three`);
// Limits (hidden-days): the seam mark of Weekend delivery clicked; Wrap-up dragged a day on lands on Monday; the toggle off.
await open('hidden-days');
cb = await bar('Weekend delivery');
const seam = await page.evaluate(() => { const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((e) => e.getAttribute('aria-label') === 'Weekend delivery'); return !!b && b.classList.contains('seam') && b.getBoundingClientRect().width <= 16; });
if (cb) await page.mouse.click(cb.x, cb.y);
const hd1 = await tick(1);
cb = await bar('Wrap-up');
if (cb) { await page.mouse.move(cb.left + 15, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 15 + 150, cb.y, { steps: 12 }); await page.mouse.up(); }
await settle();
const hd2 = await tick(2);
const weekendTicks = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-tick')].filter((t) => /^(Sat|Sun)/.test(t.textContent.trim())).length);
await page.click('[data-control="hide-the-weekend"]').catch(() => {});
await settle();
const weekendBack = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-tick')].filter((t) => /^(Sat|Sun)/.test(t.textContent.trim())).length);
check(seam && hd1 && hd2 && weekendTicks === 0 && weekendBack > 0 && await tick(3), `Limits (hidden-days): Weekend delivery is a seam mark (${seam}) and clicks, Wrap-up lands on Monday, no Saturday tick until the toggle (${weekendTicks} → ${weekendBack})`);
// Limits (visible-hours): Hours; Late call dragged past 18:00 lands the next morning; 06–22.
await open('visible-hours');
await page.click('[data-control="hours"]').catch(() => {});
await settle();
const vh1 = await tick(1);
const nightTicks = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-tick')].filter((t) => /^(0[0-7]|1[89]|2\d)$/.test(t.textContent.trim())).length);
await page.evaluate(() => {
  const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((e) => e.getAttribute('aria-label') === 'Late call');
  const v = b?.closest('.tl-viewport');
  if (v) v.scrollLeft += b.getBoundingClientRect().left - v.querySelector('.tl-labels').getBoundingClientRect().right - 60;
});
await page.waitForTimeout(300);
cb = await bar('Late call');
if (cb) { await page.mouse.move(cb.left + 10, cb.y); await page.mouse.down(); await page.mouse.move(cb.left + 10 + 300, cb.y, { steps: 14 }); await page.mouse.up(); }
await settle();
const vh2 = await tick(2);
await page.click('[data-control="visible-hours"] [data-option="06–22"]').catch(() => {});
check(vh1 && nightTicks === 0 && vh2 && await tick(3), `Limits (visible-hours): Hours shows no folded hour (${nightTicks}), Late call lands the next morning, 06–22 ticks all three`);

// ---- 0.7.0 part 2: sources ------------------------------------------------------------------------------
const scrollBy = async (dx, wait = 400) => { await page.evaluate((dx) => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += dx; }, dx); await page.waitForTimeout(wait); };
const firstBar = (prefix = '') => page.evaluate((prefix) => {
  const v = document.querySelector('[data-demo-box] .tl-viewport');
  const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
  const right = v.getBoundingClientRect().right - 40;
  const b = [...document.querySelectorAll('[data-demo-box] .bar')].find((b) => { const r = b.getBoundingClientRect(); return (b.getAttribute('aria-label') ?? '').startsWith(prefix) && r.left > grid + 10 && r.right < right && r.width > (prefix ? 6 : 24); });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { name: b.getAttribute('aria-label'), x: r.left + r.width / 2, y: r.top + r.height / 2, left: r.left, right: r.right };
}, prefix);
const dragBy = async (b, dx, dy) => { await page.mouse.move(b.left + 12, b.y); await page.mouse.down(); await page.mouse.move(b.left + 12 + dx, b.y + dy, { steps: 10 }); await page.mouse.up(); await settle(); };
// Sources (function-source): a scroll asks only for the new days; a loaded job dragged to another crew; Refetch.
await open('function-source');
await scrollBy(1500, 600);
const fs1 = await tick(1);
let sb = await firstBar();
if (sb) await dragBy(sb, 40, 64);
const fs2 = await tick(2);
await page.click('[data-control="refetch"]').catch(() => {});
check(fs1 && fs2 && await tick(3), `Sources (function-source): a scroll asks for the new days, a loaded job moves to another crew, Refetch (${await page.evaluate(() => document.querySelector('#g-notes')?.textContent.split(' · ')[0])})`);
// Sources (lazy-loading): scrolled on, the header shimmers and the jobs arrive; at 1,200 ms again; far on, the first weeks go.
await open('lazy-loading');
await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += 2500; });
await page.waitForTimeout(150);
const shimmer = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-loading-band').length);
await page.waitForTimeout(800);
const ll1 = await tick(1);
await page.fill('[data-control="delay"] input', '1200').catch(() => {});
await scrollBy(2500, 1800);
const ll2 = await tick(2);
await page.fill('[data-control="delay"] input', '0').catch(() => {});
let heldMax = 0;
for (let i = 0; i < 30 && !(await done(3)); i++) {
  await scrollBy(2500, 250);
  heldMax = Math.max(heldMax, await page.evaluate(() => Number((document.querySelector('#g-notes')?.textContent.match(/([\d,]+) events held/)?.[1] ?? '0').replace(/,/g, ''))));
}
// 0.9.1: back at the start, the far weeks are dropped in turn and the end flag comes back with them (it stayed at the
// farthest point before).
const flagX = () => page.evaluate(() => Number((document.querySelector('[data-demo-box] .tl-flag.end')?.style.transform.match(/translateX\((-?[\d.]+)px/) ?? [])[1] ?? NaN));
// On far enough that the first weeks were let go whatever the step above needed (a return to the start must load them again).
for (let i = 0; i < 12; i++) await scrollBy(2500, 250);
const llFar = await flagX();
let llBack = llFar;
for (let i = 0; i < 40 && !(llBack < llFar); i++) {
  await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft = 0; });
  await page.waitForTimeout(150);
  llBack = await flagX();
}
check(shimmer > 0 && ll1 && ll2 && await tick(3) && heldMax <= 160 && llBack < llFar,
  `Sources (lazy-loading): the header shimmers (${shimmer} bands), a slow load lands, far on the first weeks are dropped and at most ${heldMax} of 160 are held; back at the start the far weeks go and the end flag comes back (${llFar} to ${llBack} px)`);
// Sources (load-retry): the server goes down after its first answer; a scroll fails; server on and Retry; a scroll loads.
await open('load-retry');
await scrollBy(2500, 600);
const lr1 = await tick(1);
const failNote = await page.evaluate(() => document.querySelector('#g-notes')?.textContent ?? '');
await page.click('[data-control="server-down"]').catch(() => {});
await page.click('[data-control="retry"]').catch(() => {});
await page.waitForTimeout(400);
const lr2 = await tick(2);
await scrollBy(2500, 600);
check(lr1 && /Could not load/.test(failNote) && lr2 && await tick(3), `Sources (load-retry): a scroll fails (“${failNote.slice(0, 60)}”), server on and Retry load it, a scroll loads at once`);
// Sources (several-sources): Deliveries off, on again, a delivery clicked.
await open('several-sources');
const before = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].filter((b) => (b.getAttribute('aria-label') ?? '').startsWith('Delivery')).length);
await page.click('[data-control="deliveries"]').catch(() => {});
await settle();
const offCount = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].filter((b) => (b.getAttribute('aria-label') ?? '').startsWith('Delivery')).length);
const ss1 = await tick(1);
await page.click('[data-control="deliveries"]').catch(() => {});
await page.waitForTimeout(500);
const ss2 = await tick(2);
sb = await firstBar('Delivery');
if (sb) await page.mouse.click(sb.x, sb.y);
check(before > 0 && offCount === 0 && ss1 && ss2 && !!sb && await tick(3), `Sources (several-sources): Deliveries off (${before} → ${offCount}), on again, a delivery selected`);
// Sources (load-edit-save): a job moved, a new event drawn, Save.
await open('load-edit-save');
sb = await firstBar();
if (sb) await dragBy(sb, 60, 0);
const le1 = await tick(1);
spot = await spotAt(110);
if (spot) { await page.mouse.move(spot.x, spot.y); await page.mouse.down(); await page.mouse.move(spot.x + 90, spot.y, { steps: 8 }); await page.mouse.up(); await settle(); }
const le2 = await tick(2);
await page.click('[data-control="save"]').catch(() => {});
await settle();
const saved = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? document.querySelector('#g-notes')?.textContent ?? '');
check(le1 && le2 && await tick(3), `Sources (load-edit-save): a job moved, an event drawn, Save ticks all three (${saved.split('\n')[0].slice(0, 80)})`);

// ---- 0.7.0 part 2: drag in --------------------------------------------------------------------------------------
const itemAt = (label) => page.evaluate((label) => {
  const e = [...document.querySelectorAll('.g-items [data-drag-key]')].find((e) => e.dataset.dragLabel === label);
  if (!e) return null;
  e.scrollIntoView({ block: 'nearest' });
  const r = e.getBoundingClientRect();
  return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
}, label);
const rowAt = (box, name, frac = 0.3) => page.evaluate(([box, name, frac]) => {
  const l = [...document.querySelectorAll(`[${box}] .tl-row-name`)].find((e) => e.textContent === name);
  const v = document.querySelector(`[${box}] .tl-viewport`);
  if (!l || !v) return null;
  const g = v.querySelector('.tl-labels').getBoundingClientRect().right, r = v.getBoundingClientRect(), lr = l.getBoundingClientRect();
  return { x: g + (r.right - g) * frac, y: lr.top + lr.height / 2 };
}, [box, name, frac]);
const carryTo = async (from, to, look) => {
  if (!from || !to) return null;
  await page.mouse.move(from.x, from.y); await page.mouse.down();
  await page.mouse.move(to.x, to.y, { steps: 14 });
  await page.waitForTimeout(80);
  const seen = look ? await page.evaluate(look) : null;
  await page.mouse.up();
  await settle();
  return seen;
};
const preview = () => ({ row: !!document.querySelector('[data-demo-box] .tl-drop-row'), bar: document.querySelector('[data-demo-box] .tl-drop-bar')?.textContent ?? '', refused: !!document.querySelector('[data-demo-box] .tl-drop-row.refused') });
// Drag in (drag-from-list): a job dropped on a crew (row tinted, bar drawn), another on another day, Undo; the keyboard route.
await open('drag-from-list');
const dl1Seen = await carryTo(await itemAt('Paint hall'), await rowAt('data-demo-box', 'South crew', 0.3), preview);
const dg1 = await tick(1);
await carryTo(await itemAt('Survey loft'), await rowAt('data-demo-box', 'North crew', 0.7));
const dg2 = await tick(2);
await page.click('[data-control="undo"]').catch(() => {});
const dg3 = await tick(3);
const before2 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar').length);
await page.focus('.g-items [data-drag-key="job-3"]').catch(() => {});
await page.keyboard.press('Enter');
await page.keyboard.press('ArrowDown');
await page.keyboard.press('ArrowRight');
await page.waitForTimeout(150);
const said = await page.evaluate(() => document.querySelector('.tl-live')?.textContent ?? '');
await page.keyboard.press('Enter');
await settle();
const after2 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar').length);
check(dl1Seen?.row && /Paint hall/.test(dl1Seen?.bar ?? '') && dg1 && dg2 && dg3 && after2 === before2 + 1 && /Strip wallpaper: South crew/.test(said),
  `Drag in (drag-from-list): a job carried over a crew tints the row and draws the bar (${JSON.stringify(dl1Seen)}), two drops and Undo tick all three, Enter-arrows-Enter places one (“${said}”)`);
// Drag in (accept-drop): Fit kitchen refused over North crew, dropped on Fitters, any job refused on a Saturday.
await open('accept-drop');
const refusedSeen = await carryTo(await itemAt('Fit kitchen'), await rowAt('data-demo-box', 'North crew', 0.3), preview);
const ad1 = await tick(1);
await carryTo(await itemAt('Fit kitchen'), await rowAt('data-demo-box', 'Fitters', 0.3));
const ad2 = await tick(2);
const satSpot = await page.evaluate(() => {
  const t = [...document.querySelectorAll('[data-demo-box] .tl-tick')].find((t) => /^Sat/.test(t.textContent.trim()));
  const l = [...document.querySelectorAll('[data-demo-box] .tl-row-name')].find((e) => e.textContent === 'South crew');
  if (!t || !l) return null;
  const r = t.getBoundingClientRect(), lr = l.getBoundingClientRect();
  return { x: r.left + Math.min(30, r.width / 2) + 10, y: lr.top + lr.height / 2 };
});
await carryTo(await itemAt('Paint hall'), satSpot);
check(refusedSeen?.refused && ad1 && ad2 && !!satSpot && await tick(3), `Drag in (accept-drop): Fit kitchen over North crew is drawn refused, on Fitters it lands, a Saturday refuses any job`);
// Drag in (two-timelines): a booking out of Requests into Plan; Undo in Requests; one from Plan back up.
await open('two-timelines');
await page.waitForSelector('[data-demo-box2] .bar', { timeout: 10000 }).catch(() => {});
const firstOf = (box) => page.evaluate((box) => { const e = document.querySelector(`[${box}] .bar`); if (!e) return null; const r = e.getBoundingClientRect(); return { x: r.left + Math.min(r.width / 2, 40), y: r.top + r.height / 2 }; }, box);
const planBefore = await page.evaluate(() => document.querySelectorAll('[data-demo-box2] .bar').length);
await carryTo(await firstOf('data-demo-box'), await rowAt('data-demo-box2', 'South crew', 0.5));
const planAfter = await page.evaluate(() => document.querySelectorAll('[data-demo-box2] .bar').length);
const tt1 = await tick(1);
await page.click('[data-control="undo-in-requests"]').catch(() => {});
const tt2 = await tick(2);
await carryTo(await firstOf('data-demo-box2'), await rowAt('data-demo-box', 'Asked for', 0.6));
check(tt1 && planAfter === planBefore + 1 && tt2 && await tick(3), `Drag in (two-timelines): a booking dragged out of Requests lands in Plan (${planBefore} → ${planAfter} bars), Undo in Requests, one dragged back up tick all three`);

check(errors.length === 0, `the played steps raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- 0.7.0 part 2: iCalendar ------------------------------------------------------------------------------------
// A calendar of one event a few days on, as a calendar app writes it (TZID with its VTIMEZONE), for the file pickers.
const ownCalendar = (() => {
  const d = new Date(Date.now() + 3 * 864e5);
  while (d.getDay() === 0 || d.getDay() === 6) d.setDate(d.getDate() + 1);
  const ymd = `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}`;
  return ['BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//Bench//EN', 'BEGIN:VTIMEZONE', 'TZID:Europe/Berlin', 'BEGIN:STANDARD', 'DTSTART:19701025T030000',
    'TZOFFSETFROM:+0200', 'TZOFFSETTO:+0100', 'RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU', 'END:STANDARD', 'BEGIN:DAYLIGHT', 'DTSTART:19700329T020000',
    'TZOFFSETFROM:+0100', 'TZOFFSETTO:+0200', 'RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU', 'END:DAYLIGHT', 'END:VTIMEZONE', 'BEGIN:VEVENT', 'UID:bench-1@example',
    `DTSTART;TZID=Europe/Berlin:${ymd}T100000`, `DTEND;TZID=Europe/Berlin:${ymd}T120000`, 'SUMMARY:Bench visit', 'LOCATION:Bay 1', 'END:VEVENT', 'END:VCALENDAR', ''].join('\r\n');
})();
// Import a calendar file (import-ics): the sample (four events, two warnings), the stand-up dragged, a file of one's own picked.
await open('import-ics');
await page.click('[data-control="import-the-sample"]').catch(() => {});
await settle();
const importLog = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
const ii1 = await tick(1);
const standup = await firstBar('Weekly stand-up');
if (standup) await dragBy(standup, 48, 0);
const ii2 = await tick(2);
const [icsChooser] = await Promise.all([page.waitForEvent('filechooser', { timeout: 5000 }).catch(() => null), page.click('[data-control="pick-a-ics-file"]').catch(() => {})]);
if (icsChooser) await icsChooser.setFiles({ name: 'mine.ics', mimeType: 'text/calendar', buffer: Buffer.from(ownCalendar) });
await settle();
const ownLog = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
check(/Imported 4 events from the sample, with 2 warnings/.test(importLog) && /repeats/.test(importLog) && /no DTSTART/.test(importLog) && ii1 && ii2 && await tick(3) && /Imported 1 event from “mine.ics”\.$/.test(ownLog.trim()),
  `Import and export (import-ics): the sample lands with its two warnings, the stand-up is dragged, a picked file with a TZID imports cleanly (“${ownLog.split('\n')[0]}”)`);
// Export to a calendar file (export-ics): a job dragged changes the preview, X- property drops LOCATION, Download saves the file.
await open('export-ics');
const icsBefore = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
const job = await firstBar('Survey loft');
if (job) await dragBy(job, 200, 0);
const ie1 = await tick(1);
const icsAfter = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
await page.click('[data-control="resource-as"] [data-option="X- property"]').catch(() => {});
await settle();
const icsProperty = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
const ie2 = await tick(2);
const [icsDownload] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), page.click('[data-control="download-ics"]').catch(() => {})]);
const icsFile = icsDownload ? await new Promise((done) => icsDownload.createReadStream().then((st) => { const parts = []; st.on('data', (c) => parts.push(c)); st.on('end', () => done(Buffer.concat(parts).toString('utf8'))); })) : '';
check(icsBefore.includes('BEGIN:VEVENT') && icsAfter !== icsBefore && ie1 && !icsProperty.includes('LOCATION:') && icsProperty.includes('X-NWS-RESOURCE:') && ie2
  && icsDownload?.suggestedFilename() === 'crew-plan.ics' && icsFile.startsWith('BEGIN:VCALENDAR\r\n') && icsFile.split('\r\n').every((l) => Buffer.byteLength(l) <= 75) && await tick(3),
  `Import and export (export-ics): a dragged job changes the preview, X- property drops LOCATION, Download saves ${icsDownload?.suggestedFilename()} (${icsFile.length} characters, lines of 75 octets at most)`);

// ---- 0.7.0 part 2: export ---------------------------------------------------------------------------------------
const readDownload = (d) => d ? new Promise((done) => d.createReadStream().then((st) => { const parts = []; st.on('data', (c) => parts.push(c)); st.on('end', () => done(Buffer.concat(parts))); })) : Promise.resolve(Buffer.alloc(0));
// Export to CSV (export-csv): Rows as shown, a job dragged changes its line, Download saves a CSV with a byte order mark.
await open('export-csv');
const csvEvents = await logText();
await page.click('[data-control="what"] [data-option="Rows as shown"]').catch(() => {});
await settle();
const csvRows = await logText();
const ec1 = await tick(1);
await page.click('[data-control="what"] [data-option="Events"]').catch(() => {});
await settle();
const csvJob = await firstBar('Survey');
if (csvJob) await dragBy(csvJob, 160, 0);
const ec2 = await tick(2);
const csvMoved = await logText();
const [csvDownload] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), page.click('[data-control="download-csv"]').catch(() => {})]);
const csvFile = await readDownload(csvDownload);
check(csvEvents.startsWith('(byte order mark)Resource,Event,Start,End,Work (h),Done (%),Id') && /"Plaster, flat 4 ""B"""/.test(csvEvents) && csvRows.startsWith('(byte order mark)Crew,Role,Load') && ec1
  && csvMoved !== csvEvents && ec2 && csvDownload?.suggestedFilename() === 'jobs.csv' && csvFile[0] === 0xef && csvFile[1] === 0xbb && csvFile[2] === 0xbf
  && csvFile.toString('utf8').includes('\r\nCrew 01,') && await tick(3),
  `Import and export (export-csv): events with a quoted name, Rows as shown, a dragged job's line changes, Download saves ${csvDownload?.suggestedFilename()} (${csvFile.length} bytes, BOM, CRLF)`);
// Export to an image (export-png): the preview is drawn from the model, again after a drag; 1x; Download saves the PNGs.
await open('export-png');
await page.waitForSelector('#demo-preview img', { timeout: 10000 }).catch(() => {});
const pngFirst = await page.evaluate(() => [...document.querySelectorAll('#demo-preview img')].map((i) => i.src.length).join());
const pngJob = await firstBar('Survey');
if (pngJob) await dragBy(pngJob, 160, 0);
await page.waitForTimeout(400);
const pngAfter = await page.evaluate(() => [...document.querySelectorAll('#demo-preview img')].map((i) => i.src.length).join());
const ep1 = await tick(1);
await page.click('[data-control="scale"] [data-option="1x"]').catch(() => {});
await page.waitForTimeout(400);
const ep2 = await tick(2);
const pngShape = await page.evaluate(() => { const i = document.querySelector('#demo-preview img'); return i ? { w: i.naturalWidth, h: i.naturalHeight, n: document.querySelectorAll('#demo-preview img').length } : null; });
const pngDownloads = [];
const onPng = (d) => pngDownloads.push(d);
page.on('download', onPng);
await page.click('[data-control="download-png"]').catch(() => {});
await page.waitForTimeout(1500);
page.off('download', onPng);
const pngBytes = pngDownloads.length ? await readDownload(pngDownloads[0]) : Buffer.alloc(0);
if (shots && pngBytes.length) await writeFile(join(shots, 'exported-crew-plan.png'), pngBytes);
check(pngFirst.length > 0 && pngAfter !== pngFirst && ep1 && ep2 && pngShape?.h > 100 && pngDownloads.length === pngShape?.n && /^crew-plan(-1)?\.png$/.test(pngDownloads[0]?.suggestedFilename() ?? '')
  && pngBytes.subarray(1, 4).toString() === 'PNG' && await tick(3),
  `Import and export (export-png): the preview is drawn again after a drag, 1x (${pngShape?.w} × ${pngShape?.h} in ${pngShape?.n} tile${pngShape?.n === 1 ? "" : "s"}), Download saves ${pngDownloads.map((d) => d.suggestedFilename()).join(', ')} (${pngBytes.length} bytes)`);
// Print and PDF (print-pdf): Pages wide 2 previews two pages each with the names and header; Portrait; Print fills the print root.
await open('print-pdf');
await page.evaluate(() => { window.print = () => { window.__printed = (window.__printed ?? 0) + 1; }; });
await page.waitForSelector('#demo-preview .tl-print-page', { timeout: 10000 }).catch(() => {});
const printOne = await page.evaluate(() => document.querySelectorAll('#demo-preview .tl-print-page').length);
await page.click('[data-control="pages-wide"] [data-option="2"]').catch(() => {});
await settle();
const printTwo = await page.evaluate(() => [...document.querySelectorAll('#demo-preview .tl-print-page')].map((p) => p.querySelector('.tl-print-foot')?.textContent ?? ''));
const pp1 = await tick(1);
await page.click('[data-control="orientation"] [data-option="Portrait"]').catch(() => {});
await settle();
const pp2 = await tick(2);
const printLog = await logText();
await page.click('[data-control="print-or-save-as-pdf"]').catch(() => {});
await page.waitForTimeout(300);
const printed = await page.evaluate(() => ({ calls: window.__printed ?? 0, pages: document.querySelectorAll('body > .tl-print-root .tl-print-page').length, style: document.getElementById('tl-print-style')?.textContent.includes('@media print') }));
if (shots) {
  await page.emulateMedia({ media: 'print' });
  await page.pdf({ path: join(shots, 'print-layout.pdf'), preferCSSPageSize: true, printBackground: true });
  await page.emulateMedia({ media: 'screen' });
}
check(printOne === 1 && printTwo.length === 2 && printTwo[1] === 'Page 2 of 2' && pp1 && pp2 && /portrait/.test(printLog) && printed.calls === 1 && printed.pages >= 2 && printed.style && await tick(3),
  `Import and export (print-pdf): 1 page, then 2 wide (${printTwo.join(', ')}), Portrait (“${printLog.split(';')[0]}”), Print lays ${printed.pages} pages out and opens the dialog`);

// 0.9.1: right to left out of the timeline: the minimap's word, the PNG and the print pages in Arabic. The picture is
// mirrored (the names column, blank in the header row, on the right; the time header on the left), its alternative text
// and the page words are Arabic, read from the model as it is the moment SetLocale returns (no wait for the page).
await page.click('[data-control="language"] [data-option="العربية"]').catch(() => {});
await settle();
const printAr = await page.evaluate(() => { const p = document.querySelector('#demo-preview .tl-print-page'); return { dir: p?.dir, foot: p?.querySelector('.tl-print-foot')?.textContent ?? '', title: p?.querySelector('.tl-print-title')?.getBoundingClientRect(), strong: p?.querySelector('.tl-print-title strong')?.getBoundingClientRect() }; });
await open('export-png');
await page.click('[data-control="range"] [data-option="On screen"]').catch(() => {});
await page.click('[data-control="scale"] [data-option="1x"]').catch(() => {});
await page.click('[data-control="language"] [data-option="العربية"]').catch(() => {});
await page.waitForTimeout(400);
const pngAr = await page.evaluate(async () => {
  const img = document.querySelector('#demo-preview img');
  if (!img) return null;
  await img.decode();
  const c = document.createElement('canvas');
  c.width = img.naturalWidth; c.height = img.naturalHeight;
  const ctx = c.getContext('2d');
  ctx.drawImage(img, 0, 0);
  // Pixels (text, tick lines) unlike the band's own background in the header's first and last 100 pixels, in either theme.
  const ink = (x) => { const d = ctx.getImageData(x, 4, 100, 36).data; let n = 0; for (let i = 0; i < d.length; i += 4) if (Math.abs(d[i] - d[0]) + Math.abs(d[i + 1] - d[1]) + Math.abs(d[i + 2] - d[2]) > 90) n++; return n; };
  return { alt: img.alt, n: document.querySelectorAll('#demo-preview img').length, left: ink(0), right: ink(c.width - 100) };
});
await open('minimap');
await page.click('[data-control="language"] [data-option="العربية"]').catch(() => {});
await settle();
const mmAr = await page.evaluate(() => {
  const corner = [...document.querySelectorAll('[data-demo-box] .tl-minimap-row .tl-foot-corner')][0];
  if (!corner) return null;
  const range = document.createRange(); range.selectNodeContents(corner);
  const t = range.getBoundingClientRect(), b = corner.getBoundingClientRect(), box = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect();
  return { mid: Math.abs((t.top + t.bottom) / 2 - (b.top + b.bottom) / 2), toEdge: box.right - t.right, word: corner.textContent };
});
check(printAr.dir === 'rtl' && /^الصفحة/.test(printAr.foot) && printAr.strong && printAr.strong.right > printAr.title.right - 4
  && pngAr && pngAr.n === 1 && !/[A-Za-z]/.test(pngAr.alt) && pngAr.right === 0 && pngAr.left > 20
  && mmAr && mmAr.mid < 4 && mmAr.toEdge < 40,
  `0.9.1 right to left: print pages in Arabic (dir ${printAr.dir}, “${printAr.foot}”, the title on the right), the PNG mirrored (header ink ${pngAr?.left} left, ${pngAr?.right} right, alt “${pngAr?.alt}”), the minimap's “${mmAr?.word}” centred (${mmAr?.mid?.toFixed(1)} px off) by the right edge (${mmAr?.toEdge?.toFixed(0)} px)`);

// ---- in-app navigation: Next, the rail, Back ---------------------------------------------------------
// ---- 0.7.0 part 3: repeating ------------------------------------------------------------------------------------
const repLog = () => page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
const notesText = () => page.evaluate(() => document.querySelector('#g-notes')?.innerText ?? '');
const repeatBars = () => page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar.repeat').length);
const chooseIn = async (label) => {
  await page.waitForSelector('.g-popup .menu-item', { timeout: 3000 }).catch(() => {});
  for (const item of await page.$$('.g-popup .menu-item')) {
    if ((await item.textContent()).trim() === label) { await item.click(); await settle(); return true; }
  }
  return false;
};
// Weekly pattern (weekly-pattern): scrolled weeks ahead the walks go on and few are held; Tue and Thu moves them; a hover names the series.
await open('weekly-pattern');
const heldStart = await notesText();
const wpBars = await repeatBars();
for (let i = 0; i < 6; i++) { await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += 1200; }); await page.waitForTimeout(150); }
await settle(); await page.waitForTimeout(300);
const wp1 = await tick(1);
const wpFar = await repeatBars();
const heldFar = await notesText();
await page.click('[data-control="days"] [data-option="Tue and Thu"]').catch(() => {});
await settle();
const wp2 = await tick(2);
const walkDays = await page.evaluate(() => [...new Set([...document.querySelectorAll('[data-demo-box] .bar.repeat')].filter((b) => b.getAttribute('aria-label') === 'Site walk').map((b) => b.dataset.tip?.split('\n')[2]?.slice(0, 3)))]);
const walk = await firstBar('Site walk');
if (walk) { await page.mouse.move(walk.x, walk.y); await page.waitForTimeout(400); }
const card = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-fx')?.innerText ?? '');
check(wpBars > 0 && wp1 && wpFar > 0 && wp2 && walkDays.length > 0 && walkDays.every((d) => d === 'Tue' || d === 'Thu') && /Repeats: Site walk/.test(card) && await tick(3),
  `Repeating (weekly-pattern): ${wpBars} repeating bars at first and ${wpFar} weeks ahead (${heldStart.match(/\d+/)} → ${heldFar.match(/\d+/)} held), Tue and Thu moves every walk (${walkDays.join(', ')}), a hover card says “Repeats: Site walk”`);
// Rules and exclusions (rules-and-exclusions): Last Friday; a rule with a mistake still runs and warns; skip one, add one.
await open('rules-and-exclusions');
await page.click('[data-control="rule"] [data-option="Last Friday"]').catch(() => {});
await settle();
const reLog1 = await repLog();
const re1 = await tick(1);
await page.fill('[data-control="rrule"] input', 'FREQ=WEEKLY;BYDAY=MO,XX').catch(() => {});
await settle();
const reLog2 = await repLog();
const re2 = await tick(2);
await page.click('[data-control="skip-the-next-one"]').catch(() => {});
await page.click('[data-control="add-an-extra-day"]').catch(() => {});
await settle();
const reLog3 = await repLog();
check(/BYDAY=-1FR/.test(reLog1) && /Next: Fri/.test(reLog1) && re1 && /^FREQ=WEEKLY;BYDAY=MO\n! /.test(reLog2) && /XX/.test(reLog2) && re2 && /Skipped: Mon/.test(reLog3) && /Extra: /.test(reLog3) && await tick(3),
  `Repeating (rules-and-exclusions): Last Friday lists Fridays, BYDAY=MO,XX runs as Mondays and warns (“${reLog2.split('\n')[1]}”), a skipped and an extra day`);
// Edit one or all (edit-one-or-all): a drag asks; This one; a later one, This and following; Undo takes the choice back in one step.
await open('edit-one-or-all');
const su = await firstBar('Stand-up');
if (su) await dragBy(su, 60, 0);
const asked = !!(await page.$('.g-popup'));
const eo1c = await chooseIn('This one');
const eo1 = await tick(1);
const eoLog1 = await repLog();
const standups = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].filter((b) => b.getAttribute('aria-label') === 'Stand-up').map((b) => { const r = b.getBoundingClientRect(); return { left: r.left, right: r.right, x: r.left + r.width / 2, y: r.top + r.height / 2 }; }).sort((a, b) => a.left - b.left));
const later = standups.find((b) => b.left > (su?.right ?? 0) + 40 && b.right < 1200);
if (later) await dragBy(later, -40, 0);
const eo2c = await chooseIn('This and following');
const eo2 = await tick(2);
const eoLog2 = await repLog();
await page.click('[data-control="undo"]').catch(() => {});
await settle();
const eoLog3 = await repLog();
check(asked && eo1c && eo1 && /1 changed/.test(eoLog1) && !!later && eo2c && eo2 && /stand-up-\d{8}/.test(eoLog2) && eoLog3 === eoLog1 && await tick(3),
  `Repeating (edit-one-or-all): a dragged stand-up asks, This one keeps one change, This and following splits the series (${eoLog2.split('\n').length} series), Undo takes the split back in one step`);
// A calendar file with repeats (ics-repeats): the sample; a stand-up dragged gets a RECURRENCE-ID; Download.
await open('ics-repeats');
await page.click('[data-control="import-the-sample"]').catch(() => {});
await settle();
const icLog1 = await repLog();
const ic1 = await tick(1);
const icBars = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar.repeat')].map((b) => b.getAttribute('aria-label')));
const st = await firstBar('Crew stand-up');
if (st) await dragBy(st, 50, 0);
const ic2 = await tick(2);
const icLog2 = await repLog();
const [icDl] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), page.click('[data-control="download-ics"]').catch(() => {})]);
check(/RRULE:FREQ=WEEKLY;BYDAY=TU,TH/.test(icLog1) && /EXDATE:/.test(icLog1) && /RDATE:/.test(icLog1) && (icLog1.match(/RECURRENCE-ID/g) ?? []).length === 1 && ic1 && icBars.includes('Crew stand-up')
  && ic2 && (icLog2.match(/RECURRENCE-ID/g) ?? []).length === 2 && icDl?.suggestedFilename() === 'crew-repeats.ics' && await tick(3),
  `Repeating (ics-repeats): the sample imports as a series (RRULE, EXDATE, RDATE, one moved), a dragged stand-up adds a RECURRENCE-ID, Download saves ${icDl?.suggestedFilename()}`);
check(errors.length === 0, `the repeating demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);


errors = [];
// ---- 0.7.0 part 3: time zones -----------------------------------------------------------------------------------
const tickTexts = (sel = '.tl-tick:not(.major):not(.zone2)') => page.evaluate((sel) => [...document.querySelectorAll(`[data-demo-box] ${sel}`)].sort((a, b) => parseFloat(a.style.left) - parseFloat(b.style.left)).map((t) => t.textContent), sel);
// Display time zone (display-time-zone): New York relabels the header and the card, the bars stay put; a drag ticks.
await open('display-time-zone');
const dzNotes = await notesText();
const dzLog = await repLog();
const dzHead1 = (await tickTexts()).join(',');
const dzBar1 = await firstBar('Release notes');
await page.click('[data-control="show-in"] [data-option="New York"]').catch(() => {});
await settle();
const dz1 = await tick(1);
const dzHead2 = (await tickTexts()).join(',');
const dzBar2 = await firstBar('Release notes');
const dzZone = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-viewport')?.dataset.loc?.split('|')[0]);
if (dzBar2) { await page.mouse.move(dzBar2.x, dzBar2.y); await page.waitForTimeout(400); }
const dzCard = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-fx')?.innerText ?? '');
const dz2 = await tick(2);
const nyStart = dzLog.split('\n')[0].match(/= (\d\d:\d\d) New York/)?.[1];
if (dzBar2) await dragBy(dzBar2, 60, 0);
check(/TimeZoneInfo|Intl/.test(dzNotes) && dz1 && dzHead1 !== dzHead2 && !!dzBar1 && !!dzBar2 && Math.abs(dzBar1.left - dzBar2.left) < 1 && dzZone === 'America/New_York' && !!nyStart && dzCard.includes(nyStart) && dz2 && await tick(3),
  `Time and language (display-time-zone): New York relabels the header (${dzHead1.slice(0, 20)} → ${dzHead2.slice(0, 20)}), the bars stay put, the card says ${nyStart}; zone data from ${dzNotes.includes('Intl') ? 'Intl (the runtime has none)' : 'TimeZoneInfo'}`);
// Two zones in the header (two-zones): a third row; Tokyo relabels it; a drag; None takes it away.
await open('two-zones');
const tzRow1 = (await tickTexts('.tl-tick.zone2')).join(',');
const tzHead1 = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-head-row').getBoundingClientRect().height);
await page.click('[data-control="second-zone"] [data-option="Tokyo"]').catch(() => {});
await settle();
const tz1 = await tick(1);
const tzRow2 = (await tickTexts('.tl-tick.zone2')).join(',');
const tzBar = await firstBar('Release notes');
if (tzBar) await dragBy(tzBar, 50, 0);
const tz2 = await tick(2);
await page.click('[data-control="second-zone"] [data-option="None"]').catch(() => {});
await settle();
const tzRow3 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-tick.zone2').length);
const tzHead3 = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-head-row').getBoundingClientRect().height);
check(tzRow1.length > 0 && tzHead1 === 74 && tz1 && tzRow2 !== tzRow1 && tz2 && tzRow3 === 0 && tzHead3 === 52 && await tick(3),
  `Time and language (two-zones): a second zone's row (${tzRow1.slice(0, 18)}…, header ${tzHead1} px), Tokyo relabels it (${tzRow2.slice(0, 18)}…), None takes it away (${tzHead3} px)`);
// Daylight saving day (dst-day): scrolled on, the day of 23 h is marked and narrower; Night check dragged into the night
// of the change never starts in the missing hour; Sydney shows its day of 25 h.
await open('dst-day');
let dst = null;
for (let i = 0; i < 24 && !dst; i++) {
  await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += 250; });
  await page.waitForTimeout(200);
  dst = await page.evaluate(() => {
    const t = document.querySelector('[data-demo-box] .tl-tick.dst');
    const r = t?.getBoundingClientRect();
    return t && r.left > document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect().right + 20 && r.right < innerWidth - 40 ? { text: t.textContent, left: r.left, width: r.width, next: t.nextElementSibling?.getBoundingClientRect().width } : null;
  });
}
await settle();
const ds1 = await tick(1);
// The day ticks are the header's top row at this zoom (hours under them).
const dayW = await page.evaluate(() => Math.max(...[...document.querySelectorAll('[data-demo-box] .tl-tick.major:not(.dst)')].map((t) => t.getBoundingClientRect().width)));
const nc = await firstBar('Night check');
// Its start onto 02:30 of the day of the change (the clocks go from 02:00 to 03:00).
if (dst && nc) await dragBy(nc, dst.left + (dst.width / 23) * 2.5 - (nc.left + 0), 0);
const ds2 = await tick(2);
const dsLog = await repLog();
const ncLine = dsLog.split('\n').find((l) => l.startsWith('Night check')) ?? '';
await page.click('[data-control="zone"] [data-option="Sydney"]').catch(() => {});
await settle(); await page.waitForTimeout(600);
const ds3 = await tick(3);
const sydney = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-tick.dst')].map((t) => t.textContent).join(','));
check(!!dst && /23 h/.test(dst.text) && Math.abs(dst.width - (dayW * 23) / 24) < 2 && ds1 && ds2 && !!ncLine && !/: \w+ \d+ \w+ 02:/.test(ncLine) && ds3 && /25 h/.test(sydney),
  `Time and language (dst-day): ${dst?.text} drawn ${Math.round(dst?.width ?? 0)} px against ${Math.round(dayW)} for a day, Night check dragged into the change starts ${ncLine.split(': ')[1]?.split(' – ')[0]} (never 02:xx), Sydney shows ${sydney}`);
check(errors.length === 0, `the time zone demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

errors = [];
// ---- 0.7.0 part 3: languages ------------------------------------------------------------------------------------
// Languages (languages): Deutsch and 日本語 relabel the header, the corner and the card.
await open('languages');
await page.click('[data-control="language"] [data-option="Deutsch"]').catch(() => {});
await settle();
const lg1 = await tick(1);
const lgDe = { head: (await tickTexts()).join(','), corner: await page.evaluate(() => document.querySelector('[data-demo-box] .tl-corner')?.innerText ?? '') };
await page.click('[data-control="language"] [data-option="日本語"]').catch(() => {});
await settle();
const lg2 = await tick(2);
const lgJa = (await tickTexts()).join(',');
const lgBar = await firstBar();
if (lgBar) { await page.mouse.move(lgBar.x, lgBar.y); await page.waitForTimeout(400); }
const lgCard = await page.evaluate(() => document.querySelector('[data-demo-box] .tl-card')?.innerText ?? '');
check(lg1 && /Mo \d+\./.test(lgDe.head) && /RESSOURCE|Ressource/i.test(lgDe.corner) && /Zeilen/.test(lgDe.corner) && lg2 && /\d+日\(月\)/.test(lgJa) && /作業 .* 時間|マイルストーン/.test(lgCard) && await tick(3),
  `Time and language (languages): Deutsch (${lgDe.head.split(',').slice(0, 2).join(', ')}), 日本語 (${lgJa.split(',').slice(0, 2).join(', ')}) and a card in Japanese (“${lgCard.split('\n').slice(-1)[0]}”)`);
// 0.9.1: Plural forms (plural-forms): 1 in the singular; Arabic's form for two, and another for eleven; the log's seven counts.
await open('plural-forms');
await page.click('[data-control="count"] [data-option="1"]').catch(() => {});
await settle();
const pf1 = await tick(1);
const pfOne = await notesText();
await page.click('[data-control="language"] [data-option="العربية"]').catch(() => {});
await page.click('[data-control="count"] [data-option="2"]').catch(() => {});
await settle();
const pf2 = await tick(2);
const pfTwo = await notesText();
await page.click('[data-control="count"] [data-option="11"]').catch(() => {});
await settle();
const pf3 = await tick(3);
const pfLog = (await logText()).split('\n');
const pfForms = new Set(pfLog.slice(1).map((l) => l.replace(/[\d٠-٩,.]+/g, '#')));
check(pf1 && pfOne === '1 row · 1 day' && pf2 && pf3 && !/[A-Za-z]/.test(pfTwo) && pfLog.length === 8 && pfForms.size >= 4,
  `Time and language (plural-forms): “${pfOne}”; in Arabic “${pfTwo}”; the seven counts take ${pfForms.size} forms (${pfLog.slice(1, 4).join(' / ')} ...)`);
// First day and clock (first-day-and-clock): Sunday starts the weeks; 12 hours; the card reads AM and PM.
await open('first-day-and-clock');
await page.click('[data-control="week-starts"] [data-option="Sunday"]').catch(() => {});
await settle();
const fd1 = await tick(1);
const fdWeeks = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .tl-tick.major')].map((t) => t.textContent).join(','));
const fdDays = (await tickTexts()).join(',');
// The first day tick after a week's start is a Sunday.
const fdSunday = await page.evaluate(() => {
  const major = [...document.querySelectorAll('[data-demo-box] .tl-tick.major')].map((t) => parseFloat(t.style.left)).filter((x) => x > 0)[0];
  return [...document.querySelectorAll('[data-demo-box] .tl-tick:not(.major)')].find((t) => Math.abs(parseFloat(t.style.left) - major) < 1)?.textContent ?? '';
});
await page.click('[data-control="clock"] [data-option="12 hours"]').catch(() => {});
await settle();
const fd2 = await tick(2);
const fdMid = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect(); return { x: r.left + r.width * 0.6, y: r.top + 120 }; });
await page.mouse.move(fdMid.x, fdMid.y);
for (let i = 0; i < 6; i++) { await page.keyboard.down('Control'); await page.mouse.wheel(0, -240); await page.keyboard.up('Control'); await page.waitForTimeout(120); }
await settle();
const fdHours = (await tickTexts()).join(',');
check(fd1 && /^Sun /.test(fdSunday) && fd2 && /\d (AM|PM)/.test(fdHours) && await tick(3),
  `Time and language (first-day-and-clock): weeks start on ${fdSunday} (${fdWeeks.split(',')[1]}), zoomed in the hours read ${fdHours.split(',').slice(0, 3).join(', ')}`);
// Right to left (right-to-left): mirrored (the names on the right); a bar dragged left is later; scrolled on to the left;
// Left to right unmirrors it.
await open('right-to-left');
const rtlNames = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect(); const l = document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect(); return { names: l.left > v.left + v.width / 2, dir: document.querySelector('[data-demo-box] .tl-viewport').dataset.loc?.split('|')[2] }; });
const rtlBar = await page.evaluate(() => {
  const v = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect();
  const names = document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect();
  const b = [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.getBoundingClientRect()).find((r) => r.width > 40 && r.left > v.left + 160 && r.right < names.left - 10);
  return b ? { left: b.left, right: b.right, y: b.top + b.height / 2 } : null;
});
if (rtlBar) {
  await page.mouse.move(rtlBar.right - 12, rtlBar.y); await page.mouse.down();
  await page.mouse.move(rtlBar.right - 12 - 120, rtlBar.y, { steps: 10 });
  await page.waitForTimeout(100);
  var rtlPill = await page.evaluate(() => { const p = document.querySelector('[data-demo-box] .tl-pill'); const r = p?.getBoundingClientRect(); return p ? { text: p.textContent, left: r.left } : null; });
  await page.mouse.up(); await settle();
}
const rt1 = await tick(1);
for (let i = 0; i < 4; i++) { await page.evaluate(() => { document.querySelector('[data-demo-box] .tl-viewport').scrollLeft += 700; }); await page.waitForTimeout(200); }
await settle();
const rt2 = await tick(2);
await page.click('[data-control="direction"] [data-option="Left to right"]').catch(() => {});
await settle();
const rtlAfter = await page.evaluate(() => { const v = document.querySelector('[data-demo-box] .tl-viewport').getBoundingClientRect(); const l = document.querySelector('[data-demo-box] .tl-labels').getBoundingClientRect(); return l.left < v.left + v.width / 2; });
check(rtlNames.names && rtlNames.dir === 'rtl' && !!rtlBar && rt1 && !!rtlPill && Math.abs(rtlPill.left - (rtlBar.right - 132 + 14)) < 40 && rt2 && rtlAfter && await tick(3),
  `Time and language (right-to-left): mirrored (names on the right), a bar dragged 120 px left is later (the pill by the pointer: “${rtlPill?.text}”), scrolled on, Left to right unmirrors it`);
check(errors.length === 0, `the language demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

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

// ---- 0.8.0: the calendar -------------------------------------------------------------------------------
// Each calendar demo played by mouse and keyboard: the host's arrows, a click, drags of blocks, bars and edges, drawing,
// the month's drags and "+n more", the links and week numbers, several calendars on one model, and the timeline beside one.
errors = [];
// An event of the calendar by the start of its name (aria-label is "Name, date..."), its middle on screen; in box n.
const calEv = (name, box = 'data-demo-box', nth = 0) => page.evaluate(([name, box, nth]) => {
  const all = [...document.querySelectorAll(`[${box}] .cal-ev`)].filter((e) => (e.getAttribute('aria-label') ?? '').startsWith(name));
  const e = all[nth];
  if (!e) return null;
  e.scrollIntoView({ block: 'nearest' });
  const r = e.getBoundingClientRect();
  return { id: e.dataset.id, x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(r.height / 2, 10)), top: r.top, bottom: r.bottom, left: r.left, right: r.right, w: r.width, h: r.height };
}, [name, box, nth]);
const calDrag = async (from, to, steps = 12) => {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move(to.x, to.y, { steps });
  await page.mouse.up();
  await settle();
};
// The grid of the first calendar: a client point for a day column and an hour (scrolling the hour into view first).
const calAt = (col, hour, box = 'data-demo-box') => page.evaluate(([col, hour, box]) => {
  const g = document.querySelector(`[${box}] .cal-grid`);
  const sc = g.closest('.cal-scroll');
  const px = +g.dataset.hourPx, w = +g.dataset.colW, from = +g.dataset.from;
  const head = sc.querySelector('.cal-head').offsetHeight + sc.querySelector('.cal-allday').offsetHeight;
  sc.scrollTop = Math.max(0, (hour * 60 - from) * px / 60 - head - 40);
  const r = g.getBoundingClientRect();
  const rtl = g.closest('[dir="rtl"]');
  return { x: Math.round(rtl ? r.right - (col + 0.5) * w : r.left + (col + 0.5) * w), y: Math.round(r.top + (hour * 60 - from) * px / 60) };
}, [col, hour, box]);
const calStatus = () => page.evaluate(() => document.querySelector('#g-notes')?.textContent ?? '');

// Week view: the host's › goes on a week; a click selects; a drag moves to another day.
await open('calendar-week');
const wkTitle0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('.g-cal-next');
const wkTitle1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
const wkNext = await tick(1);
await page.click('.g-cal-prev');
const wkDesign = await calEv('Design review');
await page.mouse.click(wkDesign.x, wkDesign.y);
const wkSel = await tick(2) && await page.evaluate(() => !!document.querySelector('[data-demo-box] .cal-ev.selected[aria-pressed="true"]'));
const wkTo = { x: wkDesign.x + Math.round(wkDesign.right - wkDesign.left) + 8, y: wkDesign.y + 48 };
await calDrag({ x: wkDesign.x, y: wkDesign.y }, wkTo);
const wkMoved = await tick(3);
const wkSays = await calStatus();
check(wkTitle0 !== wkTitle1 && wkNext && wkSel && wkMoved && /now starts/.test(wkSays),
  `Calendar (calendar-week): › goes on a week (“${wkTitle0}” to “${wkTitle1}”), a click selects, a drag moves (“${wkSays.slice(0, 60)}”), each ticks its step`);
// The keyboard: arrows move the focused slot (aria-activedescendant), Escape lets the selection go.
await page.focus('[data-demo-box] .cal-grid');
await page.keyboard.press('Escape');
const kb0 = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-grid').getAttribute('aria-activedescendant'));
await page.keyboard.press('ArrowRight');
await page.keyboard.press('ArrowDown');
const kb1 = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-grid').getAttribute('aria-activedescendant'));
const kbCell = await page.evaluate((id) => document.getElementById(id)?.getAttribute('role'), kb1);
check(kb0 && kb1 && kb0 !== kb1 && kbCell === 'gridcell', `Calendar (calendar-week): the arrows move the grid's active cell (${kb0} to ${kb1}, a ${kbCell})`);
const wkGrid = await page.evaluate(() => ({ rows: document.querySelectorAll('[data-demo-box] .cal-grid [role="row"]').length, cols: document.querySelector('[data-demo-box] .cal-grid').getAttribute('aria-colcount'), heads: document.querySelectorAll('[data-demo-box] [role="columnheader"]').length, live: !!document.querySelector('[data-demo-box] .cal-live[aria-live="polite"]') }));
check(wkGrid.rows >= 24 && wkGrid.cols === '7' && wkGrid.heads === 7 && wkGrid.live, `Calendar (calendar-week): a grid of ${wkGrid.rows} rows by ${wkGrid.cols} columns, ${wkGrid.heads} column headers and a live region`);

// Day view: a day's number opens it; a bottom edge lengthens; 12 hours.
await open('calendar-day');
await page.click('[data-demo-box] .cal-dayhead:nth-child(2) .cal-daynum');
await settle();
const dayView = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-viewport').dataset.view);
const dayOpen = await tick(1);
const dayEv = await page.evaluate(() => { const e = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((b) => b.getBoundingClientRect().height > 40); if (!e) return null; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.bottom - 2) }; });
if (dayEv) await calDrag(dayEv, { x: dayEv.x, y: dayEv.y + 48 });
const dayLonger = await tick(2);
await page.click('[data-control="clock"] [data-option="12 hours"]');
const dayClock = await tick(3) && await page.evaluate(() => /AM|PM/.test(document.querySelector('[data-demo-box] .cal-gutter').textContent));
check(dayView === 'day' && dayOpen && !!dayEv && dayLonger && dayClock, `Calendar (calendar-day): a day's number opens the day (${dayView}), a bottom edge lengthens, the clock reads AM and PM; each ticks its step`);

// All-day strip: Site visit up into the strip, Offsite down into the hours, Conference's end a day on.
await open('calendar-all-day');
const adSite = await calEv('Site visit');
const adStrip = await page.evaluate(() => { const r = document.querySelector('[data-demo-box] .cal-strip').getBoundingClientRect(); return { top: r.top, bottom: r.bottom }; });
if (adSite) await calDrag(adSite, { x: adSite.x, y: Math.round((adStrip.top + adStrip.bottom) / 2) }, 16);
const siteUp = await tick(1);
const adOff = await calEv('Offsite');
const offTo = await calAt(1, 14);
if (adOff) await calDrag(adOff, { x: adOff.x, y: offTo.y }, 16);
const offDown = await tick(2);
const adConf = await page.evaluate(() => { const e = [...document.querySelectorAll('[data-demo-box] .cal-bar')].find((b) => (b.getAttribute('aria-label') ?? '').startsWith('Conference')); const end = e?.querySelector('.cal-edge.end'); if (!end) return null; const r = end.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), w: +document.querySelector('[data-demo-box] .cal-grid').dataset.colW }; });
if (adConf) await calDrag(adConf, { x: adConf.x + adConf.w, y: adConf.y });
const confLonger = await tick(3);
check(!!adSite && siteUp && !!adOff && offDown && !!adConf && confLonger, `Calendar (calendar-all-day): a block up into the strip, a bar down into the hours and a bar's end a day on tick all three steps`);

// Overlapping events: no two blocks of a day overlap on screen; the 15-minute Check-in is tall enough to grab; Room A.
await open('calendar-overlap');
const ovStats = await page.evaluate(() => {
  const bs = [...document.querySelectorAll('[data-demo-box] .cal-block')].map((b) => b.getBoundingClientRect());
  let n = 0;
  for (let i = 0; i < bs.length; i++) for (let j = i + 1; j < bs.length; j++) {
    const a = bs[i], b = bs[j];
    if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 1) n++;
  }
  return { n, blocks: bs.length };
});
const check15 = await calEv('Check-in');
if (check15) await page.mouse.click(check15.x, check15.y);
const ovSel = await tick(2);
await page.click('[data-control="rooms"] [data-option="Room A"]');
const ovRoom = await tick(3) && await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .cal-block')].every((b) => /^Planning/.test(b.getAttribute('aria-label'))));
check(ovStats.blocks > 20 && ovStats.n === 0 && !!check15 && check15.h >= 20 && ovSel && ovRoom, `Calendar (calendar-overlap): ${ovStats.blocks} blocks, ${ovStats.n} overlapping on screen; the 15-minute Check-in is ${check15?.h.toFixed(0)} px high and selects; Room A shows only its own`);

// Create and move: draw, an edge, Escape cancels a drag, Ctrl+Z.
await open('calendar-create-move');
const cm0 = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-ev').length);
const cmA = await calAt(0, 11.75);
await calDrag(cmA, { x: cmA.x, y: cmA.y + 72 });
const cmDrawn = await tick(1);
const cmNew = await calEv('New event');
const cmEdge = cmNew && { x: cmNew.x, y: Math.round(cmNew.bottom - 2) };
if (cmEdge) await calDrag(cmEdge, { x: cmEdge.x, y: cmEdge.y + 24 });
const cmEdged = await tick(2);
const cmBefore = await calEv('New event');
await page.mouse.move(cmBefore.x, cmBefore.y);
await page.mouse.down();
await page.mouse.move(cmBefore.x + 150, cmBefore.y + 100, { steps: 8 });
await page.keyboard.press('Escape');
await page.mouse.up();
await settle();
const cmAfter = await calEv('New event');
const cmCancelled = !!cmAfter && Math.abs(cmAfter.top - cmBefore.top) < 2 && Math.abs(cmAfter.left - cmBefore.left) < 2;
await page.keyboard.press('Control+z');
const cmUndone = await tick(3);
check(cmDrawn && cmEdged && cmCancelled && cmUndone, `Calendar (calendar-create-move): a drawn event (${cm0} before), its edge, Escape cancelling a drag and Ctrl+Z tick the steps (${[cmDrawn, cmEdged, cmCancelled, cmUndone]})`);

// Month: ›, a timed item a day on (the same time of day), days drawn across.
await open('calendar-month');
await page.click('.g-cal-next');
const moNext = await tick(1);
await page.click('.g-cal-prev');
await settle();
const moItem = await page.evaluate(() => { const e = [...document.querySelectorAll('[data-demo-box] .cal-item')].find((b) => /^Design review/.test(b.getAttribute('aria-label'))); if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.left + 30), y: Math.round(r.top + r.height / 2), label: e.getAttribute('aria-label'), w: +document.querySelector('[data-demo-box] .cal-month').dataset.cellW }; });
if (moItem) await calDrag(moItem, { x: moItem.x + moItem.w, y: moItem.y });
const moSays = await calStatus();
const moMoved = await tick(2);
const moTime = moItem && (moItem.label.match(/\d\d:\d\d/) ?? [''])[0];
const moWeekend = await page.evaluate(() => { const cs = [...document.querySelectorAll('[data-demo-box] .cal-cell.off:not(.quiet)')].slice(0, 2).map((c) => c.getBoundingClientRect()); return cs.length === 2 ? cs.map((r) => ({ x: Math.round(r.left + r.width / 2), y: Math.round(r.bottom - 10) })) : null; });
if (moWeekend) await calDrag(moWeekend[0], moWeekend[1]);
const moDays = await tick(3);
check(moNext && !!moItem && moMoved && moSays.includes(moTime) && !!moWeekend && moDays, `Calendar (calendar-month): ›, an item a day on at the same time (“${moSays.slice(0, 50)}”) and empty days drawn across tick all three steps`);

// "+n more": the calendar's list, a pick, then the host's.
await open('calendar-more');
await page.click('[data-demo-box] .cal-more');
const mrList = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-pop .cal-pop-item').length);
const mrOpen = await tick(1);
await page.click('[data-demo-box] .cal-pop .cal-pop-item');
const mrPick = await tick(2);
await page.click('[data-control="list"] [data-option="Host\'s"]');
await page.click('[data-demo-box] .cal-more');
const mrHost = await tick(3) && await page.evaluate(() => !document.querySelector('[data-demo-box] .cal-pop'));
check(mrList > 3 && mrOpen && mrPick && mrHost, `Calendar (calendar-more): “+n more” lists ${mrList} events, a pick selects, and with the host's list the calendar draws none; each ticks its step`);

// Day links and week numbers.
await open('calendar-nav-links');
const nlWk = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-wknum').length);
await page.click('[data-demo-box] .cal-wknum');
const nlWeek = await tick(1) && await page.evaluate(() => document.querySelector('[data-demo-box] .cal-viewport').dataset.view === 'week');
await page.click('[data-cal-view="month"]');
await settle();
await page.click('[data-demo-box] .cal-cell:not(.quiet) .cal-daynum');
const nlDay = await tick(2) && await page.evaluate(() => document.querySelector('[data-demo-box] .cal-viewport').dataset.view === 'day');
await page.click('[data-cal-view="month"]');
await page.click('[data-control="weeks"] [data-option="Locale"]');
const nlLocale = await tick(3);
check(nlWk === 6 && nlWeek && nlDay && nlLocale, `Calendar (calendar-nav-links): ${nlWk} week numbers; a week's number opens the week, a day's the day, and Locale ticks its step`);

// One calendar per resource: drawn in Ben's, a click, Undo.
await open('calendar-per-resource');
const prA = await calAt(0, 16.25, 'data-demo-cal1');
await calDrag(prA, { x: prA.x, y: prA.y + 48 });
const prBen = await tick(1);
const prEv = await calEv('Standup', 'data-demo-box');
if (prEv) await page.mouse.click(prEv.x, prEv.y);
const prSel = await tick(2) && await page.evaluate(() => document.querySelectorAll('.cal-ev.selected').length === 1);
await page.click('[data-control="undo"]', { timeout: 3000 }).catch(() => {});
const prUndo = await tick(3);
check(prBen && !!prEv && prSel && prUndo, `Calendar (calendar-per-resource): an event drawn in Ben's calendar is Ben's, one selection across three calendars, Undo; each ticks its step (${[prBen, !!prEv, prSel, prUndo]})`);

// The calendar and the timeline on one model.
await open('calendar-and-timeline');
// The demo opens on today (Monday after a weekend), so the meeting played is that weekday's.
const ctName = await page.evaluate(() => ['Design review', 'Design review', 'Workshop', 'Sprint planning', 'Roadmap', 'Focus time', 'Design review'][new Date().getDay()]);
const ctEv = await calEv(ctName);
if (ctEv) await page.mouse.click(ctEv.x, ctEv.y);
const ctTicked = await tick(1);
// The timeline scrolls to the calendar's day once it has its size (a smooth scroll): wait for the selected bar to be on screen.
const ctFind = (name) => { const v = document.querySelector('[data-demo-box2] .tl-viewport')?.getBoundingClientRect(); const b = (document.querySelector('[data-demo-box2] .bar.selected') ?? [...document.querySelectorAll('[data-demo-box2] .bar')].find((b) => (b.getAttribute('aria-label') ?? '').startsWith(name)))?.getBoundingClientRect(); return v && b && b.left > v.left + 180 && b.right < v.right - 40 ? { x: Math.round(b.left + b.width / 2), y: Math.round(b.top + b.height / 2) } : null; };
await page.waitForFunction(ctFind, ctName, { timeout: 4000 }).catch(() => {});
await settle();
const ctSel = ctTicked && await page.evaluate(() => !!document.querySelector('[data-demo-box2] .bar.selected'));
const ctBar = await page.evaluate(ctFind, ctName);
// The block's times from its label: its top in pixels moves with the page (the notes above it change height), and on a
// Friday "Focus time" moved by exactly the notes' growth, so the top stayed put although the block had moved.
const ctWhen = (name) => page.evaluate((name) => [...document.querySelectorAll('[data-demo-box] .cal-ev')].map((e) => e.getAttribute('aria-label') ?? '').find((l) => l.startsWith(name)) ?? null, name);
const ctTop0 = await ctWhen(ctName);
if (ctBar) await calDrag(ctBar, { x: ctBar.x + 30, y: ctBar.y }, 8);
const ctMoved = await tick(2);
const ctTop1 = await ctWhen(ctName);
await page.click('[data-control="undo"]', { timeout: 3000 }).catch(() => {});
const ctUndo = await tick(3);
const ctTop2 = await ctWhen(ctName);
check(ctSel && !!ctBar && ctMoved && !!ctTop0 && ctTop1 !== ctTop0 && ctUndo && ctTop2 === ctTop0, `Calendar (calendar-and-timeline): a click on ${ctName} in the calendar selects the bar, a drag of the bar moves the block (${ctTop0} to ${ctTop1}), Undo puts it back (${[ctSel, !!ctBar, ctMoved, ctUndo, ctTop2]})`);
// ---- 0.8.0 part 2 ----
// Agenda list: a click selects a row (whatever the day: the first row on screen), the keyboard walks on, › and Month.
await open('calendar-list');
// A row whose middle is its own (not under the page's bar or a sticky day heading).
const liRow = await page.evaluate(() => { document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }); const r = [...document.querySelectorAll('[data-demo-box] .cal-lrow')].find((x) => { const b = x.getBoundingClientRect(); return b.top > 0 && b.bottom < innerHeight && x.contains(document.elementFromPoint(b.left + b.width / 2, b.top + b.height / 2)); }); if (!r) return null; const b = r.getBoundingClientRect(); return { x: Math.round(b.left + b.width / 2), y: Math.round(b.top + b.height / 2) }; });
if (liRow) await page.mouse.click(liRow.x, liRow.y);
const liSel = await tick(1) && await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-lrow.selected[aria-selected="true"]').length >= 1);
await page.keyboard.press('ArrowDown');
const liActive = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-list').getAttribute('aria-activedescendant'));
const liHeads = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-lhead').length);
const liT0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('.g-cal-next');
const liNext = await tick(2);
const liT1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('[data-control="span"] [data-option="Month"]');
const liMonth = await tick(3);
const liT2 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
check(!!liRow && liSel && !!liActive && liHeads > 2 && liNext && liT0 !== liT1 && liMonth && !/ to /.test(liT2),
  `Calendar (calendar-list): ${liHeads} day headings, a click selects a row, ↓ moves on (${liActive}), › goes from “${liT0}” to “${liT1}”, Month shows “${liT2}”; each ticks its step`);
await open('calendar-year');
const yrCell = (i) => page.evaluate((i) => { const c = document.querySelectorAll('[data-demo-box] .cal-yday')[i]; c.scrollIntoView({ block: 'center' }); const r = c.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; }, i);
const yrA = await yrCell(100);
const yrB = await page.evaluate(() => { const r = document.querySelectorAll('[data-demo-box] .cal-yday')[103].getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; });
await page.mouse.move(yrA.x, yrA.y);
const yrTip = await page.evaluate(() => { const t = document.querySelector('[data-demo-box] .cal-ytip'); return t && !t.hidden ? t.textContent : ''; });
await page.mouse.down(); await page.mouse.move(yrB.x, yrB.y, { steps: 8 }); await page.mouse.up();
const yrPick = await tick(1);
const yrPicked = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-yday.picked').length);
const yrT0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('.g-cal-next');
const yrNext = await tick(2);
const yrT1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
const yrC = await yrCell(40);
await page.mouse.click(yrC.x, yrC.y);
const yrDay = await tick(3);
const yrView = await page.evaluate(() => document.querySelector('[data-demo-box] .cal-viewport').dataset.view);
check(/: .+, .+/.test(yrTip) && yrPick && yrPicked === 4 && yrNext && yrT0 !== yrT1 && yrDay && yrView === 'day',
  `Calendar (calendar-year): hover says “${yrTip}”, a drag picks ${yrPicked} days, › goes from ${yrT0} to ${yrT1}, a click opens the day; each ticks its step`);
// 0.8.0 part 2: resource columns: a drag into the next person's column, drawing in a column, Undo.
await open('calendar-resources');
await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }));
const rcNames = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .cal-resname')].map((x) => x.textContent));
const rcBlock = await page.evaluate(() => (() => {
  const g = document.querySelector('[data-demo-box] .cal-grid');
  const sc = g.closest('.cal-scroll').getBoundingClientRect(), w = +g.dataset.colW;
  const b = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 20 && r.top > Math.max(sc.top, 0) + 100 && r.top + 24 < Math.min(sc.bottom, innerHeight) - 10 && +x.dataset.col < +g.dataset.cols - 1 && r.left + r.width / 2 + w < Math.min(sc.right, innerWidth) - 4; });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(12, r.height / 2)), w, id: b.dataset.id, col: +b.dataset.col };
    })());
if (rcBlock) await calDrag(rcBlock, { x: rcBlock.x + rcBlock.w, y: rcBlock.y });
const rcMoved = await tick(1);
const rcCols = await page.evaluate((id) => [...document.querySelectorAll(`[data-demo-box] .cal-block[data-id="${id}"]`)].map((b) => +b.dataset.col), rcBlock?.id);
const rcFree = await page.evaluate(() => (() => {
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const r = g.getBoundingClientRect(), w = +g.dataset.colW, hour = +g.dataset.hourPx;
      const sc = g.closest('.cal-scroll').getBoundingClientRect();
      const heads = [...document.querySelectorAll('[data-demo-box] .cal-dayhead')];
      const evs = [...document.querySelectorAll('[data-demo-box] .cal-ev')].map((e) => e.getBoundingClientRect());
      const top = Math.max(sc.top, 0) + 110, bottom = Math.min(sc.bottom, innerHeight) - 20;
      for (let y = top; y + 1.5 * hour < bottom; y += 12) {
        for (let c = 0; c < +g.dataset.cols; c++) {
          if (heads[c]?.classList.contains('off')) continue;
          const left = r.left + c * w, right = left + w;
          if (left < sc.left + 40 || right > Math.min(sc.right, innerWidth)) continue;
          if (evs.every((e) => e.right <= left + 2 || e.left >= right - 2 || e.bottom <= y - 1 || e.top >= y + 1.5 * hour - 1)) return { x: Math.round(left + w / 2), y: Math.round(y + 3), col: c };
        }
      }
      return null;
    })());
if (rcFree) await calDrag(rcFree, { x: rcFree.x, y: rcFree.y + 48 });
const rcDrawn = await tick(2);
const rcNew = await page.evaluate(() => { const b = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((x) => (x.getAttribute('aria-label') ?? '').startsWith('New event')); return b ? +b.dataset.col : -1; });
await page.click('[data-control="undo"]');
const rcUndone = await tick(3);
check(rcNames.join() === 'Ana,Ben,Chen,Dana' && !!rcBlock && rcMoved && rcCols.includes(rcBlock.col + 1) && !!rcFree && rcDrawn && rcNew === rcFree.col && rcUndone,
  `Calendar (calendar-resources): columns ${rcNames.join(', ')}; a drag into the next column moves the event there, a range drawn in column ${rcFree?.col} is made there, Undo; each ticks its step`);
await open('calendar-days');
const dvCols = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-dayhead').length);
const dvT0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('.g-cal-next');
const dvNext = await tick(1);
const dvT1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'start' }));
const dvBlock = await page.evaluate(() => (() => {
      const g = document.querySelector('[data-demo-box] .cal-grid');
      const sc = g.closest('.cal-scroll').getBoundingClientRect(), w = +g.dataset.colW;
      const b = [...document.querySelectorAll('[data-demo-box] .cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 20 && r.top > Math.max(sc.top, 0) + 100 && r.top + 24 < Math.min(sc.bottom, innerHeight) - 10 && +x.dataset.col < +g.dataset.cols - 1 && r.left + r.width / 2 + w < Math.min(sc.right, innerWidth) - 4; });
      if (!b) return null;
      const r = b.getBoundingClientRect();
      return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(12, r.height / 2)), w, id: b.dataset.id, col: +b.dataset.col };
    })());
if (dvBlock) await calDrag(dvBlock, { x: dvBlock.x + dvBlock.w, y: dvBlock.y + 24 });
const dvMoved = await tick(2);
await page.click('[data-control="undo"]');
check(dvCols === 4 && dvNext && / to /.test(dvT1) && dvT0 !== dvT1 && !!dvBlock && dvMoved && await tick(3),
  `Calendar (calendar-days): ${dvCols} days, › goes from “${dvT0}” to “${dvT1}”, a drag moves an event, Undo; each ticks its step`);
await open('calendar-weeks');
const gwCells = await page.evaluate(() => ({ n: document.querySelectorAll('[data-demo-box] .cal-cell').length, quiet: document.querySelectorAll('[data-demo-box] .cal-cell.quiet').length, rows: document.querySelectorAll('[data-demo-box] .cal-week').length }));
const gwT0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
await page.click('.g-cal-next');
const gwNext = await tick(1);
const gwT1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent);
const gwItem = await page.evaluate(() => { const e = [...document.querySelectorAll('[data-demo-box] .cal-month .cal-item')].find((x) => x.getBoundingClientRect().right + 200 < innerWidth); if (!e) return null; e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), w: +document.querySelector('[data-demo-box] .cal-month').dataset.cellW }; });
if (gwItem) await calDrag(gwItem, { x: gwItem.x + gwItem.w, y: gwItem.y });
const gwMoved = await tick(2);
// Across two empty days (a weekend: the office works Monday to Friday) an event is drawn.
const gwEmpty = await page.evaluate(() => {
  const cells = [...document.querySelectorAll('[data-demo-box] .cal-cell')];
  const bars = [...document.querySelectorAll('[data-demo-box] .cal-month .cal-ev')].map((e) => e.getBoundingClientRect());
  const free = cells.map((c) => c.getBoundingClientRect()).filter((r) => r.top > 60 && r.bottom < innerHeight - 10 && bars.every((b) => b.right <= r.left + 2 || b.left >= r.right - 2 || b.bottom <= r.top || b.top >= r.bottom));
  for (let i = 0; i + 1 < free.length; i++) if (Math.abs(free[i].top - free[i + 1].top) < 2 && Math.abs(free[i].right - free[i + 1].left) < 2) return { x: Math.round(free[i].left + free[i].width / 2), y: Math.round(free[i].top + free[i].height / 2), x2: Math.round(free[i + 1].left + free[i + 1].width / 2) };
  return null;
});
if (gwEmpty) await calDrag(gwEmpty, { x: gwEmpty.x2, y: gwEmpty.y });
check(gwCells.n === 14 && gwCells.quiet === 0 && gwCells.rows === 2 && gwNext && gwT0 !== gwT1 && !!gwItem && gwMoved && !!gwEmpty && await tick(3),
  `Calendar (calendar-weeks): ${gwCells.rows} weeks of ${gwCells.n} days (none quiet), › goes from “${gwT0}” to “${gwT1}”, a drag moves an item a day, a drag across two empty days adds an event; each ticks its step`);
// 0.8.0 part 2: Sync: the wheel scrolls the timeline on and the calendar follows; ‹ in the calendar scrolls the timeline back.
await open('calendar-sync');
await page.evaluate(() => document.querySelector('[data-demo-box2]').scrollIntoView({ block: 'center' }));
await page.waitForTimeout(600);
const syL = () => page.evaluate(() => document.querySelector('[data-demo-box2] .tl-viewport')?.scrollLeft);
const syDone = (n) => page.evaluate((n) => document.querySelector(`.g-step[data-step="${n}"]`)?.classList.contains('done'), n);
const syT0 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent), syL0 = await syL();
const syVp = await page.evaluate(() => { const r = document.querySelector('[data-demo-box2] .tl-viewport').getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + Math.min(r.height / 2, 60)) }; });
await page.mouse.move(syVp.x, syVp.y);
for (let i = 0; i < 12; i++) { await page.mouse.wheel(80, 0); await page.waitForTimeout(40); }
await page.waitForTimeout(400); await settle();
const syNext = await tick(1);
const syT1 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent), syL1 = await syL();
for (let i = 0; i < 8 && !(await syDone(2)); i++) { await page.click('[data-demo-box] .g-cal-prev, .g-cal-prev'); await page.waitForTimeout(300); }
await settle();
const syBack = await tick(2);
const syT2 = await page.evaluate(() => document.querySelector('.g-cal-title').textContent), syL2 = await syL();
check(syT0 !== syT1 && syNext && syBack && syL1 > syL0 && syL2 < syL1,
  `Calendar (calendar-sync): the timeline opens on the calendar's days (${syL0} px), a wheel on it takes the calendar from “${syT0}” to “${syT1}”, ‹ takes it to “${syT2}” and the timeline back (${syL1} to ${syL2} px); each ticks its step`);
// Print a calendar: the month on one page with its key; Week, Portrait; Print lays the pages out and opens the dialog.
await open('calendar-print');
await page.evaluate(() => { window.print = () => { window.__printed = (window.__printed ?? 0) + 1; }; });
await page.waitForSelector('#demo-preview .tl-print-page', { timeout: 10000 }).catch(() => {});
const cpMonth = await page.evaluate(() => ({ pages: document.querySelectorAll('#demo-preview .tl-print-page').length, title: document.querySelector('#demo-preview .tl-print-title strong')?.textContent ?? '', foot: document.querySelector('#demo-preview .tl-print-foot')?.textContent ?? '' }));
await page.click('[data-control="print"] [data-option="Week"]').catch(() => {});
await settle();
const cp1 = await tick(1);
const cpWeek = await page.evaluate(() => document.querySelector('#demo-preview .tl-print-title strong')?.textContent ?? '');
await page.click('[data-control="orientation"] [data-option="Portrait"]').catch(() => {});
await settle();
const cp2 = await tick(2);
const cpLog = await page.evaluate(() => document.querySelector('#g-log')?.innerText ?? '');
await page.click('[data-control="print-or-save-as-pdf"]').catch(() => {});
await page.waitForTimeout(300);
const cpPrinted = await page.evaluate(() => ({ calls: window.__printed ?? 0, pages: document.querySelectorAll('body > .tl-print-root .tl-print-page').length }));
if (shots) {
  await page.emulateMedia({ media: 'print' });
  await page.pdf({ path: join(shots, 'calendar-print.pdf'), preferCSSPageSize: true, printBackground: true });
  await page.emulateMedia({ media: 'screen' });
}
check(cpMonth.pages === 1 && /^Team calendar · /.test(cpMonth.title) && cpMonth.foot === 'Page 1 of 1' && cp1 && cpWeek !== cpMonth.title && cp2 && /portrait/.test(cpLog) && cpPrinted.calls === 1 && cpPrinted.pages === 1 && await tick(3),
  `Calendar (calendar-print): “${cpMonth.title}” on ${cpMonth.pages} page (${cpMonth.foot}), Week prints “${cpWeek}”, Portrait (“${cpLog.split(':')[0]}”), Print lays ${cpPrinted.pages} page out and opens the dialog`);
// 0.8.0 part 2: drag between the calendar and the timeline: a bar out of the timeline onto the calendar's grid (a ghost
// where it lands), a block out of the calendar onto its own row of the timeline (the timeline's drop bar), a block onto
// Chen's row refused (drawn refused, the line says why, nothing moves), Undo. The bar and blocks are the first open ones on
// screen and the rows are found by their names, so it holds on any weekday.
await open('calendar-timeline-drag');
await page.evaluate(() => document.querySelector('[data-demo-box]').scrollIntoView({ block: 'center' }));
await page.waitForTimeout(600); await settle();
const xdTip = (id) => page.evaluate((id) => document.querySelector(`[data-demo-box2] .bar[data-id="${id}"]`)?.dataset.tip?.split('\n')[2] ?? null, id);
const xdRow = (name) => page.evaluate((name) => { const l = [...document.querySelectorAll('[data-demo-box2] .tl-row-label')].find((l) => l.textContent.trim() === name)?.getBoundingClientRect(); return l ? Math.round(l.top + l.height / 2) : null; }, name);
const xdTlMid = await page.evaluate(() => { const v = document.querySelector('[data-demo-box2] .tl-viewport'), vr = v.getBoundingClientRect(); return Math.round((v.querySelector('.tl-labels').getBoundingClientRect().right + vr.right) / 2); });
const xdBar = await page.evaluate(() => {
  const v = document.querySelector('[data-demo-box2] .tl-viewport'), vr = v.getBoundingClientRect();
  const lo = v.querySelector('.tl-labels').getBoundingClientRect().right + 4, hi = vr.right - 4;
  for (const b of document.querySelectorAll('[data-demo-box2] .bar:not(.locked)')) {
    const r = b.getBoundingClientRect(), l = Math.max(r.left, lo), rr = Math.min(r.right, hi);
    if (rr - l >= 8 && r.top > vr.top && r.bottom < vr.bottom) return { id: b.dataset.id, x: Math.round((l + rr) / 2), y: Math.round(r.top + r.height / 2) };
  }
  return null;
});
const xdCal = await page.evaluate(() => {
  const g = document.querySelector('[data-demo-box] .cal-grid'), sc = g.closest('.cal-scroll'), s = sc.getBoundingClientRect();
  const r = g.getBoundingClientRect(), head = sc.querySelector('.cal-head').getBoundingClientRect().bottom;
  return { x: Math.round(r.left + r.width / 2), y: Math.round((Math.max(head, s.top) + s.bottom) / 2) };
});
const xdT0 = xdBar && await xdTip(xdBar.id);
let xdGhost = false;
if (xdBar) {
  await page.mouse.move(xdBar.x, xdBar.y); await page.mouse.down();
  await page.mouse.move(xdBar.x - 30, xdBar.y + 4, { steps: 4 });
  await page.mouse.move(xdCal.x, xdCal.y, { steps: 20 });
  await page.waitForTimeout(80);
  xdGhost = await page.evaluate(() => !!document.querySelector('[data-demo-box] .cal-ghost:not(.no)'));
  await page.mouse.up(); await settle();
}
const xd1 = await tick(1);
const xdT1 = xdBar && await xdTip(xdBar.id);
// An open block on screen in the calendar and the name of its row (from its bar's card).
const xdBlock = (not) => page.evaluate((not) => {
  const sc = document.querySelector('[data-demo-box] .cal-scroll').getBoundingClientRect();
  const head = document.querySelector('[data-demo-box] .cal-head').getBoundingClientRect().bottom;
  for (const b of document.querySelectorAll('[data-demo-box] .cal-ev:not(.locked)')) {
    const r = b.getBoundingClientRect(), bar = document.querySelector(`[data-demo-box2] .bar[data-id="${b.dataset.id}"]`);
    const who = bar?.dataset.tip.split('\n')[1];
    if (who && who !== not && r.top > head + 2 && r.top + 14 < sc.bottom) return { id: b.dataset.id, who, x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 10) };
  }
  return null;
}, not);
const xdCarry = async (from, y) => {
  await page.mouse.move(from.x, from.y); await page.mouse.down();
  await page.mouse.move(from.x + 10, from.y + 10, { steps: 4 });
  await page.mouse.move(xdTlMid, y, { steps: 25 });
  await page.waitForTimeout(80);
  const seen = await page.evaluate(() => { const b = document.querySelector('[data-demo-box2] .tl-drop-bar'); return b ? (b.classList.contains('refused') ? 'refused' : 'open') : 'none'; });
  await page.mouse.up(); await settle();
  return seen;
};
const xdB = await xdBlock(null);
const xdB0 = xdB && await xdTip(xdB.id);
const xdSeen = xdB ? await xdCarry(xdB, await xdRow(xdB.who)) : 'none';
const xd2 = await tick(2);
const xdB1 = xdB && await xdTip(xdB.id);
const xdC = await xdBlock('Chen');
const xdC0 = xdC && await xdTip(xdC.id);
const xdNo = xdC ? await xdCarry(xdC, await xdRow('Chen')) : 'none';
const xdSaid = await calStatus();
const xdC1 = xdC && await xdTip(xdC.id);
await page.click('[data-control="undo"]', { timeout: 3000 }).catch(() => {});
const xd3 = await tick(3);
const xdB2 = xdB && await xdTip(xdB.id);
check(!!xdBar && xdGhost && xd1 && xdT1 !== xdT0 && xdSeen === 'open' && xd2 && xdB1 !== xdB0 && xdNo === 'refused' && /Chen/.test(xdSaid) && xdC1 === xdC0 && xd3 && xdB2 === xdB0,
  `Calendar (calendar-timeline-drag): a bar dragged into the calendar with a ghost (${xdT0} to ${xdT1}), a block onto its row of the timeline (${xdB0} to ${xdB1}), one onto Chen's row refused (“${xdSaid}”), Undo puts it back; each ticks its step (${[!!xdBar, xdGhost, xd1, xdSeen, xd2, xdNo, xd3]})`);
check(errors.length === 0, `the calendar demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- 0.9.0: the assistant -------------------------------------------------------------------------------------------
errors = [];
await open('assistant-ask');
const aqStart = await page.evaluate(() => document.querySelectorAll('.g-result').length);
await page.fill('[data-control="question"] input', 'late tasks');
await page.press('[data-control="question"] input', 'Enter'); await settle();
const aqLate = await page.evaluate(() => ({ n: document.querySelectorAll('.g-result').length, notes: document.querySelector('#g-notes').textContent }));
await page.click('.g-result'); await settle();
const aqSel = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar.selected').length);
await page.fill('[data-control="question"] input', 'move Support rota to Thursday 10:00');
await page.press('[data-control="question"] input', 'Enter'); await settle();
const aqGhost = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length);
await page.click('[data-control="another-question"]'); await settle();
const aqGone = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .asst-ghost').length);
check(aqStart > 0 && aqLate.n > 0 && aqSel > 0 && aqGhost > 0 && aqGone === 0 && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-ask): ${aqStart} suggestions; “late tasks” lists ${aqLate.n} (“${aqLate.notes.slice(0, 50)}”), a click selects; a move question previews a ghost, the next question drops it; each ticks its step`);
await open('assistant-load');
const alNotes0 = await page.evaluate(() => document.querySelector('#g-notes').textContent);
await page.click('[data-control="range"] [data-option="This week"]'); await settle();
const alNotes1 = await page.evaluate(() => document.querySelector('#g-notes').textContent);
await page.click('.g-result[data-result^="c"]'); await settle();
const alSel = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .bar.selected').length);
await page.click('.g-result[data-result^="l"]'); await settle();
check(alNotes0 !== alNotes1 && alSel === 2 && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-load): “${alNotes1.slice(0, 70)}”; a conflict selects its ${alSel} events; each ticks its step`);
await open('assistant-free');
const afSlots = () => page.evaluate(() => [...document.querySelectorAll('.g-result-text')].map((r) => r.textContent));
const af0 = await afSlots();
await page.click('[data-control="ben"]'); await page.click('[data-control="chen"]'); await settle();
const af1 = await afSlots();
await page.click('[data-control="length"] [data-option="4 h"]'); await settle();
await page.click('.g-result'); await settle();
const afBand = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .tl-range').length);
check(af0.length > 0 && af1.join() !== af0.join() && afBand > 0 && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-free): Ana alone first ${af0[0]}, with Ben and Chen ${af1[0]}; a picked slot shows as a band; each ticks its step`);
await open('assistant-explain');
await page.click('[data-control="explain-testing"]'); await settle();
const exFacts = await page.evaluate(() => [...document.querySelectorAll('.g-result-text')].map((r) => r.textContent));
const exBuild = await bar('Build');
if (exBuild) { await page.mouse.click(exBuild.x, exBuild.y); await settle(); }
await page.click('.g-result:has(.g-result-detail)'); await settle();
check(exFacts.some((f) => /waits for “Build”/.test(f)) && exFacts.some((f) => /deadline/.test(f)) && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-explain): Testing has ${exFacts.length} facts (“${exFacts[1]}”), another event and a fact's link tick the steps`);
await open('assistant-preview');
const pvBefore = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.style.left + b.style.top).join());
await page.click('[data-control="propose-a-fix"]'); await settle();
const pv = await page.evaluate(() => ({ ghosts: document.querySelectorAll('[data-demo-box] .asst-ghost').length, notes: document.querySelector('#g-notes').textContent, bars: [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.style.left + b.style.top).join() }));
await page.click('[data-control="accept"]'); await settle();
const pvAfter = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.style.left + b.style.top).join());
await page.click('[data-control="undo"]'); await settle();
const pvUndone = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.style.left + b.style.top).join());
check(pv.ghosts > 0 && pv.bars === pvBefore && pvAfter !== pvBefore && pvUndone === pvBefore && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-preview): “${pv.notes.slice(0, 60)}”: ${pv.ghosts} ghosts and nothing moved; Accept moves, one Undo puts all back; each ticks its step`);
// 0.9.1: a large proposal a slice a frame (ProposeLevelAsync): a year of work added (2,000 events); Level the whole plan
// cancelled a frame after it starts leaves nothing drawn or changed; run to the end it shows a thin progress line on the way
// and ends in ghosts; Accept moves the bars, one Undo puts them back.
await page.click('[data-control="add-a-year-of-work"]'); await settle();
const lwBefore = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.dataset.id + b.style.left + b.style.top).join());
const lwCancel = await page.evaluate(() => new Promise((done) => {
  document.querySelector('[data-control="level-the-whole-plan"]').click();
  requestAnimationFrame(() => {
    const c = document.querySelector('[data-control="cancel"]');
    const enabled = !!c && !c.disabled;
    c?.click();
    setTimeout(() => done({ enabled, ghosts: document.querySelectorAll('[data-demo-box] .asst-ghost').length, level: !document.querySelector('[data-control="level-the-whole-plan"]').disabled }), 400);
  });
}));
const lw = await page.evaluate(() => new Promise((done) => {
  const box = document.querySelector('[data-demo-box]');
  let line = 0, frames = 0;
  document.querySelector('[data-control="level-the-whole-plan"]').click();
  const look = () => {
    frames++;
    if ((parseFloat(getComputedStyle(box, '::after').width) || 0) > 0) line++;
    const ghosts = document.querySelectorAll('[data-demo-box] .asst-ghost').length;
    if (ghosts > 0 || frames > 900) done({ line, frames, ghosts, notes: document.querySelector('#g-notes').textContent });
    else requestAnimationFrame(look);
  };
  requestAnimationFrame(look);
}));
await settle();
await page.click('[data-control="accept"]'); await settle();
const lwAfter = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.dataset.id + b.style.left + b.style.top).join());
await page.click('[data-control="undo"]'); await settle();
const lwUndone = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .bar')].map((b) => b.dataset.id + b.style.left + b.style.top).join());
check(lwCancel.enabled && lwCancel.ghosts === 0 && lwCancel.level && lw.line > 0 && lw.ghosts > 0 && /^Level/.test(lw.notes) && lwAfter !== lwBefore && lwUndone === lwBefore,
  `Assistant (assistant-preview, 0.9.1): with a year of work added, Level the whole plan cancelled a frame in draws nothing; run to the end it shows its progress line in ${lw.line} of ${lw.frames} frames and ends in ${lw.ghosts} ghosts (“${lw.notes.slice(0, 50)}”); Accept moves the bars, one Undo puts them back`);
await open('assistant-tools');
const tlN = await page.evaluate(() => document.querySelectorAll('.g-result').length);
await page.click('[data-result="tfind_events"]'); await page.click('[data-control="run"]'); await settle();
const tlFind = await page.evaluate(() => document.querySelector('#g-log').textContent);
await page.click('[data-result="tpropose_move"]'); await page.click('[data-control="run"]'); await settle();
await page.click('[data-result="taccept_proposal"]'); await page.click('[data-control="run"]'); await settle();
const tlAcc = await page.evaluate(() => ({ log: document.querySelector('#g-log').textContent, ghosts: document.querySelectorAll('[data-demo-box] .asst-ghost').length }));
check(tlN === 19 && /"events"/.test(tlFind) && /waiting_for_person/.test(tlAcc.log) && tlAcc.ghosts > 0 && await tick(1) && await tick(2) && await tick(3),
  `Assistant (assistant-tools): ${tlN} tools; find_events answers JSON, propose_move then accept_proposal waits for the person with the proposal shown; each ticks its step`);
check(errors.length === 0, `the assistant demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- 0.9.0: My schedule -------------------------------------------------------------------------------------------------
errors = [];
await open('my-day');
const md0 = await page.evaluate(() => ({ next: document.querySelector('[data-demo-box] .my-next-name')?.textContent ?? '', count: document.querySelector('[data-demo-box] .my-next-count')?.textContent ?? '', now: document.querySelectorAll('[data-demo-box] .my-now').length, free: document.querySelectorAll('[data-demo-box] .my-free').length, tomorrow: document.querySelectorAll('[data-demo-box] .my-tomorrow .my-item').length }));
await page.click('[data-demo-box] .my-next-main'); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="start"]'); await settle();
const mdPct = await page.evaluate(() => document.querySelector('[data-demo-box] .my-sheet-pct')?.textContent);
await page.click('[data-demo-box] .my-sheet [data-my-action="close"]'); await settle();
await page.click('[data-demo-box] [data-my-tab="week"]'); await settle();
await page.click('[data-control="language"] [data-option="العربية"]'); await settle();
const mdAr = await page.evaluate(() => ({ dir: document.querySelector('[data-demo-box] .my-root').getAttribute('dir'), title: document.querySelector('[data-demo-box] .my-title').textContent, wide: document.documentElement.scrollWidth <= innerWidth }));
check(md0.next.length > 0 && /\d/.test(md0.count) && md0.now === 1 && md0.free > 0 && md0.tomorrow > 0 && mdPct === '10%' && mdAr.dir === 'rtl' && mdAr.title === 'جدولي' && mdAr.wide
  && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-day): next up “${md0.next}” (${md0.count}), a now marker, ${md0.free} free stretches, ${md0.tomorrow} of tomorrow's; Start sets ${mdPct}; Week; in Arabic right to left (“${mdAr.title}”); each ticks its step`);
await open('my-week');
await page.waitForSelector('[data-demo-box] .my-item', { timeout: 10000 }).catch(() => {});
const mwN = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .my-item').length);
await page.click('[data-demo-box] .my-chipday:not(.selected)'); await settle();
const mwD0 = await page.evaluate(() => document.querySelector('[data-demo-box] .my-chipday').dataset.day);
await page.click('[data-demo-box] [data-my-action="next-week"]'); await settle();
const mwD1 = await page.evaluate(() => document.querySelector('[data-demo-box] .my-chipday').dataset.day);
await page.waitForFunction(() => document.querySelectorAll('[data-demo-box] .my-chipday .my-load .on').length > 0, null, { timeout: 5000 }).catch(() => {});
const mwLoaded = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .my-chipday .my-load .on').length);
await page.click('[data-demo-box] .my-chipday:has(.my-load .on)'); await settle();
await page.click('[data-demo-box] [data-my-view="day"]'); await settle();
await page.waitForSelector('[data-demo-box] .cal-viewport .cal-ev', { timeout: 5000 }).catch(() => {});
const mwCal = await page.evaluate(() => document.querySelectorAll('[data-demo-box] .cal-viewport .cal-ev').length);
const [mwIcs] = await Promise.all([page.waitForEvent('download', { timeout: 5000 }).catch(() => null), page.click('[data-control="download-the-week-ics"]')]);
const mwIcsText = mwIcs ? await readFile(await mwIcs.path(), 'utf8') : '';
check(mwN > 0 && mwD1 > mwD0 && mwLoaded > 0 && mwCal > 0 && /BEGIN:VEVENT/.test(mwIcsText) && /X-WR-CALNAME:Maya/.test(mwIcsText) && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-week): ${mwN} events loaded from a source; a day picked, the next week (${mwD0} to ${mwD1}) loaded with load dots, the day grid shows ${mwCal} blocks, the week as a .ics (${(mwIcsText.match(/BEGIN:VEVENT/g) ?? []).length} events); each ticks its step`);
await open('my-progress');
const lockedId = await page.evaluate(() => [...document.querySelectorAll('[data-demo-box] .my-item')].find((b) => /locked/.test(b.textContent))?.dataset.id);
await page.click(`[data-demo-box] .my-item[data-id="${lockedId}"]`); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="start"]'); await settle();
const mpLocked = await page.evaluate(() => ({ pct: document.querySelector('[data-demo-box] .my-sheet-pct')?.textContent, said: document.querySelector('#g-notes').textContent }));
await page.click('[data-demo-box] .my-sheet [data-my-action="close"]'); await settle();
await page.click('[data-demo-box] .my-item:not(.past)'); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="start"]'); await settle();
await page.click('[data-demo-box] .my-sheet [data-pct="50"]'); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="done"]'); await settle();
const mpDone = await page.evaluate(() => document.querySelector('[data-demo-box] .my-sheet-pct')?.textContent);
await page.click('[data-demo-box] .my-sheet [data-my-action="close"]'); await settle();
await page.click('[data-control="undo"]'); await settle();
const mpUndone = await page.evaluate(() => document.querySelector('[data-demo-box] .my-item:not(.past) .my-state')?.textContent ?? '');
check(mpLocked.pct === '0%' && /Not allowed/.test(mpLocked.said) && mpDone === '100%' && /50%/.test(mpUndone) && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-progress): the locked event refuses (“${mpLocked.said}”); Start, 50% and Done reach ${mpDone}; one Undo is back at “${mpUndone}”; each ticks its step`);
await open('my-swap');
const swId = await page.evaluate(() => document.querySelector('[data-demo-box] .my-item:not(.past)').dataset.id);
await page.click(`[data-demo-box] .my-item[data-id="${swId}"]`); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="swap"]'); await settle();
const swPending = await page.evaluate(() => document.querySelector('[data-demo-box] .my-sheet [data-swap]')?.dataset.swap);
await page.click('[data-control="decline"]'); await settle();
const swDeclined = await page.evaluate(() => document.querySelector('[data-demo-box] .my-sheet [data-swap]')?.dataset.swap);
await page.click('[data-demo-box] .my-sheet [data-my-action="close"]'); await settle();
const swRow = await page.evaluate((id) => document.querySelector(`[data-demo-box] .my-item[data-id="${id}"] .my-state`)?.textContent ?? '', swId);
await page.click(`[data-demo-box] .my-item:not(.past):not([data-id="${swId}"])`); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="swap"]'); await settle();
check(swPending === 'pending' && swDeclined === 'declined' && /Declined/.test(swRow) && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-swap): asked (${swPending}), declined by the planner (${swDeclined}, the row says “${swRow}”), another asked; each ticks its step`);
await open('my-time-off');
await page.click('[data-demo-box] [data-my-action="time-off"]'); await settle();
const toFrom = await page.inputValue('[data-demo-box] [data-my-field="from"]').catch(() => '');
await page.fill('[data-demo-box] [data-my-field="reason"]', 'Moving house');
await page.click('[data-demo-box] [data-my-action="send-time-off"]'); await settle();
const toAsked = await page.evaluate(() => document.querySelector('#g-notes').textContent);
await page.click('[data-control="approve"]'); await settle();
const toDone = await page.evaluate(() => document.querySelector('#g-notes').textContent);
check(/^1 waiting · 1 approved/.test(toAsked) && /^0 waiting · 2 approved/.test(toDone) && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-time-off): a request from ${toFrom} (“${toAsked}”), then approved by the planner (“${toDone}”); each ticks its step`);
await open('my-changes');
const ch0 = await page.evaluate(() => ({ text: document.querySelector('[data-demo-box] .my-changes-text')?.textContent ?? '', kinds: [...document.querySelectorAll('[data-demo-box] .my-changes .my-chip')].map((c) => c.textContent) }));
await page.click('[data-demo-box] .my-change[data-id]'); await settle();
const chWas = await page.evaluate(() => document.querySelector('[data-demo-box] .my-sheet .my-change-was')?.textContent ?? '');
await page.click('[data-demo-box] .my-sheet [data-my-action="acknowledge"]'); await settle();
await page.click('[data-demo-box] .my-sheet [data-my-action="close"]'); await settle();
const ch1 = await page.evaluate(() => document.querySelector('[data-demo-box] .my-changes-text')?.textContent ?? '');
await page.click('[data-control="planner-moves-an-event"]'); await settle();
const ch2 = await page.evaluate(() => document.querySelector('[data-demo-box] .my-changes-text')?.textContent ?? '');
await page.click('[data-demo-box] [data-my-action="mark-seen"]'); await settle();
check(/^3 changes/.test(ch0.text) && ch0.kinds.length === 3 && /^Was /.test(chWas) && /^2 changes/.test(ch1) && /^3 changes/.test(ch2) && await tick(1) && await tick(2) && await tick(3),
  `My schedule (my-changes): “${ch0.text}” (${ch0.kinds.join(', ')}); Got it on a moved one (“${chWas}”) leaves “${ch1}”; the planner's move makes “${ch2}”; Mark all seen; each ticks its step`);
check(errors.length === 0, `the My schedule demos raise no errors${errors.length ? ': ' + errors.join(' | ') : ''}`);

// ---- the gallery's own download, and the performance demo's links -------------------------------------
const wasm = (await readdir(join(root, 'browser'))).find((f) => f.endsWith('.wasm'));
const wasmKb = (await stat(join(root, 'browser', wasm))).size / 1024;
// 0.6.0: 1,247 KB (43 demos, the 0.6 rules in the engine and the timeline), plus 2%; 0.6.0 part 2: 1,292 KB at its
// first step (45 demos, richer calendars, the server contract's calendars), plus 2%; 1,471 KB at its end (51 demos:
// assignments, effort, splits, buffers, levelling options and conflict prompts), plus 2%. 0.6.1: 1,529 KB (55 demos:
// the touch model, the touch wording of every step, the four Touch demos and their buttons), plus 1%.
// 0.7.0 part 1, step 1: 1,563 KB (58 demos: the click, hover, date click and range callbacks and their three demos), plus 1%.
// Step 2: 1,627 KB (61 demos: the drag, selection, visible range and resource callbacks, AddResource and the others, and
// the bench pages for bench/timeline.mjs), plus 1%. Step 3: 1,673 KB (64 demos: per-event edit flags, no overlap, areas and
// the rule checks the gallery builds), plus 1%.
// Step 4: 1,710 KB (67 demos: ValidRange, HiddenDays, VisibleHours and the folded axis, and their three demos), plus 1%.
// 0.7.0 part 2, step 1: 1,874 KB (72 demos: Scheduling.Sources, its loader and async fetches, and the five Sources demos), plus 1%.
// Step 2: 1,953 KB (75 demos: ExternalDrag in Scheduling.Sources, event transfer between timelines, the three Drag in demos,
// the item lists and second boxes in the gallery, and the ?bench=drag page), plus 1%.
// Step 3: 2,043 KB (77 demos: Scheduling.Ics, its reader and writer with VTIMEZONE rules of its own (no TimeZoneInfo in the
// download), IcsFeedSource, file pickers and downloads in the gallery, and the two calendar file demos), plus 1%.
// Step 4: 2,096 KB (80 demos: Scheduling.Export's CSV, chart drawing and print layout, the gallery's preview box, and the
// three export demos; the picture's header reuses the timeline's own ticks rather than a second set), plus 1%.
// 0.7.0 part 3, step 1: 2,368 KB (84 demos: Scheduling.Recurrence, its rules, series set and windowed expansion, the ics
// RRULE/EXDATE/RDATE/RECURRENCE-ID reader and writer, series in Scheduling.Sources, the four Repeating demos and the
// ?bench=repeats page), plus 1%.
// 0.8.0 part 1: 3,035 KB (100 demos: Scheduling.Calendar, about 187 KB of its own code (the week, day and month layouts,
// edits, keys and view), its words in ten languages, the ten Calendar demos, the gallery's calendar title bar and view
// switcher, and the ?bench=calendar page), plus 1%.
// 0.8.0 part 2: 3,259 KB (108 demos: the list, year, days, weeks and resource views, sync with a timeline, print pages,
// the drag between a calendar and a timeline, the eight new demos and the bench pages for them), plus 1%.
// 0.9.0: 4,267 KB (120 demos: Scheduling.Assistant (queries, proposals with preview ghosts, the 19 tools and their own small
// JSON) and Scheduling.MySchedule (today, week and month, actions, changes since, time off), their words in ten languages,
// the twelve demos and the ?bench=assistant and ?bench=my pages), plus 1%. The performance demo references neither.
// 0.9.1: 4,386 KB (121 demos: the assistant's proposals and the engine's copy, scheduling and levelling a slice a frame (as
// iterators: about 78 KB of the 119 KB added), the plural forms of the count words in eleven languages, the Plural forms
// demo and the Language choices of three export demos), plus 1%. The performance demo carries none of the slicing.
// 0.9.2: two timelines on a page, the first unmounted: the second still answers a click (?bench=two). Before, the unmount let go
// of whichever timeline was attached, so the second went deaf.
{
  await page.goto(`${base}/?bench=two`);
  await page.waitForSelector('[data-bench-second] .bar', { timeout: 60000 });
  // The second is the one attached (the pointer over it), and the first goes without the pointer crossing it.
  await page.hover('[data-bench-second] .tl-viewport');
  await page.evaluate(() => document.querySelector('#bench-drop-first').click());
  await page.waitForFunction(() => !document.querySelector('[data-bench-first]'), null, { timeout: 5000 }).catch(() => {});
  const bar = await page.$('[data-bench-second] .bar');
  if (bar) await bar.click();
  const status = await page.waitForFunction(() => document.querySelector('#bench-status')?.textContent.startsWith('selected'), null, { timeout: 3000 }).then(() => true, () => false);
  check(status, `two timelines (?bench=two): with the first removed, the second (the one attached) still selects a clicked bar (${await page.textContent('#bench-status')})`);
}
// 0.9.3: the timeline that is not attached hears scrolls made from code and resizes, and calls from C# land on the timeline
// they are for (?bench=two). Before, only the attached timeline reported its scroll and size, so the second, scrolled
// from code while the pointer was over the first, kept its old window (a blank header there, 8 ticks down to 2) and
// kept its wide layout in a narrow box; and the second's summary being off cleared the first's summary row.
{
  await page.goto(`${base}/?bench=two`);
  await page.waitForSelector('[data-bench-second] .bar', { timeout: 60000 });
  await page.waitForTimeout(300);
  // What a timeline shows in its visible time area: header ticks and bars that overlap it.
  const shown = (sel) => page.evaluate((sel) => {
    const v = document.querySelector(`${sel} .tl-viewport`);
    if (!v) return null;
    const r = v.getBoundingClientRect();
    const grid = parseFloat(v.style.getPropertyValue('--tl-grid-width')) || 0;
    const inside = (el) => { const q = el.getBoundingClientRect(); return q.right > r.left + grid && q.left < r.right && q.width > 0; };
    return { left: Math.round(v.scrollLeft), ticks: [...v.querySelectorAll('.tl-header > *')].filter(inside).length, bars: [...v.querySelectorAll('.tl-body .bar')].filter(inside).length };
  }, sel);
  const perfOf = () => page.evaluate(() => ({ cells: (globalThis.__schedPerf?.summaryCells ?? []).length, watched: globalThis.__schedPerf?.watched ?? -1, scrolls: globalThis.__schedPerf?.scrolls ?? 0 }));
  const before = await shown('[data-bench-second]');
  // The first is the attached one (the pointer over it); the buttons are outside both timelines, so it stays attached.
  await page.hover('[data-bench-first] .tl-viewport');
  await page.waitForTimeout(300);
  const cells0 = (await perfOf()).cells;
  await page.click('#bench-goto-second');
  await page.waitForTimeout(1200);
  const went = await shown('[data-bench-second]');
  check(went && went.left > before.left + 200 && went.ticks >= Math.min(before.ticks, 4) && went.bars > 0,
    `two timelines (?bench=two): the second, scrolled from code while the first is attached, renders where it went (left ${before.left} → ${went?.left}, ${before.ticks} → ${went?.ticks} header ticks, ${went?.bars} bars on screen)`);
  await page.click('#bench-zoom-second');
  await page.waitForTimeout(600);
  const cells1 = (await perfOf()).cells;
  check(cells0 > 0 && cells1 === cells0, `two timelines (?bench=two): the first's summary row survives a change in the second, whose summary is off (${cells0} → ${cells1} cell numbers)`);
  await page.click('#bench-narrow-second');
  await page.waitForTimeout(600);
  const narrowText = await page.textContent('#bench-second');
  const narrowClass = await page.evaluate(() => document.querySelector('[data-bench-second] .tl-viewport')?.classList.contains('tl-narrow'));
  await page.click('#bench-narrow-second');
  await page.waitForTimeout(600);
  const wideText = await page.textContent('#bench-second');
  check(narrowText === 'compact' && narrowClass && wideText === 'wide',
    `two timelines (?bench=two): the second, resized while the first is attached, follows its size (380 px: ${narrowText}, back: ${wideText})`);
  // The attached one is reported once per scroll, not twice.
  await page.hover('[data-bench-second] .tl-viewport');
  await page.waitForTimeout(300);
  const s0 = (await perfOf()).scrolls;
  await page.evaluate(() => { const v = document.querySelector('[data-bench-second] .tl-viewport'); v.scrollLeft -= 120; });
  await page.waitForTimeout(400);
  const s1 = (await perfOf()).scrolls;
  check(s1 - s0 === 1, `two timelines (?bench=two): one scroll of the attached timeline is one report (${s1 - s0})`);
  // One of the two unmounted: its listeners go with it, and the other keeps rendering scrolls made from code.
  const watched0 = (await perfOf()).watched;
  await page.hover('[data-bench-first] .tl-viewport');
  await page.evaluate(() => document.querySelector('#bench-drop-first').click());
  await page.waitForFunction(() => !document.querySelector('[data-bench-first]'), null, { timeout: 5000 }).catch(() => {});
  await page.waitForTimeout(300);
  const watched1 = (await perfOf()).watched;
  await page.evaluate(() => { const v = document.querySelector('[data-bench-second] .tl-viewport'); v.scrollTo({ left: 0, top: 0, behavior: 'instant' }); });
  await page.waitForTimeout(600);
  await page.click('#bench-goto-second');
  await page.waitForTimeout(1200);
  const back = await shown('[data-bench-second]');
  check(watched0 === 2 && watched1 === 1 && back?.left > 200 && back.ticks >= 4 && back.bars > 0,
    `two timelines (?bench=two): with the first unmounted, its reports stop (${watched0} → ${watched1} timelines reporting) and the second still renders a scroll from code (left ${back?.left}, ${back?.ticks} ticks, ${back?.bars} bars)`);
}
const GALLERY_BUDGET_KB = 4430;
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
