// 0.8.0: the calendar's per-frame work. C# (CalendarModel.Command) hears about a gesture once, when it ends; while it runs
// only transforms and a few styles change, so a drag allocates nothing per frame beyond the browser's own event objects.
//
// The time grid: x is the day column (data-col-w px a column), y the axis minute (data-hour-px px an hour); C# maps a column
// and an axis minute to an instant (daylight-saving days included). The month: the day under the pointer counts from the
// first cell. Mouse: drag at once. Touch: a swipe scrolls (or, sideways, changes the days), a tap selects, a long press lifts
// an event or draws a range; the edges of a selected event resize at once.

// no page (a publish-time prerender in Node, a server render): the exports do nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof document.createElement === "function";
const cals = new Map(); // key -> state
let answer = "ok";
// 0.8.0 part 2: what external.mjs (Scheduling.Sources) carries may be dropped here (see acrossSurface).
const surfaces = (globalThis.__tlSurfaces ??= new Set());

export function say(what) { answer = what; }

const buzz = () => { try { if (navigator.userActivation?.hasBeenActive) navigator.vibrate?.(12); } catch { /* none */ } };
const still = () => matchMedia("(prefers-reduced-motion: reduce)").matches;

export function attach(root, send) {
  if (!hasPage) return; // no page (prerender, server render)
  const key = root.getAttribute("data-cal");
  // A test may watch what is sent (window.__calLog = []).
  const command = (c) => { globalThis.__calLog?.push(c); send(c); };
  const st = { root, key, command, drag: null, press: 0, hoverTimer: 0, swipe: null, offs: [] };
  cals.set(key, st);
  // 0.8.0 part 2: with a timeline of the same model (data-link), events are carried between them (external.mjs).
  const surface = acrossSurface(st);
  surfaces.add(surface);
  st.offs.push(() => { acrossClear(st); surfaces.delete(surface); });
  const on = (target, type, fn, opts) => { target.addEventListener(type, fn, opts); st.offs.push(() => target.removeEventListener(type, fn, opts)); };

  let lastW = -1, lastH = -1;
  const ro = new ResizeObserver(() => {
    const w = Math.round(root.clientWidth), h = Math.round(root.clientHeight);
    if (w === lastW && h === lastH) return;
    lastW = w; lastH = h;
    command(`size:${w}:${h}`);
  });
  ro.observe(root);
  st.offs.push(() => ro.disconnect());
  const tick = setInterval(() => command("tick"), 60000);
  st.offs.push(() => clearInterval(tick));

  on(root, "pointerdown", (e) => down(st, e));
  on(root, "pointermove", (e) => move(st, e));
  on(root, "pointerup", (e) => up(st, e, false));
  on(root, "pointercancel", (e) => up(st, e, true));
  on(root, "dblclick", (e) => {
    const ev = e.target.closest?.(".cal-ev, .cal-lrow");
    if (ev) command(`dbl:${ev.dataset.id}:${e.clientX | 0}:${e.clientY | 0}:0`);
  });
  on(root, "contextmenu", (e) => menu(st, e));
  on(root, "dragstart", (e) => e.preventDefault());
  on(root, "keydown", (e) => keydown(st, e));
  on(root, "click", (e) => click(st, e));
  on(root, "pointerover", (e) => hoverIn(st, e));
  // 0.8.0 part 2: the year's tooltip, on hover and on the keyboard's day.
  on(root, "pointerout", (e) => { if (e.pointerType === "mouse" && !e.relatedTarget?.closest?.(".cal-yday")) yearTip(st, null); });
  on(root, "focusin", (e) => { if (e.target.classList?.contains("cal-year")) yearTip(st, document.getElementById(e.target.getAttribute("aria-activedescendant") ?? "")); });
  on(root, "focusout", (e) => { if (e.target.classList?.contains("cal-year")) yearTip(st, null); });
  // Once something is lifted, a finger moving must not scroll the page.
  // (Not while a fling of the list or the grid is still scrolling: that touchmove cannot be cancelled.)
  on(root, "touchmove", (e) => { if ((st.drag?.lifted || st.swipe?.on) && e.cancelable) e.preventDefault(); }, { passive: false });
  on(window, "keydown", (e) => { if (e.key === "Escape" && st.drag) { e.preventDefault(); cancel(st); } }, true);
  // 0.8.0 part 2: the list draws the rows near the screen; C# hears when its scroll crosses a chunk (data-chunk px).
  st.chunk = 0;
  on(root, "scroll", (e) => {
    const sc = e.target;
    if (!sc.classList?.contains("cal-list-scroll")) return;
    const size = num(sc.firstElementChild, "data-chunk", 400);
    const c = Math.floor(sc.scrollTop / size);
    if (c !== st.chunk) { st.chunk = c; command(`lscroll:${c}`); }
  }, { capture: true, passive: true });
}

export function detach(key) {
  if (!hasPage) return; // no page (prerender, server render)
  const st = cals.get(key);
  if (!st) return;
  cancel(st);
  for (const off of st.offs) off();
  cals.delete(key);
}

function rootOf(key) { return cals.get(key)?.root; }

const evOf = (root, id) => root?.querySelector(`.cal-ev[data-id="${id}"], .cal-lrow[data-id="${id}"]`);

export function shake(key, id) {
  if (!hasPage) return; // no page (prerender, server render)
  const el = evOf(rootOf(key), id);
  if (!el || still()) return;
  el.classList.remove("shake");
  void el.offsetWidth;
  el.classList.add("shake");
  el.addEventListener("animationend", () => el.classList.remove("shake"), { once: true });
}

export function rect(key, id) {
  if (!hasPage) return ""; // no page (prerender, server render)
  const el = evOf(rootOf(key), id);
  if (!el) return "";
  const r = el.getBoundingClientRect();
  return `${r.left.toFixed(1)},${r.top.toFixed(1)},${r.width.toFixed(1)},${r.height.toFixed(1)}`;
}

// The time grid scrolled to a wall-clock minute (ScrollToHour), 10 px above it so the hour's label is not cut by the
// header; a frame later when the grid is not drawn yet (a switch from the month).
export function scrollTo(key, minute) {
  if (!hasPage) return; // no page (prerender, server render)
  const go = () => {
    const sc = rootOf(key)?.querySelector(".cal-scroll");
    const grid = sc?.querySelector(".cal-grid");
    if (!grid || sc.classList.contains("cal-month-scroll")) return false;
    const m = minute - num(grid, "data-from", 0);
    sc.scrollTop = m > 0 ? Math.max(0, (m * num(grid, "data-hour-px", 48)) / 60 - 10) : 0;
    return true;
  };
  if (!go()) requestAnimationFrame(go);
}

export function reveal(key, id) {
  if (!hasPage) return; // no page (prerender, server render)
  const root = rootOf(key);
  const el = root && document.getElementById(id);
  if (!el) return;
  const sc = root.querySelector(".cal-scroll");
  const head = (root.querySelector(".cal-head")?.offsetHeight ?? 0) + (root.querySelector(".cal-allday")?.offsetHeight ?? 0);
  const r = el.getBoundingClientRect(), s = sc.getBoundingClientRect();
  if (r.top < s.top + head) sc.scrollTop -= s.top + head - r.top + 4;
  else if (r.bottom > s.bottom) sc.scrollTop += r.bottom - s.bottom + 4;
  const sx = sc.scrollLeft;
  if (r.left < s.left) sc.scrollLeft = sx - (s.left - r.left);
  else if (r.right > s.right) sc.scrollLeft = sx + (r.right - s.right);
  if (el.classList.contains("cal-yday")) { const st = cals.get(key); if (st) yearTip(st, el); }
}

// The year scrolled so that a month is at its top (-1: the top), once it is drawn.
export function yearReveal(key, month) {
  if (!hasPage) return; // no page (prerender, server render)
  let tries = 0;
  const go = () => {
    const sc = rootOf(key)?.querySelector(".cal-year-scroll");
    if (!sc) { if (++tries < 30) requestAnimationFrame(go); return; }
    const y = sc.querySelector(".cal-year"), m = month < 0 ? null : sc.querySelector(`.cal-ymonth[data-m="${month}"]`);
    sc.scrollTop = m ? Math.max(0, y.offsetTop + m.offsetTop - 4) : 0;
  };
  requestAnimationFrame(go);
}

// ---- 0.8.0 part 2: the year ------------------------------------------------------------------------------------------

// One tooltip for the year, made the first time ("12 March: 5 events, 14 h": the day's label), above the day.
function yearTip(st, cell) {
  if (!cell || !cell.classList?.contains("cal-yday") || !st.root.contains(cell)) { if (st.tip) st.tip.hidden = true; return; }
  if (!st.tip) {
    st.tip = document.createElement("div");
    st.tip.className = "cal-ytip";
    st.tip.setAttribute("aria-hidden", "true");
    st.root.append(st.tip);
  }
  const t = st.tip;
  t.textContent = cell.getAttribute("aria-label") ?? "";
  t.hidden = false;
  const r = cell.getBoundingClientRect(), o = st.root.getBoundingClientRect();
  const w = t.offsetWidth, h = t.offsetHeight;
  const x = Math.max(4, Math.min(o.width - w - 4, Math.round(r.left - o.left + r.width / 2 - w / 2)));
  const y = Math.round(r.top - o.top - h - 6);
  t.style.transform = `translate(${x}px, ${y < 4 ? Math.round(r.bottom - o.top + 6) : y}px)`;
}

// The days between two of the year's cells, shown picked while a drag goes on (cells in order: data-yd is their place).
function yearPaint(st, d, b) {
  const cells = d.cells ?? (d.cells = st.root.querySelectorAll(".cal-yday"));
  const lo0 = Math.min(d.a, d.b), hi0 = Math.max(d.a, d.b), lo1 = Math.min(d.a, b), hi1 = Math.max(d.a, b);
  for (let i = Math.min(lo0, lo1); i <= Math.max(hi0, hi1); i++) {
    if (i < 0 || i >= cells.length) continue;
    const on = b >= 0 && i >= lo1 && i <= hi1;
    if (on !== (d.b >= 0 && i >= lo0 && i <= hi0)) cells[i].classList.toggle("picking", on);
  }
  d.b = b;
}

function yearDown(st, e, touch) {
  const cell = e.target.closest(".cal-yday");
  if (!touch) e.preventDefault();
  const d = { kind: "year", id: -1, a: cell ? +cell.dataset.yd : -1, b: -1, touch, x: e.clientX, y: e.clientY, pid: e.pointerId, lifted: false, moved: false };
  st.drag = d;
  if (!touch) return;
  // A finger: a tap opens the day, a swipe scrolls (sideways: the year), a long press then a drag picks days.
  st.swipe = { x: e.clientX, y: e.clientY, on: false, dx: 0 };
  if (d.a < 0) return;
  clearTimeout(st.press);
  st.press = setTimeout(() => { if (st.drag === d && !d.moved) { buzz(); d.lifted = true; yearPaint(st, d, d.a); } }, pressDelays(st).sel);
}

function yearMove(st, d, e) {
  if (!d.lifted) {
    const dist = Math.hypot(e.clientX - d.x, e.clientY - d.y);
    if (d.touch) {
      const s = st.swipe;
      if (dist > 8) { clearTimeout(st.press); d.moved = true; }
      if (s && !s.on && Math.abs(e.clientX - s.x) > 12 && Math.abs(e.clientX - s.x) > 1.5 * Math.abs(e.clientY - s.y)) s.on = true;
      if (s?.on) swipeMove(st, e.clientX - s.x);
      return;
    }
    if (dist < 4 || d.a < 0) return;
    d.lifted = d.moved = true;
    yearTip(st, null);
  }
  const cell = document.elementFromPoint(e.clientX, e.clientY)?.closest?.(".cal-yday");
  const b = cell && st.root.contains(cell) ? +cell.dataset.yd : d.b;
  if (b !== d.b) yearPaint(st, d, b);
}

function yearUp(st, d, e) {
  st.drag = null;
  const t = d.touch ? 1 : 0;
  for (const c of st.root.querySelectorAll(".cal-yday.picking")) c.classList.remove("picking");
  focusGrid(st);
  if (d.lifted && d.b >= 0 && (d.b !== d.a || d.touch)) { st.command(`yrange:${d.a}:${d.b}:${t}`); return; }
  if (d.moved && d.touch) return; // a scroll
  if (d.a >= 0) st.command(`yday:${d.a}:${t}`);
}

// 0.8.0 part 2: the list scrolled so that [top, top + height) shows under the sticky day heading (top -1: today's heading,
// or the top, a frame later once the new dates are drawn).
export function listReveal(key, top, height) {
  if (!hasPage) return; // no page (prerender, server render)
  let tries = 0;
  const go = () => {
    const sc = rootOf(key)?.querySelector(".cal-list-scroll");
    if (!sc) { if (++tries < 30) requestAnimationFrame(go); return; }
    if (top < 0) { sc.scrollTop = sc.querySelector(".cal-lday.today")?.offsetTop ?? 0; return; }
    const head = sc.querySelector(".cal-lhead")?.offsetHeight ?? 36;
    if (top - head < sc.scrollTop) sc.scrollTop = Math.max(0, top - head - 4);
    else if (top + height > sc.scrollTop + sc.clientHeight) sc.scrollTop = top + height - sc.clientHeight + 4;
  };
  if (top < 0) requestAnimationFrame(go); else go();
}

export function renameStart(key, id, name) {
  if (!hasPage) return; // no page (prerender, server render)
  const st = cals.get(key);
  if (!st) return;
  st.root.querySelector(".cal-rename")?.remove();
  let tries = 0;
  const open = () => {
    const el = evOf(st.root, id);
    if (!el) { if (++tries < 120) requestAnimationFrame(open); return; }
    const r = el.getBoundingClientRect(), o = st.root.getBoundingClientRect();
    const input = document.createElement("input");
    input.type = "text";
    input.className = "cal-rename";
    input.value = name;
    input.setAttribute("aria-label", el.getAttribute("aria-label") ?? name);
    input.style.left = `${Math.round(r.left - o.left)}px`;
    input.style.top = `${Math.round(r.top - o.top)}px`;
    input.style.width = `${Math.max(Math.round(r.width), 160)}px`;
    let done = false;
    const close = (keep) => {
      if (done) return;
      done = true;
      const value = input.value;
      input.remove();
      focusGrid(st);
      if (keep && value.trim() && value !== name) st.command(`rename:${id}:${value}`);
    };
    input.addEventListener("keydown", (e) => {
      e.stopPropagation();
      if (e.key === "Enter") { e.preventDefault(); close(true); }
      else if (e.key === "Escape") { e.preventDefault(); close(false); }
    });
    input.addEventListener("blur", () => close(true));
    input.addEventListener("pointerdown", (e) => e.stopPropagation());
    st.root.append(input);
    input.focus({ preventScroll: true });
    input.select();
  };
  requestAnimationFrame(open);
}

// Only when the focus is elsewhere: a focus() call right after C# redrew forces the style and layout of every block at once.
function focusGrid(st) {
  const g = st.root.querySelector(".cal-grid, .cal-month, .cal-list, .cal-year");
  if (g && document.activeElement !== g) g.focus({ preventScroll: true });
}

// ---- geometry --------------------------------------------------------------------------------------------------------

const rtl = (st) => st.root.getAttribute("dir") === "rtl";
const num = (el, name, d) => { const v = el?.getAttribute(name); return v == null ? d : +v; };
const keysOf = (e) => (e.shiftKey ? 1 : 0) | (e.ctrlKey || e.metaKey ? 2 : 0) | (e.altKey ? 4 : 0);

// The time grid: the column and the axis minute under a client point (unclamped), snapped.
function gridAt(st, x, y, snap = true) {
  const g = st.root.querySelector(".cal-grid");
  if (!g) return null;
  const r = g.getBoundingClientRect();
  const w = num(g, "data-col-w", 100), px = num(g, "data-hour-px", 48), cols = num(g, "data-cols", 7), sn = num(g, "data-snap", 15);
  const dx = rtl(st) ? r.right - x : x - r.left;
  const col = Math.max(0, Math.min(cols - 1, Math.floor(dx / w)));
  let min = ((y - r.top) / px) * 60;
  if (snap) min = Math.round(min / sn) * sn;
  min = Math.max(0, Math.min(num(g, "data-minutes", 1440), min));
  return { col, min, w, px, sn, inside: dx >= 0 && dx < cols * w };
}

// The month (or the all-day strip): the day index under a client point.
function dayAt(st, x, y) {
  const strip = st.root.querySelector(".cal-strip");
  const m = st.root.querySelector(".cal-month");
  if (m) {
    const r = m.getBoundingClientRect();
    const w = num(m, "data-cell-w", 100), cols = num(m, "data-cols", 7), wk = num(m, "data-wk", 0);
    const dx = (rtl(st) ? r.right - x : x - r.left) - wk;
    const col = Math.max(0, Math.min(cols - 1, Math.floor(dx / w)));
    const weeks = m.querySelectorAll(".cal-week");
    let row = weeks.length - 1;
    for (let i = 0; i < weeks.length; i++) {
      const b = weeks[i].getBoundingClientRect();
      if (y < b.bottom) { row = i; break; }
    }
    return Math.max(0, row) * cols + col;
  }
  if (strip) {
    const g = st.root.querySelector(".cal-grid");
    const r = strip.getBoundingClientRect();
    const w = num(g, "data-col-w", 100), cols = num(g, "data-cols", 7);
    const dx = rtl(st) ? r.right - x : x - r.left;
    return Math.max(0, Math.min(cols - 1, Math.floor(dx / w)));
  }
  return 0;
}

const overStrip = (st, y) => {
  const s = st.root.querySelector(".cal-allday");
  if (!s) return false;
  const r = s.getBoundingClientRect();
  return y >= r.top && y < r.bottom;
};

// ---- pointer ---------------------------------------------------------------------------------------------------------

function pressDelays(st) {
  const [ev, sel] = (st.root.getAttribute("data-press") ?? "450,450").split(",").map(Number);
  return { ev: ev || 450, sel: sel || 450 };
}

function down(st, e) {
  if (e.button !== 0 && e.pointerType === "mouse") return;
  // On a phone a month day's number is part of its cell (a tap lists the day; the list's title opens it).
  const phoneNum = st.root.classList.contains("cal-narrow") && e.target.closest?.(".cal-cell [data-nav]");
  if (!phoneNum && e.target.closest?.("button, input, .cal-pop, .cal-daylist")) return;
  if (st.drag) return;
  const touch = e.pointerType !== "mouse";
  const readonly = st.root.hasAttribute("data-readonly");
  if (e.target.closest?.(".cal-year")) { yearDown(st, e, touch); return; }
  // 0.8.0 part 2: the list: a click or a tap selects a row, a swipe sideways changes the dates; nothing is dragged.
  if (e.target.closest?.(".cal-list")) {
    const row = e.target.closest(".cal-lrow");
    if (!touch) e.preventDefault();
    st.drag = { id: row ? +row.dataset.id : -1, row: row ? +row.dataset.row : -1, el: row, kind: "list", touch, x: e.clientX, y: e.clientY, pid: e.pointerId, lifted: false, moved: false, keys: keysOf(e) };
    if (touch) st.swipe = { x: e.clientX, y: e.clientY, on: false, dx: 0 };
    return;
  }
  const ev = e.target.closest?.(".cal-ev");
  const edge = e.target.closest?.(".cal-edge");
  const month = !!st.root.querySelector(".cal-month");
  const inGrid = !!e.target.closest?.(".cal-grid");
  const inStrip = !!e.target.closest?.(".cal-strip");
  const inMonth = !!e.target.closest?.(".cal-month");
  if (!ev && !inGrid && !inStrip && !inMonth) return;
  // No text selection (a selection dragged would cancel the gesture); the grid takes the focus itself.
  if (!touch) e.preventDefault();
  const d = {
    id: ev ? +ev.dataset.id : -1, el: ev, mode: "press", touch, x: e.clientX, y: e.clientY, pid: e.pointerId,
    lifted: false, moved: false, edge: edge?.dataset.edge ?? null, strip: !!ev?.closest(".cal-strip"), bar: !!ev?.closest(".cal-strip, .cal-bars"),
    month, keys: keysOf(e), start: null, last: null, draft: null, can: true,
  };
  if (ev) {
    d.kind = d.edge ? d.edge : "move";
    d.start = month || d.strip ? { day: dayAt(st, e.clientX, e.clientY) } : gridAt(st, e.clientX, e.clientY);
    d.top = +(ev.dataset.top ?? 0);
    d.mins = +(ev.dataset.min ?? 0);
    d.col = +(ev.dataset.col ?? 0);
  } else {
    d.kind = inGrid ? "draw" : "days";
    d.start = inGrid ? gridAt(st, e.clientX, e.clientY, false) : { day: dayAt(st, e.clientX, e.clientY) };
    if (inGrid) d.start.min = Math.floor(d.start.min / d.start.sn) * d.start.sn;
  }
  st.drag = d;
  // The edges of a selected event resize at once, by touch too; the rest of an event lifts after a long press.
  if (touch) {
    const delays = pressDelays(st);
    if (ev && d.edge && ev.classList.contains("selected") && !readonly) lift(st, e);
    else if (!readonly) {
      clearTimeout(st.press);
      st.press = setTimeout(() => { if (st.drag === d && !d.moved) { buzz(); lift(st, null); } }, ev ? delays.ev : delays.sel);
    }
    // A sideways swipe on the time grid or the month changes the days (the grid scrolls up and down by itself).
    st.swipe = { x: e.clientX, y: e.clientY, on: false, dx: 0 };
  }
}

// The gesture becomes a drag: asks C# first (a drag hook may refuse), then follows the pointer.
function lift(st, e) {
  const d = st.drag;
  if (!d || d.lifted) return;
  if (st.root.hasAttribute("data-readonly")) return;
  if (d.id >= 0) {
    const lock = d.kind === "move" ? "lock-x" : d.kind === "end" ? "lock-e" : "lock-s";
    if (d.el.classList.contains("locked") || d.el.classList.contains(lock)) { shakeEl(d.el); st.drag = null; return; }
    answer = "ok";
    if ((st.root.getAttribute("data-hooks") ?? "").includes("g")) st.command(`ds:${d.id}:${d.kind}:${d.touch ? 1 : 0}`);
    if (answer === "no") { shakeEl(d.el); st.drag = null; return; }
    d.el.classList.add("lifted");
    // Every piece of the event follows the one held.
    d.pieces = [...st.root.querySelectorAll(`.cal-ev[data-id="${d.id}"]`)];
    for (const p of d.pieces) p.classList.add("dragging");
  } else {
    d.draft = document.createElement("div");
    d.draft.className = "cal-draft";
    d.draft.setAttribute("aria-hidden", "true");
    (d.kind === "draw" ? st.root.querySelector(".cal-events") : st.root.querySelector(".cal-strip, .cal-bars"))?.append(d.draft);
  }
  d.lifted = true;
  try { st.root.setPointerCapture(d.pid); } catch { /* gone */ }
  if (st.swipe) st.swipe = null;
  if (e) follow(st, e.clientX, e.clientY);
  else follow(st, d.x, d.y);
}

function shakeEl(el) {
  if (!el || still()) return;
  el.classList.remove("shake");
  void el.offsetWidth;
  el.classList.add("shake");
  el.addEventListener("animationend", () => el.classList.remove("shake"), { once: true });
}

function move(st, e) {
  const d = st.drag;
  if (!d || e.pointerId !== d.pid) return;
  if (d.kind === "year") { yearMove(st, d, e); return; }
  const dist = Math.hypot(e.clientX - d.x, e.clientY - d.y);
  if (!d.lifted) {
    if (d.touch) {
      const s = st.swipe;
      if (dist > 8) { clearTimeout(st.press); d.moved = true; }
      if (s && !s.on && Math.abs(e.clientX - s.x) > 12 && Math.abs(e.clientX - s.x) > 1.5 * Math.abs(e.clientY - s.y)) s.on = true;
      if (s?.on) swipeMove(st, e.clientX - s.x);
      return;
    }
    if (dist < 4) return;
    d.moved = true;
    if (d.kind === "list") return;
    lift(st, e);
    return;
  }
  d.moved = d.moved || dist >= 4;
  if (d.id >= 0 && d.kind === "move" && handOff(st, d, e.clientX, e.clientY)) return;
  follow(st, e.clientX, e.clientY);
}

// Where the drag is: an event's pieces move or stretch, a draft covers the drawn range.
function follow(st, x, y) {
  const d = st.drag;
  if (!d) return;
  if (d.id >= 0) {
    if (d.month || (d.strip && !st.root.querySelector(".cal-grid")) || (d.bar && d.kind === "move" && overStrip(st, y)) || d.strip && d.kind !== "move") {
      // A bar: whole days. Over the strip a dragged block becomes a bar ("allday").
      const day = dayAt(st, x, y);
      d.last = { day, toStrip: !d.bar };
      const by = day - d.start.day;
      if (d.kind === "move") {
        const w = d.month ? num(st.root.querySelector(".cal-month"), "data-cell-w", 100) : num(st.root.querySelector(".cal-grid"), "data-col-w", 100);
        const per = d.month ? num(st.root.querySelector(".cal-month"), "data-cols", 7) : 7;
        const rows = d.month ? Math.floor(day / per) - Math.floor(d.start.day / per) : 0;
        const cols = d.month ? (day % per) - (d.start.day % per) : by;
        const rowH = d.month ? (st.root.querySelector(".cal-week")?.offsetHeight ?? 100) : 0;
        const sx = (rtl(st) ? -1 : 1) * cols * w;
        for (const p of d.pieces) p.style.transform = `translate(${sx}px, ${rows * rowH}px)`;
      } else {
        d.el.classList.add("stretch");
        d.el.dataset.to = day;
      }
      return;
    }
    const at = gridAt(st, x, y);
    if (!at) return;
    if (d.kind === "move" && d.bar) {
      // A bar out of the strip into the grid: a timed block where it is dropped.
      d.last = { col: at.col, min: at.min, timed: true };
      d.el.style.transform = `translate(${x - d.x}px, ${y - d.y}px)`;
      return;
    }
    if (d.kind === "move" && overStrip(st, y)) {
      d.last = { col: at.col, allday: true };
      d.el.style.transform = `translate(${x - d.x}px, ${y - d.y}px)`;
      return;
    }
    d.last = at;
    if (d.kind === "move") {
      const dc = at.col - d.start.col;
      const dm = at.min - d.start.min;
      d.last = { col: d.col + dc, min: Math.max(0, d.top + dm), grab: d.col };
      const sx = (rtl(st) ? -1 : 1) * dc * at.w;
      const sy = Math.round(dm * at.px / 60);
      for (const p of d.pieces) p.style.transform = `translate(${sx}px, ${sy}px)`;
    } else if (d.kind === "end") {
      const min = d.col === at.col ? Math.max(d.top + at.sn, at.min) : at.min;
      d.last = { col: at.col, min, grab: d.col };
      if (at.col === d.col) d.el.style.height = `${Math.max(Math.round((min - d.top) * at.px / 60), 12)}px`;
      else d.el.classList.add("stretch");
    } else if (d.kind === "start") {
      const min = d.col === at.col ? Math.min(d.top + d.mins - at.sn, at.min) : at.min;
      d.last = { col: at.col, min, grab: d.col };
      if (at.col === d.col) {
        const top0 = Math.round(d.top * at.px / 60), top1 = Math.round(min * at.px / 60);
        d.el.style.transform = `translateY(${top1 - top0}px)`;
        d.el.style.height = `${Math.max(d.el.offsetHeight - (top1 - top0) + (parseFloat(d.el.dataset.h0 ?? "0") || 0), 12)}px`;
        if (!d.el.dataset.h0) d.el.dataset.h0 = "0";
      }
    }
    if ((st.root.getAttribute("data-hooks") ?? "").includes("m") && d.last.col != null && d.last.min != null) {
      const key = `${d.last.col}:${d.last.min}`;
      if (key !== d.sent) { d.sent = key; st.command(`dm:${d.id}:${d.last.col}:${d.last.min}`); }
    }
    return;
  }
  // Drawing a range.
  if (d.kind === "draw") {
    const at = gridAt(st, x, y, false);
    if (!at) return;
    const c0 = Math.min(d.start.col, at.col), c1 = Math.max(d.start.col, at.col);
    let m0 = d.start.min, m1 = Math.ceil(at.min / at.sn) * at.sn;
    if (at.col === d.start.col && m1 <= m0) { m1 = m0 + at.sn; m0 = Math.floor(at.min / at.sn) * at.sn; if (m0 >= d.start.min) m0 = d.start.min; m1 = Math.max(m1, d.start.min + at.sn); }
    if (at.col < d.start.col) { m0 = Math.floor(at.min / at.sn) * at.sn; m1 = d.start.min + at.sn; }
    d.last = { c0: at.col < d.start.col ? at.col : d.start.col, m0, c1: at.col < d.start.col ? d.start.col : at.col, m1 };
    const top = Math.round(m0 * at.px / 60), bottom = Math.round(m1 * at.px / 60);
    const side = rtl(st) ? "right" : "left";
    d.draft.style[side] = `${c0 * at.w}px`;
    d.draft.style.width = `${(c1 - c0 + 1) * at.w - 2}px`;
    d.draft.style.top = `${top}px`;
    d.draft.style.height = `${Math.max(bottom - top, 8)}px`;
    if (c0 !== c1) d.draft.classList.add("multi");
    else d.draft.classList.remove("multi");
    if ((st.root.getAttribute("data-hooks") ?? "").includes("v")) {
      const key = `${d.last.c0}:${d.last.m0}:${d.last.c1}:${d.last.m1}`;
      if (key !== d.asked) {
        d.asked = key;
        answer = "ok";
        st.command(`sq:${key}`);
        d.can = answer !== "no";
        d.draft.classList.toggle("no", !d.can);
      }
    }
    return;
  }
  // Days: across the strip or the month.
  const day = dayAt(st, x, y);
  d.last = { d0: Math.min(d.start.day, day), d1: Math.max(d.start.day, day) };
  for (const c of st.root.querySelectorAll(".cal-cell.picked, .cal-adcell.picked")) c.classList.remove("picked");
  const cells = st.root.querySelectorAll(".cal-cell, .cal-adcell");
  for (const c of cells) {
    const i = +(c.dataset.day ?? c.dataset.col ?? -1);
    if (i >= d.last.d0 && i <= d.last.d1) c.classList.add("picked");
  }
  if (d.draft) d.draft.style.display = "none";
}

function up(st, e, cancelled) {
  const d = st.drag;
  clearTimeout(st.press);
  if (st.swipe?.on) { swipeEnd(st, cancelled ? 0 : e.clientX - st.swipe.x); st.swipe = null; st.drag = null; return; }
  st.swipe = null;
  if (!d || e.pointerId !== d.pid) return;
  if (cancelled && !d.lifted) { st.drag = null; return; }
  if (cancelled) { cancel(st); return; }
  if (d.kind === "year") { yearUp(st, d, e); return; }
  if (!d.lifted) {
    st.drag = null;
    if (d.moved && d.touch) return; // a scroll
    // A tap or a click.
    const t = d.touch ? 1 : 0;
    if (d.kind === "list") {
      if (d.id >= 0 && !d.moved) { st.command(`lfocus:${d.row}`); st.command(`sel:${d.id}:${d.keys}:${e.clientX | 0}:${e.clientY | 0}:${t}`); }
      focusGrid(st);
      return;
    }
    if (d.id >= 0) {
      st.command(`sel:${d.id}:${d.keys}:${e.clientX | 0}:${e.clientY | 0}:${t}`);
      focusGrid(st);
      return;
    }
    if (d.kind === "draw") {
      const at = gridAt(st, e.clientX, e.clientY, false);
      if (at) st.command(`click:${at.col}:${Math.floor(at.min / at.sn) * at.sn}:${e.clientX | 0}:${e.clientY | 0}:${d.keys}:${t}`);
    } else {
      const day = dayAt(st, e.clientX, e.clientY);
      if (d.month && st.root.classList.contains("cal-narrow")) {
        const cell = st.root.querySelector(`.cal-cell[data-day="${day}"]`)?.getBoundingClientRect();
        st.command(cell ? `phoneday:${day}:${cell.left | 0}:${cell.top | 0}:${cell.width | 0}:${cell.height | 0}` : `phoneday:${day}`);
      }
      else st.command(`clickday:${day}:${e.clientX | 0}:${e.clientY | 0}:${d.keys}:${t}`);
    }
    focusGrid(st);
    return;
  }
  finish(st, d);
}

function finish(st, d) {
  const t = d.touch ? 1 : 0;
  const l = d.last;
  reset(st, d);
  st.drag = null;
  // Focus first, while the page is still as it was: after the command C# has redrawn and focus() would lay it all out.
  focusGrid(st);
  if (!l) { if (d.id >= 0) st.command("de"); return; }
  if (d.id >= 0) {
    if (d.month) {
      if (d.kind === "move") st.command(`mdrop:${d.id}:move:${l.day - d.start.day}`);
      else st.command(`mdrop:${d.id}:${d.kind}:${l.day}`);
    } else if (l.allday) st.command(`drop:${d.id}:allday:${l.col}:0:0`);
    else if (l.timed) st.command(`drop:${d.id}:timed:${l.col}:${l.min}:0`);
    else if (d.strip && d.kind === "move") st.command(`drop:${d.id}:days:${l.day}:0:${d.start.day}`);
    else if (d.strip && l.day != null) st.command(`drop:${d.id}:${d.kind === "end" ? "allday" : "allday"}:${l.day}:0:0`);
    else st.command(`drop:${d.id}:${d.kind}:${l.col}:${l.min}:${l.grab ?? l.col}`);
    return;
  }
  if (d.kind === "draw") {
    if (d.can) st.command(`create:${l.c0}:${l.m0}:${l.c1}:${l.m1}:${t}`);
  } else if (l.d0 != null) {
    st.command(`createday:${l.d0}:${l.d1}:${t}`);
  }
}

// Puts everything a drag changed back (C# redraws what was dropped).
function reset(st, d) {
  for (const p of d.pieces ?? []) { p.style.transform = ""; p.classList.remove("dragging"); }
  if (d.el) {
    d.el.style.transform = "";
    d.el.style.height = "";
    delete d.el.dataset.h0;
    d.el.classList.remove("lifted", "stretch");
  }
  d.draft?.remove();
  for (const c of st.root.querySelectorAll(".cal-cell.picked, .cal-adcell.picked")) c.classList.remove("picked");
  for (const c of st.root.querySelectorAll(".cal-yday.picking")) c.classList.remove("picking");
  try { st.root.releasePointerCapture(d.pid); } catch { /* gone */ }
}

function cancel(st) {
  const d = st.drag;
  clearTimeout(st.press);
  if (st.swipe?.on) swipeEnd(st, 0);
  st.swipe = null;
  if (!d) return;
  st.drag = null;
  const lifted = d.lifted;
  reset(st, d);
  if (lifted && d.id >= 0) st.command("de");
}

// ---- 0.8.0 part 2: between the calendar and a timeline of its model -------------------------------------------------
//
// A block lifted and carried more than 12 px out of the calendar goes on as external.mjs's carry (its card, a finger's
// touch events, the timeline's edge scroll); over the linked timeline (data-link: its data-tl) and back over the calendar
// this calendar's surface is asked where it is. A bar dragged out of that timeline (AllowEventTransfer) comes the same way.
// C# answers each new place at once ("xq:..." -> "ok|no:..."), draws nothing itself, and makes the move on "xd:...".

function handOff(st, d, x, y) {
  const link = st.root.getAttribute("data-link");
  if (!link || !globalThis.__tlCarry) return false;
  const r = st.root.getBoundingClientRect();
  if (x >= r.left - 12 && x <= r.right + 12 && y >= r.top - 12 && y <= r.bottom + 12) return false;
  const name = d.el.querySelector(".cal-ev-name, .cal-bar-name")?.textContent ?? d.el.getAttribute("aria-label") ?? "";
  const info = { tl: link, id: d.id, name: name.trim(), touch: d.touch, clientX: x, clientY: y };
  reset(st, d);
  st.drag = null;
  if ((st.root.getAttribute("data-hooks") ?? "").includes("g")) st.command("de");
  globalThis.__tlCarry(info);
  return true;
}

const inside = (r, x, y) => x >= r.left && x <= r.right && y >= r.top && y <= r.bottom;

function acrossSurface(st) {
  return {
    hit(x, y, info) {
      const link = st.root.getAttribute("data-link");
      if (!link || String(info.tl) !== link) return null;
      const r = st.root.getBoundingClientRect();
      if (inside(r, x, y)) {
        // The time grid and the month (and the weeks) take a drop; the list and the year do not.
        const sc = st.root.querySelector(".cal-scroll");
        if (!sc || !st.root.querySelector(".cal-grid, .cal-month")) return null;
        const v = sc.getBoundingClientRect();
        const head = st.root.querySelector(".cal-grid") ? Math.max(v.top, st.root.querySelector(".cal-head")?.getBoundingClientRect().bottom ?? v.top) : v.top;
        return { id: `${st.key}:c`, where: "c", vp: sc, v, left: v.left, top: head };
      }
      const vp = document.querySelector(`.tl-viewport[data-tl="${link}"]`);
      if (!vp) return null;
      const v = vp.getBoundingClientRect();
      if (!inside(v, x, y)) return null;
      const labels = vp.querySelector(".tl-labels")?.getBoundingClientRect();
      const header = vp.querySelector(".tl-header")?.getBoundingClientRect();
      const left = labels ? (vp.__tlRtl ? v.left : labels.right) : v.left, top = header ? header.bottom : v.top;
      const right = labels && vp.__tlRtl ? labels.left : v.right;
      if (x < left || x > right || y < top) return null;
      return { id: `${st.key}:t`, where: "t", vp, v, left, top, body: vp.querySelector(".tl-body") };
    },
    over(info, h, x, y) { acrossOver(st, info, h, x, y, false); },
    out() { acrossClear(st); },
    drop(info, h, x, y) { acrossOver(st, info, h, x, y, true); },
  };
}

// The place under the pointer as C# reads it: "t:<id>:<body x>:<body y>" over the timeline, "c:<id>:g:<col>:<min>" over the
// time grid, "c:<id>:s:<day>:0" over the all-day strip, "c:<id>:d:<day>:0" over the month; null where nothing may go.
function acrossPlace(st, info, h, x, y) {
  if (h.where === "t") {
    if (!h.body) return null;
    const b = h.body.getBoundingClientRect();
    const bx = h.vp.__tlRtl ? b.right - x - 10 : x - b.left - 10;
    return { q: `t:${info.id}:${Math.round(bx)}:${Math.round(y - b.top)}`, kind: "t" };
  }
  if (st.root.querySelector(".cal-month")) return { q: `c:${info.id}:d:${dayAt(st, x, y)}:0`, kind: "d", day: dayAt(st, x, y) };
  if (overStrip(st, y)) { const day = dayAt(st, x, y); return { q: `c:${info.id}:s:${day}:0`, kind: "s", day }; }
  if (y < h.top) return null;
  const at = gridAt(st, x, y);
  if (!at || !at.inside) return null;
  return { q: `c:${info.id}:g:${at.col}:${at.min}`, kind: "g", at };
}

function acrossOver(st, info, h, x, y, dropping) {
  const place = acrossPlace(st, info, h, x, y);
  if (dropping) {
    acrossClear(st);
    if (place) st.command(`xd:${place.q}:${info.touch ? 1 : 0}`);
    return;
  }
  if (!place) { acrossClear(st); return; }
  if (st.across?.q === place.q) return;
  answer = "";
  st.command(`xq:${place.q}`);
  const a = answer.split(":");
  const no = a[0] !== "ok";
  if (st.across?.kind !== place.kind) acrossClear(st);
  st.across = { q: place.q, kind: place.kind };
  if (place.kind === "t") {
    if (a.length < 5) { acrossClear(st); return; }
    tlShow(h.vp, +a[1], +a[2], +a[3], +a[4], no, info.name);
    st.across.vp = h.vp;
  } else if (place.kind === "g") {
    const events = st.root.querySelector(".cal-events");
    if (!events) return;
    let g = st.ghost;
    if (!g || !g.isConnected) {
      g = st.ghost = document.createElement("div");
      g.className = "cal-draft cal-ghost";
      g.setAttribute("aria-hidden", "true");
      events.append(g);
    }
    const { at } = place;
    const mins = Math.max(at.sn, +a[1] || 60);
    g.style[rtl(st) ? "right" : "left"] = `${at.col * at.w}px`;
    g.style.width = `${at.w - 2}px`;
    g.style.top = `${Math.round(at.min * at.px / 60)}px`;
    g.style.height = `${Math.max(Math.round(mins * at.px / 60), 12)}px`;
    g.classList.toggle("no", no);
    if (g.textContent !== info.name) g.textContent = info.name;
  } else {
    for (const c of st.root.querySelectorAll(".cal-cell.picked, .cal-adcell.picked")) c.classList.remove("picked", "no");
    const sel = place.kind === "d" ? `.cal-cell[data-day="${place.day}"]` : `.cal-adcell[data-col="${place.day}"]`;
    const cell = st.root.querySelector(sel);
    if (cell) { cell.classList.add("picked"); cell.classList.toggle("no", no); }
  }
}

function acrossClear(st) {
  if (!st.across && !st.ghost) return;
  st.ghost?.remove();
  st.ghost = null;
  if (st.across?.vp) for (const el of st.across.vp.querySelectorAll(".tl-drop-row, .tl-drop-bar")) el.remove();
  for (const c of st.root.querySelectorAll(".cal-cell.picked, .cal-adcell.picked")) c.classList.remove("picked", "no");
  st.across = null;
}

// The place in the timeline: its row tinted, the bar it would be outlined (as external.mjs draws a drop there).
function tlShow(vp, top, height, x, width, refused, label) {
  const body = vp.querySelector(".tl-body");
  if (!body) return;
  let row = body.querySelector(":scope > .tl-drop-row");
  let bar = body.querySelector(":scope > .tl-drop-bar");
  if (!row || !bar) {
    row?.remove();
    bar?.remove();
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
  const h = bar.offsetHeight || 24;
  bar.style.transform = `translate(${x}px, ${top + Math.max(0, Math.round((height - h) / 2))}px)`;
  bar.style.width = `${Math.max(8, width)}px`;
  if (bar.textContent !== label) bar.textContent = label;
}

// ---- swipes (a phone) ------------------------------------------------------------------------------------------------

function swipeLayers(st) {
  return st.root.querySelectorAll(".cal-heads, .cal-strip, .cal-grid, .cal-month, .cal-list, .cal-year");
}

function swipeMove(st, dx) {
  st.swipe.dx = dx;
  if (st.drag) clearTimeout(st.press);
  for (const el of swipeLayers(st)) el.style.transform = `translateX(${Math.round(dx)}px)`;
}

function swipeEnd(st, dx) {
  const month = !!st.root.querySelector(".cal-month, .cal-list, .cal-year");
  const w = month ? st.root.clientWidth : num(st.root.querySelector(".cal-grid"), "data-col-w", 100);
  let n = Math.round(-dx / w);
  if (n === 0 && Math.abs(dx) > Math.min(60, w / 3)) n = dx < 0 ? 1 : -1;
  if (month) n = Math.sign(n);
  if (rtl(st)) n = -n;
  const layers = swipeLayers(st);
  if (n === 0 || still()) {
    for (const el of layers) el.style.transform = "";
    if (n !== 0) st.command(`shift:${n}`);
    return;
  }
  // Snap: the days slide to the next column (or month), then C# redraws them in place.
  const to = month ? (dx < 0 ? -w : w) : -n * w * (rtl(st) ? -1 : 1);
  for (const el of layers) { el.style.transition = "transform 140ms ease-out"; el.style.transform = `translateX(${Math.round(to)}px)`; }
  setTimeout(() => {
    for (const el of swipeLayers(st)) { el.style.transition = ""; el.style.transform = ""; }
    st.command(`shift:${n}`);
  }, 140);
}

// ---- clicks, menus, hover, keys --------------------------------------------------------------------------------------

function click(st, e) {
  const nav = e.target.closest?.("[data-nav]");
  if (nav && st.root.classList.contains("cal-narrow") && nav.closest(".cal-cell")) { e.preventDefault(); return; }
  if (nav) { e.preventDefault(); st.command(`nav:${nav.dataset.nav}`); return; }
  const mo = e.target.closest?.("[data-navmonth]");
  if (mo) { e.preventDefault(); st.command(`ymonth:${mo.dataset.navmonth}`); return; }
  const wk = e.target.closest?.("[data-navweek]");
  if (wk) { e.preventDefault(); st.command(`navweek:${wk.dataset.navweek}`); return; }
  const more = e.target.closest?.("[data-more]");
  if (more) {
    e.preventDefault();
    const r = more.getBoundingClientRect();
    const t = e.pointerType && e.pointerType !== "mouse" ? 1 : 0;
    st.command(`more:${more.dataset.more}:${r.left | 0}:${r.top | 0}:${r.width | 0}:${r.height | 0}:${t}`);
  }
}

function menu(st, e) {
  if (st.root.getAttribute("data-menu") !== "true") return;
  const ev = e.target.closest?.(".cal-ev, .cal-lrow");
  const at = st.root.querySelector(".cal-grid") ? gridAt(st, e.clientX, e.clientY) : null;
  const day = at ? at.col : dayAt(st, e.clientX, e.clientY);
  e.preventDefault();
  if (st.drag && !st.drag.lifted) { clearTimeout(st.press); st.drag = null; }
  st.command(`menu:${ev ? ev.dataset.id : -1}:${day}:${at ? at.min : -1}:${e.clientX | 0}:${e.clientY | 0}:${e.pointerType === "touch" ? 1 : 0}`);
}

function hoverIn(st, e) {
  if (e.pointerType !== "mouse" || st.drag) return;
  const yd = e.target.closest?.(".cal-yday");
  if (yd) { yearTip(st, yd); return; }
  if (!(st.root.getAttribute("data-hooks") ?? "").includes("h")) return;
  const ev = e.target.closest?.(".cal-ev, .cal-lrow");
  clearTimeout(st.hoverTimer);
  if (!ev || ev === st.hovered) { if (!ev) st.hovered = null; return; }
  st.hovered = ev;
  st.hoverTimer = setTimeout(() => { if (st.hovered === ev) st.command(`hover:${ev.dataset.id}:${e.clientX | 0}:${e.clientY | 0}:0`); }, 250);
}

const KEYS = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "PageUp", "PageDown", "Home", "End", "Enter", "Delete", "Backspace", "F2", "+", "-", "=", "Escape"]);

function keydown(st, e) {
  if (e.target.closest?.("input, textarea, .cal-pop")) {
    if (e.key === "Escape" && e.target.closest?.(".cal-pop")) { e.preventDefault(); st.command("key:Escape:0"); focusGrid(st); }
    return;
  }
  if (!e.target.closest?.(".cal-grid, .cal-month, .cal-list, .cal-year")) return;
  if (e.key === "Escape" && st.drag) { e.preventDefault(); cancel(st); return; }
  const ctrl = e.ctrlKey || e.metaKey;
  const letter = ctrl && /^[zyxcva]$/i.test(e.key);
  if (!KEYS.has(e.key) && !letter) return;
  e.preventDefault();
  let k = letter ? e.key.toLowerCase() : e.key;
  // Right to left: the arrows follow the screen.
  if (rtl(st) && (k === "ArrowLeft" || k === "ArrowRight")) k = k === "ArrowLeft" ? "ArrowRight" : "ArrowLeft";
  st.command(`key:${k}:${keysOf(e)}`);
}
