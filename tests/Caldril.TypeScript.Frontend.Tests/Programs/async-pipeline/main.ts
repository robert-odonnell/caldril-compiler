import { Pipeline, retry } from "./pipeline.ts";
import { analyse, fetchDocument, flakyFetch, tokenize, FetchError, type Analysis } from "./stages.ts";

const log: string[] = [];

const pipeline = Pipeline.start<number>()
  .then("fetch", async (id: number) => {
    log.push(`fetch ${id}`);
    return await fetchDocument(id);
  })
  .then("tokenize", tokenize)
  .then("analyse", async (input) => {
    const result = await analyse(input);
    log.push(`analysed ${result.title}`);
    return result;
  });

console.log(`stages: ${pipeline.stageNames.join(" -> ")}`);

const results: Analysis[] = [];
for (const id of [1, 2, 3]) {
  const result = await pipeline.execute(id);
  results.push(result);
  console.log(`#${result.id} ${result.title}: ${result.words} words, keywords ${result.keywords.join(", ")}`);
}
console.log(`log: ${log.join("; ")}`);

try {
  await pipeline.execute(7);
} catch (e) {
  if (e instanceof FetchError) {
    console.log(`pipeline failed for ${e.id}: ${e.message}`);
  }
}

const flaky = flakyFetch(2);
const recovered = await retry(3, async (attempt) => {
  console.log(`attempt ${attempt}`);
  return await flaky(2);
});
console.log(`recovered "${recovered.title}" after retries`);

try {
  await retry(2, async () => await flaky(3));
} catch (e) {
  console.log(`gave up: ${e instanceof Error ? e.message : "unknown"}`);
}

async function analyseAll(ids: number[]): Promise<Analysis[]> {
  const tasks = ids.map((id) => pipeline.execute(id));
  return await Promise.all(tasks);
}
const all = await analyseAll([3, 1, 2]);
console.log(`all at once: ${all.map((a) => a.title).join(", ")}`);
const totalWords = all.reduce((sum, a) => sum + a.words, 0);
console.log(`total words: ${totalWords}`);
