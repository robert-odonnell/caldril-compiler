import { selectProjects } from "./closure.ts";
import type { Item } from "./closure.ts";
import { cheapestMatching, maximumMatching } from "./matching.ts";
import type { Matching } from "./matching.ts";
import { minCostFlow } from "./mincost.ts";
import { FlowError, FlowNetwork } from "./network.ts";
import type { EdgeFlow } from "./network.ts";

function listOr(items: readonly string[], none: string): string {
  return items.length === 0 ? none : items.join(", ");
}

// Solves a network and prints the flow, the minimum cut and the checks that tie them together.
function report<N>(title: string, network: FlowNetwork<N>, source: N, sink: N, show: (label: N) => string): number {
  const value = network.maxFlow(source, sink);
  const edge = (e: EdgeFlow<N>): string => `${show(e.from)}>${show(e.to)} ${e.flow}/${e.capacity}`;
  console.log(`${title}: ${network.nodeCount} nodes, ${network.edgeCount} edges, maximum flow ${value}`);
  console.log(`  ${network.phases} phases, ${network.augmentations} augmenting paths`);
  const flows = network.flows().map(edge);
  for (let start = 0; start < flows.length; start += 5) {
    console.log(`  ${flows.slice(start, start + 5).join("  ")}`);
  }
  const cut = network.minCut(source);
  console.log(`  source side {${cut.sourceSide.map(show).join(", ")}}`);
  console.log(`  cut ${cut.edges.map(edge).join("  ")}: capacity ${cut.capacity}, equals flow ${cut.capacity === value}`);
  const audit = network.audit(source, sink);
  console.log(
    `  audit: unbalanced ${listOr(audit.unbalanced.map(show), "none")}, overfull edges ${audit.overfull}, ` +
      `${audit.leavingSource} leaves the source, ${audit.enteringSink} enters the sink`,
  );
  return value;
}

// 1. A pipeline network with named stations.
const pipeline = new FlowNetwork<string>((label) => label);
pipeline.addNodes(["field", "pump-n", "pump-s", "hub", "valve", "depot-e", "depot-w", "port"]);
const PIPES: readonly (readonly [string, string, number])[] = [
  ["field", "pump-n", 16], ["field", "pump-s", 13], ["pump-n", "hub", 8], ["pump-n", "depot-e", 7],
  ["pump-s", "hub", 6], ["pump-s", "valve", 9], ["hub", "depot-e", 5], ["hub", "depot-w", 10],
  ["valve", "depot-w", 4], ["valve", "hub", 3], ["depot-e", "port", 15], ["depot-w", "port", 12],
];
for (const [from, to, capacity] of PIPES) {
  pipeline.addEdge(from, to, capacity);
}
const before = report("pipeline", pipeline, "field", "port", (label) => label);

// A second pipe beside a cut edge: the flow continues from where it stood.
pipeline.addEdge("hub", "depot-e", 4);
const added = pipeline.maxFlow("field", "port");
const widened = pipeline.minCut("field");
console.log(`  a second hub>depot-e pipe of 4 adds ${added}: flow ${before + added}, cut capacity ${widened.capacity}`);
console.log(`  new cut ${widened.edges.map((e) => `${e.from}>${e.to} ${e.capacity}`).join("  ")}`);

// 2. The same class over numbered vertices: the textbook network whose maximum flow is 23.
const textbook = new FlowNetwork<number>((n) => `v${n}`);
textbook.addNodes([0, 1, 2, 3, 4, 5]);
const TEXTBOOK: readonly (readonly [number, number, number])[] = [
  [0, 1, 16], [0, 2, 13], [1, 3, 12], [2, 1, 4], [2, 4, 14], [3, 2, 9], [3, 5, 20], [4, 3, 7], [4, 5, 4],
];
for (const [from, to, capacity] of TEXTBOOK) {
  textbook.addEdge(from, to, capacity);
}
report("textbook", textbook, 0, 5, (n) => `v${n}`);

// 3. Job assignment: who may do which job, and how many hours each pairing takes.
const WORKERS: readonly string[] = ["Ana", "Ben", "Cy", "Dee", "Eli"];
const JOBS: readonly string[] = ["weld", "paint", "wire", "test", "pack"];
const HOURS = new Map<string, number>([
  ["Ana/weld", 4], ["Ana/paint", 6], ["Ben/weld", 5], ["Ben/wire", 3], ["Cy/paint", 4], ["Cy/test", 7],
  ["Cy/pack", 5], ["Dee/wire", 6], ["Dee/test", 4], ["Eli/paint", 3], ["Eli/pack", 6], ["Eli/weld", 7],
]);
const hours = (worker: string, job: string): number | undefined => HOURS.get(`${worker}/${job}`);

function showMatching(title: string, matching: Matching<string, string>): void {
  const pairs = matching.pairs.map(([worker, job]) => `${worker}-${job}`).join(" ");
  const total = matching.pairs.reduce((sum, [worker, job]) => sum + (hours(worker, job) ?? 0), 0);
  console.log(`${title}: ${matching.pairs.length} matched: ${pairs}`);
  console.log(
    `  unmatched ${listOr(matching.unmatched, "nobody")}; vertex cover ${matching.cover}; ` +
      `${total} hours; flow cost ${matching.cost}`,
  );
}

showMatching("any assignment", maximumMatching(WORKERS, JOBS, (worker, job) => hours(worker, job) !== undefined));
showMatching("cheapest assignment", cheapestMatching(WORKERS, JOBS, hours));
showMatching("without Ben and Dee", cheapestMatching(["Ana", "Cy", "Eli"], JOBS, hours));
showMatching("paint shop only", maximumMatching(WORKERS, ["paint"], (worker, job) => hours(worker, job) !== undefined));
const teams = maximumMatching([1, 2, 3, 4, 5, 6], [10, 12, 15, 21], (member, slot) => slot % member === 0 && member > 1);
console.log(`divisor slots: ${teams.pairs.map(([m, slot]) => `${m}|${slot}`).join(" ")}; unmatched ${teams.unmatched.join(" ")}`);

// 4. Transport at least cost: factories to shops through priced routes.
function transport(wanted: number): string {
  const routes = new FlowNetwork<string>((label) => label);
  routes.addNodes(["src", "F1", "F2", "S1", "S2", "S3", "dst"]);
  routes.addEdge("src", "F1", 20);
  routes.addEdge("src", "F2", 30);
  const PRICES: readonly (readonly [string, string, number])[] = [
    ["F1", "S1", 2], ["F1", "S2", 4], ["F1", "S3", 5], ["F2", "S1", 3], ["F2", "S2", 1], ["F2", "S3", 7],
  ];
  for (const [factory, shop, price] of PRICES) {
    routes.addEdge(factory, shop, 50, price);
  }
  routes.addEdge("S1", "dst", 10);
  routes.addEdge("S2", "dst", 25);
  routes.addEdge("S3", "dst", 15);
  const result = minCostFlow(routes, "src", "dst", wanted);
  const used = routes.flows().filter((e) => e.cost > 0 && e.flow > 0).map((e) => `${e.from}>${e.to} ${e.flow}@${e.cost}`);
  const audit = routes.audit("src", "dst");
  return `${result.flow} units for ${result.cost} in ${result.rounds} rounds: ${used.join(", ")}; unbalanced ${audit.unbalanced.length}`;
}
console.log(`transport everything: ${transport(Infinity)}`);
console.log(`transport 30: ${transport(30)}`);

// 5. Project selection: revenue projects that require shared, costly groundwork.
function describeSelection(title: string, items: readonly Item[]): void {
  const selection = selectProjects(items);
  console.log(`${title}: choose ${listOr(selection.chosen, "nothing")}`);
  console.log(`  value ${selection.value} = gains ${selection.gains} - cut ${selection.cut}`);
}
const ITEMS: readonly Item[] = [
  { name: "app", value: 12, requires: ["api", "design"] },
  { name: "reports", value: 9, requires: ["api", "warehouse"] },
  { name: "export", value: 4, requires: ["warehouse"] },
  { name: "kiosk", value: 6, requires: ["hardware", "design"] },
  { name: "api", value: -7, requires: ["auth"] },
  { name: "auth", value: -2, requires: [] },
  { name: "design", value: -4, requires: [] },
  { name: "warehouse", value: -8, requires: [] },
  { name: "hardware", value: -9, requires: [] },
];
describeSelection("projects", ITEMS);
describeSelection("cheap hardware", ITEMS.map((item) => (item.name === "hardware" ? { ...item, value: -5 } : item)));
describeSelection("dear warehouse", ITEMS.map((item) => (item.name === "warehouse" ? { ...item, value: -14 } : item)));

// 6. Errors.
const ATTEMPTS: readonly (readonly [string, () => void])[] = [
  ["edge to a missing node", () => pipeline.addEdge("hub", "harbour", 5)],
  ["negative capacity", () => pipeline.addEdge("hub", "port", -3)],
  ["node added twice", () => textbook.addNodes([6, 4])],
  ["edge from a node to itself", () => textbook.addEdge(2, 2, 1)],
  ["flow to a missing sink", () => console.log(`flow ${textbook.maxFlow(0, 9)}`)],
  ["flow from the sink to itself", () => console.log(`flow ${pipeline.maxFlow("port", "port")}`)],
];
for (const [title, attempt] of ATTEMPTS) {
  try {
    attempt();
    console.log(`${title}: accepted`);
  } catch (error) {
    if (!(error instanceof FlowError)) {
      throw error;
    }
    console.log(`${title}: FlowError ${error.kind} (${error.subject})`);
  }
}
console.log(`pipeline still has ${pipeline.edgeCount} edges; textbook now has ${textbook.nodeCount} nodes`);
