import { Range } from "./range.ts";
import { CATALOG, Registry } from "./registry.ts";
import { chain, ResolutionError, resolve } from "./resolver.ts";
import type { Conflict } from "./resolver.ts";
import { SemverError, Version } from "./version.ts";

function list(versions: readonly Version[]): string {
  return versions.map((version) => version.toString()).join(" ");
}

function describeError(error: unknown): string {
  if (error instanceof SemverError) {
    return `${error.name}: ${error.message}`;
  }
  throw error;
}

console.log("-- versions");
const sample = Version.parse("1.2.3-beta.2+build.5");
const core = `major ${sample.major}, minor ${sample.minor}, patch ${sample.patch}`;
console.log(`${sample}: ${core}, pre-release [${sample.prerelease.join(", ")}], build [${sample.build.join(", ")}]`);
// The precedence example of the SemVer specification, shuffled and sorted back.
const shuffled = ["1.0.0-beta.11", "1.0.0", "1.0.0-alpha.beta", "1.0.0-rc.1", "1.0.0-alpha", "1.0.0-beta.2", "1.0.0-alpha.1", "1.0.0-beta"];
const ordered = shuffled.map((text) => Version.parse(text)).sort(Version.compare);
console.log(`precedence: ${ordered.slice(0, 4).map((v) => v.toString()).join(" < ")}`);
console.log(`          < ${ordered.slice(4).map((v) => v.toString()).join(" < ")}`);
const pairs: readonly [string, string][] = [["1.0.0+linux", "1.0.0+mac"], ["2.1.0", "2.1.0-rc.1"], ["1.9.0", "1.10.0"], ["1.0.0-2", "1.0.0-a"]];
console.log(pairs.map(([a, b]) => `${a} ? ${b} = ${Version.compare(Version.parse(a), Version.parse(b))}`).join("; "));
for (const text of ["1.2", "01.2.3", "1.2.3-", "1.2.3-rc.01", "1.2.3+", "1.2.3 beta", "v1.2.3"]) {
  try {
    console.log(`'${text}' parsed as ${Version.parse(text)}`);
  } catch (error) {
    console.log(`${`'${text}'`.padEnd(14)}${describeError(error)}`);
  }
}

console.log("-- ranges");
const published = ["2.0.0", "0.2.3", "1.2.9", "0.3.0", "1.0.0", "1.2.3", "2.0.0-rc.1", "0.2.9", "1.3.0", "2.4.0", "1.9.9"]
  .map((text) => Version.parse(text))
  .sort(Version.compare);
const ranges = ["^1.2.3", "^0.2.3", "~1.2", "1.x", ">1.2 <=1.9", "<1.0.0 || >=2", ">=2.0.0-rc.1", "=1.2.9 || 0.3", "*"];
for (const text of ranges) {
  const range = Range.parse(text);
  const matching = published.filter((version) => range.test(version));
  console.log(`${text.padEnd(14)}${range.toString().padEnd(24)}${String(matching.length).padStart(2)} match: ${list(matching)}`);
}
for (const text of [">=", "1.x.3", "^1.2.3 ||", "~1.2.3 | 2", ">*", "^1.2.3-"]) {
  try {
    console.log(`'${text}' parsed as ${Range.parse(text)}`);
  } catch (error) {
    console.log(`${`'${text}'`.padEnd(14)}${describeError(error)}`);
  }
}

function explain(conflict: Conflict): string[] {
  switch (conflict.kind) {
    case "unavailable": {
      const published = conflict.published.length === 0 ? "nothing" : list(conflict.published.map((p) => p.version));
      return [
        `no version of ${conflict.requirement.name} satisfies ${conflict.requirement.range.source} (published: ${published})`,
        `  wanted by   ${chain(conflict.requirement)}`,
      ];
    }
    case "incompatible":
      return [
        `${conflict.placement.chosen.id} does not satisfy ${conflict.requirement.range.source}`,
        `  wanted by   ${chain(conflict.requirement)}`,
        ...conflict.placement.requirements.map((earlier) => `  chosen for  ${chain(earlier)}`),
        `  another ${conflict.requirement.name} version would satisfy all of them: ${conflict.reconcilable ? "yes" : "no"}`,
      ];
    default: {
      const unreachable: never = conflict;
      return unreachable;
    }
  }
}

const registry = new Registry(CATALOG);

function attempt(title: string, roots: readonly (readonly [string, string])[], lock: boolean): void {
  const wanted = roots.map(([name, range]) => `${name} ${range}`).join(", ");
  try {
    const resolution = resolve(registry, roots);
    const placed = [...resolution.placements.values()].sort((a, b) => (a.chosen.name < b.chosen.name ? -1 : 1));
    console.log(`${title} [${wanted}]: ${placed.map((p) => p.chosen.id).join(" ")}`);
    console.log(`  ${resolution.tried} versions tried, ${resolution.backtracks} taken back`);
    if (!lock) {
      return;
    }
    let held = 0;
    for (const { chosen, requirements } of placed) {
      held += requirements.filter((requirement) => requirement.range.test(chosen.version)).length;
      const users = requirements.map((r) => `${r.from === undefined ? "root" : r.from.id} ${r.range.source}`);
      console.log(`  ${chosen.id.padEnd(11)} <- ${users.join(", ")}`);
    }
    const declared = placed.reduce((sum, p) => sum + p.chosen.dependencies.length, roots.length);
    console.log(`  lock check: ${held} of ${declared} declared requirements hold`);
  } catch (error) {
    if (error instanceof ResolutionError) {
      console.log(`${title} [${wanted}]: ${error.name}: ${error.message}`);
      for (const line of explain(error.conflict)) {
        console.log(`  ${line}`);
      }
    } else {
      console.log(`${title} [${wanted}]: ${describeError(error)}`);
    }
  }
}

console.log(`-- resolving against ${CATALOG.length} published versions`);
attempt("backtracking", [["http", "^2.0.0"], ["orm", "^1.0.0"]], true);
attempt("pre-releases", [["log", "^2.0.0-rc.1"], ["orm", ">=1.3.0-beta.1"]], false);
attempt("conflict", [["http", "^2.3.0"], ["orm", "^1.2.0"]], false);
attempt("pinned", [["json", "3.0.0"], ["http", "2.x"], ["log", "<1.4.0"]], false);
attempt("unavailable", [["orm", "~1.2.0"], ["pool", "^1.0.0"]], false);
attempt("unknown", [["log", "*"], ["yaml", "^1.0.0"]], false);
attempt("bad range", [["http", "^2.0.0"], ["orm", "^1.x.0"]], false);
