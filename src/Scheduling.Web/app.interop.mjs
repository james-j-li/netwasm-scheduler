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
