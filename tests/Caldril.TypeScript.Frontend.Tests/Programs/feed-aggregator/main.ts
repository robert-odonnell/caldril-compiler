import { Meter, retry } from "./budget.ts";
import type { Budget, RetryPolicy } from "./budget.ts";
import { buildSources } from "./feeds.ts";
import { countBySource, dedupe, digest, inTimeOrder, mergeByTime, tagCounts } from "./merge.ts";
import { fetchSource, SinglePageSource } from "./sources.ts";
import type { Fault, SourceReport } from "./sources.ts";
import { SourceError } from "./types.ts";
import type { FeedItem, Page } from "./types.ts";

const POLICY: RetryPolicy = { attempts: 3, backoff: 50 };
const GENEROUS: Budget = { requests: 8, time: 1000 };
const TIGHT: Budget = { requests: 4, time: 300 };

async function fetchEvery(together: boolean, budget: Budget): Promise<SourceReport[]> {
  const sources = buildSources();
  if (together) {
    // Every source starts at once. Each has its own meter, and its failure comes back as a value.
    return await Promise.all(sources.map((source) => fetchSource(source, new Meter(source.name, budget), POLICY)));
  }
  const reports: SourceReport[] = [];
  for (const source of sources) {
    reports.push(await fetchSource(source, new Meter(source.name, budget), POLICY));
  }
  return reports;
}

interface Timeline {
  readonly fetched: number;
  readonly answered: number;
  readonly reordered: readonly string[];
  readonly unique: readonly FeedItem[];
  readonly dropped: readonly FeedItem[];
  readonly digest: string;
}

function buildTimeline(reports: readonly SourceReport[]): Timeline {
  const feeds: (readonly FeedItem[])[] = [];
  const reordered: string[] = [];
  let fetched = 0;
  for (const report of reports) {
    if (report.result.ok) {
      const items = report.result.value;
      fetched += items.length;
      if (inTimeOrder(items)) {
        feeds.push(items);
      } else {
        reordered.push(report.source);
        feeds.push([...items].sort((a, b) => a.timestamp - b.timestamp));
      }
    }
  }
  const { unique, dropped } = dedupe(mergeByTime(feeds));
  return { fetched, answered: feeds.length, reordered, unique, dropped, digest: digest(unique) };
}

function column(value: number): string {
  return String(value).padStart(6);
}

function printTable(reports: readonly SourceReport[], timeline: Timeline): void {
  const kept = countBySource(timeline.unique);
  console.log("source   state    req retry    ms items  kept  note");
  for (const report of reports) {
    const result = report.result;
    const counts = column(report.requests) + column(report.retries) + column(report.elapsed);
    if (result.ok) {
      const note = timeline.reordered.includes(report.source) ? "  arrived out of order, sorted" : "";
      const line = counts + column(result.value.length) + column(kept.get(report.source) ?? 0) + note;
      console.log(`${report.source.padEnd(9)}ok    ${line}`);
    } else {
      const reason = `${result.error.name}: ${result.error.message}`;
      console.log(`${report.source.padEnd(9)}failed${counts}     -     -  ${reason}`);
    }
  }
  console.log(
    `fetched ${timeline.fetched} items from ${timeline.answered} of ${reports.length} sources: ` +
      `${timeline.unique.length} unique, ${timeline.dropped.length} dropped as duplicates; digest ${timeline.digest}`,
  );
}

function sameReports(a: readonly SourceReport[], b: readonly SourceReport[]): boolean {
  const line = (report: SourceReport): string =>
    `${report.source} ${report.requests} ${report.retries} ${report.elapsed} ${report.result.ok}`;
  return a.map(line).join("|") === b.map(line).join("|");
}

async function attemptLine<T extends Page | number>(
  label: string,
  meter: Meter,
  operation: () => Promise<T>,
  show: (value: T) => string,
): Promise<string> {
  const cost = (): string => `${meter.requests} sent, ${meter.retries} retried, ${meter.elapsed} ms`;
  try {
    const attempted = await retry(meter, POLICY, operation);
    return `${label}: ${show(attempted.value)} on attempt ${attempted.attempts} (${cost()})`;
  } catch (error) {
    if (!(error instanceof SourceError)) {
      throw error;
    }
    return `${label}: ${error.name}: ${error.message} (${cost()})`;
  }
}

// A probe of an empty source that plays the given faults first.
async function countLine(label: string, faults: readonly Fault[]): Promise<string> {
  const source = new SinglePageSource("probe", 100, [], faults);
  const meter = new Meter("probe", GENEROUS);
  return await attemptLine(label, meter, () => source.count(meter), (count) => String(count));
}

function showPage(page: Page): string {
  const ids = page.items.map((item) => item.id).join(" ");
  return `[${ids}] next ${page.next ?? "none"}`;
}

async function main(): Promise<void> {
  console.log("-- all sources together, budget 8 requests and 1000 ms each");
  const reports = await fetchEvery(true, GENEROUS);
  const timeline = buildTimeline(reports);
  printTable(reports, timeline);
  const first = new Map(timeline.unique.map((item): [string, FeedItem] => [item.id, item]));
  for (const copy of timeline.dropped) {
    const original = first.get(copy.id);
    const kept = original === undefined ? "nothing" : `${original.source} at ${original.timestamp}`;
    console.log(`  duplicate ${copy.id} from ${copy.source} at ${copy.timestamp}, kept ${kept}`);
  }
  const times = timeline.unique.map((item) => item.timestamp);
  console.log(`in time order: ${inTimeOrder(timeline.unique)}; from ${Math.min(...times)} to ${Math.max(...times)}`);
  console.log("tags: " + tagCounts(timeline.unique).map(([tag, count]) => `${tag} ${count}`).join(", "));
  console.log("timeline from 1040 to 1062:");
  for (const item of timeline.unique.filter((entry) => entry.timestamp >= 1040 && entry.timestamp <= 1062)) {
    console.log(`  ${item.timestamp} ${item.source.padEnd(7)} ${item.id.padEnd(3)} ${item.title}`);
  }

  console.log("-- one source after another, same budget");
  const sequential = await fetchEvery(false, GENEROUS);
  const sameDigest = buildTimeline(sequential).digest === timeline.digest;
  console.log(`same reports: ${sameReports(reports, sequential)}; same digest: ${sameDigest}`);
  const slowest = reports.reduce((worst, report) => (report.elapsed > worst.elapsed ? report : worst));
  const sum = reports.reduce((all, report) => all + report.elapsed, 0);
  console.log(`simulated time: ${slowest.elapsed} ms together (slowest: ${slowest.source}), ${sum} ms one by one`);

  console.log("-- all sources together, budget 4 requests and 300 ms each");
  const starved = await fetchEvery(true, TIGHT);
  printTable(starved, buildTimeline(starved));

  console.log("-- cursors");
  const sources = buildSources();
  const wire = sources[0];
  const blog = sources[1];
  const meter = new Meter("cursors", GENEROUS);
  const cursors: (string | undefined)[] = [undefined, "after:w6", "after:w8", "after:x9"];
  for (const cursor of cursors) {
    const label = `wire ${cursor ?? "from the start"}`;
    console.log(await attemptLine(label, meter, () => wire.fetchPage(cursor, meter), showPage));
  }
  console.log(await attemptLine("blog after:b1", meter, () => blog.fetchPage("after:b1", meter), showPage));

  console.log("-- the retry wrapper, at most 3 attempts");
  const timeout: Fault = { kind: "timeout", after: 150 };
  console.log(await countLine("count after two timeouts", [timeout, timeout]));
  console.log(await countLine("count behind three timeouts", [timeout, timeout, timeout]));
  console.log(await countLine("count after a rate limit", [{ kind: "rate-limit", retryAfter: 400 }]));
  console.log(await countLine("count of a locked source", [{ kind: "denied" }]));
}

await main();
