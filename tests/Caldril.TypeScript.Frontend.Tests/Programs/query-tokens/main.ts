import { tokenize } from "./lexer.ts";

const searches = [
  'title:"red kite" (tag:birds)',
  '  "say \\"hello\\"" OR ""',
  "north-east\t2026",
  '"open phrase',
  '"last slash\\',
];

for (const search of searches) {
  console.log(`query ${search}`);
  try {
    const tokens = tokenize(search);
    for (const { kind, value, column } of tokens) {
      console.log(`${column} ${kind} [${value}]`);
    }
    const terms = tokens.filter(token => token.kind !== "separator");
    console.log(`search terms: ${terms.length}`);
  } catch (error) {
    if (!(error instanceof Error)) {
      throw error;
    }
    console.log(error.message);
  }
}
