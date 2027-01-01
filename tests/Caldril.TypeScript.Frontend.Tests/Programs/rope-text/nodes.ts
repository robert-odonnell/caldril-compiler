/** A leaf holds at most this many characters. */
export const LEAF_MAX = 12;

function countBreaks(text: string, end: number): number {
  let count = 0;
  for (let at = text.indexOf("\n"); at !== -1 && at < end; at = text.indexOf("\n", at + 1)) count++;
  return count;
}

/** A piece of text: either a short string or the concatenation of two pieces. */
export abstract class RopeNode {
  abstract readonly length: number;
  abstract readonly depth: number;
  /** How many line breaks the piece contains. */
  abstract readonly breaks: number;

  abstract charAt(index: number): string;
  /** The characters from start (included) to end (excluded), sharing whole subtrees where it can. */
  abstract slice(start: number, end: number): RopeNode;
  abstract forEachLeaf(visit: (leaf: Leaf) => void): void;
  /** The offset just after the n-th line break, n counted from 1. */
  abstract offsetAfterBreak(n: number): number;
  abstract breaksBefore(offset: number): number;

  toString(): string {
    const parts: string[] = [];
    this.forEachLeaf((leaf) => parts.push(leaf.text));
    return parts.join("");
  }
}

export class Leaf extends RopeNode {
  readonly text: string;
  readonly length: number;
  readonly depth: number = 0;
  readonly breaks: number;

  constructor(text: string) {
    super();
    this.text = text;
    this.length = text.length;
    this.breaks = countBreaks(text, text.length);
  }

  charAt(index: number): string {
    return this.text[index];
  }

  slice(start: number, end: number): RopeNode {
    return start === 0 && end === this.length ? this : new Leaf(this.text.slice(start, end));
  }

  forEachLeaf(visit: (leaf: Leaf) => void): void {
    visit(this);
  }

  offsetAfterBreak(n: number): number {
    let at = -1;
    for (let found = 0; found < n; found++) at = this.text.indexOf("\n", at + 1);
    return at + 1;
  }

  breaksBefore(offset: number): number {
    return countBreaks(this.text, offset);
  }

  override toString(): string {
    return this.text;
  }
}

export class Concat extends RopeNode {
  readonly left: RopeNode;
  readonly right: RopeNode;
  readonly length: number;
  readonly depth: number;
  readonly breaks: number;

  constructor(left: RopeNode, right: RopeNode) {
    super();
    this.left = left;
    this.right = right;
    this.length = left.length + right.length;
    this.depth = Math.max(left.depth, right.depth) + 1;
    this.breaks = left.breaks + right.breaks;
  }

  charAt(index: number): string {
    const split = this.left.length;
    return index < split ? this.left.charAt(index) : this.right.charAt(index - split);
  }

  slice(start: number, end: number): RopeNode {
    const split = this.left.length;
    if (start === 0 && end === this.length) return this;
    if (end <= split) return this.left.slice(start, end);
    if (start >= split) return this.right.slice(start - split, end - split);
    return join(this.left.slice(start, split), this.right.slice(0, end - split));
  }

  forEachLeaf(visit: (leaf: Leaf) => void): void {
    this.left.forEachLeaf(visit);
    this.right.forEachLeaf(visit);
  }

  offsetAfterBreak(n: number): number {
    const before = this.left.breaks;
    return n <= before ? this.left.offsetAfterBreak(n) : this.left.length + this.right.offsetAfterBreak(n - before);
  }

  breaksBefore(offset: number): number {
    const split = this.left.length;
    return offset <= split ? this.left.breaksBefore(offset) : this.left.breaks + this.right.breaksBefore(offset - split);
  }
}

/** Concatenates two pieces, folding short neighbours into one leaf instead of growing the tree. */
export function join(left: RopeNode, right: RopeNode): RopeNode {
  if (left.length === 0) return right;
  if (right.length === 0) return left;
  if (right instanceof Leaf) {
    if (left instanceof Leaf && left.length + right.length <= LEAF_MAX) {
      return new Leaf(left.text + right.text);
    }
    // Text typed at the end of a rope goes into its last leaf while there is room.
    if (left instanceof Concat && left.right instanceof Leaf && left.right.length + right.length <= LEAF_MAX) {
      return new Concat(left.left, new Leaf(left.right.text + right.text));
    }
  }
  return new Concat(left, right);
}

export function leavesOf(text: string): Leaf[] {
  const leaves: Leaf[] = [];
  for (let at = 0; at < text.length; at += LEAF_MAX) {
    leaves.push(new Leaf(text.slice(at, at + LEAF_MAX)));
  }
  return leaves;
}

/** A tree of minimal depth over the leaves from index `from` up to `to`. */
export function balanced(leaves: ReadonlyArray<Leaf>, from: number, to: number): RopeNode {
  if (to === from) return new Leaf("");
  if (to - from === 1) return leaves[from];
  const middle = (from + to) >> 1;
  return new Concat(balanced(leaves, from, middle), balanced(leaves, middle, to));
}
