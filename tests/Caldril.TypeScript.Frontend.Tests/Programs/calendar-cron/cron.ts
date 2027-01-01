import type { CivilDate } from "./civil.ts";

export type FieldName = "minute" | "hour" | "day-of-month" | "month" | "day-of-week";

interface FieldSpec {
  readonly name: FieldName;
  readonly min: number;
  readonly max: number;
  readonly names: readonly string[];
  /** The value of the first name. */
  readonly nameBase: number;
}

const MINUTE: FieldSpec = { name: "minute", min: 0, max: 59, names: [], nameBase: 0 };
const HOUR: FieldSpec = { name: "hour", min: 0, max: 23, names: [], nameBase: 0 };
const DAY_OF_MONTH: FieldSpec = { name: "day-of-month", min: 1, max: 31, names: [], nameBase: 0 };
const MONTH_NAMES: readonly string[] = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];
const MONTH: FieldSpec = { name: "month", min: 1, max: 12, names: MONTH_NAMES, nameBase: 1 };
// 7 is accepted as another spelling of Sunday and stored as 0.
const DAY_NAMES: readonly string[] = ["SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT"];
const DAY_OF_WEEK: FieldSpec = { name: "day-of-week", min: 0, max: 7, names: DAY_NAMES, nameBase: 0 };

export class CronError extends Error {
  readonly field: FieldName | "expression";
  /** 1-based column in the whole expression. */
  readonly position: number;
  readonly detail: string;

  constructor(field: FieldName | "expression", position: number, detail: string) {
    super(`${field} at column ${position}: ${detail}`);
    this.name = "CronError";
    this.field = field;
    this.position = position;
    this.detail = detail;
  }
}

function isDigit(c: string): boolean {
  return c >= "0" && c <= "9";
}

function isLetter(c: string): boolean {
  return (c >= "a" && c <= "z") || (c >= "A" && c <= "Z");
}

class Cursor {
  private readonly text: string;
  private readonly base: number;
  private index = 0;

  constructor(text: string, base: number) {
    this.text = text;
    this.base = base;
  }

  get column(): number {
    return this.base + this.index;
  }

  get done(): boolean {
    return this.index >= this.text.length;
  }

  /** The next character, or an empty string at the end of the field. */
  peek(): string {
    return this.index < this.text.length ? this.text[this.index] : "";
  }

  advance(): void {
    this.index++;
  }

  takeWhile(accept: (c: string) => boolean): string {
    const start = this.index;
    while (this.index < this.text.length && accept(this.text[this.index])) {
      this.index++;
    }
    return this.text.slice(start, this.index);
  }
}

function describeNext(cursor: Cursor): string {
  return cursor.done ? "the end of the field" : `'${cursor.peek()}'`;
}

function parseValue(spec: FieldSpec, cursor: Cursor): number {
  const column = cursor.column;
  const word = cursor.takeWhile((c) => isDigit(c) || isLetter(c));
  if (word === "") {
    throw new CronError(spec.name, column, `expected a value, found ${describeNext(cursor)}`);
  }
  let value: number;
  if (Array.from(word).every(isDigit)) {
    value = word.length > 6 ? spec.max + 1 : parseInt(word, 10);
  } else {
    const index = spec.names.indexOf(word.toUpperCase());
    if (index < 0) {
      throw new CronError(spec.name, column, `unknown name '${word}'`);
    }
    value = spec.nameBase + index;
  }
  if (value < spec.min || value > spec.max) {
    throw new CronError(spec.name, column, `value ${word} is outside ${spec.min}-${spec.max}`);
  }
  return value;
}

function parseItem(spec: FieldSpec, cursor: Cursor, values: Set<number>): void {
  const start = cursor.column;
  let low = spec.min;
  let high = spec.max;
  if (cursor.peek() === "*") {
    cursor.advance();
  } else {
    low = parseValue(spec, cursor);
    if (cursor.peek() === "-") {
      cursor.advance();
      high = parseValue(spec, cursor);
      if (high < low) {
        throw new CronError(spec.name, start, `range ${low}-${high} runs backwards`);
      }
    } else if (cursor.peek() !== "/") {
      // A single value; "5/10" on the other hand means "from 5 to the maximum, every 10".
      high = low;
    }
  }
  let step = 1;
  if (cursor.peek() === "/") {
    cursor.advance();
    const column = cursor.column;
    const digits = cursor.takeWhile(isDigit);
    if (digits === "") {
      throw new CronError(spec.name, column, `a step needs a number, found ${describeNext(cursor)}`);
    }
    step = digits.length > 6 ? 0 : parseInt(digits, 10);
    if (step < 1) {
      throw new CronError(spec.name, column, "a step must be at least 1");
    }
  }
  for (let value = low; value <= high; value += step) {
    values.add(spec.name === "day-of-week" && value === 7 ? 0 : value);
  }
}

export class CronField {
  readonly name: FieldName;
  /** Written as a bare `*`: the field restricts nothing. */
  readonly wildcard: boolean;
  private readonly values: ReadonlySet<number>;

  constructor(name: FieldName, wildcard: boolean, values: ReadonlySet<number>) {
    this.name = name;
    this.wildcard = wildcard;
    this.values = values;
  }

  has(value: number): boolean {
    return this.values.has(value);
  }

  get size(): number {
    return this.values.size;
  }

  sorted(): number[] {
    return [...this.values].sort((a, b) => a - b);
  }

  /** The values in order, with runs of three or more written as ranges. */
  describe(): string {
    if (this.wildcard) {
      return "*";
    }
    const values = this.sorted();
    const parts: string[] = [];
    let i = 0;
    while (i < values.length) {
      let j = i;
      while (j + 1 < values.length && values[j + 1] === values[j] + 1) {
        j++;
      }
      if (j - i >= 2) {
        parts.push(`${values[i]}-${values[j]}`);
      } else {
        for (let k = i; k <= j; k++) {
          parts.push(String(values[k]));
        }
      }
      i = j + 1;
    }
    return parts.join(",");
  }
}

function parseField(spec: FieldSpec, text: string, column: number): CronField {
  const values = new Set<number>();
  const cursor = new Cursor(text, column);
  while (true) {
    parseItem(spec, cursor, values);
    if (cursor.done) {
      break;
    }
    if (cursor.peek() !== ",") {
      throw new CronError(spec.name, cursor.column, `unexpected '${cursor.peek()}'`);
    }
    cursor.advance();
  }
  return new CronField(spec.name, text === "*", values);
}

/** Splits on blanks, keeping each piece's 1-based column. */
function splitFields(text: string): [string, number][] {
  const pieces: [string, number][] = [];
  let i = 0;
  while (i < text.length) {
    if (text[i] === " " || text[i] === "\t") {
      i++;
      continue;
    }
    const start = i;
    while (i < text.length && text[i] !== " " && text[i] !== "\t") {
      i++;
    }
    pieces.push([text.slice(start, i), start + 1]);
  }
  return pieces;
}

export interface CronExpr {
  readonly source: string;
  readonly minute: CronField;
  readonly hour: CronField;
  readonly dayOfMonth: CronField;
  readonly month: CronField;
  readonly dayOfWeek: CronField;
}

export function parseCron(source: string): CronExpr {
  const pieces = splitFields(source);
  if (pieces.length !== 5) {
    const column = pieces.length > 5 ? pieces[5][1] : source.length + 1;
    throw new CronError("expression", column, `expected 5 fields, found ${pieces.length}`);
  }
  const [minute, hour, dayOfMonth, month, dayOfWeek] = pieces;
  return {
    source,
    minute: parseField(MINUTE, minute[0], minute[1]),
    hour: parseField(HOUR, hour[0], hour[1]),
    dayOfMonth: parseField(DAY_OF_MONTH, dayOfMonth[0], dayOfMonth[1]),
    month: parseField(MONTH, month[0], month[1]),
    dayOfWeek: parseField(DAY_OF_WEEK, dayOfWeek[0], dayOfWeek[1]),
  };
}

/**
 * The day rule of cron: when both the day of the month and the day of the week are restricted,
 * a day matching either one fires; otherwise both must match (and a `*` matches every day).
 */
export function matchesDay(expr: CronExpr, date: CivilDate, weekday: number): boolean {
  const byMonthDay = expr.dayOfMonth.has(date.day);
  const byWeekday = expr.dayOfWeek.has(weekday);
  if (expr.dayOfMonth.wildcard || expr.dayOfWeek.wildcard) {
    return byMonthDay && byWeekday;
  }
  return byMonthDay || byWeekday;
}

export function describeCron(expr: CronExpr): string {
  return [expr.minute, expr.hour, expr.dayOfMonth, expr.month, expr.dayOfWeek]
    .map((field) => `${field.name} ${field.describe()}`)
    .join(" | ");
}
