/** A decoder's complaint: where in the value (`$.lines[2].price`) and where in the text. */
export class DecodeError extends Error {
  readonly path: string;
  readonly offset: number;

  constructor(path: string, offset: number, reason: string) {
    super(`${path} at offset ${offset}: ${reason}`);
    this.name = "DecodeError";
    this.path = path;
    this.offset = offset;
  }
}

/** A value that a codec will not write, or that a mapping function refuses to accept. */
export class ValueError extends Error {
  constructor(reason: string) {
    super(reason);
    this.name = "ValueError";
  }
}

/** The text being decoded, the position reached, and the path to the element being read. */
export class Reader {
  private readonly text: string;
  private position = 0;
  private readonly path: string[] = ["$"];

  constructor(text: string) {
    this.text = text;
  }

  get offset(): number {
    return this.position;
  }

  get atEnd(): boolean {
    return this.position >= this.text.length;
  }

  /** The next character, or an empty string at the end. */
  peek(): string {
    return this.text.at(this.position) ?? "";
  }

  take(): string {
    const char = this.peek();
    this.position += char.length;
    return char;
  }

  /** Consumes the next character when it is the one given. */
  accept(char: string): boolean {
    if (this.atEnd || this.peek() !== char) {
      return false;
    }
    this.position += 1;
    return true;
  }

  expect(char: string): void {
    if (!this.accept(char)) {
      this.fail(`expected '${char}' but found ${this.found()}`);
    }
  }

  /** Consumes the longest run of characters the predicate accepts. */
  takeWhile(accept: (char: string) => boolean): string {
    const start = this.position;
    while (!this.atEnd && accept(this.peek())) {
      this.position += 1;
    }
    return this.text.slice(start, this.position);
  }

  found(): string {
    return this.atEnd ? "the end of the text" : `'${this.peek()}'`;
  }

  fail(reason: string, offset = this.position): never {
    throw new DecodeError(this.path.join(""), offset, reason);
  }

  /** Reads a part of the current element, with its segment added to the path meanwhile. */
  within<T>(segment: string, read: () => T): T {
    this.path.push(segment);
    const value = read();
    this.path.pop();
    return value;
  }
}

/**
 * Writes values of one type as compact text and reads them back. A codec is three functions;
 * the combinators build new codecs by closing over the ones they are given.
 */
export class Codec<T> {
  readonly write: (value: T, out: string[]) => void;
  readonly read: (reader: Reader) => T;
  /** The shape of the text this codec accepts, as a schema. */
  readonly describe: () => string;

  constructor(write: (value: T, out: string[]) => void, read: (reader: Reader) => T, describe: () => string) {
    this.write = write;
    this.read = read;
    this.describe = describe;
  }

  encode(value: T): string {
    const out: string[] = [];
    this.write(value, out);
    return out.join("");
  }

  decode(text: string): T {
    const reader = new Reader(text);
    const value = this.read(reader);
    if (!reader.atEnd) {
      reader.fail(`unexpected ${reader.found()} after the value`);
    }
    return value;
  }
}

/** A codec known by a name: it describes itself by the name and can spell out what the name means. */
export class NamedCodec<T> extends Codec<T> {
  readonly name: string;
  private readonly structure: () => string;

  constructor(name: string, inner: Codec<T>) {
    super(inner.write, inner.read, () => name);
    this.name = name;
    this.structure = inner.describe;
  }

  definition(): string {
    return `${this.name} = ${this.structure()}`;
  }
}
