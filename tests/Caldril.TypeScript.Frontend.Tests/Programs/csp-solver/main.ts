import { CspError } from "./csp.ts";
import type { Problem } from "./csp.ts";
import { DRINKS, PETS, RACERS, australia, cryptarithm, cyclicOrder, queens, racePuzzle } from "./problems.ts";
import { solve } from "./solver.ts";
import type { Options, Outcome, Stats } from "./solver.ts";

function work(stats: Stats): string {
  return `nodes ${stats.nodes}, dead ends ${stats.deadEnds}, prunings ${stats.prunings}, revisions ${stats.revisions}`;
}

function size<V, D>(problem: Problem<V, D>): string {
  return `${problem.variables.length} variables, ${problem.constraints.length} constraints`;
}

// Solves and checks every returned solution against the problem's own constraints.
let verified = 0;
let broken = 0;
function run<V, D>(problem: Problem<V, D>, options: Options = {}): Outcome<V, D> {
  const outcome = solve(problem, options);
  for (const solution of outcome.solutions) {
    if (problem.violations(solution).length === 0) {
      verified++;
    } else {
      broken++;
    }
  }
  return outcome;
}

function wordValue(word: string, digits: ReadonlyMap<string, number>): string {
  let text = "";
  for (const letter of word) {
    text += String(digits.get(letter) ?? "?");
  }
  return text;
}

// Map colouring.
const colouring = australia(["red", "green", "blue"]);
const coloured = run(colouring, { keep: 1 });
console.log(`${colouring.name}: ${size(colouring)}, ${coloured.count} colourings`);
for (const solution of coloured.solutions) {
  console.log(`  first: ${colouring.variables.map((region) => `${region}=${solution.get(region) ?? "?"}`).join(" ")}`);
}
console.log(`  ${work(coloured.stats)}`);
const twoColours = run(australia(["red", "green"]));
console.log(`australia in 2 colours: ${twoColours.count} colourings; ${work(twoColours.stats)}`);

// An ordering that propagation alone refutes.
const cycle = run(cyclicOrder());
console.log(`x < y < z < x: ${cycle.count} solutions, AC-3 emptied ${cycle.emptied ?? "nothing"}; ${work(cycle.stats)}`);
const cycleSearched = run(cyclicOrder(), { propagate: false, forwardCheck: false });
console.log(`  by plain search: ${cycleSearched.count} solutions; ${work(cycleSearched.stats)}`);

// Cryptarithms.
const SUMS: readonly (readonly [readonly string[], string])[] = [
  [["TWO", "TWO"], "FOUR"],
  [["SEND", "MORE"], "MONEY"],
  [["NO", "NO", "TOO"], "LATE"],
  [["ODD", "ODD"], "EVEN"],
];
for (const [addends, total] of SUMS) {
  const sum = cryptarithm(addends, total);
  const solved = run(sum, { keep: 8 });
  console.log(`${sum.name}: ${size(sum)}, solutions ${solved.count}`);
  console.log(`  ${work(solved.stats)}`);
  const lines = solved.solutions.map((digits) => `${addends.map((word) => wordValue(word, digits)).join("+")}=${wordValue(total, digits)}`);
  for (let start = 0; start < lines.length; start += 4) {
    console.log(`  ${lines.slice(start, start + 4).join("  ")}`);
  }
}

// The logic grid.
const puzzle = racePuzzle();
const placed = run(puzzle, { keep: 2 });
console.log(`${puzzle.name}: ${size(puzzle)}, solutions ${placed.count}; ${work(placed.stats)}`);
for (const solution of placed.solutions) {
  const rows: string[] = [];
  for (let place = 1; place <= 4; place++) {
    const who = [RACERS, DRINKS, PETS].map((group) => group.find((name) => solution.get(name) === place) ?? "?");
    rows.push(`${place} ${who.join(" ")}`);
  }
  console.log(`  ${rows.join(" | ")}`);
}

// N queens: counts of all solutions, and the first solution of each board.
for (const n of [4, 5, 6, 7, 8]) {
  const board = queens(n);
  const all = run(board, { keep: 1 });
  const first = all.solutions.map((solution) => board.variables.map((row) => solution.get(row) ?? 0).join(""));
  console.log(`${board.name}: solutions ${all.count}, first ${first.join("")}; ${work(all.stats)}`);
}
console.log(`3 queens: ${run(queens(3)).count} solutions`);

// What each technique saves: nodes searched for all solutions of 6 queens, for the race
// puzzle, and for the first solution of 8 queens.
const STRATEGIES: readonly (readonly [string, Options])[] = [
  ["plain backtracking", { propagate: false, forwardCheck: false, mrv: false }],
  ["MRV", { propagate: false, forwardCheck: false }],
  ["forward checking", { propagate: false, mrv: false }],
  ["forward checking + MRV", { propagate: false }],
  ["AC-3 + forward checking + MRV", {}],
];
for (const [title, options] of STRATEGIES) {
  const six = run(queens(6), options);
  const race = run(racePuzzle(), options);
  const eight = run(queens(8), { ...options, limit: 1 });
  console.log(
    `${title}: 6 queens ${six.count} in ${six.stats.nodes}, race ${race.count} in ${race.stats.nodes}, ` +
      `8 queens ${eight.count} in ${eight.stats.nodes}`,
  );
}
console.log(`solutions checked against their constraints: ${verified} hold, ${broken} broken`);

// Errors.
const ATTEMPTS: readonly (readonly [string, () => void])[] = [
  ["constraint on a missing variable", () => australia(["red"]).binary("WA", "ACT", (x, y) => x !== y)],
  ["variable declared twice", () => queens(4).addVariable(2, [1, 2])],
  ["variable without values", () => colouring.addVariable("ACT", [])],
  ["restriction that leaves nothing", () => racePuzzle().restrict("tea", (place) => place > 1)],
  ["variable twice in one constraint", () => cyclicOrder().nary(["x", "y", "x"], (values) => values.length === 3, "triple")],
  ["addend longer than the total", () => console.log(cryptarithm(["LONGER"], "SUM").name)],
];
for (const [title, attempt] of ATTEMPTS) {
  try {
    attempt();
    console.log(`${title}: accepted`);
  } catch (error) {
    if (!(error instanceof CspError)) {
      throw error;
    }
    console.log(`${title}: CspError ${error.kind} (${error.variable}): ${error.message}`);
  }
}
