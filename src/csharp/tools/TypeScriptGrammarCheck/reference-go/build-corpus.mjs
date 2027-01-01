// Builds the upstream differential corpus: every test file under the given directories of
// the pinned TypeScript checkout, split into the units its `// @filename:` directives
// declare (the rule of the upstream test harness: a directive line is not unit text; text
// before the first `@filename` belongs to the first named unit; a test without the
// directive is one unit named after the test file). Units are written as UTF-8 without a
// byte order mark, so the reference parser and RDPG read the same text.
//
// Usage: node build-corpus.mjs <cases-root> <out-dir> <dir>...
// Writes <out-dir>/units/<suite path>/<test>/<unit> and <out-dir>/units.jsonl.
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";

const [casesRoot, outDir, ...dirs] = process.argv.slice(2);
if (!casesRoot || !outDir || !dirs.length) throw new Error("Usage: node build-corpus.mjs <cases-root> <out-dir> <dir>...");
const unitsRoot = path.join(outDir, "units");
fs.rmSync(unitsRoot, { recursive: true, force: true });
fs.mkdirSync(unitsRoot, { recursive: true });
const rows = [];
const optionLine = /^\/\/\s*@(\w+)\s*:\s*([^\r\n]*)/;

function decode(bytes) {
  if (bytes.length >= 2 && bytes[0] === 0xff && bytes[1] === 0xfe) return new TextDecoder("utf-16le").decode(bytes.subarray(2));
  if (bytes.length >= 2 && bytes[0] === 0xfe && bytes[1] === 0xff) return new TextDecoder("utf-16be").decode(bytes.subarray(2));
  const start = bytes.length >= 3 && bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf ? 3 : 0;
  return new TextDecoder("utf-8", { fatal: true }).decode(bytes.subarray(start));
}

// The source mode a unit name selects; anything not listed is not a source the parser contract covers.
function modeOf(name) {
  const lower = name.toLowerCase();
  if (/\.d\.(ts|mts|cts)$/.test(lower) || /\.d\.[a-z0-9]+\.ts$/.test(lower)) return "dts";
  if (/\.(ts|mts|cts)$/.test(lower)) return "ts";
  if (/\.tsx$/.test(lower)) return "tsx";
  if (/\.(js|mjs|cjs)$/.test(lower)) return "js";
  if (/\.jsx$/.test(lower)) return "jsx";
  if (/\.json$/.test(lower)) return "json";
  return "other";
}

function walk(dir) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0))) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) walk(full);
    else if (entry.isFile()) test(full);
  }
}

function test(file) {
  const rel = path.relative(casesRoot, file).split(path.sep).join("/");
  const bytes = fs.readFileSync(file);
  const testSha = createHash("sha256").update(bytes).digest("hex");
  let text;
  try { text = decode(bytes); } catch { rows.push({ test: rel, testSha256: testSha, excluded: "undecodable" }); return; }
  const lines = text.split(/\r\n?|\n/);
  const units = [];
  let name = null, content = null, multi = false;
  for (const line of lines) {
    const match = optionLine.exec(line);
    if (match) {
      if (match[1].toLowerCase() !== "filename") continue;
      multi = true;
      if (name !== null) { units.push({ name, content: content ?? "" }); content = null; }
      name = match[2].trim();
    } else content = content === null ? line : content + "\n" + line;
  }
  units.push({ name: name ?? path.basename(file), content: content ?? "" });
  const seen = new Set();
  units.forEach((unit, index) => {
    const mode = modeOf(unit.name);
    // A unit name may be a rooted or relative path inside the test's virtual file system. It is
    // flattened with `~`, so no unit sits in a directory a corpus walker skips (node_modules, dist).
    let safe = unit.name.replace(/\\/g, "/").replace(/^[a-zA-Z]:/, "").split("/").filter(p => p && p !== "." && p !== "..").join("~") || "unit";
    while (seen.has(safe.toLowerCase())) safe = index + "-" + safe;
    seen.add(safe.toLowerCase());
    const row = { test: rel, testSha256: testSha, unit: unit.name, index, multi, mode };
    if (mode === "ts" || mode === "dts") {
      row.path = rel + "/" + safe;
      const target = path.join(unitsRoot, row.path);
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.writeFileSync(target, unit.content, "utf8");
      row.sha256 = createHash("sha256").update(unit.content, "utf8").digest("hex");
      row.bytes = Buffer.byteLength(unit.content, "utf8");
    } else row.excluded = "source mode " + mode;
    rows.push(row);
  });
}

for (const dir of dirs) walk(path.resolve(casesRoot, dir));
fs.writeFileSync(path.join(outDir, "units.jsonl"), rows.map(r => JSON.stringify(r)).join("\n") + "\n");
const count = {};
for (const r of rows) { const k = r.excluded ?? "included " + r.mode; count[k] = (count[k] ?? 0) + 1; }
console.log(JSON.stringify({ tests: new Set(rows.map(r => r.test)).size, units: rows.length, ...count }, null, 1));
