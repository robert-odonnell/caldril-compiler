import { RuleError, compareValues } from "./ast.ts";
import type { CompareOp, Condition, FactType, FactValue, RuleDef } from "./ast.ts";

function typeOf(value: FactValue): FactType {
  return typeof value === "number" ? "number" : typeof value === "string" ? "string" : "boolean";
}

/** Checks a condition against the declared facts; the first problem is thrown. */
export function checkCondition(condition: Condition, schema: ReadonlyMap<string, FactType>): void {
  if (condition.kind === "not") {
    checkCondition(condition.operand, schema);
    return;
  }
  if (condition.kind === "and" || condition.kind === "or") {
    checkCondition(condition.left, schema);
    checkCondition(condition.right, schema);
    return;
  }
  const fact = condition.fact;
  const type = schema.get(fact);
  if (type === undefined) {
    throw new RuleError("type", `unknown fact '${fact}'`, condition.at);
  }
  if (condition.kind === "flag") {
    if (type !== "boolean") {
      throw new RuleError("type", `'${fact}' is a ${type} and needs a comparison`, condition.at);
    }
    return;
  }
  if (typeOf(condition.value) !== type) {
    throw new RuleError("type", `'${fact}' is a ${type} but is compared with a ${typeOf(condition.value)}`, condition.at);
  }
  if (type !== "number" && condition.op !== "=" && condition.op !== "!=") {
    throw new RuleError("type", `'${condition.op}' orders numbers, and '${fact}' is a ${type}`, condition.at);
  }
}

interface Atom {
  readonly fact: string;
  readonly op: CompareOp;
  readonly value: FactValue;
}

const NEGATED: Record<CompareOp, CompareOp> = { "<": ">=", "<=": ">", ">": "<=", ">=": "<", "=": "!=", "!=": "=" };

/**
 * Disjunctive normal form: the condition holds when every atom of at least one of the returned
 * lists holds. `negated` carries a `not` down to the atoms.
 */
function normalForm(condition: Condition, negated: boolean): Atom[][] {
  switch (condition.kind) {
    case "compare":
      return [[{ fact: condition.fact, op: negated ? NEGATED[condition.op] : condition.op, value: condition.value }]];
    case "flag":
      return [[{ fact: condition.fact, op: "=", value: !negated }]];
    case "not":
      return normalForm(condition.operand, !negated);
    case "and":
    case "or": {
      const left = normalForm(condition.left, negated);
      const right = normalForm(condition.right, negated);
      if ((condition.kind === "or") !== negated) {
        return [...left, ...right];
      }
      return left.flatMap((first) => right.map((second) => [...first, ...second]));
    }
    default: {
      const unreachable: never = condition;
      return unreachable;
    }
  }
}

/**
 * Values worth trying for one fact: if any value satisfies all its atoms, one of these does.
 * For numbers that is each bound, a point between neighbouring bounds and one beyond each end.
 */
function probes(atoms: ReadonlyArray<Atom>): FactValue[] {
  const points: FactValue[] = [true, false, "(some other text)", ...atoms.map((atom) => atom.value)];
  const bounds = atoms.flatMap((atom) => (typeof atom.value === "number" ? [atom.value] : []));
  bounds.sort((a, b) => a - b);
  bounds.forEach((bound, index) => {
    points.push(bound - 1, bound + 1, (bound + (bounds.at(index + 1) ?? bound)) / 2);
  });
  return points;
}

function conjunctionSatisfiable(atoms: ReadonlyArray<Atom>): boolean {
  const byFact = new Map<string, Atom[]>();
  for (const atom of atoms) {
    byFact.set(atom.fact, [...(byFact.get(atom.fact) ?? []), atom]);
  }
  for (const group of byFact.values()) {
    if (!probes(group).some((value) => group.every((atom) => compareValues(atom.op, value, atom.value)))) {
      return false;
    }
  }
  return true;
}

export function isSatisfiable(condition: Condition): boolean {
  return normalForm(condition, false).some(conjunctionSatisfiable);
}

/** Whether `first` holding always means `second` holds too. */
export function implies(first: Condition, second: Condition): boolean {
  return !isSatisfiable({ kind: "and", left: first, right: { kind: "not", operand: second } });
}

export interface Finding {
  readonly rule: RuleDef;
  readonly problem: string;
}

/** Looks for rules that can never fire. `ordered` is the order the engine evaluates them in. */
export function findDeadRules(ordered: ReadonlyArray<RuleDef>): Finding[] {
  const findings: Finding[] = [];
  ordered.forEach((rule, index) => {
    if (!isSatisfiable(rule.when)) {
      findings.push({ rule, problem: "contradictory: no applicant can satisfy its condition" });
      return;
    }
    for (const earlier of ordered.slice(0, index)) {
      const sameGroup = earlier.group !== undefined && earlier.group === rule.group;
      const stops = earlier.stop || earlier.action.kind === "decline";
      if ((stops || sameGroup) && implies(rule.when, earlier.when)) {
        const how = stops ? "and stops the evaluation" : `in group ${rule.group ?? ""}`;
        findings.push({ rule, problem: `unreachable: ${earlier.name} always matches first ${how}` });
        return;
      }
    }
  });
  return findings;
}
