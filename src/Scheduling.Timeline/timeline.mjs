// [JSImport] module "timeline" (TimelineJs.cs): the per-frame half of the timeline.
//
// C# decides what is on screen; this module does only what has to happen every frame, so no frame
// waits on WebAssembly:
//   - scrolling: report the scroll box's position and size; C# re-renders only when the visible
//     window crosses a chunk boundary (TimelineModel.OnScroll), so most reports cost a comparison;
//   - dragging a bar, or either of its edges: move it under the pointer with a CSS transform, snapped,
//     and tell C# once, on drop; drawing a new event across empty space (C# hears about it on release);
//     panning with the middle button, Space held, or a finger; C# reschedules (the event and everything after it) and re-renders the bars
//     that changed; the dragged element is replaced, so nothing here has to undo its transform.
//   - the keyboard (arrows edit the selected event while the timeline has focus), Ctrl+wheel zoom,
//     double-clicks, the context menu (right-click, long press, the Menu key) and the hovered event,
//     handed to C# as commands; the text box that renames a bar in place;
//   - motion: the hover card, the time beside a dragged bar, and the glide after an edit (FLIP: C#
//     renders the result, then each bar is animated from where it was). See "motion" below.
//
// Timings for the benchmark (bench/timeline.mjs) go to window.__schedPerf.

const perf = (globalThis.__schedPerf ??= { drops: [], scrolls: 0 });
let detachers = [];
let current = null; // the attached viewport
let command = null; // C#'s command handler (TimelineModel.Command)
let longPress = 0;
let hoverTimer = 0;
let hoverSent = null;

export function search() {
  return location.search;
}

export function mark(name) {
  performance.mark(name);
}

/** C# publishes its own timings and counts here (JSON), for the benchmark and the console. */
export function report(json) {
  Object.assign(perf, JSON.parse(json));
}

export function attach(viewport, body, onScroll, onDrop, onSelect, onCommand) {
  detach();
  current = viewport;
  currentBody = body;
  command = onCommand;

  // ---- scrolling ------------------------------------------------------------------------------
  const send = () => {
    perf.scrolls++;
    drawOverview();
    hideCard();
    onScroll(`${viewport.scrollLeft},${viewport.scrollTop},${viewport.clientWidth},${viewport.clientHeight}`);
  };
  viewport.addEventListener("scroll", send, { passive: true });
  const resize = new ResizeObserver(send);
  resize.observe(viewport);
  send();

  // ---- pointer gestures -----------------------------------------------------------------------
  // On a bar: drag it (move), or its edges (resize the end, move the start). On empty space: drag out
  // a new event; with the middle button, with Space held, or with a finger: pan. A long press (touch)
  // or a right-click asks the host for its menu, when it has one.
  let drag = null;
  let spaceDown = false;
  let lastMenu = 0;
  let lastClick = { id: null, at: 0 };

  const pxPerHour = () => Number(body.dataset.pxPerHour);
  const snapStep = () => (pxPerHour() * Number(body.dataset.snapMinutes)) / 60;
  const snap = (dx) => {
    const step = snapStep();
    return step > 0 ? Math.round(dx / step) * step : dx;
  };
  const readOnly = () => body.dataset.readonly === "true";
  const hasMenu = () => viewport.dataset.menu === "true";
  const bodyPoint = (e) => {
    const b = body.getBoundingClientRect();
    return { x: e.clientX - b.left, y: e.clientY - b.top };
  };

  // A long press or the Menu key may be followed by the browser's own contextmenu event: that one is
  // swallowed, so the host's menu opens once.
  const menu = (id, clientX, clientY, swallowNext = false) => {
    if (swallowNext) lastMenu = performance.now();
    hideCard();
    const b = body.getBoundingClientRect();
    onCommand(`menu:${id ?? -1}:${(clientX - b.left).toFixed(1)}:${(clientY - b.top).toFixed(1)}:${clientX.toFixed(1)}:${clientY.toFixed(1)}`);
  };

  const startPan = (e) => {
    drag = { mode: "pan", x: e.clientX, y: e.clientY, left: viewport.scrollLeft, top: viewport.scrollTop, pointer: e.pointerId, moved: false };
    viewport.classList.add("tl-panning");
    body.setPointerCapture(e.pointerId);
  };

  const onDown = (e) => {
    if (e.button !== 0 && e.button !== 1) return;
    if (e.target.closest?.(".tl-rename")) return;
    hideCard();
    // Keys go to the timeline once it has been clicked (arrows move the selected event).
    if (document.activeElement !== viewport) viewport.focus({ preventScroll: true, focusVisible: false });
    if (e.button === 1 || (spaceDown && e.pointerType === "mouse")) {
      e.preventDefault();
      startPan(e);
      return;
    }
    if (overview && overview.rects.length && overview.host.contains(e.target)) {
      const id = overviewHit(e);
      onSelect(String(id ?? -1));
      return;
    }
    const bar = e.target.closest(".bar");
    const touch = e.pointerType !== "mouse";
    if (touch) {
      // A long press, without moving, asks for the menu.
      const press = { x: e.clientX, y: e.clientY };
      clearTimeout(longPress);
      longPress = setTimeout(() => {
        if (!drag || drag.moved || !hasMenu()) return;
        const d = drag;
        drag = null;
        if (d.mode === "pan") viewport.classList.remove("tl-panning");
        menu(bar ? bar.dataset.id : null, press.x, press.y, true);
      }, 520);
    }
    if (!bar || !body.contains(bar)) {
      if (!body.contains(e.target)) return;
      // Empty space: a finger pans, so does a mouse on a read-only timeline or at Weeks zoom; otherwise
      // a drag draws a new event (a click lets go of the selection).
      if (touch || readOnly() || pxPerHour() < 6) {
        startPan(e);
        drag.click = true;
        return;
      }
      const p = bodyPoint(e);
      const row = e.target.closest(".tl-row");
      drag = { mode: "create", x0: snap(p.x), y: p.y, row, x: e.clientX, cy: e.clientY, pointer: e.pointerId, moved: false };
      body.setPointerCapture(e.pointerId);
      e.preventDefault();
      return;
    }
    if (readOnly()) {
      onSelect(bar.dataset.id);
      if (touch) startPan(e);
      return;
    }
    const rect = bar.getBoundingClientRect();
    const edge = rect.width >= 20 ? 6 : 0;
    drag = {
      bar,
      id: bar.dataset.id,
      mode: e.clientX > rect.right - 8 ? "resize" : e.clientX < rect.left + edge ? "start" : "move",
      x: e.clientX,
      y: e.clientY,
      width: rect.width,
      left: parseFloat(bar.style.left) || 0,
      dx: 0,
      dy: 0,
      moved: false,
      pointer: e.pointerId,
      target: null,
    };
    bar.setPointerCapture(e.pointerId);
    e.preventDefault();
  };

  const onMove = (e) => {
    if (!drag) {
      hover(e);
      return;
    }
    if (e.pointerId !== drag.pointer) return;
    const rawX = e.clientX - drag.x;
    const rawY = e.clientY - drag.y;
    if (!drag.moved && Math.abs(rawX) < 3 && Math.abs(rawY) < 3) return;
    if (!drag.moved) clearTimeout(longPress);
    if (drag.mode === "pan") {
      drag.moved = true;
      viewport.scrollLeft = drag.left - rawX;
      viewport.scrollTop = drag.top - rawY;
      return;
    }
    if (drag.mode === "create") {
      drag.moved = true;
      newBar(drag, snap(bodyPoint(e).x), e);
      return;
    }
    if (!drag.moved) {
      drag.moved = true;
      drag.bar.classList.add("dragging");
      ghost(drag);
    }
    drag.dx = snap(rawX);
    if (drag.mode === "move") {
      // Rows differ in height (they grow with their lanes), so vertical movement is free and C# finds
      // the row under the bar on drop.
      drag.dy = rawY;
      drag.bar.style.transform = `translate(${drag.dx}px, ${drag.dy}px)`;
      dropTarget(drag, e.clientY);
    } else if (drag.mode === "start") {
      drag.dx = Math.min(drag.dx, drag.width - 4);
      drag.bar.style.transform = `translateX(${drag.dx}px)`;
      drag.bar.style.width = `${Math.max(4, drag.width - drag.dx)}px`;
    } else {
      drag.bar.style.width = `${Math.max(4, drag.width + drag.dx)}px`;
    }
    dragTime(drag, e);
  };

  const reset = (d) => {
    endDragFx(d);
    if (!d.bar?.isConnected) return; // C# replaced it
    d.bar.classList.remove("dragging");
    d.bar.style.transform = "";
    d.bar.style.width = `${d.width}px`;
  };

  const onUp = (e) => {
    clearTimeout(longPress);
    if (!drag || e.pointerId !== drag.pointer) return;
    const d = drag;
    drag = null;
    if (d.mode === "pan") {
      viewport.classList.remove("tl-panning");
      if (!d.moved && d.click) onSelect("-1");
      return;
    }
    if (d.mode === "create") {
      endDragFx(d);
      const x1 = snap(bodyPoint(e).x);
      if (d.moved && Math.abs(x1 - d.x0) >= snapStep()) onCommand(`create:${d.x0.toFixed(1)}:${x1.toFixed(1)}:${d.y.toFixed(1)}`);
      else onSelect("-1");
      return;
    }
    if (!d.moved) {
      onSelect(d.id);
      // Two clicks on one bar in quick succession: a double-click (counted here, because selecting
      // re-renders the bar, and the browser's own dblclick does not survive the element changing).
      const now = performance.now();
      if (lastClick.id === d.id && now - lastClick.at < 450) {
        lastClick = { id: null, at: 0 };
        onCommand(`dblclick:${d.id}`);
      } else {
        lastClick = { id: d.id, at: now };
      }
      return;
    }
    const t0 = performance.now();
    onDrop(`${d.id},${d.mode},${d.dx},${d.dy}`);
    const t1 = performance.now();
    reset(d);
    requestAnimationFrame(() => perf.drops.push({ handler: t1 - t0, toNextFrame: performance.now() - t0 }));
  };

  const onCancel = () => {
    clearTimeout(longPress);
    if (!drag) return;
    if (drag.mode === "pan") viewport.classList.remove("tl-panning");
    else reset(drag);
    drag = null;
  };

  // The browser's own menu stays unless the host has one.
  const onContext = (e) => {
    if (!hasMenu()) return;
    e.preventDefault();
    if (performance.now() - lastMenu < 700) { lastMenu = 0; return; } // already opened by a long press or the Menu key
    const bar = e.target.closest?.(".bar");
    const id = bar && body.contains(bar) ? bar.dataset.id : overview?.rects?.length ? overviewHit(e) : null;
    menu(id, e.clientX, e.clientY);
  };

  // The middle button would start the browser's autoscroll.
  const onMouseDown = (e) => { if (e.button === 1 && body.contains(e.target)) e.preventDefault(); };

  // ---- the keyboard ---------------------------------------------------------------------------
  // Undo and redo work wherever focus is (but not in a text field); the editing keys only while the
  // timeline has focus, so they never take the page's arrow keys.
  const editingKeys = new Set(["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "+", "=", "-", "[", "]", "Enter", "Escape", "F2", "Delete", "Backspace"]);
  const onKey = (e) => {
    if (e.key === "Escape" && drag) {
      onCancel();
      return;
    }
    const typing = e.target instanceof Element && e.target.closest("input, textarea, select, [contenteditable=true]");
    if (!drag && (e.ctrlKey || e.metaKey) && !e.altKey && !typing) {
      const key = e.key.toLowerCase();
      if (key === "z" || key === "y") {
        e.preventDefault();
        onCommand(key === "y" || e.shiftKey ? "redo" : "undo");
      }
      return;
    }
    if (typing || drag || e.altKey || e.ctrlKey || e.metaKey) return;
    if (!viewport.contains(document.activeElement)) return;
    if (e.key === " ") {
      // Space held: the mouse pans.
      e.preventDefault();
      spaceDown = true;
      viewport.classList.add("tl-grab");
      return;
    }
    if (e.key === "ContextMenu" || (e.key === "F10" && e.shiftKey)) {
      if (!hasMenu()) return;
      e.preventDefault();
      const bar = body.querySelector(".bar.selected");
      const r = (bar ?? viewport).getBoundingClientRect();
      menu(bar?.dataset.id, bar ? r.left + Math.min(16, r.width / 2) : r.left + r.width / 2, bar ? r.bottom : r.top + r.height / 2, true);
      return;
    }
    if (!editingKeys.has(e.key)) return;
    e.preventDefault();
    hideCard();
    onCommand(`key:${e.key}:${e.shiftKey ? "s" : ""}`);
  };
  const onKeyUp = (e) => {
    if (e.key !== " ") return;
    spaceDown = false;
    viewport.classList.remove("tl-grab");
  };
  const onBlur = () => {
    spaceDown = false;
    viewport.classList.remove("tl-grab");
  };

  // ---- Ctrl+wheel and pinch zoom, about the pointer -------------------------------------------
  let wheel = 0, wheelQuiet = 0;
  const onWheel = (e) => {
    if (!(e.ctrlKey || e.metaKey)) return;
    e.preventDefault(); // the page's own zoom
    const now = performance.now();
    if (now < wheelQuiet) return;
    wheel += e.deltaMode === 1 ? e.deltaY * 16 : e.deltaY;
    if (Math.abs(wheel) < 40) return;
    const dir = wheel < 0 ? 1 : -1;
    wheel = 0;
    wheelQuiet = now + 280; // one level per gesture, not one per wheel event
    const x = e.clientX - body.getBoundingClientRect().left;
    onCommand(`zoom:${dir}:${x.toFixed(1)}`);
  };

  // ---- the selected event's lines draw themselves in ------------------------------------------
  const selectedPath = body.querySelector("path.tl-dep.selected");
  let lastD = "";
  const lines = new MutationObserver(() => {
    const d = selectedPath.getAttribute("d") || "";
    if (d && d !== lastD && !still()) drawIn(selectedPath);
    lastD = d;
  });
  if (selectedPath) lines.observe(selectedPath, { attributes: true, attributeFilter: ["d"] });

  const leave = () => { hideCard(); hoverLines(null); };
  body.addEventListener("pointerdown", onDown);
  body.addEventListener("pointermove", onMove);
  body.addEventListener("pointerup", onUp);
  body.addEventListener("pointercancel", onCancel);
  body.addEventListener("pointerleave", leave);
  body.addEventListener("contextmenu", onContext);
  body.addEventListener("mousedown", onMouseDown);
  viewport.addEventListener("wheel", onWheel, { passive: false });
  viewport.addEventListener("blur", onBlur);
  window.addEventListener("keydown", onKey);
  window.addEventListener("keyup", onKeyUp);

  detachers.push(() => {
    viewport.removeEventListener("scroll", send);
    resize.disconnect();
    lines.disconnect();
    body.removeEventListener("pointerdown", onDown);
    body.removeEventListener("pointermove", onMove);
    body.removeEventListener("pointerup", onUp);
    body.removeEventListener("pointercancel", onCancel);
    body.removeEventListener("pointerleave", leave);
    body.removeEventListener("contextmenu", onContext);
    body.removeEventListener("mousedown", onMouseDown);
    viewport.removeEventListener("wheel", onWheel);
    viewport.removeEventListener("blur", onBlur);
    window.removeEventListener("keydown", onKey);
    window.removeEventListener("keyup", onKeyUp);
    clearTimeout(cardTimer);
    clearTimeout(longPress);
    clearTimeout(hoverTimer);
  });
}

export function detach() {
  for (const d of detachers) d();
  detachers = [];
  current = null;
  currentBody = null;
  command = null;
  hoverSent = null;
  overview = null;
  fx = null;
  snapshot = null;
}

// ---- motion -----------------------------------------------------------------------------------------
//
// Everything here is decoration over a timeline that is already right: C# has rendered the result
// before any of it runs, and with reduced motion (the system setting, or TimelineOptions.Animate off)
// none of it does. Bars are moved with transforms and opacity only, which the compositor animates
// without layout; a bar whose width changed also animates its width (only the one that was resized).

const reduced = globalThis.matchMedia?.("(prefers-reduced-motion: reduce)");
const still = () => !!reduced?.matches || !!current?.classList.contains("tl-still");
const GLIDE = "cubic-bezier(.2, .8, .2, 1)";
const SPRING = "cubic-bezier(.34, 1.56, .64, 1)";
const MAX_ANIMATED = 600;

let fx = null; // { layer, card, pill, ghost, origin }
let snapshot = null;
let cardTimer = 0;
let fxTimers = {};

export function fxAttach(layer, origin) {
  const card = document.createElement("div");
  card.className = "tl-card";
  card.setAttribute("role", "tooltip");
  const pill = document.createElement("div");
  pill.className = "tl-pill";
  layer.replaceChildren(card, pill);
  const [y, m, d] = origin.split("-").map(Number);
  fx = { layer, card, pill, ghost: null, origin: Date.UTC(y, m - 1, d), hovered: null };
}

/** Where every bar on screen is, before an edit (body pixels, so a scroll in between does not matter). */
export function flipBefore() {
  snapshot = null;
  if (!currentBody || still()) return;
  const b = currentBody.getBoundingClientRect();
  const v = current.getBoundingClientRect();
  snapshot = new Map();
  for (const el of currentBody.querySelectorAll(".bar")) {
    const r = el.getBoundingClientRect();
    if (r.right < v.left || r.left > v.right || r.bottom < v.top || r.top > v.bottom) continue;
    snapshot.set(el.dataset.id, { x: r.left - b.left, y: r.top - b.top, w: r.width });
  }
}

/**
 * After the edit rendered: each bar on screen glides from where it was to where the engine put it
 * (FLIP: the new layout is already in place; the animation starts it at the old offset). The bar the
 * edit was about lands with a little spring, and shakes if it now overlaps something; after Level the
 * bars move as a wave across the screen; new bars fade in; the dependency lines fade back in once the
 * bars have settled. In a frame callback, so it measures what C# rendered, before it is painted.
 */
export function flipAfter(kind, focus) {
  const before = snapshot;
  snapshot = null;
  if (!before || !currentBody) return;
  const body = currentBody, vpEl = current;
  requestAnimationFrame(() => {
    if (!body.isConnected) return;
    const t0 = performance.now();
    const b = body.getBoundingClientRect();
    const v = vpEl.getBoundingClientRect();
    const span = Math.max(1, v.width);
    let moved = 0, appeared = 0;
    for (const el of body.querySelectorAll(".bar")) {
      const r = el.getBoundingClientRect();
      if (r.right < v.left || r.left > v.right || r.bottom < v.top || r.top > v.bottom) continue;
      const id = el.dataset.id;
      const old = before.get(id);
      if (!old) {
        el.animate([{ opacity: 0, transform: "scale(.9)" }, { opacity: 1, transform: "none" }], { duration: 240, easing: GLIDE, fill: "backwards" });
        appeared++;
        continue;
      }
      const dx = old.x - (r.left - b.left), dy = old.y - (r.top - b.top), dw = old.w - r.width;
      if (Math.abs(dx) < 0.5 && Math.abs(dy) < 0.5 && Math.abs(dw) < 0.5) continue;
      if (++moved > MAX_ANIMATED) break;
      const isFocus = id === String(focus);
      const delay = kind === "level" ? Math.round(Math.min(1, Math.max(0, (r.left - v.left) / span)) * 280) : 0;
      const frames = Math.abs(dw) >= 0.5
        ? [{ transform: `translate(${dx}px, ${dy}px)`, width: `${old.w}px` }, { transform: "none", width: `${r.width}px` }]
        : [{ transform: `translate(${dx}px, ${dy}px)` }, { transform: "none" }];
      el.animate(frames, { duration: isFocus ? 460 : kind === "level" ? 420 : 340, delay, easing: isFocus ? SPRING : GLIDE, fill: "backwards" });
    }
    const deps = body.querySelector(".tl-deps");
    if (deps && moved) {
      deps.animate([{ opacity: 0 }, { opacity: 0, offset: 0.55 }, { opacity: 1 }], { duration: kind === "level" ? 700 : 460, easing: "ease-out" });
    }
    if (focus >= 0) {
      const el = body.querySelector(`.bar[data-id="${focus}"]`);
      // Landed on top of something: a shake, then the corner notch says what.
      if (el?.classList.contains("conflict")) shakeBar(el, 440);
    }
    perf.lastFlip = { kind, moved, appeared, ms: performance.now() - t0 };
  });
}

/** A short-lived class for an effect the stylesheet draws: "zoom" (bars ease in) or "critical" (the rest fades). */
export function fxClass(kind) {
  const vp = current;
  if (!vp || still()) return;
  const name = `tl-fx-${kind}`;
  clearTimeout(fxTimers[name]);
  vp.classList.remove(name);
  void vp.offsetWidth; // restart the animation if it is already running
  vp.classList.add(name);
  fxTimers[name] = setTimeout(() => vp.classList.remove(name), 520);
}

/** A ring pulses out of the event's bar; waits (up to a second) for it to be rendered after a scroll. */
export function pulse(id) {
  const body = currentBody;
  if (!body || still()) return;
  let tries = 0;
  const find = () => {
    const el = body.querySelector(`.bar[data-id="${id}"]`);
    if (!el) {
      if (++tries < 60) requestAnimationFrame(find);
      return;
    }
    el.classList.remove("tl-pulse");
    void el.offsetWidth;
    el.classList.add("tl-pulse");
    el.addEventListener("animationend", () => el.classList.remove("tl-pulse"), { once: true });
  };
  requestAnimationFrame(find);
}

function shakeBar(el, delay = 0) {
  el.animate(
    [{ transform: "none" }, { transform: "translateX(-5px)" }, { transform: "translateX(5px)" }, { transform: "translateX(-3px)" }, { transform: "translateX(2px)" }, { transform: "none" }],
    { duration: 380, delay, easing: "ease-in-out" });
}

/** The bar shakes: an edit of it was refused. */
export function shake(id) {
  const el = currentBody?.querySelector(`.bar[data-id="${id}"]`);
  if (el && !still()) shakeBar(el);
}

/** "left,top,width,height" of a bar in client pixels, or "" when it is not rendered. */
export function barRect(id) {
  const el = currentBody?.querySelector(`.bar[data-id="${id}"]`);
  if (!el) return "";
  const r = el.getBoundingClientRect();
  return `${r.left.toFixed(1)},${r.top.toFixed(1)},${r.width.toFixed(1)},${r.height.toFixed(1)}`;
}

/**
 * A text box over the bar, to rename it in place: Enter sends the new name to C#, Escape (or an
 * unchanged name) closes it, and leaving it keeps what was typed. Waits (up to a second) for the bar
 * to be rendered after a scroll.
 */
export function renameStart(id, name) {
  const body = currentBody, vp = current;
  if (!body || !fx) return;
  fx.layer.querySelector(".tl-rename")?.remove();
  let tries = 0;
  const open = () => {
    const bar = body.querySelector(`.bar[data-id="${id}"]`);
    if (!bar) {
      if (++tries < 60) requestAnimationFrame(open);
      return;
    }
    const row = bar.parentElement;
    const input = document.createElement("input");
    input.type = "text";
    input.className = "tl-rename";
    input.value = name;
    input.setAttribute("aria-label", "New name");
    input.style.left = `${bar.offsetLeft}px`;
    input.style.top = `${(row?.offsetTop ?? 0) + bar.offsetTop}px`;
    input.style.width = `${Math.max(bar.offsetWidth, 180)}px`;
    let done = false;
    const close = (keep) => {
      if (done) return;
      done = true;
      const value = input.value;
      input.remove();
      vp?.focus({ preventScroll: true });
      if (keep && value.trim() && value !== name) command?.(`rename:${id}:${value}`);
    };
    input.addEventListener("keydown", (e) => {
      e.stopPropagation();
      if (e.key === "Enter") { e.preventDefault(); close(true); }
      else if (e.key === "Escape") { e.preventDefault(); close(false); }
    });
    input.addEventListener("blur", () => close(true));
    input.addEventListener("pointerdown", (e) => e.stopPropagation());
    fx.layer.append(input);
    input.focus({ preventScroll: true });
    input.select();
  };
  requestAnimationFrame(open);
}

export function scrollTo(left, top, smooth) {
  current?.scrollTo({ left, top, behavior: smooth && !still() ? "smooth" : "instant" });
}

/** Strokes a path from its start, as if drawn: the selected event's dependency lines. */
function drawIn(path) {
  let length = 0;
  try { length = path.getTotalLength(); } catch { return; }
  if (!length) return;
  path.animate(
    [{ strokeDasharray: `${length}`, strokeDashoffset: `${length}` }, { strokeDasharray: `${length}`, strokeDashoffset: "0" }],
    { duration: Math.min(800, 280 + length / 3), easing: "ease-out" });
}

// ---- the hover card ---------------------------------------------------------------------------------

/** In Focus mode C# draws the hovered event's chain: tell it which event that is, once the pointer rests a moment. */
function hoverLines(bar) {
  clearTimeout(hoverTimer);
  const id = bar?.dataset.id ?? null;
  if (id === hoverSent || !command) return;
  if (currentBody?.dataset.deps !== "focus" && hoverSent === null) return;
  hoverTimer = setTimeout(() => {
    hoverSent = id;
    command?.(`hover:${id ?? -1}`);
  }, id ? 60 : 160);
}

function hover(e) {
  if (!fx) return;
  const bar = e.target.closest?.(".bar");
  if (bar === fx.hovered) return;
  fx.hovered = bar;
  hoverLines(bar);
  clearTimeout(cardTimer);
  if (!bar) {
    hideCard();
    return;
  }
  // At once if a card is already open (moving along a row), after a short rest otherwise.
  const open = fx.card.classList.contains("open");
  cardTimer = setTimeout(() => showCard(bar), open ? 0 : 380);
}

function showCard(bar) {
  if (!fx || !bar.isConnected || !bar.dataset.tip) return;
  const card = fx.card;
  const [name, ...lines] = bar.dataset.tip.split("\n");
  const title = document.createElement("strong");
  title.textContent = name;
  const parts = [title];
  for (const line of lines) {
    const span = document.createElement("span");
    if (line.startsWith("!")) { span.className = "warn"; span.textContent = line.slice(1); }
    else if (line.startsWith("*")) { span.className = "crit"; span.textContent = line.slice(1); }
    else span.textContent = line;
    parts.push(span);
  }
  card.replaceChildren(...parts);
  // Below the bar, or above it if there is no room; kept inside the window.
  const r = bar.getBoundingClientRect();
  const w = card.offsetWidth, h = card.offsetHeight;
  const below = r.bottom + 8 + h <= innerHeight;
  card.style.left = `${Math.round(Math.max(8, Math.min(r.left, innerWidth - w - 8)))}px`;
  card.style.top = `${Math.round(below ? r.bottom + 8 : Math.max(8, r.top - h - 8))}px`;
  card.dataset.side = below ? "below" : "above";
  card.classList.add("open");
}

function hideCard() {
  clearTimeout(cardTimer);
  if (!fx) return;
  fx.hovered = null;
  fx.card.classList.remove("open");
}

// ---- while dragging ---------------------------------------------------------------------------------

/** A dashed outline left where the bar started, so a drag can be judged against it. */
function ghost(d) {
  if (!fx) return;
  const g = document.createElement("div");
  g.className = "tl-ghost";
  const row = d.bar.parentElement;
  g.style.left = `${d.left}px`;
  g.style.top = `${(row?.offsetTop ?? 0) + (parseFloat(d.bar.style.top) || 0)}px`;
  g.style.width = `${d.width}px`;
  fx.layer.append(g);
  fx.ghost = g;
}

/** A new event being drawn by dragging across empty space: its outline, and its times beside the pointer. */
function newBar(d, x1, e) {
  if (!fx) return;
  if (!d.ghost) {
    d.ghost = document.createElement("div");
    d.ghost.className = "tl-new";
    const top = (d.row?.offsetTop ?? 0) + Number(currentBody.dataset.barTop || 6);
    d.ghost.style.top = `${top}px`;
    fx.layer.append(d.ghost);
    fx.ghost = d.ghost;
  }
  const left = Math.min(d.x0, x1), width = Math.abs(x1 - d.x0);
  d.ghost.style.left = `${left}px`;
  d.ghost.style.width = `${Math.max(2, width)}px`;
  const pph = Number(currentBody.dataset.pxPerHour);
  const at = (x) => timeFormat.format(new Date(fx.origin + (x / pph) * 3600e3)).replace(",", "");
  fx.pill.textContent = `New event · ${at(left)} – ${at(left + width).replace(/^\w+ \d+ \w+ /, "")}`;
  fx.pill.style.left = `${Math.round(Math.min(e.clientX + 14, innerWidth - fx.pill.offsetWidth - 8))}px`;
  fx.pill.style.top = `${Math.round(e.clientY + 18)}px`;
  fx.pill.classList.add("open");
}

/** The resource under the pointer: its name in the time pill, its row picked out. */
function dropTarget(d, clientY) {
  const v = current.getBoundingClientRect();
  const label = document.elementsFromPoint(v.left + 12, clientY).find((el) => el.classList?.contains("tl-row-label"));
  if (label === d.target) return;
  d.target?.classList.remove("drop-target");
  d.target = label ?? null;
  label?.classList.add("drop-target");
}

const timeFormat = new Intl.DateTimeFormat("en-GB", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", timeZone: "UTC" });

/** Beside the pointer: when the bar would start (or end, resizing), and where. */
function dragTime(d, e) {
  if (!fx) return;
  const pph = Number(currentBody.dataset.pxPerHour);
  const x = d.mode === "resize" ? d.left + Math.max(4, d.width + d.dx) : d.left + d.dx;
  const when = timeFormat.format(new Date(fx.origin + (x / pph) * 3600e3)).replace(",", "");
  const where = d.mode === "move" ? d.target?.querySelector(".tl-row-name")?.textContent : null;
  fx.pill.textContent = d.mode === "move" ? `Not before ${when}${where ? " · " + where : ""}` : d.mode === "start" ? `Starts ${when}, same end` : `Ends ${when}`;
  fx.pill.style.left = `${Math.round(Math.min(e.clientX + 14, innerWidth - fx.pill.offsetWidth - 8))}px`;
  fx.pill.style.top = `${Math.round(e.clientY + 18)}px`;
  fx.pill.classList.add("open");
}

function endDragFx(d) {
  d.target?.classList.remove("drop-target");
  if (!fx) return;
  fx.pill.classList.remove("open");
  fx.ghost?.remove();
  fx.ghost = null;
  d.ghost?.remove();
}

// ---- the Weeks-zoom canvas -----------------------------------------------------------------------
//
// Zoomed out, a thousand bars are too small to drag or read, and as elements they cost frames while
// scrolling. C# hands over one flat array per change of the rendered window (x, y, width, flags, id per
// bar, in body pixels); this keeps one canvas over the visible part of the body and redraws it on each
// scroll, which for a thousand rectangles is well under a millisecond.

let overview = null;
let currentBody = null;
const FLAG_CONFLICT = 8, FLAG_DIM = 16, FLAG_CRITICAL = 32, FLAG_SELECTED = 64;

/** The --tl-* colours as resolved on the timeline (they may come from a page theme, light or dark). */
function overviewColours(host) {
  const css = getComputedStyle(host);
  const colour = (name) => css.getPropertyValue(name).trim();
  return {
    steps: [0, 1, 2, 3, 4, 5, 6, 7].map((i) => colour(`--tl-step-${i}`)),
    conflict: colour("--tl-conflict"),
    critical: colour("--tl-critical"),
    text: colour("--tl-ring") || colour("--tl-text"),
  };
}

export function overviewAttach(host, labelWidth, headerHeight) {
  const canvas = document.createElement("canvas");
  host.replaceChildren(canvas);
  overview = {
    host,
    canvas,
    ctx: canvas.getContext("2d"),
    labelWidth,
    headerHeight,
    rects: overview?.rects ?? [],
    ...overviewColours(host),
  };
  drawOverview();
}

export function overviewSet(rects) {
  if (!overview) {
    overview = { rects }; // attach will pick these up
    return;
  }
  overview.rects = rects;
  // Once per change of the window (not per frame): the page may have switched theme since.
  if (rects.length && overview.host) Object.assign(overview, overviewColours(overview.host));
  drawOverview();
}

function drawOverview() {
  const o = overview;
  const vp = current;
  if (!o?.ctx || !vp) return;
  if (!o.rects.length) {
    o.host.style.display = "none";
    return;
  }
  const t0 = performance.now();
  const left = vp.scrollLeft, top = vp.scrollTop;
  const w = Math.max(0, vp.clientWidth - o.labelWidth);
  const h = Math.max(0, vp.clientHeight - o.headerHeight);
  const dpr = devicePixelRatio || 1;
  o.host.style.display = "block";
  // The body scrolls with the content; moving the host by the scroll offset keeps it over what is visible.
  o.host.style.transform = `translate(${left}px, ${top}px)`;
  o.host.style.width = `${w}px`;
  o.host.style.height = `${h}px`;
  if (o.canvas.width !== Math.round(w * dpr) || o.canvas.height !== Math.round(h * dpr)) {
    o.canvas.width = Math.round(w * dpr);
    o.canvas.height = Math.round(h * dpr);
    o.canvas.style.width = `${w}px`;
    o.canvas.style.height = `${h}px`;
  }
  const ctx = o.ctx;
  ctx.setTransform(1, 0, 0, 1, 0, 0);
  ctx.clearRect(0, 0, o.canvas.width, o.canvas.height);
  ctx.setTransform(dpr, 0, 0, dpr, -left * dpr, -top * dpr);
  const r = o.rects;
  const bh = Number(currentBody?.dataset.barHeight) || 24;
  let drawn = 0;
  for (let i = 0; i < r.length; i += 5) {
    const x = r[i], y = r[i + 1], bw = r[i + 2], flags = r[i + 3];
    if (x > left + w || x + bw < left || y > top + h || y + bh < top) continue;
    drawn++;
    ctx.globalAlpha = flags & FLAG_DIM ? 0.28 : 1;
    ctx.fillStyle = o.steps[flags & 7];
    ctx.fillRect(x, y, bw, bh);
    if (flags & FLAG_CONFLICT && bw >= 4) {
      // A small notch at the top-right corner, as on the bars.
      ctx.fillStyle = o.conflict;
      const n = Math.min(6, bw);
      ctx.beginPath();
      ctx.moveTo(x + bw - n, y);
      ctx.lineTo(x + bw, y);
      ctx.lineTo(x + bw, y + n);
      ctx.fill();
    }
    ctx.globalAlpha = 1;
    if (flags & (FLAG_CRITICAL | FLAG_SELECTED)) {
      ctx.lineWidth = 2;
      ctx.strokeStyle = flags & FLAG_SELECTED ? o.text : o.critical;
      ctx.strokeRect(x - 1, y - 1, bw + 2, bh + 2);
    }
  }
  perf.overviewBars = drawn;
  perf.overviewDrawMs = performance.now() - t0;
}

/** The id of the bar under a pointer event on the canvas, topmost (last drawn) first; null if none. */
function overviewHit(e) {
  const b = currentBody.getBoundingClientRect();
  const x = e.clientX - b.left, y = e.clientY - b.top;
  const r = overview.rects;
  for (let i = r.length - 5; i >= 0; i -= 5) {
    if (x >= r[i] && x <= r[i] + Math.max(r[i + 2], 4) && y >= r[i + 1] && y <= r[i + 1] + (Number(currentBody.dataset.barHeight) || 24)) return r[i + 4];
  }
  return null;
}

/** After a zoom: keep the same moment in the middle of the screen. */
export function scrollToLeft(left) {
  if (current) current.scrollLeft = left;
}
