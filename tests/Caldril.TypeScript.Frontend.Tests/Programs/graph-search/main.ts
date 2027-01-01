import { Graph } from "./graph.ts";
import { breadthFirst, depthFirst, components, topologicalSort, CycleError } from "./search.ts";
import { dijkstra, shortestHops } from "./paths.ts";

const roads = new Graph();
const segments: { from: string; to: string; km: number }[] = [
  { from: "Amsterdam", to: "Utrecht", km: 45 },
  { from: "Amsterdam", to: "Haarlem", km: 20 },
  { from: "Haarlem", to: "Leiden", km: 33 },
  { from: "Leiden", to: "The Hague", km: 18 },
  { from: "The Hague", to: "Rotterdam", km: 27 },
  { from: "Utrecht", to: "Rotterdam", km: 61 },
  { from: "Utrecht", to: "Arnhem", km: 64 },
  { from: "Rotterdam", to: "Breda", km: 52 },
  { from: "Breda", to: "Eindhoven", km: 61 },
  { from: "Arnhem", to: "Eindhoven", km: 85 },
];
for (const s of segments) {
  roads.addEdge(s.from, s.to, s.km);
}
roads.addEdge("Groningen", "Assen", 28);

console.log(`${roads.nodes().length} cities, ${roads.edgeCount()} roads`);
console.log(`bfs from Amsterdam: ${breadthFirst(roads, "Amsterdam").join(", ")}`);
console.log(`dfs from Amsterdam: ${depthFirst(roads, "Amsterdam").join(", ")}`);
console.log(`components: ${components(roads).map((c) => "{" + c.join(", ") + "}").join(" ")}`);

const hops = shortestHops(roads, "Haarlem", "Eindhoven");
console.log(`fewest hops Haarlem to Eindhoven: ${hops === null ? "none" : hops.join(" > ")}`);
const unreachable = shortestHops(roads, "Haarlem", "Assen");
console.log(`Haarlem to Assen: ${unreachable === null ? "unreachable" : unreachable.join(" > ")}`);

const fromAmsterdam = dijkstra(roads, "Amsterdam");
const destinations = [...fromAmsterdam.keys()].sort();
for (const city of destinations) {
  const result = fromAmsterdam.get(city)!;
  console.log(`  ${city.padEnd(10)} ${String(result.distance).padStart(4)} km via ${result.path.join(" > ")}`);
}
console.log(`Assen reachable: ${fromAmsterdam.has("Assen")}`);

const build = new Graph(true);
const steps: [string, string][] = [
  ["fetch", "compile"],
  ["configure", "compile"],
  ["compile", "link"],
  ["link", "test"],
  ["compile", "docs"],
  ["test", "package"],
  ["docs", "package"],
];
for (const [before, after] of steps) {
  build.addEdge(before, after);
}
console.log(`build order: ${topologicalSort(build).join(" -> ")}`);

build.addEdge("package", "configure");
try {
  topologicalSort(build);
} catch (e) {
  if (e instanceof CycleError) {
    console.log(`refused, ${e.cycle.length - 1} steps in ${e.message}`);
  } else {
    throw e;
  }
}
