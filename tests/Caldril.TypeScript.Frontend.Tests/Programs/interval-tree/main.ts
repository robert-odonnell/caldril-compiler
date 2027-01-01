import { BookingError, formatSpan, Scheduler } from "./booking.ts";
import { IntervalError, IntervalNotFoundError } from "./interval.ts";
import type { Entry } from "./interval.ts";
import { avlHeightBound, runWorkload } from "./model.ts";
import type { WorkloadShape } from "./model.ts";
import { IntervalTree } from "./tree.ts";

function labelled(entries: readonly Entry<string>[]): string {
  return entries.length === 0 ? "none" : entries.map((e) => `${e.payload}[${e.low},${e.high}]`).join(" ");
}

function invariants<T>(tree: IntervalTree<T>): string {
  const broken = tree.checkInvariants();
  return broken.length === 0 ? "ordering, balance, max-end and count hold" : `BROKEN: ${broken.join(", ")}`;
}

function attempt(what: string, action: () => string): void {
  try {
    console.log(`${what}: ${action()}`);
  } catch (error) {
    if (error instanceof IntervalNotFoundError) {
      console.log(`${what}: ${error.name}: ${error.message} (same end points: ${error.sameEndPoints})`);
    } else if (error instanceof IntervalError || error instanceof BookingError) {
      console.log(`${what}: ${error.name}: ${error.message}`);
    } else {
      throw error;
    }
  }
}

console.log("-- a small tree");
const tree = new IntervalTree<string>();
const samples: readonly [number, number, string][] = [
  [15, 20, "a"], [10, 30, "b"], [17, 19, "c"], [5, 20, "d"], [12, 15, "e"], [30, 40, "f"], [25, 25, "g"], [17, 19, "h"], [41, 60, "i"],
];
for (const [low, high, name] of samples) {
  tree.insert(low, high, name);
}
console.log(`size ${tree.size}, height ${tree.height}: ${labelled(tree.toArray())}`);
console.log(`shape ${tree.shape()}`);
for (const point of [4, 15, 25, 61]) {
  console.log(`stab ${String(point).padStart(2)}: ${labelled(tree.stab(point))}`);
}
console.log(`overlap [21,29]: ${labelled(tree.overlapping(21, 29))}; overlap [31,45]: ${labelled(tree.overlapping(31, 45))}`);
const candidates: readonly [number, number][] = [[16, 18], [0, 4], [26, 29], [61, 70]];
const conflicts = candidates.map(([low, high]) => {
  const conflict = tree.firstConflict(low, high);
  return `[${low},${high}] ${conflict === undefined ? "none" : labelled([conflict])}`;
});
console.log(`first conflict: ${conflicts.join("; ")}`);
const twin = tree.remove(17, 19);
const named = tree.remove(10, 30, (name) => name === "b");
console.log(`removed ${labelled([twin])} (the older twin) and ${labelled([named])}: ${labelled(tree.toArray())}`);
console.log(`shape ${tree.shape()}`);
console.log(`invariants: ${invariants(tree)}`);

console.log("-- errors");
attempt("insert [9,3]", () => labelled([tree.insert(9, 3, "x")]));
attempt("overlap [50,49]", () => labelled(tree.overlapping(50, 49)));
attempt("remove [10,30] again", () => labelled([tree.remove(10, 30)]));
attempt("remove [17,19] named z", () => labelled([tree.remove(17, 19, (name) => name === "z")]));
console.log(`after the errors: size ${tree.size}, ${invariants(tree)}`);

console.log("-- generated workloads, every answer compared with a brute-force list");
const shapes: readonly [string, number, WorkloadShape][] = [
  ["mixed", 2024, { steps: 500, span: 1000, maxLength: 120, insertShare: 45 }],
  ["crowded", 7, { steps: 400, span: 60, maxLength: 40, insertShare: 50 }],
  ["points", 99, { steps: 300, span: 25, maxLength: 1, insertShare: 40 }],
];
for (const [name, seed, shape] of shapes) {
  const r = runWorkload(seed, shape);
  const queries = `${r.stabs} stabs, ${r.overlapQueries} overlaps, ${r.conflictQueries} first-conflicts`;
  console.log(`${name.padEnd(7)} seed ${seed}: ${r.inserts} inserts, ${r.removes} removes, ${queries}`);
  const sizes = `peak size ${r.peakSize} at height ${r.peakHeight} (AVL bound ${avlHeightBound(r.peakSize)}), final size ${r.finalSize}`;
  console.log(`        ${r.entriesCompared} result entries compared, ${sizes}, mismatches ${r.mismatches}`);
}
const ascending = new IntervalTree<number>();
for (let i = 1; i <= 255; i++) {
  ascending.insert(i * 10, i * 10 + 14, i);
}
const hit = ascending.firstConflict(1284, 1291);
const stabbed = ascending.stab(1284).map((entry) => entry.payload).join(" and ");
console.log(`255 ascending inserts: height ${ascending.height}, ${invariants(ascending)}`);
console.log(`  [1284,1291] first meets #${hit === undefined ? 0 : hit.payload}; 1284 is inside #${stabbed}`);

console.log("-- meeting rooms, 08:00 to 18:00");
const scheduler = new Scheduler("08:00", "18:00");
scheduler.addRoom("Atlas", 12);
scheduler.addRoom("Birch", 6);
const requests: readonly [string, string, string, string, number][] = [
  ["Atlas", "09:00", "10:30", "Planning", 10], ["Atlas", "10:30", "11:00", "Stand-up", 8],
  ["Atlas", "10:15", "11:15", "Vendor call", 5], ["Birch", "09:30", "10:00", "Interview", 3],
  ["Birch", "13:00", "15:00", "Workshop", 9], ["Atlas", "13:00", "15:00", "Workshop", 9],
  ["Birch", "17:30", "18:30", "Retro", 4], ["Birch", "14:00", "14:00", "Sync", 2],
  ["Cedar", "09:00", "10:00", "Sync", 2], ["Atlas", "16:00", "17:45", "Demo", 12],
  ["Birch", "9:60", "10:00", "Sync", 2], ["Birch", "10:30", "11:30", "1:1", 2],
];
for (const [room, start, end, title, people] of requests) {
  attempt(title, () => `booked in ${room} ${formatSpan(scheduler.book(room, start, end, { title, people }))}`);
}
console.log(`at 10:45: ${scheduler.happeningAt("10:45")}`);
attempt("cancel", () => `${scheduler.cancel("Atlas", "10:30", "11:00", "Stand-up").title}; at 10:45: ${scheduler.happeningAt("10:45")}`);
attempt("cancel again", () => scheduler.cancel("Atlas", "10:30", "11:00", "Stand-up").title);
for (const room of ["Atlas", "Birch"]) {
  const gaps = scheduler.freeGaps(room, 60).map(formatSpan).join(" ");
  console.log(`${room}: ${scheduler.bookedMinutes(room)} min booked; free for an hour or more ${gaps}`);
}
