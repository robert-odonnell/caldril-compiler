export class SparseMatrix {
  readonly height: number;
  readonly width: number;
  private cells = new Map<number, number>();

  constructor(height: number, width: number) {
    this.height = height;
    this.width = width;
  }

  private key(row: number, col: number): number {
    if (row < 0 || row >= this.height || col < 0 || col >= this.width) {
      throw new Error(`outside matrix: ${row},${col}`);
    }
    return row * this.width + col;
  }

  get(row: number, col: number): number {
    return this.cells.get(this.key(row, col)) ?? 0;
  }

  set(row: number, col: number, value: number): void {
    const key = this.key(row, col);
    if (value === 0) {
      this.cells.delete(key);
    } else {
      this.cells.set(key, value);
    }
  }

  get nonzero(): number {
    return this.cells.size;
  }

  transpose(): SparseMatrix {
    const result = new SparseMatrix(this.width, this.height);
    for (const [key, value] of this.cells) {
      result.set(key % this.width, Math.floor(key / this.width), value);
    }
    return result;
  }

  apply(vector: readonly number[]): number[] {
    if (vector.length !== this.width) throw new Error("vector width mismatch");
    const result = Array.from({ length: this.height }, () => 0);
    for (const [key, value] of this.cells) {
      result[Math.floor(key / this.width)] += vector[key % this.width] * value;
    }
    return result;
  }
}
