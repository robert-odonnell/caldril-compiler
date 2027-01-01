import type { Grid, Point } from "./grid.ts";
import { MinHeap } from "./heap.ts";

export type Heuristic = (from: Point, to: Point) => number;

export const manhattan: Heuristic = (a, b) => Math.abs(a.x - b.x) + Math.abs(a.y - b.y);
export const chebyshev: Heuristic = (a, b) => Math.max(Math.abs(a.x - b.x), Math.abs(a.y - b.y));
export const zero: Heuristic = () => 0;

export interface SearchOptions {
  readonly heuristic: Heuristic;
  readonly diagonal: boolean;
}

export interface SearchResult {
  readonly found: boolean;
  readonly path: readonly Point[];
  readonly cost: number;
  readonly expanded: number;
  readonly visited: ReadonlySet<number>;
  readonly peakFrontier: number;
}

interface Candidate {
  readonly index: number;
  readonly priority: number;
  readonly cost: number;
}

export function findPath(grid: Grid, options: SearchOptions): SearchResult {
  const frontier = new MinHeap<Candidate>((a, b) => a.priority - b.priority);
  const best = new Map<number, number>();
  const cameFrom = new Map<number, number>();
  const closed = new Set<number>();
  const startIndex = grid.index(grid.start);
  const goalIndex = grid.index(grid.goal);

  frontier.push({ index: startIndex, priority: options.heuristic(grid.start, grid.goal), cost: 0 });
  best.set(startIndex, 0);
  let expanded = 0;
  let peakFrontier = 1;

  while (frontier.size > 0) {
    const current = frontier.pop();
    if (current === undefined) {
      break;
    }
    if (closed.has(current.index)) {
      continue;
    }
    closed.add(current.index);
    expanded++;
    if (current.index === goalIndex) {
      const path: Point[] = [];
      let cursor: number | undefined = goalIndex;
      while (cursor !== undefined) {
        path.unshift(grid.point(cursor));
        cursor = cameFrom.get(cursor);
      }
      return { found: true, path, cost: current.cost, expanded, visited: closed, peakFrontier };
    }
    const here = grid.point(current.index);
    for (const next of grid.neighbours(here, options.diagonal)) {
      const nextIndex = grid.index(next);
      if (closed.has(nextIndex)) {
        continue;
      }
      const cost = current.cost + grid.cost(next);
      const known = best.get(nextIndex);
      if (known !== undefined && known <= cost) {
        continue;
      }
      best.set(nextIndex, cost);
      cameFrom.set(nextIndex, current.index);
      frontier.push({ index: nextIndex, priority: cost + options.heuristic(next, grid.goal), cost });
    }
    if (frontier.size > peakFrontier) {
      peakFrontier = frontier.size;
    }
  }
  return { found: false, path: [], cost: 0, expanded, visited: closed, peakFrontier };
}

export function describePath(path: readonly Point[]): string {
  if (path.length < 2) {
    return "(no moves)";
  }
  const names = new Map<string, string>([
    ["1,0", "E"],
    ["-1,0", "W"],
    ["0,1", "S"],
    ["0,-1", "N"],
    ["1,1", "SE"],
    ["1,-1", "NE"],
    ["-1,1", "SW"],
    ["-1,-1", "NW"],
  ]);
  const runs: string[] = [];
  let direction = "";
  let length = 0;
  for (let i = 1; i < path.length; i++) {
    const previous = path.at(i - 1);
    if (previous === undefined) throw new Error("missing path step");
    const key = String(path[i].x - previous.x) + "," + String(path[i].y - previous.y);
    const name = names.get(key) ?? "?";
    if (name === direction) {
      length++;
    } else {
      if (length > 0) {
        runs.push(direction + String(length));
      }
      direction = name;
      length = 1;
    }
  }
  runs.push(direction + String(length));
  return runs.join(" ");
}
