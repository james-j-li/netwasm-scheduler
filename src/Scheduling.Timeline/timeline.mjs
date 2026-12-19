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
//   - the keyboard (arrows edit the selected event while the timeline has focus), Ctrl+wheel and pinch
//     zoom, double-clicks, the context menu (right-click, long press, the Menu key), the hovered event,
//     selecting several (Ctrl/Shift+click, a Shift+drag box) and copy and paste, handed to C# as
//     commands; the text box that renames a bar in place;
//   - the link handle (one element, moved to the bar under the pointer) and the line drawn from it, and
//     the progress grip: per frame here, C# hears once on release;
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
let pointerAt = null; // the last pointer position over the body (body pixels), for paste
let linkInfo = null; // while a link is drawn: { loop: Set, linked: Set } from C#
let zoomByHook = null; // attach's zoomBy(factor, clientX), for the minimap's keys
// 0.7.0: the host callbacks. hookFlags: which are set (the viewport's data-hooks: c click, d double-click, h hover, t date
// click, r report ranges, v range veto, g drag and resize lifecycle, m drag moves, w visible range, s selection); hookAnswer: C#'s last
// answer (hookSay); kept: the range drawn in Report mode, kept until it is cleared.
let hookFlags = "";
let hookAnswer = "";
let kept = null;
let lastClient = { x: 0, y: 0 };
const keysOf = (e) => (e.shiftKey ? 1 : 0) | (e.ctrlKey || e.metaKey ? 2 : 0) | (e.altKey ? 4 : 0);
const coarse = globalThis.matchMedia?.("(pointer: coarse)");
// The last pointer was a finger or a pen (0.6.1): the selected bar gets its touch handles and its card. Decided per
// pointer event, so a laptop with a touchscreen works with either.
let touchUI = false;
let reshowTimer = 0;
/** A short haptic tick where the device has one (only after the page has had a tap: browsers refuse it before). */
const buzz = () => { try { if (navigator.userActivation?.hasBeenActive) navigator.vibrate?.(12); } catch { /* none */ } };

export function search() {
  if (!hasPage) return ""; // no page (prerender, server render)
  return location.search;
}

export function mark(name) {
  if (!hasPage) return; // no page (prerender, server render)
  performance.mark(name);
}

/** C# publishes its own timings and counts here (JSON), for the benchmark and the console. */
export function report(json) {
  if (!hasPage) return; // no page (prerender, server render)
  Object.assign(perf, JSON.parse(json));
}

// 0.7.0 part 2: several timelines on one page. One is attached at a time (its listeners on, the module's state its own); the
// others keep what attach was given and their own card, overview, minimap and strips, and the one a pointer, a finger or the
// focus comes to is attached again (before its own handlers run: the switch listens on the document, in capture).
// ---- 0.7.0 part 3: right to left --------------------------------------------------------------------------------
// A right-to-left timeline (TimelineLocale.Direction = Rtl) is the same timeline drawn mirrored: its viewport has
// "rtl" in its data-loc and CSS turns it with scaleX(-1) (its text turned back). The scroll box, the rows and the bars keep their
// left-to-right places, so C# and this file work as they always have: while this file's own handlers, frames and timers
// run, a pointer's clientX inside a mirrored viewport and the boxes of what is inside it are mirrored back (about the
// viewport's middle). Code outside (a host, a test) still sees the page as drawn. Without a mirrored viewport nothing is
// wrapped and nothing is allocated.
// no page (a publish-time prerender in Node, a server render): the module still loads, and attaching does nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof globalThis.Element === "function";
/** whether there is a page (false in a publish-time prerender or a server render). */
export function pageAvailable() { return hasPage; }
const nativeRect = hasPage ? Element.prototype.getBoundingClientRect : function () { return this.getBoundingClientRect(); };
let rtlCount = 0; // mirrored viewports on the page
let mirrorDepth = 0; // > 0 while this file's code runs
const RTL = '.tl-viewport[data-loc*="|rtl|"]';
// 0.7.0 part 3: Left and Right as the timeline means them (earlier and later, fold and unfold): swapped right to left.
function sideKey(el, key) {
  return (key === "ArrowLeft" || key === "ArrowRight") && rtlOf(el) ? (key === "ArrowLeft" ? "ArrowRight" : "ArrowLeft") : key;
}
function rtlOf(el) {
  return rtlCount && el?.closest ? el.closest(RTL) : null;
}
function mirrorEvent(e) {
  if (!e || e.__tlMirrored || e.clientX === undefined) return;
  const v = rtlOf(e.target);
  if (!v) return;
  const r = nativeRect.call(v);
  const x = e.clientX;
  Object.defineProperty(e, "clientX", { value: r.left + r.right - x, configurable: true });
  Object.defineProperty(e, "visualX", { value: x, configurable: true });
  Object.defineProperty(e, "__tlMirrored", { value: true });
}
const wrappedFns = new WeakMap();
function W(fn) {
  let w = wrappedFns.get(fn);
  if (!w) {
    w = function (e) {
      if (!rtlCount) return fn.call(this, e);
      mirrorDepth++;
      try {
        mirrorEvent(e);
        return fn.call(this, e);
      } finally {
        mirrorDepth--;
      }
    };
    wrappedFns.set(fn, w);
  }
  return w;
}
function mirroredCall(fn) {
  return (...a) => {
    mirrorDepth++;
    try { return fn(...a); } finally { mirrorDepth--; }
  };
}
// This file's frames and timers run mirrored too (shadowing the page's own, in this module only).
const requestAnimationFrame = (fn) => globalThis.requestAnimationFrame(rtlCount ? mirroredCall(fn) : fn);
const setTimeout = (fn, ms) => globalThis.setTimeout(rtlCount ? mirroredCall(fn) : fn, ms);
// The page's getBoundingClientRect, patched while a mirrored viewport is on the page (null when not patched).
let rtlPatch = null;
function rtlWatch(viewport) {
  rtlSet(viewport, locOf(viewport)[2] === "rtl");
}
// 0.9.2: counts the mirrored viewports; the patch goes on with the first and comes off with the last (on detach too), unless
// someone patched getBoundingClientRect again on top of it.
function rtlSet(viewport, on) {
  if (on === !!viewport.__tlRtl) return;
  viewport.__tlRtl = on;
  rtlCount = Math.max(0, rtlCount + (on ? 1 : -1));
  if (on && !rtlPatch) {
    rtlPatch = function () {
      const r = nativeRect.call(this);
      if (!mirrorDepth || !rtlCount) return r;
      const v = this.closest?.(RTL);
      if (!v || v === this) return r;
      const vr = nativeRect.call(v);
      return new DOMRect(vr.left + vr.right - r.right, r.top, r.width, r.height);
    };
    Element.prototype.getBoundingClientRect = rtlPatch;
  } else if (!on && rtlCount === 0 && rtlPatch) {
    if (Element.prototype.getBoundingClientRect === rtlPatch) Element.prototype.getBoundingClientRect = nativeRect;
    rtlPatch = null;
  }
}
/** A fixed card or pill inside a viewport: its left at visual x (inside a mirrored viewport, it is placed so it shows there). */
function placeLeft(el, x) {
  if (!rtlOf(el)) { el.style.left = `${Math.round(x)}px`; return; }
  el.style.left = "0px";
  const v0 = nativeRect.call(el).left;
  el.style.left = `${Math.round(v0 - x)}px`;
}
/** The visual (as drawn) box of an element, inside a mirrored viewport or not. */
const visualRect = (el) => nativeRect.call(el);

const timelines = new Map(); // viewport -> { args, fx, overview, mini, aux, lastTop, unwatch, later }
let switching = false;

export function attach(viewport, body, onScroll, onDrop, onSelect, onCommand) {
  if (!hasPage) return; // no page (prerender, server render)
  keepState();
  timelines.get(viewport)?.unwatch?.();
  opened(viewport, body);
  const t = { args: [viewport, body, onScroll, onDrop, onSelect, onCommand], fx: null, overview: null, mini: null, aux: null, lastTop: viewport.scrollTop, unwatch: null };
  timelines.set(viewport, t);
  attachCore(viewport, body, onScroll, onDrop, onSelect, onCommand);
  watch(t);
  if (timelines.size > 1 && !switching) {
    switching = true;
    for (const type of ["pointerdown", "pointerover", "touchstart", "focusin", "wheel"]) {
      document.addEventListener(type, (e) => {
        if (type === "pointerover" && e.buttons) return; // never in the middle of a drag
        activate(e.target?.closest?.(".tl-viewport"));
      }, { capture: true, passive: true });
    }
  }
}

// 0.10.0: a first render opened on a time (TimelineViewport.Start, Today) draws its header and body offset by a transform the
// stylesheet works out from the box's width. That offset becomes the scroll position here, before anything is reported or
// painted: the same picture, now scrolled, with no smooth scroll and no frame in between. C# takes the offset off when it
// hears the scroll (this attribute is gone already, so it changes nothing on the page).
function opened(viewport, body) {
  if (!viewport.hasAttribute("data-opening")) return;
  const m = getComputedStyle(body).transform;
  const left = m && m !== "none" ? -new DOMMatrixReadOnly(m).m41 : 0;
  viewport.removeAttribute("data-opening");
  viewport.scrollLeft = left;
}

// Scheduling.Sources attaches the timeline it is about to change (a drop, a transfer), so what C# then calls lands there.
globalThis.__tlActivate = (key) => activate(document.querySelector(`.tl-viewport[data-tl="${key}"]`));

function keepState() {
  const t = current && timelines.get(current);
  if (t) Object.assign(t, { fx, overview, mini, aux });
}

function activate(viewport) {
  const t = viewport && viewport !== current && timelines.get(viewport);
  if (!t || !viewport.isConnected) return;
  // The one left behind keeps no handles or card open (its C# may change it while another is attached).
  for (const h of current?.querySelectorAll(".tl-link-handle.open, .tl-touch-grip.open, .tl-card.open") ?? []) h.classList.remove("open");
  keepState();
  attachCore(...t.args);
  ({ fx, overview, mini, aux } = t);
  caughtUp(t);
}

// 0.9.2: a timeline's own entry by its data-tl key (C# names the timeline a call is for).
function entryOf(key) {
  for (const [v, t] of timelines) if (v.dataset.tl === String(key)) return [v, t];
  return null;
}

// 0.9.3: what a call from C# for the timeline with data-tl key works on: the module's state when that timeline is the
// attached one, else its own entry (kept there, drawn now where it can be, the rest when it is attached again). Null
// when no such timeline is attached (it went, or there is no page).
function stateOf(key) {
  const e = entryOf(key);
  if (!e) return null;
  const [v, t] = e;
  return v === current
    ? { v, t, body: currentBody, active: true, fx, mini, aux, command }
    : { v, t, body: t.args[1], active: false, fx: t.fx, mini: t.mini, aux: t.aux, command: t.args[5] };
}

// 0.9.2: what was asked of a timeline while another was attached: its overview drawn with what came meanwhile, its
// minimap placed, and the work it queued after a paint (minimap, aux, catchup) run now that its commands land on it.
function caughtUp(t) {
  drawOverview();
  minimapPlace();
  drawAux();
  const later = t.later;
  t.later = null;
  if (later) for (const cmd of later) command?.(cmd);
}

// 0.9.3: every timeline reports its own scroll and size, attached or not, from attach to detach(key). With one listener
// set per timeline (not per attach), a timeline that is not the attached one still hears a scroll made from code (GoTo,
// ScrollTo, CentreOn, a sync) and a resize (a phone turned), so its C# window follows instead of going blank until a
// pointer touches it; and the attached one is not reported twice. Only what draws through the module's state (the
// card, the touch card's timer, the visible range's timer, the perf counters) stays with the attached one; its
// canvases are drawn from its own entry.
function watch(t) {
  const [viewport, body, onScroll, , , onCommand] = t.args;
  // The window's size goes with each report (for the compact grid and popup points); read on resize only.
  let win = `${innerWidth},${innerHeight}`;
  const send = () => {
    // 0.7.0: kept inside the valid range (C# gives its ends in body pixels at this scale); the clamp scrolls again.
    const valid = body.dataset.valid;
    if (valid) {
      const [a, b] = validOf(valid);
      const grid = parseFloat(viewport.style.getPropertyValue("--tl-grid-width")) || 0;
      const lo = Math.max(0, a), hi = Math.max(lo, b - (viewport.clientWidth - grid));
      const left = viewport.scrollLeft;
      if (left < lo - 1 || left > hi + 1) {
        viewport.scrollLeft = Math.min(Math.max(left, lo), hi);
        return;
      }
    }
    t.lastTop = viewport.scrollTop;
    if (viewport === current) {
      perf.scrolls++;
      drawOverview();
      minimapPlace();
      drawAux();
      hideCard();
      // Touch: the selected bar's card comes back once the scroll rests.
      if (touchUI) { clearTimeout(reshowTimer); reshowTimer = setTimeout(placeHandle, 200); }
    } else {
      drawOverview(t.overview, viewport, body);
      minimapPlace(t.mini, viewport, body, onCommand);
      drawAux(t.aux, viewport);
    }
    onScroll(`${viewport.scrollLeft},${viewport.scrollTop},${viewport.clientWidth},${viewport.clientHeight},${win}`);
    if (viewport === current) settleView?.();
    else t.settle?.();
  };
  // OnVisibleRangeChanged of a timeline that is not attached: once its scroll (from code) has rested, as attachCore's.
  t.settle = (viewport.dataset.hooks ?? "").includes("w") ? () => { clearTimeout(t.vrTimer); t.vrTimer = setTimeout(() => timelines.get(viewport) === t && onCommand("h:vr"), 120); } : null;
  viewport.addEventListener("scroll", send, { passive: true });
  const resized = () => { win = `${innerWidth},${innerHeight}`; send(); };
  window.addEventListener("resize", resized);
  const resize = new ResizeObserver(send);
  resize.observe(viewport);
  // How many timelines report now (bench/demos.mjs checks that a detach leaves none behind).
  perf.watched = (perf.watched ?? 0) + 1;
  t.unwatch = () => {
    viewport.removeEventListener("scroll", send);
    window.removeEventListener("resize", resized);
    resize.disconnect();
    clearTimeout(t.vrTimer);
    t.unwatch = null;
    perf.watched--;
  };
  send();
}

function attachCore(viewport, body, onScroll, onDrop, onSelect, onCommand) {
  detachCore();
  current = viewport;
  currentBody = body;
  command = onCommand;
  // 0.7.0 part 3: right to left, now and whenever SetLocale changes it.
  rtlWatch(viewport);
  if (!viewport.__tlDirWatch) {
    viewport.__tlDirWatch = new MutationObserver(() => { rtlWatch(viewport); relabel(viewport); });
    viewport.__tlDirWatch.observe(viewport, { attributes: true, attributeFilter: ["data-loc"] });
  }
  hookFlags = viewport.dataset.hooks ?? "";
  const has = (f) => hookFlags.includes(f);
  // A bar's place for the callbacks: "id[@row]:body x:body y:client x:client y".
  const where = (bar, e) => {
    const b = body.getBoundingClientRect();
    return `${bar.dataset.row ? `${bar.dataset.id}@${bar.dataset.row}` : bar.dataset.id}:${(e.clientX - b.left).toFixed(1)}:${(e.clientY - b.top).toFixed(1)}:${e.clientX.toFixed(1)}:${e.clientY.toFixed(1)}`;
  };

  // ---- scrolling ------------------------------------------------------------------------------
  // 0.9.3: the scroll and resize reports are the timeline's own for its whole life (watch, above), not the attached one's.
  // OnSelectionChanged and OnVisibleRangeChanged say whether a finger did it: the last input, told when it changes.
  let inputTouch = false;
  const inputIs = (touch) => { if (touch !== inputTouch) { inputTouch = touch; command === onCommand && onCommand(touch ? "h:in:1" : "h:in:0"); } };
  const inputDown = (e) => inputIs(e.pointerType !== "mouse");
  const inputKey = () => inputIs(false);
  if (has("s") || has("w")) {
    viewport.addEventListener("pointerdown", W(inputDown), true);
    viewport.addEventListener("wheel", W(inputKey), { capture: true, passive: true });
    viewport.addEventListener("keydown", W(inputKey), true);
    detachers.push(() => {
      viewport.removeEventListener("pointerdown", W(inputDown), true);
      viewport.removeEventListener("wheel", W(inputKey), { capture: true, passive: true });
      viewport.removeEventListener("keydown", W(inputKey), true);
    });
  }
  // OnVisibleRangeChanged: once the scroll or zoom has rested 120 ms (and once after the first frame).
  let viewTimer = 0;
  settleView = has("w") ? () => { clearTimeout(viewTimer); viewTimer = setTimeout(() => command === onCommand && onCommand("h:vr"), 120); } : null;
  if (settleView) requestAnimationFrame(() => command === onCommand && onCommand("h:vr"));
  // OnDragMove / OnResizeMove: at most one a frame, the latest offset.
  let moveFrame = 0;
  const sendMove = () => {
    if (moveFrame) return;
    moveFrame = requestAnimationFrame(() => {
      moveFrame = 0;
      if (drag?.hooked) onCommand(`h:dm:${drag.dx}:${drag.dy}`);
    });
  };
  // A finger first (a phone or tablet): the opening hint in touch words.
  if (matchMedia("(pointer: coarse)").matches) onCommand("coarse");

  // ---- pointer gestures -----------------------------------------------------------------------
  // On a bar: drag it (move; several selected bars move together), or its edges (resize the end, move
  // the start), or its progress grip; Ctrl+click adds it to the selection, Shift+click selects along its
  // resource. On the link handle: draw a dependency to another bar. On empty space: drag out a new event,
  // Alt+click for a milestone, Shift+drag for a selection box, click to select a dependency line; with the
  // middle button, with Space held, or with a finger: pan; two fingers: pinch to zoom. A long press
  // (touch) or a right-click asks the host for its menu, when it has one.
  let drag = null;
  let spaceDown = false;
  // When the last menu was opened by a long press or the Menu key. Not 0: performance.now() counts from
  // the page's load, so a 0 here swallowed every right-click in the first 700 ms after navigation (a
  // Release build shows its bars well inside that).
  let lastMenu = -Infinity;
  let lastClick = { id: null, at: 0 };
  let lastEmpty = { at: 0, x: 0, y: 0 };
  const touches = new Map(); // touch pointers down, for a pinch
  let pinch = null;

  const pxPerHour = () => Number(body.dataset.pxPerHour);
  // 0.7.0: with visible hours folded (6 px an hour and closer) an hour is wider: 24 over the hours that show.
  const snapStep = () => {
    const pph = pxPerHour(), fold = body.dataset.fold;
    const stretch = fold && pph >= 6 ? 24 / (foldOf(fold)[3] - foldOf(fold)[2]) : 1;
    return (pph * stretch * Number(body.dataset.snapMinutes)) / 60;
  };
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
  // Fingers get wider edges: 12 px inside each end of a bar instead of 8 (the right) and 6 (the left).
  const edgeZone = () => (coarse?.matches ? 12 : 8);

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

  // A click on empty space: C# selects a dependency line near it, or lets go of everything. Two clicks
  // in quick succession at one place are a double-click (which asks the host about the line).
  const clickEmpty = (e, finger = false) => {
    const p = bodyPoint(e);
    const now = performance.now();
    // A finger lands less exactly: 24 px apart still counts as the same place.
    const near = finger ? 24 : 6;
    const twice = now - lastEmpty.at < 450 && Math.abs(p.x - lastEmpty.x) < near && Math.abs(p.y - lastEmpty.y) < near;
    lastEmpty = twice ? { at: 0, x: 0, y: 0 } : { at: now, x: p.x, y: p.y };
    onCommand(`click:${p.x.toFixed(1)}:${p.y.toFixed(1)}:${e.clientX.toFixed(1)}:${e.clientY.toFixed(1)}:${twice ? 2 : 1}${finger ? "t" : ""}:${keysOf(e)}`);
    refreshHandle();
  };

  const touchPoint = () => {
    const [a, b] = [...touches.values()];
    return { d: Math.hypot(a.x - b.x, a.y - b.y), x: (a.x + b.x) / 2 };
  };

  const onDown = (e) => {
    if (e.pointerType === "touch") {
      touches.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (touches.size === 2) {
        // A second finger: whatever the first started becomes a pinch.
        clearTimeout(longPress);
        if (drag) onCancel();
        const t = touchPoint();
        pinch = { d0: t.d };
        return;
      }
      if (touches.size > 2) return;
    }
    if (e.button !== 0 && e.button !== 1) return;
    if (e.target.closest?.(".tl-rename")) return;
    if (kept) dropKept(true);
    const wasTouch = touchUI;
    touchUI = e.pointerType !== "mouse";
    if (wasTouch !== touchUI) refreshHandle();
    if (!touchUI) hideCard();
    // Keys go to the timeline once it has been clicked (arrows move the selected event).
    if (document.activeElement !== viewport) viewport.focus({ preventScroll: true, focusVisible: false });
    if (e.button === 1 || (spaceDown && e.pointerType === "mouse")) {
      e.preventDefault();
      startPan(e);
      return;
    }
    if (touchUI) {
      touchDown(e);
      return;
    }
    if (overview && overview.rects.length && overview.host.contains(e.target)) {
      const id = overviewHit(e);
      onSelect(String(id ?? -1));
      return;
    }
    if (e.target.closest?.(".tl-link-handle") && fx?.handle.dataset.id) {
      startLink(e);
      return;
    }
    const grip = e.target.closest?.(".bar-grip");
    if (grip && !readOnly() && body.contains(grip)) {
      startProgress(e, grip.closest(".bar"), grip);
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
      // a drag draws a new event (a click selects a line there, or lets go of the selection).
      if (touch || readOnly() || pxPerHour() < 6) {
        startPan(e);
        drag.click = true;
        return;
      }
      const p = bodyPoint(e);
      e.preventDefault();
      if (e.altKey) {
        onCommand(`milestone:${snap(p.x).toFixed(1)}:${p.y.toFixed(1)}`);
        refreshHandle();
        return;
      }
      if (e.shiftKey) {
        drag = { mode: "band", x0: p.x, y0: p.y, add: e.ctrlKey || e.metaKey, x: e.clientX, y: e.clientY, pointer: e.pointerId, moved: false };
        body.setPointerCapture(e.pointerId);
        return;
      }
      const row = e.target.closest(".tl-row");
      drag = { mode: "create", x0: snap(p.x), y: p.y, row, x: e.clientX, cy: e.clientY, pointer: e.pointerId, moved: false };
      body.setPointerCapture(e.pointerId);
      return;
    }
    const split = bar.classList.contains("split") && !readOnly();
    if (e.ctrlKey || e.metaKey || (e.shiftKey && !split)) {
      e.preventDefault();
      onSelect(`${bar.dataset.id}:${e.shiftKey ? "s" : "c"}`);
      refreshHandle();
      return;
    }
    if (readOnly()) {
      onSelect(bar.dataset.id);
      refreshHandle();
      if (touch) startPan(e);
      return;
    }
    drag = barDrag(e, bar, split);
    bar.setPointerCapture(e.pointerId);
    e.preventDefault();
  };

  // A drag of a bar (its body, an edge, a part of a split event), from the pointer that went down on it. `forced`: the
  // touch handles say which edge.
  const barDrag = (e, bar, split, forced = null) => {
    const rect = bar.getBoundingClientRect();
    const milestone = bar.classList.contains("milestone");
    const zone = edgeZone();
    const edge = milestone ? 0 : rect.width >= 20 + zone ? zone - 2 : 0;
    let mode = forced ?? (milestone ? "move" : e.clientX > rect.right - zone ? "resize" : e.clientX < rect.left + edge ? "start" : "move");
    // 0.7.0: a locked edge has no handle: the press there takes the bar's body.
    const locks = bar.classList;
    if ((mode === "resize" && locks.contains("lock-e")) || (mode === "start" && locks.contains("lock-s"))) mode = "move";
    // A split event: a part after the first moves on its own (the pause before it changes); Shift moves the whole.
    const seg = split && mode === "move" && !e.shiftKey ? e.target.closest?.(".tl-seg") : null;
    if (seg && seg.dataset.seg !== "0") mode = "seg";
    // A selected bar among several: the others on screen move with it.
    let others = [];
    if (mode === "move" && bar.classList.contains("selected")) {
      const v = viewport.getBoundingClientRect();
      others = [...body.querySelectorAll(".bar.selected")].filter((b) => {
        if (b === bar) return false;
        const r = b.getBoundingClientRect();
        return r.right > v.left && r.left < v.right && r.bottom > v.top && r.top < v.bottom;
      });
    }
    // An event on several rows: its other bars go along in time while one is dragged.
    const siblings = bar.classList.contains("multi") && (mode === "move" || mode === "resize" || mode === "start")
      ? [...body.querySelectorAll(`.bar[data-id="${bar.dataset.id}"]`)].filter((b) => b !== bar)
      : [];
    return {
      bar,
      id: bar.dataset.id,
      key: bar.dataset.row ? `${bar.dataset.id}@${bar.dataset.row}` : bar.dataset.id,
      mode,
      seg: mode === "seg" ? seg : null,
      shiftClick: e.shiftKey,
      siblings,
      others,
      x: e.clientX,
      y: e.clientY,
      width: rect.width,
      left: parseFloat(bar.style.left) || 0,
      dx: 0,
      dy: 0,
      moved: false,
      pointer: e.pointerId,
      target: null,
      sl: viewport.scrollLeft,
      st: viewport.scrollTop,
      // 0.7.0: a bar that may not move in time (lock-x) or to another row (lock-y) follows the pointer along the other only.
      fixedX: locks.contains("lock-x"),
      fixedY: locks.contains("lock-y"),
    };
  };

  // ---- touch (0.6.1): scroll first, a long press to move or create, a tap to select ----------------
  // A finger that moves scrolls (the browser's own scroll, with momentum: .tl-body is touch-action: pan-x pan-y); one
  // that rests for the long-press delay picks the bar up (or starts a new event on empty space), and a touchmove
  // listener then keeps the browser from scrolling. Released without moving, a long press selects several and asks
  // for the menu; a short tap selects, and a tap on the selected bar asks for its editor.
  const delays = () => (viewport.dataset.press ?? "450,450").split(",").map(Number);
  const primaryBar = () => body.querySelector(".bar.primary");
  const touchDown = (e) => {
    const t = e.target;
    if (t.closest?.(".tl-link-handle") && fx?.handle.dataset.id) {
      startLink(e);
      drag.touch = true;
      return;
    }
    const tg = t.closest?.(".tl-touch-grip");
    const sel = tg && !readOnly() ? primaryBar() : null;
    if (sel) {
      // A handle of the selected bar: its edge follows the finger at once.
      drag = barDrag(e, sel, false, tg.classList.contains("start") ? "start" : "resize");
      drag.touch = true;
      sel.setPointerCapture(e.pointerId);
      e.preventDefault();
      return;
    }
    // 0.7.0 part 3: the browser's touch adjustment may give the grip a finger that landed beside it on a narrow bar;
    // only a finger inside the grip's own box sets the progress, else the bar's long press stands.
    const gr = t.closest?.(".bar-grip")?.getBoundingClientRect();
    const grip = gr && e.clientX >= gr.left - 1 && e.clientX <= gr.right + 1 ? t.closest(".bar-grip") : null;
    if (grip && !readOnly() && body.contains(grip)) {
      startProgress(e, grip.closest(".bar"), grip);
      drag.touch = true;
      return;
    }
    if (!body.contains(t)) return;
    const bar = t.closest?.(".bar");
    const onBar = bar && body.contains(bar) ? bar : null;
    const ov = !onBar && overview?.rects?.length && overview.host.contains(t) ? overviewHit(e) : null;
    const [onEvent, onEmpty] = delays();
    drag = { mode: "press", touch: true, bar: onBar, ov, x: e.clientX, y: e.clientY, pointer: e.pointerId, target: t, moved: false };
    clearTimeout(longPress);
    longPress = setTimeout(lift, onBar || ov != null ? onEvent : onEmpty);
  };

  // The long press is up: pick the bar up, or start drawing on empty space; else wait for the release (the menu).
  const lift = () => {
    const d = drag;
    if (!d || d.mode !== "press") return;
    buzz();
    hideCard();
    const e0 = { clientX: d.x, clientY: d.y, target: d.target, pointerId: d.pointer, shiftKey: false };
    const held = { id: d.bar ? d.bar.dataset.id : d.ov, x: d.x, y: d.y };
    const group = !d.bar && d.target.closest?.(".tl-group-row");
    if (group && viewport.dataset.rowMenu === "true") {
      // A group header's row across the time: the host's row menu.
      drag = null;
      lastMenu = performance.now();
      onCommand(`rowmenu:${group.dataset.key}:${d.x.toFixed(1)}:${d.y.toFixed(1)}`);
      return;
    }
    if (d.bar && !readOnly()) {
      const [armId, armKind] = (body.dataset.arm ?? "").split(":");
      const armed = armId === d.bar.dataset.id ? armKind : null;
      e0.shiftKey = armed === "whole";
      drag = barDrag(e0, d.bar, d.bar.classList.contains("split"));
      drag.armPin = armed === "pin";
      d.bar.classList.add("lifted");
      try { d.bar.setPointerCapture(d.pointer); } catch { /* the finger is up */ }
      hideHandle();
    } else if (!d.bar && d.ov == null && !readOnly() && pxPerHour() >= 6) {
      const p = bodyPoint(e0);
      drag = body.dataset.selecting === "true"
        ? { mode: "band", x0: p.x, y0: p.y, add: true, x: d.x, y: d.y, pointer: d.pointer, moved: false }
        : { mode: "create", x0: snap(p.x), y: p.y, row: d.target.closest?.(".tl-row"), x: d.x, cy: d.y, pointer: d.pointer, moved: false };
      try { body.setPointerCapture(d.pointer); } catch { /* the finger is up */ }
      if (drag.mode === "create" && drag.row) newBar(drag, drag.x0, e0);
    } else {
      drag = { mode: "held", pointer: d.pointer, moved: false };
    }
    drag.touch = true;
    drag.lift = true;
    drag.held = held;
  };

  // A long press let go where it started: select several (on a bar) and the host's menu, at the finger.
  const pressed = (held) => {
    lastMenu = performance.now();
    const b = body.getBoundingClientRect();
    onCommand(`press:${held.id ?? -1}:${(held.x - b.left).toFixed(1)}:${(held.y - b.top).toFixed(1)}:${held.x.toFixed(1)}:${held.y.toFixed(1)}`);
    refreshHandle();
  };

  // A short tap: select (or add, in selection mode); on the selected bar, its editor; on empty space, let go (twice: zoom in).
  const tap = (d, e) => {
    if (d.ov != null) { onSelect(String(d.ov)); return; }
    if (!d.bar) {
      clickEmpty(e, true);
      if (hoverSent !== null) { hoverSent = null; onCommand(`hover:-1:${e.clientX.toFixed(1)}:${e.clientY.toFixed(1)}:t`); }
      return;
    }
    const id = d.bar.dataset.id;
    const at = where(d.bar, e);
    if (body.dataset.selecting !== "true" && d.bar.classList.contains("primary") && !readOnly()) onCommand(`tapsel:${at}`);
    else {
      onSelect(id);
      if (has("c")) onCommand(`h:click:${at}:0:1`);
    }
    // What hover shows on a desktop follows the selected bar (Focus lines, the card, a hover step).
    hoverSent = id;
    onCommand(`hover:${id}:${e.clientX.toFixed(1)}:${e.clientY.toFixed(1)}:t`);
    refreshHandle();
  };

  // Edge scrolling: while a finger drags near an edge of the time area, the timeline scrolls under it, once a frame.
  let edgeFrame = 0;
  const edgeScroll = () => {
    if (edgeFrame) return;
    const step = () => {
      edgeFrame = 0;
      const d = drag;
      if (!d?.touch || !d.last || d.mode === "press" || d.mode === "held" || d.mode === "pan") return;
      const v = viewport.getBoundingClientRect();
      const grid = parseFloat(viewport.style.getPropertyValue("--tl-grid-width")) || 220;
      const zone = 36, max = 16;
      const { clientX: x, clientY: y } = d.last;
      const left = v.left + grid, top = v.top + headOf(viewport);
      const vx = x < left + zone ? -Math.ceil(((left + zone - x) / zone) * max) : x > v.right - zone ? Math.ceil(((x - v.right + zone) / zone) * max) : 0;
      const vy = y < top + zone ? -Math.ceil(((top + zone - y) / zone) * max) : y > v.bottom - zone ? Math.ceil(((y - v.bottom + zone) / zone) * max) : 0;
      if (!vx && !vy) return;
      const l0 = viewport.scrollLeft, t0 = viewport.scrollTop;
      viewport.scrollLeft += Math.max(-max, Math.min(max, vx));
      viewport.scrollTop += Math.max(-max, Math.min(max, vy));
      if (viewport.scrollLeft === l0 && viewport.scrollTop === t0) return;
      perf.edgeScrolls = (perf.edgeScrolls ?? 0) + 1;
      dragMove(d.last);
      edgeFrame = requestAnimationFrame(step);
    };
    edgeFrame = requestAnimationFrame(step);
  };

  // While a finger holds a gesture (a lifted bar, a handle, a pinch), the browser must not scroll: only touchmove can say so.
  const onTouchMove = (e) => {
    if (e.cancelable && (e.touches.length > 1 || (drag?.touch && drag.mode !== "press"))) e.preventDefault();
  };

  const onMove = (e) => {
    if (touches.has(e.pointerId)) touches.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pinch) {
      if (touches.size < 2) return;
      // The scale follows the fingers' distance, about their midpoint, like Ctrl+wheel (once a frame).
      const t = touchPoint();
      const ratio = t.d / Math.max(1, pinch.d0);
      if (Math.abs(ratio - 1) > 0.01) {
        pinch.d0 = t.d;
        zoomBy(ratio, t.x);
      }
      return;
    }
    if (!drag) {
      if (e.pointerType !== "mouse") return;
      if (touchUI) { touchUI = false; refreshHandle(); }
      pointerAt = bodyPoint(e);
      hover(e);
      return;
    }
    if (e.pointerId !== drag.pointer) return;
    if (drag.mode === "press" || drag.mode === "held") {
      // Waiting for a long press: moving first is a scroll (the browser's own), not a gesture.
      if (drag.mode === "press" && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) > 8) { clearTimeout(longPress); drag = null; }
      return;
    }
    if (drag.touch) { drag.last = { clientX: e.clientX, clientY: e.clientY, altKey: e.altKey, pointerId: e.pointerId }; edgeScroll(); }
    dragMove(e);
  };

  // A drag under way, at the pointer (also called again by edge scrolling, with the last place).
  const dragMove = (e) => {
    // A finger's drag may scroll the timeline under it (edge scrolling): the bar keeps up with the content.
    const scrolledX = drag.touch && drag.sl !== undefined ? viewport.scrollLeft - drag.sl : 0;
    const scrolledY = drag.touch && drag.st !== undefined ? viewport.scrollTop - drag.st : 0;
    const rawX = e.clientX - drag.x + scrolledX;
    const rawY = e.clientY - drag.y + scrolledY;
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
      const x1 = snap(bodyPoint(e).x);
      if (has("v") && x1 !== drag.asked) {
        // CanSelect: asked once per snap step; a refused range is drawn refused, and letting go does nothing.
        drag.asked = x1;
        hookAnswer = "";
        onCommand(`h:sq:${drag.x0.toFixed(1)}:${x1.toFixed(1)}:${drag.y.toFixed(1)}`);
        drag.refused = hookAnswer === "no";
      }
      newBar(drag, x1, e);
      drag.ghost?.classList.toggle("refused", !!drag.refused);
      return;
    }
    if (drag.mode === "band") {
      drag.moved = true;
      band(drag, bodyPoint(e));
      return;
    }
    if (drag.mode === "link") {
      drag.moved = true;
      linkMove(drag, e, bodyPoint(e));
      return;
    }
    if (drag.mode === "progress") {
      drag.moved = true;
      progressMove(drag, e);
      return;
    }
    // 0.7.0: a bar that may move neither way stays (letting go selects it, as a click).
    if (!drag.moved && drag.fixedX && drag.fixedY && (drag.mode === "move" || drag.mode === "seg")) return;
    if (!drag.moved && drag.bar.classList.contains("area")) onCommand(`area:${drag.id}`); // its allowed area, tinted
    if (!drag.moved && has("g")) {
      // OnDragStart / OnResizeStart, before anything moves: C# answers at once, and "no" puts the bar back.
      hookAnswer = "";
      onCommand(`h:ds:${drag.key}:${drag.mode}:${drag.touch ? 1 : 0}`);
      if (hookAnswer === "no") {
        const d = drag;
        drag = null;
        reset(d);
        refreshHandle();
        return;
      }
      drag.hooked = true;
    }
    if (!drag.moved) {
      drag.moved = true;
      drag.bar.classList.add("dragging");
      ghost(drag);
      hideHandle();
      hideCard();
    }
    // 0.7.0 part 2: dragged out of a timeline that allows transfer (data-hooks "x"): Scheduling.Sources carries it on to
    // another one (external.mjs), and here the bar goes back.
    if (drag.mode === "move" && has("x") && !drag.others?.length && globalThis.__tlTransfer) {
      const v = viewport.getBoundingClientRect();
      if (e.clientX < v.left - 12 || e.clientX > v.right + 12 || e.clientY < v.top - 12 || e.clientY > v.bottom + 12) {
        const d = drag;
        const r = d.bar.getBoundingClientRect();
        drag = null;
        reset(d);
        refreshHandle();
        globalThis.__tlTransfer({ key: viewport.dataset.tl, id: d.id, name: d.bar.getAttribute("aria-label") ?? "", width: r.width, height: r.height, clientX: e.clientX, clientY: e.clientY, touch: !!d.touch });
        return;
      }
    }
    drag.dx = drag.fixedX && (drag.mode === "move" || drag.mode === "seg") ? 0 : snap(rawX);
    if (drag.touch && drag.mode === "move" && !drag.fixedX) { dropTarget(drag, e.clientY); drag.dx = magnet(drag, drag.dx); }
    drag.alt = e.altKey || !!drag.armPin; // Alt held (or "pin here" armed): the drop pins the bar where it lands
    if (drag.mode === "seg") {
      // One part of a split event: along its row only; on the part before it, the two join.
      drag.seg.style.transform = `translateX(${drag.dx}px)`;
      for (const later of drag.bar.querySelectorAll(".tl-seg")) {
        if (Number(later.dataset.seg) > Number(drag.seg.dataset.seg)) later.style.transform = `translateX(${drag.dx}px)`;
      }
    } else if (drag.mode === "move") {
      // Rows differ in height (they grow with their lanes), so vertical movement is free and C# finds
      // the row under the bar on drop.
      drag.dy = drag.fixedY ? 0 : rawY;
      const t = `translate(${drag.dx}px, ${drag.dy}px)`;
      drag.bar.style.transform = t;
      for (const o of drag.others) o.style.transform = t;
      for (const o of drag.siblings) o.style.transform = `translateX(${drag.dx}px)`;
      dropTarget(drag, e.clientY);
    } else if (drag.mode === "start") {
      drag.dx = Math.min(drag.dx, drag.width - 4);
      drag.bar.style.transform = `translateX(${drag.dx}px)`;
      drag.bar.style.width = `${Math.max(4, drag.width - drag.dx)}px`;
      for (const o of drag.siblings) { o.style.transform = drag.bar.style.transform; o.style.width = drag.bar.style.width; }
    } else {
      drag.bar.style.width = `${Math.max(4, drag.width + drag.dx)}px`;
      for (const o of drag.siblings) o.style.width = drag.bar.style.width;
    }
    dragTime(drag, e);
    if (drag.hooked && has("m")) sendMove();
  };

  const reset = (d) => {
    endDragFx(d);
    for (const o of d.others ?? []) if (o.isConnected) o.style.transform = "";
    if (!d.bar?.isConnected) return; // C# replaced it
    if (d.mode === "progress") {
      d.bar.classList.remove("progressing");
      d.bar.style.removeProperty("--tl-drag-done");
      if (d.grip?.isConnected) d.grip.style.left = d.gripLeft;
      return;
    }
    d.bar.classList.remove("dragging", "lifted");
    d.bar.style.transform = "";
    d.bar.style.width = d.bar.classList.contains("milestone") ? "" : `${d.width}px`;
    for (const o of d.siblings ?? []) if (o.isConnected) { o.style.transform = ""; o.style.width = `${d.width}px`; }
    if (d.seg) for (const p of d.bar.querySelectorAll(".tl-seg")) p.style.transform = "";
  };

  const onUp = (e) => {
    clearTimeout(longPress);
    if (touches.delete(e.pointerId) && pinch) {
      if (touches.size < 2) pinch = null;
      return;
    }
    if (!drag || e.pointerId !== drag.pointer) return;
    const d = drag;
    drag = null;
    cancelAnimationFrame(edgeFrame);
    edgeFrame = 0;
    cancelAnimationFrame(moveFrame);
    moveFrame = 0;
    if (d.mode === "press") { tap(d, e); return; }
    if (d.lift && !d.moved) {
      // A long press let go without moving.
      if (d.bar) { reset(d); d.bar.classList.remove("lifted"); } else if (d.mode !== "held") endDragFx(d);
      pressed(d.held);
      return;
    }
    if (d.mode === "pan") {
      viewport.classList.remove("tl-panning");
      if (!d.moved && d.click) clickEmpty(e);
      return;
    }
    if (d.mode === "create") {
      const x1 = snap(bodyPoint(e).x);
      const range = d.moved && Math.abs(x1 - d.x0) >= snapStep();
      if (range && has("r") && !d.refused && d.ghost) {
        // Report mode: the range stays drawn (a host anchors its form to it) until it is cleared.
        const g = d.ghost;
        d.ghost = null;
        if (fx?.ghost === g) fx.ghost = null;
        endDragFx(d);
        g.classList.add("kept");
        kept = g;
        const r = g.getBoundingClientRect();
        onCommand(`h:sel:${d.x0.toFixed(1)}:${x1.toFixed(1)}:${d.y.toFixed(1)}:${r.left.toFixed(1)}:${r.top.toFixed(1)}:${r.width.toFixed(1)}:${r.height.toFixed(1)}:${d.touch ? 1 : 0}`);
        return;
      }
      endDragFx(d);
      if (range) {
        if (!d.refused) onCommand(`create:${d.x0.toFixed(1)}:${x1.toFixed(1)}:${d.y.toFixed(1)}`);
        refreshHandle();
      } else clickEmpty(e);
      return;
    }
    if (d.mode === "band") {
      endDragFx(d);
      const p = bodyPoint(e);
      if (d.moved) onCommand(`band:${d.x0.toFixed(1)}:${d.y0.toFixed(1)}:${p.x.toFixed(1)}:${p.y.toFixed(1)}:${d.add ? "a" : "r"}`);
      else clickEmpty(e);
      refreshHandle();
      return;
    }
    if (d.mode === "link") {
      const to = d.ok ? d.over.dataset.id : null;
      endDragFx(d);
      if (to != null) onCommand(`link:${d.id}:${to}:${d.type}`);
      refreshHandle();
      return;
    }
    if (d.mode === "progress") {
      const value = d.value;
      reset(d);
      if (d.moved && value != null) onCommand(`progress:${d.id}:${value}`);
      refreshHandle();
      return;
    }
    if (!d.moved) {
      if (d.shiftClick) {
        onSelect(`${d.id}:s`);
        refreshHandle();
        return;
      }
      onSelect(d.id);
      refreshHandle();
      const at = where(d.bar, e);
      if (has("c")) onCommand(`h:click:${at}:${keysOf(e)}:0`);
      // Two clicks on one bar in quick succession: a double-click (counted here, because selecting
      // re-renders the bar, and the browser's own dblclick does not survive the element changing).
      const now = performance.now();
      if (lastClick.id === d.id && now - lastClick.at < 450) {
        lastClick = { id: null, at: 0 };
        onCommand(`dblclick:${at}:${keysOf(e)}`);
      } else {
        lastClick = { id: d.id, at: now };
      }
      return;
    }
    const t0 = performance.now();
    onDrop(`${d.key},${d.mode === "seg" ? "seg" + d.seg.dataset.seg : d.mode},${d.dx},${d.dy}${d.mode === "move" && (e.altKey || d.alt) ? ",pin" : ""}`);
    const t1 = performance.now();
    reset(d);
    refreshHandle();
    requestAnimationFrame(() => perf.drops.push({ handler: t1 - t0, toNextFrame: performance.now() - t0 }));
  };

  const onCancel = (e) => {
    clearTimeout(longPress);
    if (e?.pointerId !== undefined) touches.delete(e.pointerId);
    if (touches.size < 2) pinch = null;
    cancelAnimationFrame(edgeFrame);
    edgeFrame = 0;
    if (!drag) return;
    if (drag.mode === "pan") viewport.classList.remove("tl-panning");
    else if (drag.mode !== "press" && drag.mode !== "held") reset(drag);
    const hooked = drag.hooked;
    drag = null;
    cancelAnimationFrame(moveFrame);
    moveFrame = 0;
    if (hooked) onCommand("h:de"); // OnDragEnd / OnResizeEnd: not committed
  };

  // The browser's own menu stays unless the host has one.
  const onContext = (e) => {
    // A finger's long press: timeline.mjs's own (lift, then the menu on release); not the browser's menu as well.
    if (touchUI) { e.preventDefault(); return; }
    // A group header's row in the body is a row, not a place in time: onRowContext answers it.
    if (e.target.closest?.(".tl-group-row")) return;
    if (!hasMenu()) return;
    e.preventDefault();
    if (performance.now() - lastMenu < 700) { lastMenu = 0; return; } // already opened by a long press or the Menu key
    const bar = e.target.closest?.(".bar");
    const id = bar && body.contains(bar) ? bar.dataset.id : overview?.rects?.length ? overviewHit(e) : null;
    menu(id, e.clientX, e.clientY);
  };

  // A right-click on a grid row or a group header (in the grid, or its row across the body): the host's
  // row menu, with the row's key (a resource id, or below zero a group).
  const onRowContext = (e) => {
    if (viewport.dataset.rowMenu !== "true") return;
    if (touchUI) { e.preventDefault(); return; }
    const row = e.target.closest?.(".tl-labels > [data-key], .tl-group-row");
    if (!row || !viewport.contains(row)) return;
    e.preventDefault();
    hideCard();
    onCommand(`rowmenu:${row.dataset.key}:${e.clientX.toFixed(1)}:${e.clientY.toFixed(1)}`);
  };

  // The middle button would start the browser's autoscroll.
  const onMouseDown = (e) => { if (e.button === 1 && body.contains(e.target)) e.preventDefault(); };

  // ---- the keyboard ---------------------------------------------------------------------------
  // Undo and redo work wherever focus is (but not in a text field); the editing keys, and select all,
  // copy, cut and paste, only while the timeline has focus, so they never take the page's keys.
  const editingKeys = new Set(["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "+", "=", "-", ",", ".", "[", "]", "l", "L", "Enter", "Escape", "F2", "Delete", "Backspace"]);
  const onKey = (e) => {
    // 0.7.0: an Escape the page has already handled (a dialog of its own closing) is not the timeline's.
    if (e.key === "Escape" && e.defaultPrevented) return;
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
        refreshHandle();
        return;
      }
      if (!viewport.contains(document.activeElement)) return;
      // Ctrl+= and Ctrl+- zoom about the middle, Ctrl+0 fits the project: the timeline's, not the page's.
      if (key === "=" || key === "+" || key === "-" || key === "0") {
        e.preventDefault();
        hideCard();
        const v = body.getBoundingClientRect(), vp = viewport.getBoundingClientRect();
        const grid = parseFloat(viewport.style.getPropertyValue("--tl-grid-width")) || 220;
        if (key === "0") onCommand("fit");
        else zoomBy(key === "-" ? 1 / 1.5 : 1.5, (Math.max(v.left, vp.left + grid) + vp.right) / 2);
        return;
      }
      const clip = { a: "selectall", c: "copy", x: "cut", v: "paste" }[key];
      if (!clip) return;
      e.preventDefault();
      hideCard();
      onCommand(clip === "paste" ? (pointerAt ? `paste:${pointerAt.x.toFixed(1)}:${pointerAt.y.toFixed(1)}` : "paste:none:none") : clip);
      refreshHandle();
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
      const bar = body.querySelector(".bar.primary");
      const r = (bar ?? viewport).getBoundingClientRect();
      menu(bar?.dataset.id, bar ? r.left + Math.min(16, r.width / 2) : r.left + r.width / 2, bar ? r.bottom : r.top + r.height / 2, true);
      return;
    }
    if (!editingKeys.has(e.key)) return;
    e.preventDefault();
    hideCard();
    onCommand(`key:${sideKey(viewport, e.key)}:${e.shiftKey ? "s" : ""}`);
    refreshHandle();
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

  // ---- the link handle, the progress grip, the selection box ----------------------------------
  const startLink = (e) => {
    const id = fx.handle.dataset.id;
    linkInfo = null;
    onCommand(`linkstart:${id}`); // C# answers at once with linkTargets()
    const p = bodyPoint(e);
    // The dot at the bar's end links from its finish, the one at its start from its start.
    const from = e.target.closest(".tl-link-handle")?.classList.contains("start") ? "s" : "f";
    drag = { mode: "link", id, from, type: 0, x0: p.x, y0: p.y, x: e.clientX, y: e.clientY, pointer: e.pointerId, moved: false, over: null, ok: false };
    body.setPointerCapture(e.pointerId);
    e.preventDefault();
    e.stopPropagation();
  };

  const startProgress = (e, bar, grip) => {
    if (!bar) return;
    const rect = bar.getBoundingClientRect();
    drag = { mode: "progress", bar, grip, gripLeft: grip.style.left, id: bar.dataset.id, rect, value: null, x: e.clientX, y: e.clientY, pointer: e.pointerId, moved: false };
    bar.setPointerCapture(e.pointerId);
    e.preventDefault();
    e.stopPropagation();
  };
  // ---- Ctrl+wheel and pinch zoom, about the pointer -------------------------------------------
  // The scale changes smoothly: x1.15 per wheel notch (100 px of delta), multiplied up over a frame and
  // sent to C# once per frame with the pointer's place, which stays at the same time.
  let zoomFrame = 0, zoomFactor = 1, zoomX = 0, zoomQuiet = 0;
  const zoomBy = (factor, clientX) => {
    zoomFactor *= factor;
    zoomX = clientX;
    viewport.classList.add("tl-zooming");
    clearTimeout(zoomQuiet);
    // 0.7.0 part 2: once the zoom rests, C# brings up to date the bars it left off screen while zooming ("zoomrest").
    zoomQuiet = setTimeout(() => { viewport.classList.remove("tl-zooming"); onCommand("zoomrest"); }, 180);
    if (zoomFrame) return;
    zoomFrame = requestAnimationFrame(() => {
      zoomFrame = 0;
      const f = zoomFactor;
      zoomFactor = 1;
      if (Math.abs(f - 1) < 1e-4) return;
      const x = zoomX - body.getBoundingClientRect().left;
      perf.zoomSteps = (perf.zoomSteps ?? 0) + 1;
      const t0 = performance.now();
      onCommand(`zoomby:${f.toFixed(6)}:${x.toFixed(1)}`);
      const dt = performance.now() - t0;
      perf.zoomMsMax = Math.max(perf.zoomMsMax ?? 0, dt);
      perf.zoomMsTotal = (perf.zoomMsTotal ?? 0) + dt;
      refreshHandle();
    });
  };
  zoomByHook = zoomBy;
  const onWheel = (e) => {
    if (!(e.ctrlKey || e.metaKey) && (e.deltaX || e.shiftKey) && gridWide(e.target)) {
      // 0.7.0: sideways over the open compact grid scrolls its columns.
      e.preventDefault();
      setGridX(gridX() + (e.deltaX || e.deltaY));
      sayGridX();
      return;
    }
    if (!(e.ctrlKey || e.metaKey)) return;
    e.preventDefault(); // the page's own zoom
    hideCard();
    const delta = e.deltaMode === 1 ? e.deltaY * 33 : e.deltaMode === 2 ? e.deltaY * 300 : e.deltaY;
    zoomBy(Math.pow(1.15, -Math.max(-300, Math.min(300, delta)) / 100), e.clientX);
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

  const leave = (e) => { if (e?.pointerType && e.pointerType !== "mouse") return; hideCard(); hoverLines(null); pointerAt = null; refreshHandle(); };

  // ---- the resource grid ----------------------------------------------------------------------
  // A row's hover covers both panes: the grid's cells and the row across the body. Dragging a column
  // header's right edge resizes the column, the pane's edge the pane: per frame through CSS variables,
  // and C# hears once, on release.
  let hoverKey = null;
  const rowOver = (e) => {
    if (e.pointerType && e.pointerType !== "mouse") return;
    const el = e.target.closest?.(".tl-row-label, .tl-row:not(.tl-group-row)");
    const key = el?.dataset.key ?? null;
    if (key === hoverKey) return;
    for (const old of viewport.querySelectorAll(".hover[data-key]")) old.classList.remove("hover");
    hoverKey = key;
    if (key !== null) for (const twin of viewport.querySelectorAll(`[data-key="${key}"]:not(.tl-group-label):not(.tl-group-row)`)) twin.classList.add("hover");
  };
  const rowOut = (e) => { if (!viewport.contains(e.relatedTarget)) rowOver({ target: viewport }); };
  // A finger resting on a grid row (or a group header): the host's row menu.
  let rowPress = null;
  const rowPressEnd = () => { if (rowPress) { clearTimeout(rowPress.timer); rowPress = null; } };
  const rowPressMove = (e) => { if (rowPress && e.pointerId === rowPress.pointer && Math.hypot(e.clientX - rowPress.x, e.clientY - rowPress.y) > 8) rowPressEnd(); };
  // 0.7.0: the open compact grid with six columns or more (tl-grid-wide): a sideways drag over it scrolls its columns
  // under the first (--tl-grid-x); C# hears where it rests ("gridx").
  const gridWide = (t) => viewport.classList.contains("tl-grid-wide") && !!t.closest?.(".tl-labels, .tl-corner") && !t.closest(".tl-col-resize, .tl-pane-resize, .tl-grid-toggle");
  const gridX = () => parseFloat(viewport.style.getPropertyValue("--tl-grid-x")) || 0;
  const gridMax = () => {
    const corner = viewport.querySelector(".tl-corner");
    if (!corner) return 0;
    let total = 0;
    for (const h of corner.querySelectorAll(".tl-col-head")) total += h.offsetWidth;
    return Math.max(0, total - (corner.clientWidth - 26));
  };
  const setGridX = (x) => viewport.style.setProperty("--tl-grid-x", `${Math.round(Math.min(Math.max(x, 0), gridMax()))}px`);
  let gridSayTimer = 0;
  const sayGridX = () => { clearTimeout(gridSayTimer); gridSayTimer = setTimeout(() => onCommand(`gridx:${gridX()}`), 150); };
  let gridPan = null;
  const gridPanMove = (e) => {
    if (!gridPan || e.pointerId !== gridPan.pointer) return;
    const dx = e.clientX - gridPan.x;
    if (!gridPan.on && Math.abs(dx) > 8 && Math.abs(dx) > Math.abs(e.clientY - gridPan.y)) { gridPan.on = true; rowPressEnd(); }
    if (gridPan.on) setGridX(gridPan.from - dx);
  };
  const gridPanEnd = (e) => {
    if (!gridPan || e.pointerId !== gridPan.pointer) return;
    if (gridPan.on) sayGridX();
    gridPan = null;
  };
  const gridDown = (e) => {
    if (gridWide(e.target)) gridPan = { x: e.clientX, y: e.clientY, from: gridX(), pointer: e.pointerId, on: false };
    if (e.pointerType !== "mouse") {
      touchUI = true;
      const row = viewport.dataset.rowMenu === "true" && e.target.closest?.(".tl-labels > [data-key]");
      if (row && !e.target.closest(".tl-col-resize, .tl-pane-resize, .tl-chevron, .tl-hist-toggle")) {
        rowPressEnd();
        rowPress = { x: e.clientX, y: e.clientY, pointer: e.pointerId, timer: setTimeout(() => {
          const p = rowPress;
          rowPress = null;
          if (!p) return;
          buzz();
          lastMenu = performance.now();
          onCommand(`rowmenu:${row.dataset.key}:${p.x.toFixed(1)}:${p.y.toFixed(1)}`);
        }, delays()[0]) };
      }
    }
    const grip = e.target.closest?.(".tl-col-resize, .tl-pane-resize");
    if (!grip || e.button !== 0) return;
    e.preventDefault();
    e.stopPropagation();
    const head = grip.closest(".tl-col-head");
    const style = viewport.style;
    const px = (name, fallback) => parseFloat(style.getPropertyValue(name)) || fallback;
    const g = {
      x: e.clientX,
      grid: px("--tl-grid-width", 220),
      col: head ? px(`--tl-col-${head.dataset.index}`, head.offsetWidth) : 0,
      min: head ? Number(head.dataset.min) || 48 : 120,
      max: Math.max(120, Math.floor(viewport.clientWidth * 0.6)),
      frame: 0, w: 0, gw: 0,
    };
    viewport.classList.add("tl-resizing");
    grip.setPointerCapture(e.pointerId);
    const move = (m) => {
      const dx = m.clientX - g.x;
      cancelAnimationFrame(g.frame);
      g.frame = requestAnimationFrame(() => {
        if (head) {
          g.w = Math.round(Math.max(g.min, g.col + dx));
          g.gw = Math.round(Math.min(g.max, Math.max(120, g.grid + g.w - g.col)));
          style.setProperty(`--tl-col-${head.dataset.index}`, `${g.w}px`);
        } else {
          g.gw = Math.round(Math.min(g.max, Math.max(120, g.grid + dx)));
        }
        style.setProperty("--tl-grid-width", `${g.gw}px`);
        perf.gridResizeFrames = (perf.gridResizeFrames ?? 0) + 1;
      });
    };
    const up = () => {
      cancelAnimationFrame(g.frame);
      grip.removeEventListener("pointermove", W(move));
      grip.removeEventListener("pointerup", W(up));
      grip.removeEventListener("pointercancel", W(up));
      viewport.classList.remove("tl-resizing");
      if (head && g.w) onCommand(`colwidth:${head.dataset.col}:${g.w}`);
      else if (!head && g.gw) onCommand(`gridwidth:${g.gw}`);
    };
    grip.addEventListener("pointermove", W(move));
    grip.addEventListener("pointerup", W(up));
    grip.addEventListener("pointercancel", W(up));
  };
  // The grid's keyboard: one tab stop (the pane), then a roving focus on its rows.
  const rowsOf = () => [...viewport.querySelectorAll(".tl-labels > [role=row]")];
  const indexOf = (el) => Number(el.getAttribute("aria-rowindex"));
  const focusRow = (el) => {
    if (!el) return;
    for (const r of viewport.querySelectorAll(".tl-labels > .focused")) r.classList.remove("focused");
    el.classList.add("focused");
    el.focus({ preventScroll: true });
    const v = viewport.getBoundingClientRect(), r = el.getBoundingClientRect();
    const head = headOf(viewport);
    if (r.top < v.top + head) viewport.scrollTop -= v.top + head - r.top;
    else if (r.bottom > v.bottom) viewport.scrollTop += r.bottom - v.bottom;
  };
  const gridFocus = (e) => {
    const pane = e.target.closest?.(".tl-labels");
    if (!pane || e.target !== pane) return;
    // The pane itself took focus (Tab): the browser may have scrolled to show it; put that back, and
    // hand the focus to the first row on screen.
    const lastTop = timelines.get(viewport)?.lastTop ?? viewport.scrollTop;
    if (viewport.scrollTop !== lastTop) viewport.scrollTop = lastTop;
    const top = viewport.getBoundingClientRect().top + headOf(viewport);
    const first = rowsOf().filter((r) => r.getBoundingClientRect().bottom > top).sort((a, b) => indexOf(a) - indexOf(b))[0];
    if (first) { pane.setAttribute("tabindex", "-1"); focusRow(first); }
  };
  const gridBlur = (e) => {
    const pane = viewport.querySelector(".tl-labels");
    if (pane && !pane.contains(e.relatedTarget)) {
      pane.setAttribute("tabindex", "0");
      for (const r of pane.querySelectorAll(".focused")) r.classList.remove("focused");
    }
  };
  const gridKey = (e) => {
    const row = e.target.closest?.(".tl-labels > [role=row]");
    if (!row || e.target !== row || e.altKey || e.ctrlKey || e.metaKey) return;
    const expanded = row.getAttribute("aria-expanded");
    const go = (delta) => {
      const want = indexOf(row) + delta;
      const next = rowsOf().find((r) => indexOf(r) === want);
      if (next) { focusRow(next); return; }
      // Past the rendered window: scroll a row's height, then look again once it has rendered.
      viewport.scrollTop += delta * row.offsetHeight;
      requestAnimationFrame(() => requestAnimationFrame(() => focusRow(rowsOf().find((r) => indexOf(r) === want))));
    };
    let handled = true;
    switch (e.key) {
      case "ArrowDown": go(1); break;
      case "ArrowUp": go(-1); break;
      case "Home": viewport.scrollTop = 0; requestAnimationFrame(() => requestAnimationFrame(() => focusRow(rowsOf().find((r) => indexOf(r) === 1)))); break;
      case sideKey(viewport, "ArrowLeft"): if (expanded === "true") onCommand(`fold:${row.dataset.key}`); break;
      case sideKey(viewport, "ArrowRight"): if (expanded === "false") onCommand(`fold:${row.dataset.key}`); break;
      case "Enter": case " ": if (expanded) onCommand(`fold:${row.dataset.key}`); break;
      case "h": case "H": if (row.classList.contains("tl-row-label")) onCommand(`hist:${row.dataset.key}`); break;
      default: handled = false;
    }
    if (handled) {
      e.preventDefault();
      e.stopPropagation();
      // A fold re-renders the rows: keep the focus on the same row (by key) once it has.
      const key = row.dataset.key;
      if (e.key !== "ArrowUp" && e.key !== "ArrowDown" && e.key !== "Home") requestAnimationFrame(() => focusRow(viewport.querySelector(`.tl-labels > [data-key="${key}"]`)));
    }
  };
  const gridClick = (e) => {
    const row = e.target.closest?.(".tl-labels > [role=row]");
    if (row && !e.target.closest(".tl-chevron")) focusRow(row);
  };
  // ---- the theme ------------------------------------------------------------------------------
  // The canvases (Weeks bars, the minimap, the summary row, histograms) hold colours, not tokens: when a
  // theme class, a data-theme, an inline --tl-* token on the timeline or above it, a stylesheet or the
  // system's scheme changes, they are drawn again with the colours resolved now (once a frame, and only
  // if a colour actually changed).
  let themeKey = "";
  let themeFrame = 0;
  const themeNow = () => {
    const css = getComputedStyle(viewport);
    return ["--tl-surface", "--tl-text", "--tl-step-0", "--tl-step-1", "--tl-conflict", "--tl-accent", "--tl-load-fill", "--tl-minimap-fill"]
      .map((t) => css.getPropertyValue(t).trim()).join("|");
  };
  const themeCheck = () => {
    themeFrame = 0;
    if (!viewport.isConnected) return;
    const key = themeNow();
    if (key === themeKey) return;
    themeKey = key;
    perf.themeRepaints = (perf.themeRepaints ?? 0) + 1;
    if (overview?.host) Object.assign(overview, overviewColours(overview.host));
    drawOverview();
    minimapDraw();
    if (aux) { aux.colours = null; drawAux(); }
  };
  const themeSoon = () => { if (!themeFrame) themeFrame = requestAnimationFrame(themeCheck); };
  themeKey = themeNow();
  const themeWatch = new MutationObserver(themeSoon);
  for (let el = viewport; el; el = el.parentElement) themeWatch.observe(el, { attributes: true, attributeFilter: ["class", "style", "data-theme"] });
  if (document.head) themeWatch.observe(document.head, { childList: true, subtree: true, characterData: true });
  const scheme = globalThis.matchMedia?.("(prefers-color-scheme: dark)");
  scheme?.addEventListener?.("change", themeSoon);

  viewport.addEventListener("focusin", W(gridFocus));
  viewport.addEventListener("focusout", W(gridBlur));
  viewport.addEventListener("keydown", W(gridKey));
  viewport.addEventListener("click", W(gridClick));
  viewport.addEventListener("pointerover", W(rowOver));
  viewport.addEventListener("pointerout", W(rowOut));
  viewport.addEventListener("pointerdown", W(gridDown));
  viewport.addEventListener("pointermove", W(rowPressMove));
  viewport.addEventListener("pointermove", W(gridPanMove));
  viewport.addEventListener("pointerup", W(gridPanEnd));
  viewport.addEventListener("pointercancel", W(gridPanEnd));
  viewport.addEventListener("pointerup", W(rowPressEnd));
  viewport.addEventListener("pointercancel", W(rowPressEnd));
  body.addEventListener("touchmove", W(onTouchMove), { passive: false });
  body.addEventListener("pointerdown", W(onDown));
  body.addEventListener("pointermove", W(onMove));
  body.addEventListener("pointerup", W(onUp));
  body.addEventListener("pointercancel", W(onCancel));
  body.addEventListener("pointerleave", W(leave));
  body.addEventListener("contextmenu", W(onContext));
  viewport.addEventListener("contextmenu", W(onRowContext));
  body.addEventListener("mousedown", W(onMouseDown));
  viewport.addEventListener("wheel", W(onWheel), { passive: false });
  viewport.addEventListener("blur", W(onBlur));
  window.addEventListener("keydown", W(onKey));
  window.addEventListener("keyup", W(onKeyUp));

  detachers.push(() => {
    viewport.removeEventListener("pointerover", W(rowOver));
    themeWatch.disconnect();
    scheme?.removeEventListener?.("change", themeSoon);
    cancelAnimationFrame(themeFrame);
    viewport.removeEventListener("focusin", W(gridFocus));
    viewport.removeEventListener("focusout", W(gridBlur));
    viewport.removeEventListener("keydown", W(gridKey));
    viewport.removeEventListener("click", W(gridClick));
    viewport.removeEventListener("pointerout", W(rowOut));
    viewport.removeEventListener("pointerdown", W(gridDown));
    viewport.removeEventListener("pointermove", W(rowPressMove));
    viewport.removeEventListener("pointermove", W(gridPanMove));
    viewport.removeEventListener("pointerup", W(gridPanEnd));
    viewport.removeEventListener("pointercancel", W(gridPanEnd));
    viewport.removeEventListener("pointerup", W(rowPressEnd));
    viewport.removeEventListener("pointercancel", W(rowPressEnd));
    body.removeEventListener("touchmove", W(onTouchMove));
    rowPressEnd();
    cancelAnimationFrame(edgeFrame);
    clearTimeout(reshowTimer);
    lines.disconnect();
    body.removeEventListener("pointerdown", W(onDown));
    body.removeEventListener("pointermove", W(onMove));
    body.removeEventListener("pointerup", W(onUp));
    body.removeEventListener("pointercancel", W(onCancel));
    body.removeEventListener("pointerleave", W(leave));
    body.removeEventListener("contextmenu", W(onContext));
    viewport.removeEventListener("contextmenu", W(onRowContext));
    body.removeEventListener("mousedown", W(onMouseDown));
    viewport.removeEventListener("wheel", W(onWheel));
    cancelAnimationFrame(zoomFrame);
    clearTimeout(zoomQuiet);
    viewport.removeEventListener("blur", W(onBlur));
    window.removeEventListener("keydown", W(onKey));
    window.removeEventListener("keyup", W(onKeyUp));
    clearTimeout(cardTimer);
    clearTimeout(longPress);
    clearTimeout(hoverTimer);
  });
}

// 0.9.2: the timeline that unmounts, by its data-tl key (once its viewport may already be out of the page). Another
// timeline still on the page keeps working: when the one going was attached, the first one left takes over.
export function detach(key) {
  if (!hasPage) return; // no page (prerender, server render)
  let viewport = null;
  for (const v of timelines.keys()) if (v.dataset.tl === String(key)) { viewport = v; break; }
  if (!viewport) return;
  const gone = timelines.get(viewport);
  gone?.unwatch?.();
  cancelAnimationFrame(gone?.glideFrame ?? 0);
  clearTimeout(gone?.vrTimer ?? 0);
  timelines.delete(viewport);
  viewport.__tlDirWatch?.disconnect();
  viewport.__tlDirWatch = null;
  rtlSet(viewport, false);
  if (viewport !== current) return;
  detachCore();
  for (const [v, t] of timelines) {
    if (!v.isConnected) continue;
    attachCore(...t.args);
    ({ fx, overview, mini, aux } = t);
    caughtUp(t);
    break;
  }
}

function detachCore() {
  for (const d of detachers) d();
  detachers = [];
  current = null;
  currentBody = null;
  command = null;
  hoverSent = null;
  pointerAt = null;
  linkInfo = null;
  kept = null;
  hookFlags = "";
  settleView = null;
  overview = null;
  mini = null;
  aux = null;
  zoomByHook = null;
  fx = null;
}

// ---- motion -----------------------------------------------------------------------------------------
//
// Everything here is decoration over a timeline that is already right: C# has rendered the result
// before any of it runs, and with reduced motion (the system setting, or TimelineOptions.Animate off)
// none of it does. Bars are moved with transforms and opacity only, which the compositor animates
// without layout; a bar whose width changed also animates its width (only the one that was resized).

const reduced = globalThis.matchMedia?.("(prefers-reduced-motion: reduce)");
const still = (vp = current) => !!reduced?.matches || !!vp?.classList.contains("tl-still");
const GLIDE = "cubic-bezier(.2, .8, .2, 1)";
const SPRING = "cubic-bezier(.34, 1.56, .64, 1)";
const MAX_ANIMATED = 600;

let fx = null; // { layer, card, pill, ghost, origin }
let cardTimer = 0;
let fxTimers = {};

export function fxAttach(layer, origin) {
  if (!hasPage) return; // no page (prerender, server render)
  const card = document.createElement("div");
  card.className = "tl-card";
  card.setAttribute("role", "tooltip");
  const pill = document.createElement("div");
  pill.className = "tl-pill";
  // One link handle for the whole timeline, moved to the bar under the pointer (or the selected one).
  const handle = document.createElement("div");
  handle.className = "tl-link-handle";
  handle.title = dragWord(layer, LW.handle);
  // Its twin at the bar's start: links from the start (start to start, start to finish).
  const handleStart = document.createElement("div");
  handleStart.className = "tl-link-handle start";
  handleStart.title = dragWord(layer, LW.handleStart);
  // The line drawn from the handle to the pointer while a link is being made.
  const guide = document.createElementNS("http://www.w3.org/2000/svg", "svg");
  guide.setAttribute("class", "tl-link-guide");
  const line = document.createElementNS("http://www.w3.org/2000/svg", "line");
  guide.append(line);
  const box = document.createElement("div");
  box.className = "tl-band";
  // Touch (0.6.1): a handle at each end of the selected bar, to resize it with a finger.
  const gripStart = document.createElement("div");
  gripStart.className = "tl-touch-grip start";
  const gripEnd = document.createElement("div");
  gripEnd.className = "tl-touch-grip end";
  layer.replaceChildren(card, pill, handle, handleStart, guide, box, gripStart, gripEnd);
  const [y, m, d] = origin.split("-").map(Number);
  fx = { layer, card, pill, handle, handleStart, guide, line, box, gripStart, gripEnd, ghost: null, origin: Date.UTC(y, m - 1, d), hovered: null, touched: null };
}

/**
 * Rows moving to new places (a sort, a fold, a filter): before, note where each row on screen is by its
 * key; after (C# has rendered), each row still there glides from its old place, rows new to the screen
 * fade in. Transforms only, so the compositor animates them.
 */
// 0.9.3: on the timeline with data-tl key (a sort or a filter from a host's button may change one that is not attached).
export function flipRows(key, before) {
  if (!hasPage) return; // no page (prerender, server render)
  const s = stateOf(key);
  if (!s) return;
  const vp = s.v;
  if (before) {
    s.t.rowSnapshot = null;
    if (still(vp)) return;
    const v = vp.getBoundingClientRect();
    const rowSnapshot = (s.t.rowSnapshot = new Map());
    for (const el of vp.querySelectorAll(".tl-row[data-key], .tl-row-label, .tl-group-label")) {
      const r = el.getBoundingClientRect();
      if (r.bottom < v.top || r.top > v.bottom) continue;
      rowSnapshot.set(`${el.classList.contains("tl-row") ? "b" : "l"}${el.dataset.key}`, r.top);
    }
    return;
  }
  const old = s.t.rowSnapshot;
  s.t.rowSnapshot = null;
  if (!old) return;
  requestAnimationFrame(() => {
    if (!vp.isConnected) return;
    const t0 = performance.now();
    const v = vp.getBoundingClientRect();
    let moved = 0, appeared = 0;
    for (const el of vp.querySelectorAll(".tl-row[data-key], .tl-row-label, .tl-group-label")) {
      const r = el.getBoundingClientRect();
      if (r.bottom < v.top || r.top > v.bottom) continue;
      const was = old.get(`${el.classList.contains("tl-row") ? "b" : "l"}${el.dataset.key}`);
      if (was === undefined) {
        if (++appeared <= MAX_ANIMATED) el.animate([{ opacity: 0 }, { opacity: 1 }], { duration: 200, easing: "ease-out", fill: "backwards" });
        continue;
      }
      const dy = was - r.top;
      if (Math.abs(dy) < 0.5) continue;
      if (++moved > MAX_ANIMATED) break;
      el.animate([{ transform: `translateY(${Math.round(dy)}px)` }, { transform: "none" }], { duration: 260, easing: GLIDE });
    }
    perf.lastRowFlip = { moved, appeared, ms: performance.now() - t0 };
  });
}

/** A bar's place in the FLIP snapshot: its event, and the row for an event's bar on another of its rows. */
const barKey = (el) => (el.dataset.row ? `${el.dataset.id}@${el.dataset.row}` : el.dataset.id);

/** Where every bar on screen is, before an edit (body pixels, so a scroll in between does not matter). */
export function flipBefore(key) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: of the timeline with data-tl key (an edit made from code may change one that is not attached).
  const s = stateOf(key);
  if (!s) return;
  s.t.snapshot = null;
  if (still(s.v)) return;
  const b = s.body.getBoundingClientRect();
  const v = s.v.getBoundingClientRect();
  const snapshot = (s.t.snapshot = new Map());
  for (const el of s.body.querySelectorAll(".bar")) {
    const r = el.getBoundingClientRect();
    if (r.right < v.left || r.left > v.right || r.bottom < v.top || r.top > v.bottom) continue;
    snapshot.set(barKey(el), { x: r.left - b.left, y: r.top - b.top, w: r.width });
  }
}

/**
 * After the edit rendered: each bar on screen glides from where it was to where the engine put it
 * (FLIP: the new layout is already in place; the animation starts it at the old offset). The bar the
 * edit was about lands with a little spring, and shakes if it now overlaps something; after Level the
 * bars move as a wave across the screen; new bars fade in; the dependency lines fade back in once the
 * bars have settled. In a frame callback, so it measures what C# rendered, before it is painted.
 */
export function flipAfter(key, kind, focus) {
  if (!hasPage) return; // no page (prerender, server render)
  const s = stateOf(key);
  if (!s) return;
  const before = s.t.snapshot;
  s.t.snapshot = null;
  if (!before) return;
  const body = s.body, vpEl = s.v;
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
      const old = before.get(barKey(el));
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
      const el = body.querySelector(`.bar:not(.assist)[data-id="${focus}"]`);
      // Landed on top of something: a shake, then the corner notch says what.
      if (el?.classList.contains("conflict")) shakeBar(el, 440);
    }
    perf.lastFlip = { kind, moved, appeared, ms: performance.now() - t0 };
    if (vpEl === current) placeHandle();
  });
}

/** A short-lived class for an effect the stylesheet draws: "zoom" (bars ease in) or "critical" (the rest fades). */
export function fxClass(key, kind) {
  if (!hasPage) return; // no page (prerender, server render)
  const vp = entryOf(key)?.[0];
  if (!vp || still(vp)) return;
  const name = `tl-fx-${kind}`;
  clearTimeout(fxTimers[name + key]);
  vp.classList.remove(name);
  void vp.offsetWidth; // restart the animation if it is already running
  vp.classList.add(name);
  fxTimers[name + key] = setTimeout(() => vp.classList.remove(name), 520);
}

/**
 * A ring pulses out of the event's bar; waits (up to three seconds: a long smooth scroll on a busy machine, with the
 * window's 300 px margin since 0.7.0 part 3) for it to be rendered after a scroll.
 */
export function pulse(key, id) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: in the timeline with data-tl key (a host's "show this event" may be for one that is not attached).
  const s = stateOf(key);
  const body = s?.body;
  if (!body || still(s.v)) return;
  let tries = 0;
  const find = () => {
    const el = body.querySelector(`.bar:not(.assist)[data-id="${id}"]`);
    if (!el) {
      if (++tries < 180) requestAnimationFrame(find);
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
export function shake(key, id) {
  if (!hasPage) return; // no page (prerender, server render)
  const s = stateOf(key);
  const el = s?.body.querySelector(`.bar:not(.assist)[data-id="${id}"]`);
  if (el && !still(s.v)) shakeBar(el);
}

/** "left,top,width,height" of a bar in client pixels, or "" when it is not rendered. */
export function barRect(key, id) {
  if (!hasPage) return ""; // no page (prerender, server render)
  // 0.9.3: in the timeline with data-tl key: the same event may have a bar in another timeline on the page.
  const el = stateOf(key)?.body.querySelector(`.bar:not(.assist)[data-id="${id}"]`);
  if (!el) return "";
  const r = el.getBoundingClientRect();
  return `${r.left.toFixed(1)},${r.top.toFixed(1)},${r.width.toFixed(1)},${r.height.toFixed(1)}`;
}

/**
 * A text box over the bar, to rename it in place: Enter sends the new name to C#, Escape (or an
 * unchanged name) closes it, and leaving it keeps what was typed. Waits (up to three seconds) for the bar
 * to be rendered after a scroll.
 */
export function renameStart(key, id, name) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: over the bar in the timeline with data-tl key, and the new name goes to that timeline's C#.
  const s = stateOf(key);
  const body = s?.body, vp = s?.v, fx = s?.fx, send = s?.command;
  if (!body || !fx) return;
  fx.layer.querySelector(".tl-rename")?.remove();
  let tries = 0;
  const open = () => {
    const bar = body.querySelector(`.bar:not(.assist)[data-id="${id}"]`);
    if (!bar) {
      if (++tries < 180) requestAnimationFrame(open);
      return;
    }
    const row = bar.parentElement;
    const input = document.createElement("input");
    input.type = "text";
    input.className = "tl-rename";
    input.value = name;
    input.setAttribute("aria-label", dragWord(bar, LW.newName));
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
      if (keep && value.trim() && value !== name) send?.(`rename:${id}:${value}`);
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

/** Hands a command back to C# after the next frame has been painted (a big edit's off-screen catch-up). */
export function localNow() {
  const now = new Date();
  return now.getTime() - now.getTimezoneOffset() * 60000;
}

// 0.7.0 part 2: the page's offset from UTC, in minutes, at a UTC time (ms since 1970): for times read from and written to files.
export function localOffset(utcMs) {
  return -new Date(utcMs).getTimezoneOffset();
}

// 0.9.2: for the timeline with data-tl key; if another is attached by then, the command waits for this one's turn (its
// C# answer draws on whichever timeline is attached), so it is never lost and never lands on the other.
export function afterPaint(key, cmd) {
  if (!hasPage) return; // no page (prerender, server render)
  requestAnimationFrame(() => setTimeout(() => {
    const e = entryOf(key);
    if (!e) return;
    const [v, t] = e;
    if (v === current) { command?.(cmd); return; }
    (t.later ??= new Set()).add(cmd);
  }, 0));
}

export function scrollTo(key, left, top, smooth) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.2: the timeline named, attached or not.
  const v = entryOf(key)?.[0];
  if (!v) return;
  // 0.8.0 part 2: asked before the content has its width (a sync placing a timeline as it mounts), the browser would stop
  // short at 0: try again once it is laid out.
  if (left > v.scrollWidth - v.clientWidth + 1) {
    requestAnimationFrame(() => v.isConnected && v.scrollTo({ left, top, behavior: "instant" }));
    return;
  }
  v.scrollTo({ left, top, behavior: smooth && !still(v) ? "smooth" : "instant" });
}

/**
 * The drawn length of one of C#'s line paths (M, L and Q commands with whole-pixel, axis-aligned legs),
 * counted from its numbers: getTotalLength() on a long chain costs a frame, this costs nothing. Each
 * rounded corner counts as its two legs, a little long, which only starts the stroke a little later.
 */
function pathLength(d) {
  let length = 0, x = 0, y = 0;
  const re = /([MLQ])(-?[\d.]+),(-?[\d.]+)(?: (-?[\d.]+),(-?[\d.]+))?/g;
  for (let m; (m = re.exec(d)); ) {
    const q = m[1] === "Q";
    const nx = Number(q ? m[4] : m[2]), ny = Number(q ? m[5] : m[3]);
    if (m[1] !== "M") length += Math.abs(nx - x) + Math.abs(ny - y);
    x = nx;
    y = ny;
  }
  return length;
}

/** Strokes a path from its start, as if drawn: the selected event's dependency lines. */
function drawIn(path) {
  const length = pathLength(path.getAttribute("d") ?? "");
  if (!length) return;
  path.animate(
    [{ strokeDasharray: `${length}`, strokeDashoffset: `${length}` }, { strokeDasharray: `${length}`, strokeDashoffset: "0" }],
    { duration: Math.min(800, 280 + length / 3), easing: "ease-out" });
}

// ---- the hover card ---------------------------------------------------------------------------------

/**
 * Tell C# which event is hovered (its Hovered signal), once the pointer rests a moment: in Focus mode it draws that
 * event's chain, so soon; otherwise only the host reads it, so after the rest the hover card waits for.
 */
function hoverLines(bar) {
  clearTimeout(hoverTimer);
  const id = bar?.dataset.id ?? null;
  if (id === hoverSent || !command) return;
  // Soon in Focus mode (its chain is drawn) and for OnEventHover; otherwise after the rest the hover card waits for.
  const soon = currentBody?.dataset.deps === "focus" || hookFlags.includes("h");
  hoverTimer = setTimeout(() => {
    hoverSent = id;
    command?.(`hover:${id ?? -1}:${lastClient.x.toFixed(1)}:${lastClient.y.toFixed(1)}`);
  }, soon ? (id ? 60 : 160) : 400);
}

/** The range kept in Report mode goes (and C# hears of it when `tell`: OnUnselect). */
function dropKept(tell) {
  const k = kept;
  kept = null;
  k?.remove();
  if (tell && k) command?.("h:unsel");
}

/**
 * 0.7.0: C#'s answer for the callbacks: "ok" or "no" while a range is drawn or a drag starts, "clear" when the kept range
 * goes, "vr" when the scale changed (the visible range is reported once it settles).
 */
export function hookSay(key, what) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: for the timeline with data-tl key. "vr" (its scale changed) and "clear" (its kept range goes) may come from
  // code while another timeline is attached; "ok" and "no" answer a gesture, so they are only ever for the attached one.
  const s = stateOf(key);
  if (!s) return;
  if (what === "vr") { if (s.active) settleView?.(); else s.t.settle?.(); return; }
  if (!s.active) return; // nothing is kept or asked on a timeline that is not attached (they go when it is left)
  hookAnswer = what;
  if (what === "clear") dropKept(false);
}

let settleView = null; // restarts the visible range's settle timer (only with OnVisibleRangeChanged)

function hover(e) {
  if (!fx) return;
  lastClient = { x: e.clientX, y: e.clientY };
  if (e.target === fx.handle || e.target === fx.handleStart) return; // moving onto a handle keeps the bar it belongs to
  const bar = e.target.closest?.(".bar");
  if (bar === fx.hovered) return;
  siblingsOf(fx.hovered, false);
  fx.hovered = bar;
  siblingsOf(bar, true);
  hoverLines(bar);
  placeHandle();
  clearTimeout(cardTimer);
  if (!bar) {
    hideCard();
    return;
  }
  // At once if a card is already open (moving along a row), after a short rest otherwise.
  const open = fx.card.classList.contains("open");
  cardTimer = setTimeout(() => showCard(bar), open ? 0 : 380);
}

/** An event on several rows: hovering one of its bars outlines the others. */
function siblingsOf(bar, on) {
  if (!bar?.classList.contains("multi") || !currentBody) return;
  for (const b of currentBody.querySelectorAll(`.bar[data-id="${bar.dataset.id}"]`)) {
    if (b !== bar) b.classList.toggle("sibling", on);
  }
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
  // Below the bar, or above it if there is no room; kept inside the chart (clear of the names column, which is drawn
  // over it: 0.7.0 part 2, a phone's narrow chart cut the card there) and inside the window.
  // 0.7.0 part 3: as drawn (a mirrored viewport has its names column on the right).
  const r = visualRect(bar);
  const vp = current && visualRect(current);
  const paneEl = current?.querySelector(".tl-labels");
  const pane = paneEl && visualRect(paneEl);
  const rtl = !!rtlOf(bar);
  const minX = Math.max(8, rtl ? (vp?.left ?? 0) + 6 : pane ? pane.right + 6 : (vp?.left ?? 0) + 6);
  const maxX = Math.min(innerWidth - 8, rtl && pane ? pane.left - 6 : vp ? vp.right - 6 : innerWidth - 8);
  card.style.maxWidth = maxX - minX < 320 ? `${Math.max(160, Math.round(maxX - minX))}px` : "";
  card.style.minWidth = maxX - minX < 200 ? "0" : "";
  const w = card.offsetWidth, h = card.offsetHeight;
  // A finger: clear of the link dots when they sit under the bar, and of the selected bar's handles.
  const gap = touchUI ? (card.dataset.room === "below" ? 44 : 14) : 8;
  const below = r.bottom + gap + h <= innerHeight;
  placeLeft(card, Math.max(minX, Math.min(Math.max(rtl ? r.right - w : r.left, minX), maxX - w)));
  card.style.top = `${Math.round(below ? r.bottom + gap : Math.max(8, r.top - h - (touchUI ? 44 : 8)))}px`;
  card.dataset.side = below ? "below" : "above";
  card.classList.add("open");
}

function hideCard() {
  clearTimeout(cardTimer);
  if (!fx) return;
  siblingsOf(fx.hovered, false);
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
  const at = (x) => whenText(msAt(x, pph), currentBody);
  fx.pill.textContent = dragWord(currentBody, 5, `${at(left)} – ${at(left + width).replace(/^\w+ \d+ \w+ /, "")}`);
  placeLeft(fx.pill, Math.min((e.visualX ?? e.clientX) + 14, innerWidth - fx.pill.offsetWidth - 8));
  fx.pill.style.top = `${Math.round(e.clientY + 18)}px`;
  fx.pill.classList.add("open");
}

/** The resource under the pointer: its name in the time pill, its row picked out. */
/**
 * 0.7.0 part 2: a finger's drag sticks to an edge of another bar on the row under it only within MAGNET px, so that a bar
 * can be laid end to end with a neighbour; a little further and it moves on freely (an overlap is as easy as with a mouse).
 * The row's edges are read once each time the row under the finger changes.
 */
const MAGNET = 6;
function magnet(d, dx) {
  const key = d.target?.dataset.key ?? null;
  if (key !== d.edgesKey) {
    d.edgesKey = key;
    d.edges = [];
    const row = key !== null && currentBody ? currentBody.querySelector(`.tl-row[data-key="${key}"]`) : null;
    if (row) {
      for (const b of row.querySelectorAll(".bar")) {
        if (b === d.bar || d.others.includes(b) || b.dataset.id === d.id) continue;
        const l = parseFloat(b.style.left) || 0;
        d.edges.push(l, l + b.offsetWidth);
      }
    }
  }
  const l = d.left + dx, r = l + d.width;
  let best = MAGNET + 1, fix = 0;
  for (const x of d.edges) {
    if (Math.abs(x - l) < best) { best = Math.abs(x - l); fix = x - l; }
    if (Math.abs(x - r) < best) { best = Math.abs(x - r); fix = x - r; }
  }
  return best <= MAGNET ? dx + fix : dx;
}

function dropTarget(d, clientY) {
  const v = current.getBoundingClientRect();
  const label = document.elementsFromPoint(v.left + 12, clientY).find((el) => el.classList?.contains("tl-row-label"));
  if (label === d.target) return;
  d.target?.classList.remove("drop-target");
  d.target = label ?? null;
  label?.classList.add("drop-target");
}

// 0.7.0: the limits' numbers ("a,b,c,d" from a data attribute), parsed once per value: no allocation while scrolling.
function numbersOf() {
  let last = "", nums = [];
  return (text) => {
    if (text !== last) { last = text; nums = text.split(",").map(Number); }
    return nums;
  };
}
const validOf = numbersOf(), foldOf = numbersOf();

/**
 * 0.7.0: the time (UTC ms, as fx.origin) at body x. On a folded axis (data-fold "dow,mask,from,to": the origin's weekday,
 * the hidden days as bits by weekday, the visible hours) as C#'s RangeLimits works it out: hours fold at 6 px an hour and
 * closer, stretched over the day's width; hidden days have no width.
 */
// 0.7.0 part 3: the viewport's data-loc: "zone|head|dir|lang|clock|drag words..." (TimelineModel.LocAttr), split once per change.
const locParts = new WeakMap();
function locOf(vp) {
  const text = vp?.dataset.loc ?? "";
  let p = vp && locParts.get(vp);
  if (!p || p.text !== text) { p = { text, parts: text.split("|") }; if (vp) locParts.set(vp, p); }
  return p.parts;
}
// The header's height (52 px; 74 with a second zone's row).
function headOf(vp) {
  return Number(locOf(vp)[1]) || 52;
}

function msAt(x, pph) {
  const origin = fx?.origin ?? 0;
  const fold = currentBody?.dataset.fold;
  if (!fold) return origin + (x / pph) * 3600e3;
  const [dow0, mask, from, to] = foldOf(fold);
  const h0 = pph >= 6 ? from : 0, span = pph >= 6 ? to - from : 24;
  let perWeek = 0;
  for (let r = 0; r < 7; r++) if (!((mask >> ((dow0 + r) % 7)) & 1)) perWeek++;
  // Every day that shows is 24 hours wide, its visible hours stretched over it.
  const hours = x / pph, k = Math.floor(hours / 24), within = ((hours - k * 24) * span) / 24;
  const week = Math.floor(k / perWeek);
  let n = k - week * perWeek, r = 0;
  for (; r < 7; r++) if (!((mask >> ((dow0 + r) % 7)) & 1) && n-- === 0) break;
  return origin + ((week * 7 + r) * 24 + h0 + within) * 3600e3;
}

const timeFormat = new Intl.DateTimeFormat("en-GB", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", timeZone: "UTC" });
// 0.7.0 part 3: a schedule of UTC instants shown in a zone (the viewport's data-zone): the same text in that zone.
const zoneFormats = new Map();
// 0.7.0 part 3: and in the timeline's language and clock (data-words: "de|24|..."), by the browser's Intl.
function whenText(ms, el) {
  const [zone, , , lang, clock] = locOf(el?.closest(".tl-viewport"));
  let f = timeFormat;
  if (zone || (lang && lang !== "en") || clock === "12") {
    const key = `${zone}|${lang}|${clock}`;
    f = zoneFormats.get(key);
    if (!f) {
      try {
        f = new Intl.DateTimeFormat(lang && lang !== "en" ? lang : "en-GB", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit", hour12: clock === "12", timeZone: zone || "UTC" });
      } catch {
        f = timeFormat;
      }
      zoneFormats.set(key, f);
    }
  }
  return f.format(new Date(ms)).replace(",", "");
}
// The words this file draws (TimelineText.DragNotBefore to MinimapLabel, in data-loc after its first five parts), {0} and {1}
// filled in; English while the viewport has none.
const ENGLISH = ["Not before {0}", "Pin at {0}", "Starts {0}, same end", "Ends {0}", "Part {0} starts {1}", "New event · {0}",
  "Drag to another event to make it wait for this one (drop on its left half: its start; right half: its finish)",
  "Drag to another event to tie it to this one's start", "New name", "Would loop", "Already linked",
  "From the start: drop on an event's start or finish half", "From the finish: drop on an event's start or finish half",
  "finish to start", "start to start", "finish to finish", "start to finish", "Visible time: Left and Right pan, Shift further, + and - zoom"];
const LW = { handle: 6, handleStart: 7, newName: 8, wouldLoop: 9, linked: 10, fromStart: 11, fromFinish: 12, linkName: 13, minimap: 17 };
function dragWord(el, i, a = "", b = "") {
  const w = locOf(el?.closest?.(".tl-viewport") ?? current);
  return (w[i + 5] ?? ENGLISH[i]).replace("{0}", a).replace("{1}", b);
}
// The words set once on elements of this file, again after SetLocale.
function relabel(viewport) {
  if (fx && viewport === current) {
    fx.handle.title = dragWord(viewport, LW.handle);
    fx.handleStart.title = dragWord(viewport, LW.handleStart);
  }
  const frame = viewport.querySelector(".tl-minimap-frame");
  if (frame) frame.setAttribute("aria-label", dragWord(viewport, LW.minimap));
}

/** Beside the pointer: when the bar would start (or end, resizing), and where. */
function dragTime(d, e) {
  if (!fx) return;
  const pph = Number(currentBody.dataset.pxPerHour);
  const x = d.mode === "resize" ? d.left + Math.max(4, d.width + d.dx) : d.mode === "seg" ? d.left + d.seg.offsetLeft + d.dx : d.left + d.dx;
  const when = whenText(msAt(x, pph), currentBody);
  const where = d.mode === "move" ? d.target?.querySelector(".tl-row-name")?.textContent : null;
  fx.pill.textContent = d.mode === "seg" ? dragWord(currentBody, 4, String(Number(d.seg.dataset.seg) + 1), when) : d.mode === "move" ? dragWord(currentBody, d.alt ? 1 : 0, when) + (where ? " · " + where : "") : d.mode === "start" ? dragWord(currentBody, 2, when) : dragWord(currentBody, 3, when);
  placeLeft(fx.pill, Math.min((e.visualX ?? e.clientX) + 14, innerWidth - fx.pill.offsetWidth - 8));
  fx.pill.style.top = `${Math.round(e.clientY + 18)}px`;
  fx.pill.classList.add("open");
}

function endDragFx(d) {
  d.target?.classList.remove("drop-target");
  d.over?.classList.remove("link-ok", "link-bad", "link-s", "link-f");
  if (d.mode === "link") linkInfo = null;
  if (!fx) return;
  fx.pill.classList.remove("open", "warn");
  fx.guide.classList.remove("open");
  fx.box.classList.remove("open");
  fx.ghost?.remove();
  fx.ghost = null;
  d.ghost?.remove();
  fx.area?.remove();
  fx.area = null;
}

/** 0.7.0: while a bar with an area (ConstrainTo) is dragged: "x,y,w,h;..." tinted, the rest of x0..x1 (body px) dimmed. */
export function areaShow(rects, x0, x1, height) {
  if (!hasPage) return; // no page (prerender, server render)
  if (!fx) return;
  fx.area?.remove();
  const ns = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(ns, "svg");
  svg.setAttribute("class", "tl-area");
  svg.setAttribute("width", String(Math.max(0, x1 - x0)));
  svg.setAttribute("height", String(height));
  svg.style.left = `${x0}px`;
  let inside = "";
  for (const r of rects ? rects.split(";") : []) {
    const [x, y, w, h] = r.split(",").map(Number);
    inside += `M${x - x0} ${y}h${w}v${h}h${-w}z`;
  }
  const dim = document.createElementNS(ns, "path");
  dim.setAttribute("class", "tl-area-out");
  dim.setAttribute("fill-rule", "evenodd");
  dim.setAttribute("d", `M0 0H${x1 - x0}V${height}H0z${inside}`);
  const ok = document.createElementNS(ns, "path");
  ok.setAttribute("class", "tl-area-in");
  ok.setAttribute("d", inside || "M0 0");
  svg.append(dim, ok);
  fx.layer.prepend(svg);
  fx.area = svg;
}

// ---- the link handle, linking, progress, the selection box ------------------------------------------

/** Where the link handle may show: a bar on screen, editable, at Days or Hours zoom. */
function handleBar() {
  const body = currentBody;
  if (!fx || !body || body.dataset.readonly === "true" || Number(body.dataset.pxPerHour) < 6) return null;
  const hovered = fx.hovered?.isConnected && body.contains(fx.hovered) ? fx.hovered : null;
  return hovered ?? body.querySelector(".bar.primary");
}

/** The link handle beside the right end of the hovered (else the selected) bar, or hidden. */
function placeHandle() {
  if (!fx) return;
  if (touchUI) {
    placeTouch();
    return;
  }
  fx.gripStart.classList.remove("open");
  fx.gripEnd.classList.remove("open");
  touched(null);
  const bar = handleBar();
  const h = fx.handle;
  // Weeks zoom (the canvas) has no bar to link from.
  if (!bar || bar.classList.contains("dragging") || overview?.rects?.length) {
    hideHandle();
    return;
  }
  const row = bar.offsetParent;
  // Past a milestone's diamond and its selection ring (which reach past its 14 px box), else 7 px past the end.
  const x = Math.round(bar.offsetLeft + bar.offsetWidth + (bar.classList.contains("milestone") ? 13 : 7));
  const y = Math.round((row?.offsetTop ?? 0) + bar.offsetTop + bar.offsetHeight / 2);
  h.style.transform = `translate(${x}px, ${y}px)`;
  h.dataset.id = bar.dataset.id;
  h.classList.add("open");
  h.classList.remove("touch");
  fx.handleStart.classList.remove("touch");
  const xs = Math.round(bar.offsetLeft - (bar.classList.contains("milestone") ? 13 : 7));
  fx.handleStart.style.transform = `translate(${xs}px, ${y}px)`;
  fx.handleStart.classList.add("open");
}

/** The selected bar a finger last tapped: its siblings outlined and its card open (what hover shows with a mouse). */
function touched(bar) {
  if (!fx || fx.touched === bar) return;
  if (fx.touched && fx.touched.isConnected) siblingsOf(fx.touched, false);
  fx.touched = bar;
  if (bar) siblingsOf(bar, true);
  else fx.card.classList.remove("open");
}

/**
 * Touch: on the selected bar, a resize handle at each end and the two link dots, each with a 44 px hit area, placed so
 * none covers another (the dots above the bar, or below it on the top row; on a narrow bar spread apart about its
 * middle), and its card.
 */
function placeTouch() {
  const body = currentBody;
  const bar = body?.querySelector(".bar.primary");
  const ok = bar && !bar.classList.contains("dragging") && !(overview?.rects?.length) && Number(body.dataset.pxPerHour) >= 6;
  if (!ok) {
    hideHandle();
    touched(null);
    return;
  }
  const editable = body.dataset.readonly !== "true";
  const row = bar.offsetParent;
  const top = (row?.offsetTop ?? 0) + bar.offsetTop;
  const left = bar.offsetLeft, width = bar.offsetWidth, right = left + width, mid = Math.round(top + bar.offsetHeight / 2);
  const milestone = bar.classList.contains("milestone");
  // The grips: just outside each end (their hit areas reach outward, so the bar's middle stays free).
  for (const [g, x, lock] of [[fx.gripStart, left, "lock-s"], [fx.gripEnd, right, "lock-e"]]) {
    g.style.transform = `translate(${Math.round(x)}px, ${mid}px)`;
    g.classList.toggle("open", editable && !milestone && !bar.classList.contains(lock)); // 0.7.0: no handle on a locked edge
  }
  // The dots: above the bar, or below it when the header would cover them.
  const vp = current;
  const roomAbove = top - (vp?.scrollTop ?? 0) > 44;
  const y = Math.round(roomAbove ? top - 20 : top + bar.offsetHeight + 20);
  const narrow = width < 104;
  const centre = left + width / 2;
  const xs = Math.round(narrow ? centre - 28 : left + 10), xe = Math.round(narrow ? centre + 28 : right - 10);
  fx.handle.style.transform = `translate(${xe}px, ${y}px)`;
  fx.handleStart.style.transform = `translate(${xs}px, ${y}px)`;
  fx.handle.dataset.id = bar.dataset.id;
  fx.handle.classList.toggle("open", editable);
  fx.handleStart.classList.toggle("open", editable);
  fx.handle.classList.add("touch");
  fx.handleStart.classList.add("touch");
  fx.card.dataset.room = roomAbove ? "" : "below";
  touched(bar);
  showCard(bar);
}

function hideHandle() {
  if (!fx) return;
  fx.gripStart.classList.remove("open");
  fx.gripEnd.classList.remove("open");
  fx.handle.classList.remove("open");
  fx.handleStart.classList.remove("open");
  delete fx.handle.dataset.id;
}

/** After C# may have re-rendered the selected bar: put the handle back beside it, next frame. */
function refreshHandle() {
  requestAnimationFrame(placeHandle);
}

/** From C#, when a link is picked up: the events it may not reach (it would loop) and those already linked. */
export function linkTargets(text) {
  if (!hasPage) return; // no page (prerender, server render)
  const [loop = "", linked = ""] = text.split("|");
  const ids = (s) => new Set(s.split(",").filter(Boolean));
  linkInfo = { loop: ids(loop), linked: ids(linked) };
}

/** "x,y" in client pixels of a point in body pixels. */
export function clientPoint(x, y) {
  if (!hasPage) return ""; // no page (prerender, server render)
  const b = currentBody?.getBoundingClientRect();
  return b ? `${(b.left + x).toFixed(1)},${(b.top + y).toFixed(1)}` : "0,0";
}

// The side a link leaves from and the side it reaches ("f" finish, "s" start), in DependencyType's order.
const LINK_TYPES = ["fs", "ss", "ff", "sf"];
const LINK_CODES = ["FS", "SS", "FF", "SF"];

/** A link being drawn: a straight line to the pointer, and the bar under it outlined as a target or a refusal. */
function linkMove(d, e, p) {
  if (!fx) return;
  hideHandle();
  const line = fx.line;
  line.setAttribute("x1", Math.round(d.x0));
  line.setAttribute("y1", Math.round(d.y0));
  line.setAttribute("x2", Math.round(p.x));
  line.setAttribute("y2", Math.round(p.y));
  fx.guide.classList.add("open");
  const under = document.elementFromPoint(e.clientX, e.clientY)?.closest?.(".bar");
  const bar = under && currentBody.contains(under) && under.dataset.id !== d.id ? under : null;
  // The target's left half is its start, the right half its finish: with the side the drag left from, the type.
  let to = "s";
  if (bar) {
    const r = bar.getBoundingClientRect();
    to = e.clientX < r.left + r.width / 2 ? "s" : "f";
  }
  const type = LINK_TYPES.indexOf(d.from + to);
  if (bar !== d.over || type !== d.type) {
    d.over?.classList.remove("link-ok", "link-bad", "link-s", "link-f");
    d.over = bar;
    d.type = type;
    const id = bar?.dataset.id;
    const loops = !!id && !!linkInfo?.loop.has(id);
    const linked = !!id && !!linkInfo?.linked.has(id);
    d.ok = !!bar && !loops && !linked;
    d.why = loops ? dragWord(bar, LW.wouldLoop) : linked ? dragWord(bar, LW.linked) : "";
    bar?.classList.add(d.ok ? "link-ok" : "link-bad", `link-${to}`);
  }
  const pill = fx.pill;
  if (d.over && !d.ok) {
    pill.textContent = d.why;
    pill.classList.add("open", "warn");
  } else {
    const code = LINK_CODES[d.type];
    pill.textContent = d.over ? `${code} · ${dragWord(d.over, LW.linkName + d.type)} · ${d.over.getAttribute("aria-label")}` : dragWord(current, d.from === "s" ? LW.fromStart : LW.fromFinish);
    pill.dataset.type = d.over ? code : "";
    pill.classList.add("open");
    pill.classList.remove("warn");
  }
  placeLeft(pill, Math.min((e.visualX ?? e.clientX) + 14, innerWidth - pill.offsetWidth - 8));
  pill.style.top = `${Math.round(e.clientY + 18)}px`;
}

/** The progress grip dragged: the done part follows in 5% steps; C# hears the value on release. */
function progressMove(d, e) {
  if (!fx) return;
  const value = Math.max(0, Math.min(1, Math.round(((e.clientX - d.rect.left) / Math.max(1, d.rect.width)) * 20) / 20));
  d.value = value;
  const pct = `${Math.round(value * 100)}%`;
  d.bar.classList.add("progressing");
  d.bar.style.setProperty("--tl-drag-done", pct);
  if (d.grip?.isConnected) d.grip.style.left = pct;
  fx.pill.textContent = `${pct} done`;
  placeLeft(fx.pill, Math.min((e.visualX ?? e.clientX) + 14, innerWidth - fx.pill.offsetWidth - 8));
  fx.pill.style.top = `${Math.round(e.clientY + 18)}px`;
  fx.pill.classList.add("open");
}

/** Shift+drag on empty space: the selection box. */
function band(d, p) {
  if (!fx) return;
  const box = fx.box;
  box.style.left = `${Math.round(Math.min(d.x0, p.x))}px`;
  box.style.top = `${Math.round(Math.min(d.y0, p.y))}px`;
  box.style.width = `${Math.round(Math.abs(p.x - d.x0))}px`;
  box.style.height = `${Math.round(Math.abs(p.y - d.y0))}px`;
  box.classList.add("open");
}

// ---- the Weeks-zoom canvas -----------------------------------------------------------------------
//
// Zoomed out, a thousand bars are too small to drag or read, and as elements they cost frames while
// scrolling. C# hands over one flat array per change of the rendered window (x, y, width, flags, id per
// bar, in body pixels); this keeps one canvas over the visible part of the body and redraws it on each
// scroll, which for a thousand rectangles is well under a millisecond. Six numbers per bar: x, y, width,
// height (0: the density's), flags, id.

let overview = null;
let currentBody = null;
const FLAG_CONFLICT = 8, FLAG_DIM = 16, FLAG_CRITICAL = 32, FLAG_SELECTED = 64, FLAG_MILESTONE = 128, DONE_SHIFT = 8;
const FLAG_PINNED = 1 << 16, FLAG_RULE = 1 << 17, FLAG_LATE = 1 << 18;

/** The --tl-* colours as resolved on the timeline (they may come from a page theme, light or dark). */
function overviewColours(host) {
  const css = getComputedStyle(host);
  const colour = (name) => css.getPropertyValue(name).trim();
  return {
    steps: [0, 1, 2, 3, 4, 5, 6, 7].map((i) => colour(`--tl-step-${i}`)),
    conflict: colour("--tl-conflict"),
    done: colour("--tl-solid-done"),
    critical: colour("--tl-critical"),
    text: colour("--tl-ring") || colour("--tl-text"),
  };
}

export function overviewAttach(host, labelWidth, headerHeight) {
  if (!hasPage) return; // no page (prerender, server render)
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
  // Switching zoom: the bar the link handle was beside may be gone (Weeks draws no bar elements).
  refreshHandle();
}

export function overviewSet(key, rects) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.2: for a timeline not attached now, kept on its entry and drawn when it is.
  const e = entryOf(key);
  if (e && e[0] !== current) {
    const t = e[1];
    if (t.overview) t.overview.rects = rects; else t.overview = { rects };
    return;
  }
  if (rects.length) hideHandle();
  if (!overview) {
    overview = { rects }; // attach will pick these up
    return;
  }
  overview.rects = rects;
  // Once per change of the window (not per frame): the page may have switched theme since.
  if (rects.length && overview.host) Object.assign(overview, overviewColours(overview.host));
  drawOverview();
}

// 0.9.3: of the attached timeline, or of another one's own entry (its scroll, while another is attached).
function drawOverview(o = overview, vp = current, body = currentBody) {
  if (!o?.ctx || !vp) return;
  if (!o.rects.length) {
    o.host.style.display = "none";
    return;
  }
  const t0 = performance.now();
  const left = vp.scrollLeft, top = vp.scrollTop;
  // The grid pane can be resized: its width is the viewport's --tl-grid-width.
  o.labelWidth = parseFloat(vp.style.getPropertyValue("--tl-grid-width")) || o.labelWidth;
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
  const barHeight = Number(body?.dataset.barHeight) || 24;
  let drawn = 0, diamonds = 0, done = 0, merged = 0;
  // Bars under a pixel wide (far out) are not drawn one by one: each adds to its pixel column in its lane,
  // and the columns are drawn once, darker where more bars share them. The work stays O(pixels).
  const columns = o.columns ?? (o.columns = new Map());
  columns.clear();
  for (let i = 0; i < r.length; i += 6) {
    const x = r[i], y = r[i + 1], bw = r[i + 2], bh = r[i + 3] || barHeight, flags = r[i + 4];
    if (x - bh > left + w || x + bw + bh < left || y > top + h || y + bh < top) continue;
    drawn++;
    if (bw < 1 && !(flags & FLAG_MILESTONE)) {
      const key = y * 64 + bh;
      let lane = columns.get(key);
      if (!lane) columns.set(key, (lane = { y, bh, count: new Float32Array(Math.ceil(w) + 2), colour: new Uint8Array(Math.ceil(w) + 2) }));
      // The share of each pixel the bar covers, so a pixel full of short bars reads as full.
      const px = Math.floor(x - left), at = px + 1;
      if (at >= 0 && at < lane.count.length) {
        lane.count[at] += Math.max(bw, 0.05);
        lane.colour[at] = flags & 7 | (flags & FLAG_CONFLICT ? 8 : 0) | (flags & FLAG_DIM ? 16 : 0);
      }
      merged++;
      continue;
    }
    ctx.globalAlpha = flags & FLAG_DIM ? 0.28 : 1;
    ctx.fillStyle = o.steps[flags & 7];
    if (flags & FLAG_MILESTONE) {
      // A diamond at its instant, as on the bars.
      const s = Math.max(4, Math.round(bh * 0.32)), cy = y + bh / 2;
      ctx.beginPath();
      ctx.moveTo(x, cy - s);
      ctx.lineTo(x + s, cy);
      ctx.lineTo(x, cy + s);
      ctx.lineTo(x - s, cy);
      ctx.closePath();
      ctx.fill();
      if (flags & (FLAG_CRITICAL | FLAG_SELECTED)) {
        ctx.globalAlpha = 1;
        ctx.lineWidth = 2;
        ctx.strokeStyle = flags & FLAG_SELECTED ? o.text : o.critical;
        ctx.stroke();
      }
      ctx.globalAlpha = 1;
      diamonds++;
      continue;
    }
    ctx.fillRect(x, y, bw, bh);
    const pct = (flags >> DONE_SHIFT) & 127;
    if (pct > 0) {
      // How much is done: a darker left part.
      ctx.fillStyle = o.done;
      ctx.fillRect(x, y, Math.max(1, Math.round((bw * pct) / 100)), bh);
      done++;
    }
    if (flags & FLAG_CONFLICT && bw >= 4) {
      // A small notch at the top-right corner, as on the bars.
      ctx.fillStyle = o.conflict;
      const n = Math.min(6, bw, bh);
      ctx.beginPath();
      ctx.moveTo(x + bw - n, y);
      ctx.lineTo(x + bw, y);
      ctx.lineTo(x + bw, y + n);
      ctx.fill();
    }
    if (flags & (FLAG_RULE | FLAG_LATE) && bw >= 6) {
      // A date rule not met: its start edge in the conflict colour; a deadline missed: its end edge.
      ctx.fillStyle = o.conflict;
      if (flags & FLAG_RULE) ctx.fillRect(x, y, 2, bh);
      if (flags & FLAG_LATE) ctx.fillRect(x + bw - 2, y, 2, bh);
    }
    ctx.globalAlpha = 1;
    if (flags & FLAG_PINNED && bw >= 6) {
      // Pinned: a dot on its start, as on the bars.
      ctx.fillStyle = o.text;
      ctx.fillRect(x - 2, y - 2, 4, 4);
    }
    if (flags & (FLAG_CRITICAL | FLAG_SELECTED)) {
      ctx.lineWidth = 2;
      ctx.strokeStyle = flags & FLAG_SELECTED ? o.text : o.critical;
      ctx.strokeRect(x - 1, y - 1, bw + 2, bh + 2);
    }
  }
  for (const lane of columns.values()) {
    const { count, colour } = lane;
    for (let i = 0; i < count.length; i++) {
      const c = count[i];
      if (!c) continue;
      const flags = colour[i];
      ctx.globalAlpha = (flags & 16 ? 0.28 : 1) * Math.min(1, 0.45 + 0.55 * c);
      ctx.fillStyle = flags & 8 ? o.conflict : o.steps[flags & 7];
      ctx.fillRect(left + i - 1, lane.y, 1, lane.bh);
    }
  }
  ctx.globalAlpha = 1;
  if (vp !== current) return; // the counters are the attached timeline's
  perf.overviewMerged = merged;
  perf.overviewBars = drawn;
  perf.overviewDiamondsSeen = (perf.overviewDiamondsSeen ?? 0) + diamonds;
  perf.overviewDoneSeen = (perf.overviewDoneSeen ?? 0) + done;
  perf.overviewDrawMs = performance.now() - t0;
}

/** The id of the bar under a pointer event on the canvas, topmost (last drawn) first; null if none. */
function overviewHit(e) {
  const b = currentBody.getBoundingClientRect();
  const x = e.clientX - b.left, y = e.clientY - b.top;
  const r = overview.rects;
  const barHeight = Number(currentBody.dataset.barHeight) || 24;
  for (let i = r.length - 6; i >= 0; i -= 6) {
    const half = r[i + 4] & FLAG_MILESTONE ? 6 : 0;
    if (x >= r[i] - half && x <= r[i] + Math.max(r[i + 2], 4) + half && y >= r[i + 1] && y <= r[i + 1] + (r[i + 3] || barHeight)) return r[i + 5];
  }
  return null;
}

/** After a zoom: keep the same moment in the middle of the screen. */
export function scrollToLeft(key, left) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: the timeline with data-tl key (a zoom from a host's button may be for one that is not attached).
  const s = stateOf(key);
  if (!s) return;
  s.v.scrollLeft = left;
  minimapPlace(s.mini, s.v, s.body, s.command);
}

/**
 * A glide to a scale and a left edge (ZoomToFit, ZoomToRange): one step a frame for `ms`, the scale eased on
 * a log scale so each frame zooms by the same factor, the left edge in hours eased with it. C# renders
 * each step ("glide:<px an hour>:<left hours>"); under reduced motion there is one step, the last.
 */
// 0.9.3: on the timeline with data-tl key, attached or not; its glide is its own (a switch does not stop it, its detach does).
export function glide(key, scale, leftHours, ms) {
  if (!hasPage) return; // no page (prerender, server render)
  const st = stateOf(key);
  if (!st) return;
  const vp = st.v, body = st.body, send = st.command, t = st.t;
  cancelAnimationFrame(t.glideFrame ?? 0);
  const s0 = Number(body.dataset.pxPerHour) || scale;
  const l0 = vp.scrollLeft / s0;
  const t0 = performance.now();
  const duration = still(vp) ? 0 : ms;
  vp.classList.add("tl-zooming");
  const step = (now) => {
    if (!timelines.has(vp)) return;
    const k = duration > 0 ? Math.min(1, (now - t0) / duration) : 1;
    const e = 1 - Math.pow(1 - k, 3);
    const s = k >= 1 ? scale : s0 * Math.pow(scale / s0, e);
    const l = k >= 1 ? leftHours : l0 + (leftHours - l0) * e;
    send(`glide:${s}:${l}`);
    if (k < 1) t.glideFrame = requestAnimationFrame(step);
    else { t.glideFrame = 0; vp.classList.remove("tl-zooming"); if (vp === current) refreshHandle(); }
  };
  t.glideFrame = requestAnimationFrame(step);
}

// ---- the minimap --------------------------------------------------------------------------------------
//
// A strip under the timeline with the whole axis on one canvas: per pixel, how many events run then
// (C# works the numbers out once per change of the schedule, debounced to a frame), the over-booked
// part on top in the conflict colour, the ranges as tints, hairlines for now and the end. The visible
// window is a frame over it: dragging the frame pans (scrollLeft, per frame, here), dragging an edge
// zooms (C# hears once a frame), a click elsewhere centres the view there, the wheel pans; the frame is a
// slider for the keyboard (Left and Right pan, Shift further, + and - zoom).

let mini = null;

/** The --tl-* colours the minimap draws with, read when it draws (rarely), so a theme switch is followed. */
function minimapColours(host) {
  const css = getComputedStyle(host);
  const colour = (name) => css.getPropertyValue(name).trim();
  return {
    bg: colour("--tl-minimap-bg"),
    fill: colour("--tl-minimap-fill"),
    over: colour("--tl-minimap-over"),
    now: colour("--tl-now"),
    end: colour("--tl-accent"),
    ranges: ["neutral", "accent", "warning", "danger"].map((t) => colour(`--tl-range-${t}-hatch`)),
    out: colour("--tl-out-of-range"),
  };
}

export function minimapAttach(host) {
  if (!hasPage) return; // no page (prerender, server render)
  const vp = current, body = currentBody;
  if (!vp || !body) return;
  const canvas = document.createElement("canvas");
  const frame = document.createElement("div");
  frame.className = "tl-minimap-frame";
  frame.tabIndex = 0;
  frame.setAttribute("role", "slider");
  frame.setAttribute("aria-label", dragWord(host, LW.minimap));
  frame.setAttribute("aria-valuemin", "0");
  frame.setAttribute("aria-valuemax", "100");
  const left = document.createElement("span");
  left.className = "tl-minimap-edge left";
  const right = document.createElement("span");
  right.className = "tl-minimap-edge right";
  frame.append(left, right);
  host.replaceChildren(canvas, frame);
  mini = { host, canvas, ctx: canvas.getContext("2d"), frame, w: 0, h: 0, data: mini?.data ?? null, axis: 1, now: -1, end: -1, ranges: [], drag: null, frameId: 0 };

  const geometry = () => {
    const grid = parseFloat(vp.style.getPropertyValue("--tl-grid-width")) || 220;
    const total = parseFloat(body.style.width) || body.offsetWidth || 1;
    const visible = Math.max(1, vp.clientWidth - grid);
    return { total, visible, pph: Number(body.dataset.pxPerHour) || 1 };
  };
  const stripX = (e) => e.clientX - host.getBoundingClientRect().left;
  const panTo = (scrollLeft) => { vp.scrollLeft = Math.max(0, scrollLeft); };
  const onDown = (e) => {
    if (e.button !== 0 || !mini) return;
    e.preventDefault();
    e.stopPropagation();
    const g = geometry();
    const x = stripX(e);
    const edge = e.target.closest?.(".tl-minimap-edge");
    if (!frame.contains(e.target)) {
      // Elsewhere on the strip: the view centres there, and the drag goes on from there.
      panTo((x / mini.w) * g.total - g.visible / 2);
    }
    frame.focus({ preventScroll: true });
    mini.drag = { mode: edge ? (edge.classList.contains("left") ? "left" : "right") : "pan", x, left: vp.scrollLeft, g, pointer: e.pointerId, next: null };
    host.setPointerCapture(e.pointerId);
    host.classList.add("dragging");
  };
  const apply = () => {
    mini.frameId = 0;
    const d = mini?.drag;
    if (!d || d.next === null) return;
    const dx = d.next - d.x;
    d.next = null;
    const g = d.g;
    if (d.mode === "pan") {
      panTo(d.left + (dx * g.total) / mini.w);
      return;
    }
    // An edge: the window [t0, t1] in hours, the other edge kept; the scale that makes it the visible width.
    const hoursPerPx = g.total / g.pph / mini.w;
    let t0 = d.left / g.pph, t1 = (d.left + g.visible) / g.pph;
    if (d.mode === "left") t0 = Math.min(t1 - g.visible / 480, t0 + dx * hoursPerPx);
    else t1 = Math.max(t0 + g.visible / 480, t1 + dx * hoursPerPx);
    const scale = Math.max(0.055, Math.min(480, g.visible / Math.max(1e-6, t1 - t0)));
    // The left edge keeps the right one where it is; the right edge keeps the left.
    if (d.mode === "left") t0 = Math.max(0, t1 - g.visible / scale);
    perf.minimapZooms = (perf.minimapZooms ?? 0) + 1;
    // On a folded axis C# takes a time: the one at that x now.
    if (currentBody?.dataset.fold) t0 = (msAt(t0 * g.pph, g.pph) - (fx?.origin ?? 0)) / 3600e3;
    command?.(`glide:${scale}:${t0}`);
  };
  const onMove = (e) => {
    const d = mini?.drag;
    if (!d || e.pointerId !== d.pointer) return;
    d.next = stripX(e);
    if (!mini.frameId) mini.frameId = requestAnimationFrame(apply);
  };
  const onUp = (e) => {
    const d = mini?.drag;
    if (!d || e.pointerId !== d.pointer) return;
    if (d.next !== null) { cancelAnimationFrame(mini.frameId); apply(); }
    mini.drag = null;
    host.classList.remove("dragging");
    refreshHandle();
  };
  const onWheel = (e) => {
    e.preventDefault();
    e.stopPropagation();
    const g = geometry();
    const delta = (Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.deltaY) * (e.deltaMode === 1 ? 33 : 1);
    panTo(vp.scrollLeft + (delta / 100) * g.visible * 0.15);
  };
  const onKey = (e) => {
    const g = geometry();
    let handled = true;
    switch (sideKey(vp, e.key)) {
      case "ArrowLeft": panTo(vp.scrollLeft - g.visible * (e.shiftKey ? 0.5 : 0.1)); break;
      case "ArrowRight": panTo(vp.scrollLeft + g.visible * (e.shiftKey ? 0.5 : 0.1)); break;
      case "Home": panTo(0); break;
      case "End": panTo(g.total); break;
      case "+": case "=": case "-": {
        const r = vp.getBoundingClientRect();
        zoomByHook?.(e.key === "-" ? 1 / 1.5 : 1.5, r.right - g.visible / 2);
        break;
      }
      default: handled = false;
    }
    if (handled) {
      e.preventDefault();
      e.stopPropagation();
    }
  };
  host.addEventListener("pointerdown", W(onDown));
  host.addEventListener("pointermove", W(onMove));
  host.addEventListener("pointerup", W(onUp));
  host.addEventListener("pointercancel", W(onUp));
  host.addEventListener("wheel", W(onWheel), { passive: false });
  frame.addEventListener("keydown", W(onKey));
  detachers.push(() => {
    host.removeEventListener("pointerdown", W(onDown));
    host.removeEventListener("pointermove", W(onMove));
    host.removeEventListener("pointerup", W(onUp));
    host.removeEventListener("pointercancel", W(onUp));
    host.removeEventListener("wheel", W(onWheel));
    frame.removeEventListener("keydown", W(onKey));
  });
  minimapPlace();
}

/** From C#: the density (running, over-booked per bucket), the axis length, now and the end (hours), the ranges. */
export function minimapSet(key, density, axisHours, nowHours, endHours, ranges) {
  if (!hasPage) return; // no page (prerender, server render)
  // 0.9.3: into the minimap of the timeline with data-tl key, drawn there whether it is attached or not.
  const s = stateOf(key);
  if (!s?.mini) return;
  Object.assign(s.mini, { data: density, axis: Math.max(1e-6, axisHours), now: nowHours, end: endHours, ranges });
  minimapDraw(s.mini);
  minimapPlace(s.mini, s.v, s.body, s.command);
}

/** Sizes the strip to the visible body (asking C# for a density of that width) and moves the frame over the visible window. */
function minimapPlace(m = mini, vp = current, body = currentBody, send = command) {
  if (!m || !vp || !body || !m.host.isConnected || m.host.offsetParent === null) return;
  const grid = parseFloat(vp.style.getPropertyValue("--tl-grid-width")) || 220;
  const w = Math.max(0, Math.floor(vp.clientWidth - grid));
  if (w !== m.w) {
    m.w = w;
    m.host.style.width = `${w}px`;
    send?.(`minimap:${w}`);
    minimapDraw(m);
  }
  const total = parseFloat(body.style.width) || body.offsetWidth || 1;
  const visible = Math.max(1, vp.clientWidth - grid);
  const x = (vp.scrollLeft / total) * w;
  const fw = Math.max(8, Math.min(w, (visible / total) * w));
  m.frame.style.transform = `translateX(${Math.round(Math.min(x, w - fw))}px)`;
  m.frame.style.width = `${Math.round(fw)}px`;
  const pph = Number(body.dataset.pxPerHour) || 1;
  const at = (px) => whenText(msAt(px, pph), body);
  const text = `${at(vp.scrollLeft)} – ${at(vp.scrollLeft + visible)}`;
  if (m.frame.getAttribute("aria-valuetext") !== text) {
    m.frame.setAttribute("aria-valuetext", text);
    m.frame.setAttribute("aria-valuenow", String(Math.round((100 * vp.scrollLeft) / Math.max(1, total - visible))));
  }
  if (vp === current) perf.minimapFrame = { x: Math.round(x), w: Math.round(fw), strip: w, text };
}

/** Draws the density, the ranges, now and the end: when the data, the size or the theme changes, never per frame. */
function minimapDraw(m = mini) {
  if (!m?.ctx || !m.data || !m.w) return;
  const t0 = performance.now();
  const dpr = devicePixelRatio || 1;
  const w = m.w, h = m.host.clientHeight || 56;
  if (m.canvas.width !== Math.round(w * dpr) || m.canvas.height !== Math.round(h * dpr)) {
    m.canvas.width = Math.round(w * dpr);
    m.canvas.height = Math.round(h * dpr);
    m.canvas.style.width = `${w}px`;
    m.canvas.style.height = `${h}px`;
  }
  const c = minimapColours(m.host);
  const ctx = m.ctx;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.globalAlpha = 1;
  ctx.fillStyle = c.bg;
  ctx.fillRect(0, 0, w, h);
  const px = (hours) => (hours / m.axis) * w;
  for (let i = 0; i + 2 < m.ranges.length; i += 3) {
    const x0 = px(m.ranges[i]), x1 = px(m.ranges[i + 1]);
    ctx.fillStyle = m.ranges[i + 2] & 8 ? c.out : c.ranges[m.ranges[i + 2] & 3];
    ctx.fillRect(Math.floor(x0), 0, Math.max(1, Math.round(x1 - x0)), h);
  }
  const d = m.data, n = d.length / 2;
  let max = 1;
  for (let i = 0; i < d.length; i += 2) if (d[i] > max) max = d[i];
  const top = 6, room = h - top - 4, cw = w / n;
  for (let i = 0; i < n; i++) {
    const running = d[2 * i], over = d[2 * i + 1];
    if (!running) continue;
    const hr = Math.max(1, Math.round((running / max) * room)), ho = Math.round((over / max) * room);
    const x = Math.floor(i * cw), width = Math.max(1, Math.floor((i + 1) * cw) - x);
    ctx.globalAlpha = 0.6;
    ctx.fillStyle = c.fill;
    ctx.fillRect(x, h - 4 - hr + ho, width, hr - ho);
    if (ho > 0) {
      ctx.globalAlpha = 0.9;
      ctx.fillStyle = c.over;
      ctx.fillRect(x, h - 4 - hr, width, ho);
    }
  }
  ctx.globalAlpha = 1;
  for (const [hours, colour] of [[m.end, c.end], [m.now, c.now]]) {
    if (hours < 0 || hours > m.axis) continue;
    ctx.fillStyle = colour;
    ctx.fillRect(Math.round(px(hours)), 0, 1, h);
  }
  if (m !== mini) return; // the counters are the attached timeline's
  perf.minimapDrawMs = performance.now() - t0;
  perf.minimapMax = max;
}

// ---- the summary row and the histograms -----------------------------------------------------------------
//
// C# works out the numbers once per change of the window or the schedule (after the frame); this draws
// them on two canvases kept over what is visible, again on each scroll: the summary row (one cell per
// header tick: the number, or a small bar where a cell is under 28 px) and the histograms (per row with
// one, per bucket: booked time against capacity, a hairline at capacity, the part above it in the
// conflict colour). A few hundred rectangles a frame.

let aux = null;

function auxColours(host) {
  const css = getComputedStyle(host);
  const colour = (name) => css.getPropertyValue(name).trim();
  return { fill: colour("--tl-load-fill"), over: colour("--tl-conflict"), text: colour("--tl-text"), muted: colour("--tl-muted"), grid: colour("--tl-grid"), track: colour("--tl-load-track") };
}

function auxCanvas(host) {
  const canvas = document.createElement("canvas");
  host.replaceChildren(canvas);
  return { host, canvas, ctx: canvas.getContext("2d") };
}

export function auxAttach(summaryHost, histHost) {
  if (!hasPage) return; // no page (prerender, server render)
  aux = { summary: auxCanvas(summaryHost), hist: auxCanvas(histHost), cells: aux?.cells ?? [], hours: 0, strips: aux?.strips ?? [], colours: null };
  drawAux();
}

// 0.9.3: both into the strips of the timeline with data-tl key (a timeline whose summary is off clears its own, never the
// attached one's), drawn there whether it is attached or not.
export function summarySet(key, cells, hours) {
  if (!hasPage) return; // no page (prerender, server render)
  const s = stateOf(key);
  if (!s?.aux) return;
  s.aux.cells = cells;
  s.aux.hours = hours;
  if (s.active) perf.summaryCells = cells;
  s.aux.colours = null;
  drawAux(s.aux, s.v);
}

export function histogramSet(key, strips) {
  if (!hasPage) return; // no page (prerender, server render)
  const s = stateOf(key);
  if (!s?.aux) return;
  s.aux.strips = strips;
  s.aux.colours = null;
  drawAux(s.aux, s.v);
}

/** Sizes a canvas to w x h CSS pixels (device pixels inside); returns the context with the scale set. */
function fit(c, w, h) {
  const dpr = devicePixelRatio || 1;
  if (c.canvas.width !== Math.round(w * dpr) || c.canvas.height !== Math.round(h * dpr)) {
    c.canvas.width = Math.round(w * dpr);
    c.canvas.height = Math.round(h * dpr);
    c.canvas.style.width = `${w}px`;
    c.canvas.style.height = `${h}px`;
  }
  c.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  c.ctx.clearRect(0, 0, w, h);
  return c.ctx;
}

function drawAux(a = aux, vp = current) {
  if (!a || !vp) return;
  const t0 = performance.now();
  const grid = parseFloat(vp.style.getPropertyValue("--tl-grid-width")) || 220;
  const w = Math.max(0, Math.floor(vp.clientWidth - grid));
  const left = vp.scrollLeft, top = vp.scrollTop;
  if (!a.colours && (a.cells.length || a.strips.length)) a.colours = auxColours(a.summary.host);
  const c = a.colours;

  // The summary row: cells in body pixels, drawn shifted by the scroll.
  const s = a.summary;
  if (a.cells.length && s.host.offsetParent !== null) {
    const h = s.host.clientHeight || 30;
    s.host.style.width = `${w}px`;
    const ctx = fit(s, w, h);
    let max = 0;
    for (let i = 0; i < a.cells.length; i += 3) {
      const x = a.cells[i] - left, cw = a.cells[i + 1];
      if (x + cw >= 0 && x <= w && a.cells[i + 2] > max) max = a.cells[i + 2];
    }
    ctx.font = "600 11px system-ui, sans-serif";
    const flip = !!rtlOf(s.host);
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    let shown = 0;
    for (let i = 0; i < a.cells.length; i += 3) {
      const x = a.cells[i] - left, cw = a.cells[i + 1], v = a.cells[i + 2];
      if (x + cw < 0 || x > w) continue;
      shown++;
      ctx.fillStyle = c.grid;
      ctx.fillRect(Math.round(x), 0, 1, h);
      if (!v) continue;
      if (cw >= 28) {
        ctx.fillStyle = c.text;
        const text = a.hours ? (v >= 10 ? String(Math.round(v)) : String(Math.round(v * 10) / 10)) : String(Math.round(v));
        // In a mirrored (right to left) viewport the number is drawn mirrored, so that it reads.
        if (flip) { ctx.save(); ctx.scale(-1, 1); ctx.fillText(text, -Math.round(x + cw / 2), h / 2 + 0.5, cw - 4); ctx.restore(); }
        else ctx.fillText(text, Math.round(x + cw / 2), h / 2 + 0.5, cw - 4);
      } else if (max > 0) {
        const bh = Math.max(1, Math.round((v / max) * (h - 8)));
        ctx.fillStyle = c.fill;
        ctx.fillRect(Math.round(x) + 1, h - 4 - bh, Math.max(1, Math.round(cw) - 2), bh);
      }
    }
    if (a === aux) perf.summaryCellsShown = shown;
  }

  // The histograms: one canvas over the visible body (it moves with the scroll, like the Weeks canvas).
  const hc = a.hist;
  if (!a.strips.length) {
    hc.host.style.display = "none";
  } else {
    const head = headOf(vp);
    const h = Math.max(0, vp.clientHeight - head);
    hc.host.style.display = "block";
    hc.host.style.transform = `translate(${left}px, ${top}px)`;
    hc.host.style.width = `${w}px`;
    hc.host.style.height = `${h}px`;
    const ctx = fit(hc, w, h);
    ctx.translate(-left, -top);
    const r = a.strips;
    let strips = 0, over = 0;
    for (let i = 0; i < r.length; ) {
      const y = r[i], sh = r[i + 1], n = r[i + 2];
      const first = i + 3;
      i = first + 4 * n;
      if (y > top + h || y + sh < top) continue;
      strips++;
      // The scale: the larger of the busiest bucket and a third more than the largest capacity on screen.
      let scale = 0;
      for (let j = first; j < i; j += 4) {
        if (r[j] + r[j + 1] < left || r[j] > left + w) continue;
        scale = Math.max(scale, r[j + 2], r[j + 3] * 1.33);
      }
      if (scale <= 0) continue;
      const room = sh - 6, base = y + sh - 3;
      ctx.fillStyle = c.track;
      ctx.globalAlpha = 0.6;
      ctx.fillRect(left, y + 2, w, sh - 4);
      ctx.globalAlpha = 1;
      for (let j = first; j < i; j += 4) {
        const x = r[j], bw = r[j + 1], booked = r[j + 2], cap = r[j + 3];
        if (x + bw < left || x > left + w) continue;
        const pad = bw >= 6 ? 1 : 0;
        const within = Math.min(booked, cap), above = Math.max(0, booked - cap);
        const hb = Math.round((within / scale) * room), ho = Math.round((above / scale) * room);
        if (hb > 0) {
          ctx.fillStyle = c.fill;
          ctx.globalAlpha = 0.75;
          ctx.fillRect(x + pad, base - hb, Math.max(1, bw - 2 * pad), hb);
        }
        if (ho > 0) {
          ctx.fillStyle = c.over;
          ctx.globalAlpha = 0.9;
          ctx.fillRect(x + pad, base - hb - ho, Math.max(1, bw - 2 * pad), ho);
          over++;
        }
        if (cap > 0) {
          ctx.globalAlpha = 0.7;
          ctx.fillStyle = c.text;
          ctx.fillRect(x, base - Math.round((cap / scale) * room), bw, 1);
        }
      }
      ctx.globalAlpha = 1;
    }
    if (a === aux) { perf.histStripsDrawn = strips; perf.histOverDrawn = over; }
  }
  if (a === aux) perf.auxDrawMs = performance.now() - t0;
}
