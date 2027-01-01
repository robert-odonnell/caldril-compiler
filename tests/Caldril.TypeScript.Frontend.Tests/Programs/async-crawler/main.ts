import { Crawler } from "./crawler.ts";
import type { CrawlOptions, CrawlReport } from "./crawler.ts";
import { describe, digest } from "./report.ts";
import { demoSite } from "./site.ts";
import { formatUrl, parseUrl, resolveLink } from "./url.ts";

const site = demoSite();
const seed = "http://a.test/";

// Every crawl has its own crawler; a host takes `budget` requests in each window of four ticks.
function crawl(concurrency: number, budget: number = 2): Promise<CrawlReport> {
  const options: CrawlOptions = { concurrency, maxAttempts: 3, maxRedirects: 4, budget, window: 4 };
  return new Crawler(site, options).crawl(seed);
}

console.log("-- links resolved against http://a.test/docs/guide/setup");
const base = parseUrl("http://a.test/docs/guide/setup");
if (base !== undefined) {
  const hrefs = ["../intro", "./x/../y/", "/blog/1?page=2#c", "http://b.test", "/docs//guide/./setup", "#top", "ftp://x/y"];
  for (const href of hrefs) {
    const target = resolveLink(base, href);
    console.log(`  ${href.padEnd(21)} ${target === undefined ? "(no page)" : formatUrl(target)}`);
  }
}

console.log("-- the crawl with four fetches in flight");
const report = await crawl(4);
const lines = describe(report);
for (const line of lines) {
  console.log(line);
}
const batchCounts = report.levels.map((level) => level.batches).join(" ");
const endTicks = report.levels.map((level) => level.endedAt).join(" ");
console.log(`  batches at each depth: ${batchCounts}; the clock when each depth was done: ${endTicks}`);

console.log("-- the same crawl at other concurrency limits, and with a larger budget per host");
const digests = new Set<string>([digest(lines)]);
const runs: [number, number][] = [[1, 2], [2, 2], [4, 2], [8, 2], [8, 6]];
for (const [concurrency, budget] of runs) {
  const other = await crawl(concurrency, budget);
  const batches = other.levels.reduce((sum, level) => sum + level.batches, 0);
  const fingerprint = digest(describe(other));
  digests.add(fingerprint);
  console.log(
    `  limit ${concurrency}, budget ${budget}: ${other.ticks} ticks, ${batches} batches, ${other.budgetWaits} waits for budget, ` +
      `${other.requests} requests, digest ${fingerprint}`,
  );
}
console.log(`one digest for the sequential crawl and every concurrent one: ${digests.size === 1}`);
