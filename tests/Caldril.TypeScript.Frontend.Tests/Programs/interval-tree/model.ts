import { compareKeys, overlaps } from "./interval.ts";
import type { Entry } from "./interval.ts";
import { IntervalTree } from "./tree.ts";

/** The minimal standard generator: x -> 48271 x mod (2^31 - 1). Products stay below 2^53. */
export class Lcg {
  private state: number;

  constructor(seed: number) {
    this.state = (seed % 2147483646) + 1;
  }

  /** An integer from 0 to bound - 1. */
  below(bound: number): number {
    this.state = (this.state * 48271) % 2147483647;
    return this.state % bound;
  }
}

export interface WorkloadShape {
  readonly steps: number;
  /** Start points are drawn from 0 to span - 1. */
  readonly span: number;
  /** Lengths are drawn from 0 to maxLength - 1 (0 makes a single point). */
  readonly maxLength: number;
  /** Out of 100 steps, how many insert. The rest remove and query. */
  readonly insertShare: number;
}

export interface WorkloadReport {
  readonly inserts: number;
  readonly removes: number;
  readonly stabs: number;
  readonly overlapQueries: number;
  readonly conflictQueries: number;
  readonly entriesCompared: number;
  readonly peakSize: number;
  readonly peakHeight: number;
  readonly finalSize: number;
  readonly mismatches: number;
}

function sameEntries<T>(a: readonly Entry<T>[], b: readonly Entry<T>[]): boolean {
  return a.length === b.length && a.every((entry, index) => entry.seq === b.at(index)?.seq);
}

/**
 * Drives a tree and a plain list with the same operations. The list answers every query by
 * looking at all its entries, and each answer of the tree must equal it.
 */
export function runWorkload(seed: number, shape: WorkloadShape): WorkloadReport {
  const random = new Lcg(seed);
  const tree = new IntervalTree<number>();
  const list: Entry<number>[] = [];
  const bruteForce = (low: number, high: number): Entry<number>[] =>
    list.filter((entry) => overlaps(entry, { low, high })).sort(compareKeys);
  const done = { inserts: 0, removes: 0, stabs: 0, overlapQueries: 0, conflictQueries: 0 };
  let entriesCompared = 0;
  let peakSize = 0;
  let peakHeight = 0;
  let mismatches = 0;

  for (let step = 0; step < shape.steps; step++) {
    const roll = random.below(100) - shape.insertShare;
    const low = random.below(shape.span);
    const high = low + random.below(shape.maxLength);
    if (roll < 0) {
      list.push(tree.insert(low, high, step));
      done.inserts += 1;
    } else if (roll < 20) {
      if (list.length > 0) {
        const victim = list.splice(random.below(list.length), 1).at(0);
        if (victim === undefined) throw new Error("Missing interval");
        const removed = tree.remove(victim.low, victim.high, (payload) => payload === victim.payload);
        mismatches += removed.seq === victim.seq ? 0 : 1;
        done.removes += 1;
      }
    } else if (roll < 45) {
      // A stabbing query is an overlap query with a single point.
      const expected = roll < 35 ? bruteForce(low, low) : bruteForce(low, high);
      const actual = roll < 35 ? tree.stab(low) : tree.overlapping(low, high);
      mismatches += sameEntries(actual, expected) ? 0 : 1;
      entriesCompared += expected.length;
      if (roll < 35) {
        done.stabs += 1;
      } else {
        done.overlapQueries += 1;
      }
    } else {
      const expected = bruteForce(low, high).at(0);
      const actual = tree.firstConflict(low, high);
      const agree = expected === undefined ? actual === undefined : actual !== undefined && actual.seq === expected.seq;
      mismatches += agree ? 0 : 1;
      done.conflictQueries += 1;
    }
    if (tree.size !== list.length || (step % 8 === 0 && tree.checkInvariants().length > 0)) {
      mismatches += 1;
    }
    peakSize = Math.max(peakSize, tree.size);
    peakHeight = Math.max(peakHeight, tree.height);
  }
  if (!sameEntries(tree.toArray(), [...list].sort(compareKeys)) || tree.checkInvariants().length > 0) {
    mismatches += 1;
  }
  return { ...done, entriesCompared, peakSize, peakHeight, finalSize: tree.size, mismatches };
}

/** The tallest an AVL tree of `size` nodes can be. */
export function avlHeightBound(size: number): number {
  // The sparsest tree of height h has least(h) = least(h - 1) + least(h - 2) + 1 nodes.
  let shorter = 0;
  let least = 1;
  let height = size < 1 ? 0 : 1;
  while (height > 0 && least + shorter + 1 <= size) {
    const next = least + shorter + 1;
    shorter = least;
    least = next;
    height += 1;
  }
  return height;
}
