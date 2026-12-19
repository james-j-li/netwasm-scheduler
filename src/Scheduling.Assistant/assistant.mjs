// 0.9.0: the assistant's proposal preview: ghost boxes in a layer of their own, appended to the timeline's body or the
// calendar's grid (C# works out every place; nothing here runs per frame).
// no page (a publish-time prerender in Node, a server render): the exports do nothing.
const hasPage = typeof window !== "undefined" && typeof document !== "undefined" && typeof document.createElement === "function";
export function draw(rootSelector, hostSelector, boxes, logical) {
  if (!hasPage) return; // no page (prerender, server render)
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
