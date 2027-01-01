import type { Condition, Literal, Query, Selection } from "./parser.ts";
import { QueryError } from "./tokens.ts";

export type Row = ReadonlyMap<string, Literal>;

export interface Table {
  readonly name: string;
  readonly columns: readonly string[];
  readonly rows: readonly Row[];
}

export interface ResultSet {
  readonly columns: readonly string[];
  readonly rows: readonly (readonly Literal[])[];
  readonly scanned: number;
}

function compareValues(a: Literal, b: Literal): number {
  if (typeof a === "number" && typeof b === "number") {
    return a - b;
  }
  if (typeof a === "string" && typeof b === "string") {
    return a < b ? -1 : a > b ? 1 : 0;
  }
  if (typeof a === "boolean" && typeof b === "boolean") {
    return a === b ? 0 : a ? 1 : -1;
  }
  throw new QueryError("cannot compare " + typeof a + " with " + typeof b, 0);
}

// '%' matches any run of characters and '_' exactly one.
export function like(text: string, pattern: string): boolean {
  let t = 0;
  let p = 0;
  let starAt = -1;
  let resumeAt = 0;
  while (t < text.length) {
    if (p < pattern.length && (pattern[p] === "_" || pattern[p] === text[t])) {
      t++;
      p++;
    } else if (p < pattern.length && pattern[p] === "%") {
      starAt = p++;
      resumeAt = t;
    } else if (starAt >= 0) {
      p = starAt + 1;
      t = ++resumeAt;
    } else {
      return false;
    }
  }
  while (p < pattern.length && pattern[p] === "%") {
    p++;
  }
  return p === pattern.length;
}

function column(row: Row, name: string): Literal {
  const value = row.get(name);
  if (value === undefined) {
    throw new QueryError("unknown column " + name, 0);
  }
  return value;
}

function matches(row: Row, condition: Condition): boolean {
  switch (condition.kind) {
    case "and":
      return matches(row, condition.left) && matches(row, condition.right);
    case "or":
      return matches(row, condition.left) || matches(row, condition.right);
    case "not":
      return !matches(row, condition.inner);
    case "in": {
      const value = column(row, condition.column);
      return condition.values.some((candidate) => candidate === value);
    }
    case "like": {
      const value = column(row, condition.column);
      return typeof value === "string" && like(value, condition.pattern);
    }
    case "compare": {
      const order = compareValues(column(row, condition.column), condition.value);
      switch (condition.op) {
        case "=":
          return order === 0;
        case "<>":
          return order !== 0;
        case "<":
          return order < 0;
        case "<=":
          return order <= 0;
        case ">":
          return order > 0;
        case ">=":
          return order >= 0;
      }
    }
  }
}

function aggregate(selection: Selection & { kind: "aggregate" }, rows: readonly Row[]): Literal {
  if (selection.column === null) {
    return rows.length;
  }
  const name = selection.column;
  const values = rows.map((row) => column(row, name));
  if (selection.fn === "count") {
    return values.length;
  }
  if (values.length === 0) {
    return 0;
  }
  if (selection.fn === "min" || selection.fn === "max") {
    const sign = selection.fn === "min" ? 1 : -1;
    return values.reduce((best, value) => (compareValues(value, best) * sign < 0 ? value : best));
  }
  let total = 0;
  for (const value of values) {
    if (typeof value !== "number") {
      throw new QueryError(selection.fn + "(" + name + ") needs numbers", 0);
    }
    total += value;
  }
  return selection.fn === "sum" ? total : Math.round((total / values.length) * 100) / 100;
}

export function execute(query: Query, tables: ReadonlyMap<string, Table>): ResultSet {
  const table = tables.get(query.table);
  if (table === undefined) {
    throw new QueryError("unknown table " + query.table, 0);
  }
  const selections: readonly Selection[] = query.all
    ? table.columns.map((name): Selection => ({ kind: "column", column: name, label: name }))
    : query.selections;
  for (const selection of selections) {
    if (selection.column !== null && !table.columns.includes(selection.column)) {
      throw new QueryError("unknown column " + selection.column + " in " + table.name, 0);
    }
  }

  const where = query.where;
  const filtered = where === null ? table.rows.slice() : table.rows.filter((row) => matches(row, where));
  const grouped = query.groupBy.length > 0 || selections.some((selection) => selection.kind === "aggregate");

  let rows: Literal[][];
  if (grouped) {
    for (const selection of selections) {
      if (selection.kind === "column" && !query.groupBy.includes(selection.column)) {
        throw new QueryError(selection.column + " must appear in GROUP BY or in an aggregate", 0);
      }
    }
    const groups = new Map<string, Row[]>();
    if (query.groupBy.length === 0) {
      groups.set("", filtered);
    } else {
      for (const row of filtered) {
        const key = query.groupBy.map((name) => String(column(row, name))).join("|");
        const group = groups.get(key);
        if (group === undefined) {
          groups.set(key, [row]);
        } else {
          group.push(row);
        }
      }
    }
    rows = [];
    for (const group of groups.values()) {
      rows.push(
        selections.map((selection) =>
          selection.kind === "aggregate" ? aggregate(selection, group) : column(group[0], selection.column),
        ),
      );
    }
  } else {
    rows = filtered.map((row) => selections.map((selection) => column(row, selection.column ?? "")));
  }

  const labels = selections.map((selection) => selection.label);
  if (query.orderBy.length > 0) {
    const keys = query.orderBy.map((key) => {
      const index = labels.indexOf(key.label);
      if (index < 0) {
        throw new QueryError("cannot order by " + key.label + ": it is not selected", 0);
      }
      return { index, descending: key.descending };
    });
    rows.sort((a, b) => {
      for (const key of keys) {
        const order = compareValues(a[key.index], b[key.index]);
        if (order !== 0) {
          return key.descending ? -order : order;
        }
      }
      return 0;
    });
  }
  if (query.limit !== null) {
    rows = rows.slice(0, query.limit);
  }
  return { columns: labels, rows, scanned: table.rows.length };
}

export function render(result: ResultSet): string[] {
  const cells = result.rows.map((row) => row.map((value) => String(value)));
  const widths = result.columns.map((name, index) => {
    let width = name.length;
    for (const row of cells) {
      width = Math.max(width, row[index].length);
    }
    return width;
  });
  const numeric = result.columns.map((_, index) => result.rows.length > 0 && result.rows.every((row) => typeof row[index] === "number"));
  const line = (values: readonly string[]): string =>
    values.map((value, index) => (numeric[index] ? value.padStart(widths[index]) : value.padEnd(widths[index]))).join(" | ").trimEnd();
  const out = [line(result.columns), widths.map((width) => "-".repeat(width)).join("-+-")];
  for (const row of cells) {
    out.push(line(row));
  }
  return out;
}
