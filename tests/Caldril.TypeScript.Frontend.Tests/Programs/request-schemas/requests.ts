import { array, boolean, fromText, literal, number, object, string } from "./shape/schema.ts";

export interface Address { street: string; city: string; zip: string }
interface Line { sku: string; quantity: number; gift: boolean }
export interface PlaceOrder {
  customer: string;
  ship: Address;
  billTo?: Address;
  lines: Line[];
  speed: "standard" | "express";
}
export interface Search {
  q?: string;
  page: number;
  tags: string[];
  archived: boolean;
  sort: "name" | "price" | "newest";
}

const address = object<Address>(fields => {
  const street = fields.read("street", string().refine(s => s.length > 0, "is empty"));
  const city = fields.read("city", string());
  const zip = fields.read("zip", string().refine(s => /^\d{5}$/.test(s), "must have five digits"));
  if (street === undefined || city === undefined || zip === undefined) return undefined;
  return { street, city, zip };
});

const line = object<Line>(fields => {
  const sku = fields.read("sku", string());
  const quantity = fields.read("quantity", number().refine(n => Number.isInteger(n) && n > 0, "must be a positive whole number"));
  const gift = fields.read("gift", boolean().default(false));
  if (sku === undefined || quantity === undefined || gift === undefined) return undefined;
  return { sku, quantity, gift };
});

export const placeOrder = object<PlaceOrder>(fields => {
  const customer = fields.read("customer", string().map(name => name.trim()));
  const ship = fields.read("ship", address);
  const billTo = fields.read("billTo", address.optional());
  const lines = fields.read("lines", array(line).refine(lines => lines.length > 0, "needs at least one line"));
  const speed = fields.read("speed", literal("standard", "express").default("standard"));
  if (customer === undefined || ship === undefined || lines === undefined || speed === undefined) return undefined;
  return { customer, ship, billTo, lines, speed };
});

export const search = object<Search>(fields => {
  const q = fields.read("q", string().optional());
  const page = fields.read("page", fromText.number().default(1));
  const tags = fields.read("tags", fromText.list().default([]));
  const archived = fields.read("archived", fromText.boolean().default(false));
  const sort = fields.read("sort", literal("name", "price", "newest").default("newest"));
  if (page === undefined || tags === undefined || archived === undefined || sort === undefined) return undefined;
  return { q, page, tags, archived, sort };
});
