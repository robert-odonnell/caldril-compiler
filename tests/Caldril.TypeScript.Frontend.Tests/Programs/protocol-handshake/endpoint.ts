import { ConnectionClosedError, ConnectionLostError, NotConnectedError, TransportError } from "./errors.ts";
import { has, sequenceLength } from "./segment.ts";
import type { Flag, Outgoing, Segment, State } from "./segment.ts";

const MSS = 4; // the largest payload of one segment
export const WINDOW = 12; // bytes a receiver accepts beyond what it has acknowledged
const RTO = 4; // the first retransmission timeout in ticks; it doubles at each retry, up to MAX_RTO
const MAX_RTO = 16;
const MAX_RETRIES = 4;
const LINGER = 12; // ticks spent in TIME_WAIT

interface Unacked {
  readonly segment: Segment;
  sentAt: number;
  timeout: number;
  retries: number;
}

export class Endpoint {
  readonly name: string;
  retransmissions = 0;
  heldBack = 0; // segments that arrived ahead of a gap and waited for it
  peakInFlight = 0;
  private readonly peer: string;
  private readonly iss: number;
  private current: State = "CLOSED";
  private readonly visited: State[] = ["CLOSED"];
  private sndUna = 0;
  private sndNxt = 0;
  private rcvNxt = 0;
  private pending = ""; // bytes the application handed over that are not on the wire yet
  private delivered = "";
  private finSeq: number | undefined = undefined; // our FIN's sequence number, once it is sent
  private peerFin: number | undefined = undefined; // the peer's FIN, until the bytes before it are in
  private lingerUntil = 0;
  private problem: TransportError | undefined = undefined;
  private unacked: Unacked[] = [];
  private readonly ahead = new Map<number, string>();
  private outbox: Outgoing[] = [];

  constructor(name: string, peer: string, iss: number) {
    this.name = name;
    this.peer = peer;
    this.iss = iss;
    this.sndUna = iss;
    this.sndNxt = iss;
  }

  get state(): State {
    return this.current;
  }

  get path(): string {
    return this.visited.join(" > ");
  }

  get received(): string {
    return this.delivered;
  }

  get writable(): boolean {
    return this.current === "ESTABLISHED" || this.current === "CLOSE_WAIT";
  }

  // Everything handed to send() has been acknowledged.
  get drained(): boolean {
    return this.pending === "" && this.unacked.length === 0;
  }

  get sequenceUsed(): number {
    return this.sndNxt - this.iss;
  }

  listen(): void {
    if (this.current !== "CLOSED") throw new TransportError(this.name, this.current, "cannot listen: already in use");
    this.moveTo("LISTEN");
  }

  connect(now: number): void {
    if (this.current !== "CLOSED") throw new TransportError(this.name, this.current, "cannot connect: already in use");
    this.sequenced(["SYN"], "", now);
    this.moveTo("SYN_SENT");
  }

  send(data: string): void {
    if (!this.writable) throw this.refusal("send");
    this.pending += data;
  }

  // Closes this side. The FIN follows whatever send() accepted before.
  close(): void {
    if (this.current === "ESTABLISHED") this.moveTo("FIN_WAIT_1");
    else if (this.current === "CLOSE_WAIT") this.moveTo("LAST_ACK");
    else throw this.refusal("close");
  }

  takeOutbox(): Outgoing[] {
    const taken = this.outbox;
    this.outbox = [];
    return taken;
  }

  receive(segment: Segment, now: number): void {
    if (has(segment, "RST")) this.onReset(segment);
    else if (this.current === "CLOSED") this.refuse(segment);
    else if (this.current === "LISTEN") this.onListen(segment, now);
    else if (this.current === "SYN_SENT") this.onSynSent(segment, now);
    else {
      this.onSynchronized(segment, now);
      this.pump(now);
    }
  }

  // Timers: the end of TIME_WAIT, and retransmission of what stays unacknowledged.
  tick(now: number): void {
    if (this.current === "TIME_WAIT" && now >= this.lingerUntil) {
      this.moveTo("CLOSED");
      return;
    }
    for (const entry of this.unacked) {
      if (now - entry.sentAt < entry.timeout) continue;
      if (entry.retries === MAX_RETRIES) {
        const detail = `: seq ${entry.segment.seq} sent ${entry.retries + 1} times`;
        this.fail(new ConnectionLostError(this.name, this.current, "timed out", detail));
        return;
      }
      entry.retries++;
      entry.sentAt = now;
      entry.timeout = Math.min(entry.timeout * 2, MAX_RTO);
      this.retransmissions++;
      // A retransmission acknowledges what has arrived by now, not what had at the first sending.
      const segment = has(entry.segment, "ACK") ? { ...entry.segment, ack: this.rcvNxt } : entry.segment;
      this.outbox.push({ segment, retransmission: true });
    }
    this.pump(now);
  }

  // Why send() or close() is not possible now.
  private refusal(operation: string): TransportError {
    if (this.problem !== undefined) return this.problem;
    return this.visited.includes("ESTABLISHED")
      ? new ConnectionClosedError(this.name, this.current, operation)
      : new NotConnectedError(this.name, this.current, operation);
  }

  private moveTo(state: State): void {
    this.current = state;
    this.visited.push(state);
  }

  private build(flags: readonly Flag[], seq: number, payload: string): Segment {
    const ack = flags.includes("ACK") ? this.rcvNxt : 0;
    return { source: this.name, target: this.peer, flags, seq, ack, payload };
  }

  // Sends a segment that occupies sequence space, and keeps it until it is acknowledged.
  private sequenced(flags: readonly Flag[], payload: string, now: number): void {
    const segment = this.build(flags, this.sndNxt, payload);
    this.sndNxt += sequenceLength(segment);
    this.unacked.push({ segment, sentAt: now, timeout: RTO, retries: 0 });
    this.outbox.push({ segment, retransmission: false });
  }

  private acknowledge(): void {
    this.outbox.push({ segment: this.build(["ACK"], this.sndNxt, ""), retransmission: false });
  }

  // Answers a segment that fits no connection here with a reset its sender will accept.
  private refuse(segment: Segment): void {
    const base = { source: this.name, target: segment.source, payload: "" };
    const reset: Segment = has(segment, "ACK")
      ? { ...base, flags: ["RST"], seq: segment.ack, ack: 0 }
      : { ...base, flags: ["RST", "ACK"], seq: 0, ack: segment.seq + sequenceLength(segment) };
    this.outbox.push({ segment: reset, retransmission: false });
  }

  private fail(problem: TransportError): void {
    this.problem = problem;
    this.unacked = [];
    this.pending = "";
    this.moveTo("CLOSED");
  }

  // A reset is believed only if it answers our SYN, or sits exactly where the peer's bytes continue.
  // In TIME_WAIT it is ignored: the peer has closed and is only refusing our late duplicates.
  private onReset(segment: Segment): void {
    const synchronized = this.current !== "CLOSED" && this.current !== "LISTEN" && this.current !== "TIME_WAIT";
    if (this.current === "SYN_SENT") {
      if (has(segment, "ACK") && segment.ack === this.sndNxt) {
        this.fail(new ConnectionLostError(this.name, this.current, "refused", ""));
      }
    } else if (synchronized && segment.seq === this.rcvNxt) {
      this.fail(new ConnectionLostError(this.name, this.current, "reset by peer", ""));
    }
  }

  private onListen(segment: Segment, now: number): void {
    if (has(segment, "ACK") || !has(segment, "SYN")) {
      this.refuse(segment);
      return;
    }
    this.rcvNxt = segment.seq + 1;
    this.sequenced(["SYN", "ACK"], "", now);
    this.moveTo("SYN_RCVD");
  }

  private onSynSent(segment: Segment, now: number): void {
    if (!has(segment, "ACK")) return;
    if (segment.ack !== this.sndNxt) {
      this.refuse(segment);
      return;
    }
    if (!has(segment, "SYN")) return;
    this.rcvNxt = segment.seq + 1;
    this.acknowledged(segment.ack, now);
    this.moveTo("ESTABLISHED");
    this.acknowledge();
  }

  private onSynchronized(segment: Segment, now: number): void {
    if (has(segment, "ACK") && segment.ack > this.sndUna && segment.ack <= this.sndNxt) {
      this.acknowledged(segment.ack, now);
      if (this.current === "CLOSED") return;
    }
    if (sequenceLength(segment) === 0) return;
    if (segment.seq < this.rcvNxt) {
      // A duplicate of what was delivered: the peer missed our acknowledgement, so repeat it.
      if (this.current === "TIME_WAIT") this.lingerUntil = now + LINGER;
      if (this.current !== "SYN_RCVD") this.acknowledge();
      return;
    }
    const end = segment.seq + segment.payload.length;
    if (has(segment, "FIN")) this.peerFin = end;
    if (segment.seq > this.rcvNxt) {
      // Ahead of a gap: keep it if the window has room, and name the gap again.
      if (end <= this.rcvNxt + WINDOW && segment.payload !== "" && !this.ahead.has(segment.seq)) {
        this.ahead.set(segment.seq, segment.payload);
        this.heldBack++;
      }
      this.acknowledge();
      return;
    }
    this.delivered += segment.payload;
    this.rcvNxt = end;
    for (let held = this.ahead.get(this.rcvNxt); held !== undefined; held = this.ahead.get(this.rcvNxt)) {
      this.ahead.delete(this.rcvNxt);
      this.delivered += held;
      this.rcvNxt += held.length;
    }
    if (this.peerFin === this.rcvNxt) {
      this.rcvNxt++;
      this.peerFin = undefined;
      if (this.current === "ESTABLISHED") this.moveTo("CLOSE_WAIT");
      else if (this.current === "FIN_WAIT_1") this.moveTo("CLOSING");
      else if (this.current === "FIN_WAIT_2") this.linger(now);
    }
    this.acknowledge();
  }

  // The peer has everything below `ack`.
  private acknowledged(ack: number, now: number): void {
    this.sndUna = ack;
    this.unacked = this.unacked.filter((entry) => entry.segment.seq + sequenceLength(entry.segment) > ack);
    if (this.current === "SYN_RCVD") this.moveTo("ESTABLISHED");
    if (this.finSeq !== undefined && ack === this.finSeq + 1) {
      if (this.current === "FIN_WAIT_1") this.moveTo("FIN_WAIT_2");
      else if (this.current === "LAST_ACK") this.moveTo("CLOSED");
      else if (this.current === "CLOSING") this.linger(now);
    }
  }

  private linger(now: number): void {
    this.moveTo("TIME_WAIT");
    this.lingerUntil = now + LINGER;
  }

  // Sends pending bytes while the window has room, then the FIN once close() has asked for it.
  private pump(now: number): void {
    const closing = this.current === "FIN_WAIT_1" || this.current === "LAST_ACK" || this.current === "CLOSING";
    if (!this.writable && !closing) return;
    while (this.pending !== "") {
      const room = this.sndUna + WINDOW - this.sndNxt;
      if (room <= 0) break;
      const size = Math.min(MSS, room, this.pending.length);
      this.sequenced(["ACK"], this.pending.slice(0, size), now);
      this.pending = this.pending.slice(size);
      this.peakInFlight = Math.max(this.peakInFlight, this.sndNxt - this.sndUna);
    }
    if (closing && this.pending === "" && this.finSeq === undefined) {
      this.finSeq = this.sndNxt;
      this.sequenced(["FIN", "ACK"], "", now);
    }
  }
}
