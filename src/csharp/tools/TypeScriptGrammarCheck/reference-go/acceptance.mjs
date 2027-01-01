// Joins the corpus index, the reference parser's verdicts and an RDPG inspector summary
// into an acceptance matrix. A unit is valid syntax when the reference parser reports no
// syntactic diagnostic; that is the only acceptance criterion (no checker is consulted).
//
// Usage: node acceptance.mjs <units.jsonl> <oracle.jsonl> <rdpg-summary.jsonl> <out-rows.jsonl> [--dispositions file.json]
import fs from "node:fs";
import readline from "node:readline";
const [unitsFile, oracleFile, rdpgFile, outFile, flag, dispositionFile] = process.argv.slice(2);
const lines = async function* (file) { for await (const line of readline.createInterface({ input: fs.createReadStream(file), crlfDelay: Infinity })) if (line.trim()) yield JSON.parse(line); };
const dispositions = flag === "--dispositions" ? JSON.parse(fs.readFileSync(dispositionFile, "utf8")) : { rules: [] };
const units = new Map(), oracle = new Map();
for await (const row of lines(unitsFile)) if (row.path) units.set(row.path, row);
for await (const row of lines(oracleFile)) oracle.set(row.path, row);
const out = fs.createWriteStream(outFile);
const summary = {}; let header = null, seen = 0;
const bump = (mode, key) => { const m = (summary[mode] ??= {}); m[key] = (m[key] ?? 0) + 1; };
function disposition(path, cell) {
  for (const rule of dispositions.rules) if (rule.cell === cell && rule.paths.includes(path)) return rule.id;
  return null;
}
for await (const row of lines(rdpgFile)) {
  if (!header) { header = row; continue; }
  const unit = units.get(row.path), ref = oracle.get(row.path);
  if (!unit || !ref) throw new Error("No corpus or reference row for " + row.path);
  if (ref.error) throw new Error("Reference failed for " + row.path);
  seen++;
  const valid = ref.diagnostics.length === 0, parsed = row.parseStatus === "parsed";
  const cell = valid ? (parsed ? "valid-accepted" : "valid-rejected") : parsed ? "invalid-accepted" : "invalid-rejected";
  const first = row.diagnostics?.length ? Math.min(...row.diagnostics.map(d => d.start ?? 0)) : null;
  const refFirst = valid ? null : Math.min(...ref.diagnostics.map(d => d.start));
  const record = { path: row.path, mode: unit.mode, cell, sha256: unit.sha256, referenceCodes: [...new Set(ref.diagnostics.map(d => d.code))], referenceFirst: refFirst, rdpgFirst: first,
    rdpgMessage: row.diagnostics?.[0]?.message?.slice(0, 160) ?? null, crash: row.crash ?? null, durationMs: row.durationMs };
  const d = disposition(row.path, cell); if (d) record.disposition = d;
  bump(unit.mode, "units"); bump(unit.mode, cell);
  if ((cell === "valid-rejected" || cell === "invalid-accepted") && d) bump(unit.mode, cell + ":" + d);
  if ((cell === "valid-rejected" || cell === "invalid-accepted") && !d) bump(unit.mode, cell + ":undisposed");
  if (cell === "invalid-rejected") bump(unit.mode, first === refFirst ? "invalid-rejected:same-first-position" : first < refFirst ? "invalid-rejected:rdpg-earlier" : "invalid-rejected:rdpg-later");
  if (row.crash) bump(unit.mode, "crash");
  out.write(JSON.stringify(record) + "\n");
}
await new Promise(r => out.end(r));
if (seen !== units.size) throw new Error(`The RDPG run covers ${seen} of ${units.size} corpus units.`);
console.log(JSON.stringify({ units: seen, ...summary }, null, 1));
