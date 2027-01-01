import { Roster } from "./model.ts";
import type { Employee, Shift } from "./model.ts";
import { firstBlock } from "./rules.ts";
import type { Rule, RuleCode } from "./rules.ts";

/** Ranks the people free for a shift: the one with the lowest score is tried first. */
export type Preference = (employee: Employee, roster: Roster) => number;

/** Hours worked beyond the contract (negative while below it). */
export function overtime(employee: Employee, roster: Roster): number {
  return roster.hoursOf(employee) - employee.contractedHours;
}

export interface Round {
  readonly allowedUnfilled: number;
  readonly nodes: number;
  readonly deadEnds: number;
  readonly outcome: "solved" | "no roster exists" | "out of budget";
}

export interface Unfilled {
  readonly shift: Shift;
  readonly reason: string;
}

export interface Solution {
  readonly roster: Roster;
  readonly unfilled: ReadonlyArray<Unfilled>;
  readonly rounds: ReadonlyArray<Round>;
  /** The shifts in the order the successful search placed them. */
  readonly trail: ReadonlyArray<Shift>;
  readonly usedFallback: boolean;
}

/**
 * Fills one shift at a time: always the open shift with the fewest people still free for it,
 * given to the free person the preference ranks first. When that leads nowhere the search
 * goes back and tries the next person. A round allows a fixed number of unfilled
 * shifts; each round allows one more, until one succeeds or the rounds run out.
 */
export class Assigner {
  private readonly employees: ReadonlyArray<Employee>;
  private readonly shifts: Shift[];
  private readonly rules: ReadonlyArray<Rule>;
  private readonly prefer: Preference;
  private readonly nodeBudget: number;
  /** For each shift, the people whom skill and availability allow at all. */
  private readonly eligible = new Map<string, Employee[]>();
  private readonly settled = new Set<Shift>();
  private readonly trail: Shift[] = [];
  private roster = new Roster();
  private nodes = 0;
  private deadEnds = 0;

  constructor(
    employees: ReadonlyArray<Employee>,
    shifts: ReadonlyArray<Shift>,
    rules: ReadonlyArray<Rule>,
    prefer: Preference,
    nodeBudget: number,
  ) {
    this.employees = employees;
    this.prefer = prefer;
    this.shifts = [...shifts].sort((a, b) => a.startsAt - b.startsAt);
    this.rules = rules;
    this.nodeBudget = nodeBudget;
    for (const shift of shifts) {
      this.eligible.set(shift.id, employees.filter((employee) => firstBlock(rules, employee, shift, []) === undefined));
    }
  }

  solve(maxRounds: number): Solution {
    const hopeless = this.shifts.filter((shift) => this.candidates(shift).length === 0).length;
    const rounds: Round[] = [];
    let solved = false;
    for (let allowed = hopeless; !solved && rounds.length < maxRounds; allowed++) {
      this.roster = new Roster();
      this.nodes = 0;
      this.deadEnds = 0;
      solved = this.place(allowed);
      const outcome = solved ? "solved" : this.nodes >= this.nodeBudget ? "out of budget" : "no roster exists";
      rounds.push({ allowedUnfilled: allowed, nodes: this.nodes, deadEnds: this.deadEnds, outcome });
    }
    if (!solved) {
      this.fillInOrder();
    }
    const open = this.shifts.filter((shift) => this.roster.who(shift) === undefined);
    const unfilled = open.map((shift) => ({ shift, reason: this.explain(shift) }));
    return { roster: this.roster, unfilled, rounds, trail: [...this.trail], usedFallback: !solved };
  }

  private place(skipsLeft: number): boolean {
    let shift: Shift | undefined;
    let people: Employee[] = [];
    for (const open of this.shifts) {
      if (!this.settled.has(open)) {
        const free = this.candidates(open);
        if (shift === undefined || free.length < people.length) {
          shift = open;
          people = free;
        }
      }
    }
    if (shift === undefined) {
      return true;
    }
    if (this.nodes >= this.nodeBudget) {
      return false;
    }
    this.nodes++;
    this.settled.add(shift);
    this.trail.push(shift);
    for (const employee of people) {
      this.roster.assign(shift, employee);
      if (this.place(skipsLeft)) {
        return true;
      }
      this.roster.unassign(shift);
    }
    if (skipsLeft > 0 && this.place(skipsLeft - 1)) {
      return true;
    }
    this.settled.delete(shift);
    this.trail.pop();
    this.deadEnds++;
    return false;
  }

  /** The fallback when the search gives up: the shifts in time order, first choice, no going back. */
  private fillInOrder(): void {
    this.roster = new Roster();
    for (const shift of this.shifts) {
      const first = this.candidates(shift).at(0);
      if (first !== undefined) {
        this.roster.assign(shift, first);
      }
    }
  }

  /** The people who may take the shift now, the preferred one first. */
  private candidates(shift: Shift): Employee[] {
    const eligible = this.eligible.get(shift.id) ?? [];
    const free = eligible.filter((employee) => this.blockFor(employee, shift) === undefined);
    return free.sort((a, b) => this.prefer(a, this.roster) - this.prefer(b, this.roster));
  }

  private blockFor(employee: Employee, shift: Shift): RuleCode | undefined {
    return firstBlock(this.rules, employee, shift, this.roster.shiftsOf(employee))?.rule;
  }

  /** Groups the staff by the first rule that keeps each of them off the shift. */
  private explain(shift: Shift): string {
    const blocked = new Map<RuleCode, string[]>();
    for (const employee of this.employees) {
      const rule = this.blockFor(employee, shift);
      if (rule !== undefined) {
        const names = blocked.get(rule) ?? [];
        names.push(employee.name);
        blocked.set(rule, names);
      }
    }
    return [...blocked].map(([rule, names]) => `${rule}: ${names.join(" ")}`).join("; ");
  }
}
