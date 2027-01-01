export interface CharRange {
  readonly lo: number;
  readonly hi: number;
}

export type RegexNode =
  | { readonly kind: "empty" }
  | { readonly kind: "literal"; readonly cp: number }
  | { readonly kind: "any" }
  | { readonly kind: "class"; readonly negated: boolean; readonly ranges: readonly CharRange[] }
  | { readonly kind: "concat"; readonly parts: readonly RegexNode[] }
  | { readonly kind: "alt"; readonly options: readonly RegexNode[] }
  | { readonly kind: "star"; readonly inner: RegexNode }
  | { readonly kind: "plus"; readonly inner: RegexNode }
  | { readonly kind: "optional"; readonly inner: RegexNode }
  | { readonly kind: "repeat"; readonly inner: RegexNode; readonly min: number; readonly max: number | undefined }
  | { readonly kind: "group"; readonly index: number; readonly inner: RegexNode }
  | { readonly kind: "anchor"; readonly at: "start" | "end" };

export class RegexSyntaxError extends Error {
  readonly offset: number;

  constructor(message: string, offset: number) {
    super(message);
    this.name = "RegexSyntaxError";
    this.offset = offset;
  }
}

export function unreachable(_value: never): never {
  throw new Error("unreachable");
}

const SPECIAL = "()[]{}|*+?.^$\\-";

/** Sorts ranges and merges the ones that overlap or touch, so equal sets print equally. */
export function normalizeRanges(ranges: readonly CharRange[]): CharRange[] {
  const sorted = [...ranges].sort((a, b) => (a.lo !== b.lo ? a.lo - b.lo : a.hi - b.hi));
  const merged: CharRange[] = [];
  for (const range of sorted) {
    const last = merged.at(-1);
    if (last !== undefined && range.lo <= last.hi + 1) {
      merged[merged.length - 1] = { lo: last.lo, hi: Math.max(last.hi, range.hi) };
    } else {
      merged.push(range);
    }
  }
  return merged;
}

export function showChar(cp: number): string {
  if (cp === 10 || cp === 9 || cp === 32) {
    return cp === 10 ? "\\n" : cp === 9 ? "\\t" : "\\s";
  }
  const ch = String.fromCodePoint(cp);
  return SPECIAL.includes(ch) ? "\\" + ch : ch;
}

function showRanges(negated: boolean, ranges: readonly CharRange[]): string {
  const parts = ranges.map((range) => {
    if (range.lo === range.hi) {
      return showChar(range.lo);
    }
    const dash = range.hi === range.lo + 1 ? "" : "-";
    return showChar(range.lo) + dash + showChar(range.hi);
  });
  return "[" + (negated ? "^" : "") + parts.join("") + "]";
}

/** The tree as a compact prefix form, one token per node. */
export function describe(node: RegexNode): string {
  switch (node.kind) {
    case "empty":
      return "empty";
    case "literal":
      return showChar(node.cp);
    case "any":
      return "any";
    case "class":
      return showRanges(node.negated, node.ranges);
    case "concat":
      return "(cat " + node.parts.map(describe).join(" ") + ")";
    case "alt":
      return "(alt " + node.options.map(describe).join(" ") + ")";
    case "star":
      return "(star " + describe(node.inner) + ")";
    case "plus":
      return "(plus " + describe(node.inner) + ")";
    case "optional":
      return "(opt " + describe(node.inner) + ")";
    case "repeat": {
      const upper = node.max === undefined ? "inf" : String(node.max);
      return `(rep ${node.min}..${upper} ${describe(node.inner)})`;
    }
    case "group":
      return `(group ${node.index} ${describe(node.inner)})`;
    case "anchor":
      return node.at === "start" ? "bol" : "eol";
    default:
      return unreachable(node);
  }
}
