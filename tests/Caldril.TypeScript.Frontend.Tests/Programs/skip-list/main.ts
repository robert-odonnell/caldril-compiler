import { Leaderboard, OrderedSet, UnknownPlayerError } from "./leaderboard.ts";
import type { Standing } from "./leaderboard.ts";
import { LcgLevels } from "./levels.ts";
import { compareWithModel } from "./model.ts";
import { SkipListError, SkipListMap } from "./skiplist.ts";
import type { Entry } from "./skiplist.ts";

const byNumber = (a: number, b: number): number => a - b;
const byText = (a: string, b: string): number => (a < b ? -1 : a > b ? 1 : 0);

function shown(entry: Entry<number, string> | undefined): string {
  return entry === undefined ? "none" : `${entry.key}=${entry.value}`;
}

function health<K, V>(list: SkipListMap<K, V>): string {
  const problems = list.checkInvariants();
  return problems.length === 0 ? "order and spans hold" : `BROKEN: ${problems.join("; ")}`;
}

console.log("-- a small list");
const small = new SkipListMap<number, string>(byNumber, new LcgLevels(10, 5));
const words = ["ash", "birch", "cedar", "elm", "fir", "hazel", "larch", "oak", "pine", "rowan", "yew"];
[40, 8, 77, 23, 61, 15, 92, 34, 50, 4, 68].forEach((key, index) => small.set(key, words[index]));
for (const line of small.draw((key) => `${key}`)) {
  console.log(line);
}
console.log(`size ${small.size}; get 34 ${small.get(34) ?? "none"}, get 35 ${small.get(35) ?? "none"}; overwrite 34 is new: ${small.set(34, "olive")}`);
const probes = [3, 34, 35, 92, 93];
console.log(`floor   ${probes.map((key) => `${key}: ${shown(small.floor(key))}`).join(", ")}`);
console.log(`ceiling ${probes.map((key) => `${key}: ${shown(small.ceiling(key))}`).join(", ")}`);
console.log(`rank    ${probes.map((key) => `${key}: ${small.rank(key)}`).join(", ")}`);
console.log(`select  ${[0, 5, 10].map((index) => `${index}: ${shown(small.select(index))}`).join(", ")}`);
const inRange: string[] = [];
const visited = small.range(20, 61, (key, value) => inRange.push(`${key}=${value}`));
console.log(`range 20..61 visits ${visited}: ${inRange.join(" ")}; range 93..99 visits ${small.range(93, 99, () => {})}`);
const removed = [23, 4, 92, 41].map((key) => `${key} ${small.delete(key) ? "removed" : "absent"}`);
console.log(`delete ${removed.join(", ")}; left ${small.keys().join(" ")}`);
for (const line of small.draw((key) => `${key}`)) {
  console.log(line);
}
for (const index of [8, -1, 2.5]) {
  try {
    console.log(`select ${index}: ${shown(small.select(index))}`);
  } catch (error) {
    if (!(error instanceof SkipListError)) {
      throw error;
    }
    console.log(`select ${index}: ${error.name}: ${error.message} (size ${error.size})`);
  }
}
console.log(`invariants: ${health(small)}`);

console.log("-- tower heights");
for (const [fanout, maxLevel] of [[2, 12], [4, 8]]) {
  const list = new SkipListMap<number, number>(byNumber, new LcgLevels(2026, maxLevel, fanout));
  for (let i = 0; i < 600; i++) {
    list.set((i * 7919) % 600, i);
  }
  const histogram = list.levelHistogram();
  const links = histogram.reduce((sum, towers, index) => sum + towers * (index + 1), 0);
  console.log(`1 in ${fanout} grows: ${list.size} towers by height ${histogram.join(" ")}`);
  console.log(`  ${(links / list.size).toFixed(3)} links per key (expected ${(fanout / (fanout - 1)).toFixed(3)}); ${health(list)}`);
}

console.log("-- generated operations, every answer compared with a sorted array");
const word = (n: number): string => `${String.fromCodePoint(97 + (n % 26))}${String.fromCodePoint(97 + (Math.floor(n / 26) % 26))}${n % 7}`;
const runs = [
  { name: "number keys", report: compareWithModel(800, 11, 300, (n) => n * 3 - 600, byNumber) },
  { name: "string keys", report: compareWithModel(600, 5, 200, word, byText) },
];
for (const { name, report: r } of runs) {
  console.log(`${name}: ${r.sets} sets, ${r.deletes} deletes, ${r.lookups} lookups, ${r.rankSelects} rank/selects, ${r.ranges} range scans`);
  console.log(`  final size ${r.finalSize}, towers by height ${r.histogram.join(" ")}, mismatches ${r.mismatches}`);
}

console.log("-- an ordered set");
const set = new OrderedSet<string>(byText, new LcgLevels(3, 6));
const added = ["pear", "fig", "plum", "apple", "fig", "kiwi", "lime", "pear"].filter((fruit) => set.add(fruit));
console.log(`added ${added.length} of 8: ${set.toArray().join(" ")}; has kiwi ${set.has("kiwi")}, has date ${set.has("date")}`);
console.log(`at 2 ${set.at(2)}; rank of lime ${set.rank("lime")}, of mango ${set.rank("mango")}; slice 1..4 ${set.slice(1, 4).join(" ")}`);
console.log(`delete fig ${set.delete("fig")}, delete fig again ${set.delete("fig")}: ${set.toArray().join(" ")}`);

console.log("-- a leaderboard");
const board = new Leaderboard(new LcgLevels(42, 8));
const line = (standings: readonly Standing[]): string => standings.map((s) => `${s.name} ${s.score}`).join(", ");
const results: readonly [string, number][] = [
  ["mira", 310], ["tobias", 275], ["anouk", 310], ["jun", 190], ["selma", 275], ["otto", 120], ["bea", 240], ["ravi", 275], ["lena", 60],
];
console.log(`places as scores arrive: ${results.map(([name, score]) => `${name} ${board.submit(name, score)}`).join(", ")}`);
console.log(`top 5 of ${results.length}: ${line(board.top(5))}`);
console.log(`ravi is ${board.placeOf("ravi")}, between ${line(board.around("ravi", 1))}; ${board.countAbove(275)} scored above 275, ${board.countAbove(59)} above 59`);
console.log(`jun improves to 280 and takes place ${board.submit("jun", 280)}; otto drops to 0 and takes place ${board.submit("otto", 0)}`);
console.log(`now: ${line(board.top(9))}`);
try {
  console.log(`place of zoe: ${board.placeOf("zoe")}`);
} catch (error) {
  if (!(error instanceof UnknownPlayerError)) {
    throw error;
  }
  console.log(`place of ${error.player}: ${error.name}: ${error.message}`);
}
