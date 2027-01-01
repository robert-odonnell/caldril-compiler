export type Movement =
  | { kind: "receive"; units: number; delivery: string }
  | { kind: "reserve"; units: number; job: string }
  | { kind: "release"; units: number; job: string }
  | { kind: "ship"; units: number; job: string };

interface Balance {
  onHand: number;
  reserved: number;
}

export class Warehouse {
  private bins = new Map<string, Balance>();

  private journal: string[] = [];

  history(): readonly string[] {
    return this.journal;
  }

  post(sku: string, move: Movement): string {
    const balance = this.bins.get(sku) ?? { onHand: 0, reserved: 0 };
    const { onHand, reserved } = balance;
    if (!Number.isInteger(move.units) || move.units <= 0) {
      return "invalid quantity";
    }
    switch (move.kind) {
      case "receive":
        balance.onHand += move.units;
        break;
      case "reserve":
        if (move.units > onHand - reserved) return "short stock";
        balance.reserved += move.units;
        break;
      case "release":
        if (move.units > reserved) return "short reservation";
        balance.reserved -= move.units;
        break;
      case "ship":
        if (move.units > reserved) return "short reservation";
        balance.reserved -= move.units;
        balance.onHand -= move.units;
        break;
    }
    const reference = move.kind === "receive" ? move.delivery : move.job;
    this.journal.push(`${reference}: ${move.kind} ${move.units} ${sku}`);
    this.bins.set(sku, balance);
    return "posted";
  }

  snapshot(sku: string): Balance {
    const bin = this.bins.get(sku);
    return bin === undefined ? { onHand: 0, reserved: 0 } : { ...bin };
  }
}
