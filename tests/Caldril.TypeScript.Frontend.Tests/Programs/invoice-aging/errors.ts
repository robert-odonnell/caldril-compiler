export class LedgerError extends Error {
  readonly day: number;

  constructor(message: string, day: number) {
    super(message);
    this.name = "LedgerError";
    this.day = day;
  }
}

export class UnknownInvoiceError extends LedgerError {
  readonly invoiceId: string;

  constructor(invoiceId: string, day: number, detail: string) {
    super(`no invoice ${invoiceId} ${detail}`, day);
    this.name = "UnknownInvoiceError";
    this.invoiceId = invoiceId;
  }
}

export class SettledInvoiceError extends LedgerError {
  readonly invoiceId: string;
  readonly settledOn: number;

  constructor(invoiceId: string, day: number, settledOn: number) {
    super(`invoice ${invoiceId} was settled on day ${settledOn}`, day);
    this.name = "SettledInvoiceError";
    this.invoiceId = invoiceId;
    this.settledOn = settledOn;
  }
}

export class AmountError extends LedgerError {
  readonly amount: number;

  constructor(what: string, amount: number, day: number) {
    super(`${what} must be positive`, day);
    this.name = "AmountError";
    this.amount = amount;
  }
}

export class CreditExceedsInvoiceError extends LedgerError {
  readonly invoiceId: string;
  readonly requested: number;
  readonly creditable: number;

  constructor(invoiceId: string, requested: number, creditable: number, day: number) {
    super(`credit note exceeds invoice ${invoiceId}`, day);
    this.name = "CreditExceedsInvoiceError";
    this.invoiceId = invoiceId;
    this.requested = requested;
    this.creditable = creditable;
  }
}
