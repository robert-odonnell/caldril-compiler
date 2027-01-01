import type { CsvRecord } from "./csv.ts";

export interface Employee {
  name: string;
  department: string;
  salary: number;
  startYear: number;
}

export interface DepartmentSummary {
  department: string;
  headcount: number;
  total: number;
  average: number;
  highest: Employee;
}

export function toEmployee(record: CsvRecord): Employee {
  const salary = Number(record["salary"]!);
  const startYear = parseInt(record["start"]!, 10);
  if (Number.isNaN(salary) || Number.isNaN(startYear)) {
    throw new Error(`bad number in record for ${record["name"]}`);
  }
  return { name: record["name"]!, department: record["department"]!, salary, startYear };
}

export function summarize(employees: Employee[]): DepartmentSummary[] {
  const groups = new Map<string, Employee[]>();
  for (const employee of employees) {
    const group = groups.get(employee.department);
    if (group) {
      group.push(employee);
    } else {
      groups.set(employee.department, [employee]);
    }
  }
  const summaries: DepartmentSummary[] = [];
  groups.forEach((members, department) => {
    const total = members.reduce((sum, e) => sum + e.salary, 0);
    let highest = members[0];
    for (const member of members) {
      if (member.salary > highest.salary) {
        highest = member;
      }
    }
    summaries.push({ department, headcount: members.length, total, average: total / members.length, highest });
  });
  return summaries.sort((a, b) => b.total - a.total);
}

export function formatMoney(amount: number): string {
  const whole = Math.round(amount);
  const digits = String(whole);
  let out = "";
  for (let i = 0; i < digits.length; i++) {
    if (i > 0 && (digits.length - i) % 3 === 0) {
      out += ",";
    }
    out += digits[i];
  }
  return "$" + out;
}
