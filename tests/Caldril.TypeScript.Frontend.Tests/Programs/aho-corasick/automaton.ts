export type PatternErrorKind = "empty" | "duplicate";

export class PatternError extends Error {
  readonly kind: PatternErrorKind;
  readonly index: number;
  readonly pattern: string;

  constructor(kind: PatternErrorKind, index: number, pattern: string) {
    super(kind === "empty" ? `pattern #${index} is empty` : `pattern #${index} "${pattern}" is listed twice`);
    this.name = "PatternError";
    this.kind = kind;
    this.index = index;
    this.pattern = pattern;
  }
}

// One occurrence: the pattern's index in the dictionary and the half-open range it covers.
export interface Match {
  readonly pattern: number;
  readonly start: number;
  readonly end: number;
}

interface TrieNode {
  readonly next: Map<string, number>;
  readonly parent: number;
  readonly symbol: string;
  readonly depth: number;
  // The longest proper suffix of this node's string that is also a node.
  fail: number;
  // The nearest node on the failure chain that ends a pattern.
  output: number | undefined;
  // The pattern that ends exactly here.
  pattern: number | undefined;
}

const ROOT = 0;

export interface AutomatonSize {
  readonly nodes: number;
  readonly transitions: number;
  readonly depth: number;
  // Nodes whose failure link leads somewhere other than the root.
  readonly failureLinks: number;
  readonly outputLinks: number;
}

export class AhoCorasick {
  readonly patterns: ReadonlyArray<string>;
  private readonly nodes: TrieNode[] = [];

  constructor(patterns: ReadonlyArray<string>) {
    this.patterns = [...patterns];
    this.addNode(ROOT, "", 0);
    patterns.forEach((pattern, index) => this.insert(pattern, index));
    this.link();
  }

  private addNode(parent: number, symbol: string, depth: number): number {
    this.nodes.push({ next: new Map<string, number>(), parent, symbol, depth, fail: ROOT, output: undefined, pattern: undefined });
    return this.nodes.length - 1;
  }

  private insert(pattern: string, index: number): void {
    if (pattern.length === 0) {
      throw new PatternError("empty", index, pattern);
    }
    let at = ROOT;
    for (const symbol of pattern) {
      const node = this.nodes[at];
      let child = node.next.get(symbol);
      if (child === undefined) {
        child = this.addNode(at, symbol, node.depth + 1);
        node.next.set(symbol, child);
      }
      at = child;
    }
    const last = this.nodes[at];
    if (last.pattern !== undefined) {
      throw new PatternError("duplicate", index, pattern);
    }
    last.pattern = index;
  }

  // Failure and output links, breadth-first: a node's links depend only on shallower nodes.
  private link(): void {
    const queue: number[] = [...this.nodes[ROOT].next.values()];
    let head = 0;
    while (head < queue.length) {
      const at = queue[head];
      head += 1;
      const node = this.nodes[at];
      if (node.parent !== ROOT) {
        node.fail = this.step(this.nodes[node.parent].fail, node.symbol);
      }
      const target = this.nodes[node.fail];
      node.output = target.pattern !== undefined ? node.fail : target.output;
      for (const child of node.next.values()) {
        queue.push(child);
      }
    }
  }

  // The state after reading one symbol: follow failure links until an edge exists.
  step(state: number, symbol: string): number {
    let at = state;
    for (;;) {
      const next = this.nodes[at].next.get(symbol);
      if (next !== undefined) {
        return next;
      }
      if (at === ROOT) {
        return ROOT;
      }
      at = this.nodes[at].fail;
    }
  }

  // Every pattern that ends at this state, longest first.
  emit(state: number, end: number, sink: (match: Match) => void): void {
    let at: number | undefined = state;
    while (at !== undefined) {
      const node: TrieNode = this.nodes[at];
      if (node.pattern !== undefined) {
        sink({ pattern: node.pattern, start: end - node.depth, end });
      }
      at = node.output;
    }
  }

  search(text: string): Match[] {
    return new StreamMatcher(this).feed(text);
  }

  get size(): AutomatonSize {
    let transitions = 0;
    let depth = 0;
    for (const node of this.nodes) {
      transitions += node.next.size;
      depth = Math.max(depth, node.depth);
    }
    const failureLinks = this.nodes.filter((node) => node.fail !== ROOT).length;
    const outputLinks = this.nodes.filter((node) => node.output !== undefined).length;
    return { nodes: this.nodes.length, transitions, depth, failureLinks, outputLinks };
  }

  // The string a node spells, read back through its parents.
  spell(state: number): string {
    const symbols: string[] = [];
    let at = state;
    while (at !== ROOT) {
      symbols.push(this.nodes[at].symbol);
      at = this.nodes[at].parent;
    }
    return symbols.reverse().join("");
  }

  // The links of the node spelling `prefix`: the suffix it falls back to and the pattern its output link reports.
  linksOf(prefix: string): [string, string] | undefined {
    let at = ROOT;
    for (const symbol of prefix) {
      const next = this.nodes[at].next.get(symbol);
      if (next === undefined) {
        return undefined;
      }
      at = next;
    }
    const node = this.nodes[at];
    const output = node.output === undefined ? "" : this.spell(node.output);
    return [this.spell(node.fail), output];
  }
}

// Reads text in pieces. Positions count from the first symbol ever fed, so a match that spans two
// chunks is reported, with the same range, when its last symbol arrives.
export class StreamMatcher {
  private readonly automaton: AhoCorasick;
  private state = ROOT;
  private offset = 0;

  constructor(automaton: AhoCorasick) {
    this.automaton = automaton;
  }

  feed(chunk: string): Match[] {
    const matches: Match[] = [];
    this.scan(chunk, (match) => matches.push(match));
    return matches;
  }

  scan(chunk: string, sink: (match: Match) => void): void {
    for (const symbol of chunk) {
      this.state = this.automaton.step(this.state, symbol);
      this.offset += 1;
      this.automaton.emit(this.state, this.offset, sink);
    }
  }

  get consumed(): number {
    return this.offset;
  }
}

export function compareMatches(a: Match, b: Match): number {
  if (a.start !== b.start) {
    return a.start - b.start;
  }
  return a.end - b.end;
}

export function sameMatches(left: ReadonlyArray<Match>, right: ReadonlyArray<Match>): boolean {
  if (left.length !== right.length) {
    return false;
  }
  const a = [...left].sort(compareMatches);
  const b = [...right].sort(compareMatches);
  return a.every((match, i) => match.pattern === b[i].pattern && compareMatches(match, b[i]) === 0);
}

// Splits a text into consecutive chunks of the given sizes, cycling through them.
export function chunksOf(text: string, sizes: ReadonlyArray<number>): string[] {
  const chunks: string[] = [];
  let at = 0;
  let turn = 0;
  while (at < text.length) {
    const size = sizes[turn % sizes.length];
    chunks.push(text.slice(at, at + size));
    at += size;
    turn += 1;
  }
  return chunks;
}
