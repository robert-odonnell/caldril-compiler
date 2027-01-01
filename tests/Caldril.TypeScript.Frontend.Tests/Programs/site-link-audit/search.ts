import type { Graph } from "./graph.ts";

export function breadthFirst(graph: Graph, start: string): string[] {
  const visited = new Set<string>([start]);
  const order: string[] = [];
  const queue: string[] = [start];
  while (queue.length > 0) {
    const node = queue.shift()!;
    order.push(node);
    for (const edge of graph.neighbours(node)) {
      if (!visited.has(edge.to)) {
        visited.add(edge.to);
        queue.push(edge.to);
      }
    }
  }
  return order;
}

export function depthFirst(graph: Graph, start: string): string[] {
  const visited = new Set<string>();
  const order: string[] = [];
  const visit = (node: string): void => {
    visited.add(node);
    order.push(node);
    for (const edge of graph.neighbours(node)) {
      if (!visited.has(edge.to)) {
        visit(edge.to);
      }
    }
  };
  visit(start);
  return order;
}
