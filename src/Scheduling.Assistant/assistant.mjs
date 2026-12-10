// 0.9.0: the assistant's proposal preview: ghost boxes in a layer of their own, appended to the timeline's body or the
// calendar's grid (C# works out every place; nothing here runs per frame).
export function draw(rootSelector, hostSelector, boxes, logical) {
  const root = document.querySelector(rootSelector);
  const host = root?.querySelector(hostSelector);
  for (const old of document.querySelectorAll(".asst-layer")) {
    if (old.parentElement !== host || !boxes) old.remove();
  }
  if (!host || !boxes) return;
  let layer = host.querySelector(":scope > .asst-layer");
  if (!layer) {
    layer = document.createElement("div");
    layer.className = "asst-layer";
    layer.setAttribute("aria-hidden", "true");
    host.appendChild(layer);
  }
  const items = [];
  for (const line of boxes.split("\n")) {
    if (!line) continue;
    const [x, y, w, h, cls, text] = line.split("\u001f");
    const el = document.createElement("div");
    el.className = cls;
    el.style.cssText = `${logical ? "inset-inline-start" : "left"}:${x}px;top:${y}px;width:${w}px;height:${h}px`;
    if (text) {
      const span = document.createElement("span");
      span.textContent = text;
      el.appendChild(span);
    }
    items.push(el);
  }
  layer.replaceChildren(...items);
  globalThis.__asstDrawn = (globalThis.__asstDrawn ?? 0) + 1;
}

// 0.9.1: the asynchronous proposals' slices, one a frame. The callback gets how long the frame has run already; while the
// page is hidden (no frames), it runs from a timer instead, so a proposal started in a background tab still ends.
export function nextFrame(callback) {
  if (document.hidden) {
    setTimeout(() => callback(0), 0);
    return;
  }
  requestAnimationFrame((t) => callback(Math.max(0, performance.now() - t)));
}
