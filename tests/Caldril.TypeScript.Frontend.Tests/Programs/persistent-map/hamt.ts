import { popCount } from "./hash.ts";
import type { KeyOps } from "./hash.ts";

interface LeafNode<K, V> {
  readonly kind: "leaf";
  readonly hash: number;
  readonly key: K;
  readonly value: V;
}

/** Entries whose keys differ but whose 32-bit hashes are equal. */
interface CollisionNode<K, V> {
  readonly kind: "collision";
  readonly hash: number;
  readonly entries: ReadonlyArray<LeafNode<K, V>>;
}

/** Up to 32 children, stored densely: bit i of the bitmap says whether slot i is occupied. */
interface BitmapNode<K, V> {
  readonly kind: "bitmap";
  readonly bitmap: number;
  readonly children: ReadonlyArray<TrieNode<K, V>>;
}

type TrieNode<K, V> = LeafNode<K, V> | CollisionNode<K, V> | BitmapNode<K, V>;

export interface TrieStats {
  readonly bitmaps: number;
  readonly leaves: number;
  readonly collisions: number;
  /** Entries that live in collision nodes. */
  readonly collided: number;
  readonly depth: number;
}

const BITS = 5;
const MASK = 31;

/** The bit of the slot a hash selects at a level; five bits of the hash are used per level. */
function slotBit(hash: number, shift: number): number {
  return (1 << ((hash >>> shift) & MASK)) >>> 0;
}

function denseIndex(bitmap: number, bit: number): number {
  return popCount(bitmap & (bit - 1));
}

function withItem<T>(items: ReadonlyArray<T>, index: number, item: T): T[] {
  const copy = items.slice();
  copy[index] = item;
  return copy;
}

function without<T>(items: ReadonlyArray<T>, index: number): T[] {
  return [...items.slice(0, index), ...items.slice(index + 1)];
}

/** A subtree for two nodes with different hashes, as deep as the first level that separates them. */
function pair<K, V>(shift: number, a: LeafNode<K, V> | CollisionNode<K, V>, b: LeafNode<K, V>): BitmapNode<K, V> {
  const bitA = slotBit(a.hash, shift);
  const bitB = slotBit(b.hash, shift);
  if (bitA === bitB) {
    return { kind: "bitmap", bitmap: bitA, children: [pair(shift + BITS, a, b)] };
  }
  return { kind: "bitmap", bitmap: (bitA | bitB) >>> 0, children: bitA < bitB ? [a, b] : [b, a] };
}

function insert<K, V>(ops: KeyOps<K>, node: TrieNode<K, V>, shift: number, leaf: LeafNode<K, V>): TrieNode<K, V> {
  switch (node.kind) {
    case "leaf":
      if (node.hash !== leaf.hash) return pair(shift, node, leaf);
      if (ops.equals(node.key, leaf.key)) return leaf;
      return { kind: "collision", hash: leaf.hash, entries: [node, leaf] };
    case "collision": {
      if (node.hash !== leaf.hash) return pair(shift, node, leaf);
      const at = node.entries.findIndex((entry) => ops.equals(entry.key, leaf.key));
      const entries = at === -1 ? [...node.entries, leaf] : withItem(node.entries, at, leaf);
      return { kind: "collision", hash: node.hash, entries };
    }
    case "bitmap": {
      const bit = slotBit(leaf.hash, shift);
      const at = denseIndex(node.bitmap, bit);
      if ((node.bitmap & bit) === 0) {
        const children = [...node.children.slice(0, at), leaf, ...node.children.slice(at)];
        return { kind: "bitmap", bitmap: (node.bitmap | bit) >>> 0, children };
      }
      const child = insert(ops, node.children[at], shift + BITS, leaf);
      return { kind: "bitmap", bitmap: node.bitmap, children: withItem(node.children, at, child) };
    }
    default: {
      const unreachable: never = node;
      return unreachable;
    }
  }
}

/** Answers the node itself when the key is not under it, and undefined when nothing is left. */
function remove<K, V>(ops: KeyOps<K>, node: TrieNode<K, V>, shift: number, hash: number, key: K): TrieNode<K, V> | undefined {
  switch (node.kind) {
    case "leaf":
      return node.hash === hash && ops.equals(node.key, key) ? undefined : node;
    case "collision": {
      const at = node.hash === hash ? node.entries.findIndex((entry) => ops.equals(entry.key, key)) : -1;
      if (at === -1) return node;
      const rest = without(node.entries, at);
      return rest.length === 1 ? rest[0] : { kind: "collision", hash, entries: rest };
    }
    case "bitmap": {
      const bit = slotBit(hash, shift);
      if ((node.bitmap & bit) === 0) return node;
      const at = denseIndex(node.bitmap, bit);
      const child = node.children[at];
      const next = remove(ops, child, shift + BITS, hash, key);
      if (next === child) return node;
      // A node left with a single entry gives it to its parent, so one set of keys has one shape.
      if (next === undefined) {
        if (node.children.length === 1) return undefined;
        const rest = without(node.children, at);
        if (rest.length === 1 && rest[0].kind !== "bitmap") return rest[0];
        return { kind: "bitmap", bitmap: (node.bitmap ^ bit) >>> 0, children: rest };
      }
      if (node.children.length === 1 && next.kind !== "bitmap") return next;
      return { kind: "bitmap", bitmap: node.bitmap, children: withItem(node.children, at, next) };
    }
    default: {
      const unreachable: never = node;
      return unreachable;
    }
  }
}

function find<K, V>(ops: KeyOps<K>, node: TrieNode<K, V>, shift: number, hash: number, key: K): LeafNode<K, V> | undefined {
  switch (node.kind) {
    case "leaf":
      return node.hash === hash && ops.equals(node.key, key) ? node : undefined;
    case "collision":
      return node.hash === hash ? node.entries.find((entry) => ops.equals(entry.key, key)) : undefined;
    case "bitmap": {
      const bit = slotBit(hash, shift);
      if ((node.bitmap & bit) === 0) return undefined;
      return find(ops, node.children[denseIndex(node.bitmap, bit)], shift + BITS, hash, key);
    }
    default: {
      const unreachable: never = node;
      return unreachable;
    }
  }
}

function visitNodes<K, V>(node: TrieNode<K, V> | undefined, depth: number, visit: (node: TrieNode<K, V>, depth: number) => void): void {
  if (node === undefined) return;
  visit(node, depth);
  if (node.kind === "bitmap") {
    for (const child of node.children) visitNodes(child, depth + 1, visit);
  }
}

/**
 * An immutable map as a hash array mapped trie. `set` and `delete` answer a new map that copies
 * only the path from the root to the changed entry; everything else is shared with the old map.
 */
export class PMap<K, V> {
  readonly size: number;
  private readonly ops: KeyOps<K>;
  private readonly root: TrieNode<K, V> | undefined;

  private constructor(ops: KeyOps<K>, root: TrieNode<K, V> | undefined, size: number) {
    this.ops = ops;
    this.root = root;
    this.size = size;
  }

  static empty<K, V>(ops: KeyOps<K>): PMap<K, V> {
    return new PMap<K, V>(ops, undefined, 0);
  }

  private entry(key: K): LeafNode<K, V> | undefined {
    return this.root === undefined ? undefined : find(this.ops, this.root, 0, this.ops.hash(key) >>> 0, key);
  }

  get(key: K): V | undefined {
    const found = this.entry(key);
    return found === undefined ? undefined : found.value;
  }

  has(key: K): boolean {
    return this.entry(key) !== undefined;
  }

  set(key: K, value: V): PMap<K, V> {
    const leaf: LeafNode<K, V> = { kind: "leaf", hash: this.ops.hash(key) >>> 0, key, value };
    const grown = this.has(key) ? 0 : 1;
    const root = this.root === undefined ? leaf : insert(this.ops, this.root, 0, leaf);
    return new PMap<K, V>(this.ops, root, this.size + grown);
  }

  /** Answers this very map when the key is absent. */
  delete(key: K): PMap<K, V> {
    if (this.root === undefined) return this;
    const root = remove(this.ops, this.root, 0, this.ops.hash(key) >>> 0, key);
    return root === this.root ? this : new PMap<K, V>(this.ops, root, this.size - 1);
  }

  forEach(visit: (key: K, value: V) => void): void {
    visitNodes(this.root, 0, (node) => {
      if (node.kind === "leaf") visit(node.key, node.value);
      if (node.kind === "collision") node.entries.forEach((entry) => visit(entry.key, entry.value));
    });
  }

  keys(): K[] {
    const keys: K[] = [];
    this.forEach((key) => keys.push(key));
    return keys;
  }

  stats(): TrieStats {
    const counts = { bitmaps: 0, leaves: 0, collisions: 0, collided: 0, depth: 0 };
    visitNodes(this.root, 1, (node, depth) => {
      counts.depth = Math.max(counts.depth, depth);
      switch (node.kind) {
        case "leaf":
          counts.leaves++;
          break;
        case "collision":
          counts.collisions++;
          counts.collided += node.entries.length;
          break;
        case "bitmap":
          counts.bitmaps++;
          break;
        default: {
          const unreachable: never = node;
          return unreachable;
        }
      }
    });
    return counts;
  }

  /** How many nodes of this map are the very same objects as nodes of another, and how many it has. */
  sharedWith(other: PMap<K, V>): [number, number] {
    const theirs = new Set<TrieNode<K, V>>();
    visitNodes(other.root, 0, (node) => theirs.add(node));
    let shared = 0;
    let total = 0;
    visitNodes(this.root, 0, (node) => {
      total++;
      if (theirs.has(node)) shared++;
    });
    return [shared, total];
  }

  /** A digest of the trie's shape and hashes: two maps over the same keys have the same one. */
  fingerprint(): number {
    let digest = 0;
    visitNodes(this.root, 0, (node, depth) => {
      const word = node.kind === "bitmap" ? node.bitmap : node.hash;
      digest = Math.imul(digest ^ word ^ depth, 0x01000193) + (node.kind === "collision" ? node.entries.length : 0);
    });
    return digest >>> 0;
  }
}
