// Everything that flows through the pipeline keeps the source line it came from.
export interface Located {
  readonly line: number;
}

export interface RawRecord extends Located {
  readonly text: string;
}

export interface OrderRow extends Located {
  readonly id: string;
  readonly customer: string;
  readonly sku: string;
  readonly quantity: number;
  readonly unitCents: number;
}

export interface EnrichedRow extends OrderRow {
  readonly region: string;
  readonly totalCents: number;
}

export interface Reject extends Located {
  readonly stage: string;
  readonly cause: "invalid" | "duplicate";
  readonly reason: string;
}

// Row counts of a run, or of everything a checkpoint has committed.
export class Totals {
  readonly read: number;
  readonly loaded: number;
  readonly quarantined: number;
  readonly duplicates: number;

  constructor(read: number = 0, loaded: number = 0, quarantined: number = 0, duplicates: number = 0) {
    this.read = read;
    this.loaded = loaded;
    this.quarantined = quarantined;
    this.duplicates = duplicates;
  }

  plus(other: Totals): Totals {
    const loaded = this.loaded + other.loaded;
    return new Totals(this.read + other.read, loaded, this.quarantined + other.quarantined, this.duplicates + other.duplicates);
  }

  get balanced(): boolean {
    return this.read === this.loaded + this.quarantined + this.duplicates;
  }

  toString(): string {
    return `read ${this.read} loaded ${this.loaded} quarantined ${this.quarantined} duplicates ${this.duplicates}`;
  }
}

export class EtlError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "EtlError";
  }
}

export class SourceExhaustedError extends EtlError {
  constructor(source: string, page: number, pages: number) {
    super(`source '${source}' has ${pages} pages, page ${page} was requested`);
    this.name = "SourceExhausted";
  }
}

export class SinkOutageError extends EtlError {
  readonly pending: number;

  constructor(sink: string, batch: number, attempts: number, pending: number) {
    super(`sink '${sink}' still refused ${pending} of batch ${batch}'s rows after ${attempts} attempts`);
    this.name = "SinkOutage";
    this.pending = pending;
  }
}

export class CorruptCheckpointError extends EtlError {
  readonly partition: string;

  constructor(partition: string, detail: string) {
    super(`the checkpoint of '${partition}' ${detail}`);
    this.name = "CorruptCheckpoint";
    this.partition = partition;
  }
}

export function isDigits(text: string): boolean {
  return text.length > 0 && [...text].every((ch) => ch >= "0" && ch <= "9");
}
