import { AmountError, CreditExceedsInvoiceError, LedgerError, SettledInvoiceError, UnknownInvoiceError } from "./errors.ts";
import { rateOf } from "./money.ts";

export interface Customer {
  readonly id: string;
  readonly name: string;
  readonly termsDays: number;
}

export interface InvoiceLine {
  readonly description: string;
  readonly quantity: number;
  readonly unitPrice: number;
  readonly taxBp: number;
}

export type InvoiceKind = "sale" | "late-fee";
export type Source = "payment" | "credit-note" | "credit-balance";

/** One amount taken off an invoice: by a payment, a credit note, or the customer's credit balance. */
export interface Applied {
  readonly day: number;
  readonly amount: number;
  readonly source: Source;
}

export class Invoice {
  readonly id: string;
  readonly customerId: string;
  readonly kind: InvoiceKind;
  readonly issuedOn: number;
  readonly dueOn: number;
  readonly lines: ReadonlyArray<InvoiceLine>;
  readonly net: number;
  readonly tax: number;
  dunningLevel = 0;
  private readonly applied: Applied[] = [];
  private appliedTotal = 0;
  private creditedTotal = 0;

  constructor(id: string, customerId: string, kind: InvoiceKind, issuedOn: number, dueOn: number, lines: ReadonlyArray<InvoiceLine>) {
    this.id = id;
    this.customerId = customerId;
    this.kind = kind;
    this.issuedOn = issuedOn;
    this.dueOn = dueOn;
    this.lines = lines;
    let net = 0;
    let tax = 0;
    for (const line of lines) {
      const amount = line.quantity * line.unitPrice;
      net += amount;
      tax += rateOf(amount, line.taxBp);
    }
    this.net = net;
    this.tax = tax;
  }

  get total(): number {
    return this.net + this.tax;
  }

  get open(): number {
    return this.total - this.appliedTotal;
  }

  get settled(): boolean {
    return this.open === 0;
  }

  /** The day the last amount was applied; meaningful once the invoice is settled. */
  get lastAppliedOn(): number {
    const last = this.applied.at(-1);
    return last === undefined ? this.issuedOn : last.day;
  }

  /** What was still open at the end of `day`, from the dated applications. */
  openAsOf(day: number): number {
    if (day < this.issuedOn) {
      return 0;
    }
    let open = this.total;
    for (const entry of this.applied) {
      if (entry.day <= day) {
        open -= entry.amount;
      }
    }
    return open;
  }

  /** What credit notes may still take off: the total less the notes already written. */
  get creditable(): number {
    return this.total - this.creditedTotal;
  }

  apply(entry: Applied): void {
    this.applied.push(entry);
    this.appliedTotal += entry.amount;
    this.creditedTotal += entry.source === "credit-note" ? entry.amount : 0;
  }
}

export interface Allocation {
  readonly invoiceId: string;
  readonly amount: number;
}

interface Dated {
  readonly day: number;
  readonly customerId: string;
}

export interface InvoiceEntry extends Dated {
  readonly kind: "invoice";
  readonly invoice: Invoice;
  readonly memo: string;
}

export interface PaymentEntry extends Dated {
  readonly kind: "payment";
  readonly ref: string;
  readonly amount: number;
  readonly allocations: ReadonlyArray<Allocation>;
  readonly toCredit: number;
}

export interface CreditNoteEntry extends Dated {
  readonly kind: "credit-note";
  readonly ref: string;
  readonly invoiceId: string;
  readonly amount: number;
  readonly reason: string;
  readonly toCredit: number;
}

export interface CreditAppliedEntry extends Dated {
  readonly kind: "credit-applied";
  readonly allocations: ReadonlyArray<Allocation>;
}

export type Entry = InvoiceEntry | PaymentEntry | CreditNoteEntry | CreditAppliedEntry;

export interface Totals {
  readonly invoiced: number;
  readonly received: number;
  readonly credited: number;
  readonly open: number;
  readonly unappliedCredit: number;
}

export class Ledger {
  readonly customers: Customer[] = [];
  /** In the order issued, which is also the order of their numbers. */
  readonly invoices: Invoice[] = [];
  private readonly creditByCustomer = new Map<string, number>();
  private readonly journal: Entry[] = [];
  private paymentCount = 0;
  private creditNoteCount = 0;

  addCustomer(id: string, name: string, termsDays: number): void {
    this.customers.push({ id, name, termsDays });
    this.creditByCustomer.set(id, 0);
  }

  get entries(): ReadonlyArray<Entry> {
    return this.journal;
  }

  customer(id: string): Customer {
    const customer = this.customers.find((candidate) => candidate.id === id);
    if (customer === undefined) {
      throw new LedgerError(`no customer ${id}`, 0);
    }
    return customer;
  }

  creditBalance(customerId: string): number {
    return this.creditByCustomer.get(customerId) ?? 0;
  }

  /** A customer's unsettled invoices, oldest due date first. */
  openInvoices(customerId: string): Invoice[] {
    const open = this.invoices.filter((invoice) => invoice.customerId === customerId && !invoice.settled);
    return open.sort((a, b) => a.dueOn - b.dueOn);
  }

  issue(customerId: string, day: number, lines: ReadonlyArray<InvoiceLine>, kind: InvoiceKind = "sale", memo: string = ""): Invoice {
    const customer = this.customer(customerId);
    const id = `INV-${(this.invoices.length + 1).toString().padStart(4, "0")}`;
    const dueOn = kind === "late-fee" ? day : day + customer.termsDays;
    const invoice = new Invoice(id, customerId, kind, day, dueOn, lines);
    this.invoices.push(invoice);
    this.journal.push({ kind: "invoice", day, customerId, invoice, memo });
    return invoice;
  }

  /**
   * Records a payment. With `targets` the money fills those invoices in the order given;
   * without, the customer's open invoices oldest first. Whatever is left over is kept as a
   * credit balance. Nothing is recorded when a target is refused.
   */
  receive(customerId: string, day: number, amount: number, targets: ReadonlyArray<string> = []): PaymentEntry {
    this.customer(customerId);
    if (amount <= 0) {
      throw new AmountError("payment", amount, day);
    }
    const invoices = targets.length === 0 ? this.openInvoices(customerId) : this.namedTargets(customerId, day, targets);
    const ref = `PAY-${(++this.paymentCount).toString().padStart(4, "0")}`;
    const [allocations, toCredit] = this.spread(invoices, amount, day, "payment");
    this.creditByCustomer.set(customerId, this.creditBalance(customerId) + toCredit);
    const entry: PaymentEntry = { kind: "payment", day, customerId, ref, amount, allocations, toCredit };
    this.journal.push(entry);
    return entry;
  }

  /**
   * Credits part of an invoice. The notes on one invoice never exceed its total; where the
   * invoice has already been paid, the part that no longer fits becomes a credit balance.
   */
  creditNote(invoiceId: string, day: number, amount: number, reason: string): CreditNoteEntry {
    const invoice = this.findInvoice(invoiceId, day, "in the ledger");
    if (amount <= 0) {
      throw new AmountError("credit note", amount, day);
    }
    if (amount > invoice.creditable) {
      throw new CreditExceedsInvoiceError(invoiceId, amount, invoice.creditable, day);
    }
    const ref = `CN-${(++this.creditNoteCount).toString().padStart(4, "0")}`;
    const customerId = invoice.customerId;
    const [, toCredit] = this.spread([invoice], amount, day, "credit-note");
    this.creditByCustomer.set(customerId, this.creditBalance(customerId) + toCredit);
    const entry: CreditNoteEntry = { kind: "credit-note", day, customerId, ref, invoiceId, amount, reason, toCredit };
    this.journal.push(entry);
    return entry;
  }

  /** Uses the customer's credit balance on their open invoices, oldest first. */
  applyCredit(customerId: string, day: number): ReadonlyArray<Allocation> {
    const available = this.creditBalance(customerId);
    if (available === 0) {
      return [];
    }
    const [allocations, left] = this.spread(this.openInvoices(customerId), available, day, "credit-balance");
    this.creditByCustomer.set(customerId, left);
    if (allocations.length > 0) {
      this.journal.push({ kind: "credit-applied", day, customerId, allocations });
    }
    return allocations;
  }

  totals(): Totals {
    let invoiced = 0;
    let received = 0;
    let credited = 0;
    for (const entry of this.journal) {
      if (entry.kind === "invoice") {
        invoiced += entry.invoice.total;
      } else if (entry.kind === "payment") {
        received += entry.amount;
      } else if (entry.kind === "credit-note") {
        credited += entry.amount;
      }
    }
    const open = this.invoices.reduce((sum, invoice) => sum + invoice.open, 0);
    const unappliedCredit = [...this.creditByCustomer.values()].reduce((sum, balance) => sum + balance, 0);
    return { invoiced, received, credited, open, unappliedCredit };
  }

  private findInvoice(invoiceId: string, day: number, detail: string): Invoice {
    const invoice = this.invoices.find((candidate) => candidate.id === invoiceId);
    if (invoice === undefined) {
      throw new UnknownInvoiceError(invoiceId, day, detail);
    }
    return invoice;
  }

  private namedTargets(customerId: string, day: number, targets: ReadonlyArray<string>): Invoice[] {
    const invoices: Invoice[] = [];
    for (const invoiceId of targets) {
      const invoice = this.findInvoice(invoiceId, day, "in the ledger");
      if (invoice.customerId !== customerId) {
        throw new UnknownInvoiceError(invoiceId, day, `on the account of ${customerId}`);
      }
      if (invoice.settled) {
        throw new SettledInvoiceError(invoiceId, day, invoice.lastAppliedOn);
      }
      invoices.push(invoice);
    }
    return invoices;
  }

  /** Fills the invoices in order; returns what went where and the amount left over. */
  private spread(invoices: ReadonlyArray<Invoice>, amount: number, day: number, source: Source): [Allocation[], number] {
    const allocations: Allocation[] = [];
    let left = amount;
    for (const invoice of invoices) {
      const part = Math.min(left, invoice.open);
      if (part > 0) {
        invoice.apply({ day, amount: part, source });
        allocations.push({ invoiceId: invoice.id, amount: part });
        left -= part;
      }
    }
    return [allocations, left];
  }
}
