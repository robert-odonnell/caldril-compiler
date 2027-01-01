import { array, dictionary, optional, pair } from "./combinators.ts";
import { DecodeError, ValueError } from "./core.ts";
import type { Codec } from "./core.ts";
import { buildSchemas, formatSku } from "./orders.ts";
import type { Order } from "./orders.ts";
import { bool, int, text } from "./primitives.ts";

const schemas = buildSchemas();

/** Decodes text that should be refused and prints where the decoder stopped. */
function refuse<T>(label: string, codec: Codec<T>, wire: string): void {
  try {
    codec.decode(wire);
    console.log(`${label}: accepted`);
  } catch (error) {
    if (!(error instanceof DecodeError)) {
      throw error;
    }
    const there = error.offset >= wire.length ? "the end" : wire.slice(error.offset, error.offset + 8);
    console.log(`${label.padEnd(15)} ${error.message}  [${there}]`);
  }
}

console.log("-- primitives and combinators");
const numbers = array(int());
const tricky = "say \"hi\"\n\tand\\or bye";
console.log(`${numbers.describe()}: ${numbers.encode([0, -42, 7, 900719925474099])}   ${text().describe()}: ${text().encode(tricky)}`);
console.log(`decoded: ${numbers.decode("[12,-0,-5]").join(" ")}; the string comes back unchanged: ${text().decode(text().encode(tricky)) === tricky}`);
const flags = array(pair(text(), optional(bool())));
const flagText = flags.encode([["beta", true], ["dark", undefined], ["sync", false]]);
console.log(`${flags.describe()}: ${flagText} -> ${flags.decode(flagText).map(([name, on]) => `${name}=${on === undefined ? "unset" : on ? "on" : "off"}`).join(" ")}`);
const shelves = dictionary(text(), numbers);
const shelfText = shelves.encode(new Map([["top", [3, 1]], ["middle", []], ["floor", [8]]]));
const shelfSizes = [...shelves.decode(shelfText)].map(([shelf, items]) => `${shelf}:${items.length}`).join(" ");
console.log(`${shelves.describe()}: ${shelfText} -> ${shelfSizes}`);

console.log("-- schemas");
console.log(`${schemas.sku.definition()}; ${schemas.terms.definition()}`);
console.log(schemas.line.definition());
console.log(schemas.payment.definition());
console.log(schemas.order.definition());
console.log(`${schemas.customerV1.definition()}; ${schemas.customerV2.definition()}`);
console.log(`customer: ${schemas.customer.describe()}`);

console.log("-- an order, there and back");
const order: Order = {
  id: 1042,
  customer: "Ada \"Countess\" Lovelace",
  lines: [
    { sku: { family: "PEN", item: 14 }, qty: 3, price: 250 },
    { sku: { family: "INK", item: 2 }, qty: 1, price: 1280 },
    { sku: { family: "PAD", item: 120 }, qty: 4, price: 925 },
  ],
  note: "Leave at the\tside door",
  payment: { kind: "card", brand: "visa", last4: 4242 },
  tags: new Map([["rush", 1], ["repeat", 7]]),
  gift: true,
};
const wire = schemas.order.encode(order);
for (let start = 0; start < wire.length; start += 100) {
  console.log(wire.slice(start, start + 100));
}
const back = schemas.order.decode(wire);
const total = back.lines.reduce((sum, line) => sum + line.qty * line.price, 0);
const paid = back.payment.kind === "card" ? `${back.payment.brand} card ending ${back.payment.last4}` : back.payment.kind;
console.log(`${wire.length} characters; order ${back.id} for ${back.customer}: ${back.lines.map((line) => `${line.qty} x ${formatSku(line.sku)}`).join(", ")}; total ${total} cents`);
console.log(`paid by ${paid}; note has a tab: ${(back.note ?? "").includes("\t")}; tags ${[...back.tags].map(([tag, n]) => `${tag}=${n}`).join(" ")}; gift ${back.gift}`);
const shuffled = "{gift:F,tags:{},payment:cash:5000,note:~,lines:[],customer:\"walk-in\",id:7}";
const plain = schemas.order.decode(shuffled);
console.log(`encoding the decoded order again gives the same text: ${schemas.order.encode(back) === wire}`);
console.log(`fields in another order: ${shuffled}`);
console.log(`  are written back as:   ${schemas.order.encode(plain)}`);
console.log(`an invoice: ${schemas.payment.encode({ kind: "invoice", terms: { days: 30, reference: "PO-7" } })}`);

console.log("-- two versions of a customer");
for (const stored of ["v1:{name:\"Grace Hopper\",phone:\"555-0100\"}", "v1:{phone:\"\",name:\"Alan Kay\"}", "v2:{name:\"Barbara Liskov\",phones:[\"555-0199\",\"555-0142\"],vip:T}"]) {
  const customer = schemas.customer.decode(stored);
  const written = schemas.customer.encode(customer);
  console.log(`${stored} has ${customer.phones.length} phone(s)`);
  console.log(`  written as ${written === stored ? "the same text" : written}`);
}

console.log("-- decode errors: path, offset, reason, and the text at that offset");
const edits: readonly [string, string, string][] = [
  ["price as text", "price:925", "price:\"9.25\""], ["bad escape", "the\\tside", "the\\qside"], ["unknown payment", "card:(\"visa\",4242)", "cheque:77"],
  ["card as text", "4242", "\"4242\""], ["tag not a count", "\"repeat\":7", "\"repeat\":T"], ["tag twice", "\"repeat\"", "\"rush\""],
  ["no payment", "payment:card:(\"visa\",4242),", ""], ["unknown field", "qty:3", "colour:\"red\""], ["field twice", "qty:1,price:1280", "qty:1,qty:2"],
  ["leading zero", "id:1042", "id:007"], ["semicolon", "},{sku:\"INK", "};{sku:\"INK"], ["bad stock code", "\"INK-002\"", "\"ink-2\""],
  ["zero quantity", "qty:4", "qty:0"], ["gift: yes", "gift:T", "gift:yes"],
];
for (const [label, find, replacement] of edits) {
  refuse(label, schemas.order, wire.replace(find, replacement));
}
refuse("cut short", schemas.order, wire.slice(0, 30));
refuse("trailing text", schemas.order, `${wire} ok`);
refuse("invoice terms", schemas.payment, "invoice:{days:30}");
refuse("version 3", schemas.customer, "v3:{name:\"x\"}");

console.log("-- values a codec will not write");
const unwritable: readonly [string, () => string][] = [
  ["2.5 as int", () => numbers.encode([1, 2.5])],
  ["a line of 0 units", () => schemas.line.encode({ sku: { family: "PEN", item: 14 }, qty: 0, price: 250 })],
];
for (const [label, encode] of unwritable) {
  try {
    console.log(`${label}: ${encode()}`);
  } catch (error) {
    if (!(error instanceof ValueError)) {
      throw error;
    }
    console.log(`${label}: ${error.name}: ${error.message}`);
  }
}
