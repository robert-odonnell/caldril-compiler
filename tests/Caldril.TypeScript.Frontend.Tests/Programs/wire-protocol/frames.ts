import { ByteWriter } from "./bytes.ts";
import { ChecksumError, WireError } from "./errors.ts";
import { decodeMessage } from "./messages.ts";
import type { Message } from "./messages.ts";

export const MAGIC = 0xa5;
const OVERHEAD = 5;

export function fletcher16(bytes: ReadonlyArray<number>): number {
  let low = 0;
  let high = 0;
  for (const byte of bytes) {
    low = (low + byte) % 255;
    high = (high + low) % 255;
  }
  return high * 256 + low;
}

// A frame is the magic byte, the payload length as a big-endian u16, the payload, and the
// payload's Fletcher-16 checksum as a big-endian u16.
export function encodeFrame(payload: ReadonlyArray<number>): number[] {
  return new ByteWriter().u8(MAGIC).u16(payload.length).raw(payload).u16(fletcher16(payload)).toBytes();
}

// The payload, its stored checksum and the offset just past the frame that starts at `at`,
// or undefined while the buffer does not hold the whole frame yet.
function splitFrame(buffer: ReadonlyArray<number>, at: number): [number[], number, number] | undefined {
  if (buffer.length - at < OVERHEAD) {
    return undefined;
  }
  const length = buffer[at + 1] * 256 + buffer[at + 2];
  const end = at + OVERHEAD + length;
  if (buffer.length < end) {
    return undefined;
  }
  return [buffer.slice(at + 3, end - 2), buffer[end - 2] * 256 + buffer[end - 1], end];
}

export type FrameEvent =
  | { readonly kind: "message"; readonly offset: number; readonly message: Message }
  | { readonly kind: "rejected"; readonly offset: number; readonly error: { readonly name: string; readonly message: string; readonly offset: number } }
  | { readonly kind: "skipped"; readonly offset: number; readonly count: number };

// Reassembles frames from chunks cut anywhere. Bytes that do not start a frame are skipped
// up to the next magic byte; a frame that fails its checksum or does not decode is rejected
// whole, and decoding goes on with the frame after it.
export class StreamDecoder {
  private buffer: number[] = [];
  private consumed = 0;

  get pending(): number {
    return this.buffer.length;
  }

  push(chunk: ReadonlyArray<number>): FrameEvent[] {
    const events: FrameEvent[] = [];
    const buffer = [...this.buffer, ...chunk];
    let at = 0;
    while (at < buffer.length) {
      const offset = this.consumed + at;
      if (buffer[at] !== MAGIC) {
        const magic = buffer.indexOf(MAGIC, at);
        const end = magic < 0 ? buffer.length : magic;
        events.push({ kind: "skipped", offset, count: end - at });
        at = end;
        continue;
      }
      const frame = splitFrame(buffer, at);
      if (frame === undefined) {
        break;
      }
      const [payload, stored, end] = frame;
      try {
        const computed = fletcher16(payload);
        if (computed !== stored) {
          throw new ChecksumError(offset, stored, computed);
        }
        events.push({ kind: "message", offset, message: decodeMessage(payload) });
      } catch (error) {
        if (!(error instanceof WireError)) {
          throw error;
        }
        events.push({ kind: "rejected", offset, error });
      }
      at = end;
    }
    this.buffer = buffer.slice(at);
    this.consumed += at;
    return events;
  }
}
