export interface Position {
  readonly line: number;
  readonly column: number;
}

export type FactType = "number" | "string" | "boolean";
export type FactValue = number | string | boolean;
export type CompareOp = "<" | "<=" | ">" | ">=" | "=" | "!=";

/** The `when` part of a rule. Atoms keep the position of their fact name for error messages. */
export type Condition =
  | { readonly kind: "compare"; readonly fact: string; readonly op: CompareOp; readonly value: FactValue; readonly at: Position }
  | { readonly kind: "flag"; readonly fact: string; readonly at: Position }
  | { readonly kind: "not"; readonly operand: Condition }
  | { readonly kind: "and"; readonly left: Condition; readonly right: Condition }
  | { readonly kind: "or"; readonly left: Condition; readonly right: Condition };

/** Percentages are of the base premium, held in basis points. */
export type Action =
  | { readonly kind: "surcharge"; readonly basisPoints: number }
  | { readonly kind: "discount"; readonly basisPoints: number }
  | { readonly kind: "refer"; readonly reason: string }
  | { readonly kind: "decline"; readonly reason: string };

export interface RuleDef {
  readonly name: string;
  readonly priority: number;
  readonly group: string | undefined;
  readonly when: Condition;
  readonly action: Action;
  /** After this rule fires no later rule is looked at. */
  readonly stop: boolean;
  readonly at: Position;
}

/** A rule text that cannot be used: its syntax is wrong, or it misuses a declared fact. */
export class RuleError extends Error {
  readonly kind: "syntax" | "type";
  readonly at: Position;

  constructor(kind: "syntax" | "type", message: string, at: Position) {
    super(message);
    this.name = "RuleError";
    this.kind = kind;
    this.at = at;
  }
}

/** The condition as text with every operator's grouping made explicit. */
export function show(condition: Condition): string {
  switch (condition.kind) {
    case "compare": {
      const value = typeof condition.value === "string" ? `"${condition.value}"` : `${condition.value}`;
      return `${condition.fact} ${condition.op} ${value}`;
    }
    case "flag":
      return condition.fact;
    case "not":
      return `(not ${show(condition.operand)})`;
    case "and":
    case "or":
      return `(${show(condition.left)} ${condition.kind} ${show(condition.right)})`;
    default: {
      const unreachable: never = condition;
      return unreachable;
    }
  }
}

/** One comparison of the rule language; the ordering operators hold between numbers only. */
export function compareValues(op: CompareOp, left: FactValue, right: FactValue): boolean {
  if (op === "=" || op === "!=") {
    return (left === right) === (op === "=");
  }
  if (typeof left !== "number" || typeof right !== "number") {
    return false;
  }
  return op === "<" ? left < right : op === "<=" ? left <= right : op === ">" ? left > right : left >= right;
}
