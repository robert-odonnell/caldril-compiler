import { Assigner, overtime } from "./assigner.ts";
import type { Solution } from "./assigner.ts";
import { DAYS, Roster, Shift } from "./model.ts";
import type { Employee, Hours, Role } from "./model.ts";
import { standardRules, validate } from "./rules.ts";
import { SwapDesk } from "./swaps.ts";
import type { SwapRequest } from "./swaps.ts";

/** `pattern` has one character for each day, Monday first: a dash marks a day off. */
function employee(name: string, skills: Role[], pattern: string, from: number, to: number, contracted: number, max: number): Employee {
  const availability = [...pattern].map((mark): Hours | undefined => (mark === "-" ? undefined : { from, to }));
  return { name, skills, availability, contractedHours: contracted, maxHours: max };
}

const staff: Employee[] = [
  employee("Ana", ["cook"], "MTWTFSS", 6, 24, 40, 40),
  employee("Ben", ["cook"], "MTWTF--", 6, 24, 32, 40),
  employee("Caro", ["server", "bar"], "MTWTFSS", 14, 27, 24, 32),
  employee("Dev", ["server"], "MTWTFS-", 6, 16, 32, 40),
  employee("Eli", ["cook", "server"], "--WTFSS", 6, 27, 32, 40),
  employee("Fay", ["server"], "MTWTFS-", 6, 27, 16, 32),
  employee("Gus", ["bar", "server"], "---TFSS", 14, 27, 16, 24),
  employee("Hana", ["cook"], "M---FSS", 6, 24, 16, 32),
  employee("Ivo", ["server"], "MT-----", 6, 24, 8, 16),
];

const shifts: Shift[] = [];
for (let day = 0; day < DAYS.length; day++) {
  shifts.push(new Shift(day, "early", 7, 15, "cook"), new Shift(day, "early", 7, 15, "server"));
  shifts.push(new Shift(day, "late", 15, 23, "cook"), new Shift(day, "late", 15, 23, "server"));
  if (day === 4 || day === 5) {
    shifts.push(new Shift(day, "night", 18, 26, "bar"));
  }
  if (day >= 5) {
    shifts.push(new Shift(day, "mid", 11, 19, "server"));
  }
}

const rules = standardRules({ minRestHours: 11, maxConsecutiveDays: 5 });
const demand = shifts.reduce((sum, shift) => sum + shift.hours, 0);
const capacity = staff.reduce((sum, person) => sum + person.maxHours, 0);
console.log(`${shifts.length} shifts need ${demand} hours; ${staff.length} people can work at most ${capacity} hours`);

function printGrid(roster: Roster): void {
  const rows: string[] = [];
  for (const shift of shifts) {
    const label = `${shift.slot} ${shift.role}`;
    if (!rows.includes(label)) {
      rows.push(label);
    }
  }
  console.log(`${"".padEnd(14)}${DAYS.join("   ")}`);
  for (const label of rows) {
    const cells = DAYS.map((_, day) => {
      const shift = shifts.find((candidate) => candidate.day === day && `${candidate.slot} ${candidate.role}` === label);
      if (shift === undefined) {
        return "";
      }
      return roster.who(shift)?.name ?? "open";
    });
    console.log(`${label.padEnd(14)}${cells.map((cell) => cell.padEnd(6)).join("").trimEnd()}`);
  }
}

function printEffort(solution: Solution): void {
  for (const round of solution.rounds) {
    const effort = `nodes ${round.nodes}, dead ends ${round.deadEnds}`;
    console.log(`  search allowing ${round.allowedUnfilled} unfilled: ${round.outcome} (${effort})`);
  }
}

function overtimeRange(roster: Roster): string {
  const hours = staff.map((person) => overtime(person, roster));
  const squares = hours.reduce((sum, value) => sum + value * value, 0);
  return `overtime from ${Math.min(...hours)}h to ${Math.max(...hours)}h, sum of squares ${squares}`;
}

const solution = new Assigner(staff, shifts, rules, overtime, 2000).solve(4);
const roster = solution.roster;
printGrid(roster);
console.log(`${"".padEnd(6)}shifts hours contract max  days`);
for (const person of staff) {
  const mine = roster.shiftsOf(person);
  const days = DAYS.map((name, day) => (mine.some((shift) => shift.day === day) ? name.charAt(0) : "-")).join("");
  const figures = [mine.length, roster.hoursOf(person), person.contractedHours, person.maxHours];
  console.log(`${person.name.padEnd(6)}${figures.map((value) => value.toString().padStart(6)).join("")}  ${days}`);
}
const worked = staff.reduce((sum, person) => sum + roster.hoursOf(person), 0);
console.log(`filled ${roster.filled} of ${shifts.length} shifts, ${worked} of ${demand} hours; ${overtimeRange(roster)}`);
for (const open of solution.unfilled) {
  console.log(`unfilled ${open.shift.id}: ${open.reason}`);
}
console.log(`placed first: ${solution.trail.slice(0, 4).map((shift) => shift.id).join(", ")}, ...`);
printEffort(solution);
console.log(`rule violations in the roster: ${validate(roster, staff, rules).length}`);

const unbalanced = new Assigner(staff, shifts, rules, () => 0, 2000).solve(4);
console.log(`preferring people in list order: filled ${unbalanced.roster.filled}; ${overtimeRange(unbalanced.roster)}`);
printEffort(unbalanced);
const hurried = new Assigner(staff, shifts, rules, overtime, 25).solve(2);
console.log(`with a budget of 25 nodes: fallback used ${hurried.usedFallback}, filled ${hurried.roster.filled} of ${shifts.length}`);
printEffort(hurried);
console.log(`rule violations in the fallback roster: ${validate(hurried.roster, staff, rules).length}`);

function on(day: string, slot: string, role: Role): Shift {
  const shift = shifts.find((candidate) => candidate.id === `${day} ${slot} ${role}`);
  if (shift === undefined) {
    throw new Error(`no shift ${day} ${slot} ${role}`);
  }
  return shift;
}

function named(name: string): Employee {
  const person = staff.find((candidate) => candidate.name === name);
  if (person === undefined) {
    throw new Error(`no employee ${name}`);
  }
  return person;
}

const handMade = new Roster();
const byHand: Array<[string, string, string, Role]> = [
  ["Ben", "Mon", "early", "server"],
  ["Ben", "Sun", "late", "cook"],
  ["Dev", "Tue", "late", "server"],
  ["Caro", "Sat", "mid", "server"],
  ["Caro", "Sat", "night", "bar"],
  ["Eli", "Wed", "late", "cook"],
  ["Eli", "Thu", "early", "cook"],
  ["Gus", "Thu", "late", "server"],
  ["Gus", "Fri", "night", "bar"],
  ["Gus", "Sat", "late", "server"],
  ["Gus", "Sun", "late", "server"],
];
for (const day of ["Mon", "Tue", "Wed"]) {
  byHand.push(["Ana", day, "early", "cook"]);
}
for (const day of ["Thu", "Fri", "Sat"]) {
  byHand.push(["Ana", day, "late", "cook"]);
}
for (const [name, day, slot, role] of byHand) {
  handMade.assign(on(day, slot, role), named(name));
}
console.log("a hand-made roster breaks:");
for (const violation of validate(handMade, staff, rules)) {
  console.log(`  ${violation.rule.padEnd(16)} ${violation.employee} on ${violation.shift}: ${violation.detail}`);
}

const desk = new SwapDesk(roster, rules, staff, shifts);
const requests: SwapRequest[] = [
  { from: "Ana", give: "Thu early cook", to: "Ben", take: "Thu late cook" },
  { from: "Ana", give: "Mon early cook", to: "Ben", take: "Mon late cook" },
  { from: "Dev", give: "Fri early server", to: "Hana" },
  { from: "Caro", give: "Wed late server", to: "Fay" },
  { from: "Gus", give: "Thu late server", to: "Fay" },
  { from: "Ivo", give: "Mon early server", to: "Dev" },
  { from: "Ben", give: "Wed late cook", to: "Ana" },
  { from: "Zed", give: "Fri night bar", to: "Gus" },
];
for (const request of requests) {
  const decision = desk.decide(request);
  const offer = request.take === undefined ? `gives ${request.give} to` : `swaps ${request.give} for ${request.take} with`;
  const verdict = decision.kind === "accepted" ? `accepted, ${decision.summary}` : `refused: ${decision.reasons.join("; ")}`;
  console.log(`${request.from} ${offer} ${request.to}: ${verdict}`);
}
console.log(`after the swaps: ${roster.filled} filled, ${validate(roster, staff, rules).length} violations; ${overtimeRange(roster)}`);
