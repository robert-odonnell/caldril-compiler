export class BillingError extends Error {
  readonly account: string;
  readonly day: number;

  constructor(name: string, message: string, account: string, day: number) {
    super(message);
    this.name = name;
    this.account = account;
    this.day = day;
  }
}

export class SeatsInUseError extends BillingError {
  readonly allowed: number;
  readonly inUse: number;

  constructor(account: string, day: number, allowed: number, inUse: number) {
    super("SeatsInUseError", `the change leaves ${allowed} seats but ${inUse} are in use`, account, day);
    this.allowed = allowed;
    this.inUse = inUse;
  }
}

export class CouponExpiredError extends BillingError {
  readonly code: string;
  readonly expiredOn: number;

  constructor(account: string, day: number, code: string, expiredOn: number) {
    super("CouponExpiredError", `coupon ${code} expired on day ${expiredOn}`, account, day);
    this.code = code;
    this.expiredOn = expiredOn;
  }
}

export class AccountClosedError extends BillingError {
  readonly status: string;
  readonly closedOn: number;

  constructor(account: string, day: number, status: string, closedOn: number) {
    super("AccountClosedError", `the account was ${status} on day ${closedOn}`, account, day);
    this.status = status;
    this.closedOn = closedOn;
  }
}
