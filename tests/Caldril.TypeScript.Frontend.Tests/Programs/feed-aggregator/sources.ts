import { retry } from "./budget.ts";
import type { Attempted, Meter, RetryPolicy } from "./budget.ts";
import { CursorError, RateLimitError, SourceError, TimeoutError, UnauthorizedError } from "./types.ts";
import type { FeedItem, Page, Result } from "./types.ts";
export interface Problem { readonly name: string; readonly message: string }

// What a source does to one request. A script lists them request by request; past its end
// every request is answered.
export type Fault =
  | { readonly kind: "none" }
  | { readonly kind: "timeout"; readonly after: number }
  | { readonly kind: "rate-limit"; readonly retryAfter: number }
  | { readonly kind: "denied" };

function unreachable(value: never): never {
  throw new Error("unhandled case");
}

export abstract class FeedSource {
  readonly name: string;
  protected readonly items: readonly FeedItem[];
  private readonly latency: number;
  private readonly script: readonly Fault[];
  private step = 0;

  constructor(name: string, latency: number, items: readonly FeedItem[], script: readonly Fault[]) {
    this.name = name;
    this.latency = latency;
    this.items = items;
    this.script = script;
  }

  // Charges the meter for one request and plays the next scripted fault, if any.
  protected request(meter: Meter): void {
    const fault: Fault = this.step < this.script.length ? this.script[this.step] : { kind: "none" };
    this.step++;
    switch (fault.kind) {
      case "none":
        meter.request(this.latency);
        return;
      case "timeout":
        meter.request(fault.after);
        throw new TimeoutError(this.name, fault.after);
      case "rate-limit":
        meter.request(this.latency);
        throw new RateLimitError(this.name, fault.retryAfter);
      case "denied":
        meter.request(this.latency);
        throw new UnauthorizedError(this.name);
      default:
        return unreachable(fault);
    }
  }

  // How many items the source holds: a cheap probe made before any page is asked for.
  async count(meter: Meter): Promise<number> {
    this.request(meter);
    return this.items.length;
  }

  abstract fetchPage(cursor: string | undefined, meter: Meter): Promise<Page>;
}

// Answers with everything at once, in whatever order it keeps its items.
export class SinglePageSource extends FeedSource {
  async fetchPage(cursor: string | undefined, meter: Meter): Promise<Page> {
    this.request(meter);
    if (cursor !== undefined) {
      throw new CursorError(this.name, cursor, "given to a source without pages");
    }
    return { items: this.items, next: undefined };
  }
}

// Answers `pageSize` items at a time. The cursor names the last item already seen.
export class PagedSource extends FeedSource {
  private readonly pageSize: number;

  constructor(name: string, latency: number, pageSize: number, items: readonly FeedItem[], script: readonly Fault[]) {
    super(name, latency, items, script);
    this.pageSize = pageSize;
  }

  async fetchPage(cursor: string | undefined, meter: Meter): Promise<Page> {
    this.request(meter);
    let start = 0;
    if (cursor !== undefined) {
      const seen = this.items.findIndex((item) => "after:" + item.id === cursor);
      if (seen < 0) {
        throw new CursorError(this.name, cursor, "names no item");
      }
      start = seen + 1;
    }
    const items = this.items.slice(start, start + this.pageSize);
    const end = start + items.length;
    const next = end < this.items.length ? "after:" + this.items[end - 1].id : undefined;
    return { items, next };
  }
}

export interface SourceReport {
  readonly source: string;
  readonly requests: number;
  readonly retries: number;
  readonly elapsed: number;
  readonly result: Result<readonly FeedItem[], Problem>;
}

// Follows the cursor chain: each page must arrive before the next can be asked for.
async function fetchAll(source: FeedSource, meter: Meter, policy: RetryPolicy): Promise<readonly FeedItem[]> {
  const announced = await retry(meter, policy, () => source.count(meter));
  const items: FeedItem[] = [];
  if (announced.value === 0) {
    return items;
  }
  let cursor: string | undefined = undefined;
  do {
    const page: Attempted<Page> = await retry(meter, policy, () => source.fetchPage(cursor, meter));
    items.push(...page.value.items);
    cursor = page.value.next;
  } while (cursor !== undefined);
  return items;
}

// Fetches one source against its own meter. A source's failure becomes a value; nothing a
// source can do makes this function throw a SourceError.
export async function fetchSource(source: FeedSource, meter: Meter, policy: RetryPolicy): Promise<SourceReport> {
  let result: Result<readonly FeedItem[], Problem>;
  try {
    result = { ok: true, value: await fetchAll(source, meter, policy) };
  } catch (error) {
    if (!(error instanceof SourceError)) {
      throw error;
    }
    result = { ok: false, error };
  }
  return { source: source.name, requests: meter.requests, retries: meter.retries, elapsed: meter.elapsed, result };
}
