import { unreachable } from "./ast.ts";
import type { RegexNode } from "./ast.ts";
import { compileNfa } from "./nfa.ts";
import type { Nfa, State } from "./nfa.ts";
import { parseRegex } from "./parser.ts";

export interface Match {
  readonly start: number;
  readonly end: number;
  readonly text: string;
}

/** The state a consuming state moves to on this character, or -1. */
function transition(state: State, cp: number): number {
  switch (state.kind) {
    case "char":
      return state.cp === cp ? state.next : -1;
    case "any":
      return cp === 10 ? -1 : state.next;
    case "set": {
      const inside = state.ranges.some((range) => cp >= range.lo && cp <= range.hi);
      return inside !== state.negated ? state.next : -1;
    }
    case "split":
    case "assert":
    case "match":
      return -1;
    default:
      return unreachable(state);
  }
}

export class Regex {
  readonly pattern: string;
  readonly ast: RegexNode;
  private readonly nfa: Nfa;
  private visited = 0;

  constructor(pattern: string) {
    this.pattern = pattern;
    this.ast = parseRegex(pattern);
    this.nfa = compileNfa(this.ast);
  }

  get stateCount(): number {
    return this.nfa.states.length;
  }

  /** States entered by every simulation so far: the engine's unit of work. */
  get steps(): number {
    return this.visited;
  }

  /** True when the whole text matches. */
  test(text: string): boolean {
    const chars = Array.from(text);
    return this.longestFrom(chars, 0) === chars.length;
  }

  /** The leftmost match at or after `from`, and of the matches starting there the longest. */
  search(text: string, from = 0): Match | undefined {
    const chars = Array.from(text);
    for (let start = from; start <= chars.length; start++) {
      const end = this.longestFrom(chars, start);
      if (end >= 0) {
        return { start, end, text: chars.slice(start, end).join("") };
      }
    }
    return undefined;
  }

  /** Successive matches, left to right, never overlapping. An empty match moves on by one. */
  findAll(text: string): Match[] {
    const found: Match[] = [];
    const length = Array.from(text).length;
    let from = 0;
    while (from <= length) {
      const match = this.search(text, from);
      if (match === undefined) {
        break;
      }
      found.push(match);
      from = match.end > match.start ? match.end : match.end + 1;
    }
    return found;
  }

  /** Adds a state and everything reachable from it without consuming a character. */
  private follow(seed: number, at: number, length: number, into: Set<number>): void {
    const pending: number[] = [seed];
    while (pending.length > 0) {
      const index = pending.pop();
      if (index === undefined || into.has(index)) {
        continue;
      }
      into.add(index);
      this.visited++;
      const state = this.nfa.states[index];
      if (state.kind === "split") {
        pending.push(state.alt);
        pending.push(state.next);
      } else if (state.kind === "assert") {
        const holds = state.at === "start" ? at === 0 : at === length;
        if (holds) {
          pending.push(state.next);
        }
      }
    }
  }

  /** Runs every thread at once from `start`. Returns the end of the longest match, or -1. */
  private longestFrom(chars: readonly string[], start: number): number {
    let current = new Set<number>();
    this.follow(this.nfa.start, start, chars.length, current);
    let best = current.has(this.nfa.accept) ? start : -1;
    for (let at = start; at < chars.length && current.size > 0; at++) {
      const cp = chars[at].codePointAt(0) ?? 0;
      const next = new Set<number>();
      for (const index of current) {
        const target = transition(this.nfa.states[index], cp);
        if (target >= 0) {
          this.follow(target, at + 1, chars.length, next);
        }
      }
      current = next;
      if (current.has(this.nfa.accept)) {
        best = at + 1;
      }
    }
    return best;
  }
}
