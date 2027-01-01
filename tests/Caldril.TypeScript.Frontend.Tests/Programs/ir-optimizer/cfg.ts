import type { Func } from "./ir.ts";

/** The control-flow graph of a function as it is now: edges, reachability and dominators. */
export class Cfg {
  readonly entry: string;
  readonly successors = new Map<string, readonly string[]>();
  readonly predecessors = new Map<string, string[]>();

  constructor(func: Func) {
    this.entry = func.entry;
    for (const block of func.blocks.values()) {
      this.successors.set(block.label, block.successors);
      this.predecessors.set(block.label, []);
    }
    for (const [label, targets] of this.successors) {
      for (const target of targets) {
        this.predecessors.get(target)?.push(label);
      }
    }
  }

  reachable(): Set<string> {
    const seen = new Set<string>();
    const pending = [this.entry];
    while (pending.length > 0) {
      const label = pending.pop();
      if (label !== undefined && !seen.has(label)) {
        seen.add(label);
        pending.push(...[...(this.successors.get(label) ?? [])].reverse());
      }
    }
    return seen;
  }

  /** For each reachable block, the blocks that every path from the entry to it passes through. */
  dominators(): Map<string, Set<string>> {
    const reachable = this.reachable();
    const dominators = new Map<string, Set<string>>();
    for (const label of reachable) {
      dominators.set(label, label === this.entry ? new Set([label]) : new Set(reachable));
    }
    for (let changed = true; changed; ) {
      changed = false;
      for (const [label, current] of dominators) {
        const from = this.predecessors.get(label) ?? [];
        const kept = [...current].filter((name) => name === label || from.every((p) => dominators.get(p)?.has(name) ?? true));
        if (label !== this.entry && kept.length < current.size) {
          dominators.set(label, new Set(kept));
          changed = true;
        }
      }
    }
    return dominators;
  }
}
