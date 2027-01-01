import { AddressRejected, FatalError, OutOfStock, PaymentDeclined, ServiceBusy, ServiceTimeout } from "./errors.ts";

/** Simulated time in milliseconds: it moves only when something sleeps. */
export class Clock {
  private time = 0;

  now(): number {
    return this.time;
  }

  async sleep(ms: number): Promise<void> {
    this.time += ms;
  }
}

export type Fault = "timeout" | "busy" | "broken";

/** Scripted failures: for an operation such as "payments.charge", the faults of its next calls. */
export class FaultScript {
  private readonly pending = new Map<string, Fault[]>();

  constructor(faults: readonly (readonly [string, readonly Fault[]])[]) {
    for (const [operation, sequence] of faults) {
      this.pending.set(operation, [...sequence]);
    }
  }

  /** The fault scripted for the next call of the operation, if any is left. */
  next(operation: string): Fault | undefined {
    const queue = this.pending.get(operation);
    return queue === undefined || queue.length === 0 ? undefined : queue.shift();
  }
}

const TIMEOUT = 500;

abstract class SimulatedService {
  readonly name: string;
  protected readonly clock: Clock;
  private readonly script: FaultScript;
  /** Round trips made so far, failed ones included. */
  calls = 0;

  constructor(name: string, clock: Clock, script: FaultScript) {
    this.name = name;
    this.clock = clock;
    this.script = script;
  }

  /** One round trip to the service: it takes `latency` ms, or fails as the script says. */
  protected async roundTrip(operation: string, latency: number): Promise<void> {
    this.calls++;
    const fault = this.script.next(`${this.name}.${operation}`);
    if (fault === undefined) {
      await this.clock.sleep(latency);
      return;
    }
    switch (fault) {
      case "timeout":
        await this.clock.sleep(TIMEOUT);
        throw new ServiceTimeout(this.name, operation, TIMEOUT);
      case "busy":
        await this.clock.sleep(5);
        throw new ServiceBusy(this.name, operation, 250);
      case "broken":
        throw new FatalError(this.name, `${this.name}.${operation} is out of service`);
      default: {
        const unreachable: never = fault;
        return unreachable;
      }
    }
  }
}

interface Reservation {
  readonly sku: string;
  readonly quantity: number;
}

export class InventoryService extends SimulatedService {
  private readonly stock = new Map<string, number>();
  private readonly reservations = new Map<string, Reservation>();

  constructor(clock: Clock, script: FaultScript, stock: readonly (readonly [string, number])[]) {
    super("inventory", clock, script);
    for (const [sku, quantity] of stock) {
      this.stock.set(sku, quantity);
    }
  }

  async reserve(sku: string, quantity: number): Promise<string> {
    await this.roundTrip("reserve", 20);
    const available = this.stock.get(sku) ?? 0;
    if (available < quantity) {
      throw new OutOfStock(sku, quantity, available);
    }
    this.stock.set(sku, available - quantity);
    const id = `R${this.reservations.size + 1}`;
    this.reservations.set(id, { sku, quantity });
    return id;
  }

  async release(id: string): Promise<void> {
    await this.roundTrip("release", 20);
    const reservation = this.reservations.get(id);
    if (reservation === undefined) {
      throw new FatalError(this.name, `no reservation ${id}`);
    }
    this.reservations.delete(id);
    this.stock.set(reservation.sku, (this.stock.get(reservation.sku) ?? 0) + reservation.quantity);
  }

  free(sku: string): number {
    return this.stock.get(sku) ?? 0;
  }

  held(sku: string): number {
    const held = [...this.reservations.values()].filter((reservation) => reservation.sku === sku);
    return held.reduce((total, reservation) => total + reservation.quantity, 0);
  }
}

interface Payment {
  readonly customer: string;
  readonly amount: number;
}

export class PaymentService extends SimulatedService {
  private readonly balances = new Map<string, number>();
  private readonly payments = new Map<string, Payment>();

  constructor(clock: Clock, script: FaultScript, balances: readonly (readonly [string, number])[]) {
    super("payments", clock, script);
    for (const [customer, cents] of balances) {
      this.balances.set(customer, cents);
    }
  }

  async charge(customer: string, amount: number): Promise<string> {
    await this.roundTrip("charge", 120);
    const balance = this.balances.get(customer) ?? 0;
    if (balance < amount) {
      throw new PaymentDeclined(customer, amount - balance);
    }
    this.balances.set(customer, balance - amount);
    const id = `P${this.payments.size + 1}`;
    this.payments.set(id, { customer, amount });
    return id;
  }

  async refund(id: string): Promise<number> {
    await this.roundTrip("refund", 120);
    const payment = this.payments.get(id);
    if (payment === undefined) {
      throw new FatalError(this.name, `no payment ${id}`);
    }
    this.payments.delete(id);
    this.balances.set(payment.customer, (this.balances.get(payment.customer) ?? 0) + payment.amount);
    return payment.amount;
  }

  balance(customer: string): number {
    return this.balances.get(customer) ?? 0;
  }

  /** The sum of the payments that were charged and not refunded. */
  get collected(): number {
    return [...this.payments.values()].reduce((total, payment) => total + payment.amount, 0);
  }
}

export class ShippingService extends SimulatedService {
  private readonly regions: readonly string[];
  private readonly shipments = new Set<string>();
  private booked = 0;

  constructor(clock: Clock, script: FaultScript, regions: readonly string[]) {
    super("shipping", clock, script);
    this.regions = regions;
  }

  async book(region: string): Promise<string> {
    await this.roundTrip("book", 60);
    if (!this.regions.includes(region)) {
      throw new AddressRejected(region);
    }
    this.booked++;
    const tracking = `T${this.booked}-${region}`;
    this.shipments.add(tracking);
    return tracking;
  }

  async cancel(tracking: string): Promise<void> {
    await this.roundTrip("cancel", 60);
    this.shipments.delete(tracking);
  }

  /** Puts the parcels of the booked shipments on the truck. */
  async load(): Promise<number> {
    await this.roundTrip("load", 30);
    return this.shipments.size;
  }

  get open(): number {
    return this.shipments.size;
  }
}
