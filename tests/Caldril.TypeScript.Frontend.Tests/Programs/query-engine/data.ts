import type { Literal } from "./parser.ts";
import type { Row, Table } from "./executor.ts";

function table(name: string, columns: readonly string[], records: readonly (readonly Literal[])[]): Table {
  const rows: Row[] = records.map((record) => {
    const row = new Map<string, Literal>();
    columns.forEach((columnName, index) => {
      row.set(columnName, record[index]);
    });
    return row;
  });
  return { name, columns, rows };
}

export const TABLES = new Map<string, Table>([
  [
    "employees",
    table(
      "employees",
      ["id", "name", "dept", "city", "salary", "remote"],
      [
        [1, "Amara Okafor", "engineering", "Lagos", 82000, true],
        [2, "Björn Lind", "engineering", "Malmö", 91000, false],
        [3, "Chen Wei", "design", "Taipei", 67000, false],
        [4, "Dalia Haddad", "sales", "Amman", 58000, true],
        [5, "Emil Novak", "engineering", "Brno", 77000, true],
        [6, "Farah Aziz", "sales", "Lahore", 61000, false],
        [7, "Goran Babic", "support", "Split", 45000, false],
        [8, "Hana Sato", "design", "Osaka", 72000, true],
        [9, "Ivo Marin", "support", "Split", 47500, true],
        [10, "Jana Novak", "engineering", "Brno", 99000, false],
      ],
    ),
  ],
  ["empty", table("empty", ["id", "label"], [])],
]);
