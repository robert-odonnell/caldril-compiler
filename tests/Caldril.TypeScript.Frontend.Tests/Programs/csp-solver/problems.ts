// The problems: map colouring, cryptarithms, a logic-grid puzzle, N queens, and an ordering
// that cannot be satisfied.
import { CspError, Problem } from "./csp.ts";

const REGIONS: readonly string[] = ["WA", "NT", "SA", "Q", "NSW", "V", "T"];
const BORDERS: readonly (readonly [string, string])[] = [
  ["WA", "NT"], ["WA", "SA"], ["NT", "SA"], ["NT", "Q"], ["SA", "Q"], ["SA", "NSW"], ["SA", "V"], ["Q", "NSW"], ["NSW", "V"],
];

export function range(first: number, last: number): number[] {
  const values: number[] = [];
  for (let value = first; value <= last; value++) {
    values.push(value);
  }
  return values;
}

// Colour the states and territories of Australia so that no two neighbours match.
export function australia(colours: readonly string[]): Problem<string, string> {
  const problem = new Problem<string, string>(`australia in ${colours.length} colours`, (region) => region);
  problem.addVariables(REGIONS, colours);
  for (const [a, b] of BORDERS) {
    problem.binary(a, b, (x, y) => x !== y);
  }
  return problem;
}

// Each letter is a distinct digit, no number starts with zero, and the addends sum to the
// total. One constraint per column ties its letters to the carries in and out.
export function cryptarithm(addends: readonly string[], total: string): Problem<string, number> {
  const problem = new Problem<string, number>(`${addends.join(" + ")} = ${total}`, (name) => name);
  const words = [...addends, total];
  const letters: string[] = [];
  for (const word of words) {
    if (word.length === 0 || word.length > total.length) {
      throw new CspError("bad-word", word === "" ? "(empty)" : word, problem.name);
    }
    for (const letter of word) {
      if (!letters.includes(letter)) {
        letters.push(letter);
      }
    }
  }
  const leading = new Set(words.map((word) => word[0]));
  for (const letter of letters) {
    problem.addVariable(letter, range(leading.has(letter) ? 1 : 0, 9));
  }
  problem.allDifferent(letters);

  let carryIn = "";
  for (let column = 0; column < total.length; column++) {
    const digits = addends.filter((word) => column < word.length).map((word) => word[word.length - 1 - column]);
    const result = total[total.length - 1 - column];
    const carryOut = column + 1 < total.length ? `carry${column + 1}` : "";
    if (carryOut !== "") {
      problem.addVariable(carryOut, range(0, addends.length - 1));
    }
    const scope: string[] = [];
    for (const name of [...digits, result, carryIn, carryOut]) {
      if (name !== "" && !scope.includes(name)) {
        scope.push(name);
      }
    }
    const digitAt = digits.map((letter) => scope.indexOf(letter));
    const resultAt = scope.indexOf(result);
    const inAt = scope.indexOf(carryIn);
    const outAt = scope.indexOf(carryOut);
    problem.nary(
      scope,
      (values) => {
        let sum = inAt >= 0 ? values[inAt] : 0;
        for (const at of digitAt) {
          sum += values[at];
        }
        return sum === values[resultAt] + (outAt >= 0 ? 10 * values[outAt] : 0);
      },
      `column ${column + 1}`,
    );
    carryIn = carryOut;
  }
  return problem;
}

export const RACERS: readonly string[] = ["Ada", "Bo", "Cal", "Di"];
export const DRINKS: readonly string[] = ["tea", "milk", "cola", "juice"];
export const PETS: readonly string[] = ["cat", "dog", "owl", "fish"];

// Four friends finish a race in places 1 to 4; each has one drink and one pet. Every name,
// drink and pet is a variable whose value is the place it belongs to.
export function racePuzzle(): Problem<string, number> {
  const problem = new Problem<string, number>("race puzzle", (name) => name);
  for (const group of [RACERS, DRINKS, PETS]) {
    problem.addVariables(group, range(1, 4));
    problem.allDifferent(group);
  }
  problem.restrict("tea", (place) => place === 1); // the tea drinker won
  problem.binary("Ada", "dog", (ada, dog) => dog === ada + 1, "Ada finished just ahead of the dog's owner");
  problem.binary("Bo", "cola", (bo, cola) => bo === cola, "Bo drinks cola");
  problem.binary("Cal", "owl", (cal, owl) => owl > cal, "the owl's owner finished behind Cal");
  problem.binary("Di", "milk", (di, milk) => Math.abs(di - milk) === 1, "Di finished next to the milk drinker");
  problem.binary("cat", "juice", (cat, juice) => cat === juice, "the cat's owner drinks juice");
  problem.binary("fish", "Di", (fish, di) => di - fish >= 2, "the fish's owner was two or more places ahead of Di");
  return problem;
}

// One queen per row; the value is her column. No two share a column or a diagonal.
export function queens(n: number): Problem<number, number> {
  const problem = new Problem<number, number>(`${n} queens`, (row) => `row ${row}`);
  problem.addVariables(range(1, n), range(1, n));
  for (let a = 1; a <= n; a++) {
    for (let b = a + 1; b <= n; b++) {
      problem.binary(a, b, (x, y) => x !== y && Math.abs(x - y) !== b - a);
    }
  }
  return problem;
}

// x < y < z < x over a small range: no order satisfies it, and propagation alone proves that.
export function cyclicOrder(): Problem<string, number> {
  const problem = new Problem<string, number>("x < y < z < x", (name) => name);
  problem.addVariables(["x", "y", "z"], range(1, 4));
  problem.binary("x", "y", (x, y) => x < y);
  problem.binary("y", "z", (y, z) => y < z);
  problem.binary("z", "x", (z, x) => z < x);
  return problem;
}
