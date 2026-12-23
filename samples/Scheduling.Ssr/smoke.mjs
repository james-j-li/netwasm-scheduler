// Smoke check for samples/Scheduling.Ssr (0.10.0: the timeline and the calendar rendered per request on ASP.NET Core).
// Start the server first:
//   dotnet run -c Release --project samples/Scheduling.Ssr/Ssr.Server -- --urls http://127.0.0.1:5190
//   node samples/Scheduling.Ssr/smoke.mjs http://127.0.0.1:5190
// Checks:
// 1. The HTML of /?team=2 has that request's data: its people, timeline bars named as its bookings, calendar events, and
//    the timeline opened on today (data-opening), with ids that start at 1 as the browser's first render starts them.
// 2. Without JavaScript the page shows bars in the timeline's visible area (the opening offset), on a desktop and a phone;
//    on the phone the compact grid is already the width the page measures after start (0.10.1).
// 3. With JavaScript: hydration replaces no node (no "did not match" warning) and keeps the server's bar elements; the
//    timeline is scrolled to the offset with no bar moving on screen; the host's GoTo on mount moves nothing; no request
//    to /api/team; a bar dragged with the mouse after start moves.
// 3c. /compare, on a desktop and by touch on a phone: both pages load in their frames, slowed to about 4G, and are
//    measured with 20,000 events; with SSR the schedule is there first; with JavaScript off only the server-rendered one has a schedule;
//    the page is no wider than the phone and its cookie is gone afterwards.
// 4. Concurrent requests for different teams (40 at once, mixed) each get their own team's people and bookings only.
import { createRequire } from 'node:module';

const require = createRequire(process.cwd() + '/');
const { chromium, devices } = require('playwright');
const origin = process.argv[2] ?? 'http://127.0.0.1:5190';
let failed = 0;
const check = (ok, what) => { console.log(`${ok ? 'ok  ' : 'FAIL'} ${what}`); if (!ok) failed++; };

const get = async (path) => (await fetch(origin + path)).text();
const names = (html, cls) => [...html.matchAll(new RegExp(`class="${cls}[^"]*"[^>]*aria-label="([^"]+)"`, 'g'))].map((m) => m[1]);
const team = (html) => /data-team="(\d+)"/.exec(html)?.[1];
const people = (html) => [...html.matchAll(/<div class="tl-cell[^"]*c0[^"]*"[^>]*>.*?<span class="tl-name"[^>]*>([^<]+)</g)].map((m) => m[1]);
const api = async (t) => (await get(`/api/team?team=${t}`)).split('\n');

// 1. The server's HTML.
const html2 = await get('/?team=2');
const data2 = await api(2);
const people2 = data2[2].split('\t');
const bookings2 = data2.slice(3).filter(Boolean).map((l) => l.split('\t')[0]);
const bars2 = [...html2.matchAll(/class="bar[ "][^>]*>/g)].length;
const named = bookings2.filter((n) => html2.includes(`>${n}<`) || html2.includes(`"${n}"`));
check(team(html2) === '2' && people2.every((p) => html2.includes(p)) && bars2 > 0 && named.length > 0,
  `HTML of /?team=2: team 2, its ${people2.length} people, ${bars2} bars, ${named.length} of its ${bookings2.length} bookings named in it`);
check(/class="cal-ev/.test(html2), `HTML of /?team=2: the week calendar has ${[...html2.matchAll(/class="cal-ev/g)].length} events`);
check(/data-opening[ >=]/.test(html2) && /--tl-open:\d/.test(html2), 'HTML of /?team=2: the timeline opens on today (data-opening and its offset)');
check(/data-tl="1"/.test(html2) && /data-cal="cal1"/.test(html2), 'HTML: timeline and calendar ids start at 1 in every render (render-local counters)');
check(html2.includes('id="nwui-state"') || html2.includes('nwui-state'), 'HTML: the team data is written into the page for hydration');

const browser = await chromium.launch();
try {
  // 2. Before any script: the opening offset puts today's bars in view.
  for (const [label, options] of [['desktop', { viewport: { width: 1280, height: 900 } }], ['phone', { ...devices['Pixel 7'] }]]) {
    const ctx = await browser.newContext({ ...options, javaScriptEnabled: false });
    const page = await ctx.newPage();
    await page.goto(origin + '/?team=2');
    const r = await page.evaluate(() => {
      const vp = document.querySelector('.tl-viewport');
      const box = vp.getBoundingClientRect();
      const grid = vp.querySelector('.tl-labels').getBoundingClientRect().right;
      const right = box.right;
      const inView = [...vp.querySelectorAll('.tl-body .bar')].filter((b) => { const q = b.getBoundingClientRect(); return q.right > grid + 4 && q.left < right - 4; }).length;
      // Where the opening time (today 08:00, --tl-open in body pixels) is drawn: a third of the way across the time area.
      const open = parseFloat(vp.style.getPropertyValue('--tl-open'));
      const at = (vp.querySelector('.tl-body').getBoundingClientRect().left + open - grid) / (box.left + vp.clientWidth - grid);
      // 0.10.1: the grid's first width, and the one the model makes it once the page measures the box (a third of the
      // box's clientWidth, whole pixels, at least 96 and at most the first column's own width).
      const first = vp.querySelector('.tl-labels').getBoundingClientRect().width;
      const measured = Math.min(parseFloat(vp.style.getPropertyValue('--tl-col-0')) || 220, Math.max(96, Math.floor(vp.clientWidth * 0.34)));
      return { inView, at, scroll: vp.scrollLeft, width: document.documentElement.scrollWidth, screen: innerWidth, first, measured, box: vp.clientWidth };
    });
    if (label === 'phone') {
      check(Math.abs(r.first - r.measured) <= 0.5,
        `no JavaScript, phone: the compact grid is ${r.first.toFixed(2)} px wide, the width the page then measures ${r.measured} px (box ${r.box} px of ${r.screen})`);
    }
    // Today may be a weekend, when nobody is booked: on a phone (under two days wide) the bars in view are not a given.
    check((label === 'phone' || r.inView > 0) && Math.abs(r.at - 1 / 3) < 0.02 && r.scroll === 0 && r.width <= r.screen,
      `no JavaScript, ${label}: today 08:00 drawn ${(r.at * 100).toFixed(1)}% across the time area at scroll 0, ${r.inView} bars in view, page ${r.width} px wide for ${r.screen}`);
    await ctx.close();
  }

  // 3. Hydration.
  const ctx = await browser.newContext({ viewport: { width: 1300, height: 1000 } });
  const page = await ctx.newPage();
  const warnings = [];
  const requests = [];
  page.on('console', (m) => { if (m.type() === 'warning' || m.type() === 'error') warnings.push(m.text()); });
  page.on('pageerror', (e) => warnings.push(String(e)));
  page.on('request', (r) => { if (r.url().includes('/api/team')) requests.push(r.url()); });
  await page.addInitScript(() => {
    document.addEventListener('DOMContentLoaded', () => {
      const bars = [...document.querySelectorAll('.tl-body .bar')];
      window.__ssr = { bars, events: [...document.querySelectorAll('.cal-ev')], lefts: bars.map((b) => b.getBoundingClientRect().left), nodes: document.querySelectorAll('#app *').length };
    });
  });
  await page.goto(origin + '/?team=2');
  await page.waitForFunction(() => document.documentElement.dataset.ready === 'true', null, { timeout: 60_000 });
  await page.waitForTimeout(800);
  const h = await page.evaluate(() => {
    const s = window.__ssr;
    const vp = document.querySelector('.tl-viewport');
    let moved = 0, kept = 0;
    s.bars.forEach((b, i) => { if (b.isConnected) { kept++; moved = Math.max(moved, Math.abs(b.getBoundingClientRect().left - s.lefts[i])); } });
    return { bars: s.bars.length, kept, moved, events: s.events.length, eventsKept: s.events.filter((e) => e.isConnected).length, scroll: vp.scrollLeft, opening: vp.hasAttribute('data-opening'), initial: vp.hasAttribute('data-initial') };
  });
  const mismatch = warnings.filter((w) => /did not match/.test(w));
  check(mismatch.length === 0, `hydration: no "did not match" warning${mismatch.length ? ': ' + mismatch.join(' | ') : ''}`);
  check(h.kept === h.bars && h.eventsKept === h.events, `hydration: the server's ${h.bars} bars and ${h.events} calendar events are the same elements after start (${h.kept}, ${h.eventsKept} kept)`);
  check(h.scroll > 0 && !h.opening && !h.initial && h.moved <= 1, `attach: scrolled to ${h.scroll} px, the offset gone, no bar moved on screen (${h.moved.toFixed(1)} px)`);
  check(requests.length === 0, `hydration: the team data came with the page (${requests.length} API requests)`);

  // A drag after start.
  const bar = await page.evaluate(() => {
    const vp = document.querySelector('.tl-viewport');
    const grid = vp.querySelector('.tl-labels').getBoundingClientRect().right;
    const right = vp.getBoundingClientRect().right;
    const b = [...vp.querySelectorAll('.tl-body .bar')].find((b) => { const q = b.getBoundingClientRect(); return q.left > grid + 10 && q.right < right - 200 && q.width > 30; });
    if (!b) return null;
    const q = b.getBoundingClientRect();
    return { label: b.getAttribute('aria-label'), x: q.left + Math.min(20, q.width / 2), y: q.top + q.height / 2, left: q.left };
  });
  if (bar) {
    await page.mouse.move(bar.x, bar.y);
    await page.mouse.down();
    await page.mouse.move(bar.x + 60, bar.y, { steps: 8 });
    await page.mouse.move(bar.x + 120, bar.y, { steps: 8 });
    await page.mouse.up();
    await page.waitForTimeout(800);
  }
  const after = bar && await page.evaluate((label) => [...document.querySelectorAll('.tl-body .bar')].find((b) => b.getAttribute('aria-label') === label)?.getBoundingClientRect().left ?? null, bar.label);
  check(!!bar && after !== null && after - bar.left > 40, `drag after start: "${bar?.label}" moved ${after !== null && bar ? (after - bar.left).toFixed(0) : '?'} px`);
  const errors = warnings.filter((w) => !/did not match/.test(w));
  check(errors.length === 0, `no console errors or warnings${errors.length ? ': ' + errors.slice(0, 3).join(' | ') : ''}`);
  await ctx.close();

  // 3b. The client-only page renders the same team in the browser (it asks the API).
  const csr = await browser.newContext({ viewport: { width: 1300, height: 1000 } });
  const cp = await csr.newPage();
  await cp.goto(origin + '/csr?team=2');
  await cp.waitForFunction(() => document.documentElement.dataset.ready === 'true', null, { timeout: 60_000 });
  await cp.waitForSelector('.tl-body .bar', { timeout: 10_000 }).catch(() => {});
  const csrBars = await cp.evaluate(() => [document.querySelector('[data-team]')?.getAttribute('data-team'), document.querySelectorAll('.tl-body .bar').length]);
  check(csrBars[0] === '2' && csrBars[1] > 0, `client-only /csr?team=2: team ${csrBars[0]}, ${csrBars[1]} bars rendered in the browser`);
  await csr.close();

  // 3c. The comparison page.
  for (const [label, options] of [['desktop', { viewport: { width: 1280, height: 900 } }], ['phone', { ...devices['Pixel 7'] }]]) {
    const cmp = await browser.newContext(options);
    const p = await cmp.newPage();
    const mismatches = [];
    p.on('console', (m) => { if (/did not match/.test(m.text())) mismatches.push(m.text()); });
    const measured = async () => {
      await p.waitForFunction(() => !document.querySelector('#run').disabled, null, { timeout: 60_000 });
      return p.evaluate(() => ({
        result: document.querySelector('#result').textContent,
        times: [...document.querySelectorAll('dl')].map((d) => [...d.querySelectorAll('dd')].slice(0, 2).map((x) => x.textContent)),
        width: document.documentElement.scrollWidth, screen: innerWidth, cookie: document.cookie,
      }));
    };
    await p.goto(origin + '/compare');
    const on = await measured();
    check(on.times.length === 2 && on.times.flat().every((t) => /^\d+\.\d\d s$/.test(t)) && parseFloat(on.times[0][0]) < parseFloat(on.times[1][0]) && /sooner/.test(on.result),
      `/compare, ${label}: ${on.result} Ready to use: ${on.times.map((t) => t[1]).join(' and ')}`);
    const frames = await p.evaluate(() => [...document.querySelectorAll('iframe')].map((f) => f.contentDocument.querySelector('h1').textContent));
    check(frames.length === 2 && frames.every((t) => /20000 bookings/.test(t)) && mismatches.length === 0, `/compare, ${label}: both show "${frames[0]}", hydrated with ${mismatches.length} mismatches`);
    check(on.width <= on.screen && on.cookie === '', `/compare, ${label}: page ${on.width} px wide for ${on.screen}, no cookie left`);
    await p.selectOption('#js', 'off');
    const off = await measured();
    check(/ s$/.test(off.times[0]?.[0]) && off.times[1]?.[0] === 'Never', `/compare, ${label}, JavaScript off: schedule on screen with SSR ${off.times[0]?.[0]}, without ${off.times[1]?.[0]}`);
    await cmp.close();
  }
} finally {
  await browser.close();
}

// 4. Concurrent requests with different data.
const teams = [1, 2, 3];
const expected = {};
for (const t of teams) expected[t] = (await api(t))[2].split('\t');
const asked = Array.from({ length: 40 }, (_, i) => teams[i % teams.length]);
const pages = await Promise.all(asked.map((t) => get(`/?team=${t}`)));
let mixed = 0;
pages.forEach((html, i) => {
  const t = asked[i];
  const own = expected[t].every((p) => html.includes(p));
  const others = teams.filter((o) => o !== t).some((o) => expected[o].some((p) => !expected[t].includes(p) && html.includes(`>${p}<`)));
  if (team(html) !== String(t) || !own || others || !/data-tl="1"/.test(html)) mixed++;
});
check(mixed === 0, `40 concurrent requests for teams 1, 2 and 3: each page has its own team's people only, ids from 1 (${mixed} mixed)`);

console.log(failed ? `ssr smoke: ${failed} failed` : 'ssr smoke: ok');
process.exit(failed ? 1 : 0);
