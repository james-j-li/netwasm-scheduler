// 0.10.0: server render time of samples/Scheduling.Ssr (a timeline and a week calendar per request), as
// blaizio-netwasm's bench/results/ssr-prerender-2026-12-19.md measures its SSR sample: Node fetch on the same machine,
// after 10 warm-up requests, time to the full response (render + transfer, no network). 100 sequential requests, then
// 100 more in waves of 10 concurrent. Teams are cycled so that each request renders different data.
// Start the server in Release first (with --events for the store's size), then:
//   node bench/ssr.mjs http://127.0.0.1:5190 [label]
// Prints a markdown table row per route.
const origin = process.argv[2] ?? 'http://127.0.0.1:5190';
const label = process.argv[3] ?? '';
const teams = Number(process.env.SSR_TEAMS ?? 3);

const time = async (path) => {
  const t0 = performance.now();
  const res = await fetch(origin + path);
  const body = await res.arrayBuffer();
  if (!res.ok) throw new Error(`${path}: ${res.status}`);
  return { ms: performance.now() - t0, bytes: body.byteLength };
};
const pct = (xs, p) => { const s = [...xs].sort((a, b) => a - b); return s[Math.min(s.length - 1, Math.floor((p / 100) * s.length))]; };

console.log('| store | route | p50 sequential | p95 sequential | p50 10 concurrent | p95 10 concurrent | HTML KB |');
console.log('|---|---|---:|---:|---:|---:|---:|');
for (const [name, path] of [['server-rendered page', (i) => `/?team=${1 + (i % teams)}`], ['team API (data only)', (i) => `/api/team?team=${1 + (i % teams)}`], ['client shell (/csr)', () => '/csr?team=1']]) {
  for (let i = 0; i < 10; i++) await time(path(i));
  const seq = [];
  let bytes = 0;
  for (let i = 0; i < 100; i++) { const r = await time(path(i)); seq.push(r.ms); bytes = r.bytes; }
  const conc = [];
  for (let w = 0; w < 10; w++) {
    const rs = await Promise.all(Array.from({ length: 10 }, (_, i) => time(path(w * 10 + i))));
    for (const r of rs) conc.push(r.ms);
  }
  console.log(`| ${label} | ${name} | ${pct(seq, 50).toFixed(1)} | ${pct(seq, 95).toFixed(1)} | ${pct(conc, 50).toFixed(1)} | ${pct(conc, 95).toFixed(1)} | ${(bytes / 1024).toFixed(1)} |`);
}
