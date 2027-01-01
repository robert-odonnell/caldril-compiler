// Reads web server log lines with regular expressions and reports on them.
enum Level {
  Ok = "ok",
  Client = "client error",
  Server = "server error",
}

interface Hit {
  readonly host: string;
  readonly minute: string;
  readonly method: string;
  readonly path: string;
  readonly query: ReadonlyMap<string, string>;
  readonly status: number;
  readonly size: number;
}

const linePattern = /^(?<host>[\d.]+) \[(?<day>\d{2}):(?<hour>\d{2}):(?<minute>\d{2}):\d{2}\] "(?<method>[A-Z]+) (?<target>\S+)" (?<status>\d{3}) (?<size>\d+|-)$/;

function parse(line: string): Hit | undefined {
  const groups = linePattern.exec(line)?.groups;
  if (groups === undefined) return undefined;
  const { host, hour, minute, method, target, status, size } = groups;
  const [path = "", search = ""] = target!.split("?");
  const query = new Map<string, string>();
  for (const [, key, value] of search.matchAll(/([^&=]+)=([^&]*)/g)) {
    query.set(key!, decodeURIComponent(value!.replace(/\+/g, " ")));
  }
  return {
    host: host!, minute: `${hour}:${minute}`, method: method!, path, query,
    status: Number(status), size: size === "-" ? 0 : Number(size),
  };
}

function levelOf(status: number): Level {
  switch (true) {
    case status >= 500: return Level.Server;
    case status >= 400: return Level.Client;
    default: return Level.Ok;
  }
}

const log = `
10.0.0.1 [24:09:15:02] "GET /search?q=tide+tables&page=2" 200 5120
10.0.0.2 [24:09:15:40] "GET /missing" 404 -
not a log line
10.0.0.1 [24:09:16:11] "POST /orders" 503 87
10.0.0.3 [24:09:16:30] "GET /search?q=caf%C3%A9" 200 1024
`;

const hits: Hit[] = [];
let skipped = 0;
for (const line of log.trim().split(/\r?\n/)) {
  const hit = parse(line);
  if (hit) hits.push(hit);
  else skipped++;
}
console.log(`${hits.length} hits, ${skipped} skipped`);

const byLevel = Map.groupBy(hits, hit => levelOf(hit.status));
for (const [level, group] of byLevel) console.log(level.padEnd(13), group.map(h => h.path).join(", "));

const byMinute = Object.groupBy(hits, hit => hit.minute);
for (const [minute, group] of Object.entries(byMinute)) {
  console.log(minute, group!.reduce((sum, hit) => sum + hit.size, 0));
}
console.log(hits.flatMap(h => [...h.query].map(([k, v]) => `${k}=${v}`)).join("; "));
console.log("order_total_cents".replace(/_([a-z])/g, (_, letter: string) => letter.toUpperCase()));
