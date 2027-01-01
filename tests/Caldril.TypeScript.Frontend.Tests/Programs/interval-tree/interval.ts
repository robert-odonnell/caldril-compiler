/** A closed interval: both end points belong to it. */
export interface Interval {
  readonly low: number;
  readonly high: number;
}

/** `seq` is the insertion number, which keeps equal intervals apart and in a fixed order. */
export interface Keyed extends Interval {
  readonly seq: number;
}

/** A stored interval and what it carries. */
export interface Entry<T> extends Keyed {
  readonly payload: T;
}

export class IntervalError extends Error {
  readonly low: number;
  readonly high: number;

  constructor(name: string, low: number, high: number, message: string) {
    super(message);
    this.name = name;
    this.low = low;
    this.high = high;
  }
}

export class InvertedIntervalError extends IntervalError {
  constructor(low: number, high: number) {
    super("InvertedIntervalError", low, high, `[${low},${high}] ends before it starts`);
  }
}

function notFoundDetail(sameEndPoints: number): string {
  return sameEndPoints === 0 ? "is not stored" : `is stored ${sameEndPoints} time(s), but not with that payload`;
}

export class IntervalNotFoundError extends IntervalError {
  /** How many stored intervals had these end points but another payload. */
  readonly sameEndPoints: number;

  constructor(low: number, high: number, sameEndPoints: number) {
    super("IntervalNotFoundError", low, high, `[${low},${high}] ${notFoundDetail(sameEndPoints)}`);
    this.sameEndPoints = sameEndPoints;
  }
}

export function checkInterval(low: number, high: number): void {
  if (high < low) {
    throw new InvertedIntervalError(low, high);
  }
}

export function overlaps(a: Interval, b: Interval): boolean {
  return a.low <= b.high && b.low <= a.high;
}

/** Orders by start, then end, then insertion number. */
export function compareKeys(a: Keyed, b: Keyed): number {
  if (a.low !== b.low) {
    return a.low < b.low ? -1 : 1;
  }
  if (a.high !== b.high) {
    return a.high < b.high ? -1 : 1;
  }
  return a.seq - b.seq;
}
