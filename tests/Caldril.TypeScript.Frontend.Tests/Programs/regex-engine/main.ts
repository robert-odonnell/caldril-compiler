import { RegexSyntaxError, describe } from "./ast.ts";
import { Regex } from "./matcher.ts";
import type { Match } from "./matcher.ts";

function showMatch(match: Match | undefined): string {
  return match === undefined ? "none" : `${match.start}..${match.end} "${match.text}"`;
}

function yesNo(flag: boolean): string {
  return flag ? "yes" : "no";
}

function header(regex: Regex): void {
  console.log(`/${regex.pattern}/ ${regex.stateCount} states`);
  console.log("  tree: " + describe(regex.ast));
}

function full(regex: Regex, inputs: readonly string[]): void {
  const verdicts = inputs.map((input) => `${input === "" ? '""' : input}=${yesNo(regex.test(input))}`);
  console.log("  full: " + verdicts.join(" "));
}

function search(regex: Regex, text: string): void {
  console.log(`  search "${text}": ${showMatch(regex.search(text))}`);
}

function all(regex: Regex, text: string): void {
  const found = regex.findAll(text).map((match) => `${match.start}:"${match.text}"`);
  console.log(`  all in "${text}": ${found.length} [${found.join(" ")}]`);
}

const kleene = new Regex("a(b|c)*d");
header(kleene);
full(kleene, ["ad", "abd", "abcbcd", "abxd", "a", ""]);
search(kleene, "xxacbdyyad");

const ident = new Regex("^[A-Za-z_]\\w*$");
header(ident);
full(ident, ["x", "_tmp1", "snake_case", "9lives", "has-dash", ""]);

const serial = new Regex("\\d{3}-[A-F\\d]{2,4}");
header(serial);
full(serial, ["123-AB", "123-A", "123-ABCDE", "999-0F9E", "12-ABC"]);
search(serial, "id 5551-4407-BEEF9, 22-33");

// Leftmost-longest: a backtracking engine would stop at "a" here.
const longest = new Regex("a|ab|abc");
header(longest);
search(longest, "zabcd");
all(longest, "ab a abc abab");

const greedy = new Regex("x.*y");
header(greedy);
search(greedy, "--x1y2y3--");
search(greedy, "--xy--y");
search(greedy, "--y1x2--");

const fields = new Regex("[^,;]*");
header(fields);
all(fields, "a,bb;;ccc");

const spelling = new Regex("colou?r|gr[ae]y");
header(spelling);
all(spelling, "grey color, gray colour, griy colr");

const numbers = new Regex("[+-]?\\d+(\\.\\d*)?");
header(numbers);
full(numbers, ["42", "-3.14", "+7.", ".5", "--1", "1.2.3"]);
all(numbers, "x=3.14, y=-2, z=7. w=.5");

const anchored = new Regex("^ab|cd$|^$");
header(anchored);
all(anchored, "abcdabcd");
full(anchored, ["", "ab", "cd", "abcd"]);

const counted = new Regex("(ab){2,}c{0,2}");
header(counted);
full(counted, ["abab", "ab", "abababcc", "ababccc"]);

// The classic case that takes a backtracking matcher 2^n steps: (a?){n}a{n} against a^n.
const n = 18;
const pathological = new Regex(`(a?){${n}}a{${n}}`);
const subject = "a".repeat(n);
const before = pathological.steps;
const accepted = pathological.test(subject);
const spent = pathological.steps - before;
const bound = pathological.stateCount * (n + 1);
console.log(`/${pathological.pattern}/ ${pathological.stateCount} states, a^${n}: ${yesNo(accepted)}`);
console.log(`  ${spent} state visits, within states x (length + 1) = ${bound}: ${yesNo(spent <= bound)}`);
const others = [n - 1, 2 * n, 2 * n + 1].map((count) => `a^${count}=${yesNo(pathological.test("a".repeat(count)))}`);
console.log("  full: " + others.join(" "));

console.log("-- syntax errors");
const broken = ["a(b|c", "ab)c", "*a", "a|+b", "[z-a]", "[abc", "a{3,1}", "a{,3}", "x{99}", "^*", "ab\\", "a\\q"];
for (const pattern of broken) {
  try {
    const regex = new Regex(pattern);
    console.log(`  /${pattern}/ compiled to ${regex.stateCount} states`);
  } catch (error) {
    if (error instanceof RegexSyntaxError) {
      console.log(`  /${pattern}/ offset ${error.offset}: ${error.message}`);
    } else {
      throw error;
    }
  }
}
