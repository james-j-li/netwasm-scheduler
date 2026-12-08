// The stress benchmark: loads the published timeline in Chromium and measures what decides whether a
// WebAssembly scheduler is usable - load, scrolling, dragging, and the engine's own passes.
//
//   dotnet publish src/Scheduling.Web -c Release -o artifacts/web
//   node bench/timeline.mjs artifacts/web [resources=1000] [eventsPerResource=20]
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
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };

const exists = async (p) => { try { return (await stat(p)).isFile(); } catch { return false; } };
const server = createServer(async (req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (path.endsWith('/')) path += 'index.html';
  const file = join(root, path);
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
const errors = [];
page.on('pageerror', (e) => errors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });

// ---- load ---------------------------------------------------------------------------------------
await page.goto(`${base}/?resources=${resources}&events=${perResource}`);
await page.waitForSelector('.bar', { timeout: 120000 });
const load = await page.evaluate(() => {
  const at = (name) => performance.getEntriesByName(name)[0]?.startTime;
  return { boot: at('sched:boot'), data: at('sched:data'), mounted: at('sched:mounted'), firstBar: performance.now(), perf: { ...window.__schedPerf } };
});
const wasmBytes = (await readdir(join(root, 'browser'))).filter((f) => f.endsWith('.wasm'));
const wasmSize = (await stat(join(root, 'browser', wasmBytes[0]))).size;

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

const results = {};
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
const weeksBars = await page.evaluate(() => ({ dom: document.querySelectorAll('.bar').length, canvas: window.__schedPerf.overviewBars, drawMs: window.__schedPerf.overviewDrawMs }));
await zoom('Days');

// ---- dragging -------------------------------------------------------------------------------------
// The gesture is driven from Node (real pointer events) while a frame recorder runs in the page.
async function gesture(name, toDx, toDy, mode, count = 8) {
  const before = (await page.evaluate(() => window.__schedPerf.drops.length));
  const all = [];
  const engine = [];
  for (let i = 0; i < count; i++) {
    // Rows grow with their lanes, so a screen may hold no bar that suits: look a little further down.
    let box = null;
    for (let tries = 0; !box && tries < 20; tries++) {
      await page.evaluate(([i, t]) => { const vp = document.querySelector('.tl-viewport'); vp.scrollTop = 800 + i * 1200 + t * 400; vp.scrollLeft = 300 + i * 150; }, [i, tries]);
      await page.waitForTimeout(150);
      box = await page.evaluate((i) => {
        const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
        const bars = [...document.querySelectorAll('.bar')].map((b) => b.getBoundingClientRect())
          .filter((r) => r.width > 60 && r.left > vp.left + 300 && r.right < vp.right - 300 && r.top > vp.top + 140 && r.bottom < vp.bottom - 140);
        if (!bars.length) return null;
        const r = bars[(i * 7) % bars.length];
        return { x: r.left, y: r.top + r.height / 2, w: r.width };
      }, i);
    }
    if (!box) throw new Error(`${name}: no bar to drag`);
    const sx = mode === 'resize' ? box.x + box.w - 3 : box.x + 20;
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
const criticalText = await page.textContent('.critical-note');
const criticalMs = Number(/computed in ([\d.]+) ms/.exec(criticalText)?.[1]);
await gesture('drag with critical path shown', 220, 0, 'move', 4);

// ---- correctness checks (the benchmark fails rather than measure a broken page) ----------------------
const checks = [];
const check = (ok, what) => { checks.push(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) process.exitCode = 1; };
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
check(weeksBars.dom === 0 && weeksBars.canvas > 50, `Weeks zoom draws its bars on a canvas (${weeksBars.canvas} drawn, ${weeksBars.dom} elements)`);
const deps = await page.evaluate(() => (document.querySelector('.tl-dep')?.getAttribute('d') ?? '').split('M').length - 1);
check(deps > 50, `dependency lines are drawn at Days zoom (${deps} path segments)`);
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
const selectedBar = () => page.evaluate(() => {
  const b = document.querySelector('.bar.selected');
  if (!b) return null;
  const r = b.getBoundingClientRect();
  return { id: b.dataset.id, x: r.left, name: b.getAttribute('aria-label') };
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

await page.fill('#find', 'Job 777 ');
await page.press('#find', 'Enter');
await page.waitForFunction(() => document.querySelector('.bar.selected')?.getAttribute('aria-label')?.startsWith('Job 777 '), null, { timeout: 5000 });
await page.waitForFunction(() => document.querySelector('.bar.tl-pulse'), null, { timeout: 5000 });
check(true, 'find reveals the event: scrolled to, selected, pulsing');
await settle();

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
await page.waitForFunction(() => document.querySelector('[data-zoom=Hours]')?.getAttribute('aria-pressed') === 'true', null, { timeout: 3000 });
await page.waitForTimeout(100);
const hoursAfter = await timeAt(hoverOn.x);
check(Math.abs(hoursAfter - hoursBefore) < 0.25, `Ctrl+wheel zooms in about the pointer (time under it ${hoursBefore.toFixed(2)} h → ${hoursAfter.toFixed(2)} h)`);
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

// ---- report -----------------------------------------------------------------------------------------
const cpu = os.cpus()[0]?.model ?? 'unknown';
const lines = [];
lines.push(`Timeline benchmark: ${load.perf.events.toLocaleString('en')} events, ${load.perf.dependencies.toLocaleString('en')} dependencies, ${resources.toLocaleString('en')} resources`);
lines.push(`Machine: ${cpu}, ${os.cpus().length} cores; headless Chromium ${browser.version()}`);
lines.push('');
lines.push(`Download   .wasm ${(wasmSize / 1024).toFixed(0)} KB (uncompressed)`);
lines.push(`Load       runtime started ${ms(load.boot)} ms · project generated + scheduled in C# ${ms(load.perf.createMs)} ms · timeline mounted ${ms(load.mounted)} ms · first bars ${ms(load.firstBar)} ms after navigation`);
lines.push(`Critical   path computed in ${ms(criticalMs)} ms (${criticalText.trim()})`);
lines.push('');
lines.push('Frame times (ms) while ...');
for (const [name, s] of Object.entries(results)) {
  lines.push(row(name, s));
  if (s.rerenders !== undefined) {
    lines.push(`${''.padEnd(34)} C# re-renders ${s.rerenders} (${ms(s.csharpMs)} ms in C# in total) · bars added ${s.added} · long tasks ${s.longTasks}`);
  }
  if (s.dropHandler) {
    lines.push(`${''.padEnd(34)} drop: engine ${ms(s.engine.avg)} ms + re-render ${ms(s.render.avg)} ms (avg ${s.changed.toFixed(1)} events changed) · whole handler ${ms(s.dropHandler.avg)} ms · to next frame ${ms(s.dropToFrame.avg)} ms (max ${ms(s.dropToFrame.max)})`);
  }
}
lines.push('');
lines.push(`Weeks zoom: ${weeksBars.canvas} bars drawn on the canvas (last draw ${weeksBars.drawMs?.toFixed(2)} ms), ${weeksBars.dom} bar elements`);
lines.push('');
lines.push(...checks);
console.log(lines.join('\n'));
if (errors.length) { console.error('Page errors:\n' + [...new Set(errors)].join('\n')); process.exitCode = 1; }
await browser.close();
server.close();
