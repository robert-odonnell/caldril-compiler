/** Something that can be read and depended on: a signal or a computed value. */
export interface Source {
  readonly name: string;
  /** Grows by one each time the value changes. */
  version(): number;
  /** Brings the value, and so the version, up to date. */
  refresh(): void;
  subscribe(observer: Observer): void;
  unsubscribe(observer: Observer): void;
}

/** Something that reads sources while it runs: a computed value or an effect. */
export interface Observer {
  readonly name: string;
  /** Records a source read while the observer runs. */
  depend(source: Source): void;
  /** Tells the observer that one of its sources may have changed. */
  invalidate(): void;
}

export interface Job {
  run(): void;
}

export class CycleError extends Error {
  readonly path: readonly string[];

  constructor(path: readonly string[]) {
    super(`dependency cycle: ${path.join(" -> ")}`);
    this.name = "CycleError";
    this.path = path;
  }
}

/**
 * The tracking context shared by the cells of one program: who is running (so that reads can be
 * recorded), which effects are waiting, and how often each node has run.
 */
export class Runtime {
  private readonly running: Observer[] = [];
  private readonly evaluating: string[] = [];
  private queue: Job[] = [];
  private batchDepth = 0;
  private flushing = false;
  private runs = new Map<string, number>();

  /** Records a read of `source` for the observer that is running, if there is one. */
  track(source: Source): void {
    const observer = this.running.at(-1);
    if (observer !== undefined) {
      observer.depend(source);
    }
  }

  /** Runs `body` with `observer` collecting what it reads, and counts the run. */
  observe<T>(observer: Observer, body: () => T): T {
    this.runs.set(observer.name, (this.runs.get(observer.name) ?? 0) + 1);
    this.running.push(observer);
    try {
      return body();
    } finally {
      this.running.pop();
    }
  }

  /** Runs `body` while `name` is being brought up to date; a nested request for `name` is a cycle. */
  evaluate<T>(name: string, body: () => T): T {
    this.evaluating.push(name);
    try {
      return body();
    } finally {
      this.evaluating.pop();
    }
  }

  cycleThrough(name: string): CycleError {
    const start = this.evaluating.indexOf(name);
    return new CycleError([...this.evaluating.slice(start < 0 ? 0 : start), name]);
  }

  schedule(job: Job): void {
    this.queue.push(job);
  }

  /** Holds effects back until `body` has made all of its changes. */
  batch(body: () => void): void {
    this.batchDepth++;
    try {
      body();
    } finally {
      this.batchDepth--;
      this.flush();
    }
  }

  /** Runs the waiting effects, unless a batch is open or a flush is already under way. */
  flush(): void {
    if (this.batchDepth > 0 || this.flushing) {
      return;
    }
    this.flushing = true;
    try {
      for (let round = 0; this.queue.length > 0; round++) {
        if (round === 50) {
          throw new Error("effects keep invalidating one another");
        }
        const jobs = this.queue;
        this.queue = [];
        for (const job of jobs) {
          job.run();
        }
      }
    } finally {
      this.flushing = false;
    }
  }

  /** The runs counted since the last call, by node name. */
  takeRuns(): ReadonlyMap<string, number> {
    const runs = this.runs;
    this.runs = new Map<string, number>();
    return runs;
  }
}
