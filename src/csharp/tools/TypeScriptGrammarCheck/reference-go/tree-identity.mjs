// Tree identity between two RDPG inspector runs over the same sources: for every source the
// first (baseline) grammar parsed cleanly, the second must produce the same parse events.
// `treeHash` names tokens by kind; `shapeHash` names them by text, which absorbs a token
// that only changed kind (a new contextual keyword that still stands for its base token).
//
// Usage: node tree-identity.mjs <baseline.jsonl> <candidate.jsonl> [--list]
import fs from "node:fs";
import readline from "node:readline";
const [baseFile, candFile, list] = process.argv.slice(2);
async function load(file) {
  const map = new Map(); let header = null;
  for await (const line of readline.createInterface({ input: fs.createReadStream(file), crlfDelay: Infinity })) {
    if (!line.trim()) continue;
    const r = JSON.parse(line);
    if (!header) { header = r; continue; }
    map.set(r.path, { status: r.parseStatus, treeHash: r.treeHash, shapeHash: r.shapeHash, source: r.source, rules: Object.keys(r.evidence?.ruleHits ?? {}) });
  }
  return { header, map };
}
const base = await load(baseFile), cand = await load(candFile);
// Rules the candidate grammar has and the baseline grammar has not (synthetic rules aside).
const known = new Set(base.header.grammar.rules.map(r => r.name));
const added = rules => rules.filter(r => !r.startsWith("__syn_") && !known.has(r)).sort();
const out = { baselineGrammar: base.header.grammar.name, candidateGrammar: cand.header.grammar.name, baselineParsed: 0, identical: 0, kindOnly: 0, changed: 0, nowFailing: 0, missing: 0 };
const examples = { kindOnly: [], changed: [], nowFailing: [] };
for (const [path, b] of base.map) {
  if (b.status !== "parsed") continue;
  out.baselineParsed++;
  const c = cand.map.get(path);
  if (!c || (c.source !== undefined && b.source !== undefined && c.source !== b.source)) { out.missing++; continue; }
  if (c.status !== "parsed") { out.nowFailing++; examples.nowFailing.push(path); }
  else if (c.treeHash === b.treeHash) out.identical++;
  else if (c.shapeHash === b.shapeHash) { out.kindOnly++; examples.kindOnly.push(path); }
  else {
    // A changed tree that takes a rule the baseline grammar lacks was read differently
    // because the grammar now recognises something there; one that takes none is unexplained.
    const via = added(c.rules);
    out.changed++; if (!via.length) out.changedWithoutNewRule = (out.changedWithoutNewRule ?? 0) + 1;
    examples.changed.push(path + "  via " + (via.join(",") || "NO-NEW-RULE"));
  }
}
console.log(JSON.stringify(out));
if (list) for (const [k, v] of Object.entries(examples)) for (const p of v.slice(0, 400)) console.log(k, p);
process.exitCode = out.changed || out.nowFailing || out.missing ? 1 : 0;
