export interface Point {
  readonly x: number;
  readonly y: number;
}

export type Terrain = "open" | "wall" | "mud" | "water";

const TERRAIN_OF = new Map<string, Terrain>([
  [".", "open"],
  ["S", "open"],
  ["G", "open"],
  ["#", "wall"],
  ["~", "water"],
  [":", "mud"],
]);

const STEP_COST: Record<Terrain, number> = { open: 1, mud: 3, water: 6, wall: 0 };

export class Grid {
  readonly width: number;
  readonly height: number;
  readonly start: Point;
  readonly goal: Point;
  private readonly cells: Terrain[];
  private readonly source: readonly string[];

  constructor(rows: readonly string[]) {
    if (rows.length === 0) {
      throw new Error("the map is empty");
    }
    this.source = rows;
    this.height = rows.length;
    this.width = rows[0].length;
    this.cells = [];
    let start: Point | undefined;
    let goal: Point | undefined;
    rows.forEach((row, y) => {
      if (row.length !== this.width) {
        throw new Error("row " + String(y + 1) + " has " + String(row.length) + " cells, expected " + String(this.width));
      }
      for (let x = 0; x < row.length; x++) {
        const ch = row[x];
        const terrain = TERRAIN_OF.get(ch);
        if (terrain === undefined) {
          throw new Error("unknown map character '" + ch + "' at " + String(x) + "," + String(y));
        }
        this.cells.push(terrain);
        if (ch === "S") {
          start = { x, y };
        } else if (ch === "G") {
          goal = { x, y };
        }
      }
    });
    if (start === undefined || goal === undefined) {
      throw new Error("the map needs both S and G");
    }
    this.start = start;
    this.goal = goal;
  }

  index(point: Point): number {
    return point.y * this.width + point.x;
  }

  point(index: number): Point {
    return { x: index % this.width, y: Math.floor(index / this.width) };
  }

  contains(point: Point): boolean {
    return point.x >= 0 && point.y >= 0 && point.x < this.width && point.y < this.height;
  }

  terrain(point: Point): Terrain {
    if (!this.contains(point)) throw new RangeError("point outside grid");
    const cell = this.cells.at(this.index(point));
    if (cell === undefined) throw new Error("missing cell");
    return cell;
  }

  passable(point: Point): boolean {
    return this.contains(point) && this.terrain(point) !== "wall";
  }

  // The cost of stepping onto `point`.
  cost(point: Point): number {
    return STEP_COST[this.terrain(point)];
  }

  neighbours(point: Point, diagonal: boolean): Point[] {
    const result: Point[] = [];
    const steps: readonly (readonly [number, number])[] = diagonal
      ? [[1, 0], [1, 1], [0, 1], [-1, 1], [-1, 0], [-1, -1], [0, -1], [1, -1]]
      : [[1, 0], [0, 1], [-1, 0], [0, -1]];
    for (const [dx, dy] of steps) {
      const next = { x: point.x + dx, y: point.y + dy };
      if (!this.passable(next)) {
        continue;
      }
      // A diagonal step may not cut a wall's corner.
      if (dx !== 0 && dy !== 0) {
        if (!this.passable({ x: point.x + dx, y: point.y }) || !this.passable({ x: point.x, y: point.y + dy })) {
          continue;
        }
      }
      result.push(next);
    }
    return result;
  }

  render(path: readonly Point[], visited: ReadonlySet<number>): string[] {
    const onPath = new Set(path.map((p) => this.index(p)));
    return this.source.map((row, y) => {
      let line = "";
      for (let x = 0; x < row.length; x++) {
        const ch = row[x];
        const i = y * this.width + x;
        if (ch === "S" || ch === "G") {
          line += ch;
        } else if (onPath.has(i)) {
          line += "*";
        } else if (visited.has(i) && ch === ".") {
          line += "+";
        } else {
          line += ch;
        }
      }
      return line;
    });
  }
}
