// Every decoding failure carries the offset at which it was found.
export class WireError extends Error {
  readonly offset: number;

  constructor(message: string, offset: number) {
    super(message);
    this.name = "WireError";
    this.offset = offset;
  }
}

export class TruncatedError extends WireError {
  readonly needed: number;
  readonly available: number;

  constructor(offset: number, needed: number, available: number) {
    super(`needs ${needed} byte(s), ${available} left`, offset);
    this.name = "TruncatedError";
    this.needed = needed;
    this.available = available;
  }
}

export class VarintError extends WireError {
  readonly length: number;

  constructor(offset: number, length: number, problem: string) {
    super(`varint ${problem}`, offset);
    this.name = "VarintError";
    this.length = length;
  }
}

export class Utf8Error extends WireError {
  readonly byte: number;

  constructor(offset: number, byte: number, problem: string) {
    super(problem, offset);
    this.name = "Utf8Error";
    this.byte = byte;
  }
}

export class UnknownTagError extends WireError {
  readonly tag: number;
  readonly where: string;

  constructor(offset: number, tag: number, where: string) {
    super(`unknown tag ${tag} for ${where}`, offset);
    this.name = "UnknownTagError";
    this.tag = tag;
    this.where = where;
  }
}

export class ChecksumError extends WireError {
  readonly expected: number;
  readonly actual: number;

  constructor(offset: number, expected: number, actual: number) {
    super("frame checksum mismatch", offset);
    this.name = "ChecksumError";
    this.expected = expected;
    this.actual = actual;
  }
}
