import { RuleError, show, type FactType, type FactValue, type RuleDef } from "./ast.ts";
import { checkCondition, findDeadRules } from "./checker.ts";
import { MissingFactError, RuleEngine, evaluationOrder, type Quote } from "./engine.ts";
import { parseRules } from "./parser.ts";

const RULES = `# Motor quotes. Rules run from the highest priority down; one rule applies per group.
rule under-age      priority 110: when age < 18 then decline "driver is under 18"
rule toddler        priority 105: when age < 16 then refer "check the date of birth"
rule many-claims    priority 100: when claims >= 4 then decline "four or more claims in five years"
rule teen-driver    priority 90 group age: when age < 21 then surcharge 45%
rule young-driver   priority 80 group age: when age < 25 and vehicle.power > 150 then surcharge 20%
rule young-any      priority 70 group age: when age < 25 then surcharge 10%
rule young-street   priority 65 group age: when age < 23 and not garaged then surcharge 12%
rule senior         priority 60 group age: when age >= 75 then surcharge 15%
rule veteran-novice priority 55: when licence.years >= 10 and (age < 25 or licence.years < 3) and age >= 40
  then discount 3%
rule claims         priority 50: when claims >= 2 and claims <= 3 then surcharge 25%
rule one-claim      priority 50: when claims = 1 then surcharge 7.5%
rule street-value   priority 40: when vehicle.value > 60000 and not garaged then refer "high value kept on the street"
rule city-bike      priority 40:
  when vehicle.type = "motorbike" and region != "valley" or not garaged and vehicle.power > 200 then surcharge 18%
rule telematics     priority 35 group discount: when telematics and age < 30 then discount 12%
rule garaged        priority 30 group discount: when garaged and region != "metro" then discount 5%
rule loyal          priority 20: when licence.years >= 10 and claims = 0 then discount 10% stop
rule veteran        priority 15: when licence.years >= 20 and claims = 0 then discount 2%
rule paperwork      priority 10: when not telematics then surcharge 2%
`;

const MALFORMED: ReadonlyArray<string> = [
  `rule fast-car priority 50 when vehicle.power > 200 then surcharge 30%`,
  `rule coastal priority 40:\n  when region = "harbour then surcharge 5%`,
  `rule colour priority 30: when vehicle.colour = "red" then surcharge 5%`,
  `rule novice priority 30:\n  when garaged and licence.years < "2" then surcharge 15%`,
  `rule risky priority 45: when (age < 21 or claims > 2 then refer "check"`,
  `rule goodwill priority 5: when garaged then waive 10%`,
];

const FACTS: ReadonlyArray<[string, FactType]> = [
  ["age", "number"], ["licence.years", "number"], ["vehicle.type", "string"], ["vehicle.power", "number"],
  ["vehicle.value", "number"], ["claims", "number"], ["region", "string"], ["garaged", "boolean"],
  ["telematics", "boolean"],
];

/** One line for each applicant: a name, then the facts in the order declared; `?` is unknown. */
const APPLICANTS = `
Ada 17  0 car        55  9000 0 metro   no  no
Bo  19  1 car        85 12000 0 valley  yes yes
Cy  23  4 car       190 38000 1 metro   yes no
Di  24  5 van        96 21000 0 harbour no  yes
Ed  78 55 car        77 15000 0 valley  yes no
Flo 41 20 car       110 72000 0 metro   no  no
Gil 35 12 motorbike  70 11000 2 harbour yes no
Hal 52 30 car       140 30000 5 valley  yes no
Ivy 29  9 car       100 26000 3 metro   yes yes
Jo  22  3 car       220 65000 0 metro   no  no
Kai 30 10 car        90 18000 0 valley  yes yes
Lu  45  8 van       105 24000 1 harbour yes ?`;

function money(cents: number): string {
  return (cents / 100).toFixed(2);
}

function readFacts(cells: ReadonlyArray<string>): Map<string, FactValue> {
  const facts = new Map<string, FactValue>();
  FACTS.forEach(([fact, type], index) => {
    const cell = cells.at(index) ?? "?";
    if (cell !== "?") {
      facts.set(fact, type === "number" ? parseInt(cell, 10) : type === "boolean" ? cell === "yes" : cell);
    }
  });
  return facts;
}

const schema = new Map<string, FactType>(FACTS);
function load(text: string): RuleDef[] {
  const parsed = parseRules(text);
  for (const rule of parsed) {
    checkCondition(rule.when, schema);
  }
  return parsed;
}

const rules = load(RULES);
const ordered = evaluationOrder(rules);
console.log(`${rules.length} rules; first to last: ${ordered.slice(0, 6).map((rule) => rule.name).join(", ")}, ...`);
for (const rule of rules.filter((candidate) => candidate.name === "city-bike" || candidate.name === "veteran-novice")) {
  console.log(`${rule.name} = ${show(rule.when)}`);
}
const dead = findDeadRules(ordered);
for (const finding of dead) {
  console.log(`line ${finding.rule.at.line}, ${finding.rule.name} is ${finding.problem}`);
}
MALFORMED.forEach((text, index) => {
  try {
    console.log(`malformed ${index + 1}: accepted ${load(text).length} rules, which is wrong`);
  } catch (error) {
    if (!(error instanceof RuleError)) {
      throw error;
    }
    console.log(`malformed ${index + 1}: ${error.kind} error at ${error.at.line}:${error.at.column}: ${error.message}`);
  }
});

const engine = new RuleEngine(rules);
const quotes = new Map<string, Quote>();
const tally = new Map<string, number>();
let written = 0;
const rows = APPLICANTS.trim().split("\n");
for (const row of rows) {
  const [name = "", ...cells] = row.split(" ").filter((cell) => cell !== "");
  const facts = readFacts(cells);
  const value = facts.get("vehicle.value");
  const base = 30000 + (typeof value === "number" ? value * 2 : 0);
  let outcome = "no quote";
  let detail = "";
  try {
    const quote = engine.quote(facts, base);
    quotes.set(name, quote);
    outcome = quote.outcome;
    const applied = quote.trace.filter((line) => line.amount !== 0).map((line) => line.rule);
    const premium = quote.outcome === "declined" ? "" : `${money(quote.premium).padStart(8)} [${applied.join(", ")}] `;
    detail = `${premium}${quote.reasons.join("; ")}`.trimEnd();
    written += quote.premium;
  } catch (error) {
    if (!(error instanceof MissingFactError)) {
      throw error;
    }
    detail = `${error.name}: ${error.message}`;
  }
  tally.set(outcome, (tally.get(outcome) ?? 0) + 1);
  console.log(`${name.padEnd(4)}base ${money(base).padStart(8)}  ${outcome.padEnd(9)}${detail}`);
}

let reconciled = 0;
for (const [name, quote] of quotes) {
  const sum = quote.trace.reduce((total, line) => total + line.amount, quote.base);
  reconciled += quote.outcome === "declined" || sum === quote.premium ? 1 : 0;
  if (name === "Bo" || name === "Ed" || name === "Jo") {
    console.log(`${name}: base ${money(quote.base)}, ${quote.outcome} at ${money(quote.premium)}`);
    for (const line of quote.trace) {
      const amount = line.amount === 0 ? "" : `${line.amount > 0 ? "+" : ""}${money(line.amount)}`;
      console.log(`  ${line.rule.padEnd(14)}${amount.padStart(8)}  ${line.note}`);
    }
  }
}
const counts = [...tally].map(([outcome, count]) => `${count} ${outcome}`).join(", ");
console.log(`${rows.length} applicants: ${counts}; premium written ${money(written)}`);
const deadFirings = dead.reduce((total, finding) => total + (engine.fired.get(finding.rule.name) ?? 0), 0);
console.log(`breakdowns that add up: ${reconciled} of ${quotes.size}; firings of the ${dead.length} dead rules: ${deadFirings}`);
