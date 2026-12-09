// 0.7.0 part 3: the browser side of Scheduling.TimeZones: a zone's offsets from Intl.DateTimeFormat, for a runtime with no
// zone data of its own. One formatter per zone, kept.

const formats = new Map();

function format(zone) {
  let f = formats.get(zone);
  if (!f) {
    f = new Intl.DateTimeFormat("en-US", {
      timeZone: zone, hourCycle: "h23", year: "numeric", month: "numeric", day: "numeric", hour: "numeric", minute: "numeric", second: "numeric",
    });
    formats.set(zone, f);
  }
  return f;
}

// Minutes the zone's clock is ahead of UTC at the instant ms.
function offset(f, ms) {
  const p = {};
  for (const { type, value } of f.formatToParts(new Date(ms))) p[type] = +value;
  const wall = Date.UTC(p.year, p.month - 1, p.day, p.hour % 24, p.minute, p.second);
  return Math.round((wall - Math.floor(ms / 1000) * 1000) / 60000);
}

/** Whether the browser knows the zone. */
export function known(zone) {
  try { format(zone); return true; } catch { return false; }
}

/** The browser's own zone ("Europe/Stockholm"). */
export function local() {
  return Intl.DateTimeFormat().resolvedOptions().timeZone ?? "UTC";
}

/**
 * A year's offsets: "m0;ms:m;ms:m" - the offset in minutes at the start of the year (UTC), then each change in the year
 * as the instant (ms since 1970, UTC, to the minute) and the offset from then on.
 */
export function year(zone, y) {
  const f = format(zone);
  const start = Date.UTC(y, 0, 1), end = Date.UTC(y + 1, 0, 1);
  const day = 86400000;
  let out = String(offset(f, start));
  let prev = offset(f, start);
  for (let t = start + day / 2; t <= end; t += day / 2) {
    const o = offset(f, t);
    if (o === prev) continue;
    // Between t - 12 h and t: down to the minute.
    let lo = t - day / 2, hi = t;
    while (hi - lo > 60000) {
      const mid = lo + Math.floor((hi - lo) / 120000) * 60000;
      if (offset(f, mid) === prev) lo = mid; else hi = mid;
    }
    if (hi < end) out += `;${hi}:${o}`;
    prev = o;
  }
  return out;
}
