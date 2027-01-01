// Records the reference parser's trees for the differential controls.
// Usage: node record-controls.mjs <tsoracle> <controls-directory> <out.jsonl>
import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";
const [oracle, controls, out] = process.argv.slice(2);
if (!oracle || !controls || !out) throw new Error("Usage: node record-controls.mjs <tsoracle> <controls-directory> <out.jsonl>");
const requests = fs.readdirSync(controls).filter(n => n.endsWith(".ts")).sort()
  .map(name => JSON.stringify({ path: name, file: path.resolve(controls, name), nodes: true })).join("\n") + "\n";
const result = spawnSync(oracle, [], { input: requests, encoding: "utf8", maxBuffer: 1 << 28 });
if (result.status !== 0) throw new Error(result.stderr);
for (const line of result.stdout.trim().split("\n")) { const r = JSON.parse(line); if (r.error) throw new Error(r.path + ": " + r.error); }
fs.writeFileSync(out, result.stdout);
console.log("recorded " + result.stdout.trim().split("\n").length + " controls");
