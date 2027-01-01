import { percentOf } from "./money.ts";

export type Stage = "pre-tax" | "post-tax";

export type Deduction =
  | { readonly kind: "flat"; readonly code: string; readonly label: string; readonly stage: Stage; readonly amount: number }
  | {
      readonly kind: "percent";
      readonly code: string;
      readonly label: string;
      readonly stage: Stage;
      readonly rateBp: number;
      readonly annualCap?: number;
    }
  | {
      readonly kind: "wage-base";
      readonly code: string;
      readonly label: string;
      readonly stage: Stage;
      readonly rateBp: number;
      readonly wageBase: number;
    }
  | { readonly kind: "repayment"; readonly code: string; readonly label: string; readonly total: number; readonly perPeriod: number };

export interface Withheld {
  readonly code: string;
  readonly label: string;
  readonly amount: number;
  readonly note?: string;
}

// What the year so far looks like for one employee and one deduction.
export interface YearToDate {
  readonly grossBefore: number;
  readonly withheldBefore: number;
}

export function stageOf(deduction: Deduction): Stage {
  return deduction.kind === "repayment" ? "post-tax" : deduction.stage;
}

// The amount one deduction asks for this period, before the limit of the pay that is left,
// and a note (empty when there is nothing to say) when a year-to-date cap changed it.
export function assess(deduction: Deduction, gross: number, year: YearToDate): [number, string] {
  switch (deduction.kind) {
    case "flat":
      return [deduction.amount, ""];
    case "percent": {
      const wanted = percentOf(gross, deduction.rateBp);
      if (deduction.annualCap === undefined) {
        return [wanted, ""];
      }
      const room = Math.max(0, deduction.annualCap - year.withheldBefore);
      return wanted > room ? [room, "annual cap"] : [wanted, ""];
    }
    case "wage-base": {
      const wages = Math.max(0, Math.min(gross, deduction.wageBase - year.grossBefore));
      return [percentOf(wages, deduction.rateBp), wages < gross ? "wage base" : ""];
    }
    case "repayment": {
      const owed = Math.max(0, deduction.total - year.withheldBefore);
      return owed <= deduction.perPeriod ? [owed, "last instalment"] : [deduction.perPeriod, ""];
    }
    default: {
      const unreachable: never = deduction;
      return unreachable;
    }
  }
}

// Withholds as much of the assessed amount as the remaining pay covers.
export function withhold(deduction: Deduction, gross: number, available: number, year: YearToDate): Withheld {
  const [wanted, capNote] = assess(deduction, gross, year);
  const amount = Math.min(wanted, available);
  const note = wanted > available ? "limited by pay left" : capNote;
  const item = { code: deduction.code, label: deduction.label, amount };
  return note === "" ? item : { ...item, note };
}
