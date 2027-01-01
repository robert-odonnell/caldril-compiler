import { unreachable } from "./ast.ts";
import type { CharRange, RegexNode } from "./ast.ts";

export type State =
  | { readonly kind: "char"; readonly cp: number; readonly next: number }
  | { readonly kind: "any"; readonly next: number }
  | { readonly kind: "set"; readonly negated: boolean; readonly ranges: readonly CharRange[]; readonly next: number }
  | { readonly kind: "split"; readonly next: number; readonly alt: number }
  | { readonly kind: "assert"; readonly at: "start" | "end"; readonly next: number }
  | { readonly kind: "match" };

export interface Nfa {
  readonly states: readonly State[];
  readonly start: number;
  readonly accept: number;
}

/**
 * Thompson's construction, written back to front: every node is compiled knowing the state
 * that follows it, so only the loops need a state reserved before its targets exist.
 */
class Builder {
  readonly states: State[] = [];

  add(state: State): number {
    this.states.push(state);
    return this.states.length - 1;
  }

  compile(node: RegexNode, next: number): number {
    switch (node.kind) {
      case "empty":
        return next;
      case "literal":
        return this.add({ kind: "char", cp: node.cp, next });
      case "any":
        return this.add({ kind: "any", next });
      case "class":
        return this.add({ kind: "set", negated: node.negated, ranges: node.ranges, next });
      case "concat": {
        let target = next;
        for (let i = node.parts.length - 1; i >= 0; i--) {
          target = this.compile(node.parts[i], target);
        }
        return target;
      }
      case "alt": {
        let target = this.compile(node.options[node.options.length - 1], next);
        for (let i = node.options.length - 2; i >= 0; i--) {
          const option = this.compile(node.options[i], next);
          target = this.add({ kind: "split", next: option, alt: target });
        }
        return target;
      }
      case "star":
        return this.loop(node.inner, next).split;
      case "plus":
        return this.loop(node.inner, next).body;
      case "optional":
        return this.maybe(node.inner, next, next);
      case "repeat": {
        let target = next;
        if (node.max === undefined) {
          target = this.loop(node.inner, next).split;
        } else {
          for (let extra = node.min; extra < node.max; extra++) {
            target = this.maybe(node.inner, target, next);
          }
        }
        for (let copy = 0; copy < node.min; copy++) {
          target = this.compile(node.inner, target);
        }
        return target;
      }
      case "group":
        return this.compile(node.inner, next);
      case "anchor":
        return this.add({ kind: "assert", at: node.at, next });
      default:
        return unreachable(node);
    }
  }

  /** A split that either runs the body and goes on to `then`, or skips to `otherwise`. */
  private maybe(inner: RegexNode, then: number, otherwise: number): number {
    const body = this.compile(inner, then);
    return this.add({ kind: "split", next: body, alt: otherwise });
  }

  /** The body followed by a split that repeats it or leaves. Entering at the split allows zero turns. */
  private loop(inner: RegexNode, next: number): { readonly split: number; readonly body: number } {
    const split = this.add({ kind: "match" });
    const body = this.compile(inner, split);
    this.states[split] = { kind: "split", next: body, alt: next };
    return { split, body };
  }
}

export function compileNfa(node: RegexNode): Nfa {
  const builder = new Builder();
  const accept = builder.add({ kind: "match" });
  const start = builder.compile(node, accept);
  return { states: builder.states, start, accept };
}
