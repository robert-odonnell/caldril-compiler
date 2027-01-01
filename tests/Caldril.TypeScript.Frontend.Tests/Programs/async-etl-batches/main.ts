import { CheckpointStore, seal } from "./checkpoint.ts";
import { PagedSource, runPartition } from "./pipeline.ts";
import type { Partition, PartitionOutcome } from "./pipeline.ts";
import { Totals } from "./records.ts";
import type { EnrichedRow } from "./records.ts";
import { ScriptedSink } from "./sink.ts";
import type { FailureStep } from "./sink.ts";
import { CustomerDirectory } from "./stages.ts";

// Records are "order id|customer|sku|quantity|unit price".
const WEB_ORDERS = [
  "O-1001|C-01|KBD-104|1|49.90", "O-1002|C-02|MSE-220|2|19.50", "O-1003|C-01|CBL-003|5|3.25",
  "O-1004|C-03|MON-270|1|229.00", "O-1005|C-02|KBD-104|two|49.90", "O-1006|C-04|HUB-007|1|34.00",
  "O-1002|C-02|MSE-220|2|19.50", "O-1008|C-09|MSE-220|1|19.50", "O-1009|C-03|CBL-003|10|3.25",
  "O-1010|C-01|MON-270|1|229.0", "O-1011|C-04|KBD-104|3|49.90", "O-1012|C-02|HUB-007|2|34.00",
  "O-1013|C-01|MSE-220", "O-1014|C-03|MSE-220|4|19.50",
];
const RETAIL_ORDERS = [
  "O-2001|C-05|KBD-104|1|49.90", "O-2002|C-06|MSE-220|1|19.50", "O-2003|C-05|CBL-003|2|3.25",
  "O-2004|C-07|HUB-007|1|34.00", "O-2005|C-06|MON-270|1|229.00", "O-2006|C-05|MSE-220|3|19.50",
  "O-2007|C-07|KBD-104|0|49.90", "O-2008|C-06|CBL-003|4|3.25", "O-2009|C-05|HUB-007|1|34.00",
  "O-2010|C-07|MON-270|2|229.00", "O-2011|C-06|KBD-104|1|49.90", "O-2012|C-05|MSE-220|1|19.50",
  "X-2013|C-07|CBL-003|1|3.25", "O-2014|C-06|HUB-007|2|34.00", "O-2015|C-07|MSE-220|1|19.50",
  "O-2003|C-05|CBL-003|2|3.25", "O-2017|C-08|KBD-104|1|49.90",
];
const PARTNER_ORDERS = [
  "  O-3001 | C-10 | MON-270 | 1 | 229.00  ", "O-3002|C-10|KBD-104|2|49.90", "O-3003|C-11|kbd-104|1|49.90",
  "O-3004|C-11|MSE-220|6|19.50", "", "O-3006|C-10|CBL-003|12|3.25",
  "O-3007|C-12|HUB-007|1|34.00", "O-3008|C-12|HUB-007|1|34.00", "O-3009|C-11|MON-270|1|229,00",
];

// The web sink throttles two rows of its first call and one of them again. The retail
// sink keeps one row of its fifth call back and is then down for two calls.
const WEB_FAILURES: FailureStep[] = [{ call: 1, refuses: [0, 2] }, { call: 2, refuses: [1] }];
const RETAIL_FAILURES: FailureStep[] = [{ call: 5, refuses: [1] }, { call: 6, refuses: "all" }, { call: 7, refuses: "all" }];

const directory = new CustomerDirectory(new Map([
  ["C-01", "north"], ["C-02", "south"], ["C-03", "west"], ["C-04", "north"], ["C-05", "south"],
  ["C-06", "west"], ["C-07", "north"], ["C-08", "south"], ["C-10", "west"], ["C-11", "north"],
]));

function feed(name: string, lines: readonly string[], pageSize: number, batchSize: number, failures: readonly FailureStep[]): Partition {
  return {
    name,
    source: new PagedSource(name, lines, pageSize),
    sink: new ScriptedSink<EnrichedRow>(name, (row) => row.id, failures),
    checkpoints: new CheckpointStore(name),
    quarantine: [],
    batchSize,
    maxAttempts: 3,
  };
}

function describe(outcome: PartitionOutcome): string {
  const report = outcome.report;
  const pages = report.pages === 0 ? "no pages" : `pages ${report.firstPage}-${report.firstPage + report.pages - 1}`;
  const work = `sink retries ${report.retries}, customer lookups ${report.lookups}, cache hits ${report.cacheHits}`;
  const ending = outcome.kind === "failed" ? `\n  ${outcome.error.name}: ${outcome.error.message}` : "";
  return `${report.partition.padEnd(8)}${outcome.kind.padEnd(10)}${pages}: ${report.run}\n  ${work}${ending}`;
}

function printQuarantine(partition: Partition, from: number): void {
  for (const reject of partition.quarantine.slice(from)) {
    console.log(`  ${partition.name}:${reject.line} [${reject.stage}] ${reject.reason}`);
  }
}

// Runs a partition whose checkpoint was replaced by the given text, and says how it ended.
async function runFrom(label: string, partition: Partition, text: string): Promise<void> {
  const kept = partition.checkpoints.raw;
  partition.checkpoints.overwrite(text);
  const outcome = await runPartition(partition, directory);
  partition.checkpoints.overwrite(kept);
  const ending = outcome.kind === "failed" ? `${outcome.error.name}: ${outcome.error.message}` : "accepted";
  console.log(`${label}: ${ending}`);
}

const web = feed("web", WEB_ORDERS, 4, 3, WEB_FAILURES);
const retail = feed("retail", RETAIL_ORDERS, 5, 3, RETAIL_FAILURES);
const partner = feed("partner", PARTNER_ORDERS, 3, 2, []);
const partitions = [web, retail, partner];

console.log("-- three feeds joined with Promise.all, reported in the order given");
const outcomes = await Promise.all(partitions.map((partition) => runPartition(partition, directory)));
for (const outcome of outcomes) {
  console.log(describe(outcome));
}
console.log("-- quarantine: feed:line [stage] reason");
for (const partition of partitions) {
  printQuarantine(partition, 0);
}

console.log("-- retail after the outage");
const held = retail.sink.rows().length;
console.log(`checkpoint: ${retail.checkpoints.raw}`);
console.log(`sink holds ${held} rows, ${held - outcomes[1].report.committed.loaded} of them from the page that did not commit`);

console.log("-- retail resumed from its checkpoint");
const quarantinedBefore = retail.quarantine.length;
const resumed = await runPartition(retail, directory);
console.log(describe(resumed));
printQuarantine(retail, quarantinedBefore);
console.log(`rows found in the sink from the interrupted run and not written again: ${resumed.report.replayed}`);
console.log(`checkpoint: ${retail.checkpoints.raw}`);

console.log("-- reconciliation: committed totals against what the sinks hold");
const finals = [outcomes[0], resumed, outcomes[2]];
let grand = new Totals();
let sinkRows = 0;
let sinkWrites = 0;
partitions.forEach((partition, index) => {
  const totals = finals[index].report.committed;
  grand = grand.plus(totals);
  const rows = partition.sink.rows().length;
  sinkRows += rows;
  sinkWrites += partition.sink.writes;
  const stored = `sink rows ${rows} writes ${partition.sink.writes}`;
  console.log(`${partition.name.padEnd(8)}${totals} | ${stored} | balanced ${totals.balanced}`);
});
console.log(`all     ${grand} | sink rows ${sinkRows} writes ${sinkWrites}`);
console.log(`read = loaded + quarantined + duplicates: ${grand.balanced}`);
console.log(`every loaded row is in a sink and was written once: ${sinkRows === grand.loaded && sinkWrites === grand.loaded}`);

console.log("-- loaded revenue by region");
const revenue = new Map<string, [number, number]>();
for (const partition of partitions) {
  for (const row of partition.sink.rows()) {
    const [rows, cents] = revenue.get(row.region) ?? [0, 0];
    revenue.set(row.region, [rows + 1, cents + row.totalCents]);
  }
}
let revenueCents = 0;
for (const region of [...revenue.keys()].sort()) {
  const [rows, cents] = revenue.get(region) ?? [0, 0];
  revenueCents += cents;
  console.log(`${region.padEnd(6)}${String(rows).padStart(3)} rows ${(cents / 100).toFixed(2).padStart(9)}`);
}
console.log(`total ${String(grand.loaded).padStart(3)} rows ${(revenueCents / 100).toFixed(2).padStart(9)}`);

console.log("-- a finished feed run again");
const callsBefore = web.sink.calls;
console.log(describe(await runPartition(web, directory)));
console.log(`new sink calls: ${web.sink.calls - callsBefore}`);

console.log("-- checkpoints that are refused, and a source read past its end");
const good = web.checkpoints.raw;
await runFrom("digit changed", web, good.replace("loaded=9", "loaded=8"));
await runFrom("cut short", web, good.slice(0, good.indexOf(" sum=")));
await runFrom("a field left out", web, seal("etl1 page=2 done=0 read=4 loaded=4 duplicates=0"));
await runFrom("left by a longer source", partner, seal("etl1 page=9 done=0 read=0 loaded=0 quarantined=0 duplicates=0"));
console.log(`sink writes afterwards: web ${web.sink.writes}, partner ${partner.sink.writes}`);
