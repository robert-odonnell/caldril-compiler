export interface FeedItem {
  readonly id: string;
  readonly source: string;
  // Minutes on the aggregator's clock.
  readonly timestamp: number;
  readonly title: string;
  readonly tags: readonly string[];
}

export interface Page {
  readonly items: readonly FeedItem[];
  // The cursor that fetches the next page; undefined on the last page.
  readonly next: string | undefined;
}

export type Result<T, E> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly error: E };

// Every failure of a source is one of these. Only retryable ones are tried again.
export class SourceError extends Error {
  readonly source: string;
  readonly retryable: boolean;

  constructor(source: string, message: string, retryable: boolean) {
    super(message);
    this.name = "SourceError";
    this.source = source;
    this.retryable = retryable;
  }
}

export class TimeoutError extends SourceError {
  readonly after: number;

  constructor(source: string, after: number) {
    super(source, `no answer after ${after} ms`, true);
    this.name = "TimeoutError";
    this.after = after;
  }
}

export class RateLimitError extends SourceError {
  readonly retryAfter: number;

  constructor(source: string, retryAfter: number) {
    super(source, `rate limited, retry after ${retryAfter} ms`, true);
    this.name = "RateLimitError";
    this.retryAfter = retryAfter;
  }
}

export class UnauthorizedError extends SourceError {
  constructor(source: string) {
    super(source, "the token was refused", false);
    this.name = "UnauthorizedError";
  }
}

export class CursorError extends SourceError {
  readonly cursor: string;

  constructor(source: string, cursor: string, reason: string) {
    super(source, `cursor '${cursor}' ${reason}`, false);
    this.name = "CursorError";
    this.cursor = cursor;
  }
}

export class BudgetError extends SourceError {
  readonly resource: "requests" | "time";
  readonly limit: number;

  constructor(source: string, resource: "requests" | "time", limit: number) {
    super(source, `budget of ${limit} ${resource === "requests" ? "requests" : "ms"} spent`, false);
    this.name = "BudgetError";
    this.resource = resource;
    this.limit = limit;
  }
}
