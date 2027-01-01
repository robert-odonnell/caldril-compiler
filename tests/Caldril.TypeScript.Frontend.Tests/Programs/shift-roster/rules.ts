import { DAYS } from "./model.ts";
import type { Employee, Roster, Shift } from "./model.ts";

export type RuleCode = "skill" | "availability" | "double-booking" | "rest" | "max-hours" | "consecutive-days";

export interface Rule {
  readonly code: RuleCode;
  /** Why the employee cannot work the shift on top of the others, or undefined when they can. */
  readonly check: (employee: Employee, shift: Shift, others: ReadonlyArray<Shift>) => string | undefined;
}

export interface Policy {
  readonly minRestHours: number;
  readonly maxConsecutiveDays: number;
}

/** The length of the run of consecutive worked days that contains `day`. */
export function runThrough(worked: ReadonlySet<number>, day: number): number {
  let first = day;
  while (worked.has(first - 1)) {
    first--;
  }
  let last = day;
  while (worked.has(last + 1)) {
    last++;
  }
  return last - first + 1;
}

export function standardRules(policy: Policy): Rule[] {
  return [
    {
      code: "skill",
      check: (employee, shift) => (employee.skills.includes(shift.role) ? undefined : `is not trained as ${shift.role}`),
    },
    {
      code: "availability",
      check: (employee, shift) => {
        const hours = employee.availability.at(shift.day);
        if (hours === undefined) {
          return `does not work on ${DAYS.at(shift.day)}`;
        }
        const inside = shift.from >= hours.from && shift.to <= hours.to;
        return inside ? undefined : `is available ${hours.from}-${hours.to} only`;
      },
    },
    {
      code: "double-booking",
      check: (_employee, shift, others) => {
        const clash = others.find((other) => other.overlaps(shift));
        return clash === undefined ? undefined : `is already on ${clash.id}`;
      },
    },
    {
      code: "rest",
      check: (_employee, shift, others) => {
        for (const other of others) {
          const rest = other.restBetween(shift);
          if (!other.overlaps(shift) && rest < policy.minRestHours) {
            return `has ${rest}h rest by ${other.id}, needs ${policy.minRestHours}h`;
          }
        }
        return undefined;
      },
    },
    {
      code: "max-hours",
      check: (employee, shift, others) => {
        const hours = others.reduce((sum, other) => sum + other.hours, shift.hours);
        return hours > employee.maxHours ? `would work ${hours}h, maximum ${employee.maxHours}h` : undefined;
      },
    },
    {
      code: "consecutive-days",
      check: (_employee, shift, others) => {
        const worked = new Set<number>(others.map((other) => other.day));
        worked.add(shift.day);
        const run = runThrough(worked, shift.day);
        return run > policy.maxConsecutiveDays ? `would work ${run} days in a row` : undefined;
      },
    },
  ];
}

export interface Block {
  readonly rule: RuleCode;
  readonly detail: string;
}

/** The first rule that stops the employee from taking the shift. */
export function firstBlock(
  rules: ReadonlyArray<Rule>,
  employee: Employee,
  shift: Shift,
  others: ReadonlyArray<Shift>,
): Block | undefined {
  for (const rule of rules) {
    const detail = rule.check(employee, shift, others);
    if (detail !== undefined) {
      return { rule: rule.code, detail };
    }
  }
  return undefined;
}

export interface Violation {
  readonly rule: RuleCode;
  readonly employee: string;
  readonly shift: string;
  readonly detail: string;
}

/**
 * Checks a finished roster. Each person's week is replayed in time order and every shift is
 * tested against the ones before it, so a clash between two shifts is reported once.
 */
export function validate(roster: Roster, employees: ReadonlyArray<Employee>, rules: ReadonlyArray<Rule>): Violation[] {
  const violations: Violation[] = [];
  for (const employee of employees) {
    const shifts = roster.shiftsOf(employee);
    shifts.forEach((shift, index) => {
      const earlier = shifts.slice(0, index);
      for (const rule of rules) {
        const detail = rule.check(employee, shift, earlier);
        if (detail !== undefined) {
          violations.push({ rule: rule.code, employee: employee.name, shift: shift.id, detail });
        }
      }
    });
  }
  return violations;
}
