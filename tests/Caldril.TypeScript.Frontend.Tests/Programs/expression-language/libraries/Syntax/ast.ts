import type { Span } from "./tokens.ts";

export type BinaryOperator = "+" | "-" | "*" | "/" | "^" | "<" | ">" | "==";

export type Expression = Span & (
  | { kind: "literal"; value: number | string }
  | { kind: "name"; name: string }
  | { kind: "negate"; operand: Expression }
  | { kind: "binary"; operator: BinaryOperator; left: Expression; right: Expression }
  | { kind: "conditional"; test: Expression; then: Expression; otherwise: Expression }
  | { kind: "call"; callee: string; args: Expression[] }
  | { kind: "error" }
);

export type Statement = Span & (
  | { kind: "assignment"; name: string; value: Expression }
  | { kind: "function"; name: string; parameters: string[]; body: Expression }
  | { kind: "expression"; value: Expression }
);

export function print(node: Expression): string {
  switch (node.kind) {
    case "literal": return typeof node.value === "string" ? JSON.stringify(node.value) : String(node.value);
    case "name": return node.name;
    case "negate": return `(-${print(node.operand)})`;
    case "binary": return `(${print(node.left)} ${node.operator} ${print(node.right)})`;
    case "conditional": return `(${print(node.test)} ? ${print(node.then)} : ${print(node.otherwise)})`;
    case "call": return `${node.callee}(${node.args.map(print).join(", ")})`;
    case "error": return "<error>";
    default: {
      node satisfies never;
      throw new Error("unknown node");
    }
  }
}
