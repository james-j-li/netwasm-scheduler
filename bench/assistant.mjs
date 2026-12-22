// 0.9.0: the assistant's benchmark: the gallery's ?bench=assistant page (DemoProject's 20,000 events on a timeline) in
// Chromium.
//
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
//   node bench/assistant.mjs artifacts/gallery [results.txt]
//
// Each query (find by text, late, free time for three people, load, conflicts, the critical path, what changed, explain)
// is run once to warm up and then three times, timed inside WebAssembly; the best of the three must be under 16 ms. A
// levelling proposal over the first 140 rows and three weeks (hundreds of events) is proposed, previewed as ghosts and
// accepted, with every frame timed from the click on (the click's own frame of work included): none may be over 33 ms.
// Then Undo puts every event back. On a Pixel 7 the same preview and accept by touch. Then My schedule (?bench=my) with
// 5,000 events for one person on a Pixel 7: the agenda scrolled and the week strip swiped by touch, every frame timed.
// Headless Chromium in a container is slower than a laptop: run a failing check again on its own before concluding. CI
// runs it with FRAMES=warn: a slow frame or query is a WARN line there.
import { createServer } from 'node:http';
import { readFile, stat, writeFile } from 'node:fs/promises';
import { extname, join } from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium, devices } = require('playwright');
const root = process.argv[2] ?? 'artifacts/gallery';
const out = process.argv[3];
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };
const exists = async (p) => { try { return (await stat(p)).isFile(); } catch { return false; } };
const server = createServer(async (req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname).replace(/^\/demos/, '');
  if (path.endsWith('/')) path += 'index.html';
  const file = join(root, path);
  if (!(await exists(file))) { res.writeHead(404).end(); return; }
  res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' }).end(await readFile(file));
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}/demos/`;

const stats = (xs) => {
  const s = [...xs].sort((a, b) => a - b);
  const at = (q) => s[Math.min(s.length - 1, Math.floor(q * s.length))] ?? 0;
  return { n: s.length, avg: s.reduce((a, b) => a + b, 0) / Math.max(1, s.length), p50: at(0.5), p95: at(0.95), max: s[s.length - 1] ?? 0, over33: s.filter((x) => x > 33.4).length };
};
const ms = (x) => x.toFixed(1);
const lines = [];
const checks = [];
const check = (ok, what) => { checks.push(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) process.exitCode = 1; };
const warnFrames = process.env.FRAMES === 'warn';
const warnings = [];
const inTime = (ok, what) => {
  if (ok) return true;
  if (warnFrames) { warnings.push(`WARN ${what}`); return true; }
  return false;
};
const row = (name, s) => {
  lines.push(`${name.padEnd(44)} avg ${ms(s.avg).padStart(6)}  p50 ${ms(s.p50).padStart(6)}  p95 ${ms(s.p95).padStart(6)}  max ${ms(s.max).padStart(6)}  >33ms ${String(s.over33).padStart(3)}/${s.n}`);
  return s;
};
const record = async (page, work) => {
  await page.evaluate(() => {
    const r = { times: [], running: true, last: performance.now() };
    const tick = (t) => { r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick); };
    requestAnimationFrame((t) => { r.last = t; requestAnimationFrame(tick); });
    window.__rec = r;
  });
  await work();
  return page.evaluate(async () => {
    await new Promise((d) => requestAnimationFrame(() => requestAnimationFrame(d)));
    window.__rec.running = false;
    return window.__rec.times.slice(1);
  });
};
const frame = (page) => page.evaluate(() => new Promise((d) => requestAnimationFrame(() => requestAnimationFrame(d))));
const result = async (page, id) => {
  await page.evaluate(() => { document.querySelector('#bench-out').dataset.seen = document.querySelector('#bench-out').textContent; });
  await page.click(`#${id}`);
  await page.waitForFunction(() => { const o = document.querySelector('#bench-out'); return o.textContent !== o.dataset.seen || o.dataset.same; }, null, { timeout: 60000 }).catch(() => {});
  const text = await page.evaluate(() => document.querySelector('#bench-out').textContent);
  const m = text.match(/^(\S+) ([\d.]+) ms (-?\d+)$/);
  return m ? { name: m[1], ms: +m[2], count: +m[3] } : { name: id, ms: NaN, count: NaN };
};

const browser = await chromium.launch();
const errors = [];
const watch = (page) => {
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
};

// ---- the queries over 20,000 events ---------------------------------------------------------------------------------
{
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=assistant&resources=1000&events=20`);
  await page.waitForSelector('[data-demo-box] .bar, .g-box .bar', { timeout: 120000 });
  lines.push(`20,000 events: loaded in ${Date.now() - t0} ms`);
  for (const id of ['q-find', 'q-late', 'q-free', 'q-load', 'q-conflicts', 'q-critical', 'q-changed', 'q-explain']) {
    const first = await result(page, id);
    const runs = [];
    for (let i = 0; i < 3; i++) runs.push(await result(page, id));
    const best = Math.min(...runs.map((r) => r.ms));
    lines.push(`${id.padEnd(14)} first ${ms(first.ms).padStart(7)} ms  then ${runs.map((r) => ms(r.ms)).join(', ').padEnd(20)} best ${ms(best)} ms  (${first.count} results)`);
    check(inTime(best < 16, `${id}: ${ms(best)} ms`) && Number.isFinite(best) && first.count >= 0, `${id} on 20,000 events: best of three after the first ${ms(best)} ms (under 16 ms; first ${ms(first.ms)} ms, ${first.count} results)`);
  }

  // A levelling proposal: proposed and previewed, accepted, undone; every frame timed.
  let proposed = null;
  const propTimes = await record(page, async () => { proposed = await result(page, 'propose-level'); for (let i = 0; i < 20; i++) await frame(page); });
  const ghosts = await page.evaluate(() => document.querySelectorAll('.asst-ghost').length);
  const prop = row(`propose + preview levelling (${proposed?.count} events)`, stats(propTimes));
  lines.push(`  propose_level (ProposeLevelAsync, a slice a frame): ${ms(proposed?.ms ?? NaN)} ms from the click to the answer for ${proposed?.count} changed events; ${ghosts} ghosts drawn (those near the screen)`);
  const before = await page.evaluate(() => [...document.querySelectorAll('.g-box .bar')].slice(0, 400).map((b) => b.dataset.id + '@' + b.style.left).join('|'));
  let accepted = null;
  const accTimes = await record(page, async () => { accepted = await result(page, 'accept'); for (let i = 0; i < 20; i++) await frame(page); });
  const acc = row('accept (one undo step)', stats(accTimes));
  const after = await page.evaluate(() => ({ ghosts: document.querySelectorAll('.asst-ghost').length, status: document.querySelector('#bench-status').textContent }));
  lines.push(`  accept: ${ms(accepted?.ms ?? NaN)} ms; “${after.status.slice(0, 90)}”`);
  await result(page, 'undo'); await frame(page);
  const undone = await page.evaluate(() => [...document.querySelectorAll('.g-box .bar')].slice(0, 400).map((b) => b.dataset.id + '@' + b.style.left).join('|'));
  check(proposed?.count >= 500 && ghosts > 0 && inTime(prop.over33 === 0, `preview: ${prop.over33} frames over 33 ms`),
    `a levelling proposal touching ${proposed?.count} events (500 or more) is previewed with ${ghosts} ghosts; ${prop.over33} of ${prop.n} frames from the click on over 33 ms (max ${ms(prop.max)})`);
  check(accepted?.count === proposed?.count && after.ghosts === 0 && inTime(acc.over33 === 0, `accept: ${acc.over33} frames over 33 ms`),
    `accepting it applies all ${accepted?.count} changes and clears the ghosts; ${acc.over33} of ${acc.n} frames from the click on over 33 ms (max ${ms(acc.max)})`);
  check(undone === before, `one Undo puts the bars on screen back where they were`);
  await page.close();
}

// ---- a Pixel 7, by touch: preview and accept ------------------------------------------------------------------------------
{
  const context = await browser.newContext({ ...devices['Pixel 7'] });
  const page = await context.newPage();
  watch(page);
  const cdp = await context.newCDPSession(page);
  const tap = async (sel) => {
    const p = await page.evaluate((sel) => { const e = document.querySelector(sel); e.scrollIntoView({ block: 'center' }); const r = e.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height / 2 }; }, sel);
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: p.x, y: p.y, id: 1 }] });
    await page.waitForTimeout(40);
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  };
  await page.goto(`${base}?bench=assistant&resources=1000&events=20`);
  await page.waitForSelector('.g-box .bar', { timeout: 120000 });
  const seen = () => page.evaluate(() => document.querySelector('#bench-out').textContent);
  const s0 = await seen();
  const t1 = await record(page, async () => { await tap('#propose-level'); await page.waitForFunction((s0) => document.querySelector('#bench-out').textContent !== s0, s0, { timeout: 60000 }); for (let i = 0; i < 20; i++) await frame(page); });
  const s1 = await seen();
  const t2 = await record(page, async () => { await tap('#accept'); await page.waitForFunction((s1) => document.querySelector('#bench-out').textContent !== s1, s1, { timeout: 60000 }); for (let i = 0; i < 20; i++) await frame(page); });
  const s2 = await seen();
  const a = row('Pixel 7: tap Propose levelling', stats(t1));
  const b = row('Pixel 7: tap Accept', stats(t2));
  check(/^propose-level .* [1-9]\d*$/.test(s1) && /^accept .* [1-9]\d*$/.test(s2) && inTime(a.over33 + b.over33 === 0, `Pixel 7: ${a.over33 + b.over33} frames over 33 ms`),
    `Pixel 7 by touch: a tap proposes and previews the levelling (“${s1}”), a tap accepts it (“${s2}”); ${a.over33 + b.over33} frames from the taps on over 33 ms`);
  await context.close();
}

// ---- My schedule with 5,000 events for one person, on a Pixel 7 by touch: the agenda scrolled, the week strip swiped -----
{
  const context = await browser.newContext({ ...devices['Pixel 7'] });
  const page = await context.newPage();
  watch(page);
  const cdp = await context.newCDPSession(page);
  const touch = (type, pts) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  const swipe = async (x, y, dx, dy, steps = 10) => {
    await touch('touchStart', [{ x, y, id: 1 }]);
    for (let i = 1; i <= steps; i++) { await touch('touchMove', [{ x: x + (dx * i) / steps, y: y + (dy * i) / steps, id: 1 }]); await page.waitForTimeout(16); }
    await touch('touchEnd', []);
  };
  const mid = (sel) => page.evaluate((sel) => { const r = document.querySelector(sel).getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), h: r.height }; }, sel);
  const t0 = Date.now();
  await page.goto(`${base}?bench=my&events=5000`);
  await page.waitForSelector('.my-item', { timeout: 120000 });
  const out0 = await page.evaluate(() => document.querySelector('#bench-out').textContent);
  lines.push(`My schedule, 5,000 events for one person: loaded in ${Date.now() - t0} ms (“${out0}”)`);
  // The agenda: four swipes up, then two back.
  const body = await mid('.my-body');
  const top0 = await page.evaluate(() => document.querySelector('.my-body').scrollTop);
  const scrollTimes = await record(page, async () => {
    for (let i = 0; i < 4; i++) { await swipe(body.x, body.y + body.h / 3, 0, -Math.round(body.h / 2)); await page.waitForTimeout(120); }
    for (let i = 0; i < 2; i++) { await swipe(body.x, body.y - body.h / 4, 0, Math.round(body.h / 3)); await page.waitForTimeout(120); }
    for (let i = 0; i < 20; i++) await frame(page);
  });
  const top1 = await page.evaluate(() => document.querySelector('.my-body').scrollTop);
  const items = await page.evaluate(() => document.querySelectorAll('.my-item').length);
  const sc = row('Pixel 7: My schedule agenda scrolled', stats(scrollTimes));
  check(top1 > top0 && items >= 25 && inTime(sc.over33 === 0, `My schedule agenda scroll: ${sc.over33} frames over 33 ms`),
    `Pixel 7 by touch: the agenda of a day with ${items} events scrolls (${top0} to ${top1} px); ${sc.over33} of ${sc.n} frames over 33 ms (max ${ms(sc.max)})`);
  // The week tab, then eight swipes to the next week and four back.
  const tab = await mid('[data-my-tab="week"]');
  await touch('touchStart', [{ x: tab.x, y: tab.y, id: 1 }]); await page.waitForTimeout(40); await touch('touchEnd', []);
  await page.waitForSelector('.my-strip', { timeout: 10000 });
  await frame(page);
  const day0 = await page.evaluate(() => document.querySelector('#bench-out').textContent.split(' · ')[1]);
  const strip = await mid('.my-strip');
  // A finger that takes over 900 ms is not a swipe to the page (myschedule.mjs), and on a busy runner the twelve calls of
  // one synthetic swipe can take that long (once in CI: eleven of the twelve counted). So a swipe this script took over
  // 900 ms with, and that the page did not take, is made again; a faster one that moves nothing still fails the count below.
  const shownDay = () => page.evaluate(() => document.querySelector('#bench-out').textContent.split(' · ')[1]);
  const weekSwipe = async (x, dx) => {
    for (let attempt = 0; attempt < 3; attempt++) {
      const before = await shownDay();
      const t = Date.now();
      await swipe(x, strip.y, dx, 0, 8);
      const took = Date.now() - t;
      // The page's answer is waited for (not a fixed few frames: a slow page that did take the swipe must not get a second).
      const moved = await page.waitForFunction((b) => document.querySelector('#bench-out').textContent.split(' · ')[1] !== b, before, { timeout: 1500 }).then(() => true, () => false);
      // This script's time is at least the page's: under 900 ms here and nothing moved is a swipe the page lost, left to fail.
      if (moved || took <= 900) return;
    }
  };
  // What the page saw of the fingers, said when the count is wrong: s/e/c (start, end, cancel), ms, x, "!" off the strip.
  await page.evaluate(() => {
    window.__touches = [];
    for (const type of ['touchstart', 'touchend', 'touchcancel']) {
      addEventListener(type, (e) => window.__touches.push(type[5] + Math.round(performance.now()) + ':' + Math.round(e.changedTouches[0]?.clientX ?? -1)
        + (e.target.closest?.('[data-my-swipe]') ? '' : '!')), { capture: true, passive: true });
    }
  });
  const swipeTimes = await record(page, async () => {
    for (let i = 0; i < 8; i++) { await weekSwipe(strip.x + 120, -240); await page.waitForTimeout(100); }
    for (let i = 0; i < 4; i++) { await weekSwipe(strip.x - 120, 240); await page.waitForTimeout(100); }
    for (let i = 0; i < 20; i++) await frame(page);
  });
  const day1 = await page.evaluate(() => document.querySelector('#bench-out').textContent.split(' · ')[1]);
  const weeks = Math.round((Date.parse(day1) - Date.parse(day0)) / (7 * 864e5));
  const chips = await page.evaluate(() => [...document.querySelectorAll('.my-chipday')].filter((c) => c.querySelector('.my-load .on')).length);
  const sw = row('Pixel 7: My schedule week strip swiped', stats(swipeTimes));
  check(weeks === 4 && chips === 7 && inTime(sw.over33 === 0, `My schedule week swipes: ${sw.over33} frames over 33 ms`),
    `Pixel 7 by touch: eight swipes on the week strip and four back move ${weeks} weeks on (${day0} to ${day1}), every day with its load dots; ${sw.over33} of ${sw.n} frames over 33 ms (max ${ms(sw.max)})`
    + (weeks === 4 ? '' : ' [touches ' + (await page.evaluate(() => window.__touches.join(' '))) + ']'));
  // A render in the middle of a swipe (the minute's tick, made here by a "shown again") takes the chip under the finger
  // out of the page: the swipe still counts.
  const swiped = page.waitForFunction((b) => document.querySelector('#bench-out').textContent.split(' · ')[1] !== b, day1, { timeout: 3000 }).then(() => true, () => false);
  await touch('touchStart', [{ x: strip.x + 120, y: strip.y, id: 1 }]);
  for (let i = 1; i <= 8; i++) {
    await touch('touchMove', [{ x: strip.x + 120 - 30 * i, y: strip.y, id: 1 }]);
    if (i === 4) await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));
    await page.waitForTimeout(16);
  }
  await touch('touchEnd', []);
  check(await swiped, 'Pixel 7 by touch: a week swipe with a render under the finger still moves the week');
  await context.close();
}

check(errors.length === 0, `no page errors${errors.length ? ': ' + errors.join(' | ') : ''}`);
await browser.close();
server.close();
const text = [...lines, '', ...checks, ...warnings].join('\n');
console.log(text);
if (out) await writeFile(out, text + '\n');
const failed = checks.filter((c) => c.startsWith('FAIL')).length;
console.log(`\n${checks.length - failed} of ${checks.length} checks passed`);
