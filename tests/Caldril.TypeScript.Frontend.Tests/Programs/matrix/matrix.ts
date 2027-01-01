export class DimensionError extends Error {}

export class Matrix {
  private readonly data: number[];

  constructor(
    readonly rows: number,
    readonly cols: number,
    values?: number[],
  ) {
    if (values !== undefined && values.length !== rows * cols) {
      throw new DimensionError(`expected ${rows * cols} values, got ${values.length}`);
    }
    this.data = values === undefined ? new Array<number>(rows * cols).fill(0) : values.slice();
  }

  static fromRows(rows: number[][]): Matrix {
    const cols = rows.length === 0 ? 0 : rows[0].length;
    const values: number[] = [];
    for (const row of rows) {
      if (row.length !== cols) {
        throw new DimensionError("rows have different lengths");
      }
      values.push(...row);
    }
    return new Matrix(rows.length, cols, values);
  }

  static identity(size: number): Matrix {
    const m = new Matrix(size, size);
    for (let i = 0; i < size; i++) {
      m.set(i, i, 1);
    }
    return m;
  }

  private index(row: number, col: number): number {
    if (!Number.isInteger(row) || !Number.isInteger(col) ||
        row < 0 || row >= this.rows || col < 0 || col >= this.cols) {
      throw new DimensionError("cell outside matrix");
    }
    return row * this.cols + col;
  }

  get(row: number, col: number): number {
    const value = this.data.at(this.index(row, col));
    if (value === undefined) throw new DimensionError("missing cell");
    return value;
  }

  set(row: number, col: number, value: number): void {
    this.data.splice(this.index(row, col), 1, value);
  }

  map(fn: (value: number, row: number, col: number) => number): Matrix {
    const out = new Matrix(this.rows, this.cols);
    for (let r = 0; r < this.rows; r++) {
      for (let c = 0; c < this.cols; c++) {
        out.set(r, c, fn(this.get(r, c), r, c));
      }
    }
    return out;
  }

  add(other: Matrix): Matrix {
    this.requireSameShape(other);
    return this.map((value, r, c) => value + other.get(r, c));
  }

  scale(factor: number): Matrix {
    return this.map((value) => value * factor);
  }

  multiply(other: Matrix): Matrix {
    if (this.cols !== other.rows) {
      throw new DimensionError(`cannot multiply ${this.shape()} by ${other.shape()}`);
    }
    const out = new Matrix(this.rows, other.cols);
    for (let r = 0; r < this.rows; r++) {
      for (let c = 0; c < other.cols; c++) {
        let sum = 0;
        for (let k = 0; k < this.cols; k++) {
          sum += this.get(r, k) * other.get(k, c);
        }
        out.set(r, c, sum);
      }
    }
    return out;
  }

  transpose(): Matrix {
    const out = new Matrix(this.cols, this.rows);
    for (let r = 0; r < this.rows; r++) {
      for (let c = 0; c < this.cols; c++) {
        out.set(c, r, this.get(r, c));
      }
    }
    return out;
  }

  determinant(): number {
    this.requireSquare();
    const { lower, upper, swaps } = this.decompose();
    let det = swaps % 2 === 0 ? 1 : -1;
    for (let i = 0; i < this.rows; i++) {
      det *= lower.get(i, i) * upper.get(i, i);
    }
    return det;
  }

  inverse(): Matrix {
    this.requireSquare();
    const n = this.rows;
    const work = new Matrix(n, 2 * n);
    for (let r = 0; r < n; r++) {
      for (let c = 0; c < n; c++) {
        work.set(r, c, this.get(r, c));
      }
      work.set(r, n + r, 1);
    }
    for (let col = 0; col < n; col++) {
      let pivot = col;
      for (let r = col + 1; r < n; r++) {
        if (Math.abs(work.get(r, col)) > Math.abs(work.get(pivot, col))) {
          pivot = r;
        }
      }
      if (Math.abs(work.get(pivot, col)) < 1e-12) {
        throw new Error("matrix is singular");
      }
      work.swapRows(col, pivot);
      const divisor = work.get(col, col);
      for (let c = 0; c < 2 * n; c++) {
        work.set(col, c, work.get(col, c) / divisor);
      }
      for (let r = 0; r < n; r++) {
        if (r !== col) {
          const factor = work.get(r, col);
          for (let c = 0; c < 2 * n; c++) {
            work.set(r, c, work.get(r, c) - factor * work.get(col, c));
          }
        }
      }
    }
    const out = new Matrix(n, n);
    for (let r = 0; r < n; r++) {
      for (let c = 0; c < n; c++) {
        out.set(r, c, work.get(r, n + c));
      }
    }
    return out;
  }

  solve(rhs: number[]): number[] {
    const column = new Matrix(rhs.length, 1, rhs);
    const solution = this.inverse().multiply(column);
    return solution.data.slice();
  }

  equals(other: Matrix, tolerance = 1e-9): boolean {
    if (this.rows !== other.rows || this.cols !== other.cols) {
      return false;
    }
    return this.data.every((value, i) => {
      const right = other.data.at(i);
      return right !== undefined && Math.abs(value - right) <= tolerance;
    });
  }

  shape(): string {
    return `${this.rows}x${this.cols}`;
  }

  toString(places = 3): string {
    const factor = Math.pow(10, places);
    const cells = this.data.map((value) => {
      const rounded = Math.round(value * factor) / factor;
      return String(rounded === 0 ? 0 : rounded);
    });
    const width = Math.max(...cells.map((cell) => cell.length));
    const lines: string[] = [];
    for (let r = 0; r < this.rows; r++) {
      const row = cells.slice(r * this.cols, (r + 1) * this.cols).map((cell) => cell.padStart(width));
      lines.push(`[ ${row.join("  ")} ]`);
    }
    return lines.join("\n");
  }

  private swapRows(a: number, b: number): void {
    if (a === b) {
      return;
    }
    for (let c = 0; c < this.cols; c++) {
      const tmp = this.get(a, c);
      this.set(a, c, this.get(b, c));
      this.set(b, c, tmp);
    }
  }

  private decompose(): { lower: Matrix; upper: Matrix; swaps: number } {
    const n = this.rows;
    const upper = this.map((value) => value);
    const lower = Matrix.identity(n);
    let swaps = 0;
    for (let col = 0; col < n; col++) {
      let pivot = col;
      for (let r = col + 1; r < n; r++) {
        if (Math.abs(upper.get(r, col)) > Math.abs(upper.get(pivot, col))) {
          pivot = r;
        }
      }
      if (upper.get(pivot, col) === 0) {
        return { lower, upper, swaps };
      }
      if (pivot !== col) {
        upper.swapRows(col, pivot);
        for (let c = 0; c < col; c++) {
          const tmp = lower.get(col, c);
          lower.set(col, c, lower.get(pivot, c));
          lower.set(pivot, c, tmp);
        }
        swaps++;
      }
      for (let r = col + 1; r < n; r++) {
        const factor = upper.get(r, col) / upper.get(col, col);
        lower.set(r, col, factor);
        for (let c = col; c < n; c++) {
          upper.set(r, c, upper.get(r, c) - factor * upper.get(col, c));
        }
      }
    }
    return { lower, upper, swaps };
  }

  private requireSquare(): void {
    if (this.rows !== this.cols) {
      throw new DimensionError(`matrix ${this.shape()} is not square`);
    }
  }

  private requireSameShape(other: Matrix): void {
    if (this.rows !== other.rows || this.cols !== other.cols) {
      throw new DimensionError(`shapes ${this.shape()} and ${other.shape()} differ`);
    }
  }
}
