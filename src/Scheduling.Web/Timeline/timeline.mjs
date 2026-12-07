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

  // ---- scrolling ------------------------------------------------------------------------------
  const send = () => {
    perf.scrolls++;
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
}

/** After a zoom: keep the same moment in the middle of the screen. */
export function scrollToLeft(left) {
  if (current) current.scrollLeft = left;
}
