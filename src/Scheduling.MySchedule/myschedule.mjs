// 0.9.0: My schedule's small browser side: the minute timer (it stops while the page is hidden, and ticks at once when it
// is shown again, so a phone in a pocket pays nothing), sideways swipes on the week strip and the month, scrolling the
// now marker into view, and a local storage sample for IMyScheduleCache. C# hears about a swipe once, when it ends.
// no page (a publish-time prerender in Node, a server render): the exports do nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof document.createElement === "function";
const timers = new Map();
const roots = new Map();

export function startTimer(key, tick) {
  if (!hasPage) return; // no page (prerender, server render)
  stopTimer(key);
  const t = { handle: 0 };
  const arm = () => {
    clearTimeout(t.handle);
    if (document.hidden) return;
    // At the next whole minute (and a little after, so the clock has turned).
    t.handle = setTimeout(() => { tick("minute"); arm(); }, 60000 - (Date.now() % 60000) + 40);
  };
  t.onVisible = () => {
    if (document.hidden) { clearTimeout(t.handle); return; }
    tick("shown");
    arm();
  };
  document.addEventListener("visibilitychange", t.onVisible);
  arm();
  timers.set(key, t);
}

export function stopTimer(key) {
  if (!hasPage) return; // no page (prerender, server render)
  const t = timers.get(key);
  if (!t) return;
  clearTimeout(t.handle);
  document.removeEventListener("visibilitychange", t.onVisible);
  timers.delete(key);
}

// A finger moved sideways across a strip ([data-my-swipe="week"|"month"]) by 48 px or more, and more sideways than down:
// "swipe:next:week" (towards the end of the line: left in left to right, right in right to left) or "swipe:prev:week".
export function attach(root, key, send) {
  if (!hasPage) return; // no page (prerender, server render)
  detach(key);
  let start = null;
  // The finger's end is heard on the node it went down on: a render in between (the minute's tick, a data change) may
  // take that node out of the page, and its touchend then never reaches the root.
  let held = null;
  const release = () => {
    held?.removeEventListener("touchend", up);
    held?.removeEventListener("touchcancel", cancel);
    held = null;
  };
  const down = (e) => {
    release();
    const area = e.target.closest?.("[data-my-swipe]");
    if (!area || e.touches.length !== 1) { start = null; return; }
    start = { x: e.touches[0].clientX, y: e.touches[0].clientY, area: area.dataset.mySwipe, t: performance.now() };
    held = e.target;
    held.addEventListener("touchend", up, { passive: true });
    held.addEventListener("touchcancel", cancel, { passive: true });
  };
  const up = (e) => {
    release();
    if (!start) return;
    const p = e.changedTouches[0];
    const dx = p.clientX - start.x, dy = p.clientY - start.y;
    const s = start;
    start = null;
    if (Math.abs(dx) < 48 || Math.abs(dx) < Math.abs(dy) * 1.5 || performance.now() - s.t > 900) return;
    const rtl = getComputedStyle(root).direction === "rtl";
    const next = rtl ? dx > 0 : dx < 0;
    // The tap that a short swipe may end in is not a pick.
    root.dataset.swiped = String(performance.now());
    send("swipe:" + (next ? "next" : "prev") + ":" + s.area);
  };
  const cancel = () => { release(); start = null; };
  // A click straight after a swipe (the finger ended on a chip) is not a pick of that day.
  const click = (e) => {
    const at = Number(root.dataset.swiped || 0);
    if (at && performance.now() - at < 350 && e.target.closest?.("[data-my-swipe]")) { e.stopPropagation(); e.preventDefault(); }
  };
  root.addEventListener("touchstart", down, { passive: true });
  root.addEventListener("click", click, true);
  roots.set(key, { root, down, release, click });
}

export function detach(key) {
  if (!hasPage) return; // no page (prerender, server render)
  const r = roots.get(key);
  if (!r) return;
  r.root.removeEventListener("touchstart", r.down);
  r.release();
  r.root.removeEventListener("click", r.click, true);
  roots.delete(key);
}

// Scrolls the body so that the element (the now marker, the picked day) is in view, without moving the page.
export function reveal(key, selector) {
  if (!hasPage) return; // no page (prerender, server render)
  const r = roots.get(key);
  const el = r?.root.querySelector(selector);
  const body = r?.root.querySelector(".my-body");
  if (!el || !body) return;
  const top = el.getBoundingClientRect().top - body.getBoundingClientRect().top + body.scrollTop;
  body.scrollTop = Math.max(0, top - body.clientHeight / 3);
}

// Puts the focus in the panel that just opened (and back where it was when it closes).
export function focusIn(key, selector) {
  if (!hasPage) return; // no page (prerender, server render)
  const r = roots.get(key);
  const el = r?.root.querySelector(selector);
  el?.focus({ preventScroll: true });
}

export function storageGet(key) {
  if (!hasPage) return null; // no page (prerender, server render)
  try { return localStorage.getItem(key); } catch { return null; }
}

export function storageSet(key, value) {
  if (!hasPage) return; // no page (prerender, server render)
  try { localStorage.setItem(key, value); } catch { /* full or blocked: only this visit remembers */ }
}
