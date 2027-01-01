import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { createRequire } from "node:module";
import { compareTypeScript } from "./reference/reference.js";
import { compactFile } from "./reference/compact.mjs";
import { typeScriptLexer } from "./lexer.mjs";
const require = createRequire(
  new URL("./reference/package.json", import.meta.url),
);
const ts = require("typescript");
assert.equal(ts.version, "5.9.3");
import { fileURLToPath } from "node:url";
const here = path.dirname(fileURLToPath(import.meta.url));
const compiler = path.resolve(here, "../../../..");
const dotnet = process.env.RDPG_DOTNET ?? "dotnet",
  dll = process.env.RDPG_INSPECTOR_DLL,
  grammar = path.join(compiler, "grammar/TypeScript.ebnf");
if (!dll) throw Error("Set RDPG_INSPECTOR_DLL to the built RdpgParserInspector.dll");
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "rdpg-inspector-check-"));
const source =
  "const escaped = '\\x41'; const type = 1; const xs: Map<string, Array<number>> = new Map();\nconst a = 1 + 2 * 3; const f = (x: number) => x + 1;\nif (a) if (type) f(a); else f(type);\nwhile (a) break; do { continue; } while (a); type Negative = -1;\n";
const input = path.join(tmp, "operators.ts");
fs.writeFileSync(input, source);
function run(name, g, files, extra = []) {
  const out = path.join(tmp, name + ".jsonl");
  const r = spawnSync(
    dotnet,
    [dll, "--grammar", g, "--out", out, ...extra, ...files],
    { encoding: "utf8" },
  );
  assert.ok(r.status === 0 || r.status === 1, r.stderr || r.error?.message);
  const [header, ...records] = fs
    .readFileSync(out, "utf8")
    .trim()
    .split("\n")
    .map(JSON.parse);
  assert.equal(header.fileCount, records.length);
  return { header, records, status: r.status };
}
const observed = run("observed", grammar, [input], typeScriptLexer),
  plain = run("plain", grammar, [input], [...typeScriptLexer, "--no-observer"]);
const f = observed.records[0],
  p = plain.records[0];
assert.equal(f.parseStatus, "parsed");
assert.equal(observed.header.grammar.source, fs.readFileSync(grammar, "utf8"));
assert.equal(observed.header.grammar.identityScope, "capture");
for (const key of ["grammarVersion", "buildHash"])
  assert.equal(Object.hasOwn(observed.header, key), false);
assert.equal(Object.hasOwn(f, "sourceHash"), false);
for (const key of ["nodes", "tokens", "diagnostics"])
  assert.deepEqual(f[key], p[key]);
assert.ok(
  f.nodes.some((n) => n.token?.part >= 0),
  "Nested type closers exercise split tokens",
);
assert.ok(
  f.nodes.some((n) => n.token && n.token.kind !== n.token.accepted),
  "Soft token acceptance retained",
);
assert.ok(f.observations.some((o) => o.speculative));
assert.ok(f.observations.some((o) => o.kind === "guard" && !o.result));
const reference = compareTypeScript(ts, f);
assert.equal(reference.findings.length, 0);
assert.ok(reference.comparedFacts > 0);
const mutant = path.join(tmp, "TypeScript-mutant.ebnf"),
  text = fs.readFileSync(grammar, "utf8");
// Additive binds tighter than multiplicative.
const additive = '  @level additive        { @left: "+", "-"; }\n  @level multiplicative  { @left: "*", "/", "%"; }';
assert.ok(text.includes(additive));
fs.writeFileSync(mutant, text.replace(additive, '  @level multiplicative  { @left: "*", "/", "%"; }\n  @level additive        { @left: "+", "-"; }'));
const faulty = run("mutant", mutant, [input], typeScriptLexer);
assert.equal(faulty.records[0].parseStatus, "parsed");
assert.ok(
  compareTypeScript(ts, faulty.records[0]).findings.length >= 2,
  "Wrong precedence must be detected despite clean parse",
);
const bad = path.join(tmp, "negative.ts");
fs.writeFileSync(bad, "const x = ;");
// Valid TypeScript this grammar still rejects: a regular expression straight after the
// `)` of a statement head, which a lexer that sees one token back reads as a division.
const usingDeclaration = path.join(tmp, "regex-after-paren.ts");
fs.writeFileSync(usingDeclaration, "if (a) /b/.test(c);");
const invalid = run("invalid", grammar, [bad, usingDeclaration], typeScriptLexer);
assert.equal(invalid.records[0].parseStatus, "failed");
assert.equal(invalid.records[1].parseStatus, "failed");
assert.equal(compareTypeScript(ts, invalid.records[1]).status, "rdpg-failed");
assert.equal(compareTypeScript(ts, invalid.records[1]).diagnostics.length, 0);
assert.equal(
  compareTypeScript(ts, invalid.records[0]).status,
  "reference-invalid",
);
const elaboration = {
  nodes: [
    { kind: "Expression" },
    { kind: "Expression" },
    { kind: "Statement" },
  ],
};
const summary = compactFile({ ...f, reference, elaboration });
assert.deepEqual(summary.elaboration.kindHits, { Expression: 2, Statement: 1 });
assert.deepEqual(summary.evidence.alternativeHits, f.evidence.alternativeHits);
assert.equal(summary.evidence.nodeCount, f.evidence.nodeCount);
assert.equal(
  compareTypeScript(ts, { ...summary, source }).status,
  "acceptance-agreement",
);
assert.equal(compareTypeScript(ts, { ...summary, source }).comparedFacts, 0);
assert.deepEqual(summary.evidence.ruleHits, f.evidence.ruleHits);
assert.equal(summary.reference.comparedFacts, reference.comparedFacts);
assert.equal(summary.nodes.length, 0);
console.log(
  "PASS: observer parity; split/soft tokens; speculative guards; reference agreement; deliberately flawed precedence; invalid input; summary evidence.",
);
fs.rmSync(tmp, { recursive: true, force: true });
