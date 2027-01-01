import { traceBasin, waterBodies } from "./inlets.ts";
import { DisjointSets } from "./groups.ts";

interface Island {
  area: number;
  shore: number;
  left: number;
  right: number;
  top: number;
  bottom: number;
  peaks: number;
}

class Terrain {
  readonly width: number;
  readonly height: number;
  private elevations: number[];
  constructor(rows: string[]) {
    this.width = rows[0].length;
    this.height = rows.length;
    this.elevations = [];
    for (const row of rows) {
      if (row.length !== this.width) throw new Error("ragged terrain");
      for (const cell of row) {
        if (cell < "0" || cell > "9") throw new Error("invalid elevation");
        this.elevations.push(Number(cell));
      }
    }
  }
  private neighbours(id: number): number[] {
    const x = id % this.width,
      y = Math.floor(id / this.width);
    const ids: number[] = [];
    if (x > 0) ids.push(id - 1);
    if (y > 0) ids.push(id - this.width);
    if (x + 1 < this.width) ids.push(id + 1);
    if (y + 1 < this.height) ids.push(id + this.width);
    return ids;
  }
  survey(water: number): Island[] {
    const groups = new DisjointSets(this.elevations.length);
    const dry = (id: number) => this.elevations[id] > water;
    for (let id = 0; id < this.elevations.length; id++) {
      if (!dry(id)) continue;
      for (const near of this.neighbours(id))
        if (near < id && dry(near)) groups.connect(id, near);
    }
    const islands: Island[] = [];
    for (const ids of groups.components()) {
      if (!dry(ids[0])) continue;
      let shore = 0,
        peaks = 0,
        left = this.width,
        right = 0,
        top = this.height,
        bottom = 0;
      const high = Math.max(...ids.map((i) => this.elevations[i]));
      for (const id of ids) {
        const x = id % this.width,
          y = Math.floor(id / this.width);
        left = Math.min(left, x);
        right = Math.max(right, x);
        top = Math.min(top, y);
        bottom = Math.max(bottom, y);
        shore += 4 - this.neighbours(id).filter(dry).length;
        if (this.elevations[id] === high) peaks++;
      }
      islands.push({
        area: ids.length,
        shore,
        left,
        right,
        top,
        bottom,
        peaks,
      });
    }
    return islands.sort((a, b) => b.area - a.area);
  }
}

function compareTides(terrain: Terrain, levels: number[]): void {
  let previous: number | undefined;
  for (const water of levels) {
    const islands = terrain.survey(water);
    const land = islands.reduce((n, i) => n + i.area, 0);
    console.log(`water ${water}: ${islands.length} islands, ${land} dry cells`);
    if (previous !== undefined)
      console.log(`submerged ${previous - land} cells`);
    for (const i of islands)
      console.log(
        `  ${i.area} cells, shore ${i.shore}, ${i.peaks} summits, box (${i.left},${i.top})-(${i.right},${i.bottom})`,
      );
    previous = land;
  }
}

compareTides(
  new Terrain([
    "003330001",
    "037730021",
    "033333331",
    "000103300",
    "255503800",
    "252003880",
    "222000300",
  ]),
  [0, 1, 2, 3, 6, 8],
);
compareTides(
  new Terrain(["44444", "41114", "41014", "41114", "44444"]),
  [0, 1, 4],
);

const crater = [
  "1115111",
  "1666661",
  "1612161",
  "1603061",
  "1622261",
  "1664661",
  "1114111",
];

traceBasin(crater, [0, 1, 2, 3, 4]);

function breach(
  rows: string[],
  x: number,
  y: number,
  height: number,
): string[] {
  if (y < 0 || y >= rows.length || x < 0 || x >= rows[y].length)
    throw new Error("unknown embankment");
  const after = [...rows];
  after[y] = rows[y].slice(0, x) + String(height) + rows[y].slice(x + 1);
  return after;
}

function drained(before: string[], after: string[], level: number): number {
  const volume = (rows: string[]): number =>
    waterBodies(rows, level)
      .filter((p) => p.outlets === 0)
      .reduce((sum, pool) => sum + pool.volume, 0);
  return volume(before) - volume(after);
}

const newCut = breach(breach(crater, 3, 5, 1), 3, 6, 1);

for (const level of [2, 3, 4])
  console.log(
    `breach at tide ${level}: ${drained(crater, newCut, level)} volume released`,
  );
