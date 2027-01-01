import { ColumnTypeError, cellText, pick, takeRows } from "./columns.ts";
import type { Column } from "./columns.ts";
import { DataFrame } from "./frame.ts";

export type Reducer<T> = (values: ReadonlyArray<T>) => number;

export const sum: Reducer<number> = (values) => values.reduce((total, value) => total + value, 0);

export const mean: Reducer<number> = (values) => (values.length === 0 ? 0 : sum(values) / values.length);

// The smallest (or with -1 the largest) value; zero for no values.
function extreme(values: ReadonlyArray<number>, sign: number): number {
  let best = values.at(0) ?? 0;
  for (const value of values) {
    if ((value - best) * sign < 0) {
      best = value;
    }
  }
  return best;
}

export const median: Reducer<number> = (values) => {
  if (values.length === 0) {
    return 0;
  }
  const sorted = [...values].sort((a, b) => a - b);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
};

export function distinct<T>(values: ReadonlyArray<T>): number {
  return new Set(values).size;
}

export type NumericOp = "sum" | "mean" | "min" | "max" | "median";

// What to compute over a group: "count" and "distinct" take any column, the rest need numbers.
export interface Aggregation {
  readonly op: NumericOp | "count" | "distinct";
  readonly column: string;
  readonly as?: string;
}

const REDUCERS: Record<NumericOp, Reducer<number>> = {
  sum,
  mean,
  min: (values) => extreme(values, 1),
  max: (values) => extreme(values, -1),
  median,
};

function distinctIn(column: Column, rows: ReadonlyArray<number>): number {
  switch (column.kind) {
    case "number":
      return distinct(pick(column.values, rows));
    case "string":
      return distinct(pick(column.values, rows));
    case "boolean":
      return distinct(pick(column.values, rows));
    default: {
      const unreachable: never = column;
      return unreachable;
    }
  }
}

// One aggregate over some rows of a frame.
export function aggregate(frame: DataFrame, rows: ReadonlyArray<number>, spec: Aggregation): number {
  const column = frame.column(spec.column);
  if (spec.op === "count") {
    return rows.length;
  }
  if (spec.op === "distinct") {
    return distinctIn(column, rows);
  }
  if (column.kind !== "number") {
    throw new ColumnTypeError(spec.op, column.name, "number", column.kind);
  }
  return REDUCERS[spec.op](pick(column.values, rows));
}

const SEPARATOR = "\u001f";

// The rows of each distinct combination of key values, in order of first appearance.
export function groupRows(frame: DataFrame, keys: ReadonlyArray<string>): Map<string, number[]> {
  const columns = keys.map((key) => frame.column(key));
  const groups = new Map<string, number[]>();
  for (let row = 0; row < frame.rowCount; row++) {
    const label = columns.map((column) => cellText(column, row)).join(SEPARATOR);
    const rows = groups.get(label);
    if (rows === undefined) {
      groups.set(label, [row]);
    } else {
      rows.push(row);
    }
  }
  return groups;
}

// One row per group: the key columns, then one number column per aggregation.
export function groupBy(frame: DataFrame, keys: ReadonlyArray<string>, specs: ReadonlyArray<Aggregation>): DataFrame {
  const groups = [...groupRows(frame, keys).values()];
  const firsts = groups.map((rows) => rows[0]);
  const keyColumns = keys.map((key) => takeRows(frame.column(key), firsts));
  const computed = specs.map((spec): Column => {
    const name = spec.as ?? `${spec.op}(${spec.column})`;
    return { kind: "number", name, values: groups.map((rows) => aggregate(frame, rows, spec)) };
  });
  return new DataFrame([...keyColumns, ...computed]);
}

// A cross-tabulation: one aggregate per pair of row and column label, with the same aggregate over
// each whole row, each whole column and everything. A pair with no rows has no value.
export interface Pivot {
  readonly title: string;
  readonly rowLabels: ReadonlyArray<string>;
  readonly columnLabels: ReadonlyArray<string>;
  readonly cells: ReadonlyArray<ReadonlyArray<number | undefined>>;
  readonly rowTotals: ReadonlyArray<number>;
  readonly columnTotals: ReadonlyArray<number>;
  readonly grandTotal: number;
}

export function pivot(frame: DataFrame, rowKey: string, columnKey: string, spec: Aggregation): Pivot {
  const byRow = groupRows(frame, [rowKey]);
  const byColumn = groupRows(frame, [columnKey]);
  const byBoth = groupRows(frame, [rowKey, columnKey]);
  const rowLabels = [...byRow.keys()].sort();
  const columnLabels = [...byColumn.keys()].sort();
  const over = (rows: ReadonlyArray<number> | undefined): number | undefined =>
    rows === undefined ? undefined : aggregate(frame, rows, spec);
  const everything = [...byRow.values()].flat();
  return {
    title: `${spec.op}(${spec.column}) by ${rowKey} and ${columnKey}`,
    rowLabels,
    columnLabels,
    cells: rowLabels.map((row) => columnLabels.map((column) => over(byBoth.get(`${row}${SEPARATOR}${column}`)))),
    rowTotals: rowLabels.map((row) => over(byRow.get(row)) ?? 0),
    columnTotals: columnLabels.map((column) => over(byColumn.get(column)) ?? 0),
    grandTotal: aggregate(frame, everything, spec),
  };
}
