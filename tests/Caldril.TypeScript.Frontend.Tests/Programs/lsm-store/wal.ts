// The write-ahead log: every change is appended as one checksummed line before it is applied.
import { fnv1a } from "./bloom.ts";

export type WalRecord =
  | { readonly kind: "put"; readonly seq: number; readonly key: string; readonly value: string }
  | { readonly kind: "delete"; readonly seq: number; readonly key: string };

export class WalError extends Error {
  readonly line: number;
  readonly reason: "checksum" | "format";

  constructor(line: number, reason: "checksum" | "format", detail: string) {
    super(`line ${line}: ${detail}`);
    this.name = "WalError";
    this.line = line;
    this.reason = reason;
  }
}

function checksum(body: string): string {
  return fnv1a(body, 0).toString(16).padStart(8, "0");
}

function bodyOf(record: WalRecord): string {
  switch (record.kind) {
    case "put":
      return `put|${record.seq}|${record.key}|${record.value}`;
    case "delete":
      return `del|${record.seq}|${record.key}`;
    default: {
      const unreachable: never = record;
      return unreachable;
    }
  }
}

export function encode(record: WalRecord): string {
  const body = bodyOf(record);
  return `${body}|${checksum(body)}`;
}

function isNumber(text: string): boolean {
  if (text.length === 0 || text.length > 9) {
    return false;
  }
  for (const ch of text) {
    if (ch < "0" || ch > "9") {
      return false;
    }
  }
  return true;
}

// Reads one line back. The line number is only used to report a damaged line.
export function decode(text: string, line: number): WalRecord {
  const cut = text.lastIndexOf("|");
  if (cut < 0) {
    throw new WalError(line, "format", "no checksum field");
  }
  const body = text.slice(0, cut);
  if (checksum(body) !== text.slice(cut + 1)) {
    throw new WalError(line, "checksum", `checksum of '${body}' is ${checksum(body)}`);
  }
  const fields = body.split("|");
  if (fields.length < 3 || !isNumber(fields[1])) {
    throw new WalError(line, "format", `'${body}' has no sequence number`);
  }
  const seq = parseInt(fields[1], 10);
  if (fields[0] === "put" && fields.length === 4) {
    return { kind: "put", seq, key: fields[2], value: fields[3] };
  }
  if (fields[0] === "del" && fields.length === 3) {
    return { kind: "delete", seq, key: fields[2] };
  }
  throw new WalError(line, "format", `'${body}' is not a put or a del`);
}

// Decodes lines until the first damaged one; a crash can leave a torn line at the end, and
// nothing after a damaged line can be trusted. Returns the records and the lines given up.
export function replay(lines: readonly string[]): [WalRecord[], number] {
  const records: WalRecord[] = [];
  for (let i = 0; i < lines.length; i++) {
    try {
      records.push(decode(lines[i], i + 1));
    } catch (error) {
      if (error instanceof WalError) {
        return [records, lines.length - i];
      }
      throw error;
    }
  }
  return [records, 0];
}

export class WriteAheadLog {
  private readonly lines: string[] = [];

  get length(): number {
    return this.lines.length;
  }

  append(record: WalRecord): void {
    this.lines.push(encode(record));
  }

  // Called once the changes it holds are safe in a sorted run.
  clear(): void {
    this.lines.length = 0;
  }

  contents(): string[] {
    return [...this.lines];
  }
}
