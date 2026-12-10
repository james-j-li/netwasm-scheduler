// Repeats the benchmark's scroll sections that are closest to their frame budget, to find and check
// what makes a frame late. Not part of CI.
//
//   node bench/sections.mjs [web=artifacts/web] [gallery=artifacts/gallery] [repeats=10] [only=name,name]
//   TRACE=1 ...   also records a Chrome trace of each section once and lists what its frames over 20 ms
//                 spent their time on (layout, style, hit testing, paint, script, GC)
//
// Sections: diagonal (Days, one column), aux (minimap + summary row + 50 histograms, diagonal), grid
// (grouped, filtered, four columns, diagonal), sources (lazy loading through a year of 100,000 events), repeats (0.9.1:
// 200 never-ending daily series through five years).
import { createServer } from 'node:http';
import { readFile, stat } from 'node:fs/promises';
import { extname, join } from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const root = process.argv[2] ?? 'artifacts/web';
const galleryRoot = process.argv[3] ?? 'artifacts/gallery';
const repeats = Number(process.argv[4] ?? 10);
const only = process.argv[5] ? process.argv[5].split(',') : null;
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
const browser = await chromium.launch();

const record = (page) => page.evaluate(() => {
  window.__rec = { times: [], running: true, last: performance.now(), calls: window.__schedPerf?.barsCalls ?? 0, late: 0, lateRender: 0 };
  const tick = (t) => {
    const r = window.__rec;
    const calls = window.__schedPerf?.barsCalls ?? 0;
    if (t - r.last > 25) { performance.mark('late'); r.late++; if (calls !== r.calls || r.prev) r.lateRender++; }
    r.prev = calls !== r.calls;
    r.calls = calls;
    r.times.push(t - r.last); r.last = t; if (r.running) requestAnimationFrame(tick);
  };
  requestAnimationFrame((t) => { window.__rec.last = t; requestAnimationFrame(tick); });
});
const stop = (page) => page.evaluate(() => { window.__rec.running = false; const t = window.__rec.times.slice(1); t.late = window.__rec.late; t.lateRender = window.__rec.lateRender; return { t, late: window.__rec.late, lateRender: window.__rec.lateRender }; });

async function zoomDays(page) {
  await page.click('[data-zoom=Days]');
  await page.waitForTimeout(300);
  await page.evaluate(() => { document.querySelector('.tl-viewport').scrollTop = 0; });
  await page.waitForTimeout(200);
}

async function diagonal(page, from) {
  await page.evaluate(([l, t]) => { const vp = document.querySelector('.tl-viewport'); vp.scrollLeft = l; vp.scrollTop = t; }, from);
  await page.waitForTimeout(300);
  await record(page);
  await page.evaluate(async () => {
    const vp = document.querySelector('.tl-viewport');
    for (let i = 0; i < 240; i++) { await new Promise((r) => requestAnimationFrame(r)); vp.scrollLeft += 40; vp.scrollTop += 50; }
  });
  await page.evaluate(() => new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))));
  return stop(page);
}

const sections = {
  diagonal: {
    url: '/?resources=1000&events=20&grid=0',
    setup: zoomDays,
    run: (p) => diagonal(p, [0, 2000]),
  },
  aux: {
    url: '/?resources=1000&events=20&grid=1&minimap=1&summary=events&hist=50',
    setup: async (p) => { await zoomDays(p); await p.waitForTimeout(400); },
    run: (p) => diagonal(p, [0, 0]),
  },
  grid: {
    url: '/?resources=1000&events=20&group=1&filter=a',
    setup: zoomDays,
    run: (p) => diagonal(p, [0, 2000]),
  },
  sources: {
    url: '/demos/?bench=sources&resources=500&events=200',
    setup: async (sp) => {
      await sp.waitForTimeout(800);
      const at = await sp.evaluate(() => { const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: v.left + v.width * 0.6, y: v.top + 300 }; });
      await sp.mouse.move(at.x, at.y);
      for (let i = 0; i < 3; i++) { await sp.keyboard.down('Control'); await sp.mouse.wheel(0, 120); await sp.keyboard.up('Control'); await sp.waitForTimeout(120); }
      await sp.waitForTimeout(1500);
    },
    fresh: true, // a sweep loads the year; each repeat starts from a new page
    run: async (sp) => {
      await sp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
      await sp.waitForTimeout(800);
      await record(sp);
      await sp.evaluate(async () => {
        const vp = document.querySelector('.tl-viewport');
        const end = vp.scrollWidth - vp.clientWidth - 2;
        let i = 0;
        while (vp.scrollLeft < end && i < 6000) {
          vp.scrollLeft += 24;
          vp.scrollTop += Math.floor(i / 60) % 2 ? -10 : 10;
          i++;
          await new Promise((r) => requestAnimationFrame(r));
        }
      });
      await sp.waitForTimeout(1000);
      return stop(sp);
    },
  },

  // 0.9.1: the never-ending daily series on 200 rows, swept through five years as timeline.mjs does.
  repeats: {
    url: '/demos/?bench=repeats&resources=200',
    setup: async (rp) => {
      await rp.waitForTimeout(800);
      const at = await rp.evaluate(() => { const v = document.querySelector('.tl-viewport').getBoundingClientRect(); return { x: v.left + v.width * 0.6, y: v.top + 300 }; });
      await rp.mouse.move(at.x, at.y);
      for (let i = 0; i < 3; i++) { await rp.keyboard.down('Control'); await rp.mouse.wheel(0, 120); await rp.keyboard.up('Control'); await rp.waitForTimeout(120); }
      await rp.waitForTimeout(1500);
    },
    fresh: true,
    run: async (rp) => {
      await rp.evaluate(() => { document.querySelector('.tl-viewport').scrollLeft = 0; });
      await rp.waitForTimeout(800);
      await record(rp);
      await rp.evaluate(async () => {
        const vp = document.querySelector('.tl-viewport');
        const end = vp.scrollWidth - vp.clientWidth - 2;
        let i = 0;
        while (vp.scrollLeft < end && i < 5000) {
          vp.scrollLeft += 48;
          vp.scrollTop += Math.floor(i / 60) % 2 ? -10 : 10;
          i++;
          await new Promise((r) => requestAnimationFrame(r));
        }
      });
      await rp.waitForTimeout(1000);
      return stop(rp);
    },
  },
};

const median = (xs) => { const s = [...xs].sort((a, b) => a - b); return s[Math.floor(s.length / 2)]; };

async function traceOnce(page, run) {
  const cdp = await page.context().newCDPSession(page);
  const events = [];
  cdp.on('Tracing.dataCollected', (e) => events.push(...e.value));
  const done = new Promise((r) => cdp.once('Tracing.tracingComplete', r));
  await cdp.send('Tracing.start', { categories: 'devtools.timeline,disabled-by-default-devtools.timeline,v8,v8.gc,blink.user_timing', transferMode: 'ReportEvents' });
  await run(page);
  await cdp.send('Tracing.end');
  await done;
  if (process.env.TRACE_OUT) (await import('node:fs')).writeFileSync(process.env.TRACE_OUT + '-' + (page.__name ?? 'x') + '.json', JSON.stringify(events));
  // Main-thread tasks: their total, the long ones, and what all of them spent their time on.
  const main = events.filter((e) => e.name === 'thread_name' && e.ph === 'M' && e.args?.name === 'CrRendererMain');
  const onMain = events.filter((e) => main.some((m) => m.pid === e.pid && m.tid === e.tid) && e.ph === 'X');
  const all = onMain.filter((e) => e.name === 'RunTask');
  const tasks = all.filter((e) => e.dur > 16000);
  const sums = { busy: all.reduce((a, t) => a + t.dur / 1000, 0), longest: Math.max(...all.map((t) => t.dur / 1000)) };
  const kinds = ['Layout', 'UpdateLayoutTree', 'HitTest', 'Paint', 'PrePaint', 'Layerize', 'Commit', 'EventDispatch', 'FireAnimationFrame', 'TimerFire', 'MinorGC', 'MajorGC', 'ParseHTML', 'IntersectionObserverController::computeIntersections'];
  for (const e of onMain) if (kinds.includes(e.name)) sums[e.name] = (sums[e.name] ?? 0) + e.dur / 1000;
  return { tasks: tasks.map((t) => (t.dur / 1000).toFixed(1)), sums };
}

for (const [name, s] of Object.entries(sections)) {
  if (only && !only.includes(name)) continue;
  const per = [];
  let lateAll = 0, lateRenderAll = 0;
  let page = null;
  for (let i = 0; i < repeats; i++) {
    if (!page || s.fresh) {
      if (page) await page.close();
      page = await browser.newPage({ viewport: { width: 1440, height: 900 } });
      if (process.env.INIT_JS) await page.addInitScript(process.env.INIT_JS);
      await page.goto(base + s.url);
      await page.waitForSelector('.bar', { timeout: 120000 });
      if (process.env.EXTRA_CSS) await page.addStyleTag({ content: process.env.EXTRA_CSS });
      await s.setup(page);
    }
    const { t, late, lateRender } = await s.run(page);
    lateAll += late; lateRenderAll += lateRender;
    per.push({ med: median(t), max: Math.max(...t), over: t.filter((x) => x > 33.4).length, over20: t.filter((x) => x > 20).length, n: t.length });
  }
  const maxes = per.map((p) => p.max);
  console.log(`${name.padEnd(9)} median ${median(per.map((p) => p.med)).toFixed(1)} ms  worst ${Math.max(...maxes).toFixed(1)} ms  runs with a frame over 20 ms ${per.filter((p) => p.over20).length}/${repeats}  over 33 ms ${per.reduce((a, p) => a + p.over, 0)}  [${maxes.map((m) => m.toFixed(0)).join(' ')}]  late frames ${lateAll}, ${lateRenderAll} of them in or just after a C# re-render`);
  if (process.env.TRACE) {
    if (s.fresh) { await page.close(); page = await browser.newPage({ viewport: { width: 1440, height: 900 } }); await page.goto(base + s.url); await page.waitForSelector('.bar', { timeout: 120000 }); await s.setup(page); }
    page.__name = name;
    const tr = await traceOnce(page, s.run);
    console.log(`          trace: ${tr.tasks.length} tasks over 16 ms [${tr.tasks.join(' ')}]`);
    for (const [k, v] of Object.entries(tr.sums).sort((a, b) => b[1] - a[1])) console.log(`            ${k.padEnd(28)} ${v.toFixed(1)} ms`);
  }
  await page.close();
}
await browser.close();
server.close();
