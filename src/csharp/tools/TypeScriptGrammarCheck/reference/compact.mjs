// Stream full/enriched runs to a small corpus summary for the browser.
// Evidence counts and findings survive; source and full trees do not.
import path from "node:path";
import fs from "node:fs";
import readline from "node:readline";
export function compactFile(f) {
  const ruleHits = f.evidence?.ruleHits ?? {};
  if (!f.evidence?.ruleHits)
    for (const n of f.nodes ?? [])
      if (n.category === "node") ruleHits[n.kind] = (ruleHits[n.kind] ?? 0) + 1;
  const kindHits = f.elaboration?.kindHits ?? {};
  if (!f.elaboration?.kindHits)
    for (const n of f.elaboration?.nodes ?? [])
      kindHits[n.kind] = (kindHits[n.kind] ?? 0) + 1;
  return {
    ...f,
    source: null,
    nodes: [],
    tokens: [],
    observations: [],
    capture: "summary",
    evidence: {
      ...f.evidence,
      ruleHits,
      nodeCount: f.evidence?.nodeCount ?? f.nodes.length,
      retainedObservations: 0,
      traceTruncated: (f.evidence?.observationCount ?? 0) > 0,
    },
    ...(f.reference
      ? { reference: { ...f.reference, nodes: [], treeRetained: false } }
      : {}),
    ...(f.elaboration
      ? {
          elaboration: {
            ...f.elaboration,
            nodes: [],
            kindHits,
            treeRetained: false,
          },
        }
      : {}),
  };
}
if (
  process.argv[1] &&
  import.meta.url === new URL("file://" + path.resolve(process.argv[1])).href
) {
  const [input, output] = process.argv.slice(2);
  if (!input || !output || path.resolve(input) === path.resolve(output))
    throw Error("Usage: node oracle/compact.mjs input.jsonl summary.jsonl");
  const out = fs.createWriteStream(output);
  let first = true;
  for await (const line of readline.createInterface({
    input: fs.createReadStream(input),
    crlfDelay: Infinity,
  })) {
    if (!line.trim()) continue;
    let r = JSON.parse(line);
    if (first) {
      if (r.schema !== "rdpg-inspector/v1")
        throw Error("Expected inspector run");
      first = false;
      r.capabilities.capture = "summary";
    } else r = compactFile(r);
    if (!out.write(JSON.stringify(r) + "\n"))
      await new Promise((resolve) => out.once("drain", resolve));
  }
  await new Promise((resolve) => out.end(resolve));
}
