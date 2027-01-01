export type Comparator<K> = (a: K, b: K) => number;

export interface Entry<K, V> {
  readonly key: K;
  readonly value: V;
}

export class BTreeError extends Error {
  readonly rule: string;

  constructor(rule: string, detail: string) {
    super(detail);
    this.name = "BTreeError";
    this.rule = rule;
  }
}

export interface TreeStats {
  readonly height: number;
  readonly nodes: number;
  readonly keys: number;
  readonly minFill: number;
  readonly maxFill: number;
}

class BNode<K, V> {
  entries: Entry<K, V>[] = [];
  children: BNode<K, V>[] = [];

  get isLeaf(): boolean {
    return this.children.length === 0;
  }
}

interface Walk<K> {
  nodes: number;
  keys: number;
  leafDepth: number;
  minFill: number;
  maxFill: number;
  previous: { readonly key: K } | undefined;
}

/**
 * A B-tree of minimum degree t: every node but the root holds t-1 to 2t-1 keys, and all leaves are at the
 * same depth. Insertion splits full nodes on the way down; deletion tops up thin nodes on the way down.
 */
export class BTree<K, V> {
  readonly degree: number;
  private readonly compare: Comparator<K>;
  private readonly maxKeys: number;
  private root: BNode<K, V> = new BNode<K, V>();
  private count = 0;
  splits = 0;
  merges = 0;
  borrows = 0;

  constructor(degree: number, compare: Comparator<K>) {
    if (!Number.isInteger(degree) || degree < 2) {
      throw new BTreeError("degree", `minimum degree must be an integer of at least 2, got ${degree}`);
    }
    this.degree = degree;
    this.compare = compare;
    this.maxKeys = 2 * degree - 1;
  }

  get size(): number {
    return this.count;
  }

  get(key: K): V | undefined {
    const found = this.ceiling(key);
    return found !== undefined && this.compare(found.key, key) === 0 ? found.value : undefined;
  }

  /** The entry with the smallest key that is not below the given one. */
  ceiling(key: K): Entry<K, V> | undefined {
    let best: Entry<K, V> | undefined = undefined;
    let node = this.root;
    for (;;) {
      const i = this.lowerBound(node, key);
      if (i < node.entries.length) best = node.entries[i];
      if (node.isLeaf || this.holds(node, i, key)) return best;
      node = node.children[i];
    }
  }

  /** Stores a value; answers true when the key is new. */
  set(key: K, value: V): boolean {
    if (this.root.entries.length === this.maxKeys) {
      const top = new BNode<K, V>();
      top.children.push(this.root);
      this.root = top;
      this.splitChild(top, 0);
    }
    let node = this.root;
    for (;;) {
      let i = this.lowerBound(node, key);
      if (!node.isLeaf && !this.holds(node, i, key) && node.children[i].entries.length === this.maxKeys) {
        // The middle key of the split child moves up to position i: the key may be that one.
        this.splitChild(node, i);
        if (this.compare(key, node.entries[i].key) > 0) i++;
      }
      if (this.holds(node, i, key)) {
        node.entries[i] = { key, value };
        return false;
      }
      if (node.isLeaf) {
        node.entries.splice(i, 0, { key, value });
        this.count++;
        return true;
      }
      node = node.children[i];
    }
  }

  /** Removes a key; answers whether it was present. */
  delete(key: K): boolean {
    const removed = this.removeFrom(this.root, key);
    if (this.root.entries.length === 0 && !this.root.isLeaf) this.root = this.root.children[0];
    if (removed) this.count--;
    return removed;
  }

  forEach(visit: (key: K, value: V) => void): void {
    this.walk(this.root, visit);
  }

  /** Visits the keys from low (included) up to high (excluded); answers how many. */
  range(low: K, high: K, visit: (key: K, value: V) => void): number {
    let seen = 0;
    this.scan(this.root, low, high, (key, value) => {
      seen++;
      visit(key, value);
    });
    return seen;
  }

  describe(show: (key: K) => string): string {
    return this.describeNode(this.root, show);
  }

  /** Checks every structural invariant and throws a BTreeError naming the first one broken. */
  validate(show: (key: K) => string): TreeStats {
    const walk: Walk<K> = { nodes: 0, keys: 0, leafDepth: -1, minFill: this.maxKeys, maxFill: 0, previous: undefined };
    this.check(this.root, 1, walk, show);
    if (walk.keys !== this.count) {
      throw new BTreeError("count", `the tree holds ${walk.keys} keys but reports ${this.count}`);
    }
    const minFill = walk.nodes === 1 ? 0 : walk.minFill;
    return { height: walk.leafDepth, nodes: walk.nodes, keys: walk.keys, minFill, maxFill: walk.maxFill };
  }

  private check(node: BNode<K, V>, depth: number, walk: Walk<K>, show: (key: K) => string): void {
    const held = node.entries.length;
    walk.nodes++;
    if (held > this.maxKeys) {
      throw new BTreeError("overflow", `a node at depth ${depth} holds ${held} keys, more than ${this.maxKeys}`);
    }
    if (node !== this.root) {
      if (held < this.degree - 1) {
        throw new BTreeError("underflow", `a node at depth ${depth} holds ${held} keys, fewer than ${this.degree - 1}`);
      }
      walk.minFill = Math.min(walk.minFill, held);
      walk.maxFill = Math.max(walk.maxFill, held);
    } else if (held === 0 && !node.isLeaf) {
      throw new BTreeError("root", "an inner root has no key");
    }
    if (node.isLeaf) {
      if (walk.leafDepth === -1) walk.leafDepth = depth;
      if (walk.leafDepth !== depth) throw new BTreeError("depth", `leaves at depths ${walk.leafDepth} and ${depth}`);
    } else if (node.children.length !== held + 1) {
      throw new BTreeError("fanout", `a node with ${held} keys has ${node.children.length} children`);
    }
    for (let i = 0; i <= held; i++) {
      if (!node.isLeaf) this.check(node.children[i], depth + 1, walk, show);
      if (i === held) break;
      const key = node.entries[i].key;
      const before = walk.previous;
      if (before !== undefined && this.compare(before.key, key) >= 0) {
        throw new BTreeError("order", `${show(key)} follows ${show(before.key)} at depth ${depth}`);
      }
      walk.previous = { key };
      walk.keys++;
    }
  }

  private lowerBound(node: BNode<K, V>, key: K): number {
    let low = 0;
    let high = node.entries.length;
    while (low < high) {
      const middle = (low + high) >> 1;
      if (this.compare(node.entries[middle].key, key) < 0) low = middle + 1;
      else high = middle;
    }
    return low;
  }

  private holds(node: BNode<K, V>, i: number, key: K): boolean {
    return i < node.entries.length && this.compare(node.entries[i].key, key) === 0;
  }

  private splitChild(parent: BNode<K, V>, index: number): void {
    const t = this.degree;
    const full = parent.children[index];
    const right = new BNode<K, V>();
    right.entries = full.entries.splice(t);
    if (!full.isLeaf) right.children = full.children.splice(t);
    parent.entries.splice(index, 0, ...full.entries.splice(t - 1));
    parent.children.splice(index + 1, 0, right);
    this.splits++;
  }

  private removeFrom(node: BNode<K, V>, key: K): boolean {
    const t = this.degree;
    const i = this.lowerBound(node, key);
    const found = this.holds(node, i, key);
    if (node.isLeaf) {
      if (found) node.entries.splice(i, 1);
      return found;
    }
    if (!found) {
      const target = node.children[i].entries.length < t ? this.topUp(node, i) : i;
      return this.removeFrom(node.children[target], key);
    }
    // The key is in this inner node: replace it by its neighbour in a child that can spare one.
    const left = node.children[i];
    const right = node.children[i + 1];
    if (left.entries.length < t && right.entries.length < t) {
      this.mergeChildren(node, i);
      return this.removeFrom(left, key);
    }
    const donor = left.entries.length >= t ? left : right;
    const neighbour = this.edgeEntry(donor, donor === left);
    node.entries[i] = neighbour;
    return this.removeFrom(donor, neighbour.key);
  }

  /** Brings child i up to at least t keys; answers the index the child has afterwards. */
  private topUp(node: BNode<K, V>, i: number): number {
    const t = this.degree;
    const child = node.children[i];
    if (i > 0 && node.children[i - 1].entries.length >= t) {
      const left = node.children[i - 1];
      const end = left.entries.length - 1;
      child.entries.unshift(node.entries[i - 1]);
      node.entries[i - 1] = left.entries[end];
      left.entries.pop();
      if (!left.isLeaf) child.children.unshift(...left.children.splice(end + 1));
      this.borrows++;
      return i;
    }
    if (i < node.entries.length && node.children[i + 1].entries.length >= t) {
      const right = node.children[i + 1];
      child.entries.push(node.entries[i]);
      node.entries[i] = right.entries[0];
      right.entries.shift();
      if (!right.isLeaf) child.children.push(...right.children.splice(0, 1));
      this.borrows++;
      return i;
    }
    const at = i < node.entries.length ? i : i - 1;
    this.mergeChildren(node, at);
    return at;
  }

  private mergeChildren(node: BNode<K, V>, i: number): void {
    const left = node.children[i];
    const right = node.children[i + 1];
    left.entries.push(node.entries[i], ...right.entries);
    left.children.push(...right.children);
    node.entries.splice(i, 1);
    node.children.splice(i + 1, 1);
    this.merges++;
  }

  private edgeEntry(start: BNode<K, V>, last: boolean): Entry<K, V> {
    let node = start;
    while (!node.isLeaf) node = node.children[last ? node.children.length - 1 : 0];
    return node.entries[last ? node.entries.length - 1 : 0];
  }

  private walk(node: BNode<K, V>, visit: (key: K, value: V) => void): void {
    for (let i = 0; i <= node.entries.length; i++) {
      if (!node.isLeaf) this.walk(node.children[i], visit);
      if (i < node.entries.length) visit(node.entries[i].key, node.entries[i].value);
    }
  }

  /** Answers false once a key at or above high has been met, to stop the scan. */
  private scan(node: BNode<K, V>, low: K, high: K, visit: (key: K, value: V) => void): boolean {
    for (let i = this.lowerBound(node, low); i <= node.entries.length; i++) {
      if (!node.isLeaf && !this.scan(node.children[i], low, high, visit)) return false;
      if (i === node.entries.length) break;
      if (this.compare(node.entries[i].key, high) >= 0) return false;
      visit(node.entries[i].key, node.entries[i].value);
    }
    return true;
  }

  private describeNode(node: BNode<K, V>, show: (key: K) => string): string {
    const keys = node.entries.map((entry) => show(entry.key)).join(" ");
    if (node.isLeaf) return `(${keys})`;
    return `(${keys}: ${node.children.map((child) => this.describeNode(child, show)).join(" ")})`;
  }
}
