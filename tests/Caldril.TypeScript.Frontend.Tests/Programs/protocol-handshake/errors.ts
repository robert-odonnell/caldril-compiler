import type { State } from "./segment.ts";

// What the transport raises. Each error names the endpoint and the state it was in.
export class TransportError extends Error {
  readonly endpoint: string;
  readonly state: State;

  constructor(endpoint: string, state: State, message: string) {
    super(message);
    this.name = "TransportError";
    this.endpoint = endpoint;
    this.state = state;
  }
}

export class NotConnectedError extends TransportError {
  constructor(endpoint: string, state: State, operation: string) {
    super(endpoint, state, `cannot ${operation}: no connection is established`);
    this.name = "NotConnectedError";
  }
}

export class ConnectionClosedError extends TransportError {
  constructor(endpoint: string, state: State, operation: string) {
    super(endpoint, state, `cannot ${operation}: this side is closed`);
    this.name = "ConnectionClosedError";
  }
}

export type LossReason = "refused" | "reset by peer" | "timed out";

// The connection ended without a close: the peer refused or reset it, or stopped answering.
export class ConnectionLostError extends TransportError {
  readonly reason: LossReason;

  constructor(endpoint: string, state: State, reason: LossReason, detail: string) {
    super(endpoint, state, `connection ${reason}${detail}`);
    this.name = "ConnectionLostError";
    this.reason = reason;
  }
}
