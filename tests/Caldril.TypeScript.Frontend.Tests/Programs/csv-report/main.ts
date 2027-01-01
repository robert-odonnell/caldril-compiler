import { parseCsv, parseLine, CsvError } from "./csv.ts";
import { toEmployee, summarize, formatMoney, type Employee } from "./report.ts";

const data = `
name,department,salary,start
Ada Lovelace,Engineering,125000,2015
Grace Hopper,Engineering,132000,2012
"Turing, Alan",Research,118000,2016
Katherine Johnson,Research,121500,2014
Linus,Operations,87000,2019
Margaret Hamilton,Engineering,140250,2010
"Dennis ""dmr"" Ritchie",Operations,99000,2018
Barbara Liskov,Research,127000,2011
`;

const employees: Employee[] = parseCsv(data).map(toEmployee);
console.log(`parsed ${employees.length} employees`);

const columns = ["Department", "People", "Total", "Average", "Top earner"];
const widths = [12, 6, 10, 10, 20];
const header = columns.map((title, i) => (i === 0 || i === 4 ? title.padEnd(widths[i]) : title.padStart(widths[i]))).join(" | ");
console.log(header);
console.log(widths.map((w) => "-".repeat(w)).join("-+-"));
for (const s of summarize(employees)) {
  const cells = [
    s.department.padEnd(widths[0]),
    String(s.headcount).padStart(widths[1]),
    formatMoney(s.total).padStart(widths[2]),
    formatMoney(s.average).padStart(widths[3]),
    s.highest.name.padEnd(widths[4]),
  ];
  console.log(cells.join(" | "));
}

const veterans = employees.filter((e) => e.startYear <= 2014).map((e) => e.name);
console.log(`started by 2014: ${veterans.join("; ")}`);

const payroll = employees.reduce((sum, e) => sum + e.salary, 0);
console.log(`payroll: ${formatMoney(payroll)}`);

const sorted = employees.slice().sort((a, b) => a.startYear - b.startYear);
console.log(`longest serving: ${sorted[0].name} (${2024 - sorted[0].startYear} years)`);

const samples = ['plain,"quoted, with comma",""', 'a,"b ""c"" d",e', '"unterminated,x'];
for (const sample of samples) {
  try {
    const fields = parseLine(sample, 1);
    console.log(`${fields.length} fields: ${fields.map((f) => "[" + f + "]").join(" ")}`);
  } catch (e) {
    if (e instanceof CsvError) {
      console.log(`error (${e.name}): ${e.message}`);
    }
  }
}

try {
  parseCsv("a,b\n1,2\n3");
} catch (e) {
  if (e instanceof CsvError) {
    console.log(`row ${e.row} rejected: ${e.message}`);
  }
}
