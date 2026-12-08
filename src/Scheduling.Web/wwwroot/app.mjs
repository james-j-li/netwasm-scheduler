import { open } from "./browser/Scheduling.Web.mjs";
performance.mark("sched:boot");
const app = await open();
await app.start();
// The first screen is up: the loading screen fades away.
const boot = document.getElementById("boot");
boot?.classList.add("done");
setTimeout(() => boot?.remove(), 400);
