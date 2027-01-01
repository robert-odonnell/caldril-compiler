import { Commissioned, Contractor, Employee, Hourly, Salaried } from "./employees.ts";
import type { WorkRecord } from "./employees.ts";
import { PayrollError, UnknownDeductionError, ValidationError, type PayrollProblem } from "./errors.ts";
import { MONTHLY_BRACKETS, formatCents, progressiveTax } from "./money.ts";
import { Payroll, renderPayslip, summarize, totalsOf } from "./payroll.ts";
import type { Payslip, Totals } from "./payroll.ts";

const payroll = new Payroll();
payroll.define({ kind: "percent", code: "PEN", label: "pension 5%", stage: "pre-tax", rateBp: 500, annualCap: 100000 });
payroll.define({ kind: "flat", code: "HLT", label: "health plan", stage: "pre-tax", amount: 18000 });
payroll.define({
  kind: "wage-base",
  code: "SOC",
  label: "social insurance 6.2%",
  stage: "post-tax",
  rateBp: 620,
  wageBase: 2000000,
});
payroll.define({ kind: "flat", code: "UNI", label: "union dues", stage: "post-tax", amount: 2500 });
payroll.define({ kind: "repayment", code: "GAR", label: "court order", total: 60000, perPeriod: 25000 });
payroll.define({ kind: "repayment", code: "ADV", label: "salary advance", total: 30000, perPeriod: 10000 });

const ada = new Salaried("Ada Lindqvist", 9600000);
const bram = new Hourly("Bram Okafor", 2850);
const chidi = new Commissioned("Chidi Varga", 3600000);
const dee = new Contractor("Dee Santos");
const eli = new Hourly("Eli Brandt", 1900);
payroll.hire(ada, ["PEN", "HLT", "SOC"]);
payroll.hire(bram, ["PEN", "SOC", "UNI", "GAR"]);
payroll.hire(chidi, ["PEN", "SOC"]);
payroll.hire(dee, []);
payroll.hire(eli, ["HLT", "UNI", "ADV"]);

function report(error: PayrollProblem): string {
  if (error instanceof ValidationError) {
    return `${error.name} for ${error.employeeId}: ${error.message} (${error.field} = ${error.value})`;
  }
  if (error instanceof UnknownDeductionError) {
    return `${error.name} for ${error.employeeId}: code ${error.code}`;
  }
  return `${error.name} for ${error.employeeId}: ${error.message}`;
}

function runPeriod(period: number, records: ReadonlyArray<[Employee, WorkRecord]>): Payslip[] {
  const work = new Map<string, WorkRecord>();
  for (const [employee, record] of records) {
    work.set(employee.id, record);
  }
  const [slips, rejected] = payroll.run(period, work);
  for (const slip of slips) {
    console.log(summarize(slip));
  }
  for (const error of rejected) {
    console.log(`P${period} rejected: ${report(error)}`);
  }
  return slips;
}

function printSlip(slips: ReadonlyArray<Payslip>, employee: Employee): void {
  const slip = slips.find((candidate) => candidate.employee === employee);
  if (slip !== undefined) {
    for (const line of renderPayslip(slip)) {
      console.log(line);
    }
  }
}

function figures(totals: Totals): string {
  const values = [totals.gross, totals.preTax, totals.tax, totals.postTax, totals.net];
  return values.map((value) => formatCents(value).padStart(10)).join("");
}

console.log(`${Employee.headcount} people on the payroll:`);
const everyone: Employee[] = [ada, bram, chidi, dee, eli];
for (const employee of everyone) {
  console.log(`  ${employee.describe()}`);
}
const samples = [50000, 200000, 450000, 1000000].map(
  (pay) => `${formatCents(pay)} -> ${formatCents(progressiveTax(pay, MONTHLY_BRACKETS))}`,
);
console.log(`monthly tax: ${samples.join(", ")}`);

console.log(`${"".padEnd(24)}${["gross", "pre-tax", "tax", "post-tax", "net"].map((h) => h.padStart(10)).join("")}`);
const first = runPeriod(1, [
  [ada, {}],
  [bram, { hours: 172.5 }],
  [chidi, { sales: 1850000 }],
  [dee, { invoices: [120000, 85000] }],
  [eli, { hours: 60 }],
]);
printSlip(first, bram);
runPeriod(2, [
  [ada, { bonus: 250000 }],
  [bram, { hours: -8 }],
  [chidi, { sales: 3125000 }],
  [eli, { hours: 12 }],
]);
runPeriod(2, [[bram, { hours: 151.25 }]]);
const third = runPeriod(3, [
  [ada, {}],
  [bram, { hours: 160 }],
  [chidi, {}],
  [dee, { invoices: [340000] }],
  [eli, { hours: 80.5 }],
]);
printSlip(third, ada);

for (const period of [1, 2, 3]) {
  const slips = payroll.payslips.filter((slip) => slip.period === period);
  console.log(`${`period ${period}, ${slips.length} payslips`.padEnd(24)}${figures(totalsOf(slips))}`);
}
const fromSlips = totalsOf(payroll.payslips);
const books = payroll.books;
console.log(`${"sum of the payslips".padEnd(24)}${figures(fromSlips)}`);
console.log(`${"company books".padEnd(24)}${figures(books)}`);
const balanced = fromSlips.gross - fromSlips.preTax - fromSlips.tax - fromSlips.postTax === fromSlips.net;
console.log(`books match the payslips: ${figures(books) === figures(fromSlips)}; gross less withholdings is net: ${balanced}`);
const toDate = [
  `Ada PEN ${formatCents(payroll.withheldSoFar(ada, "PEN"))}`,
  `Bram GAR ${formatCents(payroll.withheldSoFar(bram, "GAR"))}`,
  `Eli ADV ${formatCents(payroll.withheldSoFar(eli, "ADV"))}`,
];
console.log(`withheld this year: ${toDate.join(", ")}`);

runPeriod(4, [
  [chidi, { sales: -100 }],
  [dee, { invoices: [5000, -1] }],
]);
try {
  payroll.hire(new Hourly("Fay Moreau", 2100), ["UNI", "DEN"]);
} catch (error) {
  if (!(error instanceof PayrollError)) {
    throw error;
  }
  console.log(`hire rejected: ${report(error)}`);
}
console.log(`after the rejections: ${payroll.payslips.length} payslips, ${Employee.headcount} employee records created`);
