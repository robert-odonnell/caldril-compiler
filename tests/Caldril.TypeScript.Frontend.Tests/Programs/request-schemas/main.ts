import { format, type Result } from "./shape/result.ts";
import type { Schema } from "./shape/schema.ts";
import { placeOrder, search, type Address, type PlaceOrder, type Search } from "./requests.ts";

const prices: Record<string, number> = { pen: 2.5, ink: 7, book: 12 };
const surcharge = { standard: 0, express: 9.5 } satisfies Record<PlaceOrder["speed"], number>;

const oneLine = ({ street, city, zip }: Address) => `${street}, ${zip} ${city}`;

function summarize({ customer, ship, billTo = ship, lines, speed }: PlaceOrder): string {
  const total = lines.reduce((sum, { sku, quantity, gift }) => sum + quantity * (prices[sku] ?? 0) + (gift ? 1 : 0), surcharge[speed]);
  const items = lines.map(l => `${l.quantity}x${l.sku}${l.gift ? "*" : ""}`).join(" ");
  return `${customer}: ${items} = ${total.toFixed(2)} (${speed}) to ${oneLine(ship)}${billTo === ship ? "" : `, bill ${oneLine(billTo)}`}`;
}

const describe = ({ q, page, tags, archived, sort }: Search) =>
  `q=${q ?? "-"} page=${page} tags=[${tags.join("|")}] archived=${archived} by ${sort}`;

function handle<T>(schema: Schema<T>, input: unknown, run: (value: T) => string): void {
  const result: Result<T> = schema.check(input);
  if (result.success) {
    console.log("ok  ", run(result.data));
    return;
  }
  console.log("fail", result.issues.length);
  for (const issue of result.issues) console.log("    ", format(issue));
}

function parseQuery(text: string): Record<string, unknown> {
  const result: Record<string, unknown> = {};
  for (const pair of text.split("&")) {
    if (pair === "") continue;
    const [key, value = ""] = pair.split("=", 2);
    result[decodeURIComponent(key)] = decodeURIComponent(value);
  }
  return result;
}

const home = { street: "1 Main St", city: "Springfield", zip: "12345" };
const bodies = [
  JSON.stringify({ customer: " Ann ", ship: home, lines: [{ sku: "pen", quantity: 4 }, { sku: "book", quantity: 1, gift: true }] }),
  JSON.stringify({ customer: "Bob", ship: home, billTo: { ...home, street: "2 Side St" }, lines: [{ sku: "ink", quantity: 2 }], speed: "express" }),
  JSON.stringify({ customer: 7, ship: { street: "", city: "X", zip: "12" }, lines: [{ sku: "pen", quantity: 0.5 }, "pen", { quantity: 1 }], speed: "slow" }),
  JSON.stringify({ customer: "Cy", ship: home, lines: [] }),
  "[1, 2]",
  "null",
];
for (const body of bodies) handle(placeOrder, JSON.parse(body), summarize);

for (const query of ["", "q=red%20pen&page=3&tags=a,%20b,,c", "archived=true&sort=price", "page=x&archived=yes&sort=size"]) {
  handle(search, parseQuery(query), describe);
}
