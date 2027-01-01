import type { Graph } from "./graph.ts";

export interface PathResult {
  distance: number;
  path: string[];
}

export function shortestHops(
  graph: Graph,
  from: string,
  to: string,
): string[] | null {
  const previous = new Map<string, string>();
  const visited = new Set<string>([from]);
  let frontier = [from];
  while (frontier.length > 0) {
    const next: string[] = [];
    for (const node of frontier) {
      if (node === to) {
        const path = [to];
        let step = previous.get(to);
        while (step !== undefined) {
          path.unshift(step);
          step = previous.get(step);
        }
        return path;
      }
      for (const edge of graph.neighbours(node)) {
        if (!visited.has(edge.to)) {
          visited.add(edge.to);
          previous.set(edge.to, node);
          next.push(edge.to);
        }
      }
    }
    frontier = next;
  }
  return null;
}

export function dijkstra(
  graph: Graph,
  source: string,
): Map<string, PathResult> {
  const distance = new Map<string, number>();
  const previous = new Map<string, string>();
  const unvisited = new Set<string>(graph.nodes());
  for (const node of graph.nodes()) {
    distance.set(node, Infinity);
  }
  distance.set(source, 0);

  while (unvisited.size > 0) {
    let closest: string | null = null;
    let best = Infinity;
    for (const node of unvisited) {
      const d = distance.get(node)!;
      if (d < best) {
        best = d;
        closest = node;
      }
    }
    if (closest === null) {
      break;
    }
    unvisited.delete(closest);
    for (const edge of graph.neighbours(closest)) {
      const candidate = best + edge.weight;
      if (candidate < distance.get(edge.to)!) {
        distance.set(edge.to, candidate);
        previous.set(edge.to, closest);
      }
    }
  }

  const results = new Map<string, PathResult>();
  for (const [node, d] of distance) {
    if (d === Infinity) {
      continue;
    }
    const path: string[] = [];
    let step: string | undefined = node;
    while (step !== undefined) {
      path.push(step);
      step = previous.get(step);
    }
    results.set(node, { distance: d, path: path.reverse() });
  }
  return results;
}
