export type Role = "cook" | "server" | "bar";

export const DAYS: ReadonlyArray<string> = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

/** Hours of a day someone can work. `to` passes 24 for work that runs past midnight. */
export interface Hours {
  readonly from: number;
  readonly to: number;
}

export interface Employee {
  readonly name: string;
  readonly skills: ReadonlyArray<Role>;
  /** One entry for each day of the week; undefined on a day the person cannot work. */
  readonly availability: ReadonlyArray<Hours | undefined>;
  readonly contractedHours: number;
  readonly maxHours: number;
}

export class Shift {
  readonly id: string;
  readonly day: number;
  readonly slot: string;
  readonly from: number;
  readonly to: number;
  readonly role: Role;

  constructor(day: number, slot: string, from: number, to: number, role: Role) {
    this.id = `${DAYS.at(day)} ${slot} ${role}`;
    this.day = day;
    this.slot = slot;
    this.from = from;
    this.to = to;
    this.role = role;
  }

  get hours(): number {
    return this.to - this.from;
  }

  /** Hours since Monday 00:00. */
  get startsAt(): number {
    return this.day * 24 + this.from;
  }

  get endsAt(): number {
    return this.day * 24 + this.to;
  }

  overlaps(other: Shift): boolean {
    return this.startsAt < other.endsAt && other.startsAt < this.endsAt;
  }

  /** The free hours between two shifts that do not overlap. */
  restBetween(other: Shift): number {
    return this.startsAt < other.startsAt ? other.startsAt - this.endsAt : this.startsAt - other.endsAt;
  }
}

/** Who works which shift. A shift has at most one person; unfilled shifts are simply absent. */
export class Roster {
  private readonly assignee = new Map<string, Employee>();
  private readonly shiftsByName = new Map<string, Shift[]>();

  assign(shift: Shift, employee: Employee): void {
    this.unassign(shift);
    this.assignee.set(shift.id, employee);
    const shifts = this.shiftsByName.get(employee.name);
    if (shifts === undefined) {
      this.shiftsByName.set(employee.name, [shift]);
    } else {
      shifts.push(shift);
    }
  }

  unassign(shift: Shift): void {
    const employee = this.assignee.get(shift.id);
    if (employee === undefined) {
      return;
    }
    this.assignee.delete(shift.id);
    const shifts = this.shiftsByName.get(employee.name) ?? [];
    const index = shifts.indexOf(shift);
    if (index >= 0) {
      shifts.splice(index, 1);
    }
  }

  who(shift: Shift): Employee | undefined {
    return this.assignee.get(shift.id);
  }

  /** The person's shifts in order of starting time. */
  shiftsOf(employee: Employee): Shift[] {
    const shifts = this.shiftsByName.get(employee.name) ?? [];
    return [...shifts].sort((a, b) => a.startsAt - b.startsAt);
  }

  hoursOf(employee: Employee): number {
    let hours = 0;
    for (const shift of this.shiftsByName.get(employee.name) ?? []) {
      hours += shift.hours;
    }
    return hours;
  }

  get filled(): number {
    return this.assignee.size;
  }
}
