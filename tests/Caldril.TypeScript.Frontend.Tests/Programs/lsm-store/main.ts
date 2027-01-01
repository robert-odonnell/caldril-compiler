import { LsmStore, StoreError } from "./store.ts";
import type { Options } from "./store.ts";
import { WalError, decode, encode } from "./wal.ts";

const OPTIONS: Options = { memtableLimit: 12, fanout: 3, blockSize: 4, bitsPerKey: 10 };
const KEYS = 40;

// A Lehmer generator: every product stays below 2^53, so the sequence is exact.
let seed = 20261128;
function next(bound: number): number {
  seed = (seed * 48271) % 2147483647;
  return seed % bound;
}

const keyName = (n: number): string => `k${String(n).padStart(2, "0")}`;
const shown = (value: string | undefined): string => value ?? "(none)";

// Compares every key the workload may have touched, and some it never wrote, with the model.
function mismatches(store: LsmStore, model: ReadonlyMap<string, string>): number {
  let wrong = 0;
  for (let n = 0; n < KEYS + 10; n++) {
    wrong += store.get(keyName(n)) === model.get(keyName(n)) ? 0 : 1;
  }
  return wrong;
}

function modelRange(model: ReadonlyMap<string, string>, from: string, to: string): string {
  const keys = Array.from(model.keys()).filter((key) => key >= from && key < to).sort();
  return keys.map((key) => `${key}=${shown(model.get(key))}`).join(" ");
}

const pairsText = (pairs: readonly [string, string][]): string => pairs.map(([key, value]) => `${key}=${value}`).join(" ");

// The workload: puts, deletes and reads on 40 keys, mirrored in a plain Map.
const store = new LsmStore(OPTIONS);
const model = new Map<string, string>();
const counts = { put: 0, delete: 0, read: 0, wrongReads: 0 };
for (let step = 1; step <= 360; step++) {
  const roll = next(100);
  const key = keyName(next(KEYS));
  if (roll < 60) {
    store.put(key, `v${step}`);
    model.set(key, `v${step}`);
    counts.put++;
  } else if (roll < 85) {
    store.delete(key);
    model.delete(key);
    counts.delete++;
  } else {
    counts.read++;
    counts.wrongReads += store.get(key) === model.get(key) ? 0 : 1;
  }
}
console.log(`workload: ${counts.put} puts, ${counts.delete} deletes, ${counts.read} reads (${counts.wrongReads} wrong); model has ${model.size} keys`);
console.log(`flushes ${store.flushes}, compactions ${store.compactions}, entries dropped by merges ${store.entriesDropped}`);
console.log(`runs per level ${store.runCounts().join(" ")}; memtable ${store.memtableSize}, log ${store.logLength} lines`);
for (const line of store.describeRuns()) {
  console.log(`  ${line}`);
}

// Point reads, with where each answer came from.
for (const n of [3, 7, 12, 21, 30, 38, 44]) {
  const [entry, where] = store.find(keyName(n));
  const state = entry === undefined ? "never written" : entry.slot.kind === "value" ? `${entry.slot.value} (seq ${entry.seq})` : `deleted (seq ${entry.seq})`;
  console.log(`get ${keyName(n)}: ${state}; source ${where}; model ${shown(model.get(keyName(n)))}`);
}
console.log(`keys differing from the model: ${mismatches(store, model)} of ${KEYS + 10}`);
const reads = store.reads;
console.log(
  `run lookups: ${reads.rangeSkips} skipped by key range, ${reads.filterChecks} filter checks, ` +
    `${reads.filterNegatives} ruled out, ${reads.blocksRead} blocks read, ${reads.falsePositives} false positives`,
);

// Range scans merge the memtable and every run.
console.log(`scan k10..k20: ${pairsText(store.scan("k10", "k20"))}`);
console.log(`  model:       ${modelRange(model, "k10", "k20")}`);
console.log(`scan k25.. limit 4: ${pairsText(store.scan("k25", "k99", 4))}`);
const everything = store.scan("", "l");
console.log(`full scan: ${everything.length} pairs, equal to the model ${pairsText(everything) === modelRange(model, "", "l")}`);

// Recovery: the runs and the log survive; the memtable is rebuilt by replaying the log.
const [recovered, replayed, givenUp] = LsmStore.recover(store.image(), OPTIONS);
console.log(`recovery: replayed ${replayed} log records, gave up ${givenUp}; differing keys ${mismatches(recovered, model)}`);

// A crash that tears the last log line loses only that write.
store.put("k07", "last-write");
const torn = store.image();
const tornLog = torn.log.map((line, i) => (i === torn.log.length - 1 ? line.slice(0, line.length - 3) : line));
const [afterCrash, kept, lost] = LsmStore.recover({ levels: torn.levels, log: tornLog }, OPTIONS);
console.log(`torn tail: replayed ${kept}, gave up ${lost}; k07 is ${shown(afterCrash.get("k07"))}, as before the lost write`);
console.log(`  differing keys ${mismatches(afterCrash, model)}; the live store has k07=${shown(store.get("k07"))}`);

// A full flush of the recovered store keeps every answer.
afterCrash.flush();
console.log(`after a flush: runs per level ${afterCrash.runCounts().join(" ")}, log ${afterCrash.logLength} lines, differing keys ${mismatches(afterCrash, model)}`);
for (const line of afterCrash.describeRuns()) {
  console.log(`  ${line}`);
}

// Log lines: a round trip, then damaged ones.
const line = encode({ kind: "put", seq: 7, key: "k01", value: "hello" });
const back = decode(line, 1);
console.log(`log line '${line}' decodes to ${back.kind} seq ${back.seq} key ${back.key}`);
console.log(`  delete encodes as '${encode({ kind: "delete", seq: 8, key: "k01" })}'`);
for (const damaged of [line.replace("hello", "hullo"), "put|7|k01", "nonsense", encode({ kind: "delete", seq: 9, key: "a|b" })]) {
  try {
    console.log(`decoded ${decode(damaged, 3).kind}`);
  } catch (error) {
    if (!(error instanceof WalError)) {
      throw error;
    }
    console.log(`WalError (${error.reason}) ${error.message}`);
  }
}
for (const [key, value] of [["bad|key", "v"], ["k01", ""]]) {
  try {
    store.put(key, value);
  } catch (error) {
    if (!(error instanceof StoreError)) {
      throw error;
    }
    console.log(`StoreError: ${error.message}`);
  }
}
