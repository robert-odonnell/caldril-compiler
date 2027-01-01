import { Engine } from "./engine.ts";
import { parseProgram } from "./parser.ts";
import { DatalogSyntaxError, SafetyError, StratificationError, showAtom } from "./terms.ts";

/** Evaluates a program and answers its queries, or reports why it was refused. */
function run(title: string, source: string): void {
  try {
    const program = parseProgram(source);
    const engine = new Engine(program);
    console.log(`${title}: ${program.rules.length} clauses, ${program.queries.length} queries`);
    engine.reports.forEach((report, level) => {
      console.log(`  stratum ${level} [${report.predicates.join(" ")}] new facts per iteration: ${report.rounds.join(", ")}`);
    });
    const sizes = engine.sizes();
    const total = sizes.reduce((sum, entry) => sum + entry[1], 0);
    console.log(`  facts: ${sizes.map(([name, size]) => `${name} ${size}`).join(", ")}; total ${total}`);
    for (const query of program.queries) {
      const answers = engine.query(query);
      const text = answers.length === 0 ? "no" : answers[0] === "" ? "yes" : `${answers.length}: ${answers.join("; ")}`;
      console.log(`  ?- ${showAtom(query)}.  ${text}`);
    }
  } catch (error) {
    if (error instanceof DatalogSyntaxError) {
      console.log(`  ${title}: syntax error at ${error.line}:${error.column}: ${error.message}`);
    } else if (error instanceof SafetyError) {
      console.log(`  ${title}: unsafe rule on line ${error.line}: ${error.message}`);
    } else if (error instanceof StratificationError) {
      console.log(`  ${title}: not stratifiable, ${error.message}`);
    } else {
      throw error;
    }
  }
}

run("family", [
  "parent(alice, bob). parent(alice, carol). parent(bob, dave).",
  "parent(bob, erin). parent(carol, frank). parent(dave, gina).",
  "ancestor(X, Y) :- parent(X, Y).",
  "ancestor(X, Y) :- parent(X, Z), ancestor(Z, Y).",
  "sibling(X, Y) :- parent(P, X), parent(P, Y), X != Y.",
  "cousin(X, Y) :- parent(A, X), parent(B, Y), sibling(A, B).",
  "person(X) :- parent(X, _).  person(X) :- parent(_, X).",
  "has_child(X) :- parent(X, _).",
  "leaf(X) :- person(X), not has_child(X).   % negation: evaluated in a later stratum",
  "?- ancestor(alice, X).  ?- ancestor(X, gina).  ?- sibling(X, Y).  ?- cousin(X, Y).",
  "?- leaf(X).  ?- ancestor(alice, gina).  ?- ancestor(gina, alice).  ?- parent(X, X).",
].join("\n"));

run("graph", [
  "edge(a, b). edge(b, c). edge(c, a). edge(c, d). edge(e, f). edge(f, e). edge(g, d).",
  "start(a).",
  "node(X) :- edge(X, _).  node(X) :- edge(_, X).",
  "reach(X) :- start(X).",
  "reach(Y) :- reach(X), edge(X, Y).",
  "path(X, Y) :- edge(X, Y).",
  "path(X, Y) :- path(X, Z), edge(Z, Y).",
  "cyclic(X) :- path(X, X).",
  "unreachable(X) :- node(X), not reach(X).",
  "safe(X) :- node(X), not unreachable(X), not cyclic(X).",
  "stranded(X, Y) :- unreachable(X), unreachable(Y), X != Y, not path(X, Y).",
  "?- reach(X).  ?- unreachable(X).  ?- cyclic(X).  ?- safe(X).  ?- path(g, X).  ?- stranded(X, Y).",
  "?- path(d, _).  ?- path(_, d).  ?- edge(X, X).",
].join("\n"));

run("chain", [
  "next(1, 2). next(2, 3). next(3, 4). next(4, 5). next(5, 6). next(6, 7). next(7, 8).",
  "before(X, Y) :- next(X, Y).",
  "before(X, Y) :- next(X, Z), before(Z, Y).",
  "even(2).  even(Y) :- even(X), next(X, Z), next(Z, Y).",
  "odd(X) :- next(X, _), not even(X).",
  "?- before(X, 4).  ?- even(X).  ?- odd(X).  ?- before(5, 2).",
].join("\n"));

console.log("refused programs:");
run("unbound head", "parent(a, b).\nancestor(X, Y) :- parent(X, Z).");
run("variable in a fact", "likes(alice, X).");
run("unbound negation", "person(a).\nlonely(X) :- person(X), not friend(X, Y).");
run("anonymous negation", "parent(a, b).\nleaf(X) :- parent(_, X), not parent(X, _).");
run("unbound comparison", "item(a).\nodd_one(X) :- item(X), X != Y.");
run("negative cycle", "q(a).\np(X) :- q(X), not r(X).\nr(X) :- q(X), s(X).\ns(X) :- q(X), not p(X).");
run("win-move", "move(a, b). move(b, c).\nwin(X) :- move(X, Y), not win(Y).");
run("missing paren", "parent(alice, bob.\n");
run("arity", "edge(a, b).\nedge(a, b, c).");
run("bad predicate", "edge(a, b).\nPath(X, Y) :- edge(X, Y).");
run("bad body", "p(X) :- q(X), .");
run("unfinished", "p(a).\nq(X) :- p(X)");
