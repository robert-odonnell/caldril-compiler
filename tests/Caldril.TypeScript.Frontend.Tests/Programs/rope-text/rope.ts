import { balanced, join, Leaf, LEAF_MAX, leavesOf } from "./nodes.ts";
import type { RopeNode } from "./nodes.ts";

export class RopeRangeError extends Error {
  readonly operation: string;
  readonly position: number;
  readonly limit: number;

  constructor(operation: string, position: number, limit: number) {
    super(`${operation}: ${position} is outside 0..${limit}`);
    this.name = "RopeRangeError";
    this.operation = operation;
    this.position = position;
    this.limit = limit;
  }
}

export interface RopeStats {
  readonly length: number;
  readonly lines: number;
  readonly depth: number;
  readonly leaves: number;
  readonly shortest: number;
  readonly longest: number;
  /** Whether the depth is the least a binary tree over that many leaves can have. */
  readonly minimal: boolean;
}

function check(operation: string, position: number, limit: number): void {
  if (!Number.isInteger(position) || position < 0 || position > limit) {
    throw new RopeRangeError(operation, position, limit);
  }
}

/** An immutable text. Every edit answers a new rope that shares the untouched parts of the old one. */
export class Rope {
  private readonly root: RopeNode;

  private constructor(root: RopeNode) {
    this.root = root;
  }

  static from(text: string): Rope {
    const leaves = leavesOf(text);
    return new Rope(balanced(leaves, 0, leaves.length));
  }

  get length(): number {
    return this.root.length;
  }

  get depth(): number {
    return this.root.depth;
  }

  get lineCount(): number {
    return this.root.breaks + 1;
  }

  charAt(index: number): string {
    check("charAt", index, this.length - 1);
    return this.root.charAt(index);
  }

  slice(start: number, end: number): Rope {
    check("slice end", end, this.length);
    check("slice start", start, end);
    return new Rope(this.root.slice(start, end));
  }

  concat(other: Rope): Rope {
    return new Rope(join(this.root, other.root));
  }

  insert(at: number, text: string): Rope {
    check("insert", at, this.length);
    const piece = Rope.from(text).root;
    return new Rope(join(join(this.root.slice(0, at), piece), this.root.slice(at, this.length)));
  }

  delete(start: number, end: number): Rope {
    check("delete end", end, this.length);
    check("delete start", start, end);
    return new Rope(join(this.root.slice(0, start), this.root.slice(end, this.length)));
  }

  /** The same text in a tree of minimal depth, with short neighbouring leaves packed together. */
  rebalance(): Rope {
    const packed: Leaf[] = [];
    let group: Leaf[] = [];
    let size = 0;
    const flush = (): void => {
      // A leaf that stays alone is reused as it is, so older versions keep sharing it.
      if (group.length === 1) packed.push(group[0]);
      else if (group.length > 1) packed.push(new Leaf(group.map((leaf) => leaf.text).join("")));
      group = [];
      size = 0;
    };
    this.root.forEachLeaf((leaf) => {
      if (size + leaf.length > LEAF_MAX) flush();
      group.push(leaf);
      size += leaf.length;
    });
    flush();
    return new Rope(balanced(packed, 0, packed.length));
  }

  /** The offset at which a line starts; lines are counted from 0. */
  lineStart(line: number): number {
    check("lineStart", line, this.lineCount - 1);
    return line === 0 ? 0 : this.root.offsetAfterBreak(line);
  }

  /** The line that holds an offset; the offset one past the end belongs to the last line. */
  lineAt(offset: number): number {
    check("lineAt", offset, this.length);
    return this.root.breaksBefore(offset);
  }

  /** The text of a line without its line break. */
  line(line: number): string {
    const start = this.lineStart(line);
    const end = line + 1 < this.lineCount ? this.lineStart(line + 1) - 1 : this.length;
    return this.root.slice(start, end).toString();
  }

  forEachChunk(visit: (chunk: string, offset: number) => void): void {
    let offset = 0;
    this.root.forEachLeaf((leaf) => {
      visit(leaf.text, offset);
      offset += leaf.length;
    });
  }

  /** How many of this rope's leaves are the very same objects as leaves of another rope. */
  sharedLeaves(other: Rope): number {
    const theirs = new Set<Leaf>();
    other.root.forEachLeaf((leaf) => theirs.add(leaf));
    let shared = 0;
    this.root.forEachLeaf((leaf) => {
      if (theirs.has(leaf)) shared++;
    });
    return shared;
  }

  stats(): RopeStats {
    let leaves = 0;
    let shortest = this.length;
    let longest = 0;
    this.forEachChunk((chunk) => {
      leaves++;
      shortest = Math.min(shortest, chunk.length);
      longest = Math.max(longest, chunk.length);
    });
    let levels = 0;
    for (let capacity = 1; capacity < leaves; capacity *= 2) levels++;
    return { length: this.length, lines: this.lineCount, depth: this.depth, leaves, shortest, longest, minimal: this.depth === levels };
  }

  toString(): string {
    return this.root.toString();
  }
}
