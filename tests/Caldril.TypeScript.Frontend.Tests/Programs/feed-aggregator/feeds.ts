import { PagedSource, SinglePageSource } from "./sources.ts";
import type { Fault, FeedSource } from "./sources.ts";
import type { FeedItem } from "./types.ts";

// id, timestamp, title, tags
type Row = readonly [string, number, string, string];

const WIRE: readonly Row[] = [
  ["w1", 1005, "Harbour bridge reopens", "city transport"],
  ["w2", 1012, "Council passes budget", "city politics"],
  ["w3", 1030, "Storm warning issued", "weather"],
  ["w4", 1047, "Ferry timetable changes", "transport"],
  ["w5", 1061, "Museum extends hours", "city culture"],
  ["w6", 1080, "Rail strike called off", "transport politics"],
  ["w7", 1094, "Storm passes north", "weather"],
  ["w8", 1110, "Night buses return", "city transport"],
];

// The blog answers newest first and reprints a wire story.
const BLOG: readonly Row[] = [
  ["b4", 1100, "Why the buses matter", "opinion transport"],
  ["w6", 1085, "Rail strike called off", "transport politics"],
  ["b3", 1047, "A walk on the new bridge", "city"],
  ["b2", 1020, "Budget winners and losers", "opinion politics"],
  ["b1", 1002, "Morning notes", "opinion"],
];

const FORUM: readonly Row[] = [
  ["f1", 1008, "Anyone seen the bridge lights?", "city"],
  ["f2", 1034, "Storm photos thread", "weather"],
  ["f3", 1062, "Best seats on the ferry", "transport"],
  ["f4", 1090, "So the strike is off?", "transport"],
  ["f5", 1104, "Lost umbrella, north pier", "weather"],
];

const ARCHIVE: readonly Row[] = [["a1", 1001, "Ten years ago today", "history"]];

const TICKER: readonly Row[] = [
  ["t1", 1003, "Index opens flat", "markets"],
  ["t2", 1015, "Ferry operator shares dip", "markets transport"],
  ["t3", 1027, "Grain futures rise", "markets"],
  ["t4", 1040, "Bond yields ease", "markets"],
  ["t5", 1052, "Insurers slip on storm", "markets weather"],
  ["t6", 1066, "Rail shares jump", "markets transport"],
  ["t7", 1078, "Index closes higher", "markets"],
];

// The mirror reposts other sources' items some minutes late, among two of its own.
const MIRROR: readonly Row[] = [
  ["w1", 1009, "Harbour bridge reopens", "city transport"],
  ["f2", 1040, "Storm photos thread", "weather"],
  ["m1", 1055, "Exclusive: tram plans", "city transport"],
  ["t6", 1070, "Rail shares jump", "markets transport"],
  ["m2", 1120, "Weekend listings", "culture"],
];

function items(source: string, rows: readonly Row[]): FeedItem[] {
  return rows.map(([id, timestamp, title, tags]) => ({ id, source, timestamp, title, tags: tags.split(" ") }));
}

// Fresh sources: a source's script of faults is used up as it is fetched.
export function buildSources(): FeedSource[] {
  const answered: Fault = { kind: "none" };
  return [
    new PagedSource("wire", 40, 3, items("wire", WIRE), []),
    new SinglePageSource("blog", 120, items("blog", BLOG), []),
    new PagedSource("forum", 60, 2, items("forum", FORUM), [
      answered,
      { kind: "timeout", after: 150 },
      answered,
      { kind: "rate-limit", retryAfter: 200 },
    ]),
    new SinglePageSource("archive", 20, items("archive", ARCHIVE), [{ kind: "denied" }]),
    new PagedSource("ticker", 30, 2, items("ticker", TICKER), []),
    new SinglePageSource("mirror", 180, items("mirror", MIRROR), [answered, { kind: "timeout", after: 250 }]),
    new SinglePageSource("podcast", 90, [], []),
  ];
}
