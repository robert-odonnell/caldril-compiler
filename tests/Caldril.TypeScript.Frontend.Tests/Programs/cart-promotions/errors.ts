export class CartError extends Error {
  readonly sku: string;

  constructor(sku: string, message: string) {
    super(message);
    this.name = "CartError";
    this.sku = sku;
  }
}

export class CouponError extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.name = "CouponError";
    this.code = code;
  }
}

export class UnknownCouponError extends CouponError {
  constructor(code: string) {
    super(code, `there is no coupon ${code}`);
    this.name = "UnknownCouponError";
  }
}

export class ExpiredCouponError extends CouponError {
  readonly expiredOn: number;
  readonly today: number;

  constructor(code: string, expiredOn: number, today: number) {
    super(code, `coupon ${code} expired ${today - expiredOn} day(s) ago`);
    this.name = "ExpiredCouponError";
    this.expiredOn = expiredOn;
    this.today = today;
  }
}

export class CouponNotApplicableError extends CouponError {
  readonly shortBy: number;

  constructor(code: string, reason: string, shortBy: number) {
    super(code, `coupon ${code} ${reason}`);
    this.name = "CouponNotApplicableError";
    this.shortBy = shortBy;
  }
}
