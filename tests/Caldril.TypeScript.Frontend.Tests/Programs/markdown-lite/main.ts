import { parseBlocks, renderBlocks, tableOfContents } from "./blocks.ts";
import { renderInline } from "./inline.ts";

const document = `# Caldril notes

Caldril is a *small* language with a **deterministic** VM.
It runs the same programs natively and in the browser.

## Getting started

1. Install the toolchain
2. Run \`rl run vm.build\`
3. Read [the spec](spec/README.md)

## Rules

- Safe by default
- Native = WASM, *always*
- No hidden rules & no <surprises>

> Determinism and correctness come
> before speed and cleverness.

---

### Example

\`\`\`ts
const x = 1 < 2 && "a" !== "b";
console.log(x);
\`\`\`

Unclosed *emphasis and \`code stay as text.
`;

const blocks = parseBlocks(document);
console.log(`${blocks.length} blocks`);
console.log(renderBlocks(blocks));
console.log("contents:");
for (const entry of tableOfContents(blocks)) {
  console.log(entry);
}
for (const sample of ["**bold *and* nested**", "[**link**](a?b=1&c=2)", "a * b * c", "`x` and `y`"]) {
  console.log(`${sample} => ${renderInline(sample)}`);
}
