import { childElements, textContent } from "./nodes.ts";
import type { ElementNode } from "./nodes.ts";
import { openingTag } from "./report.ts";

/** The path could not be read; the column is where reading stopped. */
export class QueryError extends Error {
  readonly column: number;

  constructor(message: string, column: number) {
    super(message);
    this.name = "QueryError";
    this.column = column;
  }
}

type Predicate =
  | { readonly kind: "position"; readonly index: number }
  | { readonly kind: "has"; readonly attribute: string }
  | { readonly kind: "equals"; readonly attribute: string; readonly value: string };

interface Step {
  /** True after "//": any depth below the context node. False after "/": its children only. */
  readonly anyDepth: boolean;
  /** An element name, or "*" for every element. */
  readonly name: string;
  readonly predicates: readonly Predicate[];
}

/** What the path yields for each element it reaches. */
type Projection =
  | { readonly kind: "element" }
  | { readonly kind: "attribute"; readonly name: string }
  | { readonly kind: "text" };

export interface Query {
  readonly steps: readonly Step[];
  readonly projection: Projection;
}

class Scanner {
  private readonly text: string;
  private pos = 0;

  constructor(text: string) {
    this.text = text;
  }

  get done(): boolean {
    return this.pos >= this.text.length;
  }

  accept(literal: string): boolean {
    const found = this.text.startsWith(literal, this.pos);
    if (found) this.pos += literal.length;
    return found;
  }

  /** The longest run of characters that pass the test; `wanted` names it for the error when the run is empty. */
  take(test: (ch: string) => boolean, wanted?: string): string {
    const start = this.pos;
    while (!this.done && test(this.text[this.pos])) this.pos += 1;
    if (wanted !== undefined && this.pos === start) throw this.error(`expected ${wanted}`);
    return this.text.slice(start, this.pos);
  }

  error(message: string): QueryError {
    return new QueryError(message, this.pos + 1);
  }
}

function isNameChar(ch: string): boolean {
  return (ch >= "a" && ch <= "z") || (ch >= "A" && ch <= "Z") || (ch >= "0" && ch <= "9") || "_-.:".includes(ch);
}

/** predicate := position | "@" name | "@" name "=" '"' value '"' */
function parsePredicate(scan: Scanner): Predicate {
  if (!scan.accept("@")) {
    const digits = scan.take((ch) => ch >= "0" && ch <= "9", "a position or an @attribute test");
    if (Number(digits) === 0) throw scan.error("positions count from 1");
    return { kind: "position", index: Number(digits) };
  }
  const attribute = scan.take(isNameChar, "an attribute name");
  if (!scan.accept("=")) return { kind: "has", attribute };
  if (!scan.accept("\"")) throw scan.error("expected a quoted value");
  const value = scan.take((ch) => ch !== "\"");
  if (!scan.accept("\"")) throw scan.error("the quoted value is never closed");
  return { kind: "equals", attribute, value };
}

/** path := (("/" | "//") (name | "*") ("[" predicate "]")*)+ ("/@" name | "/text()")? */
export function parseQuery(source: string): Query {
  const scan = new Scanner(source);
  const steps: Step[] = [];
  let projection: Projection = { kind: "element" };
  while (!scan.done && projection.kind === "element") {
    const anyDepth = scan.accept("//");
    if (!anyDepth && !scan.accept("/")) throw scan.error("expected '/' or '//'");
    if (!anyDepth && scan.accept("@")) {
      projection = { kind: "attribute", name: scan.take(isNameChar, "an attribute name") };
    } else if (!anyDepth && scan.accept("text()")) {
      projection = { kind: "text" };
    } else {
      const name = scan.accept("*") ? "*" : scan.take(isNameChar, "an element name or '*'");
      const predicates: Predicate[] = [];
      while (scan.accept("[")) {
        predicates.push(parsePredicate(scan));
        if (!scan.accept("]")) throw scan.error("expected ']'");
      }
      steps.push({ anyDepth, name, predicates });
    }
  }
  if (!scan.done) throw scan.error("nothing can follow @name or text()");
  if (steps.length === 0) throw scan.error("a path needs an element step");
  return { steps, projection };
}

function descendants(node: ElementNode): ElementNode[] {
  return childElements(node).flatMap((child) => [child, ...descendants(child)]);
}

function applyPredicate(nodes: readonly ElementNode[], predicate: Predicate): ElementNode[] {
  switch (predicate.kind) {
    case "position":
      return nodes.slice(predicate.index - 1, predicate.index);
    case "has":
      return nodes.filter((node) => node.attributes.has(predicate.attribute));
    case "equals":
      return nodes.filter((node) => node.attributes.get(predicate.attribute) === predicate.value);
    default: {
      const unreachable: never = predicate;
      return unreachable;
    }
  }
}

/** The elements a path reaches, in document order and without repeats. */
export function select(query: Query, root: ElementNode): ElementNode[] {
  // The path starts at the document, whose only child is the root element.
  const document: ElementNode = { kind: "element", name: "#document", attributes: new Map<string, string>(), children: [root] };
  let context: ElementNode[] = [document];
  for (const step of query.steps) {
    const reached = new Set<ElementNode>();
    for (const node of context) {
      // A position counts among the elements this step selects from one context node.
      const candidates = step.anyDepth ? descendants(node) : childElements(node);
      let matched = candidates.filter((element) => step.name === "*" || element.name === step.name);
      for (const predicate of step.predicates) matched = applyPredicate(matched, predicate);
      matched.forEach((element) => reached.add(element));
    }
    context = Array.from(reached);
  }
  return context;
}

/** Runs a path and renders each result: an element by its opening tag, an attribute or text by its value. */
export function evaluate(source: string, root: ElementNode): string[] {
  const query = parseQuery(source);
  const projection = query.projection;
  return select(query, root).flatMap((element) => {
    if (projection.kind === "element") return [openingTag(element, false)];
    if (projection.kind === "text") return [textContent(element)];
    const value = element.attributes.get(projection.name);
    return value === undefined ? [] : [value];
  });
}
