import fs from "node:fs";
import path from "node:path";
import readline from "node:readline";
import ts from "typescript";
import { compareTypeScript } from "./reference.js";
const [input, output, rootFlag, root] = process.argv.slice(2);
if (rootFlag && (rootFlag !== "--root" || !root))
  throw new Error("Expected --root directory");
if (!input || !output || path.resolve(input) === path.resolve(output))
  throw new Error(
    "Usage: node reference/compare.mjs input.jsonl output.jsonl [--root source-root]",
  );
const out = fs.createWriteStream(output);
let header = true,
  files = 0,
  findings = 0;
for await (const line of readline.createInterface({
  input: fs.createReadStream(input),
  crlfDelay: Infinity,
})) {
  if (!line.trim()) continue;
  const r = JSON.parse(line);
  if (header) {
    if (r.schema !== "rdpg-inspector/v1")
      throw new Error("Expected rdpg-inspector/v1 JSONL");
    r.capabilities.referenceComparison = "TypeScript " + ts.version;
    header = false;
  } else {
    if (r.source == null && root) {
      const sourcePath = path.resolve(root, r.path);
      const relative = path.relative(path.resolve(root), sourcePath);
      if (
        relative === ".." ||
        relative.startsWith(".." + path.sep) ||
        path.isAbsolute(relative)
      )
        throw new Error("Source path escapes --root: " + r.path);
      r.source = fs.readFileSync(sourcePath, "utf8");
    }
    r.reference = compareTypeScript(ts, r);
    files++;
    findings += r.reference.findings.length;
    console.error(
      r.path,
      r.reference.status,
      r.reference.matchedFacts + "/" + r.reference.comparedFacts,
      r.reference.findings.length + " discrepancies",
    );
  }
  if (!out.write(JSON.stringify(r) + "\n"))
    await new Promise((resolve) => out.once("drain", resolve));
}
await new Promise((resolve) => out.end(resolve));
console.error({ files, findings });

process.exitCode = findings ? 1 : 0;
