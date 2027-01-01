import { ValidationError } from "./errors.ts";
import { divRound, formatCents, percentOf } from "./money.ts";

// What an employee did in one pay period. Each kind of employee reads the members it needs.
export interface WorkRecord {
  readonly hours?: number;
  readonly bonus?: number;
  readonly sales?: number;
  readonly invoices?: ReadonlyArray<number>;
}

export interface EarningLine {
  readonly label: string;
  readonly amount: number;
}

export abstract class Employee {
  private static hired = 0;

  readonly id: string;
  readonly name: string;

  constructor(name: string) {
    Employee.hired += 1;
    this.id = "E" + String(Employee.hired).padStart(3, "0");
    this.name = name;
  }

  static get headcount(): number {
    return Employee.hired;
  }

  abstract get kind(): string;

  // The lines that make up the gross pay of one period.
  abstract earnings(work: WorkRecord): EarningLine[];

  // Whether tax and deductions are withheld from the gross pay.
  get withholds(): boolean {
    return true;
  }

  describe(): string {
    return `${this.id} ${this.name} (${this.kind})`;
  }

  protected line(label: string, amount: number): EarningLine {
    return { label, amount };
  }

  protected checked(field: string, value: number): number {
    if (value < 0) {
      throw new ValidationError(this.id, field, value);
    }
    return value;
  }
}

export class Salaried extends Employee {
  readonly annualSalary: number;

  constructor(name: string, annualSalary: number) {
    super(name);
    this.annualSalary = annualSalary;
  }

  get kind(): string {
    return "salaried";
  }

  get monthlySalary(): number {
    return divRound(this.annualSalary, 12);
  }

  earnings(work: WorkRecord): EarningLine[] {
    const lines = [this.line("salary", this.monthlySalary)];
    if (work.bonus !== undefined) {
      lines.push(this.line("bonus", this.checked("bonus", work.bonus)));
    }
    return lines;
  }

  override describe(): string {
    return `${super.describe()}, ${formatCents(this.annualSalary)} a year`;
  }
}

// A salary plus commission: one rate on sales up to the threshold, a higher one above it.
export class Commissioned extends Salaried {
  static readonly THRESHOLD = 2000000;
  static readonly LOWER_BP = 500;
  static readonly UPPER_BP = 800;

  override get kind(): string {
    return "commissioned";
  }

  commission(sales: number): number {
    const lower = Math.min(sales, Commissioned.THRESHOLD);
    return percentOf(lower, Commissioned.LOWER_BP) + percentOf(sales - lower, Commissioned.UPPER_BP);
  }

  override earnings(work: WorkRecord): EarningLine[] {
    const lines = super.earnings(work);
    const sales = this.checked("sales", work.sales ?? 0);
    lines.push(this.line(`commission on ${formatCents(sales)}`, this.commission(sales)));
    return lines;
  }

  override describe(): string {
    return `${super.describe()} plus commission`;
  }
}

export class Hourly extends Employee {
  // 160 hours.
  static readonly REGULAR_MINUTES = 9600;

  readonly hourlyRate: number;

  constructor(name: string, hourlyRate: number) {
    super(name);
    this.hourlyRate = hourlyRate;
  }

  get kind(): string {
    return "hourly";
  }

  // Time is paid by the minute; minutes past 160 hours earn one and a half times the rate.
  earnings(work: WorkRecord): EarningLine[] {
    const minutes = Math.round(this.checked("hours", work.hours ?? 0) * 60);
    const regular = Math.min(minutes, Hourly.REGULAR_MINUTES);
    const overtime = minutes - regular;
    const lines = [this.line(`regular ${(regular / 60).toFixed(2)} h`, divRound(regular * this.hourlyRate, 60))];
    if (overtime > 0) {
      const pay = divRound(overtime * this.hourlyRate * 3, 120);
      lines.push(this.line(`overtime ${(overtime / 60).toFixed(2)} h at 1.5x`, pay));
    }
    return lines;
  }

  override describe(): string {
    return `${super.describe()}, ${formatCents(this.hourlyRate)} an hour`;
  }
}

export class Contractor extends Employee {
  get kind(): string {
    return "contractor";
  }

  override get withholds(): boolean {
    return false;
  }

  earnings(work: WorkRecord): EarningLine[] {
    const invoices = work.invoices ?? [];
    let total = 0;
    for (const invoice of invoices) {
      total += this.checked("invoice", invoice);
    }
    return [this.line(`${invoices.length} invoice(s)`, total)];
  }

  override describe(): string {
    return `${super.describe()}, paid on invoice without withholding`;
  }
}
