import { checkInterval, compareKeys, IntervalNotFoundError } from "./interval.ts";
import type { Entry, Interval, Keyed } from "./interval.ts";

class TreeNode<T> {
  entry: Entry<T>;
  left: TreeNode<T> | undefined = undefined;
  right: TreeNode<T> | undefined = undefined;
  height = 1;
  /** The largest end point in this node's subtree. */
  maxHigh: number;

  constructor(entry: Entry<T>) {
    this.entry = entry;
    this.maxHigh = entry.high;
  }
}

function heightOf<T>(node: TreeNode<T> | undefined): number {
  return node === undefined ? 0 : node.height;
}

function maxHighOf<T>(node: TreeNode<T> | undefined): number {
  return node === undefined ? -Infinity : node.maxHigh;
}

function refresh<T>(node: TreeNode<T>): void {
  node.height = 1 + Math.max(heightOf(node.left), heightOf(node.right));
  node.maxHigh = Math.max(node.entry.high, maxHighOf(node.left), maxHighOf(node.right));
}

/** Lifts `pivot`, a child of `node`, above it: a right rotation when it is the left child. */
function rotate<T>(node: TreeNode<T>, pivot: TreeNode<T>): TreeNode<T> {
  if (node.left === pivot) {
    node.left = pivot.right;
    pivot.right = node;
  } else {
    node.right = pivot.left;
    pivot.left = node;
  }
  refresh(node);
  refresh(pivot);
  return pivot;
}

function rebalance<T>(node: TreeNode<T>): TreeNode<T> {
  refresh(node);
  const lean = heightOf(node.left) - heightOf(node.right);
  if (lean > 1 && node.left !== undefined) {
    // A left child that leans right is rotated first (the double rotation).
    const left = node.left;
    node.left = left.right !== undefined && left.right.height > heightOf(left.left) ? rotate(left, left.right) : left;
    return rotate(node, node.left);
  }
  if (lean < -1 && node.right !== undefined) {
    const right = node.right;
    node.right = right.left !== undefined && right.left.height > heightOf(right.right) ? rotate(right, right.left) : right;
    return rotate(node, node.right);
  }
  return node;
}

/** An AVL tree of closed intervals, each node carrying the largest end point below it. */
export class IntervalTree<T> {
  private root: TreeNode<T> | undefined = undefined;
  private count = 0;
  private nextSeq = 1;

  get size(): number {
    return this.count;
  }

  get height(): number {
    return heightOf(this.root);
  }

  insert(low: number, high: number, payload: T): Entry<T> {
    checkInterval(low, high);
    const entry: Entry<T> = { low, high, seq: this.nextSeq, payload };
    this.nextSeq += 1;
    this.root = this.insertInto(this.root, entry);
    this.count += 1;
    return entry;
  }

  private insertInto(node: TreeNode<T> | undefined, entry: Entry<T>): TreeNode<T> {
    if (node === undefined) {
      return new TreeNode(entry);
    }
    if (compareKeys(entry, node.entry) < 0) {
      node.left = this.insertInto(node.left, entry);
    } else {
      node.right = this.insertInto(node.right, entry);
    }
    return rebalance(node);
  }

  /**
   * Removes the oldest stored interval with exactly these end points whose payload `matches`
   * accepts (any payload when it is omitted), and returns it.
   */
  remove(low: number, high: number, matches?: (payload: T) => boolean): Entry<T> {
    checkInterval(low, high);
    const twins: Entry<T>[] = [];
    this.collectExact(this.root, { low, high, seq: 0 }, twins);
    const found = twins.find((entry) => matches === undefined || matches(entry.payload));
    if (found === undefined) {
      throw new IntervalNotFoundError(low, high, twins.length);
    }
    this.root = this.removeFrom(this.root, found);
    this.count -= 1;
    return found;
  }

  /** Collects the entries with the end points of `probe`, whose `seq` is below every stored one. */
  private collectExact(node: TreeNode<T> | undefined, probe: Keyed, out: Entry<T>[]): void {
    if (node === undefined) {
      return;
    }
    if (node.entry.low === probe.low && node.entry.high === probe.high) {
      this.collectExact(node.left, probe, out);
      out.push(node.entry);
      this.collectExact(node.right, probe, out);
    } else {
      this.collectExact(compareKeys(probe, node.entry) < 0 ? node.left : node.right, probe, out);
    }
  }

  private removeFrom(node: TreeNode<T> | undefined, key: Keyed): TreeNode<T> | undefined {
    if (node === undefined) {
      return undefined;
    }
    const order = compareKeys(key, node.entry);
    if (order < 0) {
      node.left = this.removeFrom(node.left, key);
    } else if (order > 0) {
      node.right = this.removeFrom(node.right, key);
    } else if (node.left === undefined) {
      return node.right;
    } else if (node.right === undefined) {
      return node.left;
    } else {
      // Two children: the in-order successor takes this node's place.
      let successor = node.right;
      while (successor.left !== undefined) {
        successor = successor.left;
      }
      node.entry = successor.entry;
      node.right = this.removeFrom(node.right, successor.entry);
    }
    return rebalance(node);
  }

  /** Every stored interval that contains `point`, in key order. */
  stab(point: number): Entry<T>[] {
    return this.overlapping(point, point);
  }

  /** Every stored interval that shares at least one point with [low, high], in key order. */
  overlapping(low: number, high: number): Entry<T>[] {
    checkInterval(low, high);
    const out: Entry<T>[] = [];
    this.collectOverlaps(this.root, low, high, out);
    return out;
  }

  private collectOverlaps(node: TreeNode<T> | undefined, low: number, high: number, out: Entry<T>[]): void {
    if (node === undefined || node.maxHigh < low) {
      return; // Nothing below ends late enough.
    }
    this.collectOverlaps(node.left, low, high, out);
    if (node.entry.low <= high) {
      if (node.entry.high >= low) {
        out.push(node.entry);
      }
      // Everything on the right starts at or after this node, so it is worth a look only here.
      this.collectOverlaps(node.right, low, high, out);
    }
  }

  /** The first stored interval in key order that overlaps [low, high], found along one path. */
  firstConflict(low: number, high: number): Entry<T> | undefined {
    checkInterval(low, high);
    let node = this.root;
    while (node !== undefined && node.maxHigh >= low) {
        if (maxHighOf(node.left) >= low) {
        // Some interval on the left ends late enough. If none of them overlaps, they all start
        // after `high`, and so does everything from this node on: the answer is on the left.
        node = node.left;
      } else if (node.entry.low > high) {
        return undefined;
      } else if (node.entry.high >= low) {
        return node.entry;
      } else {
        node = node.right;
      }
    }
    return undefined;
  }

  /** Everything stored, in key order: every interval overlaps the whole line. */
  toArray(): Entry<T>[] {
    return this.overlapping(-Infinity, Infinity);
  }

  /** The tree as nested brackets, each node as `[low,high]^maxHigh`. */
  shape(): string {
    return this.shapeOf(this.root);
  }

  private shapeOf(node: TreeNode<T> | undefined): string {
    if (node === undefined) {
      return ".";
    }
    const self = `[${node.entry.low},${node.entry.high}]^${node.maxHigh}`;
    if (node.left === undefined && node.right === undefined) {
      return self;
    }
    return `(${this.shapeOf(node.left)} ${self} ${this.shapeOf(node.right)})`;
  }

  /** Recomputes what the tree maintains incrementally and names every rule that is broken. */
  checkInvariants(): string[] {
    const broken = new Set<string>();
    const inOrder: Entry<T>[] = [];
    // Returns [height, maxHigh] of the subtree, both recomputed from scratch.
    const visit = (node: TreeNode<T> | undefined): [number, number] => {
      if (node === undefined) {
        return [0, -Infinity];
      }
      const [leftHeight, leftMax] = visit(node.left);
      const previous = inOrder.at(-1);
      if (previous !== undefined && compareKeys(previous, node.entry) >= 0) {
        broken.add("ordering");
      }
      inOrder.push(node.entry);
      const [rightHeight, rightMax] = visit(node.right);
      const height = 1 + Math.max(leftHeight, rightHeight);
      const maxHigh = Math.max(node.entry.high, leftMax, rightMax);
      if (Math.abs(leftHeight - rightHeight) > 1 || node.height !== height) {
        broken.add("balance");
      }
      if (node.maxHigh !== maxHigh) {
        broken.add("max-end");
      }
      return [height, maxHigh];
    };
    visit(this.root);
    if (inOrder.length !== this.count) {
      broken.add("count");
    }
    return [...broken];
  }
}

/** The parts of [low, high] that none of the intervals covers. They are in key order and all touch it. */
export function gapsWithin(low: number, high: number, sorted: readonly Interval[]): Interval[] {
  const gaps: Interval[] = [];
  let cursor = low;
  for (const interval of sorted) {
    if (interval.low > cursor) {
      gaps.push({ low: cursor, high: interval.low - 1 });
    }
    cursor = Math.max(cursor, interval.high + 1);
  }
  if (cursor <= high) {
    gaps.push({ low: cursor, high });
  }
  return gaps;
}
