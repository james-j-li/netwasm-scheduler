import { open } from "./browser/Scheduling.Web.mjs";
performance.mark("sched:boot");
const app = await open();
await app.start();
