// Bipartite matching by reduction to flow: source -> left -> right -> sink, every capacity 1.
import { minCostFlow } from "./mincost.ts";
import { FlowNetwork } from "./network.ts";

export interface Matching<L, R> {
  readonly pairs: [L, R][];
  readonly unmatched: L[];
  readonly cover: number; // size of a minimum vertex cover, read from the minimum cut
  readonly cost: number;
}

// Nodes are numbered: 0 the source, 1 the sink, then the left side, then the right side.
function build<L, R>(left: readonly L[], right: readonly R[], cost: (l: L, r: R) => number | undefined): FlowNetwork<number> {
  const network = new FlowNetwork<number>((n) => `#${n}`);
  for (let n = 0; n < 2 + left.length + right.length; n++) {
    network.addNode(n);
  }
  for (let i = 0; i < left.length; i++) {
    network.addEdge(0, 2 + i, 1);
    for (let j = 0; j < right.length; j++) {
      const price = cost(left[i], right[j]);
      if (price !== undefined) {
        network.addEdge(2 + i, 2 + left.length + j, 1, price);
      }
    }
  }
  for (let j = 0; j < right.length; j++) {
    network.addEdge(2 + left.length + j, 1, 1);
  }
  return network;
}

function read<L, R>(network: FlowNetwork<number>, left: readonly L[], right: readonly R[]): Matching<L, R> {
  const pairs: [L, R][] = [];
  const taken = new Set<number>();
  let cost = 0;
  for (const edge of network.flows()) {
    if (edge.flow === 1 && edge.from >= 2 && edge.to >= 2) {
      pairs.push([left[edge.from - 2], right[edge.to - 2 - left.length]]);
      taken.add(edge.from - 2);
      cost += edge.cost;
    }
  }
  // Koenig's theorem: the left nodes cut off from the source and the right nodes it still
  // reaches cover every edge, and there are as many of them as matched pairs.
  const reached = new Set(network.minCut(0).sourceSide);
  let cover = 0;
  for (let i = 0; i < left.length; i++) {
    cover += reached.has(2 + i) ? 0 : 1;
  }
  for (let j = 0; j < right.length; j++) {
    cover += reached.has(2 + left.length + j) ? 1 : 0;
  }
  return { pairs, unmatched: left.filter((_, i) => !taken.has(i)), cover, cost };
}

// A largest set of pairs in which nobody appears twice.
export function maximumMatching<L, R>(left: readonly L[], right: readonly R[], allowed: (l: L, r: R) => boolean): Matching<L, R> {
  const network = build(left, right, (l, r) => (allowed(l, r) ? 0 : undefined));
  network.maxFlow(0, 1);
  return read(network, left, right);
}

// Among the largest matchings, one of least total cost. A pair without a cost is not allowed.
export function cheapestMatching<L, R>(left: readonly L[], right: readonly R[], cost: (l: L, r: R) => number | undefined): Matching<L, R> {
  const network = build(left, right, cost);
  minCostFlow(network, 0, 1);
  return read(network, left, right);
}
