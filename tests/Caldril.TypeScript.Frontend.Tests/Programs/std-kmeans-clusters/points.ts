import { List } from "./list.ts";

export class ClusterError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "ClusterError";
  }
}

export class EmptyInputError extends ClusterError {
  constructor() {
    super("there are no points to cluster");
    this.name = "EmptyInput";
  }
}

export class TooManyClustersError extends ClusterError {
  readonly k: number;
  readonly points: number;

  constructor(k: number, points: number) {
    super(`${k} clusters were asked of ${points} points`);
    this.name = "TooManyClusters";
    this.k = k;
    this.points = points;
  }
}

export class DimensionError extends ClusterError {
  readonly expected: number;
  readonly found: number;

  constructor(what: string, expected: number, found: number) {
    super(`${what} has ${found} coordinates where ${expected} are expected`);
    this.name = "DimensionError";
    this.expected = expected;
    this.found = found;
  }
}

export type Vector = readonly number[];

export function distance(a: Vector, b: Vector): number {
  return Math.hypot(...a.map((value, axis) => value - b[axis]));
}

export function range(count: number): number[] {
  const indices: number[] = [];
  for (let i = 0; i < count; i++) {
    indices.push(i);
  }
  return indices;
}

// Lexicographic order of two vectors of one dimension.
export function compareVectors(a: Vector, b: Vector): number {
  for (let axis = 0; axis < a.length; axis++) {
    if (a[axis] !== b[axis]) {
      return a[axis] - b[axis];
    }
  }
  return 0;
}

// Points of one dimension, numbered from 0. The coordinates sit in one flat list and
// the distance between every two points is worked out once.
export class PointSet {
  readonly dimension: number;
  readonly size: number;
  private readonly coordinates = new List<number>();
  private readonly gaps = new List<number>();

  constructor(rows: readonly Vector[]) {
    if (rows.length === 0) {
      throw new EmptyInputError();
    }
    this.dimension = rows[0].length;
    this.size = rows.length;
    rows.forEach((row, index) => {
      if (row.length !== this.dimension || row.length === 0) {
        throw new DimensionError(`point ${index + 1}`, this.dimension, row.length);
      }
      for (const value of row) {
        this.coordinates.add(value);
      }
    });
    for (let cell = 0; cell < this.size * this.size; cell++) {
      this.gaps.add(0);
    }
    for (let i = 0; i < this.size; i++) {
      for (let j = i + 1; j < this.size; j++) {
        const gap = distance(this.point(i), this.point(j));
        this.gaps.set(i * this.size + j, gap);
        this.gaps.set(j * this.size + i, gap);
      }
    }
  }

  point(index: number): number[] {
    return range(this.dimension).map((axis) => this.coordinates.get(index * this.dimension + axis));
  }

  between(i: number, j: number): number {
    return this.gaps.get(i * this.size + j);
  }

  // The mean of the given points.
  centroid(members: readonly number[]): number[] {
    const sums = range(this.dimension).map(() => 0);
    for (const member of members) {
      for (let axis = 0; axis < this.dimension; axis++) {
        sums[axis] += this.coordinates.get(member * this.dimension + axis);
      }
    }
    return sums.map((sum) => sum / members.length);
  }

  check(point: Vector, what: string): void {
    if (point.length !== this.dimension) {
      throw new DimensionError(what, this.dimension, point.length);
    }
  }
}
