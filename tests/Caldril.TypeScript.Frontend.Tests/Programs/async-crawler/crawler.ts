import { HttpError } from "./site.ts";
import type { Site } from "./site.ts";
import { extractLinks, formatUrl, parseRobots, parseUrl, resolveLink } from "./url.ts";
import type { Url } from "./url.ts";

export interface CrawlOptions {
  readonly concurrency: number; // the most fetches in flight together
  readonly maxAttempts: number; // tries of a URL that answers 5xx
  readonly maxRedirects: number; // the longest redirect chain that is followed
  readonly budget: number; // requests a host accepts in one window
  readonly window: number; // the length of a window in ticks
}

interface Job {
  readonly key: string;
  readonly url: Url;
  readonly attempt: number;
  readonly hops: readonly string[]; // the redirects that led here, first one first
}

// What one fetch found out. A fetch touches nothing but its own job, so fetches may run together.
type FetchResult =
  | { readonly kind: "page"; readonly ticks: number; readonly links: readonly string[]; readonly ignored: number }
  | { readonly kind: "redirect"; readonly ticks: number; readonly target: string | undefined }
  | { readonly kind: "failed"; readonly ticks: number; readonly status: number };

interface RulesResult {
  readonly host: string;
  readonly ticks: number;
  readonly prefixes: readonly string[];
}

export interface Finding {
  readonly url: string;
  readonly detail: string;
  readonly referrers: readonly string[];
}

export interface Level {
  readonly pages: readonly string[];
  readonly batches: number;
  readonly endedAt: number;
}

export interface CrawlReport {
  readonly levels: readonly Level[];
  readonly broken: readonly Finding[];
  readonly excluded: readonly Finding[];
  readonly redirects: ReadonlyMap<string, string>;
  readonly requests: number;
  readonly retries: number;
  readonly ignoredLinks: number;
  readonly ticks: number;
  readonly budgetWaits: number;
}

// At most `limit` requests per host in each window of the simulated clock.
class HostBudget {
  private readonly limit: number;
  private readonly window: number;
  private readonly used = new Map<string, number>();
  private current = 0;

  constructor(limit: number, window: number) {
    this.limit = limit;
    this.window = window;
  }

  take(host: string, now: number): boolean {
    const index = Math.floor(now / this.window);
    if (index !== this.current) {
      this.current = index;
      this.used.clear();
    }
    const used = this.used.get(host) ?? 0;
    if (used >= this.limit) return false;
    this.used.set(host, used + 1);
    return true;
  }

  nextWindow(now: number): number {
    return (Math.floor(now / this.window) + 1) * this.window;
  }
}

function sorted(values: ReadonlySet<string>): string[] {
  return [...values].sort();
}

// One crawl from one seed: make a crawler, call crawl once.
export class Crawler {
  private readonly site: Site;
  private readonly options: CrawlOptions;
  private readonly budget: HostBudget;
  private readonly rules = new Map<string, readonly string[]>();
  private readonly seen = new Set<string>();
  private readonly referrers = new Map<string, Set<string>>();
  private readonly redirects = new Map<string, string>();
  private readonly broken = new Map<string, string>();
  private readonly excluded = new Map<string, string>();
  private clock = 0;
  private requests = 0;
  private retries = 0;
  private ignoredLinks = 0;
  private budgetWaits = 0;

  constructor(site: Site, options: CrawlOptions) {
    this.site = site;
    this.options = options;
    this.budget = new HostBudget(options.budget, options.window);
  }

  // Breadth first: the pages of one depth are fetched before any link found on them is.
  async crawl(seed: string): Promise<CrawlReport> {
    const levels: Level[] = [];
    let frontier = [this.job(seed, [])];
    this.seen.add(seed);
    while (frontier.length > 0) {
      const found = new Set<string>();
      levels.push(await this.crawlLevel(frontier, found));
      frontier = [];
      for (const key of sorted(found)) {
        if (this.seen.has(key)) continue;
        this.seen.add(key);
        frontier.push(this.job(key, []));
      }
    }
    return {
      levels,
      broken: this.findings(this.broken),
      excluded: this.findings(this.excluded),
      redirects: this.redirects,
      requests: this.requests,
      retries: this.retries,
      ignoredLinks: this.ignoredLinks,
      ticks: this.clock,
      budgetWaits: this.budgetWaits,
    };
  }

  // Fetches the level in batches. Retries and redirect targets join the level's later batches.
  private async crawlLevel(frontier: readonly Job[], found: Set<string>): Promise<Level> {
    const pages: string[] = [];
    let batches = 0;
    let pending = [...frontier];
    while (pending.length > 0) {
      await this.learnRules(pending);
      const batch: Job[] = [];
      const later: Job[] = [];
      for (const job of pending) {
        const rule = (this.rules.get(job.url.host) ?? []).find((prefix) => job.url.path.startsWith(prefix));
        if (rule !== undefined) {
          this.excluded.set(job.key, `rule ${rule}`);
        } else if (batch.length < this.options.concurrency && this.budget.take(job.url.host, this.clock)) {
          batch.push(job);
        } else {
          later.push(job);
        }
      }
      if (batch.length === 0) {
        // Every host with work left is out of budget: wait for the next window. (If nothing is
        // left, the round held only excluded URLs.)
        if (later.length > 0) {
          this.clock = this.budget.nextWindow(this.clock);
          this.budgetWaits++;
        }
        pending = later;
        continue;
      }
      const results = await Promise.all(batch.map((job) => this.fetch(job)));
      // The join gives the results in the batch's order, whatever order the fetches finished in.
      let longest = 0;
      for (let i = 0; i < batch.length; i++) {
        longest = Math.max(longest, results[i].ticks);
        this.settle(batch[i], results[i], pages, found, later);
      }
      this.requests += batch.length;
      this.clock += longest;
      batches++;
      pending = later;
    }
    return { pages: pages.sort(), batches, endedAt: this.clock };
  }

  // Runs concurrently with other fetches: it reads the site and returns, and writes nothing shared.
  private async fetch(job: Job): Promise<FetchResult> {
    try {
      const response = await this.site.request(job.key, job.attempt);
      if (response.kind === "redirect") {
        const target = resolveLink(job.url, response.location);
        return { kind: "redirect", ticks: response.ticks, target: target === undefined ? undefined : formatUrl(target) };
      }
      const links: string[] = [];
      let ignored = 0;
      for (const href of extractLinks(response.body)) {
        const target = resolveLink(job.url, href);
        if (target === undefined) ignored++;
        else links.push(formatUrl(target));
      }
      return { kind: "page", ticks: response.ticks, links, ignored };
    } catch (error) {
      if (error instanceof HttpError) return { kind: "failed", ticks: error.ticks, status: error.status };
      throw error instanceof Error ? error : new Error("a request threw something that is no error");
    }
  }

  // Applies one result to the crawl's state. Called after the join, one result at a time.
  private settle(job: Job, result: FetchResult, pages: string[], found: Set<string>, later: Job[]): void {
    switch (result.kind) {
      case "page":
        pages.push(job.key);
        this.ignoredLinks += result.ignored;
        for (const link of result.links) {
          const known = this.referrers.get(link) ?? new Set<string>();
          known.add(job.key);
          this.referrers.set(link, known);
          found.add(link);
        }
        return;
      case "redirect": {
        const start = job.hops.at(0) ?? job.key;
        if (result.target === undefined) {
          this.broken.set(start, "redirect to no page");
          return;
        }
        this.redirects.set(job.key, result.target);
        const chain = [...job.hops, job.key, result.target];
        if (result.target === job.key || job.hops.includes(result.target)) {
          this.broken.set(start, `redirect loop of ${chain.length - 1} hops`);
        } else if (chain.length - 1 > this.options.maxRedirects) {
          this.broken.set(start, `more than ${this.options.maxRedirects} redirects`);
        } else if (!this.seen.has(result.target)) {
          this.seen.add(result.target);
          later.push(this.job(result.target, [...job.hops, job.key]));
        }
        return;
      }
      case "failed":
        if (result.status >= 500 && job.attempt < this.options.maxAttempts) {
          this.retries++;
          later.push({ ...job, attempt: job.attempt + 1 });
        } else {
          const tries = job.attempt > 1 ? ` after ${job.attempt} attempts` : "";
          this.broken.set(job.key, `HTTP ${result.status}${tries}`);
        }
        return;
      default: {
        const unreachable: never = result;
        return unreachable;
      }
    }
  }

  // Fetches the robots file of every host that is new among the jobs, all of them together.
  private async learnRules(jobs: readonly Job[]): Promise<void> {
    const hosts = sorted(new Set(jobs.map((job) => job.url.host))).filter((host) => !this.rules.has(host));
    if (hosts.length === 0) return;
    const results = await Promise.all(hosts.map((host) => this.fetchRules(host)));
    let longest = 0;
    for (const result of results) {
      this.rules.set(result.host, result.prefixes);
      longest = Math.max(longest, result.ticks);
    }
    this.requests += hosts.length;
    this.clock += longest;
  }

  private async fetchRules(host: string): Promise<RulesResult> {
    try {
      const response = await this.site.request(`http://${host}/robots.txt`, 1);
      return { host, ticks: response.ticks, prefixes: response.kind === "ok" ? parseRobots(response.body) : [] };
    } catch (error) {
      // A host without a robots file allows everything.
      if (error instanceof HttpError) return { host, ticks: error.ticks, prefixes: [] };
      throw error instanceof Error ? error : new Error("a request threw something that is no error");
    }
  }

  private job(key: string, hops: readonly string[]): Job {
    const url = parseUrl(key);
    if (url === undefined) throw new Error(`not a URL of this web: ${key}`);
    return { key, url, attempt: 1, hops };
  }

  private findings(details: ReadonlyMap<string, string>): Finding[] {
    return [...details.keys()].sort().map((url) => ({
      url,
      detail: details.get(url) ?? "",
      referrers: sorted(this.referrers.get(url) ?? new Set<string>()),
    }));
  }
}
