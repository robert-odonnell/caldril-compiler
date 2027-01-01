import { ANONYMOUS, SafetyError, StratificationError, variablesOf } from "./terms.ts";
import type { Rule, Term } from "./terms.ts";

/** Every variable of the head, of a negated literal and of a comparison must occur in a positive literal. */
export function checkSafety(rule: Rule): void {
  const bound = new Set<string>();
  for (const literal of rule.body) {
    if (literal.kind === "positive") {
      variablesOf(literal.atom.args).forEach((name) => bound.add(name));
    }
  }
  const require = (terms: readonly Term[], where: string): void => {
    const missing = variablesOf(terms).find((name) => !bound.has(name));
    if (missing !== undefined) {
      const shown = missing.startsWith(ANONYMOUS) ? "_" : missing;
      throw new SafetyError(`variable ${shown} ${where} is not bound by a positive literal`, shown, rule.line);
    }
  };
  require(rule.head.args, `in the head of ${rule.head.predicate}`);
  for (const literal of rule.body) {
    if (literal.kind === "negative") {
      require(literal.atom.args, `under 'not ${literal.atom.predicate}'`);
    } else if (literal.kind === "distinct") {
      require([literal.left, literal.right], "in a comparison");
    }
  }
}

/** A dependency: the first predicate is defined in terms of the second, negated or not. */
type Edge = readonly [string, string, boolean];

/** A cycle of dependencies through the first negative edge that lies on one. */
function negativeCycle(edges: readonly Edge[]): string[] {
  for (const [head, dependency, negative] of edges) {
    const cameFrom = new Map<string, string>([[dependency, dependency]]);
    const queue = [dependency];
    for (let i = 0; negative && i < queue.length; i++) {
      const current = queue[i];
      if (current === head) {
        const trail: string[] = [];
        for (let at = head; at !== dependency; at = cameFrom.get(at) ?? dependency) {
          trail.push(at);
        }
        return [head, dependency, ...trail.reverse()];
      }
      for (const [from, to] of edges) {
        if (from === current && !cameFrom.has(to)) {
          cameFrom.set(to, current);
          queue.push(to);
        }
      }
    }
  }
  return [];
}

/**
 * Gives every predicate a stratum: at least that of each predicate it uses, and above that of
 * each predicate it negates. No such numbering exists when a predicate depends on its own negation.
 */
export function stratify(rules: readonly Rule[]): Map<string, number> {
  const strata = new Map<string, number>();
  const edges: Edge[] = [];
  for (const rule of rules) {
    strata.set(rule.head.predicate, 0);
    for (const literal of rule.body) {
      if (literal.kind !== "distinct") {
        strata.set(literal.atom.predicate, 0);
        edges.push([rule.head.predicate, literal.atom.predicate, literal.kind === "negative"]);
      }
    }
  }
  for (let changed = true; changed; ) {
    changed = false;
    for (const [head, dependency, negative] of edges) {
      const needed = (strata.get(dependency) ?? 0) + (negative ? 1 : 0);
      if ((strata.get(head) ?? 0) < needed) {
        if (needed >= strata.size) {
          throw new StratificationError(negativeCycle(edges));
        }
        strata.set(head, needed);
        changed = true;
      }
    }
  }
  return strata;
}
