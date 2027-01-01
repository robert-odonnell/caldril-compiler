// A flow network over nodes named by labels of any type, kept as a residual graph, with
// Dinic's maximum flow and the minimum cut read from the final residual graph.

export type FlowErrorKind = "unknown-node" | "duplicate-node" | "negative-capacity" | "same-endpoints";

export class FlowError extends Error {
  readonly kind: FlowErrorKind;
  readonly subject: string;

  constructor(kind: FlowErrorKind, subject: string) {
    super(`${kind}: ${subject}`);
    this.name = "FlowError";
    this.kind = kind;
    this.subject = subject;
  }
}

// Arcs are stored in pairs: arc 2k is an edge as added, arc 2k+1 its reverse, which starts
// with no capacity and gains what the edge carries.
export interface Arc {
  readonly from: number;
  readonly to: number;
  readonly capacity: number;
  readonly cost: number;
  residual: number;
}

export interface EdgeFlow<N> {
  readonly from: N;
  readonly to: N;
  readonly flow: number;
  readonly capacity: number;
  readonly cost: number;
}

export interface Cut<N> {
  readonly sourceSide: N[];
  readonly edges: EdgeFlow<N>[];
  readonly capacity: number;
}

export interface Audit<N> {
  readonly unbalanced: N[]; // inner nodes whose inflow differs from their outflow
  readonly overfull: number; // edges carrying more than their capacity, or less than nothing
  readonly leavingSource: number;
  readonly enteringSink: number;
}

export class FlowNetwork<N> {
  private readonly indexOf = new Map<N, number>();
  private readonly labels: N[] = [];
  private readonly outgoing: number[][] = [];
  private readonly arcs: Arc[] = [];
  private readonly describe: (label: N) => string;
  phases = 0;
  augmentations = 0;

  constructor(describe: (label: N) => string) {
    this.describe = describe;
  }

  get nodeCount(): number {
    return this.labels.length;
  }

  get edgeCount(): number {
    return this.arcs.length / 2;
  }

  addNode(label: N): number {
    if (this.indexOf.has(label)) {
      throw new FlowError("duplicate-node", this.describe(label));
    }
    this.indexOf.set(label, this.labels.length);
    this.labels.push(label);
    this.outgoing.push([]);
    return this.labels.length - 1;
  }

  addNodes(labels: readonly N[]): void {
    for (const label of labels) {
      this.addNode(label);
    }
  }

  node(label: N): number {
    const index = this.indexOf.get(label);
    if (index === undefined) {
      throw new FlowError("unknown-node", this.describe(label));
    }
    return index;
  }

  addEdge(from: N, to: N, capacity: number, cost: number = 0): void {
    const tail = this.node(from);
    const head = this.node(to);
    const name = `${this.describe(from)}->${this.describe(to)}`;
    if (tail === head) {
      throw new FlowError("same-endpoints", name);
    }
    if (capacity < 0) {
      throw new FlowError("negative-capacity", `${name} with ${capacity}`);
    }
    this.outgoing[tail].push(this.arcs.length);
    this.arcs.push({ from: tail, to: head, capacity, cost, residual: capacity });
    this.outgoing[head].push(this.arcs.length);
    this.arcs.push({ from: head, to: tail, capacity: 0, cost: 0 - cost, residual: 0 });
  }

  // Residual-graph access for algorithms kept in other modules.
  arcsFrom(index: number): readonly number[] {
    return this.outgoing[index];
  }

  arc(id: number): Readonly<Arc> {
    return this.arcs[id];
  }

  push(id: number, amount: number): void {
    this.arcs[id].residual -= amount;
    this.arcs[id ^ 1].residual += amount;
  }

  // Dinic's algorithm: builds a level graph by breadth-first search, saturates it with
  // depth-first pushes, and repeats until the sink is cut off. Returns the flow it added,
  // so a second call after adding edges continues from the flow already there.
  maxFlow(source: N, sink: N): number {
    const s = this.node(source);
    const t = this.node(sink);
    if (s === t) {
      throw new FlowError("same-endpoints", `source and sink are both ${this.describe(source)}`);
    }
    let total = 0;
    for (let level = this.levels(s); level[t] >= 0; level = this.levels(s)) {
      this.phases++;
      const next = this.labels.map(() => 0);
      let pushed = this.augment(s, t, Infinity, level, next);
      while (pushed > 0) {
        total += pushed;
        this.augmentations++;
        pushed = this.augment(s, t, Infinity, level, next);
      }
    }
    return total;
  }

  // Distance from the source in residual arcs; -1 where the source no longer reaches.
  private levels(s: number): number[] {
    const level = this.labels.map(() => -1);
    level[s] = 0;
    const queue = [s];
    for (let head = 0; head < queue.length; head++) {
      const u = queue[head];
      for (const id of this.outgoing[u]) {
        const arc = this.arcs[id];
        if (arc.residual > 0 && level[arc.to] < 0) {
          level[arc.to] = level[u] + 1;
          queue.push(arc.to);
        }
      }
    }
    return level;
  }

  // Pushes up to `limit` along one path of the level graph. `next` remembers, per node,
  // the arcs already found useless in this phase.
  private augment(u: number, t: number, limit: number, level: readonly number[], next: number[]): number {
    if (u === t) {
      return limit;
    }
    const out = this.outgoing[u];
    while (next[u] < out.length) {
      const id = out[next[u]];
      const arc = this.arcs[id];
      if (arc.residual > 0 && level[arc.to] === level[u] + 1) {
        const pushed = this.augment(arc.to, t, Math.min(limit, arc.residual), level, next);
        if (pushed > 0) {
          this.push(id, pushed);
          return pushed;
        }
      }
      next[u]++;
    }
    return 0;
  }

  // The flow on every edge, in the order the edges were added.
  flows(): EdgeFlow<N>[] {
    const result: EdgeFlow<N>[] = [];
    for (let id = 0; id < this.arcs.length; id += 2) {
      const arc = this.arcs[id];
      const flow = arc.capacity - arc.residual;
      result.push({ from: this.labels[arc.from], to: this.labels[arc.to], flow, capacity: arc.capacity, cost: arc.cost });
    }
    return result;
  }

  // After maxFlow: the nodes the source still reaches, and the edges leaving that set.
  minCut(source: N): Cut<N> {
    const level = this.levels(this.node(source));
    const sourceSide = this.labels.filter((_, index) => level[index] >= 0);
    const edges = this.flows().filter((edge) => level[this.node(edge.from)] >= 0 && level[this.node(edge.to)] < 0);
    return { sourceSide, edges, capacity: edges.reduce((sum, edge) => sum + edge.capacity, 0) };
  }

  // Checks the flow itself: capacity limits on every edge and conservation at every inner node.
  audit(source: N, sink: N): Audit<N> {
    const net = this.labels.map(() => 0); // outflow minus inflow
    let overfull = 0;
    for (const edge of this.flows()) {
      net[this.node(edge.from)] += edge.flow;
      net[this.node(edge.to)] -= edge.flow;
      overfull += edge.flow < 0 || edge.flow > edge.capacity ? 1 : 0;
    }
    const s = this.node(source);
    const t = this.node(sink);
    const unbalanced = this.labels.filter((_, index) => index !== s && index !== t && net[index] !== 0);
    return { unbalanced, overfull, leavingSource: net[s], enteringSink: 0 - net[t] };
  }
}
