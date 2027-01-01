import { ByteReader, ByteWriter, hex } from "./bytes.ts";
import { UnknownTagError, WireError } from "./errors.ts";

export type Message =
  | { readonly kind: "hello"; readonly version: number; readonly client: string; readonly features: string[] }
  | { readonly kind: "data"; readonly stream: number; readonly seq: number; readonly body: number[]; readonly last: boolean }
  | { readonly kind: "ack"; readonly stream: number; readonly seq: number; readonly windowDelta: number }
  | { readonly kind: "error"; readonly code: number; readonly reason: string; readonly retryAfter?: number };

const TYPE_HELLO = 1;
const TYPE_DATA = 2;
const TYPE_ACK = 3;
const TYPE_ERROR = 4;

// A message is its type byte followed by fields, each a tag byte and a value whose encoding
// the tag decides. Optional fields are left out; a repeated field appears once per element.
export function encodeMessage(message: Message): number[] {
  const out = new ByteWriter();
  switch (message.kind) {
    case "hello":
      out.u8(TYPE_HELLO).u8(1).u16(message.version).u8(2).string(message.client);
      for (const feature of message.features) {
        out.u8(3).string(feature);
      }
      break;
    case "data":
      out.u8(TYPE_DATA).u8(1).varint(message.stream).u8(2).u32(message.seq);
      out.u8(3).varint(message.body.length).raw(message.body);
      if (message.last) {
        out.u8(4);
      }
      break;
    case "ack":
      out.u8(TYPE_ACK).u8(1).varint(message.stream).u8(2).u32(message.seq).u8(3).zigzag(message.windowDelta);
      break;
    case "error":
      out.u8(TYPE_ERROR).u8(1).u16(message.code).u8(2).string(message.reason);
      if (message.retryAfter !== undefined) {
        out.u8(3).varint(message.retryAfter);
      }
      break;
    default: {
      const unreachable: never = message;
      return unreachable;
    }
  }
  return out.toBytes();
}

function missing(where: string, reader: ByteReader): WireError {
  return new WireError(`${where} lacks a required field`, reader.offset);
}

function decodeHello(reader: ByteReader): Message {
  let version: number | undefined = undefined;
  let client: string | undefined = undefined;
  const features: string[] = [];
  while (reader.remaining > 0) {
    const at = reader.offset;
    const tag = reader.u8();
    if (tag === 1) {
      version = reader.u16();
    } else if (tag === 2) {
      client = reader.string();
    } else if (tag === 3) {
      features.push(reader.string());
    } else {
      throw new UnknownTagError(at, tag, "a field of hello");
    }
  }
  if (version === undefined || client === undefined) {
    throw missing("hello", reader);
  }
  return { kind: "hello", version, client, features };
}

function decodeData(reader: ByteReader): Message {
  let stream: number | undefined = undefined;
  let seq: number | undefined = undefined;
  let body: number[] | undefined = undefined;
  let last = false;
  while (reader.remaining > 0) {
    const at = reader.offset;
    const tag = reader.u8();
    if (tag === 1) {
      stream = reader.varint();
    } else if (tag === 2) {
      seq = reader.u32();
    } else if (tag === 3) {
      body = reader.take(reader.varint());
    } else if (tag === 4) {
      last = true;
    } else {
      throw new UnknownTagError(at, tag, "a field of data");
    }
  }
  if (stream === undefined || seq === undefined || body === undefined) {
    throw missing("data", reader);
  }
  return { kind: "data", stream, seq, body, last };
}

function decodeAck(reader: ByteReader): Message {
  let stream: number | undefined = undefined;
  let seq: number | undefined = undefined;
  let windowDelta = 0;
  while (reader.remaining > 0) {
    const at = reader.offset;
    const tag = reader.u8();
    if (tag === 1) {
      stream = reader.varint();
    } else if (tag === 2) {
      seq = reader.u32();
    } else if (tag === 3) {
      windowDelta = reader.zigzag();
    } else {
      throw new UnknownTagError(at, tag, "a field of ack");
    }
  }
  if (stream === undefined || seq === undefined) {
    throw missing("ack", reader);
  }
  return { kind: "ack", stream, seq, windowDelta };
}

function decodeError(reader: ByteReader): Message {
  let code: number | undefined = undefined;
  let reason = "";
  let retryAfter: number | undefined = undefined;
  while (reader.remaining > 0) {
    const at = reader.offset;
    const tag = reader.u8();
    if (tag === 1) {
      code = reader.u16();
    } else if (tag === 2) {
      reason = reader.string();
    } else if (tag === 3) {
      retryAfter = reader.varint();
    } else {
      throw new UnknownTagError(at, tag, "a field of error");
    }
  }
  if (code === undefined) {
    throw missing("error", reader);
  }
  return retryAfter === undefined ? { kind: "error", code, reason } : { kind: "error", code, reason, retryAfter };
}

export function decodeMessage(bytes: ReadonlyArray<number>): Message {
  const reader = new ByteReader(bytes);
  const type = reader.u8();
  switch (type) {
    case TYPE_HELLO:
      return decodeHello(reader);
    case TYPE_DATA:
      return decodeData(reader);
    case TYPE_ACK:
      return decodeAck(reader);
    case TYPE_ERROR:
      return decodeError(reader);
    default:
      throw new UnknownTagError(0, type, "a message type");
  }
}

export function describe(message: Message): string {
  switch (message.kind) {
    case "hello":
      return `hello v${message.version} client="${message.client}" features=[${message.features.join(",")}]`;
    case "data":
      return `data stream=${message.stream} seq=${message.seq} body=[${hex(message.body)}]${message.last ? " last" : ""}`;
    case "ack":
      return `ack stream=${message.stream} seq=${message.seq} window${message.windowDelta < 0 ? "" : "+"}${message.windowDelta}`;
    case "error": {
      const retry = message.retryAfter === undefined ? "" : ` retry-after=${message.retryAfter}`;
      return `error ${message.code} "${message.reason}"${retry}`;
    }
    default: {
      const unreachable: never = message;
      return unreachable;
    }
  }
}
