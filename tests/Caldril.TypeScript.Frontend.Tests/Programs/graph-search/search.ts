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

export function components(graph: Graph): string[][] {
  const seen = new Set<string>();
  const result: string[][] = [];
  for (const node of graph.nodes()) {
    if (seen.has(node)) {
      continue;
    }
    const component = breadthFirst(graph, node);
    component.forEach((member) => seen.add(member));
    result.push(component.sort());
  }
  return result;
}

export class CycleError extends Error {
  constructor(readonly cycle: string[]) {
    super(`cycle: ${cycle.join(" -> ")}`);
  }
}

export function topologicalSort(graph: Graph): string[] {
  const state = new Map<string, "visiting" | "done">();
  const order: string[] = [];
  const stack: string[] = [];
  const visit = (node: string): void => {
    const current = state.get(node);
    if (current === "done") {
      return;
    }
    if (current === "visiting") {
      const start = stack.indexOf(node);
      throw new CycleError([...stack.slice(start), node]);
    }
    state.set(node, "visiting");
    stack.push(node);
    for (const edge of graph.neighbours(node)) {
      visit(edge.to);
    }
    stack.pop();
    state.set(node, "done");
    order.push(node);
  };
  for (const node of graph.nodes()) {
    visit(node);
  }
  return order.reverse();
}
