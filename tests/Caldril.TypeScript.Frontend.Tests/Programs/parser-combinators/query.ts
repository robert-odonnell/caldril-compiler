import { between, choice, literal, span } from "./parser.ts";
import type { Parser } from "./parser.ts";
import { isDigit, isWordChar } from "./config.ts";
import type { Entry, Value } from "./config.ts";

export type PathStep =
  | { readonly kind: "key"; readonly name: string }
  | { readonly kind: "index"; readonly index: number };

export class QueryError extends Error {
  readonly path: string;

  constructor(message: string, path: string) {
    super(message);
    this.name = "QueryError";
    this.path = path;
  }
}

/** Paths such as `server.routes[1].path`, read with the same combinators as the files. */
export function buildPathParser(): Parser<PathStep[]> {
  const name = span("key", 1, isWordChar).map((text): PathStep => ({ kind: "key", name: text }));
  const index = between(literal("["), span("index", 1, isDigit), literal("]"))
    .map((digits): PathStep => ({ kind: "index", index: parseInt(digits, 10) }));
  const member = literal(".").andThen(name).map((pair) => pair[1]);
  return name.andThen(choice([member, index]).many()).map(([first, rest]) => [first, ...rest]);
}

export function kindName(value: Value): string {
  return value.kind === "bool" ? "boolean" : value.kind;
}

export function lookup(root: Value, steps: readonly PathStep[]): Value {
  let current = root;
  let trail = "";
  for (const step of steps) {
    if (step.kind === "key") {
      if (current.kind !== "section") {
        throw new QueryError(`'${trail}' is a ${kindName(current)}, not a section`, trail);
      }
      const entry = current.entries.find((candidate) => candidate.key === step.name);
      if (entry === undefined) {
        const where = trail === "" ? "the root" : `'${trail}'`;
        throw new QueryError(`no key '${step.name}' in ${where}`, trail);
      }
      trail = trail === "" ? step.name : `${trail}.${step.name}`;
      current = entry.value;
    } else {
      if (current.kind !== "list") {
        throw new QueryError(`'${trail}' is a ${kindName(current)}, not a list`, trail);
      }
      if (step.index >= current.items.length) {
        throw new QueryError(`index ${step.index} is out of range for '${trail}' (${current.items.length} items)`, trail);
      }
      current = current.items[step.index];
      trail = `${trail}[${step.index}]`;
    }
  }
  return current;
}

function quote(text: string): string {
  let out = '"';
  for (const ch of text) {
    if (ch === '"' || ch === "\\") {
      out += "\\" + ch;
    } else if (ch === "\n") {
      out += "\\n";
    } else if (ch === "\t") {
      out += "\\t";
    } else {
      out += ch;
    }
  }
  return out + '"';
}

/** A value on one line, in the syntax the parser reads. */
export function render(value: Value): string {
  switch (value.kind) {
    case "number":
      return String(value.value);
    case "string":
      return quote(value.value);
    case "bool":
      return value.value ? "true" : "false";
    case "list":
      return "[" + value.items.map(render).join(", ") + "]";
    case "section":
      if (value.entries.length === 0) {
        return "{}";
      }
      return "{ " + value.entries.map((entry) => `${entry.key} = ${render(entry.value)}`).join(" ") + " }";
    default: {
      const unreachable: never = value;
      return unreachable;
    }
  }
}

/** The canonical layout: one entry per line, nested sections as indented blocks. */
export function layout(entries: readonly Entry[], indent: string): string[] {
  const lines: string[] = [];
  for (const entry of entries) {
    if (entry.value.kind === "section" && entry.value.entries.length > 0) {
      lines.push(`${indent}${entry.key} {`);
      lines.push(...layout(entry.value.entries, indent + "  "));
      lines.push(`${indent}}`);
    } else {
      lines.push(`${indent}${entry.key} = ${render(entry.value)}`);
    }
  }
  return lines;
}

/** Counts the values of each kind in a tree, the root included. */
export function census(value: Value, counts: Map<string, number>): void {
  const kind = kindName(value);
  counts.set(kind, (counts.get(kind) ?? 0) + 1);
  if (value.kind === "list") {
    for (const item of value.items) {
      census(item, counts);
    }
  } else if (value.kind === "section") {
    for (const entry of value.entries) {
      census(entry.value, counts);
    }
  }
}
