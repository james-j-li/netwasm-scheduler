// Retakes docs/*.png (1440x860 at deviceScaleFactor 2): Days with ranges, progress and a milestone made by
// Alt+click, then Hours and Weeks; the grid; Months with the minimap, the summary row and histograms.  OUT=docs node bench/screenshots.mjs artifacts/web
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
const browser = await chromium.launch();
const ctx = await browser.newContext({ viewport: { width: 1440, height: 860 }, deviceScaleFactor: 2 });
const page = await ctx.newPage();
const out = process.env.OUT ?? '/tmp/shots';
const zoom = async (n) => { await page.click(`[data-zoom=${n}]`); await page.waitForTimeout(600); };
await page.goto(`${base}/?resources=${resources}&events=${perResource}`);
await page.waitForSelector('.bar', { timeout: 120000 });
await page.waitForTimeout(500);
// Days: from Thursday of this week: progress on the bars before Saturday, next week's maintenance, a crew's training.
const thuX = async () => page.evaluate(() => { const t = [...document.querySelectorAll('.tl-header *')].find((e) => /^Thu \d+$/.test(e.textContent.trim())); const v = document.querySelector('.tl-viewport'); return t ? t.getBoundingClientRect().left - v.getBoundingClientRect().left + v.scrollLeft - document.querySelector('.tl-labels').getBoundingClientRect().width : 0; });
await page.evaluate((x) => { const v = document.querySelector('.tl-viewport'); v.scrollLeft = x; v.scrollTop = 0; }, await thuX());
await page.waitForTimeout(400);
// A milestone made with Alt+click on empty space in the second row, renamed; then a bar with progress selected.
const at = await page.evaluate(() => {
  const welding = [...document.querySelectorAll('.tl-row')].map((r) => r.getBoundingClientRect()).sort((a, b) => a.top - b.top).find((r) => r.top > 150);
  for (let x = 1000; x < 1300; x += 10) { const el = document.elementFromPoint(x, welding.top + 16); if (!el.closest('.bar')) return { x, y: welding.top + 16 }; }
});
await page.keyboard.down('Alt'); await page.mouse.click(at.x, at.y); await page.keyboard.up('Alt');
await page.waitForTimeout(300);
await page.keyboard.press('F2'); await page.keyboard.press('Control+a'); await page.keyboard.type('Customer sign-off'); await page.keyboard.press('Enter');
await page.waitForTimeout(300);
const pick = await page.evaluate(() => {
  const vp = document.querySelector('.tl-viewport').getBoundingClientRect();
  const on = (b) => { const r = b.getBoundingClientRect(); return r.left > document.querySelector('.tl-labels').getBoundingClientRect().right + 20 && r.right < vp.right - 60 && r.top > vp.top + 70 && r.bottom < vp.bottom - 20; };
  const b = [...document.querySelectorAll('.bar')].find((b) => on(b) && b.querySelector('.bar-done') && b.getBoundingClientRect().width > 160);
  const r = b?.getBoundingClientRect();
  return r && { x: r.left + r.width * 0.75, y: r.top + r.height / 2 };
});
if (pick) await page.mouse.click(pick.x, pick.y);
if (process.env.SEL) { const b = await page.$(`.bar[data-id="${process.env.SEL}"]`); if (b) await b.click(); }
await page.mouse.move(5, 5);
await page.evaluate(() => document.activeElement?.blur());
await page.waitForTimeout(800);
await page.screenshot({ path: `${out}/timeline-days.png` });
await zoom('Hours'); await page.waitForTimeout(400);
await page.screenshot({ path: `${out}/timeline-hours.png` });
await zoom('Weeks');
await page.evaluate(() => { const v = document.querySelector('.tl-viewport'); v.scrollLeft = 0; v.scrollTop = 0; });
await page.waitForTimeout(800);
await page.screenshot({ path: `${out}/timeline-weeks.png` });
// 0.5: the crews grouped by department, each header with its load strip; the second group folded.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&group=1`);
await page.waitForSelector('.bar', { timeout: 120000 });
await page.waitForTimeout(500);
await page.evaluate((x) => { const v = document.querySelector('.tl-viewport'); v.scrollLeft = x; v.scrollTop = 0; }, await thuX());
await page.waitForTimeout(400);
await page.mouse.move(5, 5);
await page.waitForTimeout(600);
await page.screenshot({ path: `${out}/timeline-grid.png` });
// 0.5 navigation: Months, the whole project, with the minimap, the summary row and two histograms.
await page.goto(`${base}/?resources=${resources}&events=${perResource}&zoom=Months&minimap=1&summary=events&hist=2`);
await page.waitForSelector('.tl-minimap-frame', { timeout: 120000 });
await page.waitForTimeout(500);
await page.evaluate(() => { const v = document.querySelector('.tl-viewport'); v.scrollLeft = 0; v.scrollTop = 0; });
await page.mouse.move(5, 5);
await page.waitForTimeout(900);
await page.screenshot({ path: `${out}/timeline-months.png` });
await browser.close(); server.close();
