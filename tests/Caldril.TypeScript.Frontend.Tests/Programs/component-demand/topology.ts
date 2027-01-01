import type { Graph } from "./graph.ts";

export class CycleError extends Error {
  readonly cycle: string[];

  constructor(cycle: string[]) {
    super(`cycle: ${cycle.join(" -> ")}`);
    this.cycle = cycle;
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
