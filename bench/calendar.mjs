// 0.8.0: the calendar's benchmark: the gallery's ?bench=calendar page in Chromium, every frame timed while it works.
//
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
//   node bench/calendar.mjs artifacts/gallery [results.txt]
//
// A month over 20,000 events: twelve months on with the arrow, a drag of a bar to the next day. A week of 2,000 events:
// a scroll through the hours, a drag, a resize and a new event drawn. On a Pixel 7, by touch: a swipe through the days, a
// long press that draws an event, one that moves an event, a handle that resizes it, and a tap on "+n more".
// A frame over 33 ms fails a check. Headless Chromium in a container is slower than a laptop: compare runs on one machine,
// and run a failing check again on its own before concluding (the machine may have been busy). CI runs it with
// FRAMES=warn: every gesture and its result are still checked there, and a slow frame is reported as a WARN line.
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
// FRAMES=warn (CI: a shared runner's frame times measure the runner): a frame over 33 ms is a WARN line, every other part
// of a check still fails it.
const warnFrames = process.env.FRAMES === 'warn';
const warnings = [];
const inTime = (s) => {
  if (s.over33 === 0) return true;
  if (warnFrames) { warnings.push(`WARN ${s.over33} of ${s.n} frames over 33 ms (max ${s.max.toFixed(1)}): ${s.name}`); return true; }
  return false;
};
const row = (name, s) => {
  const line = `${name.padEnd(40)} avg ${ms(s.avg).padStart(6)}  p50 ${ms(s.p50).padStart(6)}  p95 ${ms(s.p95).padStart(6)}  max ${ms(s.max).padStart(6)}  >33ms ${String(s.over33).padStart(3)}/${s.n}`;
  lines.push(line);
  s.name = name;
  return s;
};

// Frame times while `work` runs (in Node: mouse, touch, clicks), from requestAnimationFrame in the page.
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

const browser = await chromium.launch();
const errors = [];
const watch = (page) => {
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text()); });
};

// ONLY=month,week,list,... runs those parts alone (while working on one).
const only = process.env.ONLY?.split(',');
const part = (name) => !only || only.includes(name);

// ---- the month: 20,000 events ----------------------------------------------------------------------------
if (part('month')) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=calendar&view=month&events=20000`);
  await page.waitForSelector('.cal-month .cal-ev', { timeout: 120000 });
  const loadMs = Date.now() - t0;
  const m0 = await page.evaluate(() => ({ title: document.querySelector('#cal-title').textContent, ev: document.querySelectorAll('.cal-ev').length, more: document.querySelectorAll('.cal-more').length }));
  lines.push(`month, 20,000 events: loaded in ${loadMs} ms; ${m0.ev} bars and items, ${m0.more} “+n more” for ${m0.title}`);
  // One month on and back first, untimed: the first change of month after load runs code for the first time (V8 compiles
  // the wasm lazily), which takes one frame of 40 to 70 ms here about one run in two. Every later change is timed.
  await page.click('#cal-next'); await frame(page); await page.click('#cal-prev'); await frame(page);
  const titles = [];
  const navTimes = await record(page, async () => {
    for (let i = 0; i < 12; i++) {
      await page.click('#cal-next');
      await frame(page);
      titles.push(await page.evaluate(() => document.querySelector('#cal-title').textContent));
    }
  });
  const nav = row('month: twelve months on (a click each)', stats(navTimes));
  lines.push(`  (frames over 33 ms at: ${navTimes.map((t, i) => t > 33.4 ? i : -1).filter((i) => i >= 0).join(", ") || "none"})`);
  check(inTime(nav) && new Set(titles).size === 12, `month: twelve months on over 20,000 events paint every frame in time (${nav.over33} of ${nav.n} over 33 ms, max ${ms(nav.max)}; ${titles[0]} to ${titles[11]})`);
  // Back, and a drag of an item to the next day.
  const back = row('month: twelve months back', stats(await record(page, async () => { for (let i = 0; i < 12; i++) { await page.click('#cal-prev'); await frame(page); } })));
  const backTitle = await page.evaluate(() => document.querySelector('#cal-title').textContent);
  check(inTime(back) && backTitle === m0.title, `month: twelve months back paint every frame in time and return to ${backTitle} (${back.over33} of ${back.n} over 33 ms)`);
  const item = await page.evaluate(() => {
    const e = [...document.querySelectorAll('.cal-month .cal-item, .cal-month .cal-bar:not(.cont-start)')].find((x) => { const r = x.getBoundingClientRect(); return r.width >= 60 && r.top > 200 && r.bottom < innerHeight - 100 && r.left > 100 && r.left < innerWidth - 400; });
    if (!e) return null;
    const r = e.getBoundingClientRect();
    return { id: e.dataset.id, x: Math.round(r.left + 30), y: Math.round(r.top + r.height / 2), w: +document.querySelector('.cal-month').dataset.cellW, label: e.getAttribute('aria-label') };
  });
  let status = '';
  const drag = row('month: a drag to the next day', stats(await record(page, async () => {
    if (!item) return;
    await page.mouse.move(item.x, item.y);
    await page.mouse.down();
    for (let i = 1; i <= 40; i++) { await page.mouse.move(item.x + (item.w * i) / 40, item.y + (i % 3)); await frame(page); }
    await page.mouse.up();
    await frame(page);
    status = await page.evaluate(() => document.querySelector('#bench-status').textContent);
  })));
  const time = item?.label.match(/\d\d:\d\d/)?.[0] ?? '?';
  check(!!item && inTime(drag) && status.includes(time), `month: a drag of an event to the next day paints every frame in time and keeps its time of day (${drag.over33} of ${drag.n} over 33 ms; “${status.slice(0, 70)}”)`);
  await page.close();
}

// ---- the week: 2,000 events -------------------------------------------------------------------------------
if (part('week')) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=calendar&view=week&events=2000&allday=4`);
  await page.waitForSelector('.cal-grid .cal-ev', { timeout: 120000 });
  const loadMs = Date.now() - t0;
  const w0 = await page.evaluate(() => ({ blocks: document.querySelectorAll('.cal-block').length, bars: document.querySelectorAll('.cal-strip .cal-ev').length, title: document.querySelector('#cal-title').textContent }));
  lines.push(`week, 2,000 events: loaded in ${loadMs} ms; ${w0.blocks} blocks, ${w0.bars} all-day bars for ${w0.title}`);
  let reach = { top: 0, deepest: 0, end: 0 };
  const scroll = row('week: a scroll down and up the hours', stats(await record(page, async () => { reach = await page.evaluate(async () => {
    const sc = document.querySelector('.cal-scroll');
    const top = sc.scrollTop;
    let deepest = top;
    for (let i = 0; i < 240; i++) { await new Promise((r) => requestAnimationFrame(r)); sc.scrollTop += i < 120 ? 9 : -9; deepest = Math.max(deepest, sc.scrollTop); }
    return { top, deepest, end: sc.scrollTop };
  }); })));
  check(inTime(scroll) && reach.deepest > reach.top + 40 && reach.end < reach.deepest - 40, `week: scrolling the hours of 2,000 events paints every frame in time (${scroll.over33} of ${scroll.n} over 33 ms, max ${ms(scroll.max)}; ${Math.round(reach.top)} px down to ${Math.round(reach.deepest)} and up to ${Math.round(reach.end)})`);
  // A block in the middle of the screen, wide enough to grab.
  const pick = () => page.evaluate(() => {
    const sc = document.querySelector('.cal-scroll').getBoundingClientRect();
    const e = [...document.querySelectorAll('.cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.width >= 12 && r.height >= 40 && r.top > sc.top + 160 && r.bottom < sc.bottom - 120 && r.left > sc.left + 80 && r.right < sc.right - 260; });
    if (!e) return null;
    const r = e.getBoundingClientRect();
    return { id: e.dataset.id, x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 12), bottom: Math.round(r.bottom - 2), w: +document.querySelector('.cal-grid').dataset.colW };
  });
  const say = () => page.evaluate(() => document.querySelector('#bench-status').textContent);
  const b1 = await pick();
  let s1 = '';
  const drag = row('week: a drag of a block a day on', stats(await record(page, async () => {
    if (!b1) return;
    await page.mouse.move(b1.x, b1.y);
    await page.mouse.down();
    for (let i = 1; i <= 40; i++) { await page.mouse.move(b1.x + (b1.w * i) / 40, b1.y + i); await frame(page); }
    await page.mouse.up();
    await frame(page);
    s1 = await say();
  })));
  check(!!b1 && inTime(drag) && /now starts/.test(s1), `week: a drag among 2,000 events paints every frame in time (${drag.over33} of ${drag.n} over 33 ms, max ${ms(drag.max)}; “${s1.slice(0, 60)}”)`);
  const b2 = await pick();
  let s2 = '';
  const resize = row('week: a resize by the bottom edge', stats(await record(page, async () => {
    if (!b2) return;
    await page.mouse.move(b2.x, b2.bottom);
    await page.mouse.down();
    for (let i = 1; i <= 30; i++) { await page.mouse.move(b2.x, b2.bottom + (60 * i) / 30); await frame(page); }
    await page.mouse.up();
    await frame(page);
    s2 = await say();
  })));
  check(!!b2 && inTime(resize) && /ends/.test(s2), `week: a resize paints every frame in time (${resize.over33} of ${resize.n} over 33 ms, max ${ms(resize.max)}; “${s2.slice(0, 60)}”)`);
  // Drawn at the bottom of the hours, where the events are fewer (or over them: a drawn range may start on top of one only
  // where it is empty; the grid's own layer is under the blocks).
  const spot = await page.evaluate(() => {
    const g = document.querySelector('.cal-grid');
    const sc = document.querySelector('.cal-scroll');
    sc.scrollTop = sc.scrollHeight;
    const r = g.getBoundingClientRect(), w = +g.dataset.colW;
    for (let y = Math.min(r.bottom, innerHeight) - 80; y > r.top + 200; y -= 10) {
      for (let c = 0; c < 7; c++) {
        const x = r.left + (c + 0.5) * w;
        let clear = true;
        for (let dy = 0; dy <= 60 && clear; dy += 6) clear = !document.elementFromPoint(x, y + dy)?.closest('.cal-ev');
        if (clear) return { x: Math.round(x), y: Math.round(y) };
      }
    }
    return null;
  });
  await frame(page);
  let s3 = '';
  const create = row('week: a new event drawn', stats(await record(page, async () => {
    if (!spot) return;
    await page.mouse.move(spot.x, spot.y);
    await page.mouse.down();
    for (let i = 1; i <= 30; i++) { await page.mouse.move(spot.x, spot.y + (48 * i) / 30); await frame(page); }
    await page.mouse.up();
    await frame(page);
    s3 = await say();
  })));
  check(!!spot && inTime(create) && /Added/.test(s3), `week: drawing an event paints every frame in time (${create.over33} of ${create.n} over 33 ms, max ${ms(create.max)}; “${s3.slice(0, 60)}”)`);
  await page.close();
}

// ---- 0.8.0 part 2: the list, 20,000 events in a month ------------------------------------------------------------
if (part('list')) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=calendar&view=list&events=20000`);
  await page.waitForSelector('.cal-list .cal-lrow', { timeout: 120000 });
  const loadMs = Date.now() - t0;
  const l0 = await page.evaluate(() => ({ rows: document.querySelectorAll('.cal-lrow').length, days: document.querySelectorAll('.cal-lday').length, height: document.querySelector('.cal-list').offsetHeight, title: document.querySelector('#cal-title').textContent }));
  lines.push(`list, 20,000 events in ${l0.title}: loaded in ${loadMs} ms; ${l0.days} days, ${l0.rows} rows drawn of a list ${l0.height} px high`);
  // Top to bottom in 500 frames (about 1,600 px a frame), then a look at what is drawn at the bottom.
  let seen = { most: 0, end: 0, last: '', head: '' };
  const scroll = row('list: top to bottom (20,000 rows)', stats(await record(page, async () => { seen = await page.evaluate(async () => {
    const sc = document.querySelector('.cal-list-scroll');
    sc.scrollTop = 0;
    let most = 0;
    const step = Math.ceil((sc.scrollHeight - sc.clientHeight) / 500);
    for (let i = 0; i < 500; i++) { await new Promise((r) => requestAnimationFrame(r)); sc.scrollTop += step; most = Math.max(most, document.querySelectorAll('.cal-lrow').length); }
    await new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)));
    const rows = [...document.querySelectorAll('.cal-lrow')].filter((r) => { const b = r.getBoundingClientRect(), s = sc.getBoundingClientRect(); return b.top >= s.top && b.bottom <= s.bottom; });
    const heads = [...document.querySelectorAll('.cal-lhead')].filter((h) => { const b = h.getBoundingClientRect(), s = sc.getBoundingClientRect(); return b.top >= s.top - 1 && b.top < s.top + 2; });
    return { most, end: sc.scrollTop + sc.clientHeight - sc.scrollHeight, last: rows.length, head: heads[0]?.textContent ?? '' };
  }); })));
  check(inTime(scroll) && seen.most < 200 && seen.last > 10 && Math.abs(seen.end) < 2 && seen.head.length > 0,
    `list: scrolling 20,000 rows top to bottom paints every frame in time (${scroll.over33} of ${scroll.n} over 33 ms, max ${ms(scroll.max)}; at most ${seen.most} rows drawn, ${seen.last} on screen at the bottom under “${seen.head}”)`);
  // A click selects a row; the arrows walk on; › shows the next month.
  const r1 = await page.evaluate(() => { const r = [...document.querySelectorAll('.cal-lrow')].find((x) => x.getBoundingClientRect().top > 200); const b = r.getBoundingClientRect(); return { x: Math.round(b.left + b.width / 2), y: Math.round(b.top + b.height / 2), id: r.dataset.id }; });
  await page.mouse.click(r1.x, r1.y);
  await frame(page);
  await page.keyboard.press('ArrowDown');
  await frame(page);
  const sel = await page.evaluate(() => ({ n: document.querySelectorAll('.cal-lrow.selected').length, active: document.querySelector('.cal-list').getAttribute('aria-activedescendant') }));
  const t1 = await page.evaluate(() => document.querySelector('#cal-title').textContent);
  await page.click('#cal-next');
  await frame(page);
  const t2 = await page.evaluate(() => document.querySelector('#cal-title').textContent);
  check(sel.n >= 1 && !!sel.active && t1 !== t2, `list: a click selects a row, ↓ moves on (${sel.active}), › goes from ${t1} to ${t2}`);
  await page.close();
}

// ---- 0.8.0 part 2: the year, 20,000 events over five years ------------------------------------------------------
if (part('year')) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=calendar&view=year&events=20000`);
  await page.waitForSelector('.cal-year .cal-yday', { timeout: 120000 });
  const loadMs = Date.now() - t0;
  const look = () => page.evaluate(() => {
    const n = [0, 0, 0, 0, 0, 0];
    for (const c of document.querySelectorAll('.cal-yday')) n[+(/\bl(\d)\b/.exec(c.className)?.[1] ?? 0)]++;
    return { title: document.querySelector('#cal-title').textContent, days: document.querySelectorAll('.cal-yday').length, months: document.querySelectorAll('.cal-ymonth').length, levels: n.join('/'), today: document.querySelectorAll('.cal-yday.today').length };
  });
  const y0 = await look();
  lines.push(`year, 20,000 events over five years: loaded in ${loadMs} ms; ${y0.title}: ${y0.months} months, ${y0.days} days, by step (0 to 5) ${y0.levels}`);
  // Untimed once on and back (the first change runs code for the first time), then four years on and four back, each
  // click's own work (C# lays out the year and the page is patched, in the click) timed apart from the frames.
  await page.click('#cal-next'); await frame(page); await page.click('#cal-prev'); await frame(page);
  const work = [];
  const titles = [y0.title];
  const navTimes = await record(page, async () => {
    for (const id of ['#cal-next', '#cal-next', '#cal-next', '#cal-next', '#cal-prev', '#cal-prev', '#cal-prev', '#cal-prev']) {
      work.push(await page.evaluate((id) => { const t = performance.now(); document.querySelector(id).click(); return performance.now() - t; }, id));
      await frame(page);
      titles.push(await page.evaluate(() => document.querySelector('#cal-title').textContent));
    }
  });
  const nav = row('year: four years on and back', stats(navTimes));
  const each = stats(work);
  lines.push(`year: each navigation's own work (C# layout and the page's patch): avg ${ms(each.avg)} ms, max ${ms(each.max)} ms`);
  const y1 = await look();
  // The navigation's own work is a time too: on a shared runner (FRAMES=warn) a slow one is a WARN line, like a slow frame.
  const quick = each.max < 16 || (warnFrames && (warnings.push(`WARN a year navigation's own work took ${ms(each.max)} ms (16 allowed)`), true));
  check(inTime(nav) && quick && new Set(titles).size === 5 && titles[8] === y0.title && y1.days >= 365 && y0.today === 1,
    `year: five years over 20,000 events paint every frame in time (${nav.over33} of ${nav.n} over 33 ms, max ${ms(nav.max)}), each navigation under 16 ms (max ${ms(each.max)}); ${titles.slice(0, 5).join(', ')}`);
  // Hover shows a day's load; a drag picks days; a click opens the day.
  const cell = (i) => page.evaluate((i) => { const c = document.querySelectorAll('.cal-yday')[i]; c.scrollIntoView({ block: 'center' }); const r = c.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) }; }, i);
  const a = await cell(160);
  await page.mouse.move(a.x, a.y);
  await frame(page);
  const tip = await page.evaluate(() => { const t = document.querySelector('.cal-ytip'); return t && !t.hidden ? t.textContent : ''; });
  const b = await page.evaluate(() => { const c = document.querySelectorAll('.cal-yday')[164].getBoundingClientRect(); return { x: Math.round(c.left + c.width / 2), y: Math.round(c.top + c.height / 2) }; });
  const pick = row('year: a drag across five days', stats(await record(page, async () => {
    await page.mouse.down(); await page.mouse.move(b.x, b.y, { steps: 12 }); await page.mouse.up(); await frame(page);
  })));
  const picked = await page.evaluate(() => ({ n: document.querySelectorAll('.cal-yday.picked').length, said: document.querySelector('#bench-status').textContent }));
  await page.mouse.click(a.x, a.y);
  await frame(page);
  const opened = await page.evaluate(() => ({ view: document.querySelector('.cal-viewport').dataset.view, title: document.querySelector('#cal-title').textContent }));
  check(/: .+, .+/.test(tip) && picked.n === 5 && inTime(pick) && opened.view === 'day',
    `year: hover says “${tip}”, a drag picks ${picked.n} days (“${picked.said.slice(0, 60)}”; ${pick.over33} of ${pick.n} over 33 ms), a click opens ${opened.title}`);
  await page.close();
}

// ---- 0.8.0 part 2: resource columns, 40 resources over 2,000 events in the day view ---------------------------------
if (part('resources')) {
  const page = await browser.newPage({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 });
  watch(page);
  const t0 = Date.now();
  await page.goto(`${base}?bench=calendar&view=day&events=2000&resources=40&columns=resources`);
  await page.waitForSelector('.cal-grid .cal-ev', { timeout: 120000 });
  const loadMs = Date.now() - t0;
  const r0 = await page.evaluate(() => { const sc = document.querySelector('.cal-scroll'); return { cols: document.querySelectorAll('.cal-reshead').length, blocks: document.querySelectorAll('.cal-block').length, w: sc.scrollWidth, cw: sc.clientWidth, first: document.querySelector('.cal-resname')?.textContent, title: document.querySelector('#cal-title').textContent }; });
  lines.push(`resource day view, 40 resources over 2,000 events: loaded in ${loadMs} ms; ${r0.title}: ${r0.cols} columns, ${r0.blocks} blocks, ${r0.w} px wide in ${r0.cw}`);
  // Down and up, then right and left, 120 frames each way.
  let stuck = { gutter: -1, head: -1, x: 0 };
  const scroll = row('resources: scroll down, up, right, left', stats(await record(page, async () => { stuck = await page.evaluate(async () => {
    const sc = document.querySelector('.cal-scroll');
    const go = async (prop, to) => { const from = sc[prop], n = 120; for (let i = 1; i <= n; i++) { await new Promise((r) => requestAnimationFrame(r)); sc[prop] = from + ((to - from) * i) / n; } };
    await go('scrollTop', sc.scrollHeight - sc.clientHeight);
    await go('scrollTop', 0);
    await go('scrollLeft', sc.scrollWidth - sc.clientWidth);
    const s = sc.getBoundingClientRect();
    const out = { gutter: Math.round(document.querySelector('.cal-gutter').getBoundingClientRect().left - s.left), head: Math.round(document.querySelector('.cal-head').getBoundingClientRect().top - s.top), x: sc.scrollLeft };
    await go('scrollLeft', 0);
    return out;
  }); })));
  check(inTime(scroll) && r0.cols === 40 && r0.w > r0.cw && stuck.gutter <= 1 && stuck.head <= 1 && stuck.x > 1000,
    `resources: 40 columns (${r0.w} px wide) scroll both ways in time (${scroll.over33} of ${scroll.n} over 33 ms, max ${ms(scroll.max)}), the gutter and the names stay (scrolled ${stuck.x} px across)`);
  // A drag of a block into the next column: it is that resource's.
  await page.evaluate(() => { document.querySelector('.cal-scroll').scrollTop = 8 * 48; });
  await frame(page);
  const blk = await page.evaluate(() => {
    const sc = document.querySelector('.cal-scroll').getBoundingClientRect();
    const b = [...document.querySelectorAll('.cal-block')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 30 && r.top > sc.top + 140 && r.bottom < sc.bottom - 60 && r.left > sc.left + 60 && r.right < sc.right - 260; });
    if (!b) return null;
    const r = b.getBoundingClientRect();
    return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 10), id: b.dataset.id, col: +b.dataset.col, w: +document.querySelector('.cal-grid').dataset.colW };
  });
  let said = '';
  const drag = row('resources: a drag to the next column', stats(await record(page, async () => {
    if (!blk) return;
    await page.mouse.move(blk.x, blk.y);
    await page.mouse.down();
    await page.mouse.move(blk.x + blk.w, blk.y + 12, { steps: 20 });
    await page.mouse.up();
    await frame(page);
    said = await page.evaluate(() => document.querySelector('#bench-status').textContent);
  })));
  const moved = await page.evaluate((id) => [...document.querySelectorAll(`.cal-block[data-id="${id}"]`)].map((b) => +b.dataset.col), blk?.id);
  check(!!blk && inTime(drag) && moved.includes(blk.col + 1) && /Room/.test(said), `resources: a drag into the next column moves the event there (“${said.slice(0, 60)}”; ${drag.over33} of ${drag.n} over 33 ms)`);
  await page.close();
}

// ---- a Pixel 7, by touch ---------------------------------------------------------------------------------------
if (part('pixel')) {
  const device = devices['Pixel 7'];
  const context = await browser.newContext({ ...device });
  const page = await context.newPage();
  watch(page);
  const cdp = await context.newCDPSession(page);
  const wait = (t) => page.waitForTimeout(t);
  const touch = (type, pts) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: pts });
  const tap = async ({ x, y }) => { await touch('touchStart', [{ x, y, id: 1 }]); await wait(40); await touch('touchEnd', []); await wait(150); };
  const path = async ({ x, y }, { x: tx, y: ty }, n, hold) => {
    await touch('touchStart', [{ x, y, id: 1 }]);
    await wait(hold);
    for (let i = 1; i <= n; i++) { await touch('touchMove', [{ x: x + ((tx - x) * i) / n, y: y + ((ty - y) * i) / n, id: 1 }]); await wait(16); }
    await touch('touchEnd', []);
    await wait(200);
  };
  await page.goto(`${base}?bench=calendar&view=week&events=400&allday=4`);
  await page.waitForSelector('.cal-grid .cal-ev', { timeout: 120000 });
  const width = device.viewport.width;
  const p0 = await page.evaluate(() => ({ days: document.querySelectorAll('.cal-dayhead').length, title: document.querySelector('#cal-title').textContent, wide: document.documentElement.scrollWidth }));
  const say = () => page.evaluate(() => document.querySelector('#bench-status').textContent);
  const scrollY = await page.evaluate(() => { const r = document.querySelector('.cal-scroll').getBoundingClientRect(); return Math.round(Math.min(r.bottom, innerHeight) - 80); });
  let t1 = '';
  const swipe = row('Pixel 7: a swipe on a day', stats(await record(page, async () => {
    await path({ x: width - 30, y: scrollY }, { x: 60, y: scrollY }, 16, 20);
    await wait(400);
    t1 = await page.evaluate(() => document.querySelector('#cal-title').textContent);
  })));
  check(p0.days === 3 && p0.wide <= width && t1 !== p0.title && inTime(swipe), `Pixel 7: three days (${p0.days}), no sideways scroll (${p0.wide} px), a swipe goes on (“${p0.title}” to “${t1}”) with every frame in time (${swipe.over33} of ${swipe.n} over 33 ms)`);
  // A long press on empty time draws an event.
  const empty = await page.evaluate(() => {
    const g = document.querySelector('.cal-grid');
    const r = g.getBoundingClientRect(), w = +g.dataset.colW;
    for (let y = Math.max(r.top, 260); y < Math.min(r.bottom, innerHeight) - 90; y += 12) {
      for (let c = 0; c < +g.dataset.cols; c++) {
        const x = r.left + (c + 0.5) * w;
        let clear = true;
        for (let dy = 0; dy <= 70 && clear; dy += 10) clear = !document.elementFromPoint(x, y + dy)?.closest('.cal-ev');
        if (clear) return { x: Math.round(x), y: Math.round(y) };
      }
    }
    return null;
  });
  let c1 = '';
  const draw = row('Pixel 7: a long press that draws', stats(await record(page, async () => {
    if (empty) await path(empty, { x: empty.x, y: empty.y + 60 }, 12, 650);
    c1 = await say();
  })));
  check(!!empty && /Added/.test(c1) && inTime(draw), `Pixel 7: a long press on empty time draws an event (“${c1.slice(0, 50)}”; ${draw.over33} of ${draw.n} over 33 ms)`);
  // The new event is selected: its round handle resizes it at once.
  const handle = await page.evaluate(() => { const h = document.querySelector('.cal-block.selected .cal-edge.bottom'); if (!h) return null; const r = h.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), w: r.width, h: r.height }; });
  let c2 = '';
  const resize = row('Pixel 7: a handle that resizes', stats(await record(page, async () => {
    if (handle) await path(handle, { x: handle.x, y: handle.y + 48 }, 12, 30);
    c2 = await say();
  })));
  check(!!handle && handle.w >= 44 && handle.h >= 44 && /ends/.test(c2) && inTime(resize), `Pixel 7: the selected event's handle (${handle?.w}x${handle?.h} px) resizes it (“${c2.slice(0, 50)}”; ${resize.over33} of ${resize.n} over 33 ms)`);
  // A long press on an event lifts it; a drag moves it.
  const block = await page.evaluate(() => {
    const e = [...document.querySelectorAll('.cal-block:not(.selected)')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 40 && r.width >= 30 && r.top > 260 && r.bottom < innerHeight - 120; });
    if (!e) return null;
    const r = e.getBoundingClientRect();
    return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 14) };
  });
  let c3 = '';
  const move = row('Pixel 7: a long press that moves', stats(await record(page, async () => {
    if (block) await path(block, { x: block.x, y: block.y + 72 }, 14, 650);
    c3 = await say();
  })));
  check(!!block && /now starts/.test(c3) && inTime(move), `Pixel 7: a long press lifts an event and a drag moves it (“${c3.slice(0, 50)}”; ${move.over33} of ${move.n} over 33 ms)`);
  // "+n more" in the all-day strip: a bottom panel with the day's events, 44 px rows.
  await page.evaluate(() => { document.querySelector('.cal-scroll').scrollTop = 0; });
  const more = await page.evaluate(() => { const b = document.querySelector('.cal-strip .cal-more'); if (!b) return null; const r = b.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2), h: r.height }; });
  if (more) await tap(more);
  await frame(page);
  const sheet = await page.evaluate(() => { const s = document.querySelector('.cal-pop.cal-sheet'); if (!s) return null; const r = s.getBoundingClientRect(); const i = s.querySelector('.cal-pop-item')?.getBoundingClientRect(); return { bottom: Math.round(r.bottom), item: i ? Math.round(i.height) : 0, items: s.querySelectorAll('.cal-pop-item').length }; });
  check(!!more && !!sheet && sheet.items > 2 && sheet.item >= 44 && Math.abs(sheet.bottom - (await page.evaluate(() => document.querySelector('.cal-viewport').getBoundingClientRect().bottom))) < 2,
    `Pixel 7: a tap on “+n more” opens a bottom panel of ${sheet?.items} events, ${sheet?.item} px rows`);
  // 0.8.0 part 2: the list by touch: full-width rows of 44 px or more, a swipe up scrolls, a swipe sideways changes the month.
  await page.goto(`${base}?bench=calendar&view=list&events=4000`);
  await page.waitForSelector('.cal-list .cal-lrow', { timeout: 120000 });
  const lp0 = await page.evaluate(() => { const r = document.querySelector('.cal-lrow').getBoundingClientRect(), l = document.querySelector('.cal-list').getBoundingClientRect(); return { h: Math.round(r.height), full: Math.abs(r.width - l.width) < 2, title: document.querySelector('#cal-title').textContent, wide: document.documentElement.scrollWidth, top: document.querySelector('.cal-list-scroll').scrollTop }; });
  const listY = await page.evaluate(() => { const r = document.querySelector('.cal-list-scroll').getBoundingClientRect(); return Math.round(r.top + r.height / 2); });
  await path({ x: 200, y: listY + 120 }, { x: 200, y: listY - 120 }, 12, 20);
  await wait(1200); // the fling ends
  const lpScrolled = await page.evaluate(() => document.querySelector('.cal-list-scroll').scrollTop);
  let lp1 = '';
  const lswipe = row('Pixel 7: a swipe on the list', stats(await record(page, async () => {
    await path({ x: width - 30, y: listY }, { x: 40, y: listY }, 16, 20);
    await wait(400);
    lp1 = await page.evaluate(() => document.querySelector('#cal-title').textContent);
  })));
  const lrow = await page.evaluate(() => { const r = [...document.querySelectorAll('.cal-lrow')].find((x) => x.getBoundingClientRect().top > 200); if (!r) return null; const b = r.getBoundingClientRect(); return { x: Math.round(b.left + b.width / 2), y: Math.round(b.top + b.height / 2) }; });
  if (lrow) await tap(lrow);
  const lsel = await page.evaluate(() => document.querySelectorAll('.cal-lrow.selected').length);
  check(lp0.h >= 44 && lp0.full && lp0.wide <= width && lpScrolled > lp0.top + 60 && lp1 !== lp0.title && lsel >= 1 && inTime(lswipe),
    `Pixel 7: the list's rows are ${lp0.h} px and full width, a swipe up scrolls (${lp0.top} to ${lpScrolled} px), a swipe sideways goes from ${lp0.title} to ${lp1} (${lswipe.over33} of ${lswipe.n} over 33 ms), a tap selects (${lsel})`);
  // 0.8.0 part 2: the year by touch: one month a row, days of 44 px or more, a tap on a day opens it.
  await page.goto(`${base}?bench=calendar&view=year&events=4000`);
  await page.waitForSelector('.cal-year .cal-yday', { timeout: 120000 });
  await wait(300);
  const yp0 = await page.evaluate(() => {
    const c = [...document.querySelectorAll('.cal-yday')].find((x) => { const r = x.getBoundingClientRect(); return r.top > 200 && r.bottom < innerHeight - 20; });
    const r = c?.getBoundingClientRect();
    const across = new Set([...document.querySelectorAll('.cal-ymonth')].map((m) => Math.round(m.getBoundingClientRect().left))).size;
    return { w: Math.round(r?.width ?? 0), h: Math.round(r?.height ?? 0), x: Math.round((r?.left ?? 0) + (r?.width ?? 0) / 2), y: Math.round((r?.top ?? 0) + (r?.height ?? 0) / 2), across, wide: document.documentElement.scrollWidth, title: document.querySelector('#cal-title').textContent };
  });
  let yp1 = '';
  const ytap = row('Pixel 7: a tap on a day of the year', stats(await record(page, async () => {
    await tap(yp0);
    await wait(200);
    yp1 = await page.evaluate(() => document.querySelector('.cal-viewport').dataset.view + ' ' + document.querySelector('#cal-title').textContent);
  })));
  check(yp0.w >= 44 && yp0.h >= 44 && yp0.across === 1 && yp0.wide <= width && /^day /.test(yp1) && inTime(ytap),
    `Pixel 7: the year is one month a row, days ${yp0.w}x${yp0.h} px, no sideways scroll (${yp0.wide} px); a tap on a day of ${yp0.title} opens it (“${yp1}”; ${ytap.over33} of ${ytap.n} over 33 ms)`);
  // 0.8.0 part 2: resource columns by touch: two columns, a long press and a drag into the other column moves it there,
  // a swipe moves on by resource.
  await page.goto(`${base}?bench=calendar&view=day&events=600&resources=8&columns=resources`);
  await page.waitForSelector('.cal-grid .cal-ev', { timeout: 120000 });
  await wait(300);
  const rp0 = await page.evaluate(() => ({ cols: [...document.querySelectorAll('.cal-resname')].map((x) => x.textContent), wide: document.documentElement.scrollWidth, w: +document.querySelector('.cal-grid').dataset.colW }));
  const rblk = await page.evaluate(() => {
    const sc = document.querySelector('.cal-scroll').getBoundingClientRect();
    const b = [...document.querySelectorAll('.cal-block[data-col="0"]')].find((x) => { const r = x.getBoundingClientRect(); return r.height >= 30 && r.top > Math.max(sc.top, 0) + 120 && r.bottom < Math.min(sc.bottom, innerHeight) - 40; });
    if (!b) return null;
    const r = b.getBoundingClientRect();
    return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + 12), id: b.dataset.id };
  });
  let rsaid = '';
  const rmove = row('Pixel 7: a long press into the next column', stats(await record(page, async () => {
    if (rblk) await path(rblk, { x: rblk.x + rp0.w, y: rblk.y }, 14, 650);
    await wait(200);
    rsaid = await say();
  })));
  const rcols = await page.evaluate((id) => [...document.querySelectorAll(`.cal-block[data-id="${id}"]`)].map((b) => +b.dataset.col), rblk?.id);
  const rY = rblk?.y ?? 500;
  await path({ x: width - 30, y: rY + 60 }, { x: 40, y: rY + 60 }, 16, 20);
  await wait(400);
  const rp1 = await page.evaluate(() => [...document.querySelectorAll('.cal-resname')].map((x) => x.textContent));
  check(rp0.cols.length === 2 && rp0.wide <= width && !!rblk && rcols.includes(1) && /Room 2/.test(rsaid) && rp1[0] !== rp0.cols[0] && inTime(rmove),
    `Pixel 7: two resource columns (${rp0.cols.join(', ')}), a long press moves an event into the next one (“${rsaid.slice(0, 50)}”; ${rmove.over33} of ${rmove.n} over 33 ms), a swipe shows ${rp1.join(', ')}`);
  await context.close();
}

check(errors.length === 0, `no errors${errors.length ? ': ' + errors.slice(0, 5).join(' | ') : ''}`);
await browser.close();
server.close();
const report = [...lines, '', ...checks, ...warnings, '', `${checks.filter((c) => c.startsWith('ok')).length} of ${checks.length} calendar checks passed`].join('\n');
console.log(report);
if (out) await writeFile(out, report + '\n');
