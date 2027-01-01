// Differential checks of the TypeScript grammar against recorded verdicts of the pinned
// TypeScript reference parser (microsoft/TypeScript 502a981, tsc/internal/parser), and
// controls on the comparison itself. The reference parser is not run here: its trees for
// the control sources are recorded in controls.oracle.jsonl, each with the SHA-256 of the
// source it was recorded from, so a control that changes without a new recording fails.
// To record again: ../reference-go/README.md.
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { createHash } from "node:crypto";
import { spawnSync } from "node:child_process";
import { referenceFacts, rdpgFacts, compareFacts } from "../reference-go/facts.mjs";

import { fileURLToPath } from "node:url";
import { typeScriptLexer } from "../lexer.mjs";
const here = path.dirname(fileURLToPath(import.meta.url));
const compiler = path.resolve(here, "../../../../..");
const dotnet = process.env.RDPG_DOTNET ?? "dotnet";
const dll = process.env.RDPG_INSPECTOR_DLL;
if (!dll) throw Error("Set RDPG_INSPECTOR_DLL to the built RdpgParserInspector.dll");
const grammarPath = path.join(compiler, "grammar/TypeScript.ebnf");
const grammar = fs.readFileSync(grammarPath, "utf8");
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "rdpg-differential-"));

function inspect(name, grammarFile, root, extra = []) {
  const out = path.join(tmp, name + ".jsonl");
  const r = spawnSync(dotnet, [dll, "--grammar", grammarFile, ...typeScriptLexer, "--out", out, "--no-observer", "--trace-limit", "0", "--root", root, ...extra, root], { encoding: "utf8", timeout: 300000 });
  assert.ok(r.status === 0 || r.status === 1, r.stderr || r.error?.message);
  const [, ...records] = fs.readFileSync(out, "utf8").trim().split("\n").map(line => JSON.parse(line));
  return new Map(records.map(record => [record.path, record]));
}

// ---- the controls agree with the reference, fact for fact
const controls = path.join(here, "controls");
const oracle = new Map(fs.readFileSync(path.join(here, "controls.oracle.jsonl"), "utf8").trim().split("\n").map(line => JSON.parse(line)).map(r => [r.path, r]));
const names = fs.readdirSync(controls).filter(n => n.endsWith(".ts")).sort();
assert.deepEqual([...oracle.keys()].sort(), names, "every control has a recorded reference tree");
for (const name of names) {
  const sha = createHash("sha256").update(fs.readFileSync(path.join(controls, name))).digest("hex");
  assert.equal(oracle.get(name).sha256, sha, name + " changed since its reference tree was recorded");
  assert.equal(oracle.get(name).diagnostics.length, 0, name + " is valid syntax to the reference parser");
}
function differences(records) {
  let compared = 0, differing = 0, failed = 0;
  for (const name of names) {
    const record = records.get(name);
    if (record.parseStatus !== "parsed") { failed++; continue; }
    const result = compareFacts(referenceFacts(oracle.get(name).nodes, record.source), rdpgFacts(record));
    compared += result.compared;
    differing += result.onlyReference.length + result.onlyRdpg.length;
  }
  return { compared, differing, failed };
}
const controlRecords = inspect("controls", grammarPath, controls);
const real = differences(controlRecords);
assert.equal(real.failed, 0, "every control parses");
assert.equal(real.differing, 0, "every structural fact of the controls agrees with the reference");
assert.ok(real.compared >= 430, "the controls state facts to compare");

// ---- the rules no corpus source entered at the end of phase 1 are entered by a committed parse
// of the control written for each. A rule counter counts nodes the parser opened, never a trial.
const entered = {
  "operands.ts": ["MemberIndexSuffix", "NonNullSuffix", "TaggedTemplateSuffix", "ExtendsAssertion",
    "TypeArgumentsSuffix", "MemberDotSuffix"],
  "shifts.ts": ["NewShiftTypeArguments", "TypeArgumentsSuffix", "InstantiationSuffix", "ImportType"],
  "arrows.ts": ["ArrowFunction", "CallSuffix", "MemberIndexSuffix"],
  "suffixes.ts": ["CastSuffix", "NewCalleeTypedTemplate", "InstantiationSuffix", "CallSignature", "TypeAssertion"],
};
for (const [name, rules] of Object.entries(entered))
  for (const rule of rules)
    assert.ok(controlRecords.get(name).evidence.ruleHits[rule] > 0, name + " enters " + rule);

// ---- a deliberately wrong grammar is caught: by a rejected control or by a fact that differs
const mutations = [
  ["additive binds tighter than multiplicative",
    '  @level additive        { @left: "+", "-"; }\n  @level multiplicative  { @left: "*", "/", "%"; }',
    '  @level multiplicative  { @left: "*", "/", "%"; }\n  @level additive        { @left: "+", "-"; }'],
  ["`**` associates to the left", '@level exponentiation  { @right: "**"; }', '@level exponentiation  { @left: "**"; }'],
  ["`||` binds tighter than `&&`",
    '  @level logicalOr       { @left: "||", "??"; }\n  @level logicalAnd      { @left: "&&"; }',
    '  @level logicalOr       { @left: "&&"; }\n  @level logicalAnd      { @left: "||", "??"; }'],
  ["a cast binds tighter than `+`",
    '    @suffix: CastSuffix @virtual @guard { @any("as", "satisfies") && !@newline };\n  }\n\n  @level shift           { @left: "<<", ">>", ">>>"; }\n  @level additive        { @left: "+", "-"; }',
    '  }\n\n  @level shift           { @left: "<<", ">>", ">>>"; }\n  @level additive        { @left: "+", "-"; }\n  @level cast { @suffix: CastSuffix @virtual @guard { @any("as", "satisfies") && !@newline }; }'],
  ["`/` after a `!` that ends an operand opens a regular expression", '"++", "--", $NotAfterOperand ;', '"++", "--" ;'],
  ["the operand of a conditional type's `extends` is a union only", '= "extends", UnconditionalType, "?", Type, ":", Type', '= "extends", UnionType, "?", Type, ":", Type'],
  ["`as` casts across a line break", '@any("as", "satisfies") && !@newline', '@any("as", "satisfies")'],
  ["a suffix on the callee of `new` applies to the whole `new`", " | NewCalleeAssertion | NewCalleeTemplate ;", " ;"],
  ["an arrow function is an operand that a suffix on the next line continues", "ArrowFunction @attach(assignment) @guard", "ArrowFunction @guard"],
  ["`<<` after a type's name is a shift", "TypeReference = TypeName, [ @when({ !@newline }, @split(shift, TypeArguments)) ] ;", "TypeReference = TypeName, [ @when({ !@newline }, TypeArguments) ] ;"],
  ["`<<` after the callee of `new` always opens type arguments", "[ NewShiftTypeArguments ]", "[ @split(shift, TypeArguments) ]"],
  ["`**` refuses an update expression on its left", '@level exponentiation  { @right: "**"; }', '@level exponentiation  { @right @over(leftHandSide): "**"; }'],
  ["an assignment associates to the left", '    @right @over(leftHandSide):\n      "=",', '    @left @over(leftHandSide):\n      "=",'],
  // @leveled belongs to the whole table, and the entries' and rules' @attach need it, so a
  // table without it no longer compiles; moving the call to the cast's level makes the same
  // mistake: a call after a cast takes the cast as its callee.
  ["a call suffix binds to a cast",
    ['    @suffix: CastSuffix @virtual @guard { @any("as", "satisfies") && !@newline };\n  }',
      '    @suffix: CastSuffix @virtual @guard { @any("as", "satisfies") && !@newline };\n    @suffix: "(" -> CallSuffix;\n  }'],
    ['      "(" -> CallSuffix,\n', '']],
  ["a `<` on a new line opens a type's arguments", "TypeReference = TypeName, [ @when({ !@newline }, @split(shift, TypeArguments)) ] ;", "TypeReference = TypeName, [ @split(shift, TypeArguments) ] ;"],
  ["`new A<B>` takes type arguments whatever follows them", "            ( @try(TypeArguments, ( \"(\" | $BackTick ))\n              || @split(generic, @try(( @split(shift, TypeArguments) ), InstantiationEnd)) )", "            ( @try(TypeArguments) )"],
  ["`<<` never opens the type arguments of a call", "TypeArgumentsSuffix = @split(shift, TypeArguments), ( Arguments | TemplateLiteral ) ;", "TypeArgumentsSuffix = TypeArguments, ( Arguments | TemplateLiteral ) ;"],
];
// A mutation is one replacement, [what, from, to], or several, [what, [from, to], ...].
for (const [what, ...edits] of mutations) {
  let text = grammar;
  for (const [from, to] of typeof edits[0] === "string" ? [edits] : edits) {
    assert.ok(text.includes(from), "the grammar still has the text the mutation changes: " + what);
    text = text.replace(from, to);
  }
  const mutant = path.join(tmp, "mutant.ebnf");
  fs.writeFileSync(mutant, text);
  const result = differences(inspect("mutant", mutant, controls));
  assert.ok(result.failed + result.differing > 0, "not detected: " + what);
}

// ---- negative controls, bounded recovery and nesting
const write = (dir, sources) => { fs.mkdirSync(dir); sources.forEach((s, i) => fs.writeFileSync(path.join(dir, String(i).padStart(3, "0") + ".ts"), s)); return dir; };
const negatives = JSON.parse(fs.readFileSync(path.join(here, "negatives.json"), "utf8"));

// SyntaxTree.CheckExponentiation needs the complete left operand for TS17006.
// These are the pinned Go parser's sorted referenceFacts for the five inputs
// checked by ParserCoverageTests.ExponentiationReportsAnInvalidLeftOperand.
const powerFacts = new Map([
  ["-1 ** 2;", ["B 3 ** 0-2 6-7", "P 0 - 1-2"]],
  ["x = typeof t1 ** t2;", ["B 14 ** 4-13 17-19", "B 2 = 0-1 4-19", "P 4 typeof 11-13"]],
  ["x = !a ** 2;", ["B 2 = 0-1 4-11", "B 7 ** 4-6 10-11", "P 4 ! 5-6"]],
  ["q = await p ** 2;", ["B 12 ** 4-11 15-16", "B 2 = 0-1 4-16", "P 4 await 10-11"]],
  ["void 0 ** 2;", ["B 7 ** 0-6 10-11", "P 0 void 5-6"]],
]);
const negativeRecords = inspect("negatives", grammarPath, write(path.join(tmp, "negatives"), negatives));
assert.equal(negativeRecords.size, negatives.length);
for (const source of powerFacts.keys()) assert.ok(negatives.includes(source), source);
for (const [name, record] of negativeRecords) {
  const source = negatives[Number(name.slice(0, 3))];
  assert.equal(record.source, source);
  assert.equal(record.crash ?? null, null, source);
  if (powerFacts.has(source)) {
    assert.equal(record.parseStatus, "parsed", source);
    assert.deepEqual(rdpgFacts(record).sort(), powerFacts.get(source), source);
  } else {
    assert.equal(record.parseStatus, "failed", "rejected by the reference parser and accepted here: " + source);
  }
}
const malformed = JSON.parse(fs.readFileSync(path.join(here, "malformed.json"), "utf8"));
for (const [name, record] of inspect("malformed", grammarPath, write(path.join(tmp, "malformed"), malformed))) {
  assert.equal(record.parseStatus, "failed", name);
  assert.equal(record.crash ?? null, null, "recovery, not an exception: " + malformed[Number(name.slice(0, 3))]);
  // Recovery reports each token at most once: what it skips and what it finds missing is bounded by the input.
  assert.ok(record.evidence.skippedCount + record.evidence.missingCount <= record.tokens.length + 8, name);
}
const deep = ["(".repeat(3000) + "1" + ")".repeat(3000), "type T = " + "[".repeat(3000) + "1" + "]".repeat(3000) + ";", "x = " + "a ? ".repeat(3000) + "1" + " : 2".repeat(3000) + ";"];
for (const [, record] of inspect("deep", grammarPath, write(path.join(tmp, "deep"), deep))) {
  assert.equal(record.parseStatus, "failed");
  assert.match(record.crash ?? "", /NestingLimit/, "nesting past the limit stops the parse with the limit's own error");
}

// ---- trial parses that nest are answered from the guard memo, and without it the work limit
// ends the parse with its own error: not a syntax error, not a hang
const nestedArrows = depth => { let s = "1"; for (let i = 0; i < depth; i++) s = `(a = ${s}) => a`; return `const f = ${s};\n`; };
const nestedTypes = depth => { let s = "number"; for (let i = 0; i < depth; i++) s = `(a: ${s}) => void`; return `type F = ${s};\n`; };
const nested = [nestedArrows(24), nestedTypes(24), nestedArrows(24).slice(0, 150) + "\n"];
const nestedDir = write(path.join(tmp, "nested"), nested);
const withMemo = inspect("nested", grammarPath, nestedDir);
const withoutMemo = inspect("nested-nomemo", grammarPath, nestedDir, ["--no-guard-memo"]);
for (const name of ["000.ts", "001.ts"]) {
  assert.equal(withMemo.get(name).parseStatus, "parsed", "nested 24 deep, with the memo");
  assert.ok(withMemo.get(name).work < 100000, "work grows with the square of the depth, not as a power of two");
  assert.match(withoutMemo.get(name).crash ?? "", /WorkLimit/, "without the memo the work limit ends it");
  assert.ok(withoutMemo.get(name).diagnostics.some(d => d.code === "WorkLimit"), "and reports the limit as what happened");
  assert.ok(withoutMemo.get(name).work <= 1000000 + 256 * withoutMemo.get(name).tokenCount, "at the limit, not past it");
}
assert.equal(withMemo.get("002.ts").parseStatus, "failed", "cut off, with the memo: a syntax error");
assert.equal(withMemo.get("002.ts").crash ?? null, null);
assert.match(withoutMemo.get("002.ts").crash ?? "", /WorkLimit/, "cut off, without the memo: the work limit");
console.log(`PASS: ${real.compared} facts of ${names.length} controls agree with the recorded reference trees; ${mutations.length} wrong grammars detected; ${negatives.length - powerFacts.size} invalid inputs rejected by the grammar; ${powerFacts.size} exponentiation trees preserved for TS17006; ${malformed.length} malformed inputs recovered within bounds; ${deep.length} over-deep inputs stopped at the nesting limit; ${Object.values(entered).flat().length} rules entered by their controls; ${nested.length} nested inputs bounded by the guard memo and the work limit.`);
fs.rmSync(tmp, { recursive: true, force: true });
