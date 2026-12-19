// 0.7.0 part 2: dragging in from outside a timeline (ExternalDrag in Scheduling.Sources). Items of a list (any element a
// selector matches) are picked up with a mouse or a pen at once, with a finger after a long press (a swipe still scrolls the
// list), or from the keyboard (Enter picks up, the arrows move it, Enter places it, Escape puts it back). While an item is
// carried a small card follows the pointer; over a timeline's chart the row it would land on is tinted and the bar it would
// make is drawn at the snapped time, both placed by C#. A bar dragged out of a timeline that allows transfer comes here too
// (timeline.mjs calls globalThis.__tlTransfer) and goes on to another timeline the same way.
//
// 0.8.0 part 2: surfaces. Another component (a calendar, calendar.mjs) may take a carried event of a model it shows: it adds
// { hit(x, y, info), over(info, hit, x, y), out(), drop(info, hit, x, y) } to globalThis.__tlSurfaces, and the carry asks it,
// after the timelines, where the pointer is; that component draws its own place and tells its own C#. It may also start a
// carry of one of its own events (globalThis.__tlCarry), which then goes over the timelines through its surface as well.
//
// To C# (one callback, words split by ":"): begin:<source>:<key>:<touch>:<label>, t:<fromKey>:<id>:<touch>:<label> (a
// transfer), over:<timeline>:<body x>:<body y>, out, drop:<timeline>:<body x>:<body y>, cancel, kpick:<source>:<key>:<label>,
// kmove:<dx>:<dy>, kdrop, kcancel.

// no page (a publish-time prerender in Node, a server render): the exports do nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof document.createElement === "function";
let send = null;
const sources = new Map(); // id -> { selector, press }
let targets = []; // the data-tl keys a carried item may land on
let carry = null; // { touch, keyboard, card, x, y, over, frame, scrolled }
let live = null;
let observer = null;
const surfaces = (globalThis.__tlSurfaces ??= new Set());

const viewportOf = (key) => document.querySelector(`.tl-viewport[data-tl="${key}"]`);
const buzz = () => { try { if (navigator.userActivation?.hasBeenActive) navigator.vibrate?.(12); } catch { /* none */ } };

export function install(callback) {
  if (!hasPage) return; // no page (prerender, server render)
  send = callback;
  if (globalThis.__tlTransfer) return;
  globalThis.__tlTransfer = (info) => {
    begin(info.clientX, info.clientY, info.touch, info.name);
    carry.info = { tl: String(info.key), id: info.id, name: info.name, touch: !!info.touch };
    send(`t:${info.key}:${info.id}:${info.touch ? 1 : 0}:${info.name}`);
    move(info.clientX, info.clientY);
  };
  // 0.8.0 part 2: an event of timeline model info.tl carried out of another component (a calendar): only surfaces take it.
  globalThis.__tlCarry = (info) => {
    if (carry) end();
    pending = null;
    targets = [];
    begin(info.clientX, info.clientY, info.touch, info.name);
    carry.info = { tl: String(info.tl), id: info.id, name: info.name, touch: !!info.touch };
    move(info.clientX, info.clientY);
    return true;
  };
  document.addEventListener("pointerdown", onDown, true);
  document.addEventListener("keydown", onKey, true);
  document.addEventListener("pointermove", onMove, true);
  document.addEventListener("pointerup", onUp, true);
  document.addEventListener("pointercancel", onCancel, true);
  document.addEventListener("touchmove", onTouchMove, { capture: true, passive: false });
  document.addEventListener("touchend", onTouchEnd, true);
  document.addEventListener("touchcancel", onTouchEnd, true);
  live = document.createElement("div");
  live.className = "tl-live";
  live.setAttribute("aria-live", "polite");
  document.body.append(live);
}

/** A list's items: what the selector matches, now and later (focusable, marked for touch). */
export function source(id, selector, press) {
  if (!hasPage) return; // no page (prerender, server render)
  sources.set(id, { selector, press });
  mark();
  if (!observer) {
    observer = new MutationObserver(() => mark());
    observer.observe(document.body, { childList: true, subtree: true });
  }
}

export function removeSource(id) {
  if (!hasPage) return; // no page (prerender, server render)
  sources.delete(id);
}

export function setTargets(keys) {
  if (!hasPage) return; // no page (prerender, server render)
  targets = keys ? keys.split(",") : [];
}

function mark() {
  for (const { selector } of sources.values()) {
    for (const el of document.querySelectorAll(selector)) {
      if (el.classList.contains("tl-drag-source")) continue;
      el.classList.add("tl-drag-source");
      if (!el.hasAttribute("tabindex")) el.tabIndex = 0;
      if (!el.hasAttribute("aria-roledescription")) el.setAttribute("aria-roledescription", "draggable item");
    }
  }
}

function sourceOf(el) {
  for (const [id, s] of sources) {
    const item = el?.closest?.(s.selector);
    if (item) return { id, item, press: s.press };
  }
  return null;
}

const keyOf = (item) => item.dataset.dragKey ?? item.id ?? "";
const labelOf = (item) => (item.dataset.dragLabel ?? item.textContent ?? "").trim().replace(/\s+/g, " ").slice(0, 80);

// ---- pointer: press, carry, drop -------------------------------------------------------------------------------

let pending = null; // { id, item, x, y, pointer, touch, timer }

function onDown(e) {
  if (carry || e.button > 0) return;
  const s = sourceOf(e.target);
  if (!s) return;
  const touch = e.pointerType === "touch";
  pending = { ...s, x: e.clientX, y: e.clientY, pointer: e.pointerId, touch, timer: 0 };
  if (touch) {
    // A finger: only a long press picks it up; moving first scrolls the list.
    pending.timer = setTimeout(() => { const p = pending; if (p) { buzz(); start(p, p.x, p.y); } }, s.press);
  } else {
    e.preventDefault(); // no text selection while a mouse drags it
  }
}

function start(p, x, y) {
  pending = null;
  clearTimeout(p.timer);
  p.item.classList.add("carried");
  carry && end();
  begin(x, y, p.touch, labelOf(p.item));
  carry.item = p.item;
  send(`begin:${p.id}:${keyOf(p.item)}:${p.touch ? 1 : 0}:${labelOf(p.item)}`);
  move(x, y);
}

function begin(x, y, touch, label) {
  const card = document.createElement("div");
  card.className = "tl-carry";
  card.textContent = label;
  document.body.append(card);
  carry = { touch, keyboard: false, card, x, y, over: null, frame: 0, edge: 0, item: null };
  place(x, y);
}

function onMove(e) {
  if (pending && e.pointerId === pending.pointer) {
    const d = Math.hypot(e.clientX - pending.x, e.clientY - pending.y);
    if (pending.touch) {
      if (d > 8) { clearTimeout(pending.timer); pending = null; } // a swipe: the list scrolls
    } else if (d > 4) {
      start(pending, e.clientX, e.clientY);
    }
    return;
  }
  if (carry && !carry.keyboard && e.pointerType !== "touch") move(e.clientX, e.clientY);
}

function onTouchMove(e) {
  if (!carry || carry.keyboard) return;
  if (e.cancelable) e.preventDefault(); // carrying: the page must not scroll under the finger
  const t = e.touches[0];
  if (t) move(t.clientX, t.clientY);
}

function onUp(e) {
  if (pending && e.pointerId === pending.pointer) { clearTimeout(pending.timer); pending = null; return; }
  if (carry && !carry.keyboard && e.pointerType !== "touch") finish();
}

function onTouchEnd() {
  if (pending) { clearTimeout(pending.timer); pending = null; }
  if (carry && !carry.keyboard && carry.touch) finish();
}

function onCancel(e) {
  if (pending && e.pointerId === pending.pointer) { clearTimeout(pending.timer); pending = null; }
  // A touch drag goes on with touch events after the browser cancels the pointer.
  if (carry && !carry.keyboard && !carry.touch) { send("cancel"); end(); }
}

function place(x, y) {
  // The card sits above and right of the finger, beside the mouse.
  const dx = carry.touch ? 12 : 14, dy = carry.touch ? -44 : 10;
  carry.card.style.transform = `translate(${Math.round(x + dx)}px, ${Math.round(y + dy)}px)`;
}

function move(x, y) {
  carry.x = x;
  carry.y = y;
  place(x, y);
  if (!carry.frame) carry.frame = requestAnimationFrame(step);
}

// Once a frame: which timeline's chart is under the pointer, the body point there (C# places the preview), and edge scrolling.
function step() {
  carry.frame = 0;
  const hit = hitTest(carry.x, carry.y) ?? surfaceAt(carry.x, carry.y);
  if (!hit) {
    leaveOver();
    carry.card.hidden = false;
    return;
  }
  if (hit.surface) {
    if (carry.surf?.id !== hit.id) leaveOver();
    carry.surf = hit;
    carry.card.hidden = true;
    if (hit.vp && scrollEdge(hit)) carry.frame = requestAnimationFrame(step);
    hit.surface.over(carry.info, hit, carry.x, carry.y);
    return;
  }
  if (carry.surf) leaveOver();
  carry.over = hit.key;
  carry.card.hidden = true;
  if (scrollEdge(hit)) {
    carry.frame = requestAnimationFrame(step);
  }
  const b = hit.body.getBoundingClientRect();
  send(`over:${hit.key}:${Math.round(carry.x - b.left - 10)}:${Math.round(carry.y - b.top)}`);
}

// Out of what the carry was over: a timeline hears "out", a surface clears its own place.
function leaveOver() {
  if (carry.over) { carry.over = null; send("out"); }
  if (carry.surf) { const s = carry.surf; carry.surf = null; s.surface.out(); }
}

// 0.8.0 part 2: a surface (a calendar) under the pointer that takes the carried event.
function surfaceAt(x, y) {
  if (!carry?.info) return null;
  for (const s of surfaces) {
    const h = s.hit(x, y, carry.info);
    if (h) return { ...h, surface: s };
  }
  return null;
}

function hitTest(x, y) {
  for (const key of targets) {
    const vp = viewportOf(key);
    if (!vp) continue;
    const v = vp.getBoundingClientRect();
    if (x < v.left || x > v.right || y < v.top || y > v.bottom) continue;
    const labels = vp.querySelector(".tl-labels")?.getBoundingClientRect();
    const header = vp.querySelector(".tl-header")?.getBoundingClientRect();
    const left = labels ? labels.right : v.left, top = header ? header.bottom : v.top;
    if (x < left || y < top) return null;
    return { key, vp, v, left, top, body: vp.querySelector(".tl-body") };
  }
  return null;
}

// Near an edge of the chart the timeline scrolls under the pointer (true while it did).
function scrollEdge(h) {
  const zone = 36, max = 16;
  const { x, y } = carry;
  const vx = x < h.left + zone ? -Math.ceil(((h.left + zone - x) / zone) * max) : x > h.v.right - zone ? Math.ceil(((x - h.v.right + zone) / zone) * max) : 0;
  const vy = y < h.top + zone ? -Math.ceil(((h.top + zone - y) / zone) * max) : y > h.v.bottom - zone ? Math.ceil(((y - h.v.bottom + zone) / zone) * max) : 0;
  if (!vx && !vy) return false;
  const l0 = h.vp.scrollLeft, t0 = h.vp.scrollTop;
  h.vp.scrollLeft += Math.max(-max, Math.min(max, vx));
  h.vp.scrollTop += Math.max(-max, Math.min(max, vy));
  return h.vp.scrollLeft !== l0 || h.vp.scrollTop !== t0;
}

function finish() {
  if (carry.frame) { cancelAnimationFrame(carry.frame); carry.frame = 0; }
  const hit = hitTest(carry.x, carry.y) ?? surfaceAt(carry.x, carry.y);
  if (hit?.surface) {
    if (carry.surf && carry.surf.id !== hit.id) carry.surf.surface.out();
    carry.surf = null;
    hit.surface.drop(carry.info, hit, carry.x, carry.y);
    send("cancel");
  } else if (hit) {
    const b = hit.body.getBoundingClientRect();
    send(`drop:${hit.key}:${Math.round(carry.x - b.left - 10)}:${Math.round(carry.y - b.top)}`);
  } else {
    send("cancel");
  }
  end();
}

function end() {
  if (!carry) return;
  if (carry.frame) cancelAnimationFrame(carry.frame);
  if (carry.surf) { const s = carry.surf; carry.surf = null; s.surface.out(); }
  carry.card.remove();
  carry.item?.classList.remove("carried");
  carry = null;
  clear();
}

// ---- keyboard ----------------------------------------------------------------------------------------------------

function onKey(e) {
  if (carry?.keyboard) {
    const k = e.key;
    const dx = k === "ArrowRight" ? 1 : k === "ArrowLeft" ? -1 : 0;
    const dy = k === "ArrowDown" ? 1 : k === "ArrowUp" ? -1 : 0;
    if (dx || dy) send(`kmove:${dx * (e.shiftKey ? 4 : 1)}:${dy}`);
    else if (k === "Enter" || k === " ") send("kdrop");
    else if (k === "Escape") send("kcancel");
    else return;
    e.preventDefault();
    e.stopPropagation();
    if (k === "Enter" || k === " " || k === "Escape") { const item = carry.item; end(); item?.focus(); }
    return;
  }
  if (e.key !== "Enter" && e.key !== " ") return;
  const s = sourceOf(document.activeElement);
  if (!s || document.activeElement !== s.item) return;
  e.preventDefault();
  e.stopPropagation();
  carry = { touch: false, keyboard: true, card: document.createElement("div"), x: 0, y: 0, over: null, frame: 0, item: s.item };
  s.item.classList.add("carried");
  send(`kpick:${s.id}:${keyOf(s.item)}:${labelOf(s.item)}`);
}

// ---- from C# -----------------------------------------------------------------------------------------------------

/** The preview in timeline key: the row (top, height) tinted, the bar (x, width) outlined; refused draws them refused. */
export function show(key, top, height, x, width, refused, label) {
  if (!hasPage) return; // no page (prerender, server render)
  const vp = viewportOf(key);
  const body = vp?.querySelector(".tl-body");
  if (!body) return;
  let row = body.querySelector(":scope > .tl-drop-row");
  let bar = body.querySelector(":scope > .tl-drop-bar");
  if (!row) {
    clear();
    row = document.createElement("div");
    row.className = "tl-drop-row";
    bar = document.createElement("div");
    bar.className = "tl-drop-bar";
    body.append(row, bar);
  }
  row.classList.toggle("refused", refused);
  bar.classList.toggle("refused", refused);
  row.style.top = `${top}px`;
  row.style.height = `${height}px`;
  const barHeight = bar.offsetHeight || 24;
  bar.style.transform = `translate(${x}px, ${top + Math.max(0, Math.round((height - barHeight) / 2))}px)`;
  bar.style.width = `${Math.max(8, width)}px`;
  if (bar.textContent !== label) bar.textContent = label;
}

export function clear() {
  if (!hasPage) return; // no page (prerender, server render)
  for (const el of document.querySelectorAll(".tl-drop-row, .tl-drop-bar")) el.remove();
}

/** Keyboard: the timeline key is scrolled so that body point (x, y) shows. */
export function reveal(key, x, y) {
  if (!hasPage) return; // no page (prerender, server render)
  const vp = viewportOf(key);
  if (!vp) return;
  const grid = vp.querySelector(".tl-labels")?.offsetWidth ?? 0;
  const head = vp.querySelector(".tl-header")?.offsetHeight ?? 0;
  const w = vp.clientWidth - grid, h = vp.clientHeight - head;
  if (x < vp.scrollLeft + 20) vp.scrollLeft = x - 20;
  else if (x > vp.scrollLeft + w - 120) vp.scrollLeft = x - w + 120;
  if (y < vp.scrollTop + 4) vp.scrollTop = y - 4;
  else if (y > vp.scrollTop + h - 40) vp.scrollTop = y - h + 40;
}

/** Says something to a screen reader (the live region). */
export function say(text) {
  if (!live) return;
  live.textContent = "";
  requestAnimationFrame(() => { live.textContent = text; });
}

/** Attaches timeline key in timeline.mjs (several on a page: one is attached at a time) before C# changes it. */
export function activate(key) {
  if (!hasPage) return; // no page (prerender, server render)
  globalThis.__tlActivate?.(String(key));
}

/** Ends a keyboard carry from C# (nothing to carry, or no timeline). */
export function stop() {
  if (!hasPage) return; // no page (prerender, server render)
  const item = carry?.item;
  end();
  item?.focus();
}
