export type JobState =
  | { readonly type: "waiting"; readonly runAt: number }
  | { readonly type: "running"; readonly attempt: number }
  | { readonly type: "done"; readonly result: unknown; readonly attempts: number }
  | { readonly type: "failed"; readonly errors: readonly string[] };

export interface Job<Name extends string = string, Payload = unknown> {
  readonly id: number;
  readonly name: Name;
  readonly payload: Payload;
  readonly priority: number;
  state: JobState;
}

export interface Backoff {
  delay(attempt: number): number;
}

export const fixed = (ms: number): Backoff => ({ delay: () => ms });
export const exponential = (base: number, max = Infinity): Backoff => ({ delay: attempt => Math.min(max, base * 2 ** (attempt - 1)) });

export class PermanentError extends Error {}
