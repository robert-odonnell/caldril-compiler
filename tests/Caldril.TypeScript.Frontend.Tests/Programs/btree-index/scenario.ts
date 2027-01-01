import { BTree } from "./btree.ts";
import type { Entry, TreeStats } from "./btree.ts";
import type { Keyed, KeySpace } from "./keys.ts";
import { Lcg, SortedModel } from "./model.ts";

export class MismatchError extends Error {
  readonly step: number;

  constructor(step: number, what: string) {
    super(`step ${step}: ${what}`);
    this.name = "MismatchError";
    this.step = step;
  }
}

export interface ScenarioPlan {
  readonly degree: number;
  readonly seed: number;
  readonly steps: number;
  readonly keyRange: number;
}

export type Counter = "added" | "updated" | "removed" | "absent" | "lookups" | "hits" | "scans" | "scanned" | "checks";

export interface ScenarioReport {
  readonly counts: Readonly<Record<Counter, number>>;
  readonly stats: TreeStats;
  readonly splits: number;
  readonly merges: number;
  readonly borrows: number;
  readonly digest: number;
}

function verify(step: number, holds: boolean, what: string): void {
  if (!holds) throw new MismatchError(step, what);
}

function sameEntry<K>(space: KeySpace<K>, a: Entry<K, number> | undefined, b: [K, number] | undefined): boolean {
  if (a === undefined || b === undefined) return a === undefined && b === undefined;
  return space.compare(a.key, b[0]) === 0 && a.value === b[1];
}

/** Compares the whole tree with the model, entry by entry, and folds the keys into a digest. */
function compareAll<K>(space: KeySpace<K>, tree: BTree<K, number>, model: SortedModel<K, number>, step: number): number {
  const expected = model.entries();
  let at = 0;
  let digest = 7;
  tree.forEach((key, value) => {
    verify(step, at < expected.length, `the tree has an extra key ${space.show(key)}`);
    verify(step, sameEntry(space, { key, value }, expected[at]), `entry ${at} is ${space.show(key)}`);
    for (const letter of space.show(key)) {
      digest = (digest * 31 + (letter.codePointAt(0) ?? 0)) % 1000003;
    }
    at++;
  });
  verify(step, at === expected.length && tree.size === model.size, `the tree has ${at} keys, the model ${expected.length}`);
  return digest;
}

/**
 * Drives a tree and the sorted-array model with the same generated operations, comparing every
 * answer, then empties the tree key by key in a shuffled order.
 */
export function runScenario<K>(space: KeySpace<K>, plan: ScenarioPlan): ScenarioReport {
  const tree = new BTree<K, number>(plan.degree, space.compare);
  const model = new SortedModel<K, number>(space.compare);
  const random = new Lcg(plan.seed);
  const counts: Record<Counter, number> = { added: 0, updated: 0, removed: 0, absent: 0, lookups: 0, hits: 0, scans: 0, scanned: 0, checks: 0 };

  for (let step = 1; step <= plan.steps; step++) {
    const roll = random.below(100);
    const key = space.make(random.below(plan.keyRange));
    const name = space.show(key);
    // The first third of the run mostly grows the tree; afterwards removals nearly keep pace.
    const growing = step * 3 < plan.steps;
    if (roll < (growing ? 70 : 42)) {
      const fresh = tree.set(key, step);
      verify(step, fresh === model.set(key, step), `set ${name} answered ${fresh}`);
      if (fresh) counts.added++;
      else counts.updated++;
    } else if (roll < 82) {
      const gone = tree.delete(key);
      verify(step, gone === model.delete(key), `delete ${name} answered ${gone}`);
      if (gone) counts.removed++;
      else counts.absent++;
    } else if (roll < 94) {
      const got = tree.get(key);
      verify(step, got === model.get(key), `get ${name} differs`);
      verify(step, sameEntry(space, tree.ceiling(key), model.ceiling(key)), `ceiling ${name} differs`);
      counts.lookups++;
      if (got !== undefined) counts.hits++;
    } else {
      const other = space.make(random.below(plan.keyRange));
      const [low, high] = space.compare(key, other) <= 0 ? [key, other] : [other, key];
      const expected = model.range(low, high);
      const found: Entry<K, number>[] = [];
      const seen = tree.range(low, high, (k, value) => found.push({ key: k, value }));
      verify(step, seen === expected.length && found.length === seen, `range from ${space.show(low)} found ${seen}`);
      for (let i = 0; i < found.length; i++) {
        verify(step, sameEntry(space, found[i], expected[i]), `range from ${space.show(low)} differs at ${i}`);
      }
      counts.scans++;
      counts.scanned += seen;
    }
    if (step % 25 === 0) {
      tree.validate(space.show);
      counts.checks++;
    }
  }

  const stats = tree.validate(space.show);
  const report = { counts, stats, splits: tree.splits, merges: tree.merges, borrows: tree.borrows };
  const digest = compareAll(space, tree, model, plan.steps);
  for (let step = plan.steps + 1; model.size > 0; step++) {
    const [key] = model.entries()[random.below(model.size)];
    verify(step, tree.delete(key) && model.delete(key), `draining ${space.show(key)} failed`);
    if (model.size % 16 === 0) {
      const left = tree.validate(space.show);
      compareAll(space, tree, model, step);
      verify(step, model.size > 0 || left.height === 1, `the empty tree has height ${left.height}`);
      counts.checks++;
    }
  }
  return { ...report, digest };
}

/** Loads records that carry their own key; answers how many replaced an earlier record. */
export function bulkLoad<K, R extends Keyed<K>>(tree: BTree<K, R>, records: ReadonlyArray<R>): number {
  let replaced = 0;
  for (const record of records) {
    if (!tree.set(record.key, record)) replaced++;
  }
  return replaced;
}
