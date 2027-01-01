import { CycleError, DependencyGraph, MissingTargetError } from "./graph.ts";

function buildProject(): DependencyGraph {
  return new DependencyGraph()
    .add("app", 4, "ui", "api-client", "config")
    .add("ui", 9, "design-tokens", "i18n", "utils")
    .add("api-client", 5, "schema", "utils")
    .add("schema", 3, "codegen")
    .add("codegen", 6)
    .add("utils", 2)
    .add("design-tokens", 1)
    .add("i18n", 4, "utils")
    .add("config", 1)
    .add("e2e-tests", 12, "app", "test-kit")
    .add("test-kit", 3, "utils")
    .add("docs", 2, "schema", "ui");
}

const project = buildProject();
console.log("targets: " + String(project.size));
console.log("order: " + project.order().join(", "));

const schedule = project.schedule();
schedule.waves.forEach((wave, index) => {
  console.log("wave " + String(index + 1) + ": " + wave.join(", "));
});
console.log(
  "sequential cost " +
    String(schedule.totalCost) +
    ", parallel finish " +
    String(schedule.finishAt.get("e2e-tests") ?? 0),
);
console.log("critical path: " + schedule.criticalPath.join(" -> "));
console.log(
  "finish times: " +
    Array.from(schedule.finishAt.entries())
      .map(([name, at]) => name + "@" + String(at))
      .join(" "),
);

console.log("-- queries");
console.log("to build docs: " + project.closure("docs").join(", "));
console.log("to build config: " + project.closure("config").join(", "));
console.log("after changing utils: " + project.affectedBy("utils").join(", "));
console.log("after changing codegen: " + project.affectedBy("codegen").join(", "));
console.log("after changing docs: " + project.affectedBy("docs").join(", "));

console.log("-- the same graph added in reverse gives the same order");
const reversed = new DependencyGraph()
  .add("docs", 2, "schema", "ui")
  .add("test-kit", 3, "utils")
  .add("e2e-tests", 12, "app", "test-kit")
  .add("config", 1)
  .add("i18n", 4, "utils")
  .add("design-tokens", 1)
  .add("utils", 2)
  .add("codegen", 6)
  .add("schema", 3, "codegen")
  .add("api-client", 5, "schema", "utils")
  .add("ui", 9, "design-tokens", "i18n", "utils")
  .add("app", 4, "ui", "api-client", "config");
console.log(String(reversed.order().join(",") === project.order().join(",")));

console.log("-- failures");
function attempt(label: string, action: () => string): void {
  try {
    console.log(label + ": " + action());
  } catch (error) {
    if (error instanceof CycleError) {
      console.log(label + ": " + error.message + " (" + String(error.cycle.length - 1) + " targets)");
    } else if (error instanceof MissingTargetError) {
      console.log(label + ": " + error.message + " [" + error.target + "]");
    } else if (error instanceof Error) {
      console.log(label + ": " + error.message);
    } else {
      throw error;
    }
  }
}

attempt("cycle", () =>
  buildProject().add("plugin-host", 2, "plugins").add("plugins", 3, "plugin-sdk").add("plugin-sdk", 1, "plugin-host").order().join(", "),
);
attempt("self", () => new DependencyGraph().add("a", 1, "a").order().join(", "));
attempt("two-cycle below a chain", () =>
  new DependencyGraph().add("top", 1, "mid").add("mid", 1, "x").add("x", 1, "y").add("y", 1, "x").schedule().criticalPath.join(","),
);
attempt("missing", () => new DependencyGraph().add("site", 1, "theme").order().join(", "));
attempt("duplicate", () => new DependencyGraph().add("a", 1).add("a", 2).order().join(", "));
attempt("unknown query", () => buildProject().closure("mobile").join(", "));
attempt("empty", () => "[" + new DependencyGraph().order().join(", ") + "] waves " + String(new DependencyGraph().schedule().waves.length));
attempt("no cycle to find", () => "[" + buildProject().findCycle().join(",") + "]");

console.log("-- a diamond with unequal sides");
const diamond = new DependencyGraph()
  .add("d", 1, "b", "c")
  .add("b", 10, "a")
  .add("c", 2, "a")
  .add("a", 1);
const diamondSchedule = diamond.schedule();
console.log("order: " + diamond.order().join(", ") + "; critical path: " + diamondSchedule.criticalPath.join(" -> "));
console.log("finish: " + String(diamondSchedule.finishAt.get("d") ?? 0) + " of " + String(diamondSchedule.totalCost));
