// Snapshots arrive sorted by path. A merge walk classifies each path once,
// including paths after one of the two snapshots has been exhausted.
interface Entry {
  path: string;
  digest: string;
  bytes: number;
}

type Change =
  | { kind: "add"; entry: Entry }
  | { kind: "remove"; entry: Entry }
  | { kind: "replace"; before: Entry; after: Entry };

function validate(entries: readonly Entry[]): void {
  for (let i = 1; i < entries.length; i++) {
    if (entries[i - 1].path >= entries[i].path) {
      throw new Error(`duplicate or unordered path: ${entries[i].path}`);
    }
  }
}

function compare(before: readonly Entry[], after: readonly Entry[]): Change[] {
  validate(before);
  validate(after);
  const changes: Change[] = [];
  let i = 0;
  let j = 0;
  while (i < before.length && j < after.length) {
    const old = before[i];
    const next = after[j];
    if (old.path < next.path) {
      changes.push({ kind: "remove", entry: old });
      i++;
    } else if (old.path > next.path) {
      changes.push({ kind: "add", entry: next });
      j++;
    } else {
      if (old.digest !== next.digest || old.bytes !== next.bytes) {
        changes.push({ kind: "replace", before: old, after: next });
      }
      i++;
      j++;
    }
  }
  while (i < before.length) changes.push({ kind: "remove", entry: before[i++] });
  while (j < after.length) changes.push({ kind: "add", entry: after[j++] });
  return changes;
}

function describe(name: string, changes: Change[]): void {
  console.log(`${name}: ${changes.length} changed paths`);
  let growth = 0;
  for (const change of changes) {
    switch (change.kind) {
      case "add":
        growth += change.entry.bytes;
        console.log(`  + ${change.entry.path} ${change.entry.digest}`);
        break;
      case "remove":
        growth -= change.entry.bytes;
        console.log(`  - ${change.entry.path} ${change.entry.digest}`);
        break;
      case "replace":
        growth += change.after.bytes - change.before.bytes;
        console.log(`  ~ ${change.after.path} ${change.before.digest} -> ${change.after.digest}`);
        break;
    }
  }
  console.log(`  byte delta ${growth}`);
}

const first: Entry[] = [
  { path: "docs/api", digest: "aad0", bytes: 1120 },
  { path: "docs/index", digest: "c51b", bytes: 125 },
  { path: "logo", digest: "00c4", bytes: 98 },
];
const second: Entry[] = [
  { path: "docs/faq", digest: "bf01", bytes: 816 },
  { path: "docs/index", digest: "0c45", bytes: 160 },
  { path: "logo", digest: "00c4", bytes: 98 },
  { path: "map", digest: "2e8a", bytes: 210 },
];

describe("initial", compare([], first));
describe("refresh", compare(first, second));
describe("unchanged", compare(second, second));
describe("retire", compare(second, []));
try {
  compare(first, [...second, second[0]]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
