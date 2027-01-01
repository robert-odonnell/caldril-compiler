import { Branch } from "./branch.ts";
import type { BranchReport, Errand } from "./branch.ts";
import { Random } from "./random.ts";

const ALL: readonly Errand[] = ["deposit", "withdrawal", "transfer", "mortgage"];
const TICKS = 120;

function percent(part: number, whole: number): string {
  return whole === 0 ? "n/a" : ((part * 100) / whole).toFixed(1) + "%";
}

function median(values: readonly number[]): number {
  const sorted = [...values].sort((a, b) => a - b);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

function summarize(title: string, branch: Branch, report: BranchReport): void {
  console.log("== " + title);
  console.log(
    "  arrived " +
      String(report.arrived) +
      ", served " +
      String(report.served) +
      ", abandoned " +
      String(report.abandoned) +
      ", waiting " +
      String(report.stillWaiting),
  );
  const started = report.arrived - report.abandoned - report.stillWaiting;
  console.log(
    "  mean wait " +
      (started === 0 ? "n/a" : (report.totalWait / started).toFixed(2)) +
      ", longest wait " +
      String(report.longestWait) +
      ", longest queue " +
      String(report.longestQueue),
  );
  for (const errand of ALL) {
    const waits = report.waitsByErrand.get(errand);
    if (waits === undefined) {
      console.log("  " + errand.padEnd(10) + " none started");
    } else {
      console.log(
        "  " +
          errand.padEnd(10) +
          " started " +
          String(waits.length).padStart(2) +
          ", median wait " +
          String(median(waits)) +
          ", worst " +
          String(Math.max(...waits)),
      );
    }
  }
  for (const teller of branch.tellers) {
    console.log(
      "  " +
        teller.name.padEnd(6) +
        " served " +
        String(teller.served).padStart(2) +
        ", utilisation " +
        percent(Math.min(teller.busyTicks, TICKS), TICKS),
    );
  }
  const events = branch.events();
  if (events.length > 0) {
    console.log("  first loss: " + events[0]);
    console.log("  last loss:  " + events[events.length - 1]);
  }
}

const generalists = new Branch(2024, [
  { name: "Ada", handles: ALL },
  { name: "Ben", handles: ALL },
  { name: "Cy", handles: ALL },
]);
summarize("three generalists", generalists, generalists.run(TICKS, 40, 70));

const specialists = new Branch(2024, [
  { name: "Ada", handles: ["deposit", "withdrawal"] },
  { name: "Ben", handles: ["deposit", "withdrawal", "transfer"] },
  { name: "Cy", handles: ["mortgage", "transfer"] },
]);
summarize("specialised desks", specialists, specialists.run(TICKS, 40, 70));

const understaffed = new Branch(2024, [{ name: "Ada", handles: ALL }]);
summarize("one teller", understaffed, understaffed.run(TICKS, 40, 70));

const quiet = new Branch(7, [
  { name: "Ada", handles: ALL },
  { name: "Ben", handles: ["withdrawal"] },
]);
summarize("quiet day, no rush", quiet, quiet.run(TICKS, 0, 0));

const sample = new Random(42);
const draws: number[] = [];
for (let i = 0; i < 8; i++) {
  draws.push(sample.between(1, 6));
}
console.log("dice from seed 42: " + draws.join(" "));
console.log("first raw values: " + [new Random(1).next(), new Random(2).next(), new Random(0).next()].join(" "));
