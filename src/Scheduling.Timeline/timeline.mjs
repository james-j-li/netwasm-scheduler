// [JSImport] module "timeline" (TimelineJs.cs): the per-frame half of the timeline.
//
// C# decides what is on screen; this module does only what has to happen every frame, so no frame
// waits on WebAssembly:
//   - scrolling: report the scroll box's position and size; C# re-renders only when the visible
//     window crosses a chunk boundary (TimelineModel.OnScroll), so most reports cost a comparison;
//   - dragging and resizing a bar: move it under the pointer with a CSS transform, snapped, and tell
//     C# once, on drop. C# reschedules (the event and everything after it) and re-renders the bars
//     that changed; the dragged element is replaced, so nothing here has to undo its transform.
//
// Timings for the benchmark (bench/timeline.mjs) go to window.__schedPerf.

const perf = (globalThis.__schedPerf ??= { drops: [], scrolls: 0 });
let detachers = [];
let current = null; // the attached viewport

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

  // ---- scrolling ------------------------------------------------------------------------------
  const send = () => {
    perf.scrolls++;
    drawOverview();
    onScroll(`${viewport.scrollLeft},${viewport.scrollTop},${viewport.clientWidth},${viewport.clientHeight}`);
  };
  viewport.addEventListener("scroll", send, { passive: true });
  const resize = new ResizeObserver(send);
  resize.observe(viewport);
  send();

  // ---- drag and resize ------------------------------------------------------------------------
  let drag = null;

  const snap = (dx) => {
    const pxPerHour = Number(body.dataset.pxPerHour);
    const step = (pxPerHour * Number(body.dataset.snapMinutes)) / 60;
    return step > 0 ? Math.round(dx / step) * step : dx;
  };

  const onDown = (e) => {
    if (e.button !== 0) return;
    if (overview && overview.rects.length && overview.host.contains(e.target)) {
      const id = overviewHit(e);
      if (id !== null) onSelect(String(id));
      return;
    }
    const bar = e.target.closest(".bar");
    if (!bar || !body.contains(bar)) return;
    const rect = bar.getBoundingClientRect();
    drag = {
      bar,
      id: bar.dataset.id,
      mode: e.clientX > rect.right - 8 ? "resize" : "move",
      x: e.clientX,
      y: e.clientY,
      width: rect.width,
      dx: 0,
      dy: 0,
      moved: false,
      pointer: e.pointerId,
    };
    bar.setPointerCapture(e.pointerId);
    e.preventDefault();
  };

  const onMove = (e) => {
    if (!drag || e.pointerId !== drag.pointer) return;
    const rawX = e.clientX - drag.x;
    const rawY = e.clientY - drag.y;
    if (!drag.moved && Math.abs(rawX) < 3 && Math.abs(rawY) < 3) return;
    if (!drag.moved) {
      drag.moved = true;
      drag.bar.classList.add("dragging");
    }
    drag.dx = snap(rawX);
    if (drag.mode === "move") {
      // Rows differ in height (they grow with their lanes), so vertical movement is free and C# finds
      // the row under the bar on drop.
      drag.dy = rawY;
      drag.bar.style.transform = `translate(${drag.dx}px, ${drag.dy}px)`;
    } else {
      drag.bar.style.width = `${Math.max(4, drag.width + drag.dx)}px`;
    }
  };

  const reset = (d) => {
    if (!d.bar.isConnected) return; // C# replaced it
    d.bar.classList.remove("dragging");
    d.bar.style.transform = "";
    d.bar.style.width = `${d.width}px`;
  };

  const onUp = (e) => {
    if (!drag || e.pointerId !== drag.pointer) return;
    const d = drag;
    drag = null;
    if (!d.moved) {
      onSelect(d.id);
      return;
    }
    const t0 = performance.now();
    onDrop(`${d.id},${d.mode},${d.dx},${d.dy}`);
    const t1 = performance.now();
    reset(d);
    requestAnimationFrame(() => perf.drops.push({ handler: t1 - t0, toNextFrame: performance.now() - t0 }));
  };

  const onCancel = () => {
    if (!drag) return;
    reset(drag);
    drag = null;
  };

  const onKey = (e) => {
    if (e.key === "Escape") {
      onCancel();
      return;
    }
    if (drag || !(e.ctrlKey || e.metaKey) || e.altKey) return;
    const key = e.key.toLowerCase();
    if (key === "z" || key === "y") {
      e.preventDefault();
      onCommand(key === "y" || e.shiftKey ? "redo" : "undo");
    }
  };

  body.addEventListener("pointerdown", onDown);
  body.addEventListener("pointermove", onMove);
  body.addEventListener("pointerup", onUp);
  body.addEventListener("pointercancel", onCancel);
  window.addEventListener("keydown", onKey);

  detachers.push(() => {
    viewport.removeEventListener("scroll", send);
    resize.disconnect();
    body.removeEventListener("pointerdown", onDown);
    body.removeEventListener("pointermove", onMove);
    body.removeEventListener("pointerup", onUp);
    body.removeEventListener("pointercancel", onCancel);
    window.removeEventListener("keydown", onKey);
  });
}

export function detach() {
  for (const d of detachers) d();
  detachers = [];
  current = null;
  currentBody = null;
  overview = null;
}

// ---- the Weeks-zoom canvas -----------------------------------------------------------------------
//
// Zoomed out, a thousand bars are too small to drag or read, and as elements they cost frames while
// scrolling. C# hands over one flat array per change of the rendered window (x, y, width, flags, id per
// bar, in body pixels); this keeps one canvas over the visible part of the body and redraws it on each
// scroll, which for a thousand rectangles is well under a millisecond.

let overview = null;
let currentBody = null;
const FLAG_CONFLICT = 4, FLAG_DIM = 8, FLAG_CRITICAL = 16, FLAG_SELECTED = 32;

export function overviewAttach(host, labelWidth, headerHeight) {
  const canvas = document.createElement("canvas");
  host.replaceChildren(canvas);
  // The colours are the --tl-* tokens as resolved on the timeline (they may come from a page theme).
  const css = getComputedStyle(host);
  const colour = (name) => css.getPropertyValue(name).trim();
  overview = {
    host,
    canvas,
    ctx: canvas.getContext("2d"),
    labelWidth,
    headerHeight,
    rects: overview?.rects ?? [],
    steps: [0, 1, 2, 3].map((i) => colour(`--tl-step-${i}`)),
    conflict: colour("--tl-conflict"),
    critical: colour("--tl-critical"),
    text: colour("--tl-text"),
  };
  drawOverview();
}

export function overviewSet(rects) {
  if (!overview) {
    overview = { rects }; // attach will pick these up
    return;
  }
  overview.rects = rects;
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
  let drawn = 0;
  for (let i = 0; i < r.length; i += 5) {
    const x = r[i], y = r[i + 1], bw = r[i + 2], flags = r[i + 3];
    if (x > left + w || x + bw < left || y > top + h || y + 24 < top) continue;
    drawn++;
    ctx.globalAlpha = flags & FLAG_DIM ? 0.28 : 1;
    ctx.fillStyle = o.steps[flags & 3];
    ctx.fillRect(x, y, bw, 24);
    if (flags & FLAG_CONFLICT) {
      ctx.fillStyle = o.conflict;
      ctx.fillRect(x, y + 21, bw, 3);
    }
    ctx.globalAlpha = 1;
    if (flags & (FLAG_CRITICAL | FLAG_SELECTED)) {
      ctx.lineWidth = 2;
      ctx.strokeStyle = flags & FLAG_SELECTED ? o.text : o.critical;
      ctx.strokeRect(x - 1, y - 1, bw + 2, 26);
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
    if (x >= r[i] && x <= r[i] + Math.max(r[i + 2], 4) && y >= r[i + 1] && y <= r[i + 1] + 24) return r[i + 4];
  }
  return null;
}

/** After a zoom: keep the same moment in the middle of the screen. */
export function scrollToLeft(left) {
  if (current) current.scrollLeft = left;
}
