import { CorruptCheckpointError, isDigits, Totals } from "./records.ts";

export interface Checkpoint {
  // The first page that is not committed yet.
  readonly nextPage: number;
  readonly done: boolean;
  readonly totals: Totals;
}

const SUM_MARK = " sum=";

// FNV-1a over the text's characters, as eight hex digits.
export function checksum(text: string): string {
  let hash = 0x811c9dc5;
  for (const ch of text) {
    hash = Math.imul(hash ^ (ch.codePointAt(0) ?? 0), 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, "0");
}

export function seal(body: string): string {
  return `${body}${SUM_MARK}${checksum(body)}`;
}

export function decodeCheckpoint(partition: string, text: string): Checkpoint {
  const cut = text.lastIndexOf(SUM_MARK);
  if (cut < 0) {
    throw new CorruptCheckpointError(partition, "has no checksum");
  }
  const body = text.slice(0, cut);
  const stored = text.slice(cut + SUM_MARK.length);
  if (stored !== checksum(body)) {
    throw new CorruptCheckpointError(partition, `says checksum ${stored}, its contents give ${checksum(body)}`);
  }
  const fields = new Map<string, number>();
  for (const part of body.split(" ")) {
    const at = part.indexOf("=");
    if (at > 0 && isDigits(part.slice(at + 1))) {
      fields.set(part.slice(0, at), Number(part.slice(at + 1)));
    }
  }
  const field = (name: string): number => {
    const value = fields.get(name);
    if (value === undefined) {
      throw new CorruptCheckpointError(partition, `has no number for '${name}'`);
    }
    return value;
  };
  const totals = new Totals(field("read"), field("loaded"), field("quarantined"), field("duplicates"));
  return { nextPage: field("page"), done: field("done") === 1, totals };
}

// Where a partition keeps its progress between runs, as one line of text.
export class CheckpointStore {
  readonly partition: string;
  private text: string | undefined = undefined;

  constructor(partition: string) {
    this.partition = partition;
  }

  get raw(): string {
    return this.text ?? "(none)";
  }

  // Replaces the stored line as it is, without checking it: what a damaged disk does.
  overwrite(text: string): void {
    this.text = text;
  }

  async save(checkpoint: Checkpoint): Promise<void> {
    const totals = checkpoint.totals;
    const counts = `read=${totals.read} loaded=${totals.loaded} quarantined=${totals.quarantined} duplicates=${totals.duplicates}`;
    this.text = seal(`etl1 page=${checkpoint.nextPage} done=${checkpoint.done ? 1 : 0} ${counts}`);
  }

  async load(): Promise<Checkpoint | undefined> {
    return this.text === undefined ? undefined : decodeCheckpoint(this.partition, this.text);
  }
}
