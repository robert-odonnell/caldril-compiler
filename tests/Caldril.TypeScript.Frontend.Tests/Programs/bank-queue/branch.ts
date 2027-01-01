import { Random } from "./random.ts";

export type Errand = "deposit" | "withdrawal" | "transfer" | "mortgage";

export interface Customer {
  readonly id: number;
  readonly errand: Errand;
  readonly arrivedAt: number;
  readonly serviceTime: number;
  readonly patience: number;
}

export interface Teller {
  readonly name: string;
  readonly handles: readonly Errand[];
  current: Customer | null;
  busyUntil: number;
  served: number;
  busyTicks: number;
}

export interface BranchReport {
  arrived: number;
  served: number;
  abandoned: number;
  stillWaiting: number;
  totalWait: number;
  longestWait: number;
  longestQueue: number;
  waitsByErrand: Map<Errand, number[]>;
}

const SERVICE_TIMES: Record<Errand, [number, number]> = {
  deposit: [2, 4],
  withdrawal: [1, 3],
  transfer: [3, 6],
  mortgage: [8, 14],
};

export class Branch {
  readonly tellers: Teller[];
  private readonly queue: Customer[] = [];
  private readonly random: Random;
  private readonly report: BranchReport;
  private nextId = 1;
  private readonly log: string[] = [];

  constructor(seed: number, tellers: readonly { name: string; handles: readonly Errand[] }[]) {
    this.random = new Random(seed);
    this.tellers = tellers.map((t): Teller => ({
      name: t.name,
      handles: t.handles,
      current: null,
      busyUntil: 0,
      served: 0,
      busyTicks: 0,
    }));
    this.report = {
      arrived: 0,
      served: 0,
      abandoned: 0,
      stillWaiting: 0,
      totalWait: 0,
      longestWait: 0,
      longestQueue: 0,
      waitsByErrand: new Map<Errand, number[]>(),
    };
  }

  private arrive(tick: number, busy: boolean): void {
    const arrivals = busy ? this.random.between(0, 2) : this.random.chance(1, 3) ? 1 : 0;
    for (let i = 0; i < arrivals; i++) {
      const errand = this.random.pick<Errand>([
        "deposit",
        "deposit",
        "withdrawal",
        "withdrawal",
        "withdrawal",
        "transfer",
        "mortgage",
      ]);
      const [low, high] = SERVICE_TIMES[errand];
      const customer: Customer = {
        id: this.nextId++,
        errand,
        arrivedAt: tick,
        serviceTime: this.random.between(low, high),
        patience: this.random.between(6, 20),
      };
      this.queue.push(customer);
      this.report.arrived++;
    }
    if (this.queue.length > this.report.longestQueue) {
      this.report.longestQueue = this.queue.length;
    }
  }

  private finish(tick: number): void {
    for (const teller of this.tellers) {
      if (teller.current !== null && teller.busyUntil <= tick) {
        teller.served++;
        this.report.served++;
        teller.current = null;
      }
    }
  }

  private abandon(tick: number): void {
    for (let i = this.queue.length - 1; i >= 0; i--) {
      const customer = this.queue[i];
      if (tick - customer.arrivedAt > customer.patience) {
        this.queue.splice(i, 1);
        this.report.abandoned++;
        this.log.push(
          "t=" + String(tick) + " customer " + String(customer.id) + " gave up on a " + customer.errand,
        );
      }
    }
  }

  private assign(tick: number): void {
    for (const teller of this.tellers) {
      if (teller.current !== null) {
        continue;
      }
      const index = this.queue.findIndex((customer) => teller.handles.includes(customer.errand));
      if (index < 0) {
        continue;
      }
      const customer = this.queue.splice(index, 1)[0];
      const wait = tick - customer.arrivedAt;
      teller.current = customer;
      teller.busyUntil = tick + customer.serviceTime;
      teller.busyTicks += customer.serviceTime;
      this.report.totalWait += wait;
      if (wait > this.report.longestWait) {
        this.report.longestWait = wait;
      }
      const waits = this.report.waitsByErrand.get(customer.errand);
      if (waits === undefined) {
        this.report.waitsByErrand.set(customer.errand, [wait]);
      } else {
        waits.push(wait);
      }
    }
  }

  run(ticks: number, rushFrom: number, rushTo: number): BranchReport {
    for (let tick = 0; tick < ticks; tick++) {
      this.finish(tick);
      this.arrive(tick, tick >= rushFrom && tick < rushTo);
      this.abandon(tick);
      this.assign(tick);
    }
    this.report.stillWaiting = this.queue.length;
    return this.report;
  }

  events(): readonly string[] {
    return this.log;
  }
}
