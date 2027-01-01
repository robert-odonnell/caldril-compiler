import type { OrderRequest, Side } from "./orders.ts";

// A step of a trading script is an order ("ana buy 10 @ 100", optionally followed by "ioc" or "fok";
// "ana sell 5 market"), a change to one ("ana cancel #a1", "ana amend #a1 qty 6", "... price 101")
// or "== title", which prints the book. An order may end in a tag (#a1) by which later steps name
// it; a bare number names an order by its id. Steps on one line are separated by semicolons.
export type Action =
  | { readonly op: "order"; readonly request: OrderRequest; readonly tag: string }
  | { readonly op: "cancel"; readonly trader: string; readonly ref: string }
  | { readonly op: "amend"; readonly trader: string; readonly ref: string; readonly field: "qty" | "price"; readonly value: number }
  | { readonly op: "snapshot"; readonly title: string };

export class ScriptError extends Error {
  readonly step: number;

  constructor(step: number, message: string) {
    super(message);
    this.name = "ScriptError";
    this.step = step;
  }
}

function integer(text: string, step: number, what: string): number {
  const digits = text.startsWith("-") ? text.slice(1) : text;
  if (digits === "" || ![...digits].every((symbol) => symbol >= "0" && symbol <= "9")) {
    throw new ScriptError(step, `${what} "${text}" is not a whole number`);
  }
  return Number(text);
}

export function parseStep(text: string, step: number): Action {
  if (text.startsWith("== ")) {
    return { op: "snapshot", title: text.slice(3) };
  }
  const words = text.split(" ").filter((word) => word !== "");
  const last = words.at(-1) ?? "";
  const tag = words.length > 3 && last.startsWith("#") ? last : "";
  if (tag !== "") {
    words.pop();
  }
  if (words.length < 3) {
    throw new ScriptError(step, `"${text}" is not an instruction`);
  }
  const [trader, verb, target, ...rest] = words;
  if (verb === "cancel" && words.length === 3) {
    return { op: "cancel", trader, ref: target };
  }
  if (verb === "amend" && words.length === 5 && (rest[0] === "qty" || rest[0] === "price")) {
    return { op: "amend", trader, ref: target, field: rest[0], value: integer(rest[1], step, rest[0]) };
  }
  if ((verb !== "buy" && verb !== "sell") || words.length === 3 || words.length > 6) {
    throw new ScriptError(step, `"${text}" is not an instruction`);
  }
  const side: Side = verb;
  const quantity = integer(target, step, "quantity");
  if (words.length === 4 && rest[0] === "market") {
    return { op: "order", request: { kind: "market", trader, side, quantity }, tag };
  }
  const kind = rest.at(2) ?? "limit";
  if (rest[0] !== "@" || words.length < 5 || (kind !== "limit" && kind !== "ioc" && kind !== "fok")) {
    throw new ScriptError(step, `"${text}" should read "<trader> ${verb} <quantity> @ <price> [ioc|fok]"`);
  }
  return { op: "order", request: { kind, trader, side, quantity, price: integer(rest[1], step, "price") }, tag };
}

// Splits script lines into their steps.
export function stepsOf(lines: ReadonlyArray<string>): string[] {
  return lines.flatMap((line) => line.split(";")).map((step) => step.trim()).filter((step) => step !== "");
}

export const SESSION: ReadonlyArray<string> = [
  "ana buy 20 @ 99 #a1; ana sell 20 @ 103 #a2; ben sell 15 @ 102 #b1; cho buy 10 @ 100 #c1",
  "dev buy 25 @ 98 #d1; eve sell 30 @ 105 #e1; ben sell 10 @ 103 #b2; dev buy 15 @ 100 #d2",
  "eve buy 12 @ 97 #e2; ana sell 10 @ 104 #a3; ben buy 5 @ 99 #b3; cho sell 8 @ 106 #c3",
  "cho buy 14 @ 95; dev buy 5 @ 93",
  "== the opening book",
  "dev buy 10 @ 102; cho buy 10 market; ben sell 12 @ 100; eve sell 20 market",
  "ana buy 10 @ 101 #a4; dev sell 25 @ 101 #d3; cho buy 30 @ 103; ben sell 5 @ 99",
  "eve buy 6 @ 103; dev buy 8 @ 100 #d4; ana sell 8 @ 102 #a5; ben buy 7 @ 96",
  "== after the morning's trading",
  "ana amend #a1 qty 12; ben amend #b2 qty 2; eve sell 14 market; dev cancel #d1",
  "cho amend #c3 price 104; eve amend #e1 price 103; cho buy 10 @ 103; ana cancel #a3",
  "ana buy 3 @ 103; dev buy 6 @ 99 #d5; ben buy 9 @ 98 #b4; ana amend #a1 qty 5",
  "== after amendments and cancellations",
  "dev buy 40 @ 104 fok; dev buy 35 @ 104 fok; cho buy 5 market",
  "ana sell 12 @ 101 #a6; ben sell 10 @ 102 #b5; cho sell 7 @ 101 #c4",
  "eve buy 15 @ 101 ioc; eve buy 20 @ 101 ioc; dev sell 30 @ 98 ioc; dev cancel #d5; dev sell 30 @ 98 ioc",
  "cho buy 0 @ 100; cho buy 5 @ -3; ben cancel 999; ben cancel #e2",
  "eve amend #e2 price 102; eve amend #e2 qty 0; ana hold 5; ben buy ten @ 100",
  "ana buy 10 @ 100 #a7; cho buy 6 @ 100 #c5; dev sell 9 @ 103 #d6; ana sell 4 @ 104 #a8; cho buy 8 @ 94",
  "eve buy 10 @ 102 fok; ben sell 20 market; cho sell 3 @ 97",
  "== at the close",
];
