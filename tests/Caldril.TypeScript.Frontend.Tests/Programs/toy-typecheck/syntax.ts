import type { Type } from "./types.ts";

export interface Parameter {
  readonly name: string;
  readonly type: Type;
}

export type Term =
  | { readonly kind: "int"; readonly value: number }
  | { readonly kind: "bool"; readonly value: boolean }
  | { readonly kind: "text"; readonly value: string }
  | { readonly kind: "var"; readonly name: string }
  | { readonly kind: "binary"; readonly op: string; readonly left: Term; readonly right: Term }
  | { readonly kind: "if"; readonly test: Term; readonly then: Term; readonly otherwise: Term }
  | { readonly kind: "let"; readonly name: string; readonly annotation?: Type; readonly value: Term; readonly body: Term }
  | { readonly kind: "lambda"; readonly parameters: readonly Parameter[]; readonly body: Term }
  | { readonly kind: "apply"; readonly callee: Term; readonly args: readonly Term[] }
  | { readonly kind: "list"; readonly items: readonly Term[]; readonly annotation?: Type }
  | { readonly kind: "record"; readonly fields: readonly { readonly name: string; readonly value: Term }[] }
  | { readonly kind: "member"; readonly target: Term; readonly name: string };

export const int = (value: number): Term => ({ kind: "int", value });
export const bool = (value: boolean): Term => ({ kind: "bool", value });
export const text = (value: string): Term => ({ kind: "text", value });
export const ref = (name: string): Term => ({ kind: "var", name });
export const binary = (op: string, left: Term, right: Term): Term => ({ kind: "binary", op, left, right });
export const when = (test: Term, then: Term, otherwise: Term): Term => ({ kind: "if", test, then, otherwise });
export const lambda = (parameters: readonly Parameter[], body: Term): Term => ({ kind: "lambda", parameters, body });
export const apply = (callee: Term, ...args: Term[]): Term => ({ kind: "apply", callee, args });
export const member = (target: Term, name: string): Term => ({ kind: "member", target, name });

export function bind(name: string, value: Term, body: Term, annotation?: Type): Term {
  return { kind: "let", name, annotation, value, body };
}

export function list(items: readonly Term[], annotation?: Type): Term {
  return { kind: "list", items, annotation };
}

export function rec(fields: Record<string, Term>): Term {
  return { kind: "record", fields: Object.entries(fields).map(([name, value]) => ({ name, value })) };
}

export function param(name: string, type: Type): Parameter {
  return { name, type };
}

export function render(term: Term): string {
  switch (term.kind) {
    case "int":
      return String(term.value);
    case "bool":
      return term.value ? "true" : "false";
    case "text":
      return '"' + term.value + '"';
    case "var":
      return term.name;
    case "binary":
      return "(" + render(term.left) + " " + term.op + " " + render(term.right) + ")";
    case "if":
      return "if " + render(term.test) + " then " + render(term.then) + " else " + render(term.otherwise);
    case "let":
      return "let " + term.name + " = " + render(term.value) + " in " + render(term.body);
    case "lambda":
      return "fn(" + term.parameters.map((p) => p.name).join(", ") + ") => " + render(term.body);
    case "apply":
      return render(term.callee) + "(" + term.args.map(render).join(", ") + ")";
    case "list":
      return "[" + term.items.map(render).join(", ") + "]";
    case "record":
      return "{" + term.fields.map((f) => f.name + ": " + render(f.value)).join(", ") + "}";
    case "member":
      return render(term.target) + "." + term.name;
  }
}
