import { Warehouse, type Movement } from "./stock.ts";
import { Table } from "./table.ts";

type Part = { sku: string; units: number };
type Reservation = { job: string; parts: Part[] };

class Workshop {
  readonly store = new Warehouse();
  private held = new Map<string, Reservation>();
  private recipes = new Map<string, Part[]>();
  recipe(name: string, parts: Part[]): void {
    this.recipes.set(name, parts);
  }
  reserve(job: string, kits: string[]): void {
    if (this.held.has(job)) throw new Error("already reserved " + job);
    const needed = new Map<string, number>();
    for (const kit of kits) {
      const parts = this.recipes.get(kit);
      if (parts === undefined) throw new Error("unknown kit " + kit);
      for (const p of parts)
        needed.set(p.sku, (needed.get(p.sku) ?? 0) + p.units);
    }
    const parts: Part[] = [];
    for (const [sku, units] of needed) {
      const { onHand, reserved } = this.store.snapshot(sku);
      if (units > onHand - reserved)
        throw new Error(
          `${job} needs ${units} ${sku}, available ${onHand - reserved}`,
        );
      parts.push({ sku, units });
    }
    this.post(parts, (units) => ({ kind: "reserve", units, job }));
    this.held.set(job, { job, parts });
    console.log("held " + job + " " + kits.join("+"));
  }
  finish(job: string, kind: "ship" | "release"): void {
    const hold = this.held.get(job);
    if (hold === undefined) throw new Error("unknown job " + job);
    if (kind === "ship")
      this.post(hold.parts, (units) => ({ kind: "ship", units, job }));
    else this.post(hold.parts, (units) => ({ kind: "release", units, job }));
    this.held.delete(job);
    console.log(kind + " " + job);
  }
  private post(parts: Part[], makeMovement: (units: number) => Movement): void {
    for (const { sku, units } of parts) {
      const status = this.store.post(sku, makeMovement(units));
      if (status !== "posted") throw new Error(sku + " " + status);
    }
  }
  audit(skus: string[]): void {
    type Row = { sku: string; balance: number; held: number; free: number };
    const t = new Table<Row>([
      { title: "Part", value: (r) => r.sku },
      { title: "Stock", value: (r) => String(r.balance) },
      { title: "Held", value: (r) => String(r.held) },
      { title: "Free", value: (r) => String(r.free) },
    ]);
    for (const sku of skus) {
      const b = this.store.snapshot(sku);
      t.add({
        sku,
        balance: b.onHand,
        held: b.reserved,
        free: b.onHand - b.reserved,
      });
    }
    console.log(t.render());
  }
}

const shop = new Workshop();
const skus = ["plate", "clip", "pin", "case"];

for (const sku of skus)
  shop.store.post(sku, { kind: "receive", units: 10, delivery: "D01" });

shop.recipe("hinge", [
  { sku: "plate", units: 2 },
  { sku: "pin", units: 1 },
]);
shop.recipe("latch", [
  { sku: "clip", units: 3 },
  { sku: "pin", units: 2 },
  { sku: "case", units: 1 },
]);
shop.reserve("A", ["latch", "hinge"]);
shop.reserve("B", ["hinge", "hinge"]);

try {
  shop.reserve("C", ["latch", "latch", "latch"]);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}

shop.audit(skus);
shop.finish("B", "release");
shop.finish("A", "ship");
shop.reserve("C", ["latch", "latch"]);
shop.audit(skus);

for (const line of shop.store.history()) console.log(line);
