import { Executor, ticksOf } from "./executor.ts";
import type { RunReport, TaskResult, TaskStatus, WaveReport } from "./executor.ts";
import { GraphError, TaskGraph } from "./graph.ts";
import type { Action, TaskSpec } from "./graph.ts";
import { buildTasks, flaky, sourceTree } from "./project.ts";

function describe(result: TaskResult): string {
  switch (result.status) {
    case "ran":
      return `${result.task} ran ${result.ticks}t${result.attempts > 1 ? ` in ${result.attempts} attempts` : ""}`;
    case "cached":
      return `${result.task} cached`;
    case "failed":
      return `${result.task} FAILED ${result.ticks}t in ${result.attempts} attempts`;
    case "skipped":
      return `${result.task} skipped (needs ${result.blockedBy})`;
    default: {
      const unreachable: never = result;
      return unreachable;
    }
  }
}

function printWave(wave: WaveReport): void {
  const tasks = wave.results.map(describe).join(" | ");
  console.log(`  wave ${wave.index} at ${String(wave.start).padStart(2)} +${String(wave.duration).padEnd(2)} ${tasks}`);
  for (const result of wave.results) {
    if (result.status === "failed") {
      console.log(`    ${result.task}: ${result.error}`);
    }
  }
}

const quiet = (): void => {};

function summarize(report: RunReport): void {
  const statuses: TaskStatus[] = ["ran", "cached", "failed", "skipped"];
  const tally = statuses.map((status) => `${status} ${report.withStatus(status).length}`).join(", ");
  console.log(`  ${tally}; ${report.elapsed} ticks in ${report.waves.length} waves for ${report.work} ticks of work`);
  if (report.criticalPath.length > 0) {
    const chain = report.criticalPath.map((task) => {
      const result = report.result(task);
      return `${task}(${result === undefined ? 0 : ticksOf(result)})`;
    });
    console.log(`  critical path ${chain.join(" > ")} = ${report.criticalTicks} ticks`);
  }
}

function attempt(label: string, specs: readonly TaskSpec[]): void {
  try {
    const graph = new TaskGraph(specs);
    console.log(`${label}: accepted, waves ${graph.waves().map((wave) => wave.join(" ")).join(" / ")}`);
  } catch (error) {
    if (!(error instanceof GraphError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}

const say = (text: string): Action => async () => text;
const step = (name: string, deps: string[], action: Action): TaskSpec => ({ name, deps, inputs: [], cost: 2, action });

console.log("-- graphs are validated before anything runs");
attempt("a diamond", [step("d", ["b", "c"], say("d")), step("b", ["a"], say("b")), step("c", ["a"], say("c")), step("a", [], say("a"))]);
attempt("a missing task", [step("pack", ["compile", "sign"], say("x")), step("compile", [], say("y"))]);
attempt("a cycle", [step("a", ["b"], say("a")), step("b", ["c"], say("b")), step("c", ["d"], say("c")), step("d", ["b"], say("d"))]);
attempt("a task twice", [step("a", [], say("1")), step("a", [], say("2"))]);

const graph = new TaskGraph(buildTasks());
const builder = new Executor(graph);
const tree = sourceTree();

console.log("-- a cold build: every task runs, the flaky test on its second attempt");
const cold = await builder.run(tree, printWave);
summarize(cold);
const artifact = cold.result("package");
console.log(`  ${artifact !== undefined && artifact.status === "ran" ? artifact.output : "no package"}`);
console.log(`  hashes: ${graph.names.map((name) => `${name} ${cold.hashes.get(name) ?? "?"}`).slice(0, 4).join(", ")}`);

console.log("-- the same tree again");
const warm = await builder.run(tree, quiet);
summarize(warm);

// Rebuilds after one file changed and compares what ran with the tasks downstream of the file.
async function rebuild(file: string, content: string): Promise<RunReport> {
  tree.set(file, content);
  const report = await builder.run(tree, quiet);
  const ran = report.withStatus("ran");
  const expected = graph.affectedBy(file);
  console.log(`  ran ${ran.join(" ")}`);
  console.log(`  exactly the tasks downstream of ${file}: ${ran.join(" ") === expected.join(" ")}`);
  summarize(report);
  return report;
}

console.log("-- util.src gains a function");
const utilBefore = tree.get("util.src") ?? "";
await rebuild("util.src", `${utilBefore}\nfn trim`);
console.log("-- docs.md gains a line");
await rebuild("docs.md", `${tree.get("docs.md") ?? ""}\nSee trim.`);

console.log("-- util.src is put back: its old hashes are still in the cache");
tree.set("util.src", utilBefore);
const reverted = await builder.run(tree, quiet);
console.log(`  ran ${reverted.withStatus("ran").join(" ")}; cached ${reverted.withStatus("cached").join(" ")}`);
summarize(reverted);
const sameHash = (task: string): boolean => reverted.hashes.get(task) === cold.hashes.get(task);
console.log(`  same hash as in the cold build: compile-util ${sameHash("compile-util")}, link ${sameHash("link")}, package ${sameHash("package")}`);

console.log("-- app.src loses report(): the test fails, package is skipped, link still finishes");
const appBefore = tree.get("app.src") ?? "";
tree.set("app.src", appBefore.replace("\nfn report", ""));
const broken = await builder.run(tree, printWave);
summarize(broken);
tree.set("app.src", appBefore);
const repaired = await builder.run(tree, quiet);
const restored = `ran ${repaired.withStatus("ran").length}, cached ${repaired.withStatus("cached").length}`;
console.log(`  app.src restored: ${restored}; the cache holds ${builder.cacheSize} outputs`);

console.log("-- a download that times out three times, with three attempts allowed and then four");
const mirror = new TaskGraph([
  { name: "fetch", deps: [], inputs: [], cost: 4, action: flaky(3, say("archive")) },
  { name: "unpack", deps: ["fetch"], inputs: [], cost: 2, action: async (context) => `${context.output("fetch")} unpacked` },
  { name: "index", deps: ["unpack"], inputs: [], cost: 1, action: async (context) => `index of ${context.output("unpack")}` },
  { name: "clean", deps: [], inputs: [], cost: 1, action: say("cleaned") },
]);
const downloader = new Executor(mirror);
summarize(await downloader.run(new Map<string, string>(), printWave));
downloader.maxAttempts = 4;
summarize(await downloader.run(new Map<string, string>(), printWave));

console.log("-- a workspace without one of the inputs");
tree.delete("tests.spec");
try {
  await builder.run(tree, printWave);
} catch (error) {
  if (!(error instanceof GraphError)) {
    throw error;
  }
  console.log(`${error.name}: ${error.message}`);
}
