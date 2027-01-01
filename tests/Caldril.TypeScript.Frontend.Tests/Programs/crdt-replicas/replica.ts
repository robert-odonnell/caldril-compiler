// The replicated document, a shopping cart composed of the simpler types, and a replica
// that changes its own copy and takes in the copies of others.
import { VectorClock } from "./clock.ts";
import type { Ordering } from "./clock.ts";
import { GCounter, LwwRegister, PNCounter } from "./crdt.ts";
import type { Crdt } from "./crdt.ts";
import { CrdtMap, OrSet } from "./sets.ts";

export class Cart implements Crdt<Cart> {
  readonly items: CrdtMap<PNCounter>; // item name to quantity
  readonly note: LwwRegister<string>;
  readonly coupons: OrSet;
  readonly visits: GCounter;

  constructor(
    items: CrdtMap<PNCounter> = new CrdtMap<PNCounter>(),
    note: LwwRegister<string> = new LwwRegister<string>("none"),
    coupons: OrSet = new OrSet(),
    visits: GCounter = new GCounter(),
  ) {
    this.items = items;
    this.note = note;
    this.coupons = coupons;
    this.visits = visits;
  }

  merge(other: Cart): Cart {
    const items = this.items.merge(other.items);
    const coupons = this.coupons.merge(other.coupons);
    return new Cart(items, this.note.merge(other.note), coupons, this.visits.merge(other.visits));
  }

  equals(other: Cart): boolean {
    const sameGoods = this.items.equals(other.items) && this.coupons.equals(other.coupons);
    return sameGoods && this.note.equals(other.note) && this.visits.equals(other.visits);
  }

  describe(): string {
    const items = this.items.keys().map((item) => `${item} x${this.items.get(item)?.value ?? 0}`).join(", ");
    return `[${items}] note "${this.note.value}" coupons ${this.coupons.describe()} visits ${this.visits.value}`;
  }
}

export class Replica {
  readonly id: string;
  state = new Cart();
  clock = new VectorClock();
  merged = 0;
  ignored = 0;

  constructor(id: string) {
    this.id = id;
  }

  // Every local change is an event: it advances the clock and has a tag no other event has.
  private event(): string {
    this.clock = this.clock.tick(this.id);
    return `${this.id}${this.clock.total}`;
  }

  // Adds to an item's quantity, or takes from it with a negative amount.
  addItem(item: string, quantity: number): void {
    const tag = this.event();
    const items = this.state.items.update(item, tag, new PNCounter(), (count) => count.add(this.id, quantity));
    this.state = new Cart(items, this.state.note, this.state.coupons, this.state.visits);
  }

  removeItem(item: string): void {
    this.event();
    this.state = new Cart(this.state.items.remove(item), this.state.note, this.state.coupons, this.state.visits);
  }

  // The stamp is the number of events seen so far, so it exceeds every write this replica knew of.
  setNote(text: string): void {
    this.event();
    const note = this.state.note.set(text, this.clock.total, this.id);
    this.state = new Cart(this.state.items, note, this.state.coupons, this.state.visits);
  }

  addCoupon(code: string): void {
    const tag = this.event();
    this.state = new Cart(this.state.items, this.state.note, this.state.coupons.add(code, tag), this.state.visits);
  }

  removeCoupon(code: string): void {
    this.event();
    this.state = new Cart(this.state.items, this.state.note, this.state.coupons.remove(code), this.state.visits);
  }

  visit(): void {
    this.event();
    this.state = new Cart(this.state.items, this.state.note, this.state.coupons, this.state.visits.increment(this.id));
  }

  // Takes in another replica's state and returns how its clock stood to this replica's.
  // "before" or "equal" means it held nothing new, and it is ignored; anything else is merged.
  receive(clock: VectorClock, state: Cart): Ordering {
    const relation = clock.compare(this.clock);
    if (relation === "before" || relation === "equal") {
      this.ignored++;
    } else {
      this.state = this.state.merge(state);
      this.clock = this.clock.merge(clock);
      this.merged++;
    }
    return relation;
  }
}
