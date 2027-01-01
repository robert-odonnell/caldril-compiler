import type { SagaStep } from "./saga.ts";
import type { InventoryService, PaymentService, ShippingService } from "./services.ts";

export interface Order {
  readonly id: string;
  readonly customer: string;
  readonly sku: string;
  readonly quantity: number;
  readonly unitCents: number;
  readonly region: string;
}

/** What the steps of one order's saga learn as they go, and need again to undo their work. */
export interface OrderContext {
  readonly order: Order;
  reservation?: string;
  payment?: string;
  tracking?: string;
}

export function money(cents: number): string {
  return `${Math.floor(cents / 100)}.${String(cents % 100).padStart(2, "0")}`;
}

/** A step that works through one of the services. */
abstract class ServiceStep<S> implements SagaStep<OrderContext> {
  abstract readonly name: string;
  protected readonly service: S;

  constructor(service: S) {
    this.service = service;
  }

  abstract execute(context: OrderContext): Promise<string>;
}

export class ReserveStock extends ServiceStep<InventoryService> {
  readonly name = "reserve-stock";

  async execute(context: OrderContext): Promise<string> {
    const { sku, quantity } = context.order;
    const reservation = await this.service.reserve(sku, quantity);
    context.reservation = reservation;
    return `${reservation} holds ${quantity} x ${sku}`;
  }

  async compensate(context: OrderContext): Promise<string> {
    const reservation = context.reservation;
    if (reservation === undefined) {
      return "nothing was reserved";
    }
    await this.service.release(reservation);
    context.reservation = undefined;
    return `released ${reservation}`;
  }
}

export class ChargePayment extends ServiceStep<PaymentService> {
  readonly name = "charge-payment";

  async execute(context: OrderContext): Promise<string> {
    const { customer, quantity, unitCents } = context.order;
    const payment = await this.service.charge(customer, quantity * unitCents);
    context.payment = payment;
    return `${payment} charged ${money(quantity * unitCents)} to ${customer}`;
  }

  async compensate(context: OrderContext): Promise<string> {
    const payment = context.payment;
    if (payment === undefined) {
      return "nothing was charged";
    }
    const refunded = await this.service.refund(payment);
    context.payment = undefined;
    return `refunded ${money(refunded)} of ${payment}`;
  }
}

/** The receipt goes out by mail, so there is nothing to take back: the step has no compensation. */
export class SendReceipt implements SagaStep<OrderContext> {
  readonly compensate = undefined;
  readonly name = "send-receipt";
  private readonly outbox: string[];

  constructor(outbox: string[]) {
    this.outbox = outbox;
  }

  async execute(context: OrderContext): Promise<string> {
    this.outbox.push(`receipt for ${context.order.id} to ${context.order.customer}`);
    return `receipt ${this.outbox.length} sent`;
  }
}

export class BookShipment extends ServiceStep<ShippingService> {
  readonly name = "book-shipment";

  async execute(context: OrderContext): Promise<string> {
    const tracking = await this.service.book(context.order.region);
    context.tracking = tracking;
    return `tracking ${tracking}`;
  }

  async compensate(context: OrderContext): Promise<string> {
    const tracking = context.tracking;
    if (tracking === undefined) {
      return "nothing was booked";
    }
    await this.service.cancel(tracking);
    context.tracking = undefined;
    return `cancelled ${tracking}`;
  }
}

/** Loading the truck is the last step, so it never needs undoing; it fails when the dock is down. */
export class LoadParcel extends ServiceStep<ShippingService> {
  readonly compensate = undefined;
  readonly name = "load-parcel";

  async execute(context: OrderContext): Promise<string> {
    const parcels = await this.service.load();
    return `${context.order.quantity} x ${context.order.sku} on the truck, ${parcels} shipment aboard`;
  }
}
