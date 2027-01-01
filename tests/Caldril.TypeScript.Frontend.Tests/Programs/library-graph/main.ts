import { CycleError, DependencyGraph, MissingNodeError, type GraphEvent } from "./graph";

const build = DependencyGraph.of({
  app: ["ui", "api"],
  ui: ["theme", "util"],
  api: ["db", "util"],
  db: ["util"],
  docs: [],
});
console.log(build.sorted().join(" "), build.size);
console.log(build.layers().map((layer) => layer.join("+")).join(" "));
console.log([...build.dependents("util")].join(), build.has("theme"), ["db", "cache"].map(build.has).join());

const describe = (event: GraphEvent<string>): string => {
  switch (event.type) {
    case "added":
    case "removed":
      return `${event.type} ${event.node}`;
    default:
      return `${event.type} ${event.from} -> ${event.to}`;
  }
};
{
  using _watch = build.onChange((event) => console.log("*", describe(event)));
  build.add("cache", undefined).link("api", "cache", "util").link("cache", "util");
  build.link("util", "app");
  try {
    build.sorted();
  } catch (error) {
    if (error instanceof CycleError) console.log(error.name, error.message, error.path.length, error instanceof Error);
  }
  console.log(build.unlink("util", "app"), build.unlink("util", "app"));
  build.remove("ui");
}
build.remove("docs");
console.log(build.sorted().join(), build.sorted() === build.sorted());
try {
  build.link("api", "nowhere");
} catch (error) {
  console.log(error instanceof MissingNodeError && `${error.name}: ${error.message}`);
}

type Cell = { readonly formula: (get: (name: string) => number) => number };
const sheet = new DependencyGraph<Cell>()
  .add("total", { formula: (get) => get("net") + get("tax") })
  .add("tax", { formula: (get) => get("net") * get("rate") })
  .add("net", { formula: () => 200 })
  .add("rate", { formula: () => 0.25 })
  .link("total", "net", "tax")
  .link("tax", "net", "rate");
const evaluated = () => sheet.evaluate<number>((_, { formula }, values) => formula((name) => values.get(name) ?? NaN));
console.log([...evaluated()].map(([cell, value]) => `${cell}=${value}`).join(" "));
sheet.add("rate", { formula: () => 0.5 });
console.log(JSON.stringify(Object.fromEntries(evaluated())), sheet.data("net").formula(() => 0));

const steps = new DependencyGraph<string, number>();
for (const [id, name] of ["shop", "cook", "eat", "wash"].entries()) steps.add(id, name);
steps.link(1, 0).link(2, 1).link(3, 2, 1);
console.log(steps.sorted().map((id) => steps.data(id)).join(" > "), [...steps.dependents(0)].join());
steps.link(0, 3);
try {
  steps.evaluate(() => null);
} catch (error) {
  console.log((error as CycleError).path.join());
}
