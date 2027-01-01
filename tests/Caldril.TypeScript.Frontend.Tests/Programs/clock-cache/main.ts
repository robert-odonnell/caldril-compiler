import { Clock, Fifo, Lru, optimalFaults, TwoQueue } from "./policies.ts";
import type { Policy } from "./policies.ts";
import { distinct, loopWithScans, skewed } from "./workload.ts";

function replay(policy: Policy, references: readonly number[]): number {
  let faults = 0;
  for (const page of references) {
    if (!policy.reference(page)) {
      faults++;
    }
  }
  return faults;
}

function policies(capacity: number): Policy[] {
  return [new Fifo(capacity), new Clock(capacity), new Lru(capacity), new TwoQueue(capacity)];
}

function compare(title: string, references: readonly number[], capacities: readonly number[]): void {
  console.log(
    "== " + title + ": " + String(references.length) + " references to " + String(distinct(references)) + " pages",
  );
  console.log("frames".padEnd(8) + ["FIFO", "CLOCK", "LRU", "2Q", "OPT"].map((n) => n.padStart(7)).join(""));
  for (const capacity of capacities) {
    const faults = policies(capacity).map((policy) => replay(policy, references));
    faults.push(optimalFaults(references, capacity));
    console.log(String(capacity).padEnd(8) + faults.map((n) => String(n).padStart(7)).join(""));
  }
}

console.log("-- the textbook string, three frames");
const textbook = [7, 0, 1, 2, 0, 3, 0, 4, 2, 3, 0, 3, 2, 1, 2, 0, 1, 7, 0, 1];
for (const policy of policies(3)) {
  const trace: string[] = [];
  let faults = 0;
  for (const page of textbook) {
    const hit = policy.reference(page);
    if (!hit) {
      faults++;
    }
    trace.push(hit ? "." : "F");
  }
  console.log(policy.name.padEnd(6) + trace.join("") + " " + String(faults) + " faults, holds " + policy.contents().join(","));
}
console.log("OPT".padEnd(6) + " ".repeat(textbook.length) + " " + String(optimalFaults(textbook, 3)) + " faults");

console.log("-- the clock hand");
const clock = new Clock(4);
for (const page of [1, 2, 3, 4, 1, 2, 5, 1, 6, 3, 7]) {
  const hit = clock.reference(page);
  console.log(String(page) + (hit ? " hit   " : " fault ") + clock.describe());
}
console.log("bits cleared by the hand: " + String(clock.sweeps));

console.log("-- Belady's anomaly: FIFO can fault more with more frames");
const anomaly = [1, 2, 3, 4, 1, 2, 5, 1, 2, 3, 4, 5];
for (const capacity of [3, 4, 5]) {
  console.log(
    String(capacity) +
      " frames: FIFO " +
      String(replay(new Fifo(capacity), anomaly)) +
      ", LRU " +
      String(replay(new Lru(capacity), anomaly)) +
      ", OPT " +
      String(optimalFaults(anomaly, capacity)),
  );
}

compare("skewed workload", skewed(600, 6, 60, 2024), [4, 8, 16, 32]);
compare("loop with scans", loopWithScans(24, 6, 3, 10), [4, 8, 12, 16]);

console.log("-- 2Q keeps a scan out of the protected queue");
const twoQueue = new TwoQueue(8);
const lru = new Lru(8);
const warm = loopWithScans(4, 5, 100, 0);
replay(twoQueue, warm);
replay(lru, warm);
const scan = [100, 101, 102, 103, 104, 105, 106, 107];
replay(twoQueue, scan);
replay(lru, scan);
const afterScan = [0, 1, 2, 3, 4];
console.log(
  "faults on the working set after a scan: 2Q " +
    String(replay(twoQueue, afterScan)) +
    ", LRU " +
    String(replay(lru, afterScan)) +
    "; promotions " +
    String(twoQueue.promotions),
);
console.log("2Q holds " + twoQueue.contents().join(",") + "; LRU holds " + lru.contents().join(","));
