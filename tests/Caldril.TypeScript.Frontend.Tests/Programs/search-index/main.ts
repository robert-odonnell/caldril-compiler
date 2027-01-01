import { DOCUMENTS } from "./corpus.ts";
import { InvertedIndex } from "./inverted.ts";
import type { Ranking } from "./inverted.ts";
import { formatQuery, parseQuery, QueryError } from "./query.ts";
import { Searcher } from "./search.ts";
import { analyze, stem } from "./text.ts";

const index = new InvertedIndex();
for (const document of DOCUMENTS) {
  index.add(document);
}
const searcher = new Searcher(index);

function label(id: number): string {
  return `#${id} ${index.document(id).title}`;
}

console.log("-- analysis");
const words = ["ships", "shipped", "sailing", "stories", "falling", "tables", "quietly", "spring"];
console.log(`stems: ${words.map((word) => `${word}>${stem(word)}`).join(" ")}`);
const sample = index.document(8);
console.log(`${label(sample.id)}: ${analyze(sample.body).map((token) => `${token.term}@${token.position}`).join(" ")}`);
const statistics = index.statistics();
const postings = statistics.reduce((sum, row) => sum + row[1], 0);
const occurrences = statistics.reduce((sum, row) => sum + row[2], 0);
console.log(
  `${index.size} documents, ${index.termCount} terms, ${postings} postings, ${occurrences} occurrences,` +
    ` average length ${index.averageLength.toFixed(2)}`,
);
console.log(`most widespread: ${statistics.slice(0, 8).map(([term, spread, count]) => `${term} ${spread}/${count}`).join(", ")}`);

console.log("-- ranking: storm OR lantern OR light");
const ranked = parseQuery("storm OR lantern OR light");
const byFrequency = searcher.search(ranked, "tf-idf");
for (const [place, hit] of searcher.search(ranked, "bm25").entries()) {
  const other = byFrequency.findIndex((candidate) => candidate.id === hit.id);
  const weights = searcher.terms(ranked).map((term) => `${term} ${index.score(term, hit.id, "bm25").toFixed(3)}`);
  console.log(
    `${place + 1}. ${label(hit.id).padEnd(22)} bm25 ${hit.score.toFixed(3)} = ${weights.join(" + ")};` +
      ` tf-idf ${byFrequency[other].score.toFixed(3)}, place ${other + 1}`,
  );
}

console.log("-- queries");
function run(source: string, ranking: Ranking): void {
  const query = parseQuery(source);
  const hits = searcher.search(query, ranking);
  console.log(`${source}  =>  ${formatQuery(query)}`);
  const listed = hits.slice(0, 5).map((hit) => `#${hit.id} ${hit.score.toFixed(3)}`);
  console.log(`  ${hits.length} of ${index.size}: ${hits.length === 0 ? "no document matches" : listed.join(", ")}${hits.length > 5 ? ", ..." : ""}`);
  const best = hits.at(0);
  if (best !== undefined) {
    console.log(`  #${best.id}: ${searcher.snippet(best.id, searcher.terms(query), 3)}`);
  }
}
const queries = [
  "lighthouse AND (storm OR fog)",
  "storm NOT harbour",
  '"winter storm"',
  '"wreck on the reef" OR "low tide"',
  "light*",
  "sail* OR fish*",
  "(lamp OR lantern) NOT ship*",
  "boats harbour",
  "NOT (storm OR light* OR harbour OR boat*)",
  "whale AND lantern",
];
for (const source of queries) {
  run(source, "bm25");
}

console.log("-- query errors");
const broken = ["lighthouse AND", "(storm OR fog", "storm) fog", '"winter storm', "OR storm", "the AND storm", "fog & horn", "storm NOT", '"of the"', "()"];
for (const source of broken) {
  try {
    console.log(`${source} parsed as ${formatQuery(parseQuery(source))}`);
  } catch (error) {
    if (!(error instanceof QueryError)) {
      throw error;
    }
    console.log(`${source.padEnd(15)} at ${String(error.position).padStart(2)}: ${error.message}`);
  }
}
