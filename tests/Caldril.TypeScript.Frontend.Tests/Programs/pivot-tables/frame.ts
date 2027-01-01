import { ColumnTypeError, UnknownColumnError, cellText, compareRows, takeRows } from "./columns.ts";
import type { Column } from "./columns.ts";

// One row of a frame, read by column name.
export class Row {
  private readonly frame: DataFrame;
  readonly index: number;

  constructor(frame: DataFrame, index: number) {
    this.frame = frame;
    this.index = index;
  }

  num(name: string): number {
    return this.frame.numbers(name)[this.index];
  }

  text(name: string): string {
    return this.frame.strings(name)[this.index];
  }

  flag(name: string): boolean {
    return this.frame.booleans(name)[this.index];
  }
}

export interface SortKey {
  readonly column: string;
  readonly descending?: boolean;
}

// The values that stand in for a missing match in a join.
export interface Fill {
  readonly number: number;
  readonly string: string;
  readonly boolean: boolean;
}

// An immutable table of equally long, uniquely named columns. Every operation returns a new frame.
export class DataFrame {
  readonly columns: ReadonlyArray<Column>;
  readonly rowCount: number;
  private readonly byName = new Map<string, Column>();

  constructor(columns: ReadonlyArray<Column>) {
    this.columns = [...columns];
    this.rowCount = columns.length === 0 ? 0 : columns[0].values.length;
    for (const column of columns) {
      if (this.byName.has(column.name) || column.values.length !== this.rowCount) {
        throw new Error(`column "${column.name}" is duplicated or of a different length`);
      }
      this.byName.set(column.name, column);
    }
  }

  get names(): string[] {
    return this.columns.map((column) => column.name);
  }

  column(name: string): Column {
    const column = this.byName.get(name);
    if (column === undefined) {
      throw new UnknownColumnError(name, this.names);
    }
    return column;
  }

  numbers(name: string, operation: string = "numbers()"): ReadonlyArray<number> {
    const column = this.column(name);
    if (column.kind !== "number") {
      throw new ColumnTypeError(operation, name, "number", column.kind);
    }
    return column.values;
  }

  strings(name: string): ReadonlyArray<string> {
    const column = this.column(name);
    if (column.kind !== "string") {
      throw new ColumnTypeError("strings()", name, "string", column.kind);
    }
    return column.values;
  }

  booleans(name: string): ReadonlyArray<boolean> {
    const column = this.column(name);
    if (column.kind !== "boolean") {
      throw new ColumnTypeError("booleans()", name, "boolean", column.kind);
    }
    return column.values;
  }

  private get rows(): Row[] {
    const rows: Row[] = [];
    for (let index = 0; index < this.rowCount; index++) {
      rows.push(new Row(this, index));
    }
    return rows;
  }

  // The frame made of the given rows, in the order given.
  take(rows: ReadonlyArray<number>): DataFrame {
    return new DataFrame(this.columns.map((column) => takeRows(column, rows)));
  }

  select(...names: string[]): DataFrame {
    return new DataFrame(names.map((name) => this.column(name)));
  }

  filter(keep: (row: Row) => boolean): DataFrame {
    return this.take(this.rows.filter(keep).map((row) => row.index));
  }

  // Sorts by the first key, breaking ties by the next; rows equal on every key keep their order.
  sortBy(...keys: SortKey[]): DataFrame {
    const columns = keys.map((key) => this.column(key.column));
    const order = this.rows.map((row) => row.index);
    order.sort((a, b) => {
      for (let i = 0; i < keys.length; i++) {
        const result = compareRows(columns[i], a, b);
        if (result !== 0) {
          return keys[i].descending === true ? -result : result;
        }
      }
      return 0;
    });
    return this.take(order);
  }

  with(column: Column): DataFrame {
    return new DataFrame([...this.columns.filter((existing) => existing.name !== column.name), column]);
  }

  // Adds (or replaces) a column computed from each row.
  withNumbers(name: string, compute: (row: Row) => number): DataFrame {
    return this.with({ kind: "number", name, values: this.rows.map(compute) });
  }

  withStrings(name: string, compute: (row: Row) => string): DataFrame {
    return this.with({ kind: "string", name, values: this.rows.map(compute) });
  }

  // Every row of this frame with the columns of the row of `right` that has the same key, which
  // must be unique in `right`. A row without a match gets the fill values; they are counted.
  leftJoin(right: DataFrame, key: string, fill: Fill): [DataFrame, number] {
    const mine = this.column(key);
    const theirs = right.column(key);
    const lookup = new Map<string, number>();
    for (let row = 0; row < right.rowCount; row++) {
      lookup.set(cellText(theirs, row), row);
    }
    const matches = this.rows.map((row) => lookup.get(cellText(mine, row.index)) ?? -1);
    const pull = <T>(values: ReadonlyArray<T>, missing: T): T[] => matches.map((match) => (match < 0 ? missing : values[match]));
    const added = right.columns.filter((column) => column.name !== key).map((column): Column => {
      switch (column.kind) {
        case "number":
          return { kind: "number", name: column.name, values: pull(column.values, fill.number) };
        case "string":
          return { kind: "string", name: column.name, values: pull(column.values, fill.string) };
        case "boolean":
          return { kind: "boolean", name: column.name, values: pull(column.values, fill.boolean) };
        default: {
          const unreachable: never = column;
          return unreachable;
        }
      }
    });
    return [new DataFrame([...this.columns, ...added]), matches.filter((match) => match < 0).length];
  }
}
