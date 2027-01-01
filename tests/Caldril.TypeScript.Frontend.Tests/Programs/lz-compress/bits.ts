import { TruncatedError } from "./tokens.ts";

/** Packs values of any width up to 32 bits into bytes, most significant bit first. */
export class BitWriter {
  private readonly bytes: number[] = [];
  private pending = 0;
  private pendingBits = 0;

  write(value: number, width: number): void {
    for (let shift = width - 1; shift >= 0; shift--) {
      this.pending = (this.pending << 1) | ((value >>> shift) & 1);
      this.pendingBits += 1;
      if (this.pendingBits === 8) {
        this.bytes.push(this.pending);
        this.pending = 0;
        this.pendingBits = 0;
      }
    }
  }

  /** The bytes written so far; an unfinished last byte is padded with zero bits. */
  finish(): number[] {
    if (this.pendingBits === 0) return [...this.bytes];
    return [...this.bytes, this.pending << (8 - this.pendingBits)];
  }
}

export class BitReader {
  private readonly bytes: readonly number[];
  private position = 0;

  constructor(bytes: readonly number[]) {
    this.bytes = bytes;
  }

  get remainingBits(): number {
    return this.bytes.length * 8 - this.position;
  }

  /** The next `width` bits as an unsigned number. */
  read(width: number): number {
    if (width > this.remainingBits) {
      throw new TruncatedError(`${width} more bits are needed at bit ${this.position}, and ${this.remainingBits} are left`);
    }
    let value = 0;
    for (let i = 0; i < width; i++) {
      const byte = this.bytes[this.position >> 3];
      // Doubling, not shifting: a 32-bit field must not come out negative.
      value = value * 2 + ((byte >> (7 - (this.position & 7))) & 1);
      this.position += 1;
    }
    return value;
  }
}
