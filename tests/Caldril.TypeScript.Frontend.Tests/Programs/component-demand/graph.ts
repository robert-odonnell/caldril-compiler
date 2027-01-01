export interface Edge {
  to: string;
  weight: number;
}

export class Graph {
  private readonly adjacency = new Map<string, Edge[]>();

  readonly directed: boolean;

  constructor(directed: boolean = false) {
    this.directed = directed;
  }

  addNode(name: string): void {
    if (!this.adjacency.has(name)) {
      this.adjacency.set(name, []);
    }
  }

  addEdge(from: string, to: string, weight = 1): void {
    this.addNode(from);
    this.addNode(to);
    this.adjacency.get(from)!.push({ to, weight });
    if (!this.directed) {
      this.adjacency.get(to)!.push({ to: from, weight });
    }
  }

  nodes(): string[] {
    return [...this.adjacency.keys()];
  }

  neighbours(name: string): Edge[] {
    return this.adjacency.get(name) ?? [];
  }

  edgeCount(): number {
    let total = 0;
    for (const edges of this.adjacency.values()) {
      total += edges.length;
    }
    return this.directed ? total : total / 2;
  }
}
