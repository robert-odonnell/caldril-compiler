import { alternative, array, choice, dictionary, imap, optional, pair, record } from "./combinators.ts";
import { NamedCodec, ValueError } from "./core.ts";
import { bool, int, text } from "./primitives.ts";

/** A stock code such as PEN-014: a family of three capitals and an item number. */
export interface Sku {
  family: string;
  item: number;
}

export interface Line {
  sku: Sku;
  qty: number;
  /** Unit price in cents. */
  price: number;
}

export interface Terms {
  days: number;
  reference: string | undefined;
}

export type Payment =
  | { readonly kind: "cash"; readonly tendered: number }
  | { readonly kind: "card"; readonly brand: string; readonly last4: number }
  | { readonly kind: "invoice"; readonly terms: Terms };

export interface Order {
  id: number;
  customer: string;
  lines: Line[];
  note: string | undefined;
  payment: Payment;
  tags: Map<string, number>;
  gift: boolean;
}

/** The first shape of a customer record, and the one that replaced it. */
export interface CustomerV1 {
  name: string;
  phone: string;
}

export interface Customer {
  name: string;
  phones: string[];
  vip: boolean;
}

function parseSku(raw: string): Sku {
  const [family = "", digits = ""] = raw.includes("-") ? raw.split("-") : [raw, ""];
  const capitals = family.length === 3 && [...family].every((char) => char >= "A" && char <= "Z");
  const numeric = digits.length === 3 && [...digits].every((char) => char >= "0" && char <= "9");
  if (!capitals || !numeric || raw.length !== 7) {
    throw new ValueError(`'${raw}' is not a stock code like PEN-014`);
  }
  return { family, item: Number(digits) };
}

export function formatSku(sku: Sku): string {
  return `${sku.family}-${String(sku.item).padStart(3, "0")}`;
}

function positive(value: number): number {
  if (value < 1) {
    throw new ValueError(`a quantity is at least 1, not ${value}`);
  }
  return value;
}

export function upgradeCustomer(old: CustomerV1): Customer {
  return { name: old.name, phones: old.phone === "" ? [] : [old.phone], vip: false };
}

/** Every codec of the order book. A fresh set each call: codecs hold no state between uses. */
export function buildSchemas() {
  const sku = new NamedCodec("sku", imap(text(), parseSku, formatSku));
  const line = new NamedCodec("line", record<Line>(() => ({ sku: { family: "", item: 0 }, qty: 0, price: 0 }))
    .field("sku", sku, (l) => l.sku, (l, v) => { l.sku = v; })
    .field("qty", imap(int(), positive, positive), (l) => l.qty, (l, v) => { l.qty = v; })
    .field("price", int(), (l) => l.price, (l, v) => { l.price = v; })
    .build());
  const terms = new NamedCodec("terms", record<Terms>(() => ({ days: 0, reference: undefined }))
    .field("days", int(), (t) => t.days, (t, v) => { t.days = v; })
    .field("reference", optional(text()), (t) => t.reference, (t, v) => { t.reference = v; })
    .build());
  const payment = new NamedCodec("payment", choice<Payment>([
    alternative("cash", int(), (p) => (p.kind === "cash" ? p.tendered : undefined), (tendered) => ({ kind: "cash", tendered })),
    alternative("card", pair(text(), int()), (p): [string, number] | undefined => (p.kind === "card" ? [p.brand, p.last4] : undefined),
      ([brand, last4]) => ({ kind: "card", brand, last4 })),
    alternative("invoice", terms, (p) => (p.kind === "invoice" ? p.terms : undefined), (t) => ({ kind: "invoice", terms: t })),
  ]));
  const blankOrder = (): Order => ({ id: 0, customer: "", lines: [], note: undefined, payment: { kind: "cash", tendered: 0 }, tags: new Map<string, number>(), gift: false });
  const order = new NamedCodec("order", record<Order>(blankOrder)
    .field("id", int(), (o) => o.id, (o, v) => { o.id = v; })
    .field("customer", text(), (o) => o.customer, (o, v) => { o.customer = v; })
    .field("lines", array(line), (o) => o.lines, (o, v) => { o.lines = v; })
    .field("note", optional(text()), (o) => o.note, (o, v) => { o.note = v; })
    .field("payment", payment, (o) => o.payment, (o, v) => { o.payment = v; })
    .field("tags", dictionary(text(), int()), (o) => o.tags, (o, v) => { o.tags = v; })
    .field("gift", bool(), (o) => o.gift, (o, v) => { o.gift = v; })
    .build());
  const customerV1 = new NamedCodec("customer_v1", record<CustomerV1>(() => ({ name: "", phone: "" }))
    .field("name", text(), (c) => c.name, (c, v) => { c.name = v; })
    .field("phone", text(), (c) => c.phone, (c, v) => { c.phone = v; })
    .build());
  const customerV2 = new NamedCodec("customer_v2", record<Customer>(() => ({ name: "", phones: [], vip: false }))
    .field("name", text(), (c) => c.name, (c, v) => { c.name = v; })
    .field("phones", array(text()), (c) => c.phones, (c, v) => { c.phones = v; })
    .field("vip", bool(), (c) => c.vip, (c, v) => { c.vip = v; })
    .build());
  // Reads either version and upgrades the old one; always writes the new one.
  const customer = choice<Customer>([
    alternative("v2", customerV2, (c) => c, (c) => c),
    alternative("v1", customerV1, () => undefined, upgradeCustomer),
  ]);
  return { sku, line, terms, payment, order, customerV1, customerV2, customer };
}
