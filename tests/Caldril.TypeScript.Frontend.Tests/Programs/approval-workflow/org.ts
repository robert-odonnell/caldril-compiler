export type Role = "staff" | "lead" | "head" | "controller" | "cfo";

export interface Person {
  readonly name: string;
  readonly role: Role;
  /** Undefined at the top of the organisation. */
  readonly manager: string | undefined;
}

/** `from` is away from day `start` through day `end`, and `to` acts for them. */
export interface Delegation {
  readonly from: string;
  readonly to: string;
  readonly start: number;
  readonly end: number;
}

/** From `atLeast` (in cents) upwards the holder of `role` joins the approval chain. */
export interface Threshold {
  readonly atLeast: number;
  readonly role: Role;
}

export class Directory {
  private readonly people = new Map<string, Person>();
  private readonly delegations: Delegation[] = [];
  private readonly thresholds: ReadonlyArray<Threshold>;

  constructor(people: ReadonlyArray<Person>, thresholds: ReadonlyArray<Threshold>) {
    for (const person of people) {
      this.people.set(person.name, person);
    }
    this.thresholds = thresholds;
  }

  delegate(delegation: Delegation): void {
    this.delegations.push(delegation);
  }

  managerOf(name: string): string | undefined {
    return this.people.get(name)?.manager;
  }

  /** The nearest holder of the role from `name` upwards; failing that, whoever holds it company-wide. */
  private holder(role: Role, name: string): string | undefined {
    for (let current: string | undefined = name; current !== undefined; current = this.managerOf(current)) {
      if (this.people.get(current)?.role === role) {
        return current;
      }
    }
    for (const person of this.people.values()) {
      if (person.role === role) {
        return person.name;
      }
    }
    return undefined;
  }

  /**
   * Who must approve a document of this amount, in order: the author's manager, then the
   * holder of each role whose threshold the amount reaches. Nobody approves their own
   * document or signs twice; a person named twice signs at the later place.
   */
  chainFor(author: string, amount: number): string[] {
    const chain: Array<string | undefined> = [this.managerOf(author)];
    for (const threshold of this.thresholds) {
      if (amount >= threshold.atLeast) {
        chain.push(this.holder(threshold.role, author));
      }
    }
    const names = chain.flatMap((name) => (name === undefined || name === author ? [] : [name]));
    return names.filter((name, index) => names.lastIndexOf(name) === index);
  }

  /** Who acts for `name` on `day`, following delegations; a circle of delegations ends where it began. */
  actingFor(name: string, day: number): string {
    const seen = new Set<string>([name]);
    let current = name;
    while (true) {
      const away = this.delegations.find((entry) => entry.from === current && day >= entry.start && day <= entry.end);
      if (away === undefined || seen.has(away.to)) {
        return current;
      }
      seen.add(away.to);
      current = away.to;
    }
  }
}
