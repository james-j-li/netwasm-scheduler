// 0.10.0: first paint, schedule visible and interactive for samples/Scheduling.Ssr, server-rendered against the same app
// rendered in the browser only. Adapted from blaizio-netwasm's bench/firstpaint.mjs (copied, not shared): there it serves a
// published folder; here the ASP.NET Core sample serves both pages, so start it first (Release):
//   dotnet run -c Release --project samples/Scheduling.Ssr/Ssr.Server -- --urls http://127.0.0.1:5190 --events 20000
//   node bench/firstpaint.mjs http://127.0.0.1:5190 [label] [runs] [routes] [profiles]
// Routes default to /?team=2 (rendered on the server per request) and /csr?team=2 (the shell; the browser loads the data
// from /api/team and renders). Each load is a fresh Chromium context, cache disabled, under:
//   4g:   9 Mbps down, 1.5 Mbps up, 85 ms latency (CDP Network.emulateNetworkConditions);
//   fast: no throttling (localhost).
// Per load: FCP; "schedule" = the first moment a timeline bar with a size is inside the time area's visible box (the
// schedule a reader came for, on screen); "interactive" = the first moment the app has started and timeline.mjs has
// attached and reported (the viewport's data-initial gone: drags and clicks work); bytes on the wire until then, and the
// HTML document's. Times in ms from navigation start, the median of the runs. FP_VIEWPORT=412x915 and FP_CPU=4 for a phone.
import { createRequire } from 'node:module';

const require = createRequire(process.cwd() + '/');
const { chromium } = require('playwright');

const origin = process.argv[2] ?? 'http://127.0.0.1:5190';
const label = process.argv[3] ?? 'ssr sample';
const RUNS = Number(process.argv[4] ?? 5);
const routes = (process.argv[5] ?? '/?team=2,/csr?team=2').split(',');
const profiles = (process.argv[6] ?? '4g,fast').split(',');
const [VW, VH] = (process.env.FP_VIEWPORT ?? '1280x800').split('x').map(Number);
const CPU = Number(process.env.FP_CPU ?? 1);
const NET = {
  '4g': { offline: false, latency: 85, downloadThroughput: (9e6 / 8), uploadThroughput: (1.5e6 / 8) },
  fast: null,
};

// The probe, injected before any page script.
const probe = () => {
  const out = (window.__fp = { fcp: null, schedule: null, interactive: null });
  new PerformanceObserver((l) => { for (const e of l.getEntries()) if (e.name === 'first-contentful-paint') out.fcp = e.startTime; }).observe({ type: 'paint', buffered: true });
  const look = () => {
    const vp = document.querySelector('.tl-viewport');
    if (vp && out.schedule == null) {
      const box = vp.getBoundingClientRect();
      const grid = vp.querySelector('.tl-labels')?.getBoundingClientRect().right ?? box.left;
      for (const b of vp.querySelectorAll('.tl-body .bar')) {
        const r = b.getBoundingClientRect();
        if (r.width > 0 && r.height > 0 && r.right > grid && r.left < box.right && r.top < box.bottom && r.bottom > box.top) { out.schedule = performance.now(); break; }
      }
    }
    if (vp && out.interactive == null && document.documentElement.dataset.ready === 'true' && !vp.hasAttribute('data-initial')) out.interactive = performance.now();
    if (out.schedule == null || out.interactive == null) requestAnimationFrame(look);
  };
  look();
};

const median = (xs) => { const s = xs.filter((x) => x != null).sort((a, b) => a - b); return s.length ? s[(s.length - 1) >> 1] + (s.length % 2 ? 0 : (s[s.length >> 1] - s[(s.length - 1) >> 1]) / 2) : null; };
const browser = await chromium.launch();
const rows = [];
for (const profile of profiles) {
  for (const route of routes) {
    const runs = [];
    for (let i = 0; i < RUNS; i++) {
      const context = await browser.newContext({ viewport: { width: VW, height: VH } });
      const page = await context.newPage();
      const cdp = await context.newCDPSession(page);
      await cdp.send('Network.enable');
      await cdp.send('Network.setCacheDisabled', { cacheDisabled: true });
      if (NET[profile]) await cdp.send('Network.emulateNetworkConditions', NET[profile]);
      if (CPU > 1) await cdp.send('Emulation.setCPUThrottlingRate', { rate: CPU });
      let bytes = 0, htmlBytes = 0, docId = null, stop = false;
      cdp.on('Network.requestWillBeSent', (e) => { if (e.type === 'Document' && !docId) docId = e.requestId; });
      cdp.on('Network.loadingFinished', (e) => { if (stop) return; bytes += e.encodedDataLength; if (e.requestId === docId) htmlBytes = e.encodedDataLength; });
      await page.addInitScript(probe);
      await page.goto(origin + route, { waitUntil: 'commit' });
      await page.waitForFunction(() => window.__fp?.interactive != null && window.__fp.schedule != null, null, { timeout: 120_000, polling: 50 });
      stop = true;
      await page.waitForTimeout(200);
      const fp = await page.evaluate(() => ({ ...window.__fp, fcp: window.__fp.fcp ?? performance.getEntriesByName('first-contentful-paint')[0]?.startTime ?? null }));
      runs.push({ ...fp, bytes, htmlBytes });
      await context.close();
    }
    const m = (k) => median(runs.map((r) => r[k]));
    rows.push(`| ${label} | ${profile} | \`${route}\` | ${m('fcp')?.toFixed(0)} | ${m('schedule')?.toFixed(0)} | ${m('interactive')?.toFixed(0)} | ${(m('bytes') / 1024).toFixed(0)} | ${(m('htmlBytes') / 1024).toFixed(1)} |`);
    console.error(`  ${profile} ${route}: schedule ${runs.map((r) => r.schedule.toFixed(0)).join(', ')}; interactive ${runs.map((r) => r.interactive.toFixed(0)).join(', ')}`);
  }
}
await browser.close();
console.log(`| run | network | route | FCP ms | schedule visible ms | interactive ms | KB transferred | HTML KB |`);
console.log(`|---|---|---|---:|---:|---:|---:|---:|`);
for (const r of rows) console.log(r);
