import { open } from "./browser/Ssr.Client.mjs";
performance.mark("app:start");
const app = await open();
await app.start(location.origin);
performance.mark("app:ready");
document.documentElement.dataset.ready = "true";
