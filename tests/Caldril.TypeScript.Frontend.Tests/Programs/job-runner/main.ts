import { fileNames, makeCounter, thumbnailJob, wordCount } from "./jobs.ts";
import type { Thumbnail } from "./jobs.ts";
import { mapLimit, pipeline, runAll, values } from "./runner.ts";
import type { Job, Outcome, RunReport } from "./runner.ts";

function describe(outcome: Outcome<Thumbnail>): string {
  switch (outcome.status) {
    case "done":
      return (
        outcome.name.padEnd(20) +
        String(outcome.value.width).padStart(4) +
        "x" +
        String(outcome.value.height).padEnd(4) +
        " checksum " +
        String(outcome.value.checksum).padStart(5) +
        " cost " +
        String(outcome.cost)
      );
    case "failed":
      return outcome.name.padEnd(20) + "FAILED: " + outcome.error;
    case "skipped":
      return outcome.name.padEnd(20) + "skipped: " + outcome.reason;
  }
}

function summarize<T>(report: RunReport<T>): string {
  const count = (status: Outcome<T>["status"]): number => report.outcomes.filter((o) => o.status === status).length;
  return (
    String(count("done")) +
    " done, " +
    String(count("failed")) +
    " failed, " +
    String(count("skipped")) +
    " skipped in " +
    String(report.batches) +
    " batches; " +
    String(report.sequentialTicks) +
    " ticks sequentially, " +
    String(report.parallelTicks) +
    " in parallel"
  );
}

async function main(): Promise<void> {
  const names = [...fileNames(), "missing.gif"];
  const jobs: Job<Thumbnail>[] = names.map((name) => thumbnailJob(name, 256));

  console.log("-- three at a time, keep going after failures");
  const report = await runAll(jobs, { concurrency: 3, stopOnFailure: false });
  for (const outcome of report.outcomes) {
    console.log(describe(outcome));
  }
  console.log(summarize(report));
  console.log("order kept: " + String(report.outcomes.every((outcome, index) => outcome.name === jobs.at(index)?.name)));

  console.log("-- two at a time, stop at the first failing batch");
  const strict = await runAll(jobs, { concurrency: 2, stopOnFailure: true });
  console.log(strict.outcomes.map((o) => o.status).join(" "));
  console.log(summarize(strict));

  console.log("-- concurrency changes the time, not the results");
  for (const concurrency of [1, 2, 4, 8]) {
    const run = await runAll(jobs, { concurrency, stopOnFailure: false });
    const checksum = values(run).reduce((total, thumb) => (total * 7 + thumb.checksum) % 1000003, 0);
    console.log(
      "concurrency " + String(concurrency) + ": " + String(run.batches) + " batches, " + String(run.parallelTicks) +
        " ticks, results digest " + String(checksum),
    );
  }

  console.log("-- widest thumbnails");
  const widest = values(report)
    .slice()
    .sort((a, b) => {
      const byArea = b.width * b.height - a.width * a.height;
      if (byArea !== 0) {
        return byArea;
      }
      return a.file < b.file ? -1 : a.file > b.file ? 1 : 0;
    })
    .slice(0, 3);
  for (const thumb of widest) {
    console.log(thumb.file + " " + String(thumb.width) + "x" + String(thumb.height));
  }

  console.log("-- mapLimit keeps the input order");
  const lines = [
    "the quick brown fox",
    "",
    "jumps over",
    "the   lazy   dog  ",
    "and keeps running until the end of the lane",
    "twice",
  ];
  const counts = await mapLimit(lines, 4, (line) => wordCount(line));
  console.log("words per line: " + counts.join(", ") + "; total " + String(counts.reduce((a, b) => a + b, 0)));
  const labelled = await mapLimit(lines, 2, async (line, index) => String(index + 1) + ":" + String(await wordCount(line)));
  console.log(labelled.join(" "));

  console.log("-- a pipeline of async stages");
  const result = await pipeline(
    [5, 3, 8, 1],
    [
      async (xs) => xs.map((x) => x * 2),
      async (xs) => [...xs].sort((a, b) => a - b),
      async (xs) => xs.filter((x) => x > 2),
      async (xs) => [...xs, xs.reduce((a, b) => a + b, 0)],
    ],
  );
  console.log(result.join(" "));

  console.log("-- shared state across awaited tasks");
  const counter = makeCounter();
  const increments = await Promise.all([1, 2, 3, 4, 5].map((n) => counter.increment(n)));
  console.log("counter " + String(counter.total) + " after " + String(increments.length) + " increments");
  const nothing = await runAll<number>([], { concurrency: 3, stopOnFailure: true });
  console.log("no jobs: " + summarize(nothing));
  try {
    await runAll(jobs, { concurrency: 0, stopOnFailure: false });
  } catch (error) {
    console.log("refused: " + (error instanceof RangeError ? error.message : "?"));
  }
}

await main();
