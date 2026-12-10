// [JSImport] module "export" (ExportJs.cs, Scheduling.Export): downloads, the chart drawn onto canvases from Chart.cs's
// operations, and the print layout. Colours are the theme's --tl-* tokens, read from a probe element the way the timeline
// itself gets them; for print, the light values, whatever the page shows.

export function download(fileName, mediaType, text) {
  const url = URL.createObjectURL(new Blob([text], { type: mediaType }));
  save(fileName, url);
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function downloadUrl(fileName, url) {
  save(fileName, url);
}

function save(fileName, url) {
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  a.hidden = true;
  document.body.append(a);
  a.click();
  a.remove();
}

// The --tl-* tokens of timeline `key` (or of any timeline), and its font. With `light`, as they are on a light page: the
// page's dark switches are turned off while they are read, and back on before anything paints.
function palette(key, light) {
  const host = document.querySelector(`[data-tl="${key}"]`) ?? document.querySelector(".tl-viewport");
  const probe = document.createElement("div");
  probe.className = "tl-viewport";
  probe.setAttribute("aria-hidden", "true");
  probe.style.cssText = "position:fixed;left:-9999px;top:0;width:1px;height:1px;overflow:hidden;visibility:hidden;pointer-events:none";
  const restore = [];
  if (light) {
    for (const el of [document.documentElement, document.body]) {
      const cls = el.className, theme = el.getAttribute("data-theme");
      restore.push(() => { el.className = cls; if (theme === null) el.removeAttribute("data-theme"); else el.setAttribute("data-theme", theme); });
      el.classList.remove("dark");
      el.classList.add("light");
      el.removeAttribute("data-theme");
    }
    document.body.append(probe);
  } else {
    (host?.parentElement ?? document.body).append(probe);
    if (host?.classList.contains("tl-dark")) probe.classList.add("tl-dark");
  }
  const style = getComputedStyle(probe);
  const font = getComputedStyle(host ?? document.body).fontFamily || "system-ui, sans-serif";
  const cache = new Map();
  const colour = (name) => {
    let c = cache.get(name);
    if (c === undefined) {
      c = name.startsWith("#") ? name : style.getPropertyValue(`--tl-${name}`).trim() || "#888";
      cache.set(name, c);
    }
    return c;
  };
  // Read every token the drawing may use now, while the switches are off.
  for (const n of ["surface", "text", "muted", "border", "grid", "weekend", "group", "zebra"]) colour(n);
  for (let i = 0; i < 8; i++) { colour(`step-${i}`); colour(`step-${i}-soft`); }
  probe.remove();
  for (const r of restore) r();
  return { colour, font };
}

// Draws Chart.cs's operations: R(ect), T(ext), D(iamond), C(lip), U(nclip); fields by tabs, one a line.
// The timeline's data-loc (TimelineModel.LocAttr): its direction, and its last three words (the picture's text, a page's number).
function locOfKey(key) {
  const host = document.querySelector(`[data-tl="${key}"]`);
  const loc = (host?.closest(".tl-viewport") ?? host?.querySelector(".tl-viewport") ?? document.querySelector(".tl-viewport"))?.dataset.loc?.split("|") ?? [];
  return { rtl: loc[2] === "rtl", words: loc.length > 3 ? loc.slice(-3) : ["The chart as a picture", "The chart as a picture, part {0} of {1}", "Page {0} of {1}"] };
}

// Draws the operations; mirror > 0 (the picture's width) draws them right to left, as a right-to-left timeline shows them,
// the text still reading (right-aligned at its mirrored start).
function paint(ctx, ops, pal, mirror = 0) {
  ctx.textBaseline = "middle";
  ctx.textAlign = mirror ? "right" : "left";
  const X = (x, w = 0) => (mirror ? mirror - x - w : x);
  for (const line of ops.split("\n")) {
    if (!line) continue;
    const f = line.split("\t");
    switch (f[0]) {
      case "R":
        ctx.fillStyle = pal.colour(f[5]);
        ctx.fillRect(X(+f[1], +f[3]), +f[2], +f[3], +f[4]);
        break;
      case "T": {
        ctx.fillStyle = pal.colour(f[4]);
        ctx.font = `${f[5] === "b" ? "600 " : ""}${f[6]}px ${pal.font}`;
        ctx.fillText(fit(ctx, f.slice(7).join("\t"), +f[3]), X(+f[1]), +f[2]);
        break;
      }
      case "D": {
        const x = X(+f[1]), y = +f[2], r = +f[3];
        ctx.fillStyle = pal.colour(f[4]);
        ctx.beginPath();
        ctx.moveTo(x, y - r); ctx.lineTo(x + r, y); ctx.lineTo(x, y + r); ctx.lineTo(x - r, y);
        ctx.closePath();
        ctx.fill();
        break;
      }
      case "C":
        ctx.save();
        ctx.beginPath();
        ctx.rect(X(+f[1], +f[3]), +f[2], +f[3], +f[4]);
        ctx.clip();
        break;
      case "U":
        ctx.restore();
        break;
    }
  }
}

// The text, cut with an ellipsis to fit max pixels.
function fit(ctx, text, max) {
  if (ctx.measureText(text).width <= max) return text;
  let lo = 0, hi = text.length;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if (ctx.measureText(text.slice(0, mid) + "…").width <= max) lo = mid; else hi = mid - 1;
  }
  return lo > 0 ? text.slice(0, lo) + "…" : "";
}

function canvas(width, height, scale) {
  const c = document.createElement("canvas");
  c.width = Math.max(1, Math.round(width * scale));
  c.height = Math.max(1, Math.round(height * scale));
  return c;
}

export function drawPng(key, width, height, scale, tile, ops, preview, done) {
  const pal = palette(key, false);
  const cols = Math.ceil(width / tile), rows = Math.ceil(height / tile), count = cols * rows;
  // In a preview the tiles are laid edge to edge, each its share of the width, so that they read as one picture.
  const box = preview ? document.querySelector(preview) : null;
  const into = box ? document.createElement("div") : null;
  if (into) {
    into.className = "tl-export-tiles";
    into.style.cssText = `display:flex;flex-wrap:wrap;max-width:${width}px`;
    box.replaceChildren(into);
  }
  // The alternative text in the timeline's language; right to left as the timeline is.
  const { rtl, words } = locOfKey(key);
  let index = 0;
  // A tile a task, so that a big picture does not hold the page up in one go.
  const next = () => {
    if (index >= count) return;
    const r = Math.floor(index / cols), c = index % cols;
    const w = Math.min(tile, width - c * tile), h = Math.min(tile, height - r * tile);
    const cv = canvas(w, h, scale);
    const ctx = cv.getContext("2d");
    ctx.scale(scale, scale);
    ctx.translate(-c * tile, -r * tile);
    paint(ctx, ops, pal, rtl ? width : 0);
    const url = cv.toDataURL("image/png");
    if (into) {
      const img = new Image();
      img.src = url;
      img.alt = count === 1 ? words[0] : words[1].replace("{0}", String(index + 1)).replace("{1}", String(count));
      img.className = "tl-export-image";
      img.style.cssText = `display:block;width:${(100 * w) / width}%;height:auto;margin:0;border:0`;
      into.append(img);
    }
    done(index, count, url);
    index++;
    setTimeout(next, 0);
  };
  next();
}

const printCss = (pageCss, width, height) => `
@page { size: ${pageCss}; margin: 10mm; }
body > .tl-print-root { display: none; }
@media print {
  html, body { background: #fff !important; margin: 0 !important; padding: 0 !important; }
  body > :not(.tl-print-root) { display: none !important; }
  body > .tl-print-root { display: block !important; }
}
.tl-print-page { box-sizing: border-box; width: ${width}px; height: ${height}px; display: flex; flex-direction: column; overflow: hidden;
  background: #fff; color: #1c1b29; font: 12px/1.3 var(--tl-print-font, system-ui, sans-serif); break-after: page; page-break-after: always; }
.tl-print-page:last-child { break-after: auto; page-break-after: auto; }
.tl-print-title { display: flex; justify-content: space-between; align-items: baseline; height: 30px; flex: none; }
.tl-print-title strong { font-size: 15px; font-weight: 600; }
.tl-print-title span, .tl-print-foot { color: #6b6a80; }
.tl-print-chart { flex: 1; min-height: 0; }
.tl-print-chart canvas { display: block; border: 1px solid #e4e3ee; }
.tl-print-foot { height: 20px; flex: none; display: flex; align-items: flex-end; justify-content: flex-end; font-size: 11px; }
.tl-print-preview { display: flex; flex-wrap: wrap; gap: 14px; align-items: flex-start; }
.tl-print-preview .tl-print-page { box-shadow: 0 0 0 1px #d9d7e6, 0 2px 10px rgba(30, 20, 60, 0.12); padding: 0; outline: 18px solid #fff; margin: 18px; }
`;

export function print(key, pageCss, width, height, chartHeight, title, date, pages, preview) {
  const pal = palette(key, true);
  let style = document.getElementById("tl-print-style");
  if (!style) {
    style = document.createElement("style");
    style.id = "tl-print-style";
    document.head.append(style);
  }
  style.textContent = printCss(pageCss, width, height);
  let root;
  if (preview) {
    root = document.querySelector(preview);
    if (!root) return;
    root.classList.add("tl-print-preview");
  } else {
    root = document.querySelector("body > .tl-print-root");
    if (!root) {
      root = document.createElement("div");
      root.className = "tl-print-root";
      document.body.append(root);
    }
  }
  root.replaceChildren();
  root.style.setProperty("--tl-print-font", pal.font);
  const list = pages.split("\f");
  const loc = locOfKey(key);
  list.forEach((page, i) => {
    const nl = page.indexOf("\n");
    // "width\theight", and for a calendar's page (0.8.0 part 2) its own title, page words and direction.
    const head0 = page.slice(0, nl).split("\t");
    const [w, h] = head0.map(Number);
    const rtl = head0.length > 4 ? head0[4] === "1" : loc.rtl;
    const pageOf = (i) => (head0.length > 3 ? head0[3] : loc.words[2]).replace("{0}", String(i + 1)).replace("{1}", String(list.length));
    const title1 = head0.length > 2 ? head0[2] : title;
    const section = document.createElement("section");
    section.className = "tl-print-page";
    section.setAttribute("aria-label", pageOf(i));
    if (rtl) section.dir = "rtl";
    const head = document.createElement("div");
    head.className = "tl-print-title";
    const t = document.createElement("strong");
    t.textContent = title1;
    const d = document.createElement("span");
    d.textContent = date;
    head.append(t, d);
    const chart = document.createElement("div");
    chart.className = "tl-print-chart";
    const cv = canvas(w, Math.min(h, chartHeight), 2);
    cv.style.width = `${w}px`;
    cv.style.height = `${Math.min(h, chartHeight)}px`;
    const ctx = cv.getContext("2d");
    ctx.scale(2, 2);
    paint(ctx, page.slice(nl + 1), pal, rtl ? w : 0);
    chart.append(cv);
    const foot = document.createElement("div");
    foot.className = "tl-print-foot";
    foot.textContent = pageOf(i);
    section.append(head, chart, foot);
    root.append(section);
  });
  if (preview) {
    // Fit two pages across the preview's width and a page in about 30 rem of height (and never larger than the paper).
    const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    const zoom = Math.min(1, (30 * rem) / (height + 72), Math.max(0.2, (root.clientWidth - 40) / (list.length > 1 ? 2 : 1) / (width + 72)));
    for (const p of root.children) p.style.zoom = String(zoom);
  } else {
    setTimeout(() => window.print(), 0);
  }
}
