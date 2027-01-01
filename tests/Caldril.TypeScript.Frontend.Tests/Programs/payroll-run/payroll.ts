import { stageOf, withhold } from "./deductions.ts";
import type { Deduction, Stage, Withheld } from "./deductions.ts";
import type { EarningLine, Employee, WorkRecord } from "./employees.ts";
import { PayrollError, UnknownDeductionError, type PayrollProblem } from "./errors.ts";
import { MONTHLY_BRACKETS, formatCents, progressiveTax } from "./money.ts";

export interface Payslip {
  readonly period: number;
  readonly employee: Employee;
  readonly earnings: ReadonlyArray<EarningLine>;
  readonly gross: number;
  readonly preTax: ReadonlyArray<Withheld>;
  readonly taxable: number;
  readonly tax: number;
  readonly postTax: ReadonlyArray<Withheld>;
  readonly net: number;
}

export interface Totals {
  gross: number;
  preTax: number;
  tax: number;
  postTax: number;
  net: number;
}

function sumOf(items: ReadonlyArray<Withheld>): number {
  return items.reduce((sum, item) => sum + item.amount, 0);
}

// Totals recomputed from the payslips alone.
export function totalsOf(slips: ReadonlyArray<Payslip>): Totals {
  const totals: Totals = { gross: 0, preTax: 0, tax: 0, postTax: 0, net: 0 };
  for (const slip of slips) {
    totals.gross += slip.gross;
    totals.preTax += sumOf(slip.preTax);
    totals.tax += slip.tax;
    totals.postTax += sumOf(slip.postTax);
    totals.net += slip.net;
  }
  return totals;
}

export class Payroll {
  readonly payslips: Payslip[] = [];
  // The company's books, posted as each amount is withheld or paid.
  readonly books: Totals = { gross: 0, preTax: 0, tax: 0, postTax: 0, net: 0 };
  private readonly staff: Employee[] = [];
  private readonly catalogue = new Map<string, Deduction>();
  private readonly enrolments = new Map<string, Deduction[]>();
  private readonly grossToDate = new Map<string, number>();
  private readonly withheldToDate = new Map<string, number>();

  define(deduction: Deduction): void {
    this.catalogue.set(deduction.code, deduction);
  }

  // Puts an employee on the payroll with deductions in the order they are withheld.
  hire(employee: Employee, codes: ReadonlyArray<string>): void {
    const deductions: Deduction[] = [];
    for (const code of codes) {
      const deduction = this.catalogue.get(code);
      if (deduction === undefined) {
        throw new UnknownDeductionError(employee.id, code);
      }
      deductions.push(deduction);
    }
    this.staff.push(employee);
    this.enrolments.set(employee.id, deductions);
  }

  withheldSoFar(employee: Employee, code: string): number {
    return this.withheldToDate.get(`${employee.id}/${code}`) ?? 0;
  }

  // Pays everyone who has a work record for the period. A record that fails validation
  // pays nothing and leaves the year-to-date figures alone.
  run(period: number, work: ReadonlyMap<string, WorkRecord>): [Payslip[], PayrollProblem[]] {
    const slips: Payslip[] = [];
    const rejected: PayrollProblem[] = [];
    for (const employee of this.staff) {
      const record = work.get(employee.id);
      if (record === undefined) {
        continue;
      }
      try {
        slips.push(this.settle(period, employee, record));
      } catch (error) {
        if (!(error instanceof PayrollError)) {
          throw error;
        }
        rejected.push(error);
      }
    }
    return [slips, rejected];
  }

  private settle(period: number, employee: Employee, work: WorkRecord): Payslip {
    const earnings = employee.earnings(work);
    const gross = earnings.reduce((sum, line) => sum + line.amount, 0);
    const grossBefore = this.grossToDate.get(employee.id) ?? 0;
    const preTax: Withheld[] = [];
    const postTax: Withheld[] = [];
    let left = gross;
    let taxable = 0;
    let tax = 0;
    const take = (stage: Stage, into: Withheld[]): number => {
      let taken = 0;
      for (const deduction of this.enrolments.get(employee.id) ?? []) {
        if (stageOf(deduction) === stage) {
          const key = `${employee.id}/${deduction.code}`;
          const withheldBefore = this.withheldToDate.get(key) ?? 0;
          const item = withhold(deduction, gross, left - taken, { grossBefore, withheldBefore });
          this.withheldToDate.set(key, withheldBefore + item.amount);
          into.push(item);
          taken += item.amount;
        }
      }
      return taken;
    };
    if (employee.withholds) {
      const before = take("pre-tax", preTax);
      taxable = gross - before;
      tax = progressiveTax(taxable, MONTHLY_BRACKETS);
      left = taxable - tax;
      const after = take("post-tax", postTax);
      left -= after;
      this.books.preTax += before;
      this.books.tax += tax;
      this.books.postTax += after;
    }
    this.grossToDate.set(employee.id, grossBefore + gross);
    this.books.gross += gross;
    this.books.net += left;
    const slip: Payslip = { period, employee, earnings, gross, preTax, taxable, tax, postTax, net: left };
    this.payslips.push(slip);
    return slip;
  }
}

function row(label: string, amount: number): string {
  return `  ${label.padEnd(44)}${formatCents(amount).padStart(10)}`;
}

function withheldRow(item: Withheld): string {
  const note = item.note === undefined ? "" : ` [${item.note}]`;
  return row(`${item.code} ${item.label}${note}`, item.amount === 0 ? 0 : -item.amount);
}

export function renderPayslip(slip: Payslip): string[] {
  const lines = [`Payslip for period ${slip.period}: ${slip.employee.describe()}`];
  for (const line of slip.earnings) {
    lines.push(row(line.label, line.amount));
  }
  lines.push(row("GROSS PAY", slip.gross));
  lines.push(...slip.preTax.map(withheldRow));
  lines.push(row("taxable pay", slip.taxable));
  lines.push(row("income tax", slip.tax === 0 ? 0 : -slip.tax));
  lines.push(...slip.postTax.map(withheldRow));
  lines.push(row("NET PAY", slip.net));
  return lines;
}

// One line per payslip: the five figures, then any notes on its deductions.
export function summarize(slip: Payslip): string {
  const figures = [slip.gross, sumOf(slip.preTax), slip.tax, sumOf(slip.postTax), slip.net];
  const notes: string[] = [];
  for (const item of [...slip.preTax, ...slip.postTax]) {
    if (item.note !== undefined) {
      notes.push(`${item.code} ${item.note}`);
    }
  }
  const who = `P${slip.period} ${slip.employee.id} ${slip.employee.name}`.padEnd(24);
  return `${who}${figures.map((value) => formatCents(value).padStart(10)).join("")}  ${notes.join("; ")}`.trimEnd();
}
