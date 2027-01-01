import { applyEdits, diffLines, invert, statistics } from "./diff.ts";
import { formatUnified, sideBySide, toHunks } from "./hunks.ts";

const before = [
  "# Sourdough",
  "",
  "Makes one loaf.",
  "",
  "## Ingredients",
  "- 500 g strong flour",
  "- 350 g water",
  "- 100 g starter",
  "- 10 g salt",
  "",
  "## Method",
  "1. Mix flour and water; rest 30 minutes.",
  "2. Add starter and salt.",
  "3. Fold every 30 minutes for 2 hours.",
  "4. Shape and prove overnight in the fridge.",
  "5. Bake at 230 C for 40 minutes.",
  "",
  "## Notes",
  "Keeps for three days.",
];

const after = [
  "# Sourdough",
  "",
  "Makes one large loaf.",
  "",
  "## Ingredients",
  "- 450 g strong flour",
  "- 50 g wholemeal flour",
  "- 350 g water",
  "- 100 g starter",
  "- 10 g salt",
  "",
  "## Method",
  "1. Mix flour and water; rest 30 minutes.",
  "2. Add starter and salt.",
  "3. Fold every 30 minutes for 2 hours.",
  "4. Shape and prove overnight in the fridge.",
  "5. Bake in a lidded pot at 230 C for 25 minutes.",
  "6. Remove the lid and bake 15 minutes more.",
  "",
  "## Notes",
  "Keeps for three days.",
];

function sameLines(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((line, index) => line === b[index]);
}

const edits = diffLines(before, after);
const stats = statistics(edits);
console.log(
  "kept " +
    String(stats.kept) +
    ", inserted " +
    String(stats.inserted) +
    ", deleted " +
    String(stats.deleted) +
    ", similarity " +
    stats.similarity.toFixed(3),
);

const hunks = toHunks(edits, 1);
for (const line of formatUnified("recipe.md", "recipe.md (revised)", hunks)) {
  console.log(line);
}
console.log("hunks with 3 lines of context: " + String(toHunks(edits, 3).length));
console.log("hunks with 0 lines of context: " + String(toHunks(edits, 0).length));

console.log("patch applies: " + String(sameLines(applyEdits(before, edits), after)));
console.log("reverse patch applies: " + String(sameLines(applyEdits(after, invert(edits)), before)));
try {
  applyEdits(after, edits);
  console.log("patch applied to the wrong file");
} catch (error) {
  console.log("wrong file: " + (error instanceof Error ? error.message : "unknown"));
}

console.log("-- side by side");
const small = diffLines(
  ["alpha", "beta", "gamma", "delta", "a rather long closing line"],
  ["alpha", "gamma", "delta", "epsilon", "a rather long closing line"],
);
for (const line of sideBySide(small, 12)) {
  console.log(line);
}

console.log("-- edge cases");
const cases: [string, string[], string[]][] = [
  ["identical", ["a", "b"], ["a", "b"]],
  ["both empty", [], []],
  ["from empty", [], ["a", "b"]],
  ["to empty", ["a", "b"], []],
  ["all replaced", ["a", "b", "c"], ["x", "y"]],
  ["swap", ["a", "b"], ["b", "a"]],
  ["repeated", ["a", "a", "b", "a"], ["a", "b", "a", "a"]],
];
for (const [name, from, to] of cases) {
  const result = diffLines(from, to);
  const script = result.map((e) => (e.kind === "keep" ? "=" : e.kind === "insert" ? "+" : "-") + e.text).join(" ");
  const s = statistics(result);
  console.log(
    name.padEnd(12) +
      " [" +
      script +
      "] hunks " +
      String(toHunks(result, 1).length) +
      ", similarity " +
      s.similarity.toFixed(2) +
      ", round trip " +
      String(sameLines(applyEdits(from, result), to)),
  );
}
const single = toHunks(diffLines([], ["only"]), 2);
console.log(formatUnified("empty", "one-line", single).join(" / "));
const removal = toHunks(diffLines(["first", "second"], ["second"]), 0);
console.log(formatUnified("two", "one", removal).join(" / "));
