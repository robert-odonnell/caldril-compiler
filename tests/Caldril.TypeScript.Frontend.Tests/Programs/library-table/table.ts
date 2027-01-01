export type Align = "left" | "right" | "center";
export type Cell = string | number | boolean | Date | null | undefined;

export interface Column<Row> {
  readonly title: string;
  readonly value: (row: Row) => Cell;
  readonly align?: Align;
  readonly maxWidth?: number;
}

const borders = {
  none: { h: "", v: "  ", x: "" },
  ascii: { h: "-", v: " | ", x: "-+-" },
  box: { h: "─", v: " │ ", x: "─┼─" },
} as const satisfies Record<string, { h: string; v: string; x: string }>;

export type Border = keyof typeof borders;

export interface TableOptions {
  border?: Border;
  header?: boolean;
  empty?: string;
}

function text(value: Cell): string {
  if (value === null || value === undefined) return "";
  if (value instanceof Date) return value.toISOString().slice(0, 10);
  if (typeof value === "number") return Number.isInteger(value) ? `${value}` : value.toFixed(2);
  return String(value);
}

const width = (s: string): number => [...s].length;

function pad(s: string, to: number, align: Align): string {
  const gap = Math.max(0, to - width(s));
  switch (align) {
    case "left": return s + " ".repeat(gap);
    case "right": return " ".repeat(gap) + s;
    case "center": {
      const before = gap >> 1;
      return " ".repeat(before) + s + " ".repeat(gap - before);
    }
  }
}

function clip(s: string, max = Number.MAX_SAFE_INTEGER): string {
  return width(s) <= max ? s : `${[...s].slice(0, max - 1).join("")}…`;
}

export class Table<Row extends object> {
  private readonly rows: Row[] = [];

  constructor(private readonly columns: readonly Column<Row>[], private readonly options: TableOptions = {}) {}

  /** A table of dictionaries, with a column for each key that one of them has. */
  static infer(rows: readonly Record<string, Cell>[], options?: TableOptions): Table<Record<string, Cell>> {
    const keys = [...new Set(rows.flatMap((row) => Object.keys(row)))];
    const columns = keys.map((key): Column<Record<string, Cell>> => ({
      title: key,
      value: (row) => row[key],
      align: rows.every((row) => typeof row[key] === "number") ? "right" : "left",
    }));
    return new Table(columns, options).add(...rows);
  }

  add(...rows: readonly Row[]): this {
    this.rows.push(...rows);
    return this;
  }

  cells(): string[][] {
    return this.rows.map((row) => this.columns.map((column) => this.cell(column, row)));
  }

  *lines(): Generator<string> {
    const { border = "ascii", header = true, empty = "(no rows)" } = this.options;
    const { h, v, x } = borders[border];
    const titles = this.columns.map((c) => c.title);
    const body = this.cells();
    const widths = titles.map((title, i) => Math.max(header ? width(title) : 0, ...body.map((cells) => width(cells[i]!))));
    const line = (cells: readonly string[]) => cells.map((c, i) => pad(c, widths[i]!, this.columns[i]!.align ?? "left")).join(v).trimEnd();
    if (header) {
      yield line(titles);
      if (h !== "") yield widths.map((w) => h.repeat(w)).join(x);
    }
    if (body.length === 0) yield empty;
    else for (const cells of body) yield line(cells);
  }

  toString(): string {
    return [...this.lines()].join("\n");
  }

  private cell(column: Column<Row>, row: Row): string {
    return clip(text(column.value(row)), column.maxWidth);
  }
}

export type Edit<T> = { readonly op: "=" | "+" | "-"; readonly value: T };

/** The shortest edits that make `after` of `before`, by the longest common subsequence. */
export function diff<T>(before: readonly T[], after: readonly T[], same: (a: T, b: T) => boolean = (a, b) => a === b): Edit<T>[] {
  const lengths = Array.from({ length: before.length + 1 }, () => new Uint32Array(after.length + 1));
  for (let i = before.length - 1; i >= 0; i--) {
    for (let j = after.length - 1; j >= 0; j--) {
      lengths[i]![j] = same(before[i]!, after[j]!) ? lengths[i + 1]![j + 1]! + 1 : Math.max(lengths[i + 1]![j]!, lengths[i]![j + 1]!);
    }
  }
  const edits: Edit<T>[] = [];
  let [i, j] = [0, 0];
  while (i < before.length || j < after.length) {
    if (i < before.length && j < after.length && same(before[i]!, after[j]!)) {
      edits.push({ op: "=", value: before[i++]! });
      j++;
    } else if (j >= after.length || (i < before.length && lengths[i + 1]![j]! >= lengths[i]![j + 1]!)) {
      edits.push({ op: "-", value: before[i++]! });
    } else {
      edits.push({ op: "+", value: after[j++]! });
    }
  }
  return edits;
}

export interface DiffSummary { added: number; removed: number; kept: number }

export function formatDiff(edits: readonly Edit<string>[], context = Infinity): { text: string; summary: DiffSummary } {
  const summary: DiffSummary = { added: 0, removed: 0, kept: 0 };
  const names = { "+": "added", "-": "removed", "=": "kept" } as const;
  for (const { op } of edits) summary[names[op]]++;
  const near = edits.map((_, i) => edits.slice(Math.max(0, i - context), i + context + 1).some(({ op }) => op !== "="));
  const lines: string[] = [];
  edits.forEach(({ op, value }, i) => {
    if (near[i]) lines.push(`${op === "=" ? " " : op} ${value}`);
    else if (i === 0 || near[i - 1]) lines.push("…");
  });
  return { text: lines.join("\n"), summary };
}

export const diffTables = <A extends object, B extends object>(before: Table<A>, after: Table<B>, context?: number) =>
  formatDiff(diff(before.toString().split("\n"), after.toString().split("\n")), context);
