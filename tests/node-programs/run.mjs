#!/usr/bin/env node
// Compiles and runs generated programs and compares what each prints with what it prints on Node (tests/README.md).
import { spawn, spawnSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { availableParallelism, tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";

const SETS = ["spreads", "closures", "programs", "shapes", "joins", "made", "everyday"];
const here = path => fileURLToPath(new URL(path, import.meta.url));
const { values: given } = parseArgs({ options: {
  sets: { type: "string", default: SETS.join() }, count: { type: "string", default: "6000" }, all: { type: "boolean", default: false },
  from: { type: "string", default: "0" }, only: { type: "string", default: "" }, level: { type: "string", default: "3" },
  bin: { type: "string", default: here("../../../../bin") }, out: { type: "string" }, order: { type: "string" }, against: { type: "string" }, "compiler-options": { type: "string", default: "" },
  "at-once": { type: "string", default: String(Math.ceil(availableParallelism() / 2)) },
} });
const options = given["compiler-options"].split(/\s+/).filter(Boolean);
const tool = here("../Caldril.Hil.Combine/bin/Release/net10.0/Caldril.Hil.Combine") + (process.platform === "win32" ? ".exe" : "");
if (!existsSync(tool)) { console.error("Build it first: dotnet build tests/Caldril.Hil.Combine -c Release"); process.exit(2); }
const out = given.out ? resolve(given.out) : mkdtempSync(join(tmpdir(), "caldril-node-programs-"));
mkdirSync(out, { recursive: true });

const call = (command, args) => new Promise((done, failed) => spawn(command, args, { stdio: ["ignore", "inherit", "inherit"] })
  .on("error", failed).on("close", code => code === 0 ? done() : failed(new Error(`${command} ended with ${code}`))));
const sets = given.sets.split(",").filter(set => given.only === "" || given.only.startsWith(set + "/"));
if (sets.length === 0) { console.error(`--only begins with one of ${given.sets.split(",").join("/, ")}/`); process.exit(2); }
await Promise.all(sets.map(set => call(process.execPath, ["--no-warnings", here("generate.mjs"), set, join(out, `${set}.json`)])));
const programs = sets.flatMap(set => JSON.parse(readFileSync(join(out, `${set}.json`), "utf8")).map(p => ({ ...p, set, id: `${set}/${p.id}` }))).filter(p => p.id.startsWith(given.only));

/** As many programs as asked for: from every form in turn, and evenly over each. --from takes others. */
function selected(all, count) {
  const forms = Map.groupBy(all, p => p.id.split("|")[0]), share = new Map([...forms.keys()].map(form => [form, 0]));
  for (let left = Math.min(count, all.length); left > 0;)
    for (const [form, ps] of forms) if (left > 0 && share.get(form) < ps.length) { share.set(form, share.get(form) + 1); left--; }
  return [...forms].flatMap(([form, ps]) => Array.from({ length: share.get(form) }, (_, i) => ps[(Math.floor(i * ps.length / share.get(form)) + Number(given.from)) % ps.length]));
}
const chosen = given.all || given.only !== "" ? programs : selected(programs, Number(given.count));
if (chosen.length === 0) { console.error("No program begins with " + given.only); process.exit(2); }
const asked = join(out, "programs.json"), answered = join(out, "answers.jsonl");
writeFileSync(asked, JSON.stringify(chosen));
await call(tool, [resolve(given.bin), resolve(given.bin, "std/Caldril.TypeScript.Runtime.rhil"), "--node", asked, answered, given.level, given["at-once"], ...(given.order === undefined ? [] : [given.order]), ...(options.length === 0 ? [] : ["--with", ...options])]);

const read = file => readFileSync(file, "utf8").trimEnd().split("\n").map(line => JSON.parse(line));
const answers = read(answered), sources = new Map(chosen.map(p => [p.id, p]));
const accepted = JSON.parse(readFileSync(here("accepted.json"), "utf8")).flatMap(a => a.programs);
const before = given.against ? new Map(read(given.against).map(a => [a.id, a.kind])) : null;
const expected = JSON.parse(readFileSync(here("expected.json"), "utf8"));
const listed = (list, id) => { const at = id.indexOf("|"); return expected[list][at < 0 ? id : id.slice(0, at)]?.includes(at < 0 ? "" : id.slice(at + 1)) === true; };
/** Whether the answer is as it should be: the same as Node, a refusal by a rule of the level, or an error or stop that expected.json lists. */
const passes = a => a.kind === "same" || a.kind === "refused" && (/ is not in Caldril at level /.test(a.reason) || listed("typeErrors", a.id)) || a.kind === "trap" && listed("stops", a.id);
for (const a of answers) if (a.kind === "different" && accepted.some(id => a.id.startsWith(id))) a.kind = "same";
const counted = own => ({ Programs: own.length, Pass: own.filter(passes).length, Fail: own.filter(a => !passes(a)).length });
console.table({ ...Object.fromEntries(sets.map(set => [set, counted(answers.filter(a => a.id.startsWith(set + "/")))])), total: counted(answers) });
writeFileSync(join(out, "counts.json"), JSON.stringify({ ...counted(answers), failed: answers.filter(a => !passes(a)).map(({ id, kind, reason }) => ({ id, reason: reason || kind })) }));

/** Programs by message, each with the shortest to look at. */
function show(title, list) {
  console.log(`\n${title}: ${list.length}`);
  const groups = Map.groupBy(list, a => `${a.kind}: ${a.reason.split("\n")[0].replace(/'[^']*'/g, "'…'").slice(0, 180)}`);
  for (const [message, those] of [...groups].sort((a, b) => b[1].length - a[1].length)) {
    const least = those.map(a => ({ a, p: sources.get(a.id) })).sort((x, y) => x.p.source.length - y.p.source.length)[0];
    console.log(`\n${those.length} ${message}\n  ${least.a.id}\n${least.p.source.split("\n").slice(1).map(line => "    " + line).join("\n")}`);
    if (least.a.kind === "different") console.log(`  Node    ${least.p.expect}\n  Caldril [${least.a.printed.split("\n").join(",")}]`);
  }
}
show("Fail", answers.filter(a => !passes(a)));
const worse = before === null ? [] : answers.filter(a => before.get(a.id) === "same" && a.kind !== "same");
if (before !== null) show("The same as Node before, and not now", worse);
console.log(`\nAnswers: ${answered}`);
process.exitCode = answers.some(a => ["different", "compiler"].includes(a.kind)) || worse.length > 0 ? 1 : 0;
