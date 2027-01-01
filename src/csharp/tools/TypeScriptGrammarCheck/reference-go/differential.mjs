// The differential gate: the TypeScript grammar against the pinned TypeScript Go parser
// over every upstream conformance and compiler test, compared with the recorded result in
// expected-upstream.json. It needs what the repository does not carry: a checkout of
// microsoft/TypeScript at the pinned commit, and either a built tsoracle or a Go toolchain
// to build one. When a prerequisite is missing it says UNAVAILABLE and exits 3; it never
// reports a run it did not make.
//
// Usage: node differential.mjs --typescript <checkout> --work <directory> --inspector <dll>
//                              [--oracle <tsoracle>] [--grammar <file>] [--update]
// Exit: 0 the result is the recorded one; 1 it differs (the differences are listed);
//       2 the run failed; 3 unavailable.
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";
import { typeScriptLexer } from "../lexer.mjs";

const here = path.dirname(fileURLToPath(import.meta.url));
const compiler = path.resolve(here, "../../../../..");
const args = Object.fromEntries(process.argv.slice(2).reduce((pairs, arg, i, all) =>
  arg.startsWith("--") ? [...pairs, [arg.slice(2), all[i + 1] && !all[i + 1].startsWith("--") ? all[i + 1] : true]] : pairs, []));
const pinned = JSON.parse(fs.readFileSync(path.join(here, "pinned.json"), "utf8"));
const expectedFile = path.join(here, "expected-upstream.json");
const grammar = path.resolve(args.grammar ?? path.join(compiler, "grammar/TypeScript.ebnf"));

function unavailable(what) { console.log("UNAVAILABLE: " + what + "\nrdpg.differential was not run. See components/caldril-compiler/src/csharp/tools/TypeScriptGrammarCheck/reference-go/README.md."); process.exit(3); }
function run(command, argv, options = {}) {
  const r = spawnSync(command, argv, { encoding: "utf8", maxBuffer: 1 << 30, ...options });
  if (r.error) throw new Error(command + ": " + r.error.message);
  return r;
}
const sha256 = bytes => createHash("sha256").update(bytes).digest("hex");

// ---- prerequisites
if (typeof args.typescript !== "string") unavailable("no --typescript <checkout of microsoft/TypeScript at " + pinned.commit + ">.");
const checkout = path.resolve(args.typescript);
if (!fs.existsSync(path.join(checkout, pinned.cases))) unavailable(checkout + " is not a microsoft/TypeScript checkout with " + pinned.cases + ".");
const head = run("git", ["-C", checkout, "rev-parse", "HEAD"]).stdout.trim();
if (head !== pinned.commit) unavailable(checkout + " is at " + (head || "an unknown revision") + ", not the pinned " + pinned.commit + ".");
if (typeof args.work !== "string") unavailable("no --work <scratch directory>.");
if (typeof args.inspector !== "string" || !fs.existsSync(args.inspector)) unavailable("no built inspector (--inspector <RdpgParserInspector.dll>).");
const work = path.resolve(args.work);
fs.mkdirSync(work, { recursive: true });
let oracle = typeof args.oracle === "string" ? path.resolve(args.oracle) : path.join(work, "bin", "tsoracle");
if (typeof args.oracle === "string" && !fs.existsSync(oracle)) unavailable("the oracle " + oracle + " does not exist.");
if (!fs.existsSync(oracle)) {
  const go = run("go", ["version"]);
  if (go.status !== 0) unavailable("no tsoracle at " + oracle + " and no Go toolchain on PATH to build one (Go " + pinned.go + " or later).");
  const built = run("bash", [path.join(here, "tsoracle/build.sh"), checkout, path.dirname(oracle)], { stdio: ["ignore", "inherit", "inherit"] });
  if (built.status !== 0 || !fs.existsSync(oracle)) unavailable("tsoracle did not build with " + go.stdout.trim() + ".");
}

// ---- the run
const node = process.execPath;
const step = (what, r) => { if (r.status !== 0 && r.status !== 1) { console.error(r.stderr); throw new Error(what + " failed"); } return r; };
const corpus = path.join(work, "upstream");
step("build-corpus", run(node, [path.join(here, "build-corpus.mjs"), path.join(checkout, pinned.cases), corpus, ...pinned.suites]));
const units = fs.readFileSync(path.join(corpus, "units.jsonl"), "utf8").trim().split("\n").map(line => JSON.parse(line));
const sources = units.filter(unit => unit.path);
const verdicts = step("tsoracle", run(oracle, [], { input: sources.map(unit => JSON.stringify({ path: unit.path, file: path.join(corpus, "units", unit.path) })).join("\n") + "\n" }));
fs.writeFileSync(path.join(corpus, "oracle.jsonl"), verdicts.stdout);
const inspect = extra => step("inspector", run("dotnet", [args.inspector, "--grammar", grammar, ...typeScriptLexer, "--no-observer", "--root", path.join(corpus, "units"), ...extra, path.join(corpus, "units")]));
inspect(["--summary", "--out", path.join(work, "up.jsonl")]);
const acceptance = JSON.parse(step("acceptance", run(node, [path.join(here, "acceptance.mjs"), path.join(corpus, "units.jsonl"), path.join(corpus, "oracle.jsonl"), path.join(work, "up.jsonl"), path.join(work, "up-rows.jsonl")])).stdout);
inspect(["--trace-limit", "0", "--out", path.join(work, "up-full.jsonl")]);
const structure = JSON.parse(step("compare-go", run(node, [path.join(here, "compare-go.mjs"), path.join(work, "up-full.jsonl"), path.join(work, "up-structure.jsonl"), "--oracle", oracle])).stdout.trim().split("\n").pop());
fs.rmSync(path.join(work, "up-full.jsonl"));

const rows = fs.readFileSync(path.join(work, "up-rows.jsonl"), "utf8").trim().split("\n").map(line => JSON.parse(line));
const differing = fs.readFileSync(path.join(work, "up-structure.jsonl"), "utf8").trim().split("\n").slice(1).map(line => JSON.parse(line))
  .filter(row => (row.onlyReference ?? []).length || (row.onlyRdpg ?? []).length)
  .map(row => ({ path: row.path, onlyReference: row.onlyReference, onlyRdpg: row.onlyRdpg }));
const cell = name => rows.filter(row => row.cell === name).map(row => row.path).sort();
const limits = rows.filter(row => /WorkLimit|NestingLimit/.test(row.crash ?? "")).map(row => ({ path: row.path, cell: row.cell, limit: row.crash.split(":")[0] })).sort((a, b) => a.path.localeCompare(b.path));
const result = {
  reference: { repository: pinned.repository, commit: head, parser: pinned.parser },
  grammarSha256: sha256(fs.readFileSync(grammar)),
  corpus: {
    units: units.length,
    inScope: sources.length,
    // One line per unit, path and content hash: the corpus the numbers below are about.
    manifestSha256: sha256(sources.map(unit => unit.path + " " + unit.sha256).sort().join("\n")),
  },
  acceptance,
  validRejected: cell("valid-rejected"),
  invalidAccepted: cell("invalid-accepted"),
  // Units a parser limit stopped. They stay in their acceptance cell; they are listed so a
  // refusal is never mistaken for a judgement of the syntax.
  stoppedByALimit: limits,
  structure: {
    unitsBothAccept: structure.bothClean,
    referenceFacts: structure.compared,
    referenceFactsAgreed: structure.matched,
    referenceFactsNotAgreed: structure.onlyReference,
    rdpgFactsWithNoReferenceFact: structure.onlyRdpg,
    unitsWithADifference: structure.filesWithDifferences,
    differing,
  },
};
fs.writeFileSync(path.join(work, "result.json"), JSON.stringify(result, null, 1) + "\n");
if (args.update) { fs.writeFileSync(expectedFile, JSON.stringify(result, null, 1) + "\n"); console.log("recorded " + expectedFile); process.exit(0); }

// ---- against the recorded result
if (!fs.existsSync(expectedFile)) { console.error("No recorded result (" + expectedFile + "); run with --update to record one."); process.exit(2); }
const expected = JSON.parse(fs.readFileSync(expectedFile, "utf8"));
const problems = [];
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
if (!same(expected.corpus, result.corpus)) problems.push("the corpus differs: " + JSON.stringify(result.corpus) + ", recorded " + JSON.stringify(expected.corpus));
if (!same(expected.acceptance, result.acceptance)) problems.push("acceptance differs: " + JSON.stringify(result.acceptance) + ", recorded " + JSON.stringify(expected.acceptance));
for (const key of ["validRejected", "invalidAccepted"]) {
  const before = new Set(expected[key]), now = new Set(result[key]);
  for (const unit of now) if (!before.has(unit)) problems.push(key + ", new: " + unit);
  for (const unit of before) if (!now.has(unit)) problems.push(key + ", no longer: " + unit);
}
if (!same(expected.stoppedByALimit, result.stoppedByALimit)) problems.push("units stopped by a limit differ: " + JSON.stringify(result.stoppedByALimit));
if (!same(expected.structure, result.structure)) problems.push("structure differs: " + JSON.stringify({ ...result.structure, differing: result.structure.differing.map(row => row.path) }));
if (expected.grammarSha256 !== result.grammarSha256) console.log("note: the grammar is " + result.grammarSha256 + "; the result was recorded with " + expected.grammarSha256 + ".");
const a = result.acceptance;
console.log(`valid .ts ${a.ts["valid-accepted"]} of ${a.ts["valid-accepted"] + (a.ts["valid-rejected"] ?? 0)}; valid .d.ts ${a.dts["valid-accepted"]} of ${a.dts["valid-accepted"] + (a.dts["valid-rejected"] ?? 0)}; invalid .ts rejected ${a.ts["invalid-rejected"]} of ${a.ts["invalid-rejected"] + (a.ts["invalid-accepted"] ?? 0)}; structure ${result.structure.referenceFactsAgreed} of ${result.structure.referenceFacts} reference facts in ${result.structure.unitsBothAccept} units, ${result.structure.unitsWithADifference} units differ.`);
if (problems.length) { console.log("DIFFERS from the recorded result:\n  " + problems.join("\n  ")); process.exit(1); }
console.log("PASS: the recorded result, at microsoft/TypeScript " + head + ".");
