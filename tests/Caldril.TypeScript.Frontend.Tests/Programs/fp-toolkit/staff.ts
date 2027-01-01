import { flatMapEither, left, mapEither, right } from "./option.ts";
import type { Either } from "./option.ts";

export interface Employee {
  readonly id: number;
  readonly name: string;
  readonly team: string;
  readonly salary: number;
  readonly joined: number;
  /** The id of the person this one reports to; the head of the company has none. */
  readonly managerId: number | undefined;
}

export interface Rejection {
  readonly line: number;
  readonly field: string;
  readonly reason: string;
}

/** One person per row: id | name | team | monthly salary | year joined | manager's id. */
export const ROWS: readonly string[] = [
  "1|Ines Okafor|platform|9800|2015|",
  "2|Marek Bell|platform|7200|2018|1",
  "3|Sunita Rao|platform|6900|2020|2",
  "4|Tom Achterberg|design|6100|2019|1",
  "5|Lia Fontaine|design|5400|2022|4",
  "6|Noor Haddad|support|4300|2021|1",
  "7||support|4100|2023|6",
  "8|Oskar Lind|support|3900|2023|6",
  "9|Paula Diaz|sales|6600|2017|1",
  "x10|Quinn Avery|design|5200|2021|4",
  "11|Rafael Sousa|platform|72k|2016|2",
  "12|Selin Kaya|platform|7200|2021|2",
  "13|Uma Vance|support|4300|2024",
  "14|Vera Holm|design|5400|2020|4",
];

const TEAMS: readonly string[] = ["platform", "design", "support"];

type Checked<T> = Either<Rejection, T>;

function reject<T>(line: number, field: string, reason: string): Checked<T> {
  return left({ line, field, reason });
}

function wholeNumber(text: string, field: string, line: number): Checked<number> {
  let value = 0;
  for (const char of text) {
    const code = char.codePointAt(0) ?? 0;
    if (code < 48 || code > 57) {
      return reject(line, field, `'${text}' is not a whole number`);
    }
    value = value * 10 + (code - 48);
  }
  return text === "" ? reject(line, field, "is missing") : right(value);
}

function numberWithin(text: string, low: number, high: number, field: string, line: number): Checked<number> {
  return flatMapEither(wholeNumber(text, field, line), (value) =>
    value >= low && value <= high ? right(value) : reject(line, field, `${value} is outside ${low}..${high}`),
  );
}

function nonEmpty(text: string, field: string, line: number): Checked<string> {
  return text.trim() === "" ? reject(line, field, "is missing") : right(text.trim());
}

function knownTeam(text: string, line: number): Checked<string> {
  return TEAMS.includes(text) ? right(text) : reject(line, "team", `'${text}' is not a team`);
}

function optionalId(text: string, line: number): Checked<number | undefined> {
  return text === "" ? right(undefined) : wholeNumber(text, "manager", line);
}

/** Reads one row. Fields are checked from left to right and the first failure is the rejection. */
export function parseEmployee(row: string, line: number): Checked<Employee> {
  const fields = row.split("|");
  if (fields.length !== 6) {
    return reject(line, "row", `has ${fields.length} fields, not 6`);
  }
  const [idText, nameText, teamText, salaryText, joinedText, managerText] = fields;
  return flatMapEither(wholeNumber(idText, "id", line), (id) =>
    flatMapEither(nonEmpty(nameText, "name", line), (name) =>
      flatMapEither(knownTeam(teamText, line), (team) =>
        flatMapEither(numberWithin(salaryText, 1000, 20000, "salary", line), (salary) =>
          flatMapEither(numberWithin(joinedText, 2000, 2025, "joined", line), (joined) =>
            mapEither(optionalId(managerText, line), (managerId): Employee => ({ id, name, team, salary, joined, managerId })),
          ),
        ),
      ),
    ),
  );
}
