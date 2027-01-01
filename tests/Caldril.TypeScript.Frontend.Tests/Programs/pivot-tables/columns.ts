// A column is a name and an array of values of one type.
export type Column =
  | { readonly kind: "number"; readonly name: string; readonly values: ReadonlyArray<number> }
  | { readonly kind: "string"; readonly name: string; readonly values: ReadonlyArray<string> }
  | { readonly kind: "boolean"; readonly name: string; readonly values: ReadonlyArray<boolean> };

export type ColumnKind = Column["kind"];
export type Cell = number | string | boolean;

export class UnknownColumnError extends Error {
  readonly column: string;
  readonly available: ReadonlyArray<string>;

  constructor(column: string, available: ReadonlyArray<string>) {
    super(`there is no column "${column}"`);
    this.name = "UnknownColumnError";
    this.column = column;
    this.available = available;
  }
}

export class ColumnTypeError extends Error {
  readonly column: string;
  readonly expected: ColumnKind;
  readonly actual: ColumnKind;

  constructor(operation: string, column: string, expected: ColumnKind, actual: ColumnKind) {
    super(`${operation} cannot use column "${column}"`);
    this.name = "ColumnTypeError";
    this.column = column;
    this.expected = expected;
    this.actual = actual;
  }
}

export class RowFormatError extends Error {
  readonly line: number;

  constructor(line: number, message: string) {
    super(message);
    this.name = "RowFormatError";
    this.line = line;
  }
}

// The values at the given positions, in the order given.
export function pick<T>(values: ReadonlyArray<T>, rows: ReadonlyArray<number>): T[] {
  return rows.map((row) => values[row]);
}

// The same column restricted to some rows.
export function takeRows(column: Column, rows: ReadonlyArray<number>): Column {
  switch (column.kind) {
    case "number":
      return { kind: "number", name: column.name, values: pick(column.values, rows) };
    case "string":
      return { kind: "string", name: column.name, values: pick(column.values, rows) };
    case "boolean":
      return { kind: "boolean", name: column.name, values: pick(column.values, rows) };
    default: {
      const unreachable: never = column;
      return unreachable;
    }
  }
}

// Orders two rows of a column: numbers by value, strings by code point, false before true.
export function compareRows(column: Column, a: number, b: number): number {
  switch (column.kind) {
    case "number":
      return column.values[a] - column.values[b];
    case "string":
      return column.values[a] < column.values[b] ? -1 : column.values[a] > column.values[b] ? 1 : 0;
    case "boolean":
      return Number(column.values[a]) - Number(column.values[b]);
    default: {
      const unreachable: never = column;
      return unreachable;
    }
  }
}

export function cellText(column: Column, row: number): string {
  return String(column.values[row]);
}
