// Retakes the home page's pictures (site/img/*.webp) from the feature demos, light and dark.
//   dotnet publish src/Scheduling.Gallery -c Release -o artifacts/gallery
//   node site/screenshots.mjs [artifacts/gallery]      # needs the playwright package
import { createServer } from 'node:http';
import { readFile, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { dirname, extname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const { chromium } = createRequire(import.meta.url)('playwright');
const root = process.argv[2] ?? 'artifacts/gallery';
const img = join(dirname(fileURLToPath(import.meta.url)), 'img');
const types = { '.html': 'text/html', '.mjs': 'text/javascript', '.js': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm' };
const server = createServer(async (req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (path.endsWith('/')) path += 'index.html';
  try { res.writeHead(200, { 'content-type': types[extname(path)] ?? 'application/octet-stream' }).end(await readFile(join(root, path))); } catch { res.writeHead(404).end(); }
}).listen(0);
const base = `http://127.0.0.1:${server.address().port}/`;
const desk = { viewport: { width: 1280, height: 900 }, deviceScaleFactor: 2 };
const phone = { viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true };
const shots = [['groups', desk], ['calendar-week', desk], ['columns', desk], ['critical-path', desk], ['my-day', phone]];

const browser = await chromium.launch();
for (const theme of ['light', 'dark']) {
  for (const [demo, device] of shots) {
    const context = await browser.newContext({ ...device, colorScheme: theme });
    await context.addInitScript((t) => localStorage.setItem('theme', t), theme);
    const page = await context.newPage();
    await page.goto(`${base}?demo=${demo}`);
    await page.waitForSelector('[data-demo-box]');
    await page.waitForTimeout(1200);
    // Square corners, so that the home page's frame can round them.
    await page.addStyleTag({ content: '.gallery .g-box { border: 0; border-radius: 0; }' });
    const png = await (await page.$('[data-demo-box]')).screenshot();
    const webp = await page.evaluate(async (data) => {
      const bitmap = await createImageBitmap(await (await fetch(`data:image/png;base64,${data}`)).blob());
      const canvas = Object.assign(document.createElement('canvas'), { width: bitmap.width, height: bitmap.height });
      canvas.getContext('2d').drawImage(bitmap, 0, 0);
      return { data: canvas.toDataURL('image/webp', 0.86).split(',')[1], size: `${bitmap.width} x ${bitmap.height}` };
    }, png.toString('base64'));
    await writeFile(join(img, `${demo}-${theme}.webp`), Buffer.from(webp.data, 'base64'));
    console.log(`${demo}-${theme}.webp ${webp.size}`);
    await context.close();
  }
}
await browser.close();
server.close();
