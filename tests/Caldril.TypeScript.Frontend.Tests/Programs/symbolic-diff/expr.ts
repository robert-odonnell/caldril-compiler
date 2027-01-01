export type FnName = "sin" | "cos" | "exp" | "ln";

export type Expr =
  | { readonly kind: "num"; readonly value: number }
  | { readonly kind: "var"; readonly name: string }
  | { readonly kind: "add"; readonly left: Expr; readonly right: Expr }
  | { readonly kind: "mul"; readonly left: Expr; readonly right: Expr }
  | { readonly kind: "div"; readonly left: Expr; readonly right: Expr }
  | { readonly kind: "neg"; readonly inner: Expr }
  | { readonly kind: "pow"; readonly base: Expr; readonly exponent: number }
  | { readonly kind: "call"; readonly fn: FnName; readonly arg: Expr };

export const FUNCTIONS: readonly FnName[] = ["sin", "cos", "exp", "ln"];

export function unreachable(_value: never): never {
  throw new Error("unreachable");
}

/** A constant. Negative zero is stored as zero so that it never reaches the printer. */
export const num = (value: number): Expr => ({ kind: "num", value: value === 0 ? 0 : value });
export const variable = (name: string): Expr => ({ kind: "var", name });
export const add = (left: Expr, right: Expr): Expr => ({ kind: "add", left, right });
export const mul = (left: Expr, right: Expr): Expr => ({ kind: "mul", left, right });
export const div = (left: Expr, right: Expr): Expr => ({ kind: "div", left, right });
export const neg = (inner: Expr): Expr => ({ kind: "neg", inner });
export const pow = (base: Expr, exponent: number): Expr => ({ kind: "pow", base, exponent });
export const call = (fn: FnName, arg: Expr): Expr => ({ kind: "call", fn, arg });

/** base^exponent for a non-negative whole exponent, by multiplication. */
export function intPow(base: number, exponent: number): number {
  let result = 1;
  for (let i = 0; i < exponent; i++) {
    result *= base;
  }
  return result;
}

/** A text that two expressions share exactly when they have the same structure. */
export function key(e: Expr): string {
  switch (e.kind) {
    case "num":
      return String(e.value);
    case "var":
      return e.name;
    case "add":
      return `(+ ${key(e.left)} ${key(e.right)})`;
    case "mul":
      return `(* ${key(e.left)} ${key(e.right)})`;
    case "div":
      return `(/ ${key(e.left)} ${key(e.right)})`;
    case "neg":
      return `(- ${key(e.inner)})`;
    case "pow":
      return `(^ ${key(e.base)} ${e.exponent})`;
    case "call":
      return `(${e.fn} ${key(e.arg)})`;
    default:
      return unreachable(e);
  }
}
