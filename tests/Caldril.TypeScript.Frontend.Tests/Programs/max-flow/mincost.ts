// Minimum-cost flow by successive shortest paths: each round sends flow along a cheapest
// residual path, found by a queue-based Bellman-Ford because reverse arcs have negative costs.
import type { FlowNetwork } from "./network.ts";

export interface CostFlow {
  readonly flow: number;
  readonly cost: number;
  readonly rounds: number;
}

// Cheapest distances from `s` over arcs with residual capacity, and the arc entering each node.
function cheapestPaths<N>(network: FlowNetwork<N>, s: number): [number[], number[]] {
  const distance: number[] = [];
  const entering: number[] = [];
  const queued: boolean[] = [];
  for (let i = 0; i < network.nodeCount; i++) {
    distance.push(Infinity);
    entering.push(-1);
    queued.push(false);
  }
  distance[s] = 0;
  const queue = [s];
  for (let head = 0; head < queue.length; head++) {
    const u = queue[head];
    queued[u] = false;
    for (const id of network.arcsFrom(u)) {
      const arc = network.arc(id);
      if (arc.residual > 0 && distance[u] + arc.cost < distance[arc.to]) {
        distance[arc.to] = distance[u] + arc.cost;
        entering[arc.to] = id;
        if (!queued[arc.to]) {
          queued[arc.to] = true;
          queue.push(arc.to);
        }
      }
    }
  }
  return [distance, entering];
}

// Sends as much flow as the network carries, up to `wanted`, at the least total cost.
export function minCostFlow<N>(network: FlowNetwork<N>, source: N, sink: N, wanted: number = Infinity): CostFlow {
  const s = network.node(source);
  const t = network.node(sink);
  let flow = 0;
  let cost = 0;
  let rounds = 0;
  while (flow < wanted) {
    const [distance, entering] = cheapestPaths(network, s);
    if (entering[t] < 0) {
      break;
    }
    let amount = wanted - flow;
    for (let v = t; v !== s; v = network.arc(entering[v]).from) {
      amount = Math.min(amount, network.arc(entering[v]).residual);
    }
    for (let v = t; v !== s; v = network.arc(entering[v]).from) {
      network.push(entering[v], amount);
    }
    flow += amount;
    cost += amount * distance[t];
    rounds++;
  }
  return { flow, cost, rounds };
}
