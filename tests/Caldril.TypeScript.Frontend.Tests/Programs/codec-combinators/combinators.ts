import { Codec, ValueError } from "./core.ts";
import type { Reader } from "./core.ts";

function isNameChar(char: string): boolean {
  return (char >= "a" && char <= "z") || (char >= "A" && char <= "Z") || (char >= "0" && char <= "9") || char === "_";
}

/** Reads items separated by commas up to `close`; the opening bracket is already consumed. */
function readList(reader: Reader, close: string, readItem: (index: number) => void): void {
  if (reader.accept(close)) {
    return;
  }
  for (let index = 0; ; index++) {
    readItem(index);
    if (reader.accept(close)) {
      return;
    }
    if (!reader.accept(",")) {
      reader.fail(`expected ',' or '${close}' but found ${reader.found()}`);
    }
  }
}

/** Writes items between brackets with commas, the counterpart of `readList`. */
function writeList<T>(out: string[], open: string, close: string, items: readonly T[], writeItem: (item: T) => void): void {
  out.push(open);
  items.forEach((item, index) => {
    if (index > 0) {
      out.push(",");
    }
    writeItem(item);
  });
  out.push(close);
}

/** `[a,b,c]` */
export function array<T>(item: Codec<T>): Codec<T[]> {
  const read = (reader: Reader): T[] => {
    const items: T[] = [];
    reader.expect("[");
    readList(reader, "]", (index) => items.push(reader.within(`[${index}]`, () => item.read(reader))));
    return items;
  };
  return new Codec((items, out) => writeList(out, "[", "]", items, (value) => item.write(value, out)), read, () => `[${item.describe()}]`);
}

/** `(first,second)` */
export function pair<A, B>(first: Codec<A>, second: Codec<B>): Codec<[A, B]> {
  const write = (value: [A, B], out: string[]): void => {
    out.push("(");
    first.write(value[0], out);
    out.push(",");
    second.write(value[1], out);
    out.push(")");
  };
  const read = (reader: Reader): [A, B] => {
    reader.expect("(");
    const a = reader.within(".0", () => first.read(reader));
    reader.expect(",");
    const b = reader.within(".1", () => second.read(reader));
    reader.expect(")");
    return [a, b];
  };
  return new Codec(write, read, () => `(${first.describe()}, ${second.describe()})`);
}

/** `~` for nothing, otherwise `!` and the value. */
export function optional<T>(inner: Codec<T>): Codec<T | undefined> {
  const write = (value: T | undefined, out: string[]): void => {
    if (value === undefined) {
      out.push("~");
    } else {
      out.push("!");
      inner.write(value, out);
    }
  };
  const read = (reader: Reader): T | undefined => {
    if (reader.accept("~")) {
      return undefined;
    }
    return reader.accept("!") ? inner.read(reader) : reader.fail(`expected '~' or '!' but found ${reader.found()}`);
  };
  return new Codec(write, read, () => `${inner.describe()}?`);
}

/** `{"key":value,...}`, keys in insertion order and never twice. */
export function dictionary<T>(key: Codec<string>, value: Codec<T>): Codec<Map<string, T>> {
  const write = (entries: Map<string, T>, out: string[]): void => {
    writeList(out, "{", "}", [...entries], ([name, entry]) => {
      key.write(name, out);
      out.push(":");
      value.write(entry, out);
    });
  };
  const read = (reader: Reader): Map<string, T> => {
    const entries = new Map<string, T>();
    reader.expect("{");
    readList(reader, "}", () => {
      const start = reader.offset;
      const name = key.read(reader);
      if (entries.has(name)) {
        reader.fail(`the key "${name}" appears twice`, start);
      }
      reader.expect(":");
      entries.set(name, reader.within(`["${name}"]`, () => value.read(reader)));
    });
    return entries;
  };
  return new Codec(write, read, () => `{${key.describe()}: ${value.describe()}}`);
}

/**
 * Another type kept in the text of an existing codec, through a function each way. Either
 * function may throw a `ValueError` to refuse a value; a refused read points at where it began.
 */
export function imap<A, B>(inner: Codec<A>, fromRaw: (raw: A) => B, toRaw: (value: B) => A): Codec<B> {
  const read = (reader: Reader): B => {
    const start = reader.offset;
    const raw = inner.read(reader);
    try {
      return fromRaw(raw);
    } catch (error) {
      if (error instanceof ValueError) {
        return reader.fail(error.message, start);
      }
      throw error;
    }
  };
  return new Codec((value, out) => inner.write(toRaw(value), out), read, inner.describe);
}

/** One tagged alternative of a choice. */
export interface Alternative<T> {
  readonly tag: string;
  /** Writes the value and returns true when it belongs to this alternative. */
  readonly writeIfMine: (value: T, out: string[]) => boolean;
  readonly read: (reader: Reader) => T;
  readonly describe: () => string;
}

/** `select` returns the payload of a value that is of this alternative, and nothing for any other. */
export function alternative<T, P>(tag: string, payload: Codec<P>, select: (value: T) => P | undefined, build: (payload: P) => T): Alternative<T> {
  const writeIfMine = (value: T, out: string[]): boolean => {
    const mine = select(value);
    if (mine === undefined) {
      return false;
    }
    out.push(`${tag}:`);
    payload.write(mine, out);
    return true;
  };
  return { tag, writeIfMine, read: (reader) => build(payload.read(reader)), describe: () => `${tag}:${payload.describe()}` };
}

/** `tag:payload`. Writing uses the first alternative that claims the value. */
export function choice<T>(alternatives: readonly Alternative<T>[]): Codec<T> {
  const tags = alternatives.map((candidate) => candidate.tag).join(", ");
  const write = (value: T, out: string[]): void => {
    if (!alternatives.some((candidate) => candidate.writeIfMine(value, out))) {
      throw new ValueError(`none of ${tags} accepts the value`);
    }
  };
  const read = (reader: Reader): T => {
    const start = reader.offset;
    const tag = reader.takeWhile(isNameChar);
    const chosen = alternatives.find((candidate) => candidate.tag === tag);
    if (chosen === undefined) {
      return reader.fail(tag === "" ? `expected one of ${tags} but found ${reader.found()}` : `'${tag}' is not one of ${tags}`, start);
    }
    reader.expect(":");
    return reader.within(`<${tag}>`, () => chosen.read(reader));
  };
  return new Codec(write, read, () => alternatives.map((candidate) => candidate.describe()).join(" | "));
}

interface Field<T> {
  readonly name: string;
  readonly write: (record: T, out: string[]) => void;
  readonly readInto: (record: T, reader: Reader) => void;
  readonly describe: () => string;
}

/**
 * Collects the named fields of a record. `blank` makes the record the fields are read into;
 * each field says how to get its value out of a record and how to put one in.
 */
export class RecordBuilder<T> {
  private readonly blank: () => T;
  private readonly fields: Field<T>[] = [];

  constructor(blank: () => T) {
    this.blank = blank;
  }

  field<F>(name: string, codec: Codec<F>, get: (record: T) => F, set: (record: T, value: F) => void): this {
    this.fields.push({
      name,
      write: (record, out) => codec.write(get(record), out),
      readInto: (record, reader) => set(record, codec.read(reader)),
      describe: () => `${name}: ${codec.describe()}`,
    });
    return this;
  }

  /** `{name:value,...}`: written in declared order, read in any order, each field exactly once. */
  build(): Codec<T> {
    const fields = [...this.fields];
    const blank = this.blank;
    const write = (record: T, out: string[]): void => {
      writeList(out, "{", "}", fields, (field) => {
        out.push(`${field.name}:`);
        field.write(record, out);
      });
    };
    const read = (reader: Reader): T => {
      const record = blank();
      const seen = new Set<string>();
      reader.expect("{");
      readList(reader, "}", () => {
        const start = reader.offset;
        const name = reader.takeWhile(isNameChar);
        const field = fields.find((candidate) => candidate.name === name);
        if (field === undefined) {
          return reader.fail(name === "" ? `expected a field name but found ${reader.found()}` : `unknown field '${name}'`, start);
        }
        if (seen.has(name)) {
          return reader.fail(`the field '${name}' appears twice`, start);
        }
        seen.add(name);
        reader.expect(":");
        reader.within(`.${name}`, () => field.readInto(record, reader));
      });
      const missing = fields.filter((field) => !seen.has(field.name)).map((field) => field.name);
      if (missing.length > 0) {
        reader.fail(`missing ${missing.length === 1 ? "field" : "fields"} ${missing.join(", ")}`, reader.offset - 1);
      }
      return record;
    };
    return new Codec(write, read, () => `{${fields.map((field) => field.describe()).join(", ")}}`);
  }
}

export function record<T>(blank: () => T): RecordBuilder<T> {
  return new RecordBuilder(blank);
}
