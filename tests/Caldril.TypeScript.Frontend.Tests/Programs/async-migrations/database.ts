export type Cell = string | number | boolean;
export type ColumnType = "text" | "integer" | "flag";

export interface Column {
  readonly name: string;
  readonly type: ColumnType;
  // The value rows already in the table take when the column is added.
  readonly fallback: Cell;
}

export type Row = ReadonlyMap<string, Cell>;

export class SchemaError extends Error {
  readonly table: string;

  constructor(table: string, message: string) {
    super(`${table}: ${message}`);
    this.name = "SchemaError";
    this.table = table;
  }
}

function typeOf(cell: Cell): ColumnType {
  return typeof cell === "string" ? "text" : typeof cell === "number" ? "integer" : "flag";
}

// What a reader sees of a table.
export interface TableView {
  readonly name: string;
  rows(): readonly Row[];
  describe(): string;
  rowTexts(): string[];
}

class Table implements TableView {
  readonly name: string;
  private columns = new Map<string, Column>();
  private records: Map<string, Cell>[] = [];

  constructor(name: string) {
    this.name = name;
  }

  clone(): Table {
    const copy = new Table(this.name);
    copy.columns = new Map(this.columns);
    copy.records = this.records.map((record) => new Map(record));
    return copy;
  }

  private need(column: string): Column {
    const found = this.columns.get(column);
    if (found === undefined) throw new SchemaError(this.name, `no column '${column}'`);
    return found;
  }

  private checkType(column: Column, cell: Cell): void {
    if (typeOf(cell) !== column.type) throw new SchemaError(this.name, `'${column.name}' takes ${column.type}`);
  }

  addColumn(column: Column): void {
    if (this.columns.has(column.name)) throw new SchemaError(this.name, `column '${column.name}' already exists`);
    this.checkType(column, column.fallback);
    this.columns.set(column.name, column);
    for (const record of this.records) {
      record.set(column.name, column.fallback);
    }
  }

  dropColumn(name: string): void {
    this.need(name);
    this.columns.delete(name);
    for (const record of this.records) {
      record.delete(name);
    }
  }

  // The column keeps its place: the columns are rebuilt in their order.
  renameColumn(from: string, to: string): void {
    this.need(from);
    if (this.columns.has(to)) throw new SchemaError(this.name, `column '${to}' already exists`);
    const renamed = new Map<string, Column>();
    for (const [name, column] of this.columns) {
      renamed.set(name === from ? to : name, name === from ? { ...column, name: to } : column);
    }
    this.columns = renamed;
    for (const record of this.records) {
      const cell = record.get(from);
      if (cell !== undefined) {
        record.delete(from);
        record.set(to, cell);
      }
    }
  }

  insert(cells: readonly Cell[]): void {
    const columns = [...this.columns.values()];
    if (cells.length !== columns.length) throw new SchemaError(this.name, `${columns.length} values expected`);
    const record = new Map<string, Cell>();
    columns.forEach((column, index) => {
      this.checkType(column, cells[index]);
      record.set(column.name, cells[index]);
    });
    this.records.push(record);
  }

  // Sets one column of every row from the row's present values; gives the number of rows changed.
  update(name: string, compute: (row: Row) => Cell): number {
    const column = this.need(name);
    let changed = 0;
    // Every new value is computed and checked before any row is touched.
    const cells = this.records.map((record) => {
      const cell = compute(record);
      this.checkType(column, cell);
      return cell;
    });
    this.records.forEach((record, index) => {
      changed += record.get(name) !== cells[index] ? 1 : 0;
      record.set(name, cells[index]);
    });
    return changed;
  }

  remove(matches: (row: Row) => boolean): number {
    const before = this.records.length;
    this.records = this.records.filter((record) => !matches(record));
    return before - this.records.length;
  }

  rows(): readonly Row[] {
    return this.records;
  }

  describe(): string {
    const columns = [...this.columns.values()].map((column) => `${column.name}:${column.type}`);
    return `${this.name}(${columns.join(", ")}) ${this.records.length} rows`;
  }

  rowTexts(): string[] {
    const names = [...this.columns.keys()];
    const text = (cell: Cell | undefined): string => (cell === undefined ? "?" : String(cell));
    return this.records.map((record) => names.map((name) => text(record.get(name))).join(" | "));
  }
}

// An in-memory database. Statements are asynchronous, as a driver's are; reads are immediate.
export class Database {
  private tables = new Map<string, Table>();
  private readonly saved: Map<string, Table>[] = [];

  private table(name: string): Table {
    const table = this.tables.get(name);
    if (table === undefined) throw new SchemaError(name, "no such table");
    return table;
  }

  find(name: string): TableView | undefined {
    return this.tables.get(name);
  }

  list(): TableView[] {
    return [...this.tables.values()];
  }

  async createTable(name: string, columns: readonly Column[]): Promise<void> {
    if (this.tables.has(name)) throw new SchemaError(name, "table already exists");
    const table = new Table(name);
    for (const column of columns) {
      table.addColumn(column);
    }
    this.tables.set(name, table);
  }

  async dropTable(name: string): Promise<void> {
    this.table(name);
    this.tables.delete(name);
  }

  async addColumn(table: string, column: Column): Promise<void> {
    this.table(table).addColumn(column);
  }

  async dropColumn(table: string, column: string): Promise<void> {
    this.table(table).dropColumn(column);
  }

  async renameColumn(table: string, from: string, to: string): Promise<void> {
    this.table(table).renameColumn(from, to);
  }

  async insert(table: string, cells: readonly Cell[]): Promise<void> {
    this.table(table).insert(cells);
  }

  async update(table: string, column: string, compute: (row: Row) => Cell): Promise<number> {
    return this.table(table).update(column, compute);
  }

  async remove(table: string, matches: (row: Row) => boolean): Promise<number> {
    return this.table(table).remove(matches);
  }

  // Opens a transaction: a deep copy of every table is kept until `end`.
  begin(): void {
    const copy = new Map<string, Table>();
    for (const [name, table] of this.tables) {
      copy.set(name, table.clone());
    }
    this.saved.push(copy);
  }

  // Ends the innermost transaction, keeping its changes or putting the tables back.
  end(keep: boolean): void {
    const saved = this.saved.at(-1);
    if (saved === undefined) throw new SchemaError("database", "no transaction is open");
    this.saved.pop();
    if (!keep) {
      this.tables = saved;
    }
  }
}
