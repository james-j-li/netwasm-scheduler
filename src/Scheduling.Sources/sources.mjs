// 0.7.0 part 2: the browser side of Scheduling.Sources: a frame to apply results in, the browser's fetch for JsonFeedSource
// and IcsFeedSource (abortable), and the quiet shimmer over the header where the time on screen is not loaded yet.

// The callback gets how long the frame has run already (scroll handlers and the timeline's own work come first).
// no page (a publish-time prerender in Node, a server render): the exports do nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof document.createElement === "function";
export function nextFrame(callback) {
  if (!hasPage) return; // no page (prerender, server render)
  requestAnimationFrame((t) => callback(Math.max(0, performance.now() - t)));
}

const requests = new Map();
// 0.9.2: the largest feed answer read (characters): 64 MB, far beyond a year of 100,000 events.
const MAX_FEED = 64 * 1024 * 1024;

export function fetchText(url, request, done) {
  if (!hasPage) return; // no page (prerender, server render)
  const ctrl = new AbortController();
  requests.set(request, ctrl);
  fetch(url, { signal: ctrl.signal, headers: { accept: "application/json, text/calendar, text/plain" } })
    .then(async (r) => {
      // 0.9.2: a feed larger than MAX_FEED is refused (by its Content-Length before reading it, else after).
      const length = Number(r.headers.get("content-length") ?? 0);
      if (length > MAX_FEED) {
        ctrl.abort();
        requests.delete(request);
        done(0, "too large", "");
        return;
      }
      const text = await r.text();
      requests.delete(request);
      if (text.length > MAX_FEED) { done(0, "too large", ""); return; }
      done(r.ok ? 1 : 0, r.ok ? "ok" : `HTTP ${r.status}`, text);
    })
    .catch((e) => {
      requests.delete(request);
      done(-1, e?.name === "AbortError" ? "aborted" : String(e?.message ?? e), "");
    });
}

export function abort(request) {
  if (!hasPage) return; // no page (prerender, server render)
  requests.get(request)?.abort();
  requests.delete(request);
}

/**
 * The bands where nothing is loaded yet, in the header of the timeline whose viewport has data-tl="key". Only in the header:
 * never a spinner over the chart. The layer is the timeline's header's last child; its bands are reused.
 */
export function shimmer(key, bands) {
  if (!hasPage) return; // no page (prerender, server render)
  const vp = document.querySelector(`.tl-viewport[data-tl="${key}"]`);
  const header = vp?.querySelector(".tl-header");
  if (!header) return;
  let layer = header.querySelector(":scope > .tl-loading-layer");
  if (!layer) {
    if (!bands) return;
    layer = document.createElement("div");
    layer.className = "tl-loading-layer";
    layer.setAttribute("aria-hidden", "true");
    header.append(layer);
  }
  const parts = bands ? bands.split(";") : [];
  while (layer.children.length > parts.length) layer.lastChild.remove();
  while (layer.children.length < parts.length) {
    const b = document.createElement("div");
    b.className = "tl-loading-band";
    layer.append(b);
  }
  parts.forEach((p, i) => {
    const [x0, x1] = p.split(",").map(Number);
    const b = layer.children[i];
    b.style.left = `${Math.round(x0)}px`;
    b.style.width = `${Math.max(1, Math.round(x1 - x0))}px`;
  });
  vp.dataset.loading = parts.length ? "true" : "false";
}
