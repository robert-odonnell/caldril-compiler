// A system of equations whose matrix has no usable pivot in one column.
export class SingularSystemError extends Error {
  readonly column: number;
  readonly size: number;

  constructor(column: number, size: number) {
    super(`singular system: no pivot in column ${column + 1} of ${size}`);
    this.name = "SingularSystemError";
    this.column = column;
    this.size = size;
  }
}

export type Matrix = readonly (readonly number[])[];

// Solves A x = b by Gaussian elimination with partial pivoting, on a copy of the system.
// A pivot below 1e-12 of the largest entry of A counts as zero.
export function solve(a: Matrix, b: readonly number[]): number[] {
  const n = b.length;
  if (a.length !== n || a.some((row) => row.length !== n)) {
    throw new RangeError(`a square system of ${n} equations is expected`);
  }
  const rows = a.map((row, index) => [...row, b[index]]);
  let largest = 0;
  for (const row of a) {
    for (const entry of row) {
      largest = Math.max(largest, Math.abs(entry));
    }
  }
  for (let column = 0; column < n; column++) {
    let pivot = column;
    for (let row = column + 1; row < n; row++) {
      if (Math.abs(rows[row][column]) > Math.abs(rows[pivot][column])) {
        pivot = row;
      }
    }
    if (Math.abs(rows[pivot][column]) <= largest * 1e-12) {
      throw new SingularSystemError(column, n);
    }
    const held = rows[column];
    rows[column] = rows[pivot];
    rows[pivot] = held;
    for (let row = column + 1; row < n; row++) {
      const factor = rows[row][column] / rows[column][column];
      for (let k = column; k <= n; k++) {
        rows[row][k] -= factor * rows[column][k];
      }
    }
  }
  const x: number[] = [];
  for (let i = 0; i < n; i++) {
    x.push(0);
  }
  for (let row = n - 1; row >= 0; row--) {
    let sum = rows[row][n];
    for (let k = row + 1; k < n; k++) {
      sum -= rows[row][k] * x[k];
    }
    x[row] = sum / rows[row][row];
  }
  return x;
}

export function multiply(a: Matrix, x: readonly number[]): number[] {
  return a.map((row) => row.reduce((sum, entry, index) => sum + entry * x[index], 0));
}
