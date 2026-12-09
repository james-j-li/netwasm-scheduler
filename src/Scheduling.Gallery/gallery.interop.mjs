// [JSImport] module "gallery.interop" (GalleryJs.cs): what the gallery page needs from the browser.

export function search() {
  return location.search;
}

/** Focus for a demo's menu or editor, which C# renders in the same turn as this call. */
export function focusSoon(selector) {
  requestAnimationFrame(() => document.querySelector(selector)?.focus({ preventScroll: true }));
}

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

// 0.7.0 part 2: files in and out for the Import and export demos (DemoFile, DemoDownload).
export function pickFile(accept, done) {
  const input = document.createElement("input");
  input.type = "file";
  input.accept = accept;
  input.hidden = true;
  input.addEventListener("change", () => {
    const file = input.files?.[0];
    input.remove();
    if (file) file.text().then((text) => done(file.name, text), () => {});
  });
  document.body.append(input);
  input.click();
}

export function download(fileName, mediaType, text) {
  const url = URL.createObjectURL(new Blob([text], { type: mediaType }));
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  a.hidden = true;
  document.body.append(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

// 0.7.0: the bench pages (?bench=, BenchPage.cs): every callback's line, for bench/timeline.mjs to read.
export function hookLog(line) {
  (globalThis.__hooks ??= []).push(line);
}

export function benchStart(onRevert) {
  globalThis.__hooks ??= [];
  globalThis.__revert = onRevert;
}
