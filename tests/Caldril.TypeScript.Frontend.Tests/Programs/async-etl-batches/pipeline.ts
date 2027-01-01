import type { Checkpoint, CheckpointStore } from "./checkpoint.ts";
import { EtlError, SourceExhaustedError, Totals } from "./records.ts";
import type { EnrichedRow, RawRecord, Reject } from "./records.ts";
import { LoadStage } from "./sink.ts";
import type { Receipt, ScriptedSink } from "./sink.ts";
import { Chain, EnrichStage, ParseStage } from "./stages.ts";
import type { CustomerDirectory, Stage } from "./stages.ts";

// Raw text records served a page at a time; lines are numbered from 1 across pages.
export class PagedSource {
  readonly name: string;
  private readonly lines: readonly string[];
  private readonly pageSize: number;

  constructor(name: string, lines: readonly string[], pageSize: number) {
    this.name = name;
    this.lines = lines;
    this.pageSize = pageSize;
  }

  get pages(): number {
    return Math.ceil(this.lines.length / this.pageSize);
  }

  // The page's records, and whether it is the last page.
  async fetch(page: number): Promise<[RawRecord[], boolean]> {
    if (page < 1 || page > this.pages) {
      throw new SourceExhaustedError(this.name, page, this.pages);
    }
    const start = (page - 1) * this.pageSize;
    const texts = this.lines.slice(start, start + this.pageSize);
    return [texts.map((text, offset) => ({ line: start + offset + 1, text })), page === this.pages];
  }
}

export interface Partition {
  readonly name: string;
  readonly source: PagedSource;
  readonly sink: ScriptedSink<EnrichedRow>;
  readonly checkpoints: CheckpointStore;
  // Rejected rows, kept across runs; a page's rejects are added when the page commits.
  readonly quarantine: Reject[];
  readonly batchSize: number;
  readonly maxAttempts: number;
}

export interface RunReport {
  readonly partition: string;
  readonly firstPage: number;
  readonly pages: number;
  // What this run committed, and everything committed so far.
  readonly run: Totals;
  readonly committed: Totals;
  readonly replayed: number;
  readonly retries: number;
  readonly lookups: number;
  readonly cacheHits: number;
}

export type PartitionOutcome =
  | { readonly kind: "completed"; readonly report: RunReport }
  | { readonly kind: "failed"; readonly report: RunReport; readonly error: { readonly name: string; readonly message: string } };

// Runs one partition from its checkpoint to the end of its source. A page is committed
// (totals, quarantine, checkpoint) only when every one of its rows is settled, so a run
// that stops in the middle of a page leaves the checkpoint before that page.
export async function runPartition(partition: Partition, directory: CustomerDirectory): Promise<PartitionOutcome> {
  const enrich = new EnrichStage(directory);
  const load = new LoadStage(partition.sink, partition.batchSize, partition.maxAttempts);
  const stages: Stage<RawRecord, Receipt> = new Chain(new Chain(new ParseStage(), enrich), load);
  let position: Checkpoint = { nextPage: 1, done: false, totals: new Totals() };
  let firstPage = 1;
  let pages = 0;
  let run = new Totals();
  let replayed = 0;
  const report = (): RunReport => {
    const counters = { retries: load.retries, lookups: enrich.lookups, cacheHits: enrich.cacheHits };
    return { partition: partition.name, firstPage, pages, run, committed: position.totals, replayed, ...counters };
  };
  try {
    position = (await partition.checkpoints.load()) ?? position;
    firstPage = position.nextPage;
    while (!position.done) {
      const [records, last] = await partition.source.fetch(position.nextPage);
      const output = await stages.run(records);
      const invalid = output.rejected.filter((reject) => reject.cause !== "duplicate");
      const duplicates = output.rejected.length - invalid.length;
      const delta = new Totals(records.length, output.passed.length, invalid.length, duplicates);
      const next = { nextPage: position.nextPage + 1, done: last, totals: position.totals.plus(delta) };
      await partition.checkpoints.save(next);
      partition.quarantine.push(...invalid.sort((a, b) => a.line - b.line));
      position = next;
      pages++;
      run = run.plus(delta);
      replayed += output.passed.filter((receipt) => receipt.replayed).length;
    }
    return { kind: "completed", report: report() };
  } catch (error) {
    if (error instanceof EtlError) {
      return { kind: "failed", report: report(), error };
    }
    throw error;
  }
}
