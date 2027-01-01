export type Level = "INFO" | "WARN" | "ERROR";

export interface LogEntry {
  /** Minutes since midnight. */
  readonly minute: number;
  readonly level: Level;
  readonly service: string;
  readonly message: string;
  /** The duration a request line ends with, when it has one. */
  readonly millis: number | undefined;
}

export type Parsed =
  | { readonly ok: true; readonly entry: LogEntry }
  | { readonly ok: false; readonly line: number; readonly reason: string };

export const LOG_LINES: ReadonlyArray<string> = [
  "09:00 INFO  api     started on port 8080",
  "09:01 INFO  api     GET /orders 200 in 41ms",
  "09:01 INFO  billing invoice run started",
  "09:02 WARN  api     GET /orders/17 404 in 12ms",
  "09:03 INFO  api     POST /orders 201 in 95ms",
  "9:04 INFO api clock skew",
  "09:04 ERROR billing ledger timeout in 3000ms",
  "09:05 ERROR billing ledger timeout in 3000ms",
  "09:05 ERROR api     POST /orders 503 in 1502ms",
  "09:06 WARN  search  index is 4 minutes stale",
  "09:07 DEBUG api     cache warm",
  "09:07 INFO  api     GET /orders 200 in 38ms",
  "09:08 INFO  search  reindex finished in 720ms",
  "09:09 ERROR search  shard 3 unreachable",
  "09:10 INFO  api     GET /health 200 in 3ms",
  "09:11 INFO  billing",
  "09:12 INFO  billing invoice run finished in 61250ms",
  "09:13 WARN  api     GET /orders 200 in 640ms",
  "09:14 ERROR api     GET /reports 500 in 77ms",
  "09:15 INFO  api     GET /orders 200 in 44ms",
];

function allDigits(text: string): boolean {
  if (text === "") return false;
  for (const letter of text) {
    if (letter < "0" || letter > "9") return false;
  }
  return true;
}

function levelOf(word: string): Level | undefined {
  switch (word) {
    case "INFO":
    case "WARN":
    case "ERROR":
      return word;
    default:
      return undefined;
  }
}

/** Reads `HH:MM LEVEL service message...`; a line that does not fit is reported with its number. */
export function parseLine(text: string, index: number): Parsed {
  const line = index + 1;
  const words = text.split(" ").filter((word) => word !== "");
  if (words.length < 4) return { ok: false, line, reason: `only ${words.length} fields` };
  const [clock, levelWord, service] = words;
  const hours = clock.slice(0, 2);
  const minutes = clock.slice(3);
  if (clock.length !== 5 || clock[2] !== ":" || !allDigits(hours) || !allDigits(minutes)) {
    return { ok: false, line, reason: `bad time '${clock}'` };
  }
  const level = levelOf(levelWord);
  if (level === undefined) return { ok: false, line, reason: `unknown level '${levelWord}'` };
  const lastWord = words[words.length - 1];
  const amount = lastWord.endsWith("ms") ? lastWord.slice(0, lastWord.length - 2) : "";
  const timed = allDigits(amount) && words[words.length - 2] === "in";
  return {
    ok: true,
    entry: {
      minute: Number(hours) * 60 + Number(minutes),
      level,
      service,
      message: words.slice(3).join(" "),
      millis: timed ? Number(amount) : undefined,
    },
  };
}

export function clockOf(minute: number): string {
  return `${String(Math.floor(minute / 60)).padStart(2, "0")}:${String(minute % 60).padStart(2, "0")}`;
}
