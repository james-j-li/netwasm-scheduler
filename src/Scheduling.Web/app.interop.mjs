// [JSImport] module "app.interop" (AppJs.cs): what the demo page needs from the browser.

export function search() {
  return location.search;
}

export function mark(name) {
  performance.mark(name);
}

/** Timings for the benchmark (bench/timeline.mjs), merged into window.__schedPerf. */
export function report(json) {
  Object.assign((globalThis.__schedPerf ??= { drops: [], scrolls: 0 }), JSON.parse(json));
}

/** Focus for the demo's menu and editor, which are rendered by C# in the same turn as this call. */
export function focusSoon(selector) {
  requestAnimationFrame(() => document.querySelector(selector)?.focus({ preventScroll: true }));
}

// ---- the feature demos (Gallery.cs) ----------------------------------------------------------------

/** Plain clicks on a[data-nav] are history.pushState; C# hears each new location.search, and Back and Forward. */
export function navStart(onRoute) {
  document.addEventListener("click", (e) => {
    const a = e.target.closest?.("a[data-nav]");
    if (!a || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    const url = new URL(a.href);
    if (url.href !== location.href) history.pushState(null, "", url);
    onRoute(url.search);
    scrollTo(0, 0);
  });
  addEventListener("popstate", () => onRoute(location.search));
}

export function navigate(search) {
  history.pushState(null, "", new URL(search, document.baseURI));
  scrollTo(0, 0);
}

export function setTitle(title) {
  document.title = title;
}

export function copyText(text) {
  navigator.clipboard?.writeText(text).catch(() => {});
}

export function getPref(key) {
  try { return localStorage.getItem(key) ?? ""; } catch { return ""; }
}

export function setPref(key, value) {
  try { localStorage.setItem(key, value); } catch { /* private mode */ }
}
