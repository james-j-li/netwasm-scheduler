// The stress benchmark: loads the published timeline in Chromium and measures what decides whether a
// WebAssembly scheduler is usable - load, scrolling, dragging, and the engine's own passes.
//
//   dotnet publish src/Scheduling.Web -c Release -o artifacts/web
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery   # 0.7.0: the callback pages
//   node bench/timeline.mjs artifacts/web [resources=1000] [eventsPerResource=20] [gallery=artifacts/gallery]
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
const errors = [];
page.on('pageerror', (e) => errors.push(String(e)));
page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });

const results = {};
const checks = [];
const check = (ok, what) => { checks.push(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) process.exitCode = 1; };
const hasGallery = await exists(join(galleryRoot, 'index.html'));
// ---- 0.7.0 part 3: repeating (the gallery's ?bench=repeats page: a daily series that never ends on each of 200 rows) ------
if (hasGallery) {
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

for (const [n,s] of Object.entries(results)) console.log(row(n,s)); console.log(checks.join("\n")); await browser.close(); server.close();
