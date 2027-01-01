// Structural comparison of RDPG parses with the pinned TypeScript Go parser.
// Reads a full rdpg-inspector/v1 capture, asks tsoracle for each source's tree, and
// writes one compact line per file: acceptance on both sides and the facts that differ.
//
// Usage: node compare-go.mjs <inspector-full.jsonl> <out.jsonl> --oracle <tsoracle>
import fs from "node:fs";
import readline from "node:readline";
import { spawn } from "node:child_process";
import { referenceFacts, rdpgFacts, compareFacts } from "./facts.mjs";

const [input, output, flag, oraclePath] = process.argv.slice(2);
if (!input || !output || flag !== "--oracle" || !oraclePath) throw new Error("Usage: node compare-go.mjs <inspector-full.jsonl> <out.jsonl> --oracle <tsoracle>");
const oracle = spawn(oraclePath, [], { stdio: ["pipe", "pipe", "inherit"] });
const replies = readline.createInterface({ input: oracle.stdout, crlfDelay: Infinity })[Symbol.asyncIterator]();
async function ask(request) {
  oracle.stdin.write(JSON.stringify(request) + "\n");
  const { value, done } = await replies.next();
  if (done) throw new Error("tsoracle ended early");
  return JSON.parse(value);
}
const out = fs.createWriteStream(output);
const totals = { files: 0, bothClean: 0, compared: 0, matched: 0, filesWithDifferences: 0, onlyReference: 0, onlyRdpg: 0, byKind: {} };
let header = null;
for await (const line of readline.createInterface({ input: fs.createReadStream(input), crlfDelay: Infinity })) {
  if (!line.trim()) continue;
  const record = JSON.parse(line);
  if (!header) { header = record; out.write(JSON.stringify({ schema: "rdpg-go-comparison/v1", grammar: record.grammar.name }) + "\n"); continue; }
  if (typeof record.source !== "string") throw new Error("A full capture is required (no --summary): " + record.path);
  const reference = await ask({ path: record.path, source: record.source, nodes: true });
  if (reference.error) throw new Error("tsoracle failed on " + record.path + ": " + reference.error);
  totals.files++;
  const row = { path: record.path, rdpg: record.parseStatus, reference: reference.diagnostics.length ? "invalid" : "valid" };
  if (record.parseStatus === "parsed" && !reference.diagnostics.length) {
    const result = compareFacts(referenceFacts(reference.nodes, record.source), rdpgFacts(record));
    totals.bothClean++; totals.compared += result.compared; totals.matched += result.matched;
    totals.onlyReference += result.onlyReference.length; totals.onlyRdpg += result.onlyRdpg.length;
    if (result.onlyReference.length || result.onlyRdpg.length) totals.filesWithDifferences++;
    for (const [list, key] of [[result.onlyReference, "onlyReference"], [result.onlyRdpg, "onlyRdpg"]])
      for (const f of list) { const k = f.split(" ")[0]; ((totals.byKind[k] ??= { onlyReference: 0, onlyRdpg: 0 })[key])++; }
    Object.assign(row, { compared: result.compared, matched: result.matched, onlyReference: result.onlyReference.slice(0, 50), onlyRdpg: result.onlyRdpg.slice(0, 50) });
  }
  out.write(JSON.stringify(row) + "\n");
}
oracle.stdin.end();
await new Promise(resolve => out.end(resolve));
console.log(JSON.stringify(totals));
process.exitCode = totals.filesWithDifferences ? 1 : 0;
