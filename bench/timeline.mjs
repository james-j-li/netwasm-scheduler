// The stress benchmark: loads the published timeline in Chromium and measures what decides whether a
// WebAssembly scheduler is usable - load, scrolling, dragging, and the engine's own passes.
//
//   dotnet publish src/Scheduling.Web -c Release -o artifacts/web
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery   # 0.7.0: the callback pages
//   node bench/timeline.mjs artifacts/web [resources=1000] [eventsPerResource=20] [gallery=artifacts/gallery]
//   SECTION=sources node bench/timeline.mjs artifacts/web   # 0.9.1: one section alone (names below, at SECTION)
//
// 0.7.0's checks of the callbacks (?bench=callbacks) and the folded time (?bench=timeline&hidden=1) run on the gallery's bench
// pages (src/Scheduling.Gallery/BenchPage.cs), served at /demos/: the performance demo sets no callback, so its
// download carries none of their code.
// 0.7.0 part 3 adds, on the gallery's pages: ?bench=repeats (a never-ending daily series on each of 200 rows scrolled
// through five years; the recurring chooser by touch on a Pixel 7), ?bench=timeline&zone=Europe/Stockholm (20,000 events
// kept in UTC: a scroll and drags across the 23-hour day) and ?bench=timeline&locale=ar (right to left: a scroll, drags to
// the left, and a drag and a swipe by touch on a Pixel 7).
//
// Needs the playwright package (NODE_PATH=$(npm root -g) if it is installed globally).
// Frame times come from requestAnimationFrame in headless Chromium: compare runs on one machine;
// a laptop with a GPU will do better than a CI container.
import { createServer } from 'node:http';
import { readFile, stat, readdir } from 'node:fs/promises';
import { extname, join } from 'node:path';
import { createRequire } from 'node:module';
import os from 'node:os';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const root = process.argv[2] ?? 'artifacts/web';
const resources = Number(process.argv[3] ?? 1000);
const perResource = Number(process.argv[4] ?? 20);
const galleryRoot = process.argv[5] ?? 'artifacts/gallery';
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };

const exists = async (p) => { try { return (await stat(p)).isFile(); } catch { return false; } };
const server = createServer(async (req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (path.endsWith('/')) path += 'index.html';
  const file = path.startsWith('/demos/') ? join(galleryRoot, path.slice(6)) : join(root, path);
  if (!(await exists(file))) { res.writeHead(404).end(); return; }
  res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(await readFile(file));
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}`;

// ---- helpers ------------------------------------------------------------------------------------
const stats = (xs) => {
  const s = [...xs].sort((a, b) => a - b);
  const at = (q) => s[Math.min(s.length - 1, Math.floor(q * s.length))];
  const avg = s.reduce((a, b) => a + b, 0) / s.length;
  return { n: s.length, avg, p50: at(0.5), p95: at(0.95), max: s[s.length - 1], over33: s.filter((x) => x > 33.4).length };
};
const ms = (x) => (x === undefined ? '-' : x.toFixed(1));
const row = (name, s) => `${name.padEnd(34)} avg ${ms(s.avg).padStart(6)}  p50 ${ms(s.p50).padStart(6)}  p95 ${ms(s.p95).padStart(6)}  max ${ms(s.max).padStart(6)}  >33ms ${String(s.over33).padStart(3)}/${s.n}`;

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
// 0.9.3: CLOCK=2027-01-09T13:30:00 fixes the main page's clock (Date only; timers run), to prove a check at any day and hour.
if (process.env.CLOCK) await page.clock.setFixedTime(new Date(process.env.CLOCK));
const errors = [];
page.on('pageerror', (e) => errors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });

// SECTION=name[,name] runs only those sections: main (the performance demo: load, scrolls, drags, editing, the grid,
// the phone; everything up to the gallery's pages), callbacks, hidden, sources, drag, repeats, zones, rtl. 0.9.1.
const SECTION = process.env.SECTION ?? '';
const want = (name) => !SECTION || SECTION.split(',').includes(name);
const results = {};
const lines0 = []; // extra report lines (minimap, summary, histograms)
const checks = [];
const check = (ok, what) => { checks.push(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) process.exitCode = 1; };
let load, wasmSize, weeksBars, criticalText, criticalMs, sortMs, foldFrames;
// The main page's sections stay at the top level of the file (not indented) inside this block.
if (want('main')) {
// ---- load ---------------------------------------------------------------------------------------
// The main runs use the timeline's defaults (0.4's one Name column: ?grid=0); the rich run and the grid
// section below use the demo's grid of four columns.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&grid=0`);
await page.waitForSelector('.bar', { timeout: 120000 });
load = await page.evaluate(() => {
  const at = (name) => performance.getEntriesByName(name)[0]?.startTime;
  return { boot: at('sched:boot'), data: at('sched:data'), mounted: at('sched:mounted'), firstBar: performance.now(), perf: { ...window.__schedPerf } };
});
// A right-click on a bar straight after the first bars appear opens the host's menu and selects the bar.
// (Until 0.6 it was swallowed for the first 700 ms after navigation, which a Release build is well inside.)
const firstMenu = await (async () => {
  const b = await page.evaluate(() => {
    const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
    const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
    const r = [...document.querySelectorAll('.bar')].map((x) => x.getBoundingClientRect())
      .find((r) => r.width > 20 && r.left > pane + 10 && r.right < vp.right - 10 && r.top > vp.top + 60 && r.bottom < vp.bottom - 10);
    return r ? { x: r.left + Math.min(r.width / 2, 40), y: r.top + r.height / 2, at: performance.now() } : null;
  });
  if (!b) return { ok: false, selected: false, at: -1 };
  await page.mouse.click(b.x, b.y, { button: 'right' });
  const ok = await page.waitForSelector('.ctx-menu', { timeout: 3000 }).then(() => true, () => false);
  const selected = await page.evaluate(() => !!document.querySelector('.bar.selected'));
  await page.keyboard.press('Escape');
  await page.waitForTimeout(100);
  await page.keyboard.press('Escape');
  await page.waitForTimeout(100);
  return { ok, selected, at: b.at };
})();
const wasmBytes = (await readdir(join(root, 'browser'))).filter((f) => f.endsWith('.wasm'));
wasmSize = (await stat(join(root, 'browser', wasmBytes[0]))).size;

// Records every frame while `act` runs in the page, plus long tasks and DOM churn in the bar layer.
async function frames(act, args) {
  return page.evaluate(async ([actSource, args]) => {
    const act = new Function('args', `return (${actSource})(args)`);
    const times = [];
    let longTasks = 0;
    const lt = new PerformanceObserver((l) => { longTasks += l.getEntries().length; });
    lt.observe({ entryTypes: ['longtask'] });
    let added = 0;
    const mo = new MutationObserver((ms) => { for (const m of ms) added += m.addedNodes.length; });
    mo.observe(document.querySelector('.tl-body'), { childList: true, subtree: true });
    const before = window.__schedPerf.barsCalls ?? 0;
    const beforeMs = window.__schedPerf.barsMsTotal ?? 0;
    let running = true;
    let last = performance.now();
    const tick = (t) => { times.push(t - last); last = t; if (running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { last = t; requestAnimationFrame(tick); });
    await act(args);
    running = false;
    await new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)));
    lt.disconnect();
    mo.disconnect();
    return {
      times: times.slice(1),
      longTasks,
      added,
      rerenders: (window.__schedPerf.barsCalls ?? 0) - before,
      csharpMs: (window.__schedPerf.barsMsTotal ?? 0) - beforeMs,
    };
  }, [act.toString(), args]);
}

// Scrolls the timeline by (dx, dy) every frame for n frames, as a fast trackpad fling would.
const scrollAct = async ([dx, dy, n]) => {
  const vp = document.querySelector('.tl-viewport');
  for (let i = 0; i < n; i++) {
    await new Promise((r) => requestAnimationFrame(r));
    vp.scrollLeft += dx;
    vp.scrollTop += dy;
  }
};

async function scrollRun(name, dx, dy, n = 240, from = [0, 0]) {
  // Every run starts at a fixed place inside the data, not wherever the previous run stopped.
  await page.evaluate(([l, t]) => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = l; vp.scrollTop = t; }, from);
  await page.waitForTimeout(200);
  const r = await frames(scrollAct, [dx, dy, n]);
  results[name] = { ...stats(r.times), longTasks: r.longTasks, added: r.added, rerenders: r.rerenders, csharpMs: r.csharpMs };
  return r;
}

const zoom = async (name) => {
  await page.click(`[data-zoom=${name}]`);
  await page.waitForTimeout(300);
  await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 0; });
  await page.waitForTimeout(200);
};

// ---- scrolling at each zoom ----------------------------------------------------------------------
await zoom('Days');
await scrollRun('scroll down, Days (60 px/frame)', 0, 60);
await scrollRun('scroll right, Days (80 px/frame)', 80, 0);
await scrollRun('scroll diagonal, Days', 40, 50, 240, [0, 2000]);
await zoom('Hours');
await scrollRun('scroll right, Hours (120 px/frame)', 120, 0, 240, [0, 3000]);
await zoom('Weeks');
await scrollRun('scroll down, Weeks (60 px/frame)', 0, 60);
weeksBars = await page.evaluate(() => ({ dom: document.querySelectorAll('.bar').length, canvas: window.__schedPerf.overviewBars, drawMs: window.__schedPerf.overviewDrawMs, diamonds: window.__schedPerf.overviewDiamondsSeen ?? 0, done: window.__schedPerf.overviewDoneSeen ?? 0 }));
await zoom('Days');

// ---- dragging -------------------------------------------------------------------------------------
// The gesture is driven from Node (real pointer events) while a frame recorder runs in the page.
async function gesture(name, toDx, toDy, mode, count = 8, pick = '.bar', at = [300, 800], minWidth = 60) {
  const before = (await page.evaluate(() => window.__schedPerf.drops.length));
  const all = [];
  const engine = [];
  for (let i = 0; i < count; i++) {
    // Rows grow with their lanes, so a screen may hold no bar that suits: look a little further down.
    let box = null;
    for (let tries = 0; !box && tries < 20; tries++) {
      await page.evaluate(([i, t, at]) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = at[1] + i * 1200 + t * 400; vp.scrollLeft = at[0] + i * 150; }, [i, tries, at]);
      await page.waitForTimeout(150);
      box = await page.evaluate(([i, pick, minWidth]) => {
        const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
        // Clear of the grid pane, whatever its width (four columns in the rich run).
        const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
        const bars = [...document.querySelectorAll(pick)].map((b) => b.getBoundingClientRect())
          .filter((r) => r.width > minWidth && r.left > Math.max(vp.left + 300, pane + 80) && r.right < vp.right - 300 && r.top > vp.top + 140 && r.bottom < vp.bottom - 140);
        if (!bars.length) return null;
        const r = bars[(i * 7) % bars.length];
        return { x: r.left, y: r.top + r.height / 2, w: r.width };
      }, [i, pick, minWidth]);
    }
    if (!box) throw new Error(`${name}: no bar to drag`);
    const sx = mode === 'resize' ? box.x + box.w - 3 : box.x + Math.min(20, box.w / 2);
    await page.evaluate(() => {
      window.__rec = { times: [], running: true, last: performance.now() };
      const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
      requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
    });
    await page.mouse.move(sx, box.y);
    await page.mouse.down();
    await page.mouse.move(sx + toDx, box.y + toDy, { steps: 30 });
    await page.mouse.up();
    await page.waitForTimeout(120);
    const t = await page.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); });
    all.push(...t);
    engine.push(await page.evaluate(() => ({ engine: window.__schedPerf.lastEngineMs, render: window.__schedPerf.lastRenderMs, changed: window.__schedPerf.lastChanged })));
  }
  const drops = await page.evaluate((b) => window.__schedPerf.drops.slice(b), before);
  results[name] = {
    ...stats(all),
    dropHandler: stats(drops.map((d) => d.handler)),
    dropToFrame: stats(drops.map((d) => d.toNextFrame)),
    engine: stats(engine.map((e) => e.engine)),
    render: stats(engine.map((e) => e.render)),
    changed: engine.reduce((a, e) => a + e.changed, 0) / engine.length,
    drops: drops.length,
  };
}

await gesture('drag sideways (move in time)', 220, 0, 'move');
await gesture('drag down 3 rows (other resource)', 90, 108, 'move');
await gesture('resize (drag right edge)', 160, 0, 'resize');

// ---- critical path ---------------------------------------------------------------------------------
await page.click('#toggle-critical');
await page.waitForSelector('.bar.critical, .bar.noncritical');
criticalText = await page.textContent('.critical-note');
criticalMs = Number(/computed in ([\d.]+) ms/.exec(criticalText)?.[1]);
await gesture('drag with critical path shown', 220, 0, 'move', 4);

/**
 * Find scrolls smoothly, and a smooth scroll can pause and go on: arm() before pressing Enter, then
 * scrolled() waits for its scrollend before a check aims at a bar.
 */
const arm = () => page.evaluate(() => {
  window.__scrollEnded = false;
  document.querySelector('.tl-viewport').addEventListener('scrollend', () => { window.__scrollEnded = true; }, { once: true });
});
const scrolled = () => page.waitForFunction(() => window.__scrollEnded, null, { timeout: 4000 }).catch(() => {});

// ---- correctness checks (the benchmark fails rather than measure a broken page) ----------------------
await page.click('#toggle-critical');
await zoom('Days');
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 4000; vp.scrollTop = 3000; });
await page.waitForTimeout(200);
const names = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const label = [...document.querySelectorAll('.tl-row-label')].map((e) => e.getBoundingClientRect()).find((r) => r.top > vp.top + 60);
  return { left: label?.left, vpLeft: vp.left };
});
check(names.left !== undefined && Math.abs(names.left - names.vpLeft) < 2, 'resource names stay pinned on the left after scrolling right');
// The canvases follow the theme: a dark class on the page redraws them with the dark colours, at once.
await zoom('Weeks');
const themed = await page.evaluate(async () => {
  const frame = () => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)));
  const before = window.__schedPerf.themeRepaints ?? 0;
  document.documentElement.classList.add('dark');
  await frame();
  const dark = window.__schedPerf.themeRepaints ?? 0;
  document.documentElement.classList.remove('dark');
  await frame();
  return { before, dark, light: window.__schedPerf.themeRepaints ?? 0 };
});
await zoom('Days');
check(themed.dark === themed.before + 1 && themed.light === themed.dark + 1, `the canvases are drawn again when the page's theme class changes (${themed.before} → ${themed.dark} → ${themed.light} repaints)`);
check(firstMenu.ok && firstMenu.selected, `a right-click on a bar ${firstMenu.at.toFixed(0)} ms after navigation (as soon as the first bars appear) opens the host's menu and selects the bar`);
check(weeksBars.dom === 0 && weeksBars.canvas > 50, `Weeks zoom draws its bars on a canvas (${weeksBars.canvas} drawn, ${weeksBars.dom} elements)`);
check(weeksBars.diamonds > 0 && weeksBars.done > 0, `the Weeks canvas draws milestones as diamonds and progress as a darker part (${weeksBars.diamonds} diamonds and ${weeksBars.done} progress fills drawn while scrolling)`);
// 0.5.0: 888 KB after the size work (hand-written formatting, wasm-opt switches), plus 3% (915 KB); the
// gallery is its own app since 0.6 (890 KB without it). 0.6.0: 931 KB with the four link types,
// constraints, deadlines, pins, backward and ALAP scheduling (engine +21 KB, timeline +13 KB), plus 1%. 0.6.0 part 2:
// 978 KB with assignments, effort, splits, buffers and levelling options (cut from 997 KB: no Math.Round(x, 2), insertion
// sorts, arrays for splits, bar styles made in the model; the conflict prompts are left out unless OnConflict is set),
// plus 1%. 0.6.1: 991 KB with the touch model (long press, handles and dots, edge scrolling, selection mode, touch
// actions, the compact grid; cut from 999 KB: the demo's menu calls the plain API, not RunTouchAction, and its
// selection bar is one button), plus about 0.7% to stay under 1,000 KB. 0.7.0 part 3: 982.5 KB after the headroom cuts
// (hand-written sorts instead of List.Sort/Array.Sort: 11.4 KB; no enum ToString, ToLowerInvariant or format strings: 4.5 KB),
// plus 1%. 0.9.4: 918 KB (939,849 bytes; 938 KB in 0.9.3) after the English words went to UTF-8, the interpolated-string
// handler and culture lookups left, and a calendar's zone code became pay-for-play, plus 1%.
const WASM_BUDGET_KB = 927;
check(wasmSize / 1024 <= WASM_BUDGET_KB, `the WebAssembly download is within its budget (${(wasmSize / 1024).toFixed(0)} KB of ${WASM_BUDGET_KB} KB)`);
// Lines default to Focus (only the selected and hovered events' chains); All draws every line on screen.
const pathSegments = (selector) => page.evaluate((sel) => (document.querySelector(sel)?.getAttribute('d') ?? '').split('M').length - 1, selector);
const focusIdle = await pathSegments('.tl-dep:not(.selected)');
await page.click('[data-deps=All]');
await page.waitForTimeout(150);
const deps = await pathSegments('.tl-dep:not(.selected)');
check(focusIdle === 0 && deps > 50, `dependency lines: none by default with nothing selected or hovered (${focusIdle}), every line on screen in All mode at Days zoom (${deps} path segments)`);
await page.click('[data-deps=Focus]');
await page.waitForTimeout(100);
const target = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const bars = [...document.querySelectorAll('.bar')].filter((b) => { const r = b.getBoundingClientRect(); return r.width > 50 && r.left > vp.left + 300 && r.right < vp.right - 300 && r.top > vp.top + 150 && r.bottom < vp.bottom - 150; });
  const b = bars[0]; const r = b.getBoundingClientRect();
  return { id: b.dataset.id, x: r.left, y: r.top };
});
await page.mouse.move(target.x + 10, target.y + 12);
await page.mouse.down();
// +1 day, and down by one single-lane row: the bar must end up inside the row under the pointer. Rows
// grow with their lanes, so where in that row depends on which lane is free.
// Bars glide after an edit; positions are read once every animation has finished.
// The glide starts in the frame after the edit, so let two frames pass before asking whether it is over.
const settle = async () => {
  await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'), null, { timeout: 5000 });
};
const dropY = target.y + 12 + 36;
const rowUnder = await page.evaluate((y) => {
  const r = [...document.querySelectorAll('.tl-row-label')].map((e) => e.getBoundingClientRect()).find((r) => r.top <= y && y < r.bottom);
  return r && { top: r.top, bottom: r.bottom };
}, dropY);
await page.mouse.move(target.x + 10 + 144, dropY, { steps: 10 });
await page.mouse.up();
await page.waitForTimeout(150);
const flipped = await page.evaluate(() => (window.__schedPerf.lastFlip?.moved ?? 0) >= 1);
await settle();
const moved = await page.evaluate((id) => { const r = document.querySelector(`.bar[data-id="${id}"]`).getBoundingClientRect(); return { x: r.left, y: r.top, bottom: r.bottom }; }, target.id);
check(Math.abs(moved.x - target.x - 144) < 1, `a drop lands at the time it was dropped (moved ${(moved.x - target.x).toFixed(0)} px; expected 144)`);
check(rowUnder && moved.y >= rowUnder.top && moved.bottom <= rowUnder.bottom, `a drop lands in the row it was dropped on (bar ${moved.y.toFixed(0)}-${moved.bottom.toFixed(0)}, row ${rowUnder?.top.toFixed(0)}-${rowUnder?.bottom.toFixed(0)})`);
check(/\d+ events? changed/.test(await page.textContent('#last-action')), 'the drop is reported with what it changed');
const barAt = (id) => page.evaluate((id) => { const b = document.querySelector(`.bar[data-id="${id}"]`); if (!b) return null; const r = b.getBoundingClientRect(); return { x: r.left, y: r.top }; }, id);
await page.keyboard.press('Control+z');
check(flipped, 'an edit animates: bars glide from where they were');
await settle();
const undone = await barAt(target.id);
check(undone && Math.abs(undone.x - target.x) < 1 && Math.abs(undone.y - target.y) < 1, `Ctrl+Z puts the bar back (at ${undone?.x.toFixed(0)}, ${undone?.y.toFixed(0)}; was ${target.x.toFixed(0)}, ${target.y.toFixed(0)})`);
await page.keyboard.press('Control+Shift+z');
await settle();
const redone = await barAt(target.id);
check(redone && Math.abs(redone.x - moved.x) < 1 && Math.abs(redone.y - moved.y) < 1, 'Ctrl+Shift+Z moves it again');

// A selected bar scrolled under the names column stays under it.
await page.mouse.click(moved.x + 6, moved.y + 12);
await page.waitForTimeout(150);
const underNames = await page.evaluate((id) => {
  const vp = document.querySelector('.tl-viewport');
  const bar = document.querySelector(`.bar[data-id="${id}"]`);
  if (!bar?.classList.contains('selected')) return 'not selected';
  vp.scrollLeft += bar.getBoundingClientRect().left - vp.getBoundingClientRect().left - 60;
  const r = document.querySelector(`.bar[data-id="${id}"]`).getBoundingClientRect();
  const hit = document.elementFromPoint(vp.getBoundingClientRect().left + 100, r.top + 12);
  return hit?.closest('.tl-labels') ? 'names on top' : hit?.className ?? 'nothing';
}, target.id);
check(underNames === 'names on top', `a selected bar scrolled under the names column stays under it (${underNames})`);

const overlapping = async () => Number((/([\d,]+) overlapping/.exec(await page.textContent('.stats'))?.[1] ?? 'NaN').replaceAll(',', ''));
const overlapsBefore = await overlapping();
const levelT0 = Date.now();
await page.click('#level');
await page.waitForFunction(() => /Levelled/.test(document.querySelector('#last-action').textContent));
const levelMs = await page.evaluate(() => window.__schedPerf.lastEngineMs);
check(await overlapping() === 0, `Level leaves nothing overlapping (was ${overlapsBefore.toLocaleString('en')}; engine ${levelMs.toFixed(0)} ms, click to done ${Date.now() - levelT0} ms)`);
await page.keyboard.press('Control+z');
await page.waitForTimeout(200);
check(await overlapping() === overlapsBefore, 'one Ctrl+Z takes the levelling back');
await settle();

// ---- the keyboard, find, the hover card, Ctrl+wheel zoom, reduced motion ------------------------------
// x in body pixels (the bar's own left), so that a move that scrolls it into view does not count as moving it.
const selectedBar = () => page.evaluate(() => {
  const b = document.querySelector('.bar.selected');
  if (!b) return null;
  return { id: b.dataset.id, x: b.offsetLeft, name: b.getAttribute('aria-label') };
});
await page.evaluate(() => document.querySelector('.tl-viewport').focus());
await page.keyboard.press('Escape');
await page.keyboard.press('ArrowRight'); // nothing selected: selects the first event on screen
await page.waitForFunction(() => document.querySelector('.bar.selected'));
const k0 = await selectedBar();
await page.keyboard.press('ArrowRight'); // Days zoom: one hour, 6 px
await settle();
const k1 = await selectedBar();
await page.keyboard.press('Shift+ArrowRight'); // a day, 144 px
await settle();
const k2 = await selectedBar();
const hourMoved = k1 && k1.id === k0.id && k1.x > k0.x;
check(hourMoved && k2.x - k1.x >= 144 - 1, `arrow keys move the selected event (→ ${(k1.x - k0.x).toFixed(0)} px, Shift+→ ${(k2.x - k1.x).toFixed(0)} px)`);
await page.keyboard.press('Control+z');
await page.keyboard.press('Control+z');
await settle();
check(Math.abs((await selectedBar()).x - k0.x) < 1, 'two Ctrl+Z take both key moves back');
await page.keyboard.press('Escape');
check(!(await selectedBar()), 'Escape lets go of the selection');

await arm();
await page.fill('#find', 'Job 777 ');
await page.press('#find', 'Enter');
await page.waitForFunction(() => document.querySelector('.bar.selected')?.getAttribute('aria-label')?.startsWith('Job 777 '), null, { timeout: 5000 });
await page.waitForFunction(() => document.querySelector('.bar.tl-pulse'), null, { timeout: 5000 });
check(true, 'find reveals the event: scrolled to, selected, pulsing');
await settle();
await scrolled();

const hoverOn = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.bar')].find((b) => { const r = b.getBoundingClientRect(); return r.width > 40 && r.left > vp.left + 240 && r.right < vp.right - 40 && r.top > vp.top + 60 && r.bottom < vp.bottom - 40; });
  const r = b.getBoundingClientRect();
  return { x: r.left + Math.min(20, r.width / 2), y: r.top + 12, name: b.getAttribute('aria-label') };
});
await page.mouse.move(hoverOn.x, hoverOn.y, { steps: 2 });
await page.waitForFunction(() => document.querySelector('.tl-card.open'), null, { timeout: 3000 });
const card = await page.evaluate(() => { const c = document.querySelector('.tl-card'); return { text: c.textContent, opacity: getComputedStyle(c).opacity }; });
await page.waitForTimeout(250);
check(card.text.startsWith(hoverOn.name) && /h of work/.test(card.text), `hovering a bar opens its card (“${card.text.slice(0, 60)}…”)`);

// Ctrl+wheel zooms in about the pointer: the time under it stays under it.
const timeAt = (x) => page.evaluate((x) => { const b = document.querySelector('.tl-body'); return (x - b.getBoundingClientRect().left) / Number(b.dataset.pxPerHour); }, x);
const hoursBefore = await timeAt(hoverOn.x);
await page.keyboard.down('Control');
await page.mouse.wheel(0, -120);
await page.keyboard.up('Control');
await page.waitForFunction(() => Number(document.querySelector('.tl-body').dataset.pxPerHour) > 6, null, { timeout: 3000 });
await page.waitForTimeout(100);
const hoursAfter = await timeAt(hoverOn.x);
const wheelScale = await page.evaluate(() => ({ pph: Number(document.querySelector('.tl-body').dataset.pxPerHour), pressed: document.querySelectorAll('[data-zoom][aria-pressed=true]').length }));
check(Math.abs(hoursAfter - hoursBefore) * wheelScale.pph < 1.5 && Math.abs(wheelScale.pph - 6 * Math.pow(1.15, 1.2)) < 0.05 && wheelScale.pressed === 0,
  `Ctrl+wheel zooms smoothly about the pointer: one notch x1.18 (6 → ${wheelScale.pph.toFixed(2)} px/h, between presets), the time under it stays within a pixel (${hoursBefore.toFixed(2)} h → ${hoursAfter.toFixed(2)} h)`);
await zoom('Days');
await settle();

const endFlag = await page.textContent('.tl-flag.end');
check(/^Ends \w{3} \d+ \w{3} \d\d:\d\d$/.test(endFlag), `the project end is marked (“${endFlag}”)`);

// With reduced motion, nothing animates.
await page.emulateMedia({ reducedMotion: 'reduce' });
await page.evaluate(() => document.querySelector('.tl-viewport').focus());
await page.keyboard.press('ArrowRight');
await page.waitForFunction(() => document.querySelector('.bar.selected'));
await page.keyboard.press('ArrowRight');
await page.waitForTimeout(30);
const running = await page.evaluate(() => document.getAnimations().filter((a) => a.playState === 'running').length);
check(running === 0, `reduced motion: an edit animates nothing (${running} running)`);
await page.emulateMedia({ reducedMotion: 'no-preference' });

// ---- editing: focus lines, create, rename, delete, the left edge, read-only, the veto, the hooks ----
const eventCount = async () => Number((/([\d,]+) events/.exec(await page.textContent('.stats'))?.[1] ?? 'NaN').replaceAll(',', ''));
const lastAction = () => page.textContent('#last-action');
const focusTimeline = () => page.evaluate(() => document.querySelector('.tl-viewport').focus());
const openView = async (id) => {
  await page.click('#view-menu');
  await page.click(`#${id}`);
  await page.click('#view-menu');
  await page.waitForTimeout(100);
};
/** A bar well inside the screen, optionally on a row whose name starts with `row`, at least `minWidth` wide. */
const findBar = (minWidth, row = '') => page.evaluate(([minWidth, row]) => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.tl-row .bar')].find((b) => {
    const r = b.getBoundingClientRect();
    return r.width > minWidth && r.left > vp.left + 260 && r.right < vp.right - 60 && r.top > vp.top + 70 && r.bottom < vp.bottom - 40
      && b.closest('.tl-row').getAttribute('aria-label').startsWith(row);
  });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { id: b.dataset.id, name: b.getAttribute('aria-label'), x: r.left, y: r.top, w: r.width, h: r.height, right: r.right };
}, [minWidth, row]);
const barBox = (id) => page.evaluate((id) => { const b = document.querySelector(`.bar[data-id="${id}"]`); if (!b) return null; const r = b.getBoundingClientRect(); return { x: r.left, right: r.right, y: r.top, name: b.getAttribute('aria-label') }; }, id);

// Focus mode: selecting draws the event's chain; hovering another draws its chain too.
await page.mouse.move(5, 5);
await arm();
await page.fill('#find', 'Job 777 · Build');
await page.press('#find', 'Enter');
await page.waitForFunction(() => document.querySelector('.bar.selected')?.getAttribute('aria-label') === 'Job 777 · Build', null, { timeout: 5000 });
await settle();
await scrolled();
const chain = await pathSegments('.tl-dep.selected');
const other = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.bar:not(.selected):not(.linked)')].find((b) => {
    const r = b.getBoundingClientRect();
    return r.width > 30 && r.left > vp.left + 260 && r.right < vp.right - 40 && r.top > vp.top + 70 && r.bottom < vp.bottom - 40 && /waits for|wait for it/.test(b.dataset.tip);
  });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { x: r.left + Math.min(20, r.width / 2), y: r.top + r.height / 2 };
});
let hovered = 0;
if (other) {
  await page.mouse.move(other.x, other.y, { steps: 2 });
  await page.waitForFunction(() => (document.querySelector('.tl-dep:not(.selected)')?.getAttribute('d') ?? '') !== '', null, { timeout: 3000 }).catch(() => {});
  hovered = await pathSegments('.tl-dep:not(.selected)');
}
check(chain >= 6 && hovered >= 2, `Focus lines: the selected event's chain (${chain / 2} links) and the hovered event's (${hovered / 2})`);
await page.mouse.move(5, 5);
await page.keyboard.press('Escape');

// Create: a drag across empty space at Days zoom draws a new event, selected.
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 2400; vp.scrollTop = 1500; });
await page.waitForTimeout(250);
const empty = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  for (const row of document.querySelectorAll('.tl-row')) {
    const r = row.getBoundingClientRect();
    if (r.top < vp.top + 80 || r.bottom > vp.bottom - 30) continue;
    const y = r.top + 18;
    for (let x = vp.left + 300; x < vp.right - 200; x += 20) {
      let clear = true;
      for (let dx = -10; dx <= 110 && clear; dx += 6) {
        const el = document.elementFromPoint(x + dx, y);
        clear = el?.closest('.tl-row') === row && !el.closest('.bar');
      }
      if (clear) return { x, y, row: row.getAttribute('aria-label') };
    }
  }
  return null;
});
const before = await eventCount();
await page.mouse.move(empty.x, empty.y);
await page.mouse.down();
await page.mouse.move(empty.x + 72, empty.y, { steps: 8 });
const ghostShown = await page.evaluate(() => !!document.querySelector('.tl-new'));
await page.mouse.up();
await page.waitForFunction(() => document.querySelector('.bar.selected')?.getAttribute('aria-label') === 'New event', null, { timeout: 5000 }).catch(() => {});
await settle();
const created = await page.evaluate(() => { const b = document.querySelector('.bar.selected'); return b && { id: b.dataset.id, name: b.getAttribute('aria-label'), row: b.closest('.tl-row').getAttribute('aria-label') }; });
check(ghostShown && created?.name === 'New event' && created.row === empty.row && await eventCount() === before + 1,
  `a drag across empty space creates an event there, selected (${created?.name} on ${created?.row}; ${before.toLocaleString('en')} → ${(await eventCount()).toLocaleString('en')} events)`);

// Rename in place: F2, type, Enter.
await page.keyboard.press('F2');
await page.waitForSelector('.tl-rename', { timeout: 3000 });
await page.fill('.tl-rename', 'Renamed by the bench');
await page.keyboard.press('Enter');
await page.waitForFunction((id) => document.querySelector(`.bar[data-id="${id}"]`)?.getAttribute('aria-label') === 'Renamed by the bench', created?.id, { timeout: 3000 }).catch(() => {});
check((await barBox(created?.id))?.name === 'Renamed by the bench' && !(await page.$('.tl-rename')), 'F2 renames in place: Enter keeps the new name');

// Delete, then undo brings it back under the same id; two more undos take the rename and the create back.
await focusTimeline();
await page.keyboard.press('Delete');
await settle();
const deleted = !(await barBox(created?.id)) && await eventCount() === before;
await page.keyboard.press('Control+z');
await settle();
const restored = (await barBox(created?.id))?.name === 'Renamed by the bench' && await eventCount() === before + 1;
await page.keyboard.press('Control+z');
await page.keyboard.press('Control+z');
await settle();
check(deleted && restored && !(await barBox(created?.id)) && await eventCount() === before,
  `Delete removes the event; Ctrl+Z brings it back (same id), two more take the rename and the create back`);

// The left edge: dragged right, the start moves and the end stays.
const edge = await findBar(110);
await page.mouse.move(edge.x + 2, edge.y + edge.h / 2);
await page.mouse.down();
await page.mouse.move(edge.x + 2 + 24, edge.y + edge.h / 2, { steps: 6 });
await page.mouse.up();
await settle();
const edged = await barBox(edge.id);
check(edged && edged.x - edge.x >= 23 && Math.abs(edged.right - edge.right) < 1,
  `dragging the left edge moves the start and keeps the end (start +${(edged?.x - edge.x).toFixed(0)} px, end ${(edged?.right - edge.right).toFixed(1)} px)`);
await page.keyboard.press('Control+z');
await settle();

// Read-only: no drag, no delete, no create; selecting still works.
await openView('toggle-readonly');
const locked = await findBar(60);
await page.mouse.move(locked.x + 20, locked.y + locked.h / 2);
await page.mouse.down();
await page.mouse.move(locked.x + 20 + 144, locked.y + locked.h / 2, { steps: 8 });
await page.mouse.up();
await settle();
const lockedAfter = await barBox(locked.id);
await page.mouse.click(locked.x + 20, locked.y + locked.h / 2);
await page.keyboard.press('Delete');
await page.keyboard.press('F2');
await page.waitForTimeout(150);
const lockedCount = await eventCount();
check(Math.abs(lockedAfter.x - locked.x) < 1 && await barBox(locked.id) && !(await page.$('.tl-rename')) && lockedCount === before
  && (await page.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`).classList.contains('selected'), locked.id)),
  'read-only: dragging, Delete and F2 change nothing; selecting still works');
await openView('toggle-readonly');

// The CanEdit veto: the demo's "Protect QA crews" refuses edits on QA rows; the bar stays and shakes.
await openView('toggle-protect');
let qa = null;
for (let tries = 0; !qa && tries < 30; tries++) {
  await page.evaluate((t) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = t * 600; vp.scrollLeft = 1800 + (t % 5) * 300; }, tries);
  await page.waitForTimeout(150);
  qa = await findBar(50, 'QA');
}
await page.mouse.move(qa.x + 20, qa.y + qa.h / 2);
await page.mouse.down();
await page.mouse.move(qa.x + 20 + 144, qa.y + qa.h / 2, { steps: 8 });
await page.mouse.up();
const vetoShake = await page.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`)?.getAnimations().length ?? 0, qa.id);
await settle();
const qaAfter = await barBox(qa.id);
const vetoText = await lastAction();
check(Math.abs(qaAfter.x - qa.x) < 1 && /^Not allowed: moving/.test(vetoText) && vetoShake > 0, `the CanEdit veto refuses an edit: the bar stays and shakes (“${vetoText.slice(0, 60)}…”)`);
await openView('toggle-protect');

// The context-menu hook: a right-click on a bar opens the host's menu for it (and not the browser's).
const target2 = await findBar(60);
const prevented = await page.evaluate(({ id, x, y }) => {
  const ev = new MouseEvent('contextmenu', { bubbles: true, cancelable: true, clientX: x, clientY: y, button: 2 });
  document.querySelector(`.bar[data-id="${id}"]`).dispatchEvent(ev);
  return ev.defaultPrevented;
}, { id: target2.id, x: target2.x + 10, y: target2.y + 8 });
await page.waitForSelector('.ctx-menu', { timeout: 3000 }).catch(() => {});
const menuTitle = await page.evaluate(() => document.querySelector('.ctx-menu .menu-title')?.textContent);
await page.keyboard.press('Escape');
await page.waitForTimeout(100);
await page.mouse.click(target2.x + 10, target2.y + 8, { button: 'right' });
await page.waitForSelector('.ctx-menu', { timeout: 3000 }).catch(() => {});
const menuSelected = await page.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`)?.classList.contains('selected'), target2.id);
await page.click('#menu-rename');
await page.waitForSelector('.tl-rename', { timeout: 3000 }).catch(() => {});
const renameFromMenu = !!(await page.$('.tl-rename'));
await page.keyboard.press('Escape');
check(prevented && menuTitle === target2.name && menuSelected && renameFromMenu,
  `right-click calls OnContextMenu for the bar and the browser's menu stays shut (“${menuTitle}”; its Rename opens the text box)`);

// The editor hook: Shift+Enter on the selected event asks the host's editor, beside the bar.
await focusTimeline();
await page.keyboard.press('Shift+Enter');
await page.waitForSelector('.editor', { timeout: 3000 }).catch(() => {});
const editorName = await page.evaluate(() => document.querySelector('#editor-name')?.value);
// The editor takes the focus a moment after it opens; Escape before that would go to the timeline.
await page.waitForFunction(() => document.querySelector('.editor')?.contains(document.activeElement), null, { timeout: 2000 }).catch(() => {});
await page.keyboard.press('Escape');
check(editorName === target2.name, `Shift+Enter calls OnEditRequest (the demo's editor opens for “${editorName}”)`);

// Density: rows of 28, 36 or 44 px, and each further lane 23, 28 or 35 px.
const rowHeights = () => page.evaluate(() => [...document.querySelectorAll('.tl-row')].slice(0, 40).map((r) => Math.round(r.getBoundingClientRect().height)));
const fits = (hs, row, lane) => hs.length > 0 && hs.every((h) => h >= row && (h - row) % lane === 0);
await page.click('#view-menu');
await page.click('[data-density=Compact]');
const compact = await rowHeights();
await page.click('[data-density=Comfortable]');
const comfortable = await rowHeights();
await page.click('[data-density=Default]');
await page.click('#view-menu');
const normal = await rowHeights();
check(fits(compact, 28, 23) && fits(normal, 36, 28) && fits(comfortable, 44, 35),
  `density: Compact, Default and Comfortable rows (first heights ${compact[0]} / ${normal[0]} / ${comfortable[0]} px)`);

// ---- phase 2: links, ranges, progress, milestones, selection, clipboard, Edit, pinch ----------------
const depCount = async () => Number((/([\d,]+) dependencies/.exec(await page.textContent('.stats'))?.[1] ?? 'NaN').replaceAll(',', ''));
const bodyRect = () => page.evaluate(() => { const r = document.querySelector('.tl-body').getBoundingClientRect(); return { x: r.left, y: r.top }; });
/** Free stretches of empty row, each on its own row, at least `room` px wide, well inside the screen. */
const emptySpots = (room = 120, want = 3) => page.evaluate(([room, want]) => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const out = [];
  for (const row of document.querySelectorAll('.tl-row')) {
    const r = row.getBoundingClientRect();
    if (r.top < vp.top + 80 || r.bottom > vp.bottom - 40) continue;
    const y = r.top + 18;
    for (let x = vp.left + 320; x < vp.right - room - 80; x += 20) {
      let clear = true;
      for (let dx = -16; dx <= room && clear; dx += 6) {
        const el = document.elementFromPoint(x + dx, y);
        clear = el?.closest('.tl-row') === row && !el.closest('.bar') && !el.closest('.tl-range, .tl-row-range, .tl-deadline');
      }
      if (clear) { out.push({ x, y, row: row.getAttribute('aria-label') }); break; }
    }
    if (out.length >= want) break;
  }
  return out;
}, [room, want]);
const createAt = async (spot, width = 72) => {
  await page.mouse.move(spot.x, spot.y);
  await page.mouse.down();
  await page.mouse.move(spot.x + width, spot.y, { steps: 6 });
  await page.mouse.up();
  await settle();
  return page.evaluate(() => document.querySelector('.bar.selected')?.dataset.id);
};
const center = (id) => page.evaluate((id) => { const b = document.querySelector(`.bar[data-id="${id}"]`); if (!b) return null; const r = b.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2, left: r.left, right: r.right, top: r.top, w: r.width, h: r.height }; }, id);
/** Hovers a bar and returns the centre of its link handle. */
const handleOf = async (id) => {
  const c = await center(id);
  await page.mouse.move(c.x, c.y, { steps: 2 });
  await page.waitForFunction((id) => document.querySelector('.tl-link-handle.open')?.dataset.id === id, id, { timeout: 3000 }).catch(() => {});
  return page.evaluate(() => { const h = document.querySelector('.tl-link-handle.open'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; });
};
/** Drags from `from`'s link handle onto `to`; returns what the bar under the pointer and the pill said before the drop. */
const linkDrag = async (from, to) => {
  const h = await handleOf(from);
  if (!h) return null;
  const c = await center(to);
  await page.mouse.move(h.x, h.y);
  await page.mouse.down();
  await page.mouse.move(c.x, c.y, { steps: 10 });
  const seen = await page.evaluate((to) => ({ cls: document.querySelector(`.bar[data-id="${to}"]`)?.className ?? '', pill: document.querySelector('.tl-pill.open')?.textContent ?? '', guide: !!document.querySelector('.tl-link-guide.open') }), to);
  await page.mouse.up();
  await settle();
  return seen;
};

await page.keyboard.press('Escape');
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 3600; vp.scrollTop = 2400; });
await page.waitForTimeout(250);
const spots = await emptySpots(150, 3);
const events0 = await eventCount();
const deps0 = await depCount();
const a = await createAt(spots[0]);
const b = await createAt({ x: spots[1].x + 60, y: spots[1].y });
check(a && b && a !== b && await eventCount() === events0 + 2, `two events made for the link checks (${a}, ${b} on ${spots[0]?.row} and ${spots[1]?.row})`);

// Link by drag: the dot beside A, dropped on B.
const okSeen = await linkDrag(a, b);
const deps1 = await depCount();
check(okSeen?.guide && /link-ok/.test(okSeen.cls) && deps1 === deps0 + 1 && /waits for/.test(await lastAction()),
  `dragging the link handle onto another event links them (guide shown, target outlined, ${deps0.toLocaleString('en')} → ${deps1.toLocaleString('en')} dependencies: “${(await lastAction()).slice(0, 50)}…”)`);

// The loop refusal: B back onto A would loop; the target says so and nothing is added.
const badSeen = await linkDrag(b, a);
check(/link-bad/.test(badSeen?.cls ?? '') && badSeen.pill === 'Would loop' && await depCount() === deps1,
  `a link that would loop is refused while dragging (“${badSeen?.pill}”, outlined ${/link-bad/.test(badSeen?.cls ?? '') ? 'as refused' : 'wrongly'})`);

// Line selection: a click on the line picks it (thicker, with its lag); Delete unlinks; Ctrl+Z links again.
const ca = await center(a);
await page.mouse.click(ca.x, ca.y);
await settle();
const line = await page.evaluate(() => {
  const d = document.querySelector('.tl-dep.selected')?.getAttribute('d') ?? '';
  let cur = null; let best = null;
  for (const m of d.matchAll(/([MLQ])([-\d.]+),([-\d.]+)(?: ([-\d.]+),([-\d.]+))?/g)) {
    const p = m[1] === 'Q' ? { x: +m[4], y: +m[5] } : { x: +m[2], y: +m[3] };
    if (m[1] === 'L' && cur) { const len = Math.hypot(p.x - cur.x, p.y - cur.y); if (!best || len > best.len) best = { len, x: (p.x + cur.x) / 2, y: (p.y + cur.y) / 2 }; }
    cur = p;
  }
  return best;
});
await page.keyboard.press('Escape');
const br = await bodyRect();
await page.mouse.move(5, 5);
if (line) await page.mouse.click(br.x + line.x, br.y + line.y + 2);
await settle();
const picked = await page.evaluate(() => ({ d: document.querySelector('.tl-dep.picked')?.getAttribute('d') ?? '', chip: getComputedStyle(document.querySelector('.tl-dep-chip')).display }));
await focusTimeline();
await page.keyboard.press('Delete');
await settle();
const deps2 = await depCount();
await page.keyboard.press('Control+z');
await settle();
check(line && picked.d.length > 0 && picked.chip !== 'none' && deps2 === deps1 - 1 && await depCount() === deps1,
  `a click on a line selects it (drawn thicker, lag chip shown); Delete unlinks (${deps1.toLocaleString('en')} → ${deps2.toLocaleString('en')}), Ctrl+Z links again`);
await page.keyboard.press('Escape');

// Progress: the grip on the selected bar, dragged to 60%, and Ctrl+Z.
await page.mouse.click(ca.x, ca.y);
await settle();
const grip = await page.evaluate((id) => { const g = document.querySelector(`.bar[data-id="${id}"] .bar-grip`); if (!g) return null; const r = g.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; }, a);
const barA = await center(a);
if (grip) {
  await page.mouse.move(grip.x, grip.y);
  await page.mouse.down();
  await page.mouse.move(barA.left + barA.w * 0.6, grip.y, { steps: 6 });
  await page.mouse.up();
  await settle();
}
const doneAt = () => page.evaluate((id) => { const d = document.querySelector(`.bar[data-id="${id}"] .bar-done`); return d ? d.style.width : ''; }, a);
const done60 = await doneAt();
await focusTimeline();
await page.keyboard.press('.');
await settle();
const done65 = await doneAt();
await page.keyboard.press('Control+z');
await page.keyboard.press('Control+z');
await settle();
check(grip && done60 === '60%' && done65 === '65%' && (await doneAt()) === '',
  `the progress grip sets percent done in 5% steps (${done60 || 'nothing'}), “.” adds 5% (${done65 || 'nothing'}), two Ctrl+Z take both back`);

// Milestones: Alt+click on empty space makes one (a diamond, selected); it moves but has no width to resize.
await page.keyboard.press('Escape');
const mSpot = (await emptySpots(150, 4))[2] ?? spots[2];
const events2 = await eventCount();
await page.keyboard.down('Alt');
await page.mouse.click(mSpot.x + 40, mSpot.y);
await page.keyboard.up('Alt');
await settle();
const ms0 = await page.evaluate(() => { const b = document.querySelector('.bar.milestone.selected'); if (!b) return null; const r = b.getBoundingClientRect(); return { id: b.dataset.id, x: r.left, y: r.top, w: r.width, h: r.height }; });
if (ms0) {
  await page.mouse.move(ms0.x + ms0.w / 2, ms0.y + ms0.h / 2);
  await page.mouse.down();
  await page.mouse.move(ms0.x + ms0.w / 2 + 144, ms0.y + ms0.h / 2, { steps: 8 });
  await page.mouse.up();
  await settle();
}
// The selected milestone's link dot sits past its diamond (and its ring), and its label starts past the dot.
const msHandle = ms0 && await handleOf(ms0.id);
const msParts = ms0 && await page.evaluate((id) => {
  const b = document.querySelector(`.bar[data-id="${id}"]`);
  const d = b.querySelector('.tl-diamond').getBoundingClientRect();
  const l = b.querySelector('.bar-label').getBoundingClientRect();
  const h = document.querySelector('.tl-link-handle.open')?.getBoundingClientRect();
  return { diamondRight: d.right + 4, labelLeft: l.left, handleLeft: h?.left - 2, handleRight: h?.right + 2 };
}, ms0.id);
check(msHandle && msParts && msParts.handleLeft >= msParts.diamondRight && msParts.labelLeft >= msParts.handleRight,
  `a milestone's link dot clears its ringed diamond and its label starts after the dot (diamond to ${msParts?.diamondRight.toFixed(0)}, dot ${msParts?.handleLeft?.toFixed(0)}-${msParts?.handleRight?.toFixed(0)}, label from ${msParts?.labelLeft.toFixed(0)})`);
const ms1 = ms0 && await center(ms0.id);
check(ms0 && ms0.w === 14 && await eventCount() === events2 + 1 && ms1 && Math.abs(ms1.left - ms0.x - 144) < 2 && ms1.w === 14,
  `Alt+click makes a milestone (a ${ms0?.w}px diamond, selected); dragging moves it (${ms1 ? (ms1.left - ms0.x).toFixed(0) : '-'} px) without resizing it`);
await page.keyboard.press('Control+z');
await page.keyboard.press('Control+z');
await settle();

// Rubber band: Shift+drag over empty space selects every bar it touches; the status says how many.
await page.keyboard.press('Escape');
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 2400; vp.scrollTop = 1500; });
await page.waitForTimeout(250);
const bandFrom = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  for (let y = vp.top + 90; y < vp.bottom - 300; y += 7) {
    for (let x = vp.left + 300; x < vp.left + 600; x += 11) {
      const el = document.elementFromPoint(x, y);
      if (el?.closest('.tl-row') && !el.closest('.bar')) return { x, y };
    }
  }
  return null;
});
// How many bars the box will touch (the data decides: at 5,000 rows this place is sparser).
const bandExpected = await page.evaluate(({ x, y }) => [...document.querySelectorAll('.bar')].map((b) => b.getBoundingClientRect())
  .filter((r) => r.left < x + 420 && r.right > x && r.top < y + 220 && r.bottom > y).length, bandFrom);
await page.mouse.move(bandFrom.x, bandFrom.y);
await page.keyboard.down('Shift');
await page.mouse.down();
await page.mouse.move(bandFrom.x + 420, bandFrom.y + 220, { steps: 10 });
const bandShown = await page.evaluate(() => getComputedStyle(document.querySelector('.tl-band')).display !== 'none');
await page.mouse.up();
await page.keyboard.up('Shift');
await settle();
const bandCount = await page.evaluate(() => document.querySelectorAll('.bar.selected').length);
const bandText = await lastAction();
check(bandShown && bandCount >= 2 && Math.abs(bandCount - bandExpected) <= 1 && new RegExp(`^${bandCount} events selected`).test(bandText),
  `Shift+drag draws a band and selects the bars in it (${bandCount} selected of ${bandExpected} it touches: “${bandText.slice(0, 40)}…”)`);

// Group move: dragging one selected bar moves them all, and one Ctrl+Z puts them all back.
const groupBefore = await page.evaluate(() => [...document.querySelectorAll('.bar.selected')].map((b) => ({ id: b.dataset.id, x: Math.round(b.getBoundingClientRect().left) })));
const lead = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.bar.selected')].find((b) => b.getBoundingClientRect().width > 40 && b.getBoundingClientRect().left > vp.left + 240);
  const r = b.getBoundingClientRect();
  return { x: r.left + 20, y: r.top + r.height / 2 };
});
await page.mouse.move(lead.x, lead.y);
await page.mouse.down();
await page.mouse.move(lead.x + 144, lead.y, { steps: 10 });
await page.mouse.up();
await settle();
const xsNow = () => page.evaluate((ids) => ids.map((id) => Math.round(document.querySelector(`.bar[data-id="${id}"]`)?.getBoundingClientRect().left ?? NaN)), groupBefore.map((g) => g.id));
const groupMoved = await xsNow();
const groupText = await lastAction();
await page.keyboard.press('Control+z');
await settle();
const groupBack = await xsNow();
const shift = groupMoved[0] - groupBefore[0].x;
const allMoved = shift > 100 && groupMoved.every((x, i) => x > groupBefore[i].x);
const allBack = groupBack.every((x, i) => Math.abs(x - groupBefore[i].x) <= 1);
check(allMoved && allBack, `dragging one of ${groupBefore.length} selected bars moves them all (${shift} px: “${groupText.slice(0, 40)}…”); one Ctrl+Z puts every one back`);
await page.keyboard.press('Escape');

// Clipboard: copy A and B (linked), paste at the pointer: two new events, still linked; Ctrl+Z takes it back.
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 3600; vp.scrollTop = 2400; });
await page.waitForTimeout(250);
await page.mouse.click((await center(a)).x, (await center(a)).y);
await page.keyboard.down('Control');
await page.mouse.click((await center(b)).x, (await center(b)).y);
await page.keyboard.up('Control');
await settle();
const pairSelected = await page.evaluate(() => document.querySelectorAll('.bar.selected').length);
await page.keyboard.press('Control+c');
const pasteSpot = (await emptySpots(200, 5)).at(-1);
await page.mouse.move(pasteSpot.x, pasteSpot.y);
const events3 = await eventCount();
const deps3 = await depCount();
await page.keyboard.press('Control+v');
await settle();
const pasted = { events: await eventCount() - events3, deps: await depCount() - deps3, selected: await page.evaluate(() => document.querySelectorAll('.bar.selected').length) };
await page.keyboard.press('Control+z');
await settle();
check(pairSelected === 2 && pasted.events === 2 && pasted.deps === 1 && pasted.selected === 2 && await eventCount() === events3 && await depCount() === deps3,
  `Ctrl+click selects two linked events; Ctrl+C, Ctrl+V pastes ${pasted.events} events with their ${pasted.deps} link, selected; one Ctrl+Z takes the paste back`);

// Edit: the demo's editor saves name, work and percent done through TimelineModel.Edit, which is one undo.
await page.keyboard.press('Escape');
await page.mouse.click((await center(a)).x, (await center(a)).y);
await focusTimeline();
await page.keyboard.press('Shift+Enter');
await page.waitForSelector('.editor', { timeout: 3000 }).catch(() => {});
const wBefore = (await center(a)).w;
await page.fill('#editor-name', 'Edited by the bench');
await page.fill('#editor-work', '20');
await page.fill('#editor-done', '40');
await page.click('#editor-save');
await settle();
const edited = { name: (await barBox(a))?.name, w: (await center(a)).w, done: await doneAt() };
await focusTimeline();
await page.keyboard.press('Control+z');
await settle();
const unedited = { name: (await barBox(a))?.name, w: (await center(a)).w, done: await doneAt() };
check(edited.name === 'Edited by the bench' && edited.w > wBefore && edited.done === '40%' && unedited.name === 'New event' && Math.abs(unedited.w - wBefore) < 1 && unedited.done === '',
  `Edit changes name, work and progress at once (${wBefore.toFixed(0)} → ${edited.w.toFixed(0)} px, ${edited.done} done); one Ctrl+Z takes all three back`);

// Take the bench's own events away again: the two links' events, each one undo per creation.
await page.keyboard.press('Control+z'); // the link
await page.keyboard.press('Control+z'); // B
await page.keyboard.press('Control+z'); // A
await settle();
check(await eventCount() === events0 && await depCount() === deps0, `undo takes the link and both events back (${(await eventCount()).toLocaleString('en')} events, ${(await depCount()).toLocaleString('en')} dependencies)`);

// Ranges: the demo's maintenance stop and Ship-by deadline across every row, a crew's training on its row.
const rangesSeen = new Set();
for (let left = 0; left <= 9600; left += 1200) {
  await page.evaluate((l) => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = l; vp.scrollTop = 0; }, left);
  await page.waitForTimeout(120);
  for (const k of await page.evaluate(() => [
    ...[...document.querySelectorAll('.tl-range')].map(() => 'range'),
    ...[...document.querySelectorAll('.tl-deadline')].map(() => 'deadline'),
    ...[...document.querySelectorAll('.tl-row-range')].map(() => 'row'),
    ...[...document.querySelectorAll('.tl-range-label')].map((l) => 'label:' + l.textContent.trim()),
  ])) rangesSeen.add(k);
}
await page.click('#toggle-ranges');
await page.waitForTimeout(120);
const rangesHidden = await page.evaluate(() => document.querySelectorAll('.tl-range, .tl-deadline, .tl-row-range, .tl-range-label').length);
await page.click('#toggle-ranges');
check(rangesSeen.has('range') && rangesSeen.has('deadline') && rangesSeen.has('row') && [...rangesSeen].some((k) => /^label:Ship by/.test(k)) && rangesHidden === 0,
  `time ranges drawn: a band across every row, a deadline line, a range on one resource's row, header labels (${[...rangesSeen].filter((k) => k.startsWith('label:')).map((k) => k.slice(6)).join(', ')}); the Ranges button hides them`);

// Pinch: two touch points moving apart zoom in about their middle.
const cdp = await page.context().newCDPSession(page);
const vpBox = await page.evaluate(() => { const r = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; });
const pphBefore = await page.evaluate(() => Number(document.querySelector('.tl-body').dataset.pxPerHour));
const touch = (type, d) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x: vpBox.x - d, y: vpBox.y, id: 1 }, { x: vpBox.x + d, y: vpBox.y, id: 2 }] });
await touch('touchStart', 40);
for (let d = 40; d <= 120; d += 8) { await touch('touchMove', d); await page.waitForTimeout(16); }
await touch('touchEnd', 0);
await page.waitForTimeout(300);
const pphAfter = await page.evaluate(() => Number(document.querySelector('.tl-body').dataset.pxPerHour));
check(pphAfter > pphBefore, `a pinch with two fingers zooms in (${pphBefore} → ${pphAfter} px per hour)`);
await zoom('Days');

// ---- navigation: the continuous scale, presets, Fit, snap, a drag between presets, the zoom sweep ----
const MIN_SCALE = 0.055, MAX_SCALE = 480, SPAN = Math.log(MAX_SCALE / MIN_SCALE);
const pph = () => page.evaluate(() => Number(document.querySelector('.tl-body').dataset.pxPerHour));
/** The slider: a whole step 0..1000 on a log scale; returns the scale it stands for. */
const slide = async (v) => {
  await page.evaluate((v) => { const s = document.querySelector('#zoom-slider'); s.value = String(v); s.dispatchEvent(new Event('input', { bubbles: true })); }, v);
  await page.waitForTimeout(150);
  return MIN_SCALE * Math.exp((v / 1000) * SPAN);
};
const sliderFor = (scale) => Math.round((1000 * Math.log(scale / MIN_SCALE)) / SPAN);
// The rule (TimelineModel.UnitsAt): the finest unit whose tick is 40 px (an hour and finer) or 48 px wide.
const UNITS = [['5 min', 5 / 60, 40], ['15 min', 0.25, 40], ['hour', 1, 40], ['3 h', 3, 40], ['6 h', 6, 40], ['day', 24, 48], ['week', 168, 48], ['month', 730.5, 48], ['quarter', 2191.5, 48], ['year', 8766, 48]];
const unitFor = (scale) => UNITS.find(([, h, min]) => h * scale >= min - 1e-6)?.[0] ?? 'year';
/** The minor unit the header shows: from its labels and how wide its ticks are. */
const shownUnit = () => page.evaluate(() => {
  const p = Number(document.querySelector('.tl-body').dataset.pxPerHour);
  const ticks = [...document.querySelectorAll('.tl-tick:not(.major)')];
  const t = ticks[Math.floor(ticks.length / 2)];
  if (!t) return null;
  const label = t.textContent, hours = parseFloat(t.style.width) / p;
  if (/^\d\d:\d\d$/.test(label)) return Math.abs(hours - 5 / 60) < 0.01 ? '5 min' : '15 min';
  if (/^\d\d$/.test(label)) return hours < 2 ? 'hour' : hours < 4 ? '3 h' : '6 h';
  if (/^\w{3} \d{1,2}$/.test(label)) return 'day';
  if (/^(\d+ \w{3}|W\d+)$/.test(label)) return 'week';
  if (/^Q\d/.test(label)) return 'quarter';
  if (/^\w{3}( \d{4})?$/.test(label)) return 'month';
  if (/^\d{4}$/.test(label)) return 'year';
  return label;
});
const unitChecks = [];
for (const target of [480, 120, 30, 40, 8, 3, 0.9, 0.3, 0.12, 0.056]) {
  const v = sliderFor(target);
  const scale = await slide(v);
  const shown = await shownUnit();
  unitChecks.push({ scale: scale.toFixed(3), want: unitFor(scale), shown, actual: (await pph()).toFixed(3) });
}
check(unitChecks.every((u) => u.want === u.shown && Math.abs(Number(u.actual) - Number(u.scale)) < 0.002),
  `the header's unit follows the scale by rule (${unitChecks.map((u) => `${u.actual}: ${u.shown}/${u.want}`).join(', ')})`);

// Presets land on their scale and say so; between them, none is pressed.
const presetScales = { Hours: 40, Days: 6, Weeks: 1.25, Months: 0.165, Quarters: 0.055 };
const presetSeen = [];
for (const [name, scale] of Object.entries(presetScales)) {
  await page.click(`[data-zoom=${name}]`);
  await page.waitForTimeout(250);
  const pressed = await page.evaluate(() => [...document.querySelectorAll('[data-zoom][aria-pressed=true]')].map((b) => b.dataset.zoom).join());
  presetSeen.push({ name, ok: Math.abs((await pph()) - scale) < 1e-9 && pressed === name, unit: await shownUnit() });
}
check(presetSeen.every((p) => p.ok) && presetSeen.map((p) => p.unit).join() === 'hour,day,week,month,quarter',
  `the five presets land on their scales (${presetSeen.map((p) => `${p.name}: ${p.unit}`).join(', ')})`);

// Fit: the whole project across the screen.
await page.click('[data-zoom=Days]');
await page.waitForTimeout(200);
await page.click('#zoom-fit');
await page.waitForTimeout(600);
const fit = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport');
  const p = Number(document.querySelector('.tl-body').dataset.pxPerHour);
  const grid = parseFloat(vp.style.getPropertyValue('--tl-grid-width'));
  const end = new DOMMatrix(getComputedStyle(document.querySelector('.tl-marker.end')).transform).m41;
  return { p, left: vp.scrollLeft, right: vp.scrollLeft + vp.clientWidth - grid, end, start: 8 * p, pressed: document.querySelectorAll('[data-zoom][aria-pressed=true]').length };
});
check(fit.start >= fit.left - 1 && fit.end <= fit.right + 1 && fit.end - fit.start > 0.85 * (fit.right - fit.left) && fit.pressed === 0,
  `Fit glides to the whole project: ${fit.p.toFixed(3)} px/h, start ${fit.start.toFixed(0)} and end ${fit.end.toFixed(0)} inside ${fit.left.toFixed(0)}-${fit.right.toFixed(0)}`);

// Snap follows the scale: 5 minutes when an hour is 120 px or more, 15 at Days and Hours.
const snapAt = async (v) => { await slide(v); return page.evaluate(() => document.querySelector('.tl-body').dataset.snapMinutes); };
const snaps = [await snapAt(sliderFor(150)), await snapAt(sliderFor(40)), await snapAt(sliderFor(7))];
await page.click('[data-zoom=Days]');
await page.waitForTimeout(200);
check(snaps.join() === '5,15,15', `drag snap follows the scale (150 px/h: ${snaps[0]} min, 40: ${snaps[1]}, 7: ${snaps[2]})`);

// A drag between presets lands where it was dropped: a day later, 24 hours' worth of pixels at this scale.
const oddScale = await slide(sliderFor(9.3));
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 1800; vp.scrollLeft = 600; });
await page.waitForTimeout(300);
const oddBar = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.bar:not(.milestone)')].find((b) => { const r = b.getBoundingClientRect(); return r.width > 16 && r.left > vp.left + 260 && r.right < vp.right - 260 && r.top > vp.top + 100 && r.bottom < vp.bottom - 100 ; });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { id: b.dataset.id, x: r.left, y: r.top + r.height / 2 };
});
let oddMoved = null;
if (oddBar) {
  const day = 24 * oddScale;
  await page.mouse.move(oddBar.x + 10, oddBar.y);
  await page.mouse.down();
  await page.mouse.move(oddBar.x + 10 + day, oddBar.y, { steps: 20 });
  await page.mouse.up();
  await settle();
  oddMoved = { dx: (await barBox(oddBar.id)).x - oddBar.x, want: day };
  await page.keyboard.press('Control+z');
  await settle();
}
check(oddMoved && Math.abs(oddMoved.dx - oddMoved.want) < 1.5, `a drag at ${oddScale.toFixed(2)} px/h (between presets) lands a day later (${oddMoved?.dx.toFixed(1)} px; expected ${oddMoved?.want.toFixed(1)})`);

/** A continuous Ctrl+wheel zoom: one wheel event a frame, out from Hours to Quarters, then back in. */
const sweepAct = async ([frames, delta]) => {
  const vp = document.querySelector('.tl-viewport');
  const r = vp.getBoundingClientRect();
  const at = { clientX: r.left + r.width * 0.6, clientY: r.top + r.height / 2 };
  for (let i = 0; i < 2 * frames; i++) {
    await new Promise((res) => requestAnimationFrame(res));
    vp.dispatchEvent(new WheelEvent('wheel', { deltaY: i < frames ? delta : -delta, ctrlKey: true, bubbles: true, cancelable: true, ...at }));
  }
};
await page.click('[data-zoom=Hours]');
await page.waitForTimeout(300);
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 600; });
await page.waitForTimeout(200);
const sweepFrames = 90;
// x1.15 per 100 of delta: Hours (40) to Quarters (0.055) is a factor of 727.
const sweepDelta = (100 * Math.log(40 / 0.055)) / Math.log(1.15) / sweepFrames;
const sweepStart = await pph();
const sweep = await frames(sweepAct, [sweepFrames, sweepDelta]);
await page.waitForTimeout(200);
results['zoom sweep: Hours → Quarters → Hours (wheel every frame)'] = { ...stats(sweep.times), longTasks: sweep.longTasks, added: sweep.added, rerenders: sweep.rerenders, csharpMs: sweep.csharpMs };
const sweepEnd = await pph();
check(stats(sweep.times).over33 === 0 && Math.abs(sweepEnd - sweepStart) / sweepStart < 0.05,
  `a continuous zoom sweep from Hours to Quarters and back paints every frame in time (${stats(sweep.times).over33} of ${sweep.times.length} frames over 33 ms; ${sweepStart} → ${sweepEnd.toFixed(2)} px/h)`);
await page.click('[data-zoom=Days]');
await page.waitForTimeout(300);

// ---- the minimap: the frame is the visible window; drag it, drag its edge, click, keys ------------
await page.click('#toggle-minimap');
await page.waitForSelector('.tl-minimap-frame', { state: 'visible' });
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 1500; vp.scrollTop = 800; });
await page.waitForTimeout(400);
const miniState = () => page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport');
  const body = document.querySelector('.tl-body');
  const strip = document.querySelector('.tl-minimap').getBoundingClientRect();
  const frame = document.querySelector('.tl-minimap-frame').getBoundingClientRect();
  const grid = parseFloat(vp.style.getPropertyValue('--tl-grid-width'));
  const total = parseFloat(body.style.width);
  const visible = vp.clientWidth - grid;
  return {
    left: vp.scrollLeft, visible, total, pph: Number(body.dataset.pxPerHour),
    strip: { x: strip.left, y: strip.top, w: strip.width, h: strip.height },
    frame: { x: frame.left - strip.left, w: frame.width },
    want: { x: (vp.scrollLeft / total) * strip.width, w: (visible / total) * strip.width },
    text: document.querySelector('.tl-minimap-frame').getAttribute('aria-valuetext'),
    perf: { ms: window.__schedPerf.minimapMs, buckets: window.__schedPerf.minimapBuckets, max: window.__schedPerf.minimapMax, drawMs: window.__schedPerf.minimapDrawMs },
  };
});
const m0 = await miniState();
check(Math.abs(m0.frame.x - m0.want.x) < 1.5 && Math.abs(m0.frame.w - Math.max(8, m0.want.w)) < 1.5 && m0.perf.buckets === Math.floor(m0.strip.w) && m0.perf.max > 0 && /–/.test(m0.text),
  `the minimap shows the whole axis (${m0.perf.buckets} columns, density in ${m0.perf.ms?.toFixed(2)} ms) and its frame is the visible window (${m0.frame.x.toFixed(0)}+${m0.frame.w.toFixed(0)} px for ${m0.want.x.toFixed(0)}+${m0.want.w.toFixed(0)}; “${m0.text}”)`);
// Dragging the frame pans.
const fy = m0.strip.y + m0.strip.h / 2;
const fx0 = m0.strip.x + m0.frame.x + m0.frame.w / 2;
await page.mouse.move(fx0, fy);
await page.mouse.down();
await page.mouse.move(fx0 + 120, fy, { steps: 10 });
await page.mouse.up();
await page.waitForTimeout(300);
const m1 = await miniState();
const panWant = m0.left + (120 * m0.total) / m0.strip.w;
check(Math.abs(m1.left - panWant) < 0.02 * m0.total / m0.strip.w * 120 + 2 && Math.abs(m1.frame.x - m1.want.x) < 1.5,
  `dragging the minimap's frame 120 px pans the timeline (${m0.left} → ${m1.left}; expected ${panWant.toFixed(0)})`);
// Dragging its right edge zooms out: the window grows, its left edge stays.
const ex = m1.strip.x + m1.frame.x + m1.frame.w - 1;
const leftHours = m1.left / m1.pph;
await page.mouse.move(ex, fy);
await page.mouse.down();
await page.mouse.move(ex + 80, fy, { steps: 8 });
await page.mouse.up();
await page.waitForTimeout(400);
const m2 = await miniState();
const spanWant = (m1.frame.w + 80) / m1.strip.w * (m1.total / m1.pph);
check(m2.pph < m1.pph && Math.abs(m2.left / m2.pph - leftHours) < 0.5 && Math.abs(m2.visible / m2.pph - spanWant) / spanWant < 0.05,
  `dragging the frame's right edge zooms out to match (${m1.pph} → ${m2.pph.toFixed(3)} px/h; ${(m2.visible / m2.pph).toFixed(0)} h visible, expected ${spanWant.toFixed(0)}; left edge kept)`);
// A click elsewhere centres the view there.
const clickX = m2.strip.w * 0.7;
await page.mouse.click(m2.strip.x + clickX, fy);
await page.waitForTimeout(300);
const m3 = await miniState();
const centreHours = (m3.left + m3.visible / 2) / m3.pph;
const clickHours = (clickX / m3.strip.w) * (m3.total / m3.pph);
check(Math.abs(centreHours - clickHours) < (m3.visible / m3.pph) * 0.02 + 0.5, `a click on the minimap centres the view there (${centreHours.toFixed(1)} h for ${clickHours.toFixed(1)} h)`);
// The frame is a slider: Right pans by a tenth of the screen, Shift+Right by half.
await page.focus('.tl-minimap-frame');
await page.keyboard.press('ArrowRight');
await page.waitForTimeout(150);
const m4 = await miniState();
await page.keyboard.press('Shift+ArrowLeft');
await page.waitForTimeout(150);
const m5 = await miniState();
const role = await page.evaluate(() => document.querySelector('.tl-minimap-frame').getAttribute('role'));
check(role === 'slider' && Math.abs(m4.left - m3.left - m3.visible * 0.1) < 2 && Math.abs(m4.left - m5.left - m3.visible * 0.5) < 2,
  `the frame is a slider: → pans ${(m4.left - m3.left).toFixed(0)} px, Shift+← ${(m4.left - m5.left).toFixed(0)} px (a tenth and half of ${m3.visible} px)`);
await page.click('[data-zoom=Days]');
await page.waitForTimeout(300);
await scrollRun('minimap: scroll diagonal, Days', 40, 50, 240, [0, 2000]);
lines0.push(`Minimap    density of ${m0.perf.buckets} columns over ${load.perf.events.toLocaleString('en')} events in ${m0.perf.ms?.toFixed(2)} ms (C#), drawn in ${m0.perf.drawMs?.toFixed(2)} ms`);
check(m0.perf.ms < 5, `the minimap's density takes under 5 ms (${m0.perf.ms?.toFixed(2)} ms for ${load.perf.events.toLocaleString('en')} events)`);
await page.click('#toggle-minimap');
await page.waitForTimeout(200);

// ---- the summary row, the histograms, the Load sort, the pane's edge down the grid ----------------------
await page.goto(`${base}/?resources=${resources}&events=${perResource}&summary=events&grid=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
// The summary row against an independent count: one row left by the filter, its bars counted per cell.
await page.fill('#filter-rows', 'QA 00');
await page.waitForTimeout(600);
const sumCheck = await page.evaluate(() => {
  const rows = document.querySelectorAll('.tl-labels > [role=row]:not(.tl-group-label)').length;
  const vp = document.querySelector('.tl-viewport');
  const grid = parseFloat(vp.style.getPropertyValue('--tl-grid-width')) || 220;
  const left = vp.scrollLeft, right = left + vp.clientWidth - grid;
  const cells = Array.from(window.__schedPerf.summaryCells ?? []);
  const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((b) => ({ x: parseFloat(b.style.left), w: parseFloat(b.style.width) })).filter((b) => b.w > 0);
  let compared = 0, wrong = 0, total = 0;
  for (let i = 0; i < cells.length; i += 3) {
    const x = cells[i], w = cells[i + 1], v = cells[i + 2];
    if (x < left || x + w > right) continue;
    const n = bars.filter((b) => b.x < x + w - 0.5 && b.x + b.w > x + 0.5).length;
    compared++; total += v;
    if (n !== v) wrong++;
  }
  return { rows, compared, wrong, total, bars: bars.length, shown: window.__schedPerf.summaryCellsShown, label: document.querySelector('.tl-foot-row:not(.off) .tl-foot-corner')?.innerText.trim() };
});
check(sumCheck.compared >= 5 && sumCheck.wrong === 0 && sumCheck.total >= 10,
  `the summary row counts the events in each day cell (${sumCheck.compared} cells on screen, ${sumCheck.total} events, ${sumCheck.wrong} differ from a count of the ${sumCheck.bars} bars in ${sumCheck.rows} rows; “${sumCheck.label}”)`);
await page.fill('#filter-rows', '');
await page.waitForTimeout(600);

// A histogram: the toggle on a row's name, the row grows by it, H on the focused row takes it away.
await page.evaluate(() => { document.querySelector('.tl-viewport').scrollTop = 0; });
await page.waitForTimeout(200);
const rowHeight = (key) => page.evaluate((k) => document.querySelector(`.tl-labels > [role=row][data-key="${k}"]`)?.getBoundingClientRect().height, key);
const firstKey = await page.evaluate(() => document.querySelector('.tl-labels > [role=row]:not(.tl-group-label)').dataset.key);
const h0 = await rowHeight(firstKey);
const toggle = page.locator(`.tl-labels > [role=row][data-key="${firstKey}"] .tl-hist-toggle`);
const toggleW0 = await toggle.evaluate((e) => e.getBoundingClientRect().width);
await page.hover(`.tl-labels > [role=row][data-key="${firstKey}"] .tl-row-name`);
await toggle.click();
await page.waitForTimeout(500);
const h1 = await rowHeight(firstKey);
const hist1 = await page.evaluate(() => ({ strips: window.__schedPerf.histStripsDrawn, pressed: document.querySelector('.tl-hist-toggle.on')?.getAttribute('aria-pressed') }));
check(toggleW0 === 0 && h1 - h0 >= 20 && hist1.strips === 1 && hist1.pressed === 'true',
  `a row's histogram toggle (no room taken while off) adds a strip under it (${h0} → ${h1} px, ${hist1.strips} strip drawn)`);
await page.click(`.tl-labels > [role=row][data-key="${firstKey}"] .tl-cell.c1`);
await page.keyboard.press('h');
await page.waitForTimeout(500);
const h2 = await rowHeight(firstKey);
check(h2 === h0, `H on the focused row takes its histogram away again (${h1} → ${h2} px)`);
// Fifty at once: the part over capacity shows in the conflict colour somewhere.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&grid=1&minimap=1&summary=events&hist=50`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
await page.waitForTimeout(400);
let overSeen = 0;
for (let i = 0; i < 6 && !overSeen; i++) {
  await page.evaluate((t) => { document.querySelector('.tl-viewport').scrollTop = t; }, i * 700);
  await page.waitForTimeout(400);
  overSeen = await page.evaluate(() => window.__schedPerf.histOverDrawn ?? 0);
}
const aux50 = await page.evaluate(() => ({ ms: window.__schedPerf.auxMs, draw: window.__schedPerf.auxDrawMs, strips: window.__schedPerf.histStripsDrawn }));
check(overSeen > 0, `with 50 histograms, booked time over capacity shows in the conflict colour (${overSeen} buckets on screen; ${aux50.strips} strips drawn)`);
check(aux50.ms < 16, `the summary row and 50 histograms are worked out in ${aux50.ms?.toFixed(1)} ms (C#, after the frame; under 16) and drawn in ${aux50.draw?.toFixed(2)} ms`);
await scrollRun('minimap + summary + 50 histograms: scroll diagonal, Days', 40, 50, 240, [0, 0]);
check(results['minimap + summary + 50 histograms: scroll diagonal, Days'].over33 === 0,
  `scrolling with the minimap, the summary row and 50 histograms paints every frame in time (${results['minimap + summary + 50 histograms: scroll diagonal, Days'].over33} over 33 ms)`);
lines0.push(`Summary    the summary row and 50 histograms in ${aux50.ms?.toFixed(2)} ms (C#), drawn in ${aux50.draw?.toFixed(2)} ms`);

// The Load column sorts (by booked over available time in the window), both ways.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&grid=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
const loadHead = '.tl-col-head[data-col=load]';
const loads = () => page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  return [...document.querySelectorAll('.tl-labels > [role=row]:not(.tl-group-label)')]
    .map((el) => ({ el, r: el.getBoundingClientRect() }))
    .filter(({ r }) => r.top >= vp.top + 52 && r.bottom <= vp.bottom)
    .sort((a, b) => a.r.top - b.r.top)
    .map(({ el }) => parseInt(el.querySelector('.tl-load-pct')?.innerText ?? '', 10));
});
await page.click(`${loadHead} .tl-sort`);
await page.waitForTimeout(300);
const loadAsc = await loads();
await page.click(`${loadHead} .tl-sort`);
await page.waitForTimeout(300);
const loadDesc = await loads();
await page.click(`${loadHead} .tl-sort`);
await page.waitForTimeout(300);
check(loadAsc.length > 3 && loadAsc.every((v, i) => i === 0 || loadAsc[i - 1] <= v) && loadDesc.every((v, i) => i === 0 || loadDesc[i - 1] >= v) && loadDesc[0] > loadAsc[0],
  `the Load column sorts by load (${loadAsc.slice(0, 4).join('%, ')}% … / ${loadDesc.slice(0, 4).join('%, ')}% …)`);

// The pane's edge runs the grid's whole height: dragged half way down, it still resizes the pane.
const paneW0 = await page.evaluate(() => document.querySelector('.tl-labels').getBoundingClientRect().width);
const paneEdge = await page.locator('.tl-labels > .tl-pane-resize').boundingBox();
const paneVp = await page.locator('.tl-viewport').boundingBox();
const midY = paneVp.y + paneVp.height / 2;
await page.mouse.move(paneEdge.x + paneEdge.width / 2, midY);
await page.mouse.down();
await page.mouse.move(paneEdge.x + paneEdge.width / 2 + 50, midY, { steps: 10 });
await page.mouse.up();
await page.waitForTimeout(300);
const paneW1 = await page.evaluate(() => document.querySelector('.tl-labels').getBoundingClientRect().width);
check(paneEdge.y < midY && paneEdge.y + paneEdge.height > midY && Math.abs(paneW1 - paneW0 - 50) <= 1, `the pane's edge runs down the grid (${paneEdge.height.toFixed(0)} px) and resizes it from half way down (${paneW0.toFixed(0)} → ${paneW1.toFixed(0)} px)`);

// ---- rich load: 200 time ranges, a 500-bar selection and the BarContent hook, then scroll and drag ----
await page.goto(`${base}/?resources=${resources}&events=${perResource}&ranges=200&select=500&content=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
const rich = await page.evaluate(() => ({
  selected: Number(/^(\d+) events selected/.exec(document.querySelector('#last-action')?.textContent ?? '')?.[1] ?? 0),
  text: document.querySelectorAll('.bar .bar-text').length,
  badges: document.querySelectorAll('.bar .bar-badge').length,
  bars: document.querySelectorAll('.tl-row .bar').length,
}));
check(rich.selected === 500, `the rich run starts with ${rich.selected} events selected (SelectMany)`);
check(rich.text > 0 && rich.text === rich.bars && rich.badges > 0, `the BarContent hook draws every bar's content (${rich.text} of ${rich.bars} bars, ${rich.badges} with a badge)`);
await scrollRun('rich: scroll down, Days', 0, 60);
await scrollRun('rich: scroll right, Days', 80, 0);
await scrollRun('rich: scroll diagonal, Days', 40, 50, 240, [0, 2000]);
const ranged = await page.evaluate(() => document.querySelectorAll('.tl-range, .tl-deadline, .tl-row-range').length);
// Single bars (not in the selection) dragged with the ranges and the selection on the page.
// (Away from the selection, which covers the first rows' first two weeks.)
await gesture('rich: drag sideways', 220, 0, 'move', 6, '.bar:not(.selected)', [3000, 800]);
await gesture('rich: drag down 3 rows', 90, 108, 'move', 6, '.bar:not(.selected)', [3000, 800]);

// Drags a selected bar (so all 500 move together on the drop), timing every frame from press to the frame after.
async function groupGesture(name, count = 4) {
  const all = [];
  const handler = [];
  let moved = 0;
  for (let i = 0; i < count; i++) {
    await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = 0; vp.scrollTop = 0; });
    await page.waitForTimeout(250);
    // Bring a selected bar (a different one each time) to the middle left of the screen.
    await page.evaluate((i) => {
      const vp = document.querySelector('.tl-viewport');
      const v = vp.getBoundingClientRect();
      const bars = [...document.querySelectorAll('.bar.selected')].filter((b) => b.getBoundingClientRect().width > 40);
      const r = bars[(i * 5) % bars.length].getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().width;
      vp.scrollLeft += r.left - (v.left + Math.max(420, pane + 200));
      vp.scrollTop += r.top - (v.top + 260);
    }, i);
    await page.waitForTimeout(250);
    const box = await page.evaluate(() => {
      const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
      const b = [...document.querySelectorAll('.bar.selected')].map((b) => b.getBoundingClientRect())
        .find((r) => r.width > 40 && r.left > vp.left + Math.max(260, document.querySelector('.tl-labels').getBoundingClientRect().width + 40) && r.right < vp.right - 300 && r.top > vp.top + 80 && r.bottom < vp.bottom - 80);
      return b && { x: b.left + 20, y: b.top + b.height / 2 };
    });
    if (!box) throw new Error(`${name}: no selected bar to drag`);
    await page.evaluate(() => {
      window.__rec = { times: [], running: true, last: performance.now() };
      const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
      requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
    });
    const drops = await page.evaluate(() => window.__schedPerf.drops.length);
    await page.mouse.move(box.x, box.y);
    await page.mouse.down();
    await page.mouse.move(box.x + 144, box.y, { steps: 30 });
    await page.mouse.up();
    await page.waitForTimeout(150);
    all.push(...await page.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); }));
    handler.push(...(await page.evaluate((b) => window.__schedPerf.drops.slice(b), drops)).map((d) => d.handler));
    moved = Number(/^Moved (\d+) events/.exec(await page.textContent('#last-action'))?.[1] ?? 0);
  }
  results[name] = { ...stats(all), groupDrop: stats(handler), moved };
  return moved;
}
const groupMovedCount = await groupGesture('rich: drag a 500-bar selection');
check(groupMovedCount === 500, `dragging one bar of the selection moves all ${groupMovedCount} (each drop one undo step)`);
check(ranged > 0, `200 extra time ranges on the page while scrolling (${ranged} drawn on screen)`);

// ---- the resource grid: columns, sort, filter, groups, tree, layouts -------------------------------------
await page.goto(`${base}/?resources=${resources}&events=${perResource}`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
const visibleLabels = () => page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  return [...document.querySelectorAll('.tl-labels > [role=row]')]
    .map((el) => ({ el, r: el.getBoundingClientRect() }))
    .filter(({ r }) => r.top >= vp.top + 52 && r.bottom <= vp.bottom)
    .sort((a, b) => a.r.top - b.r.top)
    .map(({ el }) => ({ key: el.dataset.key, group: el.classList.contains('tl-group-label'), text: el.innerText.replace(/\s+/g, ' ').trim(), level: el.getAttribute('aria-level'), expanded: el.getAttribute('aria-expanded'), cells: [...el.querySelectorAll('[role=gridcell]')].map((c) => c.innerText.trim()) }));
});
// Sort: ascending, descending, off, with the arrow and aria-sort.
const sortHead = '.tl-col-head[data-col=role]';
const sortRuns = [];
const sortStep = async () => {
  await page.click(`${sortHead} .tl-sort`);
  await page.waitForTimeout(250);
  sortRuns.push(await page.evaluate(() => window.__schedPerf.lastSortMs));
  return { aria: await page.getAttribute(sortHead, 'aria-sort'), arrow: (await page.textContent(`${sortHead} .tl-sort-arrow`)).trim(), roles: (await visibleLabels()).map((l) => l.cells[1]) };
};
await page.evaluate(() => { document.querySelector('.tl-viewport').scrollTop = 0; });
const gridAsc = await sortStep();
const gridDesc = await sortStep();
const gridOff = await sortStep();
const sortedAsc = gridAsc.roles.every((r, i) => i === 0 || gridAsc.roles[i - 1].localeCompare(r, 'en', { sensitivity: 'base' }) <= 0);
const sortedDesc = gridDesc.roles.every((r, i) => i === 0 || gridDesc.roles[i - 1].localeCompare(r, 'en', { sensitivity: 'base' }) >= 0);
check(gridAsc.aria === 'ascending' && gridAsc.arrow === '↑' && sortedAsc && gridDesc.aria === 'descending' && gridDesc.arrow === '↓' && sortedDesc && gridOff.aria === 'none' && gridOff.arrow === '',
  `a header click sorts ascending, descending, then off, with the arrow and aria-sort (${gridAsc.roles.slice(0, 3).join(', ')} … / ${gridDesc.roles.slice(0, 3).join(', ')} …)`);
sortMs = Math.max(...sortRuns.filter((x) => typeof x === 'number'));
check(sortMs < 16, `sorting ${resources.toLocaleString('en')} rows takes ${sortMs.toFixed(1)} ms in C# (under 16)`);

// Resizing a column by its header's edge, and the pane by its edge: CSS variables per frame, C# once.
const gridWidths = () => page.evaluate(() => ({
  pane: document.querySelector('.tl-labels').getBoundingClientRect().width,
  role: document.querySelector('.tl-col-head[data-col=role]').getBoundingClientRect().width,
  cell: document.querySelector('.tl-row-label .tl-cell.c1')?.getBoundingClientRect().width,
  head: document.querySelector('.tl-header').getBoundingClientRect().left - document.querySelector('.tl-viewport').getBoundingClientRect().left,
}));
const dragGrip = async (selector, dx) => {
  const b = await page.locator(selector).first().boundingBox();
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2);
  await page.mouse.down();
  await page.mouse.move(b.x + b.width / 2 + dx, b.y + b.height / 2, { steps: 12 });
  await page.mouse.up();
  await page.waitForTimeout(250);
};
const w0 = await gridWidths();
await dragGrip('.tl-col-head[data-col=role] .tl-col-resize', 40);
const w1 = await gridWidths();
check(Math.abs(w1.role - w0.role - 40) <= 1 && Math.abs(w1.cell - w1.role) <= 1 && Math.abs(w1.pane - w0.pane - 40) <= 1,
  `dragging a header's edge resizes its column and its cells (${w0.role.toFixed(0)} → ${w1.role.toFixed(0)} px; the pane ${w0.pane.toFixed(0)} → ${w1.pane.toFixed(0)} px)`);
await dragGrip('.tl-pane-resize', -2000);
const w2 = await gridWidths();
await dragGrip('.tl-pane-resize', 3000);
const w3 = await gridWidths();
const vpWidth = await page.evaluate(() => document.querySelector('.tl-viewport').clientWidth);
check(Math.abs(w2.pane - 120) <= 1 && Math.abs(w2.head - 120) <= 1 && Math.abs(w3.pane - Math.floor(vpWidth * 0.6)) <= 2,
  `dragging the pane's edge resizes it between 120 px and 60% of the viewport (${w2.pane.toFixed(0)} and ${w3.pane.toFixed(0)} px; the time header follows)`);
await dragGrip('.tl-pane-resize', w1.pane - w3.pane);

// Filter: the text filter, the corner's count, and the rows left.
const qaCount = Array.from({ length: resources }, (_, r) => r % 8 === 4).filter(Boolean).length;
await page.fill('#filter-rows', 'QA');
await page.waitForTimeout(300);
const gridFiltered = await visibleLabels();
const gridCorner = await page.textContent('.tl-count');
check(gridCorner.trim() === `${qaCount.toLocaleString('en')} of ${resources.toLocaleString('en')} rows` && gridFiltered.length > 0 && gridFiltered.every((l) => l.text.startsWith('QA')),
  `the row filter leaves the QA crews and the corner says "${gridCorner.trim()}"`);
await page.fill('#filter-rows', '');
await page.waitForTimeout(300);

// Dim: finished events drawn faint, and the rubber band passes them over.
await page.click('#view-menu');
await page.click('[data-finished=Dim]');
await page.click('#view-menu');
// 0.9.1: with the now line a little in from the left (at any hour some finished and some unfinished events are in view; at
// the start of the plan, after midday every bar on screen had finished and the band had nothing to pick).
await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport');
  const now = Number(/translateX\((-?[\d.]+)px/.exec(document.querySelector('.tl-flag.now')?.style.transform ?? '')?.[1] ?? 0);
  vp.scrollLeft = Math.max(0, now - 300);
  vp.scrollTop = 0;
});
await page.waitForTimeout(300);
// (Counted here, where the now line is: finished events are rendered on either side of it.)
const dimmedAtNow = await page.evaluate(() => ({ faint: document.querySelectorAll('.bar.filtered').length, opacity: getComputedStyle(document.querySelector('.bar.filtered') ?? document.body).opacity }));
// 0.9.3: and independent of the day, the hour and the data's size: nothing selected before the band (a finished event
// selected earlier and on screen made the band look as if it had picked a finished one, and on a Saturday at 13:30, with
// 100,050 events, it found nothing else: the weekend right of the now line has no work), and the view moved on, a
// screen at a time, until an unfinished bar is inside the band's rectangle. The band starts on empty space near the top left
// (Shift on a bar selects along its row instead: that picked a finished bar at 1,000 resources once the view had moved).
await page.focus('.tl-viewport');
await page.keyboard.press('Escape');
await page.waitForTimeout(150);
const bandPane = (await gridWidths()).pane;
let bandStart = null;
for (let i = 0; i < 40; i++) {
  bandStart = await page.evaluate((pane) => {
    const vp = document.querySelector('.tl-viewport');
    const r = vp.getBoundingClientRect();
    // The first point near the top left, a few pixels apart, with no bar under it.
    let start = null;
    for (let y = r.top + 60; y < r.top + 200 && !start; y += 6) {
      for (let x = r.left + pane + 4; x < r.left + pane + 400 && !start; x += 6) {
        const el = document.elementFromPoint(x, y);
        if (el?.closest('.tl-body') && !el.closest('.bar')) start = { x, y };
      }
    }
    if (!start) return null;
    const box = { left: start.x, top: start.y, right: r.right - 20, bottom: r.bottom - 20 };
    const inside = [...vp.querySelectorAll('.tl-body .bar:not(.filtered)')].some((b) => {
      const q = b.getBoundingClientRect();
      return q.left >= box.left && q.right <= box.right && q.top >= box.top && q.bottom <= box.bottom;
    });
    return inside ? start : null;
  }, bandPane);
  if (bandStart) break;
  await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft += vp.clientWidth / 2; });
  await page.waitForTimeout(250);
}
const gridDimmed = { ...dimmedAtNow, selected: await page.evaluate(() => document.querySelectorAll('.bar.selected').length) };

const gridVp = await page.locator(".tl-viewport").boundingBox();
await page.keyboard.down('Shift');
await page.mouse.move(bandStart?.x ?? gridVp.x + w1.pane + 4, bandStart?.y ?? gridVp.y + 60);
await page.mouse.down();
await page.mouse.move(gridVp.x + gridVp.width - 20, gridVp.y + gridVp.height - 20, { steps: 8 });
await page.mouse.up();
await page.keyboard.up('Shift');
await page.waitForTimeout(250);
const gridBand = await page.evaluate(() => ({ selected: document.querySelectorAll('.bar.selected').length, faintSelected: document.querySelectorAll('.bar.selected.filtered').length }));
check(gridDimmed.faint > 0 && gridDimmed.opacity === '0.25' && gridDimmed.selected === 0 && !!bandStart && gridBand.selected > 0 && gridBand.faintSelected === 0,
  `Dim draws ${gridDimmed.faint} finished events at 25%, and the rubber band picks ${gridBand.selected} others but none of them (${gridDimmed.selected} selected before, ${gridBand.faintSelected} finished picked)`);
await page.keyboard.press('Escape');
await page.click('#view-menu');
await page.click('[data-finished=Hide]');
await page.click('#view-menu');
await page.waitForTimeout(250);
const gridHidden = await page.evaluate(() => document.querySelectorAll('.bar.filtered').length);
await page.click('#view-menu');
await page.click('[data-finished=Show]');
await page.click('#view-menu');
check(gridHidden === 0, 'Hide draws no finished event at all');

// Layouts: Pack and Overlap keep every row one row high.
const layoutCheck = async (name) => {
  await page.click(`[data-layout=${name}]`);
  await page.waitForTimeout(300);
  return page.evaluate(() => ({
    heights: [...new Set([...document.querySelectorAll('.tl-row:not(.tl-group-row)')].map((r) => Math.round(r.getBoundingClientRect().height)))],
    packed: document.querySelectorAll('.bar.packed').length,
    thin: document.querySelectorAll('.bar.packed.thin').length,
    layered: document.querySelectorAll('.bar.layered.l1, .bar.layered.l2').length,
  }));
};
const gridPack = await layoutCheck('Pack');
const gridOverlap = await layoutCheck('Overlap');
const gridStack = await layoutCheck('Stack');
check(gridPack.heights.length === 1 && gridPack.heights[0] === 36 && gridPack.packed > 0 && gridOverlap.heights.length === 1 && gridOverlap.heights[0] === 36 && gridOverlap.layered > 0 && gridStack.heights.length > 1,
  `Pack and Overlap keep rows one row high (${gridPack.heights.join(',')} and ${gridOverlap.heights.join(',')} px; ${gridPack.packed} packed bars, ${gridPack.thin} too thin for a label, ${gridOverlap.layered} layered); Stack grows them again`);

// Load: each cell's percentage is its booked time over its available time on screen.
const gridLoads = await page.evaluate(() => [...document.querySelectorAll('.tl-cell-load')].slice(0, 12).map((c) => ({ pct: c.querySelector('.tl-load-pct').textContent, title: c.getAttribute('title') })));
const gridLoadOk = gridLoads.length > 0 && gridLoads.every(({ pct, title }) => {
  const m = /([\d.]+) h booked of ([\d.]+) h/.exec(title);
  if (!m) return false;
  const [b, a] = [Number(m[1]), Number(m[2])];
  return a === 0 || Math.abs(Number(pct.replace('%', '')) - (100 * b) / a) <= 2;
}) && gridLoads.some((l) => l.pct !== '0%');
check(gridLoadOk, `Load cells show booked over available time on screen (${gridLoads.slice(0, 4).map((l) => l.pct).join(', ')} …)`);

// Groups: a header per department, folding a group in one frame, and the keyboard.
await page.click('#toggle-group');
await page.waitForTimeout(300);
await page.evaluate(() => { document.querySelector('.tl-viewport').scrollTop = 0; });
await page.waitForTimeout(200);
const groupsBefore = await visibleLabels();
const gridHeader = groupsBefore[0];
foldFrames = await page.evaluate(async () => {
  const times = [];
  let last = performance.now(), running = true;
  const tick = (t) => { times.push(t - last); last = t; if (running) requestAnimationFrame(tick); };
  requestAnimationFrame((t) => { last = t; requestAnimationFrame(tick); });
  await new Promise((r) => setTimeout(r, 60));
  const t0 = performance.now();
  document.querySelector('.tl-group-label .tl-chevron').click();
  const handler = performance.now() - t0;
  await new Promise((r) => setTimeout(r, 400));
  running = false;
  return { handler, times: times.slice(1), rowsMs: window.__schedPerf.lastRowsMs };
});
const groupsAfter = await visibleLabels();
results['grid: fold a group'] = { ...stats(foldFrames.times) };
check(gridHeader.group && Number(gridHeader.text.match(/[\d,]+$/)?.[0].replace(/,/g, '')) === Math.ceil(resources / 8) && groupsAfter[0].expanded === 'false' && groupsAfter[1]?.group,
  `grouping puts a header over each department (${gridHeader.text}); folding it leaves the next header under it`);
check(stats(foldFrames.times).over33 === 0, `folding a group of ${Math.ceil(resources / 8).toLocaleString('en')} rows paints in one frame (handler ${foldFrames.handler.toFixed(1)} ms, rows ${foldFrames.rowsMs?.toFixed(1)} ms, longest frame ${stats(foldFrames.times).max.toFixed(1)} ms)`);
// Keyboard: Tab to the grid, Right unfolds, Down moves, Left on a member does nothing, Enter folds.
await page.focus('.tl-labels');
await page.waitForTimeout(100);
const focusedRow = () => page.evaluate(() => ({ index: document.activeElement?.getAttribute('aria-rowindex'), expanded: document.activeElement?.getAttribute('aria-expanded'), key: document.activeElement?.dataset?.key }));
const gk0 = await focusedRow();
await page.keyboard.press('ArrowRight');
await page.waitForTimeout(250);
const gk1 = await focusedRow();
await page.keyboard.press('ArrowDown');
await page.waitForTimeout(150);
const gk2 = await focusedRow();
await page.keyboard.press('ArrowUp');
await page.keyboard.press('ArrowLeft');
await page.waitForTimeout(250);
const gk3 = await focusedRow();
await page.keyboard.press('Enter');
await page.waitForTimeout(250);
const gk4 = await focusedRow();
const gridRoles = await page.evaluate(() => ({ grid: document.querySelector('.tl-labels').getAttribute('role'), cells: document.querySelectorAll('.tl-labels [role=gridcell]').length }));
check(gk0.index === '1' && gk0.expanded === 'false' && gk1.expanded === 'true' && gk2.index === '2' && gk3.expanded === 'false' && gk4.expanded === 'true' && gridRoles.grid === 'treegrid' && gridRoles.cells > 0,
  `the grid is a tree grid with one tab stop: Right unfolds, Down moves, Left folds, Enter toggles (${JSON.stringify([gk0, gk1, gk2, gk3, gk4].map((k) => `${k.index}:${k.expanded}`))})`);
// OnRowContextMenu: a right-click on a group header, then on a resource's row in the grid; the demo names the row in the status bar.
const rowMenuAt = async (selector) => {
  const at = await page.evaluate((sel) => { const r = document.querySelector(sel)?.getBoundingClientRect(); return r ? { x: r.left + 40, y: r.top + r.height / 2 } : null; }, selector);
  if (!at) return null;
  await page.evaluate(() => document.querySelector('.statusbar').setAttribute('data-row-menu', ''));
  await page.mouse.click(at.x, at.y, { button: 'right' });
  await page.waitForFunction(() => document.querySelector('.statusbar')?.dataset.rowMenu, null, { timeout: 2000 }).catch(() => {});
  const said = await page.evaluate(() => document.querySelector('.statusbar')?.dataset.rowMenu ?? null);
  await page.keyboard.press('Escape');
  await page.waitForTimeout(100);
  return said;
};
const groupMenu = await rowMenuAt('.tl-labels > .tl-group-label');
const resourceMenu = await rowMenuAt('.tl-labels > .tl-row-label');
const groupName = await page.evaluate(() => document.querySelector('.tl-labels > .tl-group-label .tl-group-name')?.textContent);
const resourceName = await page.evaluate(() => document.querySelector('.tl-labels > .tl-row-label .tl-row-name')?.textContent);
check(!!groupName && groupMenu === groupName && !!resourceName && resourceMenu === resourceName,
  `OnRowContextMenu: a right-click on a group header (${groupMenu}) and on a resource's row in the grid (${resourceMenu}) reports that row to the host`);
await page.click('#toggle-group');
await page.waitForTimeout(300);

// Drag while grouped, sorted and filtered: one row down lands on the resource shown below.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&group=1&sort=role&filter=a`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 400; vp.scrollLeft = 300; });
await page.waitForTimeout(300);
const gridDrag = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const rows = [...document.querySelectorAll('.tl-row[data-key]')].map((el) => ({ el, r: el.getBoundingClientRect() })).sort((a, b) => a.r.top - b.r.top);
  for (let i = 0; i < rows.length - 1; i++) {
    const { el, r } = rows[i];
    const below = rows[i + 1];
    if (el.classList.contains('tl-group-row') || below.el.classList.contains('tl-group-row') || r.top < vp.top + 80 || below.r.bottom > vp.bottom - 40) continue;
    const bar = [...el.querySelectorAll('.bar:not(.milestone)')].map((b) => ({ b, br: b.getBoundingClientRect() })).find(({ br }) => br.width > 50 && br.left > vp.left + 560 && br.right < vp.right - 200);
    if (!bar) continue;
    return { id: bar.b.dataset.id, x: bar.br.left + 20, y: bar.br.top + bar.br.height / 2, dy: below.r.top - r.top, from: el.dataset.key, to: below.el.dataset.key };
  }
  return null;
});
if (!gridDrag) throw new Error('no bar to drag in the grouped, sorted, filtered view');
await page.evaluate(() => {
  window.__rec = { times: [], running: true, last: performance.now() };
  const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
  requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
});
await page.mouse.move(gridDrag.x, gridDrag.y);
await page.mouse.down();
await page.mouse.move(gridDrag.x + 60, gridDrag.y + gridDrag.dy, { steps: 30 });
await page.mouse.up();
await page.waitForTimeout(300);
const gridLanded = await page.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`)?.closest('.tl-row')?.dataset.key, gridDrag.id);
const gridDragFrames = await page.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); });
results['grid: drag a row down (grouped, sorted, filtered)'] = { ...stats(gridDragFrames) };
check(gridLanded === gridDrag.to && gridDrag.to !== String(Number(gridDrag.from) + 1), `dragging a bar one row down while grouped, sorted and filtered moves it to the resource shown there (${gridDrag.from} → ${gridLanded}, not ${Number(gridDrag.from) + 1})`);

// Tree: crews under their department's first; folding a parent hides its children.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&tree=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await page.waitForTimeout(300);
const tree0 = await visibleLabels();
await page.click('.tl-row-label[aria-expanded=true] .tl-chevron');
await page.waitForTimeout(350);
const tree1 = await visibleLabels();
check(tree0[0].level === '1' && tree0[1].level === '2' && tree1[0].expanded === 'false' && tree1[1].level === '1',
  `a tree indents children (levels ${tree0.slice(0, 3).map((l) => l.level).join(', ')} …) and a chevron folds them (then ${tree1.slice(0, 3).map((l) => l.level).join(', ')} …)`);

// Perf: scrolling with groups, a filter and four columns.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&group=1&filter=a`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
await scrollRun('grid: scroll down (grouped, filtered, 4 columns)', 0, 60);
await scrollRun('grid: scroll diagonal (grouped, filtered)', 40, 50, 240, [0, 2000]);

// ---- 0.6: link types by the half of the target, an Alt-drag pin, a drop at 100,000 events with every rule ----
await page.goto(`${base}/?resources=${resources}&events=${perResource}&grid=0&rules=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await zoom('Days');
await page.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 600; vp.scrollLeft = 400; });
await page.waitForTimeout(300);
const said = () => page.evaluate(() => [...document.querySelectorAll('#last-action')].pop()?.textContent ?? '');
// From a bar's start dot ("s") or end dot ("f") to the left ("s") or right ("f") half of another bar.
const linkHalf = async (side, half, round) => {
  for (let attempt = 0; attempt < 8; attempt++) {
    // A fresh stretch of rows for each try, so that no pair is tried twice (or is linked already).
    await page.evaluate((n) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 600 + n * 420; vp.scrollLeft = 400 + (n % 3) * 200; }, round * 8 + attempt);
    await page.waitForTimeout(200);
    const pair = await page.evaluate((n) => {
      const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
      const bars = [...document.querySelectorAll('.bar:not(.milestone)')].map((b) => ({ id: b.dataset.id, r: b.getBoundingClientRect() }))
        .filter(({ r }) => r.width > 70 && r.left > pane + 40 && r.right < vp.right - 40 && r.top > vp.top + 90 && r.bottom < vp.bottom - 40);
      if (bars.length < 2) return null;
      const a = bars[(n * 5) % bars.length];
      const b = bars[(n * 5 + 3) % bars.length];
      return a.id === b.id ? null : { a: { x: a.r.left + a.r.width / 2, y: a.r.top + a.r.height / 2 }, b: { left: a === b ? 0 : b.r.left, right: b.r.right, y: b.r.top + b.r.height / 2 } };
    }, round * 8 + attempt);
    if (!pair) continue;
    await page.mouse.move(pair.a.x, pair.a.y, { steps: 2 });
    const sel = side === 's' ? '.tl-link-handle.start.open' : '.tl-link-handle.open:not(.start)';
    await page.waitForFunction((sel) => !!document.querySelector(sel), sel, { timeout: 2000 }).catch(() => {});
    const dot = await page.evaluate((sel) => { const h = document.querySelector(sel); if (!h) return null; const r = h.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; }, sel);
    if (!dot) continue;
    const before = await said();
    await page.mouse.move(dot.x, dot.y);
    await page.mouse.down();
    const x = half === 's' ? pair.b.left + (pair.b.right - pair.b.left) / 4 : pair.b.right - (pair.b.right - pair.b.left) / 4;
    await page.mouse.move(x, pair.b.y, { steps: 10 });
    const pill = await page.evaluate(() => document.querySelector('.tl-pill.open')?.textContent ?? '');
    await page.mouse.up();
    await page.waitForTimeout(300);
    const text = await said();
    if (text !== before && /^Linked/.test(text)) return { pill, text };
  }
  return null;
};
const halves = [['s', 's', 'SS', 'start to start'], ['f', 's', 'FS', 'finish to start'], ['f', 'f', 'FF', 'finish to finish'], ['s', 'f', 'SF', 'start to finish']];
const linked = [];
for (const [i, [side, half, code, name]] of halves.entries()) {
  const r = await linkHalf(side, half, i);
  linked.push(!!r && r.pill.startsWith(code) && r.text.startsWith(`Linked ${name}`) ? 'ok' : `FAIL (${r ? r.pill + ' / ' + r.text.slice(0, 40) : 'no drop linked'})`);
}
check(linked.every((x) => x === 'ok'), `a link dragged from a bar's start or end dot to the left or right half of another makes SS, FS, FF and SF, the pill naming each (${linked.map((x, i) => `${halves[i][2]} ${x}`).join(', ')})`);

// Alt-drag: pinned where it lands, one undo takes the move and the pin back.
const pinTarget = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const b = [...document.querySelectorAll('.bar:not(.milestone):not(.marked)')].find((b) => { const r = b.getBoundingClientRect(); return r.width > 60 && r.left > vp.left + 300 && r.right < vp.right - 200 && r.top > vp.top + 90 && r.bottom < vp.bottom - 40; });
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { id: b.dataset.id, x: r.left + 20, y: r.top + r.height / 2 };
});
let pinned = false, unpinned = false, pinSaid = '';
if (pinTarget) {
  await page.mouse.move(pinTarget.x, pinTarget.y);
  await page.keyboard.down('Alt');
  await page.mouse.down();
  await page.mouse.move(pinTarget.x + 60, pinTarget.y, { steps: 6 });
  await page.mouse.move(pinTarget.x + 120, pinTarget.y, { steps: 6 });
  await page.mouse.up();
  await page.keyboard.up('Alt');
  await page.waitForTimeout(400);
  pinSaid = await said();
  pinned = /^Pinned/.test(pinSaid) && !!(await page.$(`.bar[data-id="${pinTarget.id}"] .bar-pin`));
  await page.keyboard.press('Control+z');
  await page.waitForTimeout(400);
  unpinned = !(await page.$(`.bar[data-id="${pinTarget.id}"] .bar-pin`));
}
check(pinned && unpinned, `an Alt-drag pins the bar where it lands (${pinSaid}) and one Ctrl+Z takes the move and the pin back`);

// ---- 0.6 part 2: the rules project also has second resources, splits and buffers ----------------------
// Each is drawn: an event on two rows has a bar on the other row too, a split one its parts, buffers their tails.
const seen = { assist: 0, split: 0, buffers: 0 };
for (let n = 0; n < 12 && !(seen.assist && seen.split && seen.buffers); n++) {
  await page.evaluate((n) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 300 + n * 900; vp.scrollLeft = 300 + (n % 4) * 300; }, n);
  await page.waitForTimeout(150);
  const got = await page.evaluate(() => ({
    assist: document.querySelectorAll('.bar.assist').length,
    split: document.querySelectorAll('.bar.split .tl-seg').length,
    buffers: document.querySelectorAll('.bar .tl-buf').length,
  }));
  for (const k of Object.keys(seen)) seen[k] += got[k];
}
check(seen.assist > 0 && seen.split > 0 && seen.buffers > 0, `the rules project draws bars on second resources (${seen.assist}), split events in parts (${seen.split}) and buffers (${seen.buffers})`);
// A part of a split event dragged later (its pause grows), and an event's bar on its second row dragged along in time.
// They are a few in the project: each drag looks for one, row stretch after row stretch.
const dragFound = async (name, pick, minWidth, dx, count = 3) => {
  const all = [];
  let done = 0;
  for (let n = 0; n < 120 && done < count; n++) {
    await page.evaluate((n) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 200 + n * 700; vp.scrollLeft = 200 + (n % 5) * 400; }, n);
    await page.waitForTimeout(120);
    const box = await page.evaluate(([pick, minWidth]) => {
      const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
      const r = [...document.querySelectorAll(pick)].map((b) => b.getBoundingClientRect())
        .find((r) => r.width > minWidth && r.left > pane + 80 && r.right < vp.right - 200 && r.top > vp.top + 100 && r.bottom < vp.bottom - 60);
      return r ? { x: r.left + Math.min(20, r.width / 2), y: r.top + r.height / 2 } : null;
    }, [pick, minWidth]);
    if (!box) continue;
    await page.evaluate(() => {
      window.__rec = { times: [], running: true, last: performance.now() };
      const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
      requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
    });
    await page.mouse.move(box.x, box.y);
    await page.mouse.down();
    await page.mouse.move(box.x + dx, box.y, { steps: 20 });
    await page.mouse.up();
    await page.waitForTimeout(120);
    all.push(...(await page.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); })));
    done++;
  }
  results[name] = { ...stats(all.length ? all : [0]), drops: done };
  return done;
};
const before2 = await said();
const partDrags = await dragFound('drag a part of a split event', '.bar.split .tl-seg[data-seg="1"]', 10, 90);
const partSaid = await said();
const assistDrags = await dragFound('drag an event by its bar on a second resource', '.bar.assist', 24, 120);
const assistSaid = await said();
const parts2 = results['drag a part of a split event'], assist2 = results['drag an event by its bar on a second resource'];
check(partDrags > 0 && assistDrags > 0 && /^Moved part 2 of/.test(partSaid) && partSaid !== before2 && parts2.over33 === 0 && assist2.over33 === 0 && /^Moved “.*” on /.test(assistSaid),
  `a part of a split event drags on its own (${partSaid.slice(0, 48)}…) and a second resource's bar moves the event (${assistSaid.slice(0, 48)}…), no frame over 33 ms`);

// A drop at 100,000 events (5,000 resources) with all four link types, leads, constraints, deadlines, pins and ALAP.
const bigResources = 5000;
await page.goto(`${base}/?resources=${bigResources}&events=20&grid=0&rules=1`);
await page.waitForSelector('.bar', { timeout: 180000 });
await zoom('Days');
const bigEvents = await page.evaluate(() => window.__schedPerf?.events ?? 0);
const dropName = `drop at ${(bigEvents || bigResources * 20).toLocaleString('en')} events, every rule in play`;
await gesture(dropName, 220, 0, 'move', 6);
const bigDrop = results[dropName];
check(bigDrop.dropToFrame.avg < 16 && bigDrop.over33 === 0, `${dropName}: drop to the next frame in ${ms(bigDrop.dropToFrame.avg)} ms on average (max ${ms(bigDrop.dropToFrame.max)}), under 16 ms, with no frame over 33 ms`);

// ---- a phone, by touch (0.6.1) ------------------------------------------------------------------------
// The performance demo at a Pixel 7's size with real touch (CDP touch events; no mouse): a swipe scrolls and creates
// nothing, a long press moves a bar, the end handle resizes it, a dot links it, a pinch zooms, a long press held still
// opens the host's menu, and swiping at the full size keeps every frame in time.
{
  const { devices } = require('playwright');
  const phone = await browser.newContext({ ...devices['Pixel 7'] });
  const tp = await phone.newPage();
  const phoneErrors = [];
  tp.on('pageerror', (e) => phoneErrors.push(String(e)));
  tp.on('console', (m) => { if (m.type() === 'error') phoneErrors.push(m.text()); });
  const tc = await phone.newCDPSession(tp);
  const wait = (n) => tp.waitForTimeout(n);
  const t = (type, pts) => tc.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  const tap = async ({ x, y }) => { await t('touchStart', [{ x, y, id: 1 }]); await wait(40); await t('touchEnd', []); await wait(150); };
  const press = async ({ x, y }, dx = 0, dy = 0, hold = 650) => {
    await t('touchStart', [{ x, y, id: 1 }]); await wait(hold);
    for (let i = 1; i <= 10 && (dx || dy); i++) { await t('touchMove', [{ x: x + (dx * i) / 10, y: y + (dy * i) / 10, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(250);
  };
  const slide = async ({ x, y }, { x: tx, y: ty }, n = 12) => {
    await t('touchStart', [{ x, y, id: 1 }]); await wait(30);
    for (let i = 1; i <= n; i++) { await t('touchMove', [{ x: x + ((tx - x) * i) / n, y: y + ((ty - y) * i) / n, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(250);
  };
  const status = () => tp.evaluate(() => document.querySelector('#last-action')?.textContent ?? '');
  // Bars with 50 px or more in the bars area, below the header, away from the bottom: the middle of what shows, ids,
  // widths, and whether the end is on screen.
  const barsOnScreen = () => tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport');
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
    const body = v.querySelector('.tl-body').getBoundingClientRect();
    const vr = v.getBoundingClientRect();
    const lo = grid + 12, hi = Math.min(vr.right, innerWidth) - 12;
    const top = Math.max(body.top, vr.top + 60), bottom = Math.min(vr.bottom, innerHeight) - 50;
    return [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((b) => ({ id: b.dataset.id, r: b.getBoundingClientRect() }))
      .filter(({ r }) => Math.min(r.right, hi) - Math.max(r.left, lo) >= 50 && r.top > top && r.bottom < bottom)
      .map(({ id, r }) => ({ id, x: Math.round((Math.max(r.left, lo) + Math.min(r.right, hi)) / 2), y: Math.round(r.top + r.height / 2), w: r.width, left: Math.max(r.left, lo), right: Math.min(r.right, hi), endShows: r.right < hi - 40, top: r.top }));
  });
  await tp.goto(`${base}/?resources=${resources}&events=${perResource}`);
  await tp.waitForSelector('.bar', { timeout: 120000 });
  await wait(800);
  const width = devices['Pixel 7'].viewport.width;
  const layout = await tp.evaluate(() => ({
    wide: document.documentElement.scrollWidth,
    viewport: document.querySelector('.tl-viewport').getBoundingClientRect().toJSON(),
    toolbar: (() => { const tb = document.querySelector('.toolbar'); return tb ? { w: tb.getBoundingClientRect().width, scroll: tb.scrollWidth, overflow: getComputedStyle(tb).overflowX } : null; })(),
    compact: document.querySelector('.tl-viewport').classList.contains('tl-narrow'),
  }));
  check(layout.wide <= width && layout.viewport.right <= width + 0.5 && layout.viewport.height > 300 && layout.compact && (!layout.toolbar || layout.toolbar.scroll <= layout.toolbar.w + 1 || layout.toolbar.overflow === 'auto'),
    `touch (Pixel 7): the performance demo fits ${width} px (${layout.wide} px; timeline ${layout.viewport.height.toFixed(0)} px high, compact grid ${layout.compact}; toolbar ${layout.toolbar ? (layout.toolbar.overflow === 'auto' ? 'scrolls' : 'wraps') : 'none'})`);

  // Into the busy part of the project: four or more whole bars on screen.
  let on = await barsOnScreen();
  for (let k = 1; k <= 30 && on.length < 4; k++) {
    await tp.evaluate((k) => { const v = document.querySelector('.tl-viewport'); v.scrollLeft = 300 * k; }, k);
    await wait(250);
    on = await barsOnScreen();
  }
  // A swipe that starts on a bar scrolls the timeline and changes nothing.
  const before = { status: await status(), left: await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft), perf: await tp.evaluate(() => window.__schedPerf.events) };
  const swipeBar = on[0];
  await slide(swipeBar, { x: swipeBar.x - 160, y: swipeBar.y - 40 });
  await wait(400);
  const after = { status: await status(), left: await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft), perf: await tp.evaluate(() => window.__schedPerf.events) };
  check(after.left > before.left + 40 && after.status === before.status && after.perf === before.perf,
    `touch: a swipe that starts on a bar scrolls (${before.left.toFixed(0)} → ${after.left.toFixed(0)} px) and moves or creates nothing (status unchanged)`);

  // A long press lifts a bar; dragged, it moves.
  on = await barsOnScreen();
  const lifted = on[1] ?? on[0];
  await press(lifted, 90, 0);
  const movedText = await status();
  check(/^Moved/.test(movedText), `touch: a long press lifts a bar and a drag moves it (“${movedText.slice(0, 60)}…”)`);

  // A tap selects; the end handle (44 px to aim at) resizes.
  on = await barsOnScreen();
  const sized = on.find((b) => b.endShows) ?? on[0];
  await tap(sized);
  // Its hit area: how far from its middle a finger still lands on it (the grip draws small; its ::before is the target).
  const grip = await tp.evaluate(() => {
    const g = document.querySelector('.tl-touch-grip.end');
    if (!g) return null;
    const r = g.getBoundingClientRect();
    const x = Math.round(r.left + r.width / 2), y = Math.round(r.top + r.height / 2);
    const reach = (dx, dy) => { let n = 0; while (n < 40 && document.elementFromPoint(x + dx * (n + 1), y + dy * (n + 1)) === g) n++; return n; };
    return { x, y, w: reach(-1, 0) + reach(1, 0) + 1, h: reach(0, -1) + reach(0, 1) + 1, shown: getComputedStyle(g).display !== 'none' };
  });
  const w0 = await tp.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`)?.getBoundingClientRect().width ?? 0, sized.id);
  if (grip) await slide(grip, { x: grip.x + 70, y: grip.y });
  const resizedText = await status();
  const w1 = await tp.evaluate((id) => document.querySelector(`.bar[data-id="${id}"]`)?.getBoundingClientRect().width ?? 0, sized.id);
  check(!!grip && grip.shown && grip.w >= 40 && grip.h >= 40 && w1 > w0 && /^Resized/.test(resizedText), `touch: a tap shows the bar's handles (${grip ? `${grip.w}×${grip.h} px to aim at` : 'none'}) and the end handle resizes it (${w0.toFixed(0)} → ${w1.toFixed(0)} px; “${resizedText.slice(0, 50)}…”)`);

  // The end dot of the selected bar, dragged onto another bar, links them.
  await tp.evaluate(() => document.activeElement?.blur());
  on = await barsOnScreen();
  const from = on.find((b) => b.id === sized.id) ?? on[0];
  await tap(from);
  const dot = await tp.evaluate(() => { const h = document.querySelector('.tl-link-handle.open.touch:not(.start)'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; });
  on = await barsOnScreen();
  const to = on.filter((b) => b.id !== from.id && Math.abs(b.y - from.y) > 10).sort((a, b) => Math.abs(a.y - from.y) - Math.abs(b.y - from.y))[0];
  if (dot && to) await slide(dot, { x: Math.round(to.left + (to.right - to.left) * 0.75), y: to.y }, 16);
  const linkText = await status();
  check(!!dot && !!to && /^Linked/.test(linkText), `touch: dragging a bar's dot onto another bar links them (“${linkText.slice(0, 60)}…”)`);
  await tp.evaluate(() => document.querySelector('#undo')?.click());

  // A pinch apart zooms in.
  const centre = await tp.evaluate(() => { const v = document.querySelector('.tl-viewport'); const grid = v.querySelector('.tl-labels').getBoundingClientRect().right; const r = v.getBoundingClientRect(); return { x: Math.round((grid + Math.min(r.right, innerWidth)) / 2), y: Math.round(r.top + Math.min(r.height, innerHeight - r.top) / 2) }; });
  const p0 = await tp.evaluate(() => Number(document.querySelector('.tl-body').dataset.pxPerHour));
  await t('touchStart', [{ x: centre.x - 30, y: centre.y, id: 1 }, { x: centre.x + 30, y: centre.y, id: 2 }]);
  for (let d = 30; d <= 110; d += 8) { await t('touchMove', [{ x: centre.x - d, y: centre.y, id: 1 }, { x: centre.x + d, y: centre.y, id: 2 }]); await wait(16); }
  await t('touchEnd', []); await wait(400);
  const p1 = await tp.evaluate(() => Number(document.querySelector('.tl-body').dataset.pxPerHour));
  check(p1 > p0 * 1.3, `touch: a pinch apart zooms in (${p0} → ${p1.toFixed(2)} px per hour)`);
  await tp.click('[data-zoom=Days]').catch(() => {});
  await wait(600);

  // A long press held still on a bar, then let go: the host's menu, with the touch items, inside the screen.
  on = await barsOnScreen();
  await press(on[0]);
  const menu = await tp.evaluate(() => { const m = document.querySelector('.ctx-menu'); if (!m) return null; const r = m.getBoundingClientRect(); return { left: r.left, right: r.right, bottom: r.bottom, several: !!m.querySelector('#menu-several') }; });
  const mode = await tp.evaluate(() => !document.querySelector('#selecting-done')?.classList.contains('off'));
  check(!!menu && menu.several && menu.left >= 0 && menu.right <= width && mode, `touch: a long press held still opens the host's menu (${menu ? `${menu.left.toFixed(0)}-${menu.right.toFixed(0)} px of ${width}` : 'none'}) with Select several, and selection mode shows “N selected · Done” (${mode})`);
  await tp.keyboard.press('Escape');
  await tp.evaluate(() => document.querySelector('#selecting-done')?.click());
  await wait(200);

  // Frames while swiping with a finger at the full size.
  await tp.evaluate(() => {
    window.__swipeFrames = [];
    let last = performance.now();
    window.__swipeOn = true;
    const step = (now) => { window.__swipeFrames.push(now - last); last = now; if (window.__swipeOn) requestAnimationFrame(step); };
    requestAnimationFrame((now) => { last = now; requestAnimationFrame(step); });
  });
  const startLeft = await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft);
  for (let k = 0; k < 6; k++) {
    const sx = centre.x + 120, sy = centre.y + (k % 2 ? 60 : -60);
    await t('touchStart', [{ x: sx, y: sy, id: 1 }]);
    for (let i = 1; i <= 20; i++) { await t('touchMove', [{ x: sx - i * 12, y: sy + (k % 2 ? -i * 6 : i * 6), id: 1 }]); await wait(16); }
    await t('touchEnd', []);
    await wait(150);
  }
  await wait(600);
  const swipeTimes = await tp.evaluate(() => { window.__swipeOn = false; return window.__swipeFrames.slice(1); });
  const endLeft = await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft);
  const swipeStats = stats(swipeTimes);
  results[`swiping by touch (Pixel 7, ${(load.perf.events ?? 0).toLocaleString('en')} events)`] = swipeStats;
  check(swipeStats.over33 === 0 && endLeft > startLeft + 200, `touch: swiping with a finger at ${(load.perf.events ?? 0).toLocaleString('en')} events scrolls (${startLeft.toFixed(0)} → ${endLeft.toFixed(0)} px) and paints every frame in time (${swipeStats.over33} of ${swipeStats.n} over 33 ms, max ${ms(swipeStats.max)})`);
  check(phoneErrors.length === 0, `touch: no page errors on the phone${phoneErrors.length ? ': ' + [...new Set(phoneErrors)].join(' | ') : ''}`);
  await phone.close();
}

} // the main page's sections (want('main'))

// ---- 0.7.0: the callbacks (the gallery's ?bench=callbacks page: every callback set, each call logged) ---------------
const hasGallery = await exists(join(galleryRoot, 'index.html'));
if (!hasGallery) {
  check(false, `callbacks: no gallery at ${galleryRoot} (dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery)`);
} else if (want('callbacks')) {
  const cp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const cbErrors = [];
  cp.on('pageerror', (e) => cbErrors.push(String(e)));
  cp.on('console', (m) => { if (m.type() === 'error') cbErrors.push(m.text()); });
  await cp.goto(`${base}/demos/?bench=callbacks&resources=${resources}&events=${perResource}`);
  await cp.waitForSelector('.bar', { timeout: 120000 });
  await cp.waitForTimeout(600);
  const hooks = () => cp.evaluate(() => window.__hooks.splice(0));
  const first = await hooks();
  check(first.filter((h) => h.startsWith('range ')).length === 1, `callbacks: OnVisibleRangeChanged once at the first render (${first.filter((h) => h.startsWith('range ')).join(' | ')})`);
  // A bar well inside the screen, at a new place each time (scrolled there; nothing selected, the pointer away).
  const pick = async (i = 0) => {
    await cp.keyboard.press('Escape');
    await cp.mouse.move(5, 5);
    for (let tries = 0; tries < 20; tries++) {
      await cp.evaluate(([i, t]) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 600 + i * 900 + t * 300; vp.scrollLeft = 300 + i * 120; }, [i, tries]);
      await cp.waitForTimeout(200);
      const b = await cp.evaluate(() => {
        const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
        const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
        const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone):not(.selected)')].map((b) => ({ id: b.dataset.id, left: b.style.left, r: b.getBoundingClientRect() }))
          .filter((b) => b.r.width > 80 && b.r.left > pane + 80 && b.r.right < vp.right - 300 && b.r.top > vp.top + 140 && b.r.bottom < vp.bottom - 140);
        const b = bars[Math.floor(bars.length / 2)];
        return b ? { id: b.id, left: b.left, x: b.r.left, y: b.r.top + b.r.height / 2, w: b.r.width, h: b.r.height } : null;
      });
      if (b) return b;
    }
    return null;
  };
  const record = () => cp.evaluate(() => {
    window.__rec = { times: [], running: true, last: performance.now() };
    const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
  });
  const stop = () => cp.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); });
  await hooks();

  // A mouse drag with OnDragMove set at every size: frames, the order, and where it lands.
  const allFrames = [];
  let order = true, landed = true, perFrame = true, committed = 0, ends = 0;
  for (let i = 0; i < 6; i++) {
    const b = await pick(i);
    if (!b) break;
    await hooks();
    await record();
    await cp.mouse.move(b.x + 20, b.y);
    await cp.mouse.down();
    await cp.mouse.move(b.x + 20 + 180, b.y + (i % 2 ? b.h + 14 : 0), { steps: 30 });
    await cp.mouse.up();
    await cp.waitForTimeout(150);
    const times = await stop();
    allFrames.push(...times);
    const log = await hooks();
    const drag = log.filter((h) => /^(start|move|end) /.test(h));
    const moves = drag.filter((h) => h.startsWith('move '));
    const end = drag[drag.length - 1] ?? '';
    order &&= drag[0]?.startsWith(`start ${b.id} None`) && end.startsWith(`end ${b.id} None`) && drag.slice(1, -1).every((h) => h.startsWith(`move ${b.id}`));
    // The last move said where it would land; the end says where it did (the engine may push it later, never earlier).
    const at = (h) => Number(/ m(\d+)/.exec(h)?.[1] ?? NaN);
    landed &&= !moves.length || at(moves[moves.length - 1]) <= at(end);
    perFrame &&= moves.length <= times.length + 1;
    committed += end.includes(' committed') && !end.includes('not committed') ? 1 : 0;
    ends++;
  }
  const dragStats = stats(allFrames);
  results[`drag with OnDragMove (${(load.perf.events ?? 0).toLocaleString('en')} events)`] = dragStats;
  check(dragStats.over33 === 0, `callbacks: dragging with OnDragMove set at ${(load.perf.events ?? 0).toLocaleString('en')} events drops no frame (${dragStats.over33} of ${dragStats.n} over 33 ms, max ${ms(dragStats.max)})`);
  check(order && ends === 6, `callbacks: each drag is OnDragStart, then OnDragMove only, then OnDragEnd for the same bar (${ends} drags)`);
  check(perFrame, 'callbacks: at most one OnDragMove an animation frame');
  check(landed && committed === ends, `callbacks: every drop is committed (${committed} of ${ends}) and lands where the last OnDragMove said, or later where a link holds it`);

  // Revert: exactly back, once.
  const b0 = await pick(7);
  await hooks();
  await cp.mouse.move(b0.x + 20, b0.y);
  await cp.mouse.down();
  await cp.mouse.move(b0.x + 140, b0.y, { steps: 12 });
  await cp.mouse.up();
  await cp.waitForTimeout(300);
  const movedLeft = await cp.evaluate((id) => document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.style.left, b0.id);
  const endLine = (await hooks()).filter((h) => h.startsWith('end ')).pop() ?? '';
  await cp.evaluate(() => window.__revert());
  await cp.waitForTimeout(300);
  await cp.evaluate(() => window.__revert());
  const reverted = await cp.evaluate((id) => document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.style.left, b0.id);
  const revertLog = (await hooks()).filter((h) => h.startsWith('revert '));
  const oldOf = (h) => h.slice(h.indexOf(' old ') + 5, h.indexOf(' now '));
  check(movedLeft !== b0.left && reverted === b0.left && revertLog.join() === 'revert yes,revert no',
    `callbacks: Revert() puts the bar back exactly (${b0.left} → ${movedLeft} → ${reverted}), once (${revertLog.join(', ')}); the end said old ${oldOf(endLine)}`);

  // Escape during a drag: an end that is not committed, and nothing moved.
  const b1 = await pick(8);
  await hooks();
  await cp.mouse.move(b1.x + 20, b1.y);
  await cp.mouse.down();
  await cp.mouse.move(b1.x + 120, b1.y, { steps: 8 });
  await cp.keyboard.press('Escape');
  await cp.mouse.up();
  await cp.waitForTimeout(200);
  const esc = (await hooks()).filter((h) => /^(start|end) /.test(h));
  const escLeft = await cp.evaluate((id) => document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.style.left, b1.id);
  check(esc.length === 2 && esc[1].endsWith('not committed') && escLeft === b1.left, `callbacks: Escape during a drag ends it not committed and the bar stays (${esc.join(' | ').slice(0, 160)})`);

  // A resize by the right edge: the OnResize three, the End edge.
  const b2 = await pick(9);
  await hooks();
  await cp.mouse.move(b2.x + b2.w - 3, b2.y);
  await cp.mouse.down();
  await cp.mouse.move(b2.x + b2.w + 100, b2.y, { steps: 12 });
  await cp.mouse.up();
  await cp.waitForTimeout(200);
  const rs = (await hooks()).filter((h) => /^r(start|move|end) /.test(h));
  if (!(rs[0]?.startsWith(`rstart ${b2.id} End`) && rs[rs.length - 1]?.startsWith(`rend ${b2.id} End`))) console.log('resize log', rs[0], rs[rs.length - 1]);
  check(rs[0]?.startsWith(`rstart ${b2.id} End`) && rs[rs.length - 1]?.startsWith(`rend ${b2.id} End`) && rs.length >= 3 && rs[rs.length - 1].endsWith(' committed'),
    `callbacks: a resize is OnResizeStart, OnResizeMove, OnResizeEnd with the End edge (${rs.length} calls)`);

  // A click selects (OnEventClick, OnSelectionChanged); an arrow key is a start and an end with no move.
  const b3 = await pick(10);
  await hooks();
  await cp.mouse.click(b3.x + Math.min(20, b3.w / 2), b3.y);
  await cp.waitForTimeout(150);
  const clickLog = await hooks();
  await cp.keyboard.press('ArrowRight');
  await cp.waitForTimeout(200);
  const keyLog = (await hooks()).filter((h) => /^(start|move|end) /.test(h));
  check(clickLog.includes(`click ${b3.id}`) && clickLog.some((h) => h === `selection 1 p${b3.id}`), `callbacks: a click calls OnEventClick and OnSelectionChanged (${clickLog.filter((h) => !h.startsWith('hover') && !h.startsWith('leave')).join(' | ')})`);
  check(keyLog.length === 2 && keyLog[0].startsWith(`start ${b3.id} None keys`) && keyLog[1].startsWith(`end ${b3.id} None keys`) && keyLog[1].endsWith(' committed'),
    `callbacks: an arrow key is OnDragStart and OnDragEnd around the step, no move (${keyLog.join(' | ').slice(0, 160)})`);
  await cp.keyboard.press('Escape');

  // Scrolling: one OnVisibleRangeChanged once it has settled, not one per frame.
  await hooks();
  await cp.evaluate(async () => { const vp = document.querySelector('.tl-viewport'); for (let i = 0; i < 30; i++) { await new Promise((r) => requestAnimationFrame(r)); vp.scrollLeft += 20; } });
  await cp.waitForTimeout(400);
  const ranges = (await hooks()).filter((h) => h.startsWith('range '));
  check(ranges.length === 1, `callbacks: a 30-frame scroll calls OnVisibleRangeChanged once, after it settles (${ranges.length})`);
  check(cbErrors.length === 0, `callbacks: no page errors${cbErrors.length ? ': ' + [...new Set(cbErrors)].join(' | ') : ''}`);
  await cp.close();

  // The same by touch, on a Pixel 7: a tap is a click (and the hover of a finger), a tap on empty space a date click, a
  // long press and a drag on empty space a range, a long press and a drag on a bar the drag callbacks.
  const { devices } = require('playwright');
  const phone = await browser.newContext({ ...devices['Pixel 7'] });
  const tp = await phone.newPage();
  const tErrors = [];
  tp.on('pageerror', (e) => tErrors.push(String(e)));
  await tp.goto(`${base}/demos/?bench=callbacks&resources=200&events=20`);
  await tp.waitForSelector('.bar', { timeout: 120000 });
  await tp.waitForTimeout(600);
  const tc = await phone.newCDPSession(tp);
  const wait = (n) => tp.waitForTimeout(n);
  const t = (type, pts) => tc.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  const tap = async ({ x, y }) => { await t('touchStart', [{ x, y, id: 1 }]); await wait(40); await t('touchEnd', []); await wait(200); };
  const press = async ({ x, y }, dx = 0, dy = 0, hold = 650) => {
    await t('touchStart', [{ x, y, id: 1 }]); await wait(hold);
    for (let i = 1; i <= 12 && (dx || dy); i++) { await t('touchMove', [{ x: x + (dx * i) / 12, y: y + (dy * i) / 12, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(300);
  };
  const thooks = () => tp.evaluate(() => window.__hooks.splice(0));
  await thooks();
  const tbar = await tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport');
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
    const b = [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((e) => ({ id: e.dataset.id, r: e.getBoundingClientRect() }))
      .find((b) => b.r.width > 50 && b.r.left > grid + 10 && b.r.right < innerWidth - 10 && b.r.top > v.getBoundingClientRect().top + 70 && b.r.bottom < innerHeight - 120);
    return b ? { id: b.id, x: Math.round(b.r.left + Math.min(30, b.r.width / 2)), y: Math.round(b.r.top + b.r.height / 2) } : null;
  });
  const empty = () => tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport');
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
    for (const row of document.querySelectorAll('.tl-body .tl-row')) {
      const r = row.getBoundingClientRect();
      if (r.top < v.getBoundingClientRect().top + 70 || r.bottom > innerHeight - 120) continue;
      const y = Math.round(r.top + r.height / 2);
      for (let x = grid + 20; x < innerWidth - 140; x += 10) {
        let clear = true;
        for (let dx = -10; dx <= 120 && clear; dx += 6) { const el = document.elementFromPoint(x + dx, y); clear = el?.closest('.tl-row') === row && !el.closest('.bar'); }
        if (clear) return { x: Math.round(x), y };
      }
    }
    return null;
  });
  if (tbar) await tap(tbar);
  const tapLog = await thooks();
  check(!!tbar && tapLog.includes(`click ${tbar.id} touch`) && tapLog.includes(`hover ${tbar.id} touch`) && tapLog.includes(`selection 1 p${tbar.id} touch`),
    `callbacks, touch: a tap on a bar calls OnEventClick, OnEventHover and OnSelectionChanged with Touch (${tapLog.join(' | ').slice(0, 160)})`);
  let spot = await empty();
  if (spot) await tap(spot);
  const dateLog = (await thooks()).filter((h) => h.startsWith('date '));
  check(dateLog.length === 1 && dateLog[0].endsWith(' touch'), `callbacks, touch: a tap on empty space calls OnDateClick with Touch (${dateLog.join(' | ')})`);
  spot = await empty();
  if (spot) await press(spot, 110, 0);
  const selLog = (await thooks()).filter((h) => h.startsWith('select '));
  check(selLog.length === 1 && selLog[0].endsWith(' touch'), `callbacks, touch: a long press and a drag on empty space calls OnSelect with Touch (${selLog.join(' | ')})`);
  await tp.evaluate(() => document.querySelector('.tl-viewport').focus());
  await tp.keyboard.press('Escape');
  const lb = await tp.evaluate((id) => { const e = document.querySelector(`.tl-body .bar[data-id="${id}"]`); if (!e) return null; const r = e.getBoundingClientRect(); return { x: Math.round(r.left + Math.min(30, r.width / 2)), y: Math.round(r.top + r.height / 2) }; }, tbar?.id);
  await thooks();
  if (lb) await press(lb, 90, 0);
  const tdrag = (await thooks()).filter((h) => /^(start|move|end) /.test(h));
  check(tdrag.length >= 3 && tdrag[0].startsWith(`start ${tbar.id} None touch`) && tdrag[tdrag.length - 1].startsWith(`end ${tbar.id} None touch`) && tdrag[tdrag.length - 1].endsWith(' committed'),
    `callbacks, touch: a long press and a drag on a bar is OnDragStart, OnDragMove, OnDragEnd with Touch, committed (${tdrag.length} calls)`);
  {
    const v = await tp.evaluate(() => { const r = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: Math.round(r.left + r.width * 0.75), y: Math.round(r.top + r.height * 0.6) }; });
    await t('touchStart', [{ x: v.x, y: v.y, id: 1 }]);
    for (let i = 1; i <= 10; i++) { await t('touchMove', [{ x: v.x - i * 15, y: v.y, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(900);
  }
  const swipeRange = (await thooks()).filter((h) => h.startsWith('range '));
  check(swipeRange.length >= 1 && swipeRange.every((h) => h.endsWith(' touch')), `callbacks, touch: a swipe calls OnVisibleRangeChanged with Touch (${swipeRange.join(' | ').slice(0, 160)})`);
  check(tErrors.length === 0, `callbacks, touch: no page errors${tErrors.length ? ': ' + [...new Set(tErrors)].join(' | ') : ''}`);
  await phone.close();
}

// ---- 0.7.0: the folded time (the gallery's ?bench=timeline&hidden=1 page: weekends hidden, 07-19 shown, weeks 2 to 9 valid) ----
if (hasGallery && want('hidden')) {
  const hp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const hErrors = [];
  hp.on('pageerror', (e) => hErrors.push(String(e)));
  hp.on('console', (m) => { if (m.type() === 'error') hErrors.push(m.text()); });
  await hp.goto(`${base}/demos/?bench=timeline&hidden=1&resources=${resources}&events=${perResource}`);
  await hp.waitForSelector('.bar', { timeout: 120000 });
  await hp.waitForTimeout(600);
  const record = () => hp.evaluate(() => {
    window.__rec = { times: [], running: true, last: performance.now() };
    const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
  });
  const stop = () => hp.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); });
  const attrs = await hp.evaluate(() => ({ fold: document.querySelector('.tl-body').dataset.fold, valid: document.querySelector('.tl-body').dataset.valid }));
  check(!!attrs.fold && !!attrs.valid, `hidden: the folded axis and the valid range reach timeline.mjs (fold ${attrs.fold}, valid ${attrs.valid})`);
  // Ticks: none for a hidden day or hour, none narrower than a pixel.
  const tickInfo = () => hp.evaluate(() => {
    const ticks = [...document.querySelectorAll('.tl-tick')];
    return { n: ticks.length, weekend: ticks.filter((t) => /^(Sat|Sun)/.test(t.textContent.trim()) || /^(Saturday|Sunday)/.test(t.textContent.trim())).length, thin: ticks.filter((t) => parseFloat(t.style.width) < 1).length, night: ticks.filter((t) => /^(0[0-6]|19|2\d)$/.test(t.textContent.trim())).length };
  });
  const daysTicks = await tickInfo();
  check(daysTicks.n > 0 && daysTicks.weekend === 0 && daysTicks.thin === 0, `hidden: at Days no tick for Saturday or Sunday and none thinner than a pixel (${daysTicks.n} ticks)`);
  // Sideways and diagonal flings, then a zoom in to Hours and out to Weeks with Ctrl+wheel: every frame in time.
  await hp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 400; });
  await record();
  await hp.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    for (let i = 0; i < 120; i++) { vp.scrollLeft += i < 60 ? 45 : -45; vp.scrollTop += i % 2 ? 30 : 0; await new Promise((r) => requestAnimationFrame(r)); }
  });
  const flingFrames = stats(await stop());
  results['hidden: fling sideways and down'] = flingFrames;
  check(flingFrames.over33 === 0, `hidden: scrolling the folded axis paints every frame in time (${flingFrames.over33} of ${flingFrames.n} over 33 ms, max ${ms(flingFrames.max)})`);
  const box = await hp.evaluate(() => { const r = document.querySelector('.tl-body').getBoundingClientRect(); const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: Math.round(v.left + v.width * 0.6), y: Math.round(Math.max(r.top, v.top) + 200) }; });
  await hp.mouse.move(box.x, box.y);
  await record();
  for (let i = 0; i < 16; i++) { await hp.keyboard.down('Control'); await hp.mouse.wheel(0, -60); await hp.keyboard.up('Control'); await hp.waitForTimeout(16); }
  const zoomIn = await stop();
  await hp.waitForTimeout(300);
  const hoursTicks = await tickInfo();
  await record();
  for (let i = 0; i < 32; i++) { await hp.keyboard.down('Control'); await hp.mouse.wheel(0, 60); await hp.keyboard.up('Control'); await hp.waitForTimeout(16); }
  for (let i = 0; i < 16; i++) { await hp.keyboard.down('Control'); await hp.mouse.wheel(0, -60); await hp.keyboard.up('Control'); await hp.waitForTimeout(16); }
  const zoomFrames = stats([...zoomIn, ...(await stop())]);
  results['hidden: Ctrl+wheel in and out'] = zoomFrames;
  check(zoomFrames.over33 === 0, `hidden: zooming the folded axis paints every frame in time (${zoomFrames.over33} of ${zoomFrames.n} over 33 ms, max ${ms(zoomFrames.max)})`);
  check(hoursTicks.thin === 0 && hoursTicks.night === 0, `hidden: zoomed in, no tick for a folded hour (${hoursTicks.n} ticks, ${hoursTicks.night} at night)`);
  await hp.evaluate(() => document.querySelector('.tl-body') && window.scrollTo(0, 0));
  // Drags across the fold: frames, and every drop lands on a weekday in the visible hours (no seam mark after it).
  await hp.keyboard.press('Escape');
  const dragFrames = [];
  let landedVisible = 0, dragged = 0;
  for (let i = 0; i < 6; i++) {
    const b = await hp.evaluate((i) => {
      const vp = document.querySelector('.tl-viewport');
      vp.scrollTop = 500 + i * 700;
      const v = vp.getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
      const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone):not(.seam):not(.selected)')].map((b) => ({ id: b.dataset.id, r: b.getBoundingClientRect() }))
        .filter((b) => b.r.width > 40 && b.r.left > pane + 60 && b.r.right < v.right - 320 && b.r.top > v.top + 140 && b.r.bottom < v.bottom - 140);
      const b = bars[Math.floor(bars.length / 2)];
      return b ? { id: b.id, x: b.r.left + 15, y: b.r.top + b.r.height / 2 } : null;
    }, i);
    if (!b) continue;
    await hp.waitForTimeout(150);
    await record();
    await hp.mouse.move(b.x, b.y);
    await hp.mouse.down();
    await hp.mouse.move(b.x + 260, b.y, { steps: 30 });
    await hp.mouse.up();
    await hp.waitForTimeout(200);
    dragFrames.push(...(await stop()));
    dragged++;
    const ok = await hp.evaluate((id) => {
      const bar = document.querySelector(`.tl-body .bar[data-id="${id}"]`);
      return !!bar && !bar.classList.contains('seam') && /^(Moved|Not allowed|Nothing)/.test(document.querySelector('#bench-status')?.textContent ?? '');
    }, b.id);
    if (ok) landedVisible++;
    await hp.keyboard.press('Escape');
  }
  const dragStats = stats(dragFrames);
  results['hidden: drag across the fold'] = dragStats;
  check(dragged >= 4 && dragStats.over33 === 0, `hidden: dragging on the folded axis paints every frame in time (${dragged} drags, ${dragStats.over33} of ${dragStats.n} over 33 ms, max ${ms(dragStats.max)})`);
  check(landedVisible === dragged, `hidden: every drop lands on a day and an hour that show (${landedVisible} of ${dragged})`);
  // Across the seam: a bar that starts on a Friday, dragged exactly one day's width, starts on the Monday after at the
  // same place in the day (the weekend has no width, the hours are folded the same way on both days).
  let seamMoved = 0, seamExact = 0;
  const seamLog = [];
  for (let i = 0; i < 14 && seamMoved < 4; i++) {
    const b = await hp.evaluate((i) => {
      const vp = document.querySelector('.tl-viewport');
      vp.scrollTop = 300 + i * 650;
      const v = vp.getBoundingClientRect();
      const body = document.querySelector('.tl-body');
      const [va, vb] = body.dataset.valid.split(',').map(Number);
      const bl = body.getBoundingClientRect().left;
      const fridays = [...document.querySelectorAll('.tl-tick')].map((t) => ({ t: t.textContent.trim(), r: t.getBoundingClientRect() })).filter((t) => /^Fri \d/.test(t.t));
      const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone):not(.seam):not(.selected)')].map((b) => ({ id: b.dataset.id, r: b.getBoundingClientRect() }))
        .filter((b) => b.r.width > 30 && b.r.left - bl > va + 4 && b.r.right - bl + 600 < vb && b.r.top > v.top + 120 && b.r.bottom < v.bottom - 60)
        .map((b) => ({ ...b, fri: fridays.find((t) => b.r.left >= t.r.left + 2 && b.r.left < t.r.right - 2) }))
        .filter((b) => b.fri && b.fri.r.right + b.fri.r.width < v.right - 40);
      const b = bars[0];
      return b ? { id: b.id, x: b.r.left + Math.min(20, b.r.width / 2), y: b.r.top + b.r.height / 2, off: b.r.left - b.fri.r.left, day: b.fri.r.width, from: b.fri.t } : null;
    }, i);
    if (!b) continue;
    await hp.waitForTimeout(150);
    const before = await hp.evaluate(() => document.querySelector('#bench-status')?.textContent ?? '');
    await hp.mouse.move(b.x, b.y);
    await hp.mouse.down();
    await hp.mouse.move(b.x + b.day, b.y, { steps: 20 });
    await hp.mouse.up();
    await hp.waitForTimeout(300);
    const after = await hp.evaluate((id) => {
      const r = document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.getBoundingClientRect();
      const t = r && [...document.querySelectorAll('.tl-tick')].map((t) => ({ t: t.textContent.trim(), r: t.getBoundingClientRect() })).find((t) => /^[A-Z][a-z]{2} \d/.test(t.t) && r.left >= t.r.left - 0.5 && r.left < t.r.right - 0.5);
      return { day: t?.t ?? '?', off: t ? r.left - t.r.left : NaN, status: document.querySelector('#bench-status')?.textContent ?? '' };
    }, b.id);
    if (/^Moved/.test(after.status) && after.status !== before) {
      seamMoved++;
      if (/^Mon /.test(after.day) && Math.abs(after.off - b.off) <= 1) seamExact++;
      seamLog.push(`${b.from} +${b.off.toFixed(0)} px → ${after.day} +${after.off.toFixed(0)} px`);
    }
    await hp.keyboard.press('Escape');
  }
  check(seamMoved >= 3 && seamExact === seamMoved, `hidden: a bar dragged a day from a Friday starts on the Monday at the same time of day (${seamExact} of ${seamMoved}: ${seamLog.slice(0, 3).join('; ')})`);
  // The valid range: the scroll stops at its ends (a little of the hatch shows), and Home on the minimap too.
  const ends = await hp.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport'), body = document.querySelector('.tl-body');
    const [a, b] = body.dataset.valid.split(',').map(Number);
    const grid = parseFloat(vp.style.getPropertyValue('--tl-grid-width')) || 0;
    vp.scrollLeft = 0;
    await new Promise((r) => setTimeout(r, 120));
    const low = vp.scrollLeft;
    vp.scrollLeft = 1e9;
    await new Promise((r) => setTimeout(r, 120));
    const high = vp.scrollLeft;
    const hatch = getComputedStyle(document.querySelector('.tl-out-of-range')).display !== 'none';
    return { a, b, low, high, max: Math.min(b - (vp.clientWidth - grid), vp.scrollWidth - vp.clientWidth), hatch, width: parseFloat(body.style.width) };
  });
  check(ends.a > 0 && Math.abs(ends.low - ends.a) <= 2 && Math.abs(ends.high - Math.max(ends.a, ends.max)) <= 2 && ends.hatch,
    `hidden: the scroll stops at the valid range's ends (${ends.low.toFixed(0)} from ${ends.a}, ${ends.high.toFixed(0)} up to ${ends.max.toFixed(0)}, body ${ends.width.toFixed(0)} px) with the hatch drawn`);
  check(hErrors.length === 0, `hidden: no page errors${hErrors.length ? ': ' + [...new Set(hErrors)].join(' | ') : ''}`);
  await hp.close();
}

// ---- 0.7.0 part 2: lazy loading (the gallery's ?bench=sources page: a FunctionSource of 100,000 events over a year) ------
if (hasGallery && want('sources')) {
  const sp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const sErrors = [];
  sp.on('pageerror', (e) => sErrors.push(String(e)));
  sp.on('console', (m) => { if (m.type() === 'error') sErrors.push(m.text()); });
  await sp.goto(`${base}/demos/?bench=sources&resources=500&events=200`);
  await sp.waitForSelector('.bar', { timeout: 120000 });
  await sp.waitForTimeout(800);
  const cap = 50000;
  // Three steps out (about 90 px a day): a year is some 33,000 px, and every load brings a few thousand events.
  const at = await sp.evaluate(() => { const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: v.left + v.width * 0.6, y: v.top + 300 }; });
  await sp.mouse.move(at.x, at.y);
  for (let i = 0; i < 3; i++) { await sp.keyboard.down('Control'); await sp.mouse.wheel(0, 120); await sp.keyboard.up('Control'); await sp.waitForTimeout(120); }
  await sp.waitForTimeout(1500);
  await sp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
  await sp.waitForTimeout(800);
  await sp.evaluate(() => window.__hooks.splice(0));
  await sp.evaluate(() => {
    window.__rec = { times: [], running: true, last: performance.now() };
    const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
  });
  // Through the year (the axis as it opens; it grows on its own past the end): 1,440 px a second, drifting up and down.
  const swept = await sp.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    const end = vp.scrollWidth - vp.clientWidth - 2;
    let i = 0;
    while (vp.scrollLeft < end && i < 6000) {
      vp.scrollLeft += 24;
      vp.scrollTop += Math.floor(i / 60) % 2 ? -10 : 10;
      i++;
      await new Promise((r) => requestAnimationFrame(r));
    }
    return { frames: i, left: vp.scrollLeft, width: end };
  });
  await sp.waitForTimeout(1000);
  const sweep = stats(await sp.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); }));
  results['sources: lazy loading through a year (100,000 events)'] = sweep;
  const log = await sp.evaluate(() => window.__hooks.splice(0));
  const fetches = log.filter((l) => l.startsWith('fetch '));
  const overlaps = fetches.filter((l) => l.endsWith(' overlap'));
  const held = log.filter((l) => l.startsWith('held ')).map((l) => Number(l.slice(5)));
  const heldMax = Math.max(0, ...held);
  check(sweep.over33 === 0, `sources: scrolling through a year of 100,000 events while they load paints every frame in time (${sweep.over33} of ${sweep.n} over 33 ms, max ${ms(sweep.max)}; ${swept.frames} steps to ${swept.left} of ${swept.width} px)`);
  check(held.length > 0 && heldMax <= cap, `sources: the events held never pass the cap (${heldMax.toLocaleString('en')} at most of ${cap.toLocaleString('en')}, ${held.length} loads)`);
  check(fetches.length > 2 && overlaps.length === 0, `sources: no request for time already held (${fetches.length} requests, ${overlaps.length} overlapping)`);
  check(sErrors.length === 0, `sources: no page errors${sErrors.length ? ': ' + [...new Set(sErrors)].join(' | ') : ''}`);
  await sp.close();
}

// ---- 0.7.0 part 2: external drag (the gallery's ?bench=drag page: a list beside 20,000 events, ExternalDrag onto it) ----
if (hasGallery && want('drag')) {
  const dp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const dErrors = [];
  dp.on('pageerror', (e) => dErrors.push(String(e)));
  dp.on('console', (m) => { if (m.type() === 'error') dErrors.push(m.text()); });
  await dp.goto(`${base}/demos/?bench=drag&resources=1000&events=20`);
  await dp.waitForSelector('.bar', { timeout: 120000 });
  await dp.waitForTimeout(800);
  const itemAt = (key) => dp.evaluate((k) => { const r = document.querySelector(`.bench-items [data-drag-key="${k}"]`).getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; }, key);
  const rowsAt = () => dp.evaluate(() => {
    const v = document.querySelector('.tl-viewport'); const vr = v.getBoundingClientRect();
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? vr.left;
    return [...document.querySelectorAll('.tl-body .tl-row')].map((e) => e.getBoundingClientRect()).filter((r) => r.top > vr.top + 60 && r.bottom < vr.bottom - 30)
      .map((r) => ({ x: Math.round(grid + 220), y: Math.round(r.top + r.height / 2) }));
  });
  await dp.evaluate(() => window.__hooks.splice(0));
  await dp.evaluate(() => {
    window.__rec = { times: [], running: true, last: performance.now() };
    const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
  });
  // Five carries: each picks a job up, wanders up and down the rows shown and across some days (the preview follows), and drops.
  const rows = await rowsAt();
  for (let k = 0; k < 5; k++) {
    const from = await itemAt(`job-${k + 1}`);
    await dp.mouse.move(from.x, from.y);
    await dp.mouse.down();
    let cx = from.x, cy = from.y;
    const n = rows.length; const at = (i) => rows[i % n];
    const path = [at(k), at(n - 1 - k), { x: at(k + 2).x + 400, y: at(k + 2).y }, { x: at(k + 3).x + 80 * k, y: at(k + 3).y }];
    for (const p of path) {
      for (let i = 1; i <= 15; i++) { await dp.mouse.move(cx + ((p.x - cx) * i) / 15, cy + ((p.y - cy) * i) / 15); await dp.waitForTimeout(16); }
      cx = p.x; cy = p.y;
    }
    await dp.mouse.up();
    await dp.waitForTimeout(250);
  }
  await dp.waitForTimeout(400);
  const carry = stats(await dp.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); }));
  results['external drag: five carries onto 20,000 events'] = carry;
  const dlog = await dp.evaluate(() => window.__hooks.splice(0));
  const drops = dlog.filter((l) => l.startsWith('drop '));
  const added = dlog.filter((l) => l.startsWith('added '));
  check(carry.over33 === 0, `external drag: carrying list items over a timeline of 20,000 events paints every frame in time (${carry.over33} of ${carry.n} over 33 ms, max ${ms(carry.max)})`);
  check(drops.length === 5 && added.join() === ['added Job 1', 'added Job 2', 'added Job 3', 'added Job 4', 'added Job 5'].join(), `external drag: five drops make five events (${drops.join(' | ')}; ${added.join(', ')})`);
  check(dErrors.length === 0, `external drag: no page errors${dErrors.length ? ': ' + [...new Set(dErrors)].join(' | ') : ''}`);
  await dp.close();

  // Pixel 7: a swipe on the list scrolls it and picks nothing up; a long press on an item and a drag drops it on a row.
  const { devices } = require('playwright');
  const phone = await browser.newContext({ ...devices['Pixel 7'] });
  const tp = await phone.newPage();
  const tErrors = [];
  tp.on('pageerror', (e) => tErrors.push(String(e)));
  await tp.goto(`${base}/demos/?bench=drag&resources=1000&events=20`);
  await tp.waitForSelector('.bar', { timeout: 120000 });
  await tp.waitForTimeout(800);
  const tc = await phone.newCDPSession(tp);
  const wait = (n) => tp.waitForTimeout(n);
  const t = (type, pts) => tc.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  await tp.evaluate(() => window.__hooks.splice(0));
  const list = await tp.evaluate(() => { const l = document.querySelector('.bench-items'); const r = l.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height * 0.75), top: l.scrollTop }; });
  await t('touchStart', [{ x: list.x, y: list.y, id: 1 }]);
  for (let i = 1; i <= 10; i++) { await t('touchMove', [{ x: list.x, y: list.y - i * 6, id: 1 }]); await wait(16); }
  await t('touchEnd', []); await wait(500);
  const scrolled = await tp.evaluate((top) => document.querySelector('.bench-items').scrollTop - top, list.top);
  const carried = await tp.evaluate(() => !!document.querySelector('.tl-carry, .tl-drop-bar'));
  const swipeDrops = (await tp.evaluate(() => window.__hooks.splice(0))).filter((l) => l.startsWith('drop '));
  check(scrolled > 20 && !carried && swipeDrops.length === 0, `external drag, touch: a swipe on the list scrolls it (${scrolled} px) and picks nothing up`);
  const item = await tp.evaluate(() => {
    const l = document.querySelector('.bench-items').getBoundingClientRect();
    const e = [...document.querySelectorAll('.bench-items li')].find((li) => { const r = li.getBoundingClientRect(); return r.top >= l.top && r.bottom <= l.bottom; });
    const r = e.getBoundingClientRect(); return { key: e.dataset.dragKey, x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) };
  });
  const target = await tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport'); const vr = v.getBoundingClientRect();
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? vr.left;
    const r = [...document.querySelectorAll('.tl-body .tl-row')].map((e) => e.getBoundingClientRect()).find((r) => r.top > vr.top + 120);
    return { x: Math.round(Math.min(grid + 120, vr.right - 60)), y: Math.round(r.top + r.height / 2) };
  });
  await t('touchStart', [{ x: item.x, y: item.y, id: 1 }]); await wait(650);
  for (let i = 1; i <= 20; i++) { await t('touchMove', [{ x: item.x + ((target.x - item.x) * i) / 20, y: item.y + ((target.y - item.y) * i) / 20, id: 1 }]); await wait(16); }
  await wait(100);
  await t('touchEnd', []); await wait(500);
  const tlog = await tp.evaluate(() => window.__hooks.splice(0));
  const touchDrops = tlog.filter((l) => l.startsWith('drop '));
  const touchAdded = tlog.filter((l) => l.startsWith('added '));
  check(touchDrops.length === 1 && touchDrops[0].startsWith(`drop ${item.key} `) && touchAdded.length === 1, `external drag, touch: a long press on a list item and a drag drops it on a row (${touchDrops.join(' | ')}; ${touchAdded.join(', ')})`);
  check(tErrors.length === 0, `external drag, touch: no page errors${tErrors.length ? ': ' + [...new Set(tErrors)].join(' | ') : ''}`);
  await phone.close();
}

// ---- 0.7.0 part 3: repeating (the gallery's ?bench=repeats page: a daily series that never ends on each of 200 rows) ------
if (hasGallery && want('repeats')) {
  const rp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const rErrors = [];
  rp.on('pageerror', (e) => rErrors.push(String(e)));
  rp.on('console', (m) => { if (m.type() === 'error') rErrors.push(m.text()); });
  await rp.goto(`${base}/demos/?bench=repeats&resources=200`);
  await rp.waitForSelector('.bar.repeat', { timeout: 120000 });
  await rp.waitForTimeout(800);
  // Three steps out (about 90 px a day, bars drawn one by one): five years are some 160,000 px.
  const at = await rp.evaluate(() => { const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: v.left + v.width * 0.6, y: v.top + 300 }; });
  await rp.mouse.move(at.x, at.y);
  for (let i = 0; i < 3; i++) { await rp.keyboard.down('Control'); await rp.mouse.wheel(0, 120); await rp.keyboard.up('Control'); await rp.waitForTimeout(120); }
  await rp.waitForTimeout(1500);
  await rp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
  await rp.waitForTimeout(800);
  await rp.evaluate(() => window.__hooks.splice(0));
  await rp.evaluate(() => {
    window.__rec = { times: [], running: true, last: performance.now() };
    const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
  });
  const days = await rp.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    const end = vp.scrollWidth - vp.clientWidth - 2;
    let i = 0;
    while (vp.scrollLeft < end && i < 5000) {
      vp.scrollLeft += 48;
      vp.scrollTop += Math.floor(i / 60) % 2 ? -10 : 10;
      i++;
      await new Promise((r) => requestAnimationFrame(r));
    }
    const ticks = [...document.querySelectorAll('.tl-header .tl-tick')].map((t) => t.textContent).slice(-1)[0];
    return { frames: i, left: vp.scrollLeft, width: end, last: ticks, daysOnScreen: vp.clientWidth / (vp.scrollWidth / 1826) };
  });
  await rp.waitForTimeout(1000);
  const rs = stats(await rp.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); }));
  results['repeats: five years of 200 never-ending daily series'] = rs;
  const rlog = await rp.evaluate(() => window.__hooks.splice(0));
  const heldR = rlog.filter((l) => l.startsWith('held ')).map((l) => Number(l.slice(5)));
  const heldRMax = Math.max(0, ...heldR);
  const shown = heldR[heldR.length - 1] ?? 0;
  check(rs.over33 === 0, `repeats: scrolling five years of a daily series on each of 200 rows paints every frame in time (${rs.over33} of ${rs.n} over 33 ms, max ${ms(rs.max)}; ${days.frames} steps to ${days.left} of ${days.width} px, last tick ${days.last})`);
  // Held: the screen and a screen each side, and at most two each side before the far ones go (five screens), of 200 rows;
  // never the 260,000 of five years of working days.
  const heldBound = Math.round(200 * days.daysOnScreen * 5 * 1.1);
  check(heldR.length > 5 && heldRMax <= heldBound && shown > 0, `repeats: the occurrences held stay bounded (${heldRMax.toLocaleString('en')} at most of ${heldBound.toLocaleString('en')} for ${days.daysOnScreen.toFixed(0)} days on screen, ${heldR.length} changes; ${shown} held at the end)`);
  check(rErrors.length === 0, `repeats: no page errors${rErrors.length ? ': ' + [...new Set(rErrors)].join(' | ') : ''}`);
  await rp.close();

  // By touch on a Pixel 7: a long press and a drag on an occurrence asks (OnRecurringEdit); This one is tapped.
  const { devices } = require('playwright');
  const phone = await browser.newContext({ ...devices['Pixel 7'] });
  const tp = await phone.newPage();
  const tErrors = [];
  tp.on('pageerror', (e) => tErrors.push(String(e)));
  await tp.goto(`${base}/demos/?bench=repeats&resources=200`);
  await tp.waitForSelector('.bar.repeat', { timeout: 120000 });
  await tp.waitForTimeout(800);
  const tc = await phone.newCDPSession(tp);
  const wait = (n) => tp.waitForTimeout(n);
  const t = (type, pts) => tc.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  await tp.evaluate(() => window.__hooks.splice(0));
  const rb = await tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport');
    const grid = v.querySelector('.tl-labels')?.getBoundingClientRect().right ?? 0;
    const b = [...document.querySelectorAll('.tl-body .bar.repeat')].map((e) => ({ id: e.dataset.id, r: e.getBoundingClientRect() }))
      .find((b) => b.r.width > 12 && b.r.left > grid + 10 && b.r.right < innerWidth - 60 && b.r.top > v.getBoundingClientRect().top + 70 && b.r.bottom < innerHeight - 120);
    return b ? { id: b.id, x: Math.round(b.r.left + b.r.width / 2), y: Math.round(b.r.top + b.r.height / 2) } : null;
  });
  if (rb) {
    await t('touchStart', [{ x: rb.x, y: rb.y, id: 1 }]); await wait(650);
    for (let i = 1; i <= 12; i++) { await t('touchMove', [{ x: rb.x + (40 * i) / 12, y: rb.y, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(400);
  }
  const ask = (await tp.evaluate(() => window.__hooks.splice(0))).filter((l) => l.startsWith('ask '));
  const choice = await tp.evaluate(() => { const b = document.querySelector('.bench-choice[data-choice="ThisOne"]'); if (!b || !b.offsetWidth) return null; const r = b.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; });
  if (choice) { await t('touchStart', [{ x: choice.x, y: choice.y, id: 1 }]); await wait(40); await t('touchEnd', []); await wait(300); }
  const answer = (await tp.evaluate(() => window.__hooks.splice(0))).filter((l) => l.startsWith('answer '));
  const moved = await tp.evaluate(() => document.querySelector('#bench-status')?.textContent ?? '');
  check(!!rb && ask.length === 1 && /^ask (Move|Resize) /.test(ask[0]) && !!choice && answer.join() === 'answer ThisOne' && tErrors.length === 0,
    `repeats, touch (Pixel 7): a long press and a drag on an occurrence asks (${ask.join(' | ')}), This one tapped answers it (${answer.join(' | ')}; ${moved})${tErrors.length ? ': ' + [...new Set(tErrors)].join(' | ') : ''}`);
  await phone.close();
}

// ---- 0.7.0 part 3: time zones (the gallery's ?bench=timeline&zone=Europe/Stockholm page: 20,000 events kept in UTC) ----
// Shown in Stockholm from the Monday before the clocks go forward (Sunday 28 March 2027, a day of 23 hours): a scroll
// across the change, the day drawn 23/24 as wide and marked, and drags onto it (never into the hour the clocks skip).
const recStart = (p) => p.evaluate(() => {
  window.__rec = { times: [], running: true, last: performance.now() };
  const tick = (t) => { const r = window.__rec; r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
  requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
});
const recStop = (p) => p.evaluate(() => { window.__rec.running = false; return window.__rec.times.slice(1); });
if (hasGallery && want('zones')) {
  const zp = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const zErrors = [];
  zp.on('pageerror', (e) => zErrors.push(String(e)));
  zp.on('console', (m) => { if (m.type() === 'error') zErrors.push(m.text()); });
  await zp.goto(`${base}/demos/?bench=timeline&zone=Europe/Stockholm&resources=${resources}&events=${perResource}`);
  await zp.waitForSelector('.bar', { timeout: 120000 });
  await zp.waitForTimeout(800);
  // Hours on screen (about 24 px an hour), so the day of the change is some 550 px wide and its hours can be aimed at.
  await zp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
  const zAt = await zp.evaluate(() => { const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: v.left + v.width * 0.6, y: v.top + 300 }; });
  await zp.mouse.move(zAt.x, zAt.y);
  for (let i = 0; i < 4; i++) { await zp.keyboard.down('Control'); await zp.mouse.wheel(0, -120); await zp.keyboard.up('Control'); await zp.waitForTimeout(150); }
  await zp.waitForTimeout(1200);
  await zp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
  await zp.waitForTimeout(600);
  await recStart(zp);
  const zScroll = await zp.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    let dst = null;
    for (let i = 0; i < 1500 && !dst; i++) {
      vp.scrollLeft += 24;
      vp.scrollTop += Math.floor(i / 40) % 2 ? -12 : 12;
      await new Promise((r) => requestAnimationFrame(r));
      const t = document.querySelector('.tl-header .tl-tick.dst');
      const r = t?.getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
      if (t && r.left > pane + 40 && r.right < vp.getBoundingClientRect().right - 40) dst = { text: t.textContent, left: r.left, width: r.width, steps: i };
    }
    // On past the change by as much again.
    for (let i = 0; i < 120; i++) { vp.scrollLeft += 24; await new Promise((r) => requestAnimationFrame(r)); }
    vp.scrollLeft -= 120 * 24;
    await new Promise((r) => setTimeout(r, 300));
    const days = [...document.querySelectorAll('.tl-header .tl-tick.major:not(.dst)')].map((t) => t.getBoundingClientRect().width);
    return { dst, day: Math.max(0, ...days) };
  });
  const zs = stats(await recStop(zp));
  results['zone: scroll across a 23-hour day'] = zs;
  check(zs.over33 === 0 && !!zScroll.dst && /23/.test(zScroll.dst.text) && Math.abs(zScroll.dst.width - (zScroll.day * 23) / 24) < 2,
    `zone (Europe/Stockholm): a scroll across the change paints every frame in time (${zs.over33} of ${zs.n} over 33 ms, max ${ms(zs.max)}); the day reads “${zScroll.dst?.text}” and is ${Math.round(zScroll.dst?.width ?? 0)} px against ${Math.round(zScroll.day)} for a day`);
  // Drags: bars on the rows shown, each dragged so that its start lands at 02:30 on the day of the change.
  const dst = await zp.evaluate(() => { const r = document.querySelector('.tl-header .tl-tick.dst').getBoundingClientRect(); return { left: r.left, width: r.width }; });
  const target = dst.left + (dst.width / 23) * 2.5;
  const zDrags = [];
  await recStart(zp);
  for (let k = 0; k < 6; k++) {
    const b = await zp.evaluate(([k, target]) => {
      const v = document.querySelector('.tl-viewport').getBoundingClientRect();
      const pane = document.querySelector('.tl-labels').getBoundingClientRect().right;
      const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((e) => ({ id: e.dataset.id, r: e.getBoundingClientRect() }))
        .filter((b) => b.r.width > 30 && b.r.left > pane + 20 && b.r.left < v.right - 200 && Math.abs(b.r.left - target) > 60 && b.r.top > v.top + 80 && b.r.bottom < v.bottom - 40);
      const b = bars[(k * 5) % Math.max(1, bars.length)];
      return b ? { id: b.id, x: b.r.left + 4, y: b.r.top + b.r.height / 2 } : null;
    }, [k, target]);
    if (!b) continue;
    await zp.mouse.move(b.x + 6, b.y);
    await zp.mouse.down();
    await zp.mouse.move(target + 6, b.y, { steps: 24 });
    await zp.mouse.up();
    await zp.waitForTimeout(250);
    zDrags.push(await zp.evaluate((id) => {
      const e = document.querySelector(`.tl-body .bar[data-id="${id}"]`);
      return { tip: e?.dataset.tip ?? '', label: e?.getAttribute('aria-label') ?? '' };
    }, b.id));
  }
  const zd = stats(await recStop(zp));
  results['zone: drags onto the day of the change'] = zd;
  const skipped = zDrags.filter((d) => /28 Mar 02:/.test(d.tip));
  const onDay = zDrags.filter((d) => /28 Mar/.test(d.tip));
  check(zd.over33 === 0 && zDrags.length >= 5 && skipped.length === 0 && onDay.length > 0,
    `zone (Europe/Stockholm): ${zDrags.length} drags onto 02:30 of the change paint every frame in time (${zd.over33} of ${zd.n} over 33 ms, max ${ms(zd.max)}); ${onDay.length} start on 28 March, none in the hour the clocks skip (${zDrags.map((d) => d.tip.split('\n').find((l) => /\d\d:\d\d/.test(l)) ?? '?').slice(0, 3).join(' | ')})`);
  check(zErrors.length === 0, `zone: no page errors${zErrors.length ? ': ' + [...new Set(zErrors)].join(' | ') : ''}`);
  await zp.close();
}

// ---- 0.7.0 part 3: right to left (the gallery's ?bench=timeline&locale=ar page: 20,000 events in Arabic, mirrored) ----
if (hasGallery && want('rtl')) {
  const ap = await browser.newPage({ viewport: { width: 1440, height: 900 } });
  const aErrors = [];
  ap.on('pageerror', (e) => aErrors.push(String(e)));
  ap.on('console', (m) => { if (m.type() === 'error') aErrors.push(m.text()); });
  await ap.goto(`${base}/demos/?bench=timeline&locale=ar&resources=${resources}&events=${perResource}`);
  await ap.waitForSelector('.bar', { timeout: 120000 });
  await ap.waitForTimeout(800);
  const layout = await ap.evaluate(() => {
    const v = document.querySelector('.tl-viewport').getBoundingClientRect();
    const g = document.querySelector('.tl-labels').getBoundingClientRect();
    return { namesRight: g.right > v.right - 20 && g.left > v.left + v.width / 2, dir: document.querySelector('.tl-viewport').dataset.loc?.split('|')[2] };
  });
  // Scroll: on through the plan and down the rows, as in the main scroll run.
  await recStart(ap);
  await ap.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    for (let i = 0; i < 600; i++) {
      vp.scrollLeft += 20;
      vp.scrollTop += 36;
      await new Promise((r) => requestAnimationFrame(r));
    }
  });
  const as = stats(await recStop(ap));
  results['right to left: scroll'] = as;
  check(as.over33 === 0 && layout.namesRight, `right to left (ar): the names stand on the right (${layout.dir}) and a scroll paints every frame in time (${as.over33} of ${as.n} over 33 ms, max ${ms(as.max)})`);
  // Drags to the left: later in right to left (the bar ends further left, its start later).
  await ap.evaluate(() => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 600; vp.scrollLeft = 400; });
  await ap.waitForTimeout(400);
  const moves = [];
  await recStart(ap);
  for (let k = 0; k < 6; k++) {
    const b = await ap.evaluate((k) => {
      const v = document.querySelector('.tl-viewport').getBoundingClientRect();
      const g = document.querySelector('.tl-labels').getBoundingClientRect();
      const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((e) => ({ id: e.dataset.id, r: e.getBoundingClientRect() }))
        .filter((b) => b.r.width > 40 && b.r.left > v.left + 260 && b.r.right < g.left - 40 && b.r.top > v.top + 100 && b.r.bottom < v.bottom - 60);
      const b = bars[(k * 7) % Math.max(1, bars.length)];
      return b ? { id: b.id, x: b.r.left + b.r.width / 2, y: b.r.top + b.r.height / 2, right: b.r.right } : null;
    }, k);
    if (!b) continue;
    await ap.mouse.move(b.x, b.y);
    await ap.mouse.down();
    await ap.mouse.move(b.x - 180, b.y, { steps: 24 });
    await ap.mouse.up();
    await ap.waitForTimeout(250);
    // In right to left a bar's start is its right edge: later is further left.
    const after = await ap.evaluate((id) => document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.getBoundingClientRect().right ?? null, b.id);
    moves.push(after === null ? null : after - b.right);
  }
  const ad = stats(await recStop(ap));
  results['right to left: drag to the left (later)'] = ad;
  check(ad.over33 === 0 && moves.length >= 5 && moves.every((d) => d !== null && d < -60),
    `right to left (ar): ${moves.length} drags to the left move their bars left, which is later (${moves.map((d) => Math.round(d ?? 0)).join(', ')} px), every frame in time (${ad.over33} of ${ad.n} over 33 ms, max ${ms(ad.max)})`);
  check(aErrors.length === 0, `right to left: no page errors${aErrors.length ? ': ' + [...new Set(aErrors)].join(' | ') : ''}`);
  await ap.close();

  // By touch on a Pixel 7: a long press on a bar and a drag to the left moves it later; a swipe to the right scrolls on.
  const { devices } = require('playwright');
  const phone = await browser.newContext({ ...devices['Pixel 7'] });
  const tp = await phone.newPage();
  const tErrors = [];
  tp.on('pageerror', (e) => tErrors.push(String(e)));
  await tp.goto(`${base}/demos/?bench=timeline&locale=ar&resources=200&events=20`);
  await tp.waitForSelector('.bar', { timeout: 120000 });
  await tp.waitForTimeout(800);
  const tc = await phone.newCDPSession(tp);
  const wait = (n) => tp.waitForTimeout(n);
  const t = (type, pts) => tc.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  await tp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 300; });
  await wait(500);
  const pick = () => tp.evaluate(() => {
    const v = document.querySelector('.tl-viewport').getBoundingClientRect();
    const g = document.querySelector('.tl-labels').getBoundingClientRect();
    const bars = [...document.querySelectorAll('.tl-body .bar:not(.milestone)')].map((b) => ({ id: b.dataset.id, r: b.getBoundingClientRect() }))
      .filter((b) => b.r.width > 30 && b.r.right < g.left - 10 && b.r.left > v.left + 70 && b.r.top > v.top + 60 && b.r.bottom < v.bottom - 30).sort((a, b) => b.r.width - a.r.width);
    const x = bars[0];
    return x ? { id: x.id, x: Math.round(x.r.left + x.r.width / 2), y: Math.round(x.r.top + x.r.height / 2), right: x.r.right } : null;
  });
  const tb = await pick();
  let tMoved = null;
  await recStart(tp);
  if (tb) {
    await t('touchStart', [{ x: tb.x, y: tb.y, id: 1 }]); await wait(650);
    for (let i = 1; i <= 16; i++) { await t('touchMove', [{ x: tb.x - (60 * i) / 16, y: tb.y, id: 1 }]); await wait(16); }
    await t('touchEnd', []); await wait(500);
    tMoved = await tp.evaluate((id) => document.querySelector(`.tl-body .bar[data-id="${id}"]`)?.getBoundingClientRect().right ?? null, tb.id);
  }
  const sl0 = await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft);
  await t('touchStart', [{ x: 60, y: 500, id: 1 }]);
  for (let i = 1; i <= 12; i++) { await t('touchMove', [{ x: 60 + 15 * i, y: 500, id: 1 }]); await wait(16); }
  await t('touchEnd', []); await wait(600);
  const sl1 = await tp.evaluate(() => document.querySelector('.tl-viewport').scrollLeft);
  const td = stats(await recStop(tp));
  results['right to left, touch (Pixel 7): drag and swipe'] = td;
  check(!!tb && tMoved !== null && tMoved < tb.right - 30 && sl1 > sl0 && td.over33 === 0 && tErrors.length === 0,
    `right to left, touch (Pixel 7): a long press and a drag to the left moves the bar later (${Math.round((tMoved ?? 0) - (tb?.right ?? 0))} px), a swipe to the right scrolls on (${sl0} → ${sl1}), every frame in time (${td.over33} of ${td.n} over 33 ms)${tErrors.length ? ': ' + [...new Set(tErrors)].join(' | ') : ''}`);
  await phone.close();
}

// ---- report -----------------------------------------------------------------------------------------
const cpu = os.cpus()[0]?.model ?? 'unknown';
const lines = [];
lines.push(load ? `Timeline benchmark: ${load.perf.events.toLocaleString('en')} events, ${load.perf.dependencies.toLocaleString('en')} dependencies, ${resources.toLocaleString('en')} resources` : `Timeline benchmark: SECTION=${SECTION}`);
lines.push(`Machine: ${cpu}, ${os.cpus().length} cores; headless Chromium ${browser.version()}`);
lines.push('');
if (want('main')) {
lines.push(`Download   .wasm ${(wasmSize / 1024).toFixed(0)} KB (uncompressed)`);
lines.push(`Load       runtime started ${ms(load.boot)} ms · project generated + scheduled in C# ${ms(load.perf.createMs)} ms · timeline mounted ${ms(load.mounted)} ms · first bars ${ms(load.firstBar)} ms after navigation`);
lines.push(`Critical   path computed in ${ms(criticalMs)} ms (${criticalText.trim()})`);
lines.push(...lines0);
lines.push(`Grid       sort of ${resources.toLocaleString('en')} rows ${ms(sortMs)} ms in C# (longest of three) · fold of a ${Math.ceil(resources / 8).toLocaleString('en')}-row group: rows rebuilt in ${ms(foldFrames.rowsMs)} ms, handler ${ms(foldFrames.handler)} ms`);
}
lines.push('');
lines.push('Frame times (ms) while ...');
for (const [name, s] of Object.entries(results)) {
  lines.push(row(name, s));
  if (s.rerenders !== undefined) {
    lines.push(`${''.padEnd(34)} C# re-renders ${s.rerenders} (${ms(s.csharpMs)} ms in C# in total) · bars added ${s.added} · long tasks ${s.longTasks}`);
  }
  if (s.groupDrop) {
    lines.push(`${''.padEnd(34)} drop: ${s.moved} events moved as one edit · whole handler ${ms(s.groupDrop.avg)} ms (max ${ms(s.groupDrop.max)})`);
  }
  if (s.dropHandler) {
    lines.push(`${''.padEnd(34)} drop: engine ${ms(s.engine.avg)} ms + re-render ${ms(s.render.avg)} ms (avg ${s.changed.toFixed(1)} events changed) · whole handler ${ms(s.dropHandler.avg)} ms · to next frame ${ms(s.dropToFrame.avg)} ms (max ${ms(s.dropToFrame.max)})`);
  }
}
lines.push('');
if (want('main')) lines.push(`Weeks zoom: ${weeksBars.canvas} bars drawn on the canvas (last draw ${weeksBars.drawMs?.toFixed(2)} ms), ${weeksBars.dom} bar elements`);
lines.push('');
lines.push(...checks);
console.log(lines.join('\n'));
if (errors.length) { console.error('Page errors:\n' + [...new Set(errors)].join('\n')); process.exitCode = 1; }
await browser.close();
server.close();
