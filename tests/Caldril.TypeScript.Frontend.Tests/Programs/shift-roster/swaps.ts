import type { Employee, Roster, Shift } from "./model.ts";
import type { Rule } from "./rules.ts";

/** `from` hands `give` to `to`, and takes `take` in return when one is named. */
export interface SwapRequest {
  readonly from: string;
  readonly give: string;
  readonly to: string;
  readonly take?: string;
}

export type SwapDecision =
  | { readonly kind: "accepted"; readonly summary: string }
  | { readonly kind: "refused"; readonly reasons: ReadonlyArray<string> };

export class SwapDesk {
  private readonly roster: Roster;
  private readonly rules: ReadonlyArray<Rule>;
  private readonly staff = new Map<string, Employee>();
  private readonly shifts = new Map<string, Shift>();

  constructor(roster: Roster, rules: ReadonlyArray<Rule>, staff: ReadonlyArray<Employee>, shifts: ReadonlyArray<Shift>) {
    this.roster = roster;
    this.rules = rules;
    for (const employee of staff) {
      this.staff.set(employee.name, employee);
    }
    for (const shift of shifts) {
      this.shifts.set(shift.id, shift);
    }
  }

  /** Applies the swap to the roster when every rule still holds for both people. */
  decide(request: SwapRequest): SwapDecision {
    const from = this.staff.get(request.from);
    const to = this.staff.get(request.to);
    const give = this.shifts.get(request.give);
    const take = request.take === undefined ? undefined : this.shifts.get(request.take);
    if (from === undefined || to === undefined || give === undefined || (request.take !== undefined && take === undefined)) {
      return { kind: "refused", reasons: ["the request names an unknown person or shift"] };
    }
    const reasons: string[] = [];
    if (this.roster.who(give) !== from) {
      reasons.push(`${from.name} is not on ${give.id}`);
    }
    if (take !== undefined && this.roster.who(take) !== to) {
      reasons.push(`${to.name} is not on ${take.id}`);
    }
    if (reasons.length > 0) {
      return { kind: "refused", reasons };
    }
    this.roster.unassign(give);
    if (take !== undefined) {
      this.roster.unassign(take);
      reasons.push(...this.objections(from, take));
    }
    reasons.push(...this.objections(to, give));
    const accepted = reasons.length === 0;
    this.roster.assign(give, accepted ? to : from);
    if (take !== undefined) {
      this.roster.assign(take, accepted ? from : to);
    }
    if (!accepted) {
      return { kind: "refused", reasons };
    }
    const hours = `${from.name} ${this.roster.hoursOf(from)}h, ${to.name} ${this.roster.hoursOf(to)}h`;
    return { kind: "accepted", summary: `now ${hours}` };
  }

  private objections(employee: Employee, shift: Shift): string[] {
    const others = this.roster.shiftsOf(employee);
    const reasons: string[] = [];
    for (const rule of this.rules) {
      const detail = rule.check(employee, shift, others);
      if (detail !== undefined) {
        reasons.push(`${employee.name} ${detail}`);
      }
    }
    return reasons;
  }
}
