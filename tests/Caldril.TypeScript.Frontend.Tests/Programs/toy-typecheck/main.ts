import { Checker, Environment, TypeError2 } from "./checker.ts";
import {
  apply,
  binary,
  bind,
  bool,
  int,
  lambda,
  list,
  member,
  param,
  rec,
  ref,
  render,
  text,
  when,
} from "./syntax.ts";
import type { Term } from "./syntax.ts";
import { BOOL, fn, INT, listOf, record, show, TEXT } from "./types.ts";

const prelude = new Environment()
  .declare("not", fn([BOOL], BOOL))
  .declare("length", fn([TEXT], INT))
  .declare("sum", fn([listOf(INT)], INT))
  .declare("map", fn([fn([INT], INT), listOf(INT)], listOf(INT)))
  .declare("describe", fn([record([{ name: "name", type: TEXT }])], TEXT));

const checker = new Checker();
let accepted = 0;
let rejected = 0;

function check(label: string, term: Term): void {
  try {
    const type = checker.check(term, prelude);
    accepted++;
    console.log("ok    " + label + " : " + show(type));
  } catch (error) {
    if (!(error instanceof TypeError2)) {
      throw error;
    }
    rejected++;
    console.log("error " + label + " : " + error.message);
    console.log("        in " + error.term);
  }
}

const point = rec({ x: int(3), y: int(4) });
const named = rec({ name: text("origin"), x: int(0), y: int(0) });
const double = lambda([param("n", INT)], binary("*", ref("n"), int(2)));
const compose = lambda(
  [param("f", fn([INT], INT)), param("g", fn([INT], INT))],
  lambda([param("n", INT)], apply(ref("f"), apply(ref("g"), ref("n")))),
);

check("arithmetic", binary("+", int(1), binary("*", int(2), int(3))));
check("conditional", when(binary("<", int(1), int(2)), text("less"), text("more")));
check("let", bind("n", int(5), binary("+", ref("n"), ref("n"))));
check("shadowing", bind("n", int(5), bind("n", text("five"), apply(ref("length"), ref("n")))));
check("lambda", double);
check("application", apply(double, int(21)));
check("higher-order", compose);
check("composition", apply(apply(compose, double, double), int(3)));
check("list", list([int(1), int(2), int(3)]));
check("list-append", binary("+", list([int(1)]), list([], INT)));
check("map", apply(ref("map"), double, list([int(1), int(2)])));
check("sum-of-map", apply(ref("sum"), apply(ref("map"), double, list([int(1), int(2)]))));
check("record", point);
check("member", binary("+", member(point, "x"), member(point, "y")));
check("width-subtyping", apply(ref("describe"), named));
check("annotated-let", bind("p", named, member(ref("p"), "name"), record([{ name: "name", type: TEXT }])));
check("record-branches", when(bool(true), named, rec({ name: text("other") })));
check("nested-lists", list([list([int(1)]), list([], INT)]));
check("list-length", member(list([text("a"), text("b")]), "length"));
check(
  "closure",
  bind("offset", int(10), lambda([param("n", INT)], binary("+", ref("n"), ref("offset")))),
);
check("equality", binary("==", point, rec({ y: int(1), x: int(2) })));

check("mixed-arithmetic", binary("+", int(1), text("one")));
check("bad-condition", when(int(1), int(2), int(3)));
check("branch-mismatch", when(bool(true), int(1), text("one")));
check("unbound", binary("+", ref("missing"), int(1)));
check("not-callable", apply(int(3), int(4)));
check("arity", apply(double, int(1), int(2)));
check("argument", apply(double, text("two")));
check("empty-list", list([]));
check("mixed-list", list([int(1), bool(true)]));
check("missing-field", member(point, "z"));
check("member-of-int", member(int(1), "x"));
check("narrow-record", apply(ref("describe"), point));
check("annotation", bind("n", text("five"), ref("n"), INT));
check("hidden-field", bind("p", named, member(ref("p"), "x"), record([{ name: "name", type: TEXT }])));
check("function-equality", binary("==", double, double));
check("repeated-parameter", lambda([param("a", INT), param("a", INT)], ref("a")));
check("repeated-field", { kind: "record", fields: [{ name: "a", value: int(1) }, { name: "a", value: int(2) }] });
check("callback-type", apply(ref("map"), lambda([param("s", TEXT)], int(1)), list([int(1)])));

console.log(String(accepted) + " accepted, " + String(rejected) + " rejected");
console.log(
  String(checker.statistics.nodes) + " nodes checked, deepest scope " + String(checker.statistics.deepestScope),
);
console.log("example: " + render(apply(apply(compose, double, double), int(3))));
