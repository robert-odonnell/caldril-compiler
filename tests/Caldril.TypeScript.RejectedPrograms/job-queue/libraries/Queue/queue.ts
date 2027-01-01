import type { Clock } from "./clock.ts";
import { exponential, PermanentError, type Backoff, type Job, type JobState } from "./job.ts";

export interface JobContext {
  readonly attempt: number;
  readonly clock: Clock;
  progress(note: string): void;
}

export type Handlers<Jobs> = { readonly [K in keyof Jobs]: (payload: Jobs[K], context: JobContext) => Promise<unknown> | unknown };

export interface QueueEvents {
  started: [job: Job, attempt: number];
  progress: [job: Job, note: string];
  retrying: [job: Job, inMs: number, error: Error];
  finished: [job: Job];
}

type Listener<A extends unknown[]> = (...args: A) => void;

export interface QueueOptions {
  readonly clock: Clock;
  readonly concurrency?: number;
  readonly attempts?: number;
  readonly backoff?: Backoff;
}

export class Queue<Jobs extends Record<string, unknown>> {
  private readonly jobs: Job[] = [];
  private listeners: { [E in keyof QueueEvents]?: Listener<QueueEvents[E]>[] } = {};
  private readonly settings: Required<QueueOptions>;

  constructor(private readonly handlers: Handlers<Jobs>, options: QueueOptions) {
    this.settings = { concurrency: 2, attempts: 3, backoff: exponential(100), ...options };
  }

  on<E extends keyof QueueEvents>(event: E, listener: Listener<QueueEvents[E]>): this {
    const listeners: Listener<QueueEvents[E]>[] = (this.listeners[event] as Listener<QueueEvents[E]>[] | undefined) ?? [];
    this.listeners = { ...this.listeners, [event]: [...listeners, listener] };
    return this;
  }

  add<K extends keyof Jobs & string>(name: K, payload: Jobs[K], { priority = 0, delay = 0 } = {}): Job<K, Jobs[K]> {
    const job: Job<K, Jobs[K]> = { id: this.jobs.length + 1, name, payload, priority, state: { type: "waiting", runAt: this.settings.clock.now() + delay } };
    this.jobs.push(job);
    return job;
  }

  async drain(): Promise<Map<JobState["type"], number>> {
    await Promise.all(Array.from({ length: this.settings.concurrency }, () => this.work()));
    const counts = new Map<JobState["type"], number>();
    for (const { state } of this.jobs) counts.set(state.type, (counts.get(state.type) ?? 0) + 1);
    return counts;
  }

  private async work(): Promise<void> {
    const { clock } = this.settings;
    for (;;) {
      const waiting = this.jobs.filter(j => j.state.type === "waiting");
      if (waiting.length === 0) return;
      const runAt = (job: Job) => (job.state.type === "waiting" ? job.state.runAt : Infinity);
      const ready = waiting.filter(j => runAt(j) <= clock.now()).sort((a, b) => (a.priority === b.priority ? a.id - b.id : b.priority - a.priority))[0];
      if (ready) await this.run(ready);
      else await clock.sleep(Math.min(...waiting.map(runAt)) - clock.now());
    }
  }

  private async run(job: Job): Promise<void> {
    const { clock, attempts, backoff } = this.settings;
    const errors: string[] = [];
    for (let attempt = 1; ; attempt++) {
      job.state = { type: "running", attempt };
      this.emit("started", job, attempt);
      try {
        const handler = this.handlers[job.name] as (payload: unknown, context: JobContext) => unknown;
        const result = await handler(job.payload, { attempt, clock, progress: note => this.emit("progress", job, note) });
        job.state = { type: "done", result, attempts: attempt };
        break;
      } catch (thrown) {
        const error = thrown instanceof Error ? thrown : new Error(String(thrown));
        errors.push(error.message);
        if (error instanceof PermanentError || attempt === attempts) {
          job.state = { type: "failed", errors };
          break;
        }
        const delay = backoff.delay(attempt);
        this.emit("retrying", job, delay, error);
        await clock.sleep(delay);
      }
    }
    this.emit("finished", job);
  }

  private emit<E extends keyof QueueEvents>(event: E, ...args: QueueEvents[E]): void {
    for (const listener of this.listeners[event] ?? []) listener(...args);
  }
}
