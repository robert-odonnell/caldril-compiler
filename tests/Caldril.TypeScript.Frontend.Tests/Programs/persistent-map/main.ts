import { PMap } from "./hamt.ts";
import { crowdedKeys, hashNumber, hashString, hex, mix32, numberKeys, popCount, stringKeys } from "./hash.ts";
import type { KeyOps } from "./hash.ts";
import { EmptyError, History, PStack } from "./history.ts";

function shape<K, V>(map: PMap<K, V>): string {
  const s = map.stats();
  return `${map.size} entries, ${s.bitmaps} bitmaps, ${s.leaves} leaves, ${s.collisions} collision nodes (${s.collided} keys), depth ${s.depth}`;
}

console.log("-- hashes");
console.log(`fnv1a: "" ${hex(hashString(""))}, "a" ${hex(hashString("a"))}, "foobar" ${hex(hashString("foobar"))}`);
console.log(`mix32: 0 ${hex(mix32(0))}, 1 ${hex(mix32(1))}, -1 ${hex(mix32(-1))}; 2.5 is hashed as its text: ${hashNumber(2.5) === hashString("2.5")}`);
console.log(`popCount: 0 has ${popCount(0)}, ff00ff00 has ${popCount(0xff00ff00)}, ffffffff has ${popCount(-1)}, 80000000 has ${popCount(2147483648)}`);

console.log("-- versions that stay valid");
const PORTS = [
  "lisbon", "oslo", "bergen", "cadiz", "split", "riga", "genoa", "cork", "brest", "kiel", "gdansk", "tallinn",
  "porto", "bari", "varna", "piraeus", "rijeka", "turku", "malmo", "vigo", "ostend", "leith", "dover", "calais",
];
const versions: PMap<string, number>[] = [PMap.empty<string, number>(stringKeys())];
PORTS.forEach((port, index) => versions.push(versions[index].set(port, (index + 1) * 10)));
let intact = 0;
versions.forEach((version, count) => {
  const holdsItsOwn = PORTS.slice(0, count).every((port, index) => version.get(port) === (index + 1) * 10);
  const lacksLaterOnes = PORTS.slice(count).every((port) => !version.has(port));
  if (version.size === count && holdsItsOwn && lacksLaterOnes) intact++;
});
console.log(`${versions.length} versions of sizes 0 to ${PORTS.length}; ${intact} still hold exactly the keys they were made with`);
const latest = versions[PORTS.length];
console.log(`latest: ${shape(latest)}`);
for (const older of [23, 16, 8, 0]) {
  const [shared, total] = latest.sharedWith(versions[older]);
  console.log(`  of its ${total} nodes, ${shared} are the same objects as in version ${older}`);
}
const show = (value: number | undefined): string => (value === undefined ? "absent" : String(value));
const repriced = latest.set("oslo", 999);
const [kept, all] = repriced.sharedWith(latest);
console.log(`set oslo=999: size ${repriced.size}, oslo ${show(repriced.get("oslo"))} (before: ${show(latest.get("oslo"))}); ${kept} of ${all} nodes shared`);
const closed = repriced.delete("oslo").delete("riga");
console.log(`delete oslo, riga: size ${closed.size}, oslo ${show(closed.get("oslo"))}; the earlier version has oslo ${show(repriced.get("oslo"))}`);
console.log(`deleting an absent key answers the same map: ${latest.delete("atlantis") === latest}`);
console.log(`first keys in order now: ${closed.keys().sort().slice(0, 10).join(" ")}`);

console.log("-- generated operations against Map, with snapshots checked at the end");
function generator(seed: number): (limit: number) => number {
  let state = (seed % 2147483646) + 1;
  return (limit) => {
    state = (state * 48271) % 2147483647;
    return state % limit;
  };
}

function crossCheck<K>(title: string, ops: KeyOps<K>, makeKey: (n: number) => K, seed: number, keyRange: number): void {
  const next = generator(seed);
  const model = new Map<K, number>();
  const snapshots: [PMap<K, number>, Map<K, number>][] = [];
  let map = PMap.empty<K, number>(ops);
  let sets = 0;
  let deletes = 0;
  let absent = 0;
  let wrong = 0;
  for (let step = 1; step <= 800; step++) {
    const key = makeKey(next(keyRange));
    if (next(100) < 58) {
      map = map.set(key, step);
      model.set(key, step);
      sets++;
    } else {
      const before = map;
      map = map.delete(key);
      const had = model.delete(key);
      if ((map !== before) !== had) wrong++;
      if (had) deletes++;
      else absent++;
    }
    const probe = makeKey(next(keyRange));
    if (map.get(probe) !== model.get(probe) || map.size !== model.size) wrong++;
    if (step % 100 === 0) snapshots.push([map, new Map(model)]);
  }
  let changed = 0;
  for (const [snapshot, copy] of snapshots) {
    let same = snapshot.size === copy.size;
    for (const [key, value] of copy) {
      if (snapshot.get(key) !== value) same = false;
    }
    snapshot.forEach((key, value) => {
      if (copy.get(key) !== value) same = false;
    });
    if (!same) changed++;
  }
  console.log(`${title}: ${sets} sets, ${deletes} deletes, ${absent} absent, ${wrong} wrong; ${snapshots.length} snapshots, ${changed} changed`);
  console.log(`  ends with ${shape(map)}`);
}
crossCheck("number keys", numberKeys(), (n) => n * 37 - 5000, 41, 300);
crossCheck("string keys", stringKeys(), (n) => `key-${n}`, 42, 300);
crossCheck("string keys, 6-bit hash", crowdedKeys(6), (n) => `key-${n}`, 43, 300);

console.log("-- one shape for one set of keys");
const numbers = numberKeys();
let ascending = PMap.empty<number, string>(numbers);
let descending = PMap.empty<number, string>(numbers);
let trimmed = PMap.empty<number, string>(numbers);
for (let n = 0; n < 400; n++) {
  ascending = ascending.set(n, `#${n}`);
  descending = descending.set(399 - n, `#${399 - n}`);
}
for (let n = 0; n < 600; n++) trimmed = trimmed.set((n * 7) % 600, "x");
for (let n = 400; n < 600; n++) trimmed = trimmed.delete(n);
console.log(`0..399 ascending: ${shape(ascending)}`);
const prints = [ascending, descending, trimmed, ascending.delete(0)].map((map) => hex(map.fingerprint()));
console.log(`fingerprints (ascending, descending, 600 keys cut to 400, without key 0): ${prints.join(" ")}`);
let evens = ascending;
for (let n = 1; n < 400; n += 2) evens = evens.delete(n);
let keySum = 0;
evens.forEach((key) => {
  keySum += key;
});
console.log(`odd keys deleted: ${shape(evens)}; keys sum to ${keySum}`);
let drained = evens;
for (let n = 0; n < 400; n += 2) drained = drained.delete(n);
console.log(`all deleted: ${shape(drained)}; the first still has ${ascending.size}`);

console.log("-- forced collisions");
let tight = PMap.empty<string, number>(crowdedKeys(3));
PORTS.forEach((port, index) => {
  tight = tight.set(port, index);
});
console.log(`3-bit hash: ${shape(tight)}; all found: ${PORTS.every((port, index) => tight.get(port) === index)}`);
const updated = tight.set("kiel", -1);
console.log(`update inside a collision node: size ${updated.size}, kiel ${show(updated.get("kiel"))} (before: ${show(tight.get("kiel"))})`);
let thinned = tight;
for (const port of PORTS.slice(0, 18)) thinned = thinned.delete(port);
console.log(`18 deleted: ${shape(thinned)}`);
console.log(`  left: ${thinned.keys().sort().join(" ")}`);
const constant: KeyOps<string> = { hash: () => 7, equals: (a, b) => a === b };
let pile = PMap.empty<string, number>(constant);
PORTS.forEach((port, index) => {
  pile = pile.set(port, index);
});
console.log(`one hash: ${shape(pile)}; calais ${show(pile.get("calais"))}, atlantis ${show(pile.get("atlantis"))}`);
for (const port of PORTS.slice(1)) pile = pile.delete(port);
console.log(`down to one key: ${shape(pile)}; lisbon ${show(pile.get("lisbon"))}`);

console.log("-- an undo history of map versions on persistent stacks");
type Settings = PMap<string, string>;
type Step = (history: History<Settings>) => History<Settings>;
const render = (settings: Settings): string => {
  const pairs = settings.keys().sort().map((key) => `${key}=${settings.get(key) ?? "?"}`);
  return `{${pairs.join(", ")}}`;
};
const put = (key: string, value: string): Step => (history) => history.commit(history.present.set(key, value));
const undo: Step = (history) => history.undo();
const redo: Step = (history) => history.redo();
const steps: [string, Step][] = [
  ["set theme=dark", put("theme", "dark")],
  ["set font=mono", put("font", "mono")],
  ["set theme=light", put("theme", "light")],
  ["delete font", (history) => history.commit(history.present.delete("font"))],
  ["undo", undo],
  ["undo", undo],
  ["redo", redo],
  ["set tabs=4", put("tabs", "4")],
  ["redo", redo],
  ["undo", undo],
  ["undo", undo],
  ["undo", undo],
  ["undo", undo],
  ["undo", undo],
];
let history = History.startingAt<Settings>(PMap.empty<string, string>(stringKeys()));
for (const [label, step] of steps) {
  try {
    history = step(history);
    console.log(`${label.padEnd(15)} ${render(history.present)}, ${history.undoable} to undo, ${history.redoable} to redo`);
  } catch (error) {
    if (!(error instanceof EmptyError)) throw error;
    console.log(`${label.padEnd(15)} ${error.name}: ${error.message}; still ${render(history.present)}`);
  }
}
const base = PStack.of(1, 2, 3);
const pushed = base.push(4);
const popped = base.pop();
console.log(`stacks: base [${base.toArray().join(" ")}], pushed [${pushed.toArray().join(" ")}], popped [${popped.toArray().join(" ")}], top ${popped.peek()}`);
try {
  console.log(`popped an empty stack to size ${PStack.empty<number>().pop().size}`);
} catch (error) {
  if (!(error instanceof EmptyError)) throw error;
  console.log(`empty stack: ${error.name} on ${error.operation}; is empty: ${PStack.empty<number>().isEmpty}`);
}
