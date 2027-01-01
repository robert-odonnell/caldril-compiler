export type Rule = { born: number[]; survives: number[] };

export const CONWAY: Rule = { born: [3], survives: [2, 3] };
export const HIGHLIFE: Rule = { born: [3, 6], survives: [2, 3] };

export class World {
  private cells: boolean[][];
  generation = 0;

  readonly width: number;
  readonly height: number;
  private readonly rule: Rule;
  private readonly wrap: boolean;

  constructor(width: number, height: number, rule: Rule = CONWAY, wrap = true) {
    this.width = width;
    this.height = height;
    this.rule = rule;
    this.wrap = wrap;

    this.cells = World.emptyGrid(width, height);
  }

  private static emptyGrid(width: number, height: number): boolean[][] {
    const grid: boolean[][] = [];
    for (let y = 0; y < height; y++) {
      const row: boolean[] = [];
      for (let x = 0; x < width; x++) {
        row.push(false);
      }
      grid.push(row);
    }
    return grid;
  }

  static parse(
    pattern: string,
    width: number,
    height: number,
    rule: Rule = CONWAY,
    wrap = true,
  ): World {
    const world = new World(width, height, rule, wrap);
    const lines = pattern.trim().split("\n");
    lines.forEach((line, y) => {
      for (let x = 0; x < line.length; x++) {
        if (line[x] === "#") {
          world.set(x, y, true);
        }
      }
    });
    return world;
  }

  set(x: number, y: number, alive: boolean): void {
    this.cells[y][x] = alive;
  }

  isAlive(x: number, y: number): boolean {
    if (this.wrap) {
      return this.cells[(y + this.height) % this.height][
        (x + this.width) % this.width
      ];
    }
    if (x < 0 || y < 0 || x >= this.width || y >= this.height) {
      return false;
    }
    return this.cells[y][x];
  }

  neighbours(x: number, y: number): number {
    let count = 0;
    for (let dy = -1; dy <= 1; dy++) {
      for (let dx = -1; dx <= 1; dx++) {
        if ((dx !== 0 || dy !== 0) && this.isAlive(x + dx, y + dy)) {
          count++;
        }
      }
    }
    return count;
  }

  step(): void {
    const next = World.emptyGrid(this.width, this.height);
    for (let y = 0; y < this.height; y++) {
      for (let x = 0; x < this.width; x++) {
        const n = this.neighbours(x, y);
        next[y][x] = this.cells[y][x]
          ? this.rule.survives.includes(n)
          : this.rule.born.includes(n);
      }
    }
    this.cells = next;
    this.generation++;
  }

  population(): number {
    return this.cells.reduce(
      (total, row) => total + row.filter((cell) => cell).length,
      0,
    );
  }

  render(): string {
    return this.cells
      .map((row) => row.map((cell) => (cell ? "#" : ".")).join(""))
      .join("\n");
  }

  fingerprint(): string {
    return this.cells
      .map((row) => row.map((cell) => (cell ? "1" : "0")).join(""))
      .join("/");
  }
}
