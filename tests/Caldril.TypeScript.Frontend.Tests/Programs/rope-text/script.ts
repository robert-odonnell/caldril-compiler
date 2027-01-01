import { Rope } from "./rope.ts";

export type Edit =
  | { readonly kind: "insert"; readonly at: number; readonly text: string }
  | { readonly kind: "append"; readonly text: string }
  | { readonly kind: "delete"; readonly start: number; readonly end: number }
  | { readonly kind: "replace"; readonly start: number; readonly end: number; readonly text: string }
  | { readonly kind: "move"; readonly start: number; readonly end: number; readonly to: number }
  | { readonly kind: "rebalance" };

/** Shows a text on one line. */
export function quote(text: string): string {
  return `"${text.split("\n").join("\\n")}"`;
}

export function describeEdit(edit: Edit): string {
  switch (edit.kind) {
    case "insert":
      return `insert ${quote(edit.text)} at ${edit.at}`;
    case "append":
      return `append ${quote(edit.text)}`;
    case "delete":
      return `delete ${edit.start}..${edit.end}`;
    case "replace":
      return `replace ${edit.start}..${edit.end} by ${quote(edit.text)}`;
    case "move":
      return `move ${edit.start}..${edit.end} to ${edit.to}`;
    case "rebalance":
      return "rebalance";
    default: {
      const unreachable: never = edit;
      return unreachable;
    }
  }
}

/** Applies an edit to a rope; an edit outside the text raises the rope's RopeRangeError. */
export function applyToRope(rope: Rope, edit: Edit): Rope {
  switch (edit.kind) {
    case "insert":
      return rope.insert(edit.at, edit.text);
    case "append":
      return rope.concat(Rope.from(edit.text));
    case "delete":
      return rope.delete(edit.start, edit.end);
    case "replace":
      return rope.delete(edit.start, edit.end).insert(edit.start, edit.text);
    case "move": {
      // The destination is a position in the text as it is once the piece has been cut out.
      const piece = rope.slice(edit.start, edit.end);
      const rest = rope.delete(edit.start, edit.end);
      return rest.slice(0, edit.to).concat(piece).concat(rest.slice(edit.to, rest.length));
    }
    case "rebalance":
      return rope.rebalance();
    default: {
      const unreachable: never = edit;
      return unreachable;
    }
  }
}

function inside(text: string, start: number, end: number): boolean {
  return 0 <= start && start <= end && end <= text.length;
}

/** The same edit on a plain string, the model the rope is compared with; undefined when out of range. */
export function applyToText(text: string, edit: Edit): string | undefined {
  switch (edit.kind) {
    case "insert":
      return inside(text, edit.at, edit.at) ? text.slice(0, edit.at) + edit.text + text.slice(edit.at) : undefined;
    case "append":
      return text + edit.text;
    case "delete":
      return inside(text, edit.start, edit.end) ? text.slice(0, edit.start) + text.slice(edit.end) : undefined;
    case "replace":
      return inside(text, edit.start, edit.end) ? text.slice(0, edit.start) + edit.text + text.slice(edit.end) : undefined;
    case "move": {
      if (!inside(text, edit.start, edit.end)) return undefined;
      const rest = text.slice(0, edit.start) + text.slice(edit.end);
      if (!inside(rest, edit.to, edit.to)) return undefined;
      return rest.slice(0, edit.to) + text.slice(edit.start, edit.end) + rest.slice(edit.to);
    }
    case "rebalance":
      return text;
    default: {
      const unreachable: never = edit;
      return unreachable;
    }
  }
}

/** Lehmer's minimal standard generator: states stay below 2^31, products below 2^47. */
export class Lcg {
  private state: number;

  constructor(seed: number) {
    this.state = (seed % 2147483646) + 1;
  }

  below(limit: number): number {
    this.state = (this.state * 48271) % 2147483647;
    return this.state % limit;
  }
}

const WORDS: ReadonlyArray<string> = [
  "tide",
  "harbour ",
  "\n",
  " and ",
  "salt\nwind",
  "x",
  "the quiet pier at dusk, ",
  "\nNo wind today; the flags hang straight.",
];

/** A generated edit for a text of the given length; one in eight has a position past the end. */
export function randomEdit(random: Lcg, length: number): Edit {
  const a = random.below(8) === 0 ? length + 1 + random.below(5) : random.below(length + 1);
  const b = random.below(length + 1);
  const start = Math.min(a, b);
  const end = Math.min(Math.max(a, b), start + 9);
  const text = WORDS[random.below(WORDS.length)];
  switch (random.below(10)) {
    case 0:
    case 1:
    case 2:
      return { kind: "insert", at: a, text };
    case 3:
      return { kind: "append", text };
    case 4:
    case 5:
    case 6:
      return { kind: "delete", start, end };
    case 7:
      return { kind: "replace", start, end, text };
    case 8:
      return { kind: "move", start, end, to: random.below(length + 1) };
    default:
      return { kind: "rebalance" };
  }
}
