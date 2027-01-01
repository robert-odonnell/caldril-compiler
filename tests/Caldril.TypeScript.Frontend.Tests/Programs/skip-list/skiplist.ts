import type { LevelSource } from "./levels.ts";

export type Comparator<K> = (a: K, b: K) => number;

export interface Entry<K, V> {
  readonly key: K;
  readonly value: V;
}

export class SkipListError extends Error {
  readonly index: number;
  readonly size: number;

  constructor(index: number, size: number) {
    super(`index ${index} is outside a list of ${size}`);
    this.name = "SkipListError";
    this.index = index;
    this.size = size;
  }
}

/**
 * The links out of one position. `next[i]` is the following node on level i and `span[i]` is
 * how many bottom-level steps away it is (the end of the list counts as one more position).
 */
class Tower<K, V> {
  readonly next: (SkipNode<K, V> | undefined)[] = [];
  readonly span: number[] = [];

  constructor(height: number, span: number) {
    for (let level = 0; level < height; level++) {
      this.next.push(undefined);
      this.span.push(span);
    }
  }

  get height(): number {
    return this.next.length;
  }
}

class SkipNode<K, V> extends Tower<K, V> {
  readonly key: K;
  value: V;

  constructor(key: K, value: V, height: number) {
    super(height, 0);
    this.key = key;
    this.value = value;
  }
}

/** Where a search for a key stopped: the last node before the key, the node after that, and how many came before. */
interface Stop<K, V> {
  readonly before: SkipNode<K, V> | undefined;
  readonly after: SkipNode<K, V> | undefined;
  readonly position: number;
}

/** An ordered map. Positions run from 1; the head tower stands at position 0. */
export class SkipListMap<K, V> {
  private readonly head: Tower<K, V>;
  private readonly compare: Comparator<K>;
  private readonly levels: LevelSource;
  private count = 0;

  constructor(compare: Comparator<K>, levels: LevelSource) {
    this.compare = compare;
    this.levels = levels;
    this.head = new Tower<K, V>(levels.maxLevel, 1);
  }

  get size(): number {
    return this.count;
  }

  /** Walks down from the top level past every key that sorts before `key`. */
  private seek(key: K): Stop<K, V> {
    let tower = this.head;
    let before: SkipNode<K, V> | undefined = undefined;
    let position = 0;
    for (let level = this.head.height - 1; level >= 0; level--) {
      for (let next = tower.next[level]; next !== undefined && this.compare(next.key, key) < 0; next = next.next[level]) {
        position += tower.span[level];
        tower = next;
        before = next;
      }
    }
    return { before, after: tower.next[0], position };
  }

  /** For each level, the last tower before `key` and its position: what an update has to relink. */
  private path(key: K): [Tower<K, V>[], number[]] {
    const towers: Tower<K, V>[] = [];
    const positions: number[] = [];
    let tower = this.head;
    let position = 0;
    for (let level = this.head.height - 1; level >= 0; level--) {
      for (let next = tower.next[level]; next !== undefined && this.compare(next.key, key) < 0; next = next.next[level]) {
        position += tower.span[level];
        tower = next;
      }
      towers.push(tower);
      positions.push(position);
    }
    return [towers.reverse(), positions.reverse()];
  }

  /** Stores a value under a key. Returns true when the key is new. */
  set(key: K, value: V): boolean {
    const [towers, positions] = this.path(key);
    const existing = towers[0].next[0];
    if (existing !== undefined && this.compare(existing.key, key) === 0) {
      existing.value = value;
      return false;
    }
    const node = new SkipNode(key, value, this.levels.next());
    const position = positions[0] + 1;
    for (let level = 0; level < this.head.height; level++) {
      const before = towers[level];
      if (level < node.height) {
        node.next[level] = before.next[level];
        node.span[level] = positions[level] + before.span[level] + 1 - position;
        before.next[level] = node;
        before.span[level] = position - positions[level];
      } else {
        before.span[level] += 1; // The link passes over the new node.
      }
    }
    this.count += 1;
    return true;
  }

  delete(key: K): boolean {
    const [towers] = this.path(key);
    const target = towers[0].next[0];
    if (target === undefined || this.compare(target.key, key) !== 0) {
      return false;
    }
    for (let level = 0; level < this.head.height; level++) {
      const before = towers[level];
      if (before.next[level] === target) {
        before.next[level] = target.next[level];
        before.span[level] += target.span[level] - 1;
      } else {
        before.span[level] -= 1;
      }
    }
    this.count -= 1;
    return true;
  }

  get(key: K): V | undefined {
    const node = this.seek(key).after;
    return node !== undefined && this.compare(node.key, key) === 0 ? node.value : undefined;
  }

  has(key: K): boolean {
    const node = this.seek(key).after;
    return node !== undefined && this.compare(node.key, key) === 0;
  }

  /** The entry with the greatest key not after `key`: the key itself, or else the last one before it. */
  floor(key: K): Entry<K, V> | undefined {
    const { before, after } = this.seek(key);
    return after !== undefined && this.compare(after.key, key) === 0 ? after : before;
  }

  /** The entry with the least key not before `key`. */
  ceiling(key: K): Entry<K, V> | undefined {
    return this.seek(key).after;
  }

  /** How many keys come before `key`, whether or not it is present. */
  rank(key: K): number {
    return this.seek(key).position;
  }

  /** The entry with `index` keys before it, found by adding up spans. */
  select(index: number): Entry<K, V> {
    if (!Number.isInteger(index) || index < 0 || index >= this.count) {
      throw new SkipListError(index, this.count);
    }
    let tower = this.head;
    let found: SkipNode<K, V> | undefined = undefined;
    let remaining = index + 1;
    for (let level = this.head.height - 1; level >= 0; level--) {
      for (let next = tower.next[level]; next !== undefined && tower.span[level] <= remaining; next = next.next[level]) {
        remaining -= tower.span[level];
        tower = next;
        found = next;
      }
    }
    if (found === undefined) {
      throw new SkipListError(index, this.count);
    }
    return found;
  }

  /** Calls `visit` for every entry with low <= key <= high, in order, and returns how many there were. */
  range(low: K, high: K, visit: (key: K, value: V) => void): number {
    let visited = 0;
    let node = this.seek(low).after;
    while (node !== undefined && this.compare(node.key, high) <= 0) {
      visit(node.key, node.value);
      visited += 1;
      node = node.next[0];
    }
    return visited;
  }

  keys(): K[] {
    const keys: K[] = [];
    for (let node = this.head.next[0]; node !== undefined; node = node.next[0]) {
      keys.push(node.key);
    }
    return keys;
  }

  /** How many towers have each height: index 0 counts the towers of one level. */
  levelHistogram(): number[] {
    const histogram: number[] = this.head.next.map(() => 0);
    for (let node = this.head.next[0]; node !== undefined; node = node.next[0]) {
      histogram[node.height - 1] += 1;
    }
    return histogram;
  }

  /** One line per level in use, top first: the keys linked on it, then the span of each link. */
  draw(show: (key: K) => string): string[] {
    const labels = this.keys().map(show);
    const width = labels.reduce((widest, label) => Math.max(widest, label.length), 1);
    const lines: string[] = [];
    for (let level = this.head.height - 1; level >= 0; level--) {
      if (this.head.next[level] === undefined && level > 0) {
        continue;
      }
      let cells = "";
      let index = 0;
      const spans: number[] = [this.head.span[level]];
      for (let node = this.head.next[0]; node !== undefined; node = node.next[0]) {
        const label = labels[index];
        index += 1;
        if (level < node.height) {
          cells += `${"-".repeat(width - label.length + 1)}> ${label} `;
          spans.push(node.span[level]);
        } else {
          cells += "-".repeat(width + 4);
        }
      }
      lines.push(`L${level + 1} head ${cells}-> end   spans ${spans.join(" ")}`);
    }
    return lines;
  }

  /** Checks every level: keys ascending, and each span equal to the distance it claims. */
  checkInvariants(): string[] {
    const problems: string[] = [];
    const positions = new Map<SkipNode<K, V>, number>();
    let last = 0;
    for (let node = this.head.next[0]; node !== undefined; node = node.next[0]) {
      last += 1;
      positions.set(node, last);
    }
    if (last !== this.count) {
      problems.push(`size says ${this.count}, level 1 links ${last}`);
    }
    for (let level = 0; level < this.head.height; level++) {
      let tower = this.head;
      let from = 0;
      for (let next = tower.next[level]; next !== undefined; next = next.next[level]) {
        const to = positions.get(next) ?? -1;
        if (tower.span[level] !== to - from) {
          problems.push(`level ${level + 1}: span ${tower.span[level]} from position ${from} to ${to}`);
        }
        const after = next.next[level];
        if (after !== undefined && this.compare(next.key, after.key) >= 0) {
          problems.push(`level ${level + 1}: keys out of order after position ${to}`);
        }
        tower = next;
        from = to;
      }
      if (tower.span[level] !== last + 1 - from) {
        problems.push(`level ${level + 1}: last span ${tower.span[level]} from position ${from}`);
      }
    }
    return problems;
  }
}
