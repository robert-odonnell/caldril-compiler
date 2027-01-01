import { compareValues, type Action, type Condition, type FactValue, type RuleDef } from "./ast.ts";

export type Facts = ReadonlyMap<string, FactValue>;
type Predicate = (facts: Facts) => boolean;

export class MissingFactError extends Error {
  readonly fact: string;

  constructor(fact: string, rule: string) {
    super(`rule ${rule} needs the fact '${fact}'`);
    this.name = "MissingFactError";
    this.fact = fact;
  }
}

/** Turns a condition tree into one closure; the tree is not walked again at evaluation. */
function compile(rule: string, condition: Condition): Predicate {
  const read = (facts: Facts, fact: string): FactValue => {
    const value = facts.get(fact);
    if (value === undefined) {
      throw new MissingFactError(fact, rule);
    }
    return value;
  };
  switch (condition.kind) {
    case "compare":
      return (facts) => compareValues(condition.op, read(facts, condition.fact), condition.value);
    case "flag":
      return (facts) => read(facts, condition.fact) === true;
    case "not": {
      const operand = compile(rule, condition.operand);
      return (facts) => !operand(facts);
    }
    case "and":
    case "or": {
      const left = compile(rule, condition.left);
      const right = compile(rule, condition.right);
      return condition.kind === "and" ? (facts) => left(facts) && right(facts) : (facts) => left(facts) || right(facts);
    }
    default: {
      const unreachable: never = condition;
      return unreachable;
    }
  }
}

export interface TraceLine {
  readonly rule: string;
  readonly note: string;
  readonly amount: number;
}

export interface Quote {
  readonly outcome: "quoted" | "referred" | "declined";
  readonly base: number;
  readonly premium: number;
  readonly trace: ReadonlyArray<TraceLine>;
  readonly reasons: ReadonlyArray<string>;
}

/** Highest priority first; rules of equal priority keep the order they were written in. */
export function evaluationOrder(rules: ReadonlyArray<RuleDef>): RuleDef[] {
  return [...rules].sort((a, b) => b.priority - a.priority);
}

/** What an action does to the premium, in cents of the base, and how the trace describes it. */
function effect(action: Action, base: number): [number, string] {
  const share = (basisPoints: number): number => Math.floor((base * basisPoints + 5000) / 10000);
  switch (action.kind) {
    case "surcharge":
      return [share(action.basisPoints), `surcharge ${action.basisPoints / 100}%`];
    case "discount":
      return [0 - share(action.basisPoints), `discount ${action.basisPoints / 100}%`];
    case "refer":
      return [0, `refer: ${action.reason}`];
    case "decline":
      return [0, `decline: ${action.reason}`];
    default: {
      const unreachable: never = action;
      return unreachable;
    }
  }
}

export class RuleEngine {
  /** How often each rule has fired, by name. */
  readonly fired = new Map<string, number>();
  private readonly compiled: Array<[RuleDef, Predicate]>;

  constructor(rules: ReadonlyArray<RuleDef>) {
    this.compiled = evaluationOrder(rules).map((rule): [RuleDef, Predicate] => [rule, compile(rule.name, rule.when)]);
  }

  /** Applies the rules to one applicant, whose base premium is in cents. */
  quote(facts: Facts, base: number): Quote {
    const trace: TraceLine[] = [];
    const reasons: string[] = [];
    const groupsApplied = new Set<string>();
    let premium = base;
    for (const [rule, matches] of this.compiled) {
      if (!matches(facts)) {
        continue;
      }
      const group = rule.group;
      if (group !== undefined && groupsApplied.has(group)) {
        trace.push({ rule: rule.name, note: `not applied: group ${group} is already decided`, amount: 0 });
        continue;
      }
      if (group !== undefined) {
        groupsApplied.add(group);
      }
      this.fired.set(rule.name, (this.fired.get(rule.name) ?? 0) + 1);
      const [amount, note] = effect(rule.action, base);
      premium += amount;
      trace.push({ rule: rule.name, note: rule.stop ? `${note}, then stop` : note, amount });
      if (rule.action.kind === "decline") {
        return { outcome: "declined", base, premium: 0, trace, reasons: [rule.action.reason] };
      }
      if (rule.action.kind === "refer") {
        reasons.push(rule.action.reason);
      }
      if (rule.stop) {
        break;
      }
    }
    return { outcome: reasons.length > 0 ? "referred" : "quoted", base, premium, trace, reasons };
  }
}
