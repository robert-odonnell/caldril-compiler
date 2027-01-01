import { Graph } from "./graph.ts";
import { dijkstra, shortestHops, type PathResult } from "./paths.ts";
import { LRUCache } from "./cache.ts";

type Crossing = readonly [string, string, number];

const crossings: Crossing[] = [
  ["Havn", "Øster", 8],
  ["Havn", "West", 5],
  ["West", "Øster", 2],
  ["Øster", "Reef", 3],
  ["Reef", "Bar", 9],
  ["West", "Bar", 11],
  ["Reef", "Sand", 4],
  ["Sand", "Bar", 2],
];

class Ferries {
  private cache = new LRUCache<string, Map<string, PathResult>>(2);
  private graph = new Graph();
  rebuild(closed: string[]): void {
    this.graph = new Graph();
    for (const [a, b, cost] of crossings) {
      this.graph.addNode(a);
      this.graph.addNode(b);
      if (!closed.includes(a) && !closed.includes(b))
        this.graph.addEdge(a, b, cost);
    }
    for (const key of this.cache.keys()) this.cache.delete(key);
  }
  directions(from: string, to: string): string {
    let routes = this.cache.get(from);
    if (routes === undefined) {
      routes = dijkstra(this.graph, from);
      this.cache.set(from, routes);
    }
    const fast = routes.get(to);
    if (fast === undefined) return `${from}/${to} suspended`;
    const direct = shortestHops(this.graph, from, to)!;
    return `${from}/${to}: ${fast.distance} min via ${fast.path.join("-")}, fewest legs ${direct.length - 1}`;
  }
  stats(): string {
    const { hits, misses, evictions } = this.cache.stats;
    return `cache ${hits} hits ${misses} misses ${evictions} evictions`;
  }
}

const service = new Ferries();

for (const closed of [[], ["Reef"], ["West", "Øster"]]) {
  service.rebuild(closed);
  console.log("closed: [" + closed.join(",") + "]");
  for (const [from, to] of [
    ["Havn", "Bar"],
    ["Havn", "Sand"],
    ["Reef", "Havn"],
    ["Bar", "Havn"],
    ["Havn", "Bar"],
  ])
    console.log(service.directions(from, to));
  console.log(service.stats());
}
