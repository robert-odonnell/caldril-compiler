// Segments of a small TCP-like transport: flags, sequence and acknowledgement numbers, a payload.

export type Flag = "SYN" | "ACK" | "FIN" | "RST";

export type State =
  | "CLOSED" | "LISTEN" | "SYN_SENT" | "SYN_RCVD" | "ESTABLISHED"
  | "FIN_WAIT_1" | "FIN_WAIT_2" | "CLOSE_WAIT" | "CLOSING" | "LAST_ACK" | "TIME_WAIT";

export interface Segment {
  readonly source: string;
  readonly target: string;
  readonly flags: readonly Flag[];
  readonly seq: number;
  readonly ack: number; // meaningful only with the ACK flag
  readonly payload: string;
}

// A segment handed to the link, and whether it had been sent before.
export interface Outgoing {
  readonly segment: Segment;
  readonly retransmission: boolean;
}

export function has(segment: Segment, flag: Flag): boolean {
  return segment.flags.includes(flag);
}

// The sequence space a segment occupies: its payload, and one number each for SYN and FIN.
export function sequenceLength(segment: Segment): number {
  return segment.payload.length + (has(segment, "SYN") ? 1 : 0) + (has(segment, "FIN") ? 1 : 0);
}

export function describe(segment: Segment): string {
  const ack = has(segment, "ACK") ? ` ack=${segment.ack}` : "";
  const payload = segment.payload === "" ? "" : ` "${segment.payload}"`;
  return `${segment.flags.join(",").padEnd(7)} seq=${segment.seq}${ack}${payload}`;
}
