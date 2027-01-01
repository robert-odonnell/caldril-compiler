import { Grid } from "./grid.ts";
import { MinHeap } from "./heap.ts";
import { chebyshev, describePath, findPath, manhattan, zero } from "./search.ts";
import type { SearchOptions } from "./search.ts";

const FIELD = [
  "S....#........",
  ".##..#..###...",
  ".#...#....#...",
  ".#.###.##.#.#.",
  ".#.....#..#.#.",
  ".#####.#.##.#.",
  ".......#....#G",
];

const MARSH = [
  "S..::::....",
  ".#.:~~:.##.",
  ".#.:~~:..#.",
  ".#.::::#.#.",
  ".#.....#..G",
];

function run(title: string, rows: readonly string[], options: SearchOptions, draw: boolean): void {
  const grid = new Grid(rows);
  const result = findPath(grid, options);
  if (!result.found) {
    console.log(title + ": no route after expanding " + String(result.expanded) + " cells");
    return;
  }
  console.log(
    title +
      ": cost " +
      String(result.cost) +
      ", " +
      String(result.path.length - 1) +
      " steps, expanded " +
      String(result.expanded) +
      ", peak frontier " +
      String(result.peakFrontier),
  );
  console.log("  " + describePath(result.path));
  if (draw) {
    for (const line of grid.render(result.path, result.visited)) {
      console.log("  " + line);
    }
  }
}

console.log("-- field");
run("A* manhattan", FIELD, { heuristic: manhattan, diagonal: false }, true);
run("Dijkstra", FIELD, { heuristic: zero, diagonal: false }, false);
run("A* diagonal", FIELD, { heuristic: chebyshev, diagonal: true }, true);

console.log("-- marsh: mud costs 3, water 6");
run("A* manhattan", MARSH, { heuristic: manhattan, diagonal: false }, true);
run("Dijkstra", MARSH, { heuristic: zero, diagonal: false }, false);

console.log("-- special cases");
run("adjacent", ["SG"], { heuristic: manhattan, diagonal: false }, false);
run("walled in", ["S.#.", "..#.", "###G"], { heuristic: manhattan, diagonal: false }, false);
run("corner cut refused", ["S#", "#G"], { heuristic: chebyshev, diagonal: true }, false);
run("diagonal gap", ["S.", ".G"], { heuristic: chebyshev, diagonal: true }, false);
run("through water", ["S~G"], { heuristic: manhattan, diagonal: false }, false);

for (const rows of [[], ["S.."], ["S.", "G"], ["S?G"]]) {
  try {
    new Grid(rows);
    console.log("map accepted");
  } catch (error) {
    console.log("bad map: " + (error instanceof Error ? error.message : "unknown"));
  }
}

console.log("-- heap");
const heap = new MinHeap<{ name: string; rank: number }>((a, b) => a.rank - b.rank);
for (const [name, rank] of [["e", 5], ["a", 1], ["c", 3], ["a2", 1], ["d", 4], ["b", 2], ["c2", 3]] as const) {
  heap.push({ name, rank });
}
const drained: string[] = [];
while (heap.size > 0) {
  const item = heap.pop();
  if (item !== undefined) {
    drained.push(item.name);
  }
}
console.log(drained.join(" ") + " | empty pop: " + String(heap.pop() === undefined));
