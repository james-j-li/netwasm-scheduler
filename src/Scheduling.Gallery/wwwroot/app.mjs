import { open } from "./browser/Scheduling.Gallery.mjs";
const app = await open();
await app.start();
document.getElementById("boot")?.remove();
