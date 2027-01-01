import { SchemaError, Walk } from "./core.ts";

export interface Address { street: string; zip: string }
export interface Person {
  name: string;
  age?: number;
  role: "admin" | "member";
  address: Address;
  tags: string[];
}
export interface Signup extends Person { email: string; accepted: boolean }

function address(value: JsonValue | undefined, path: string, walk: Walk): Address | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    walk.expected(path, "object", value);
    return undefined;
  }
  const street = walk.text(path + ".street", value.street, 3);
  const zip = walk.text(path + ".zip", value.zip, 0);
  if (zip !== undefined && !/^\d{5}$/.test(zip)) walk.report(path + ".zip", "format", "is not a zip code");
  if (street === undefined || zip === undefined) return undefined;
  return { street, zip };
}

export function person(value: JsonValue, path: string, walk: Walk): Person | undefined {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    walk.expected(path, "object", value);
    return undefined;
  }
  const prefix = path === "" ? "" : path + ".";
  const start = walk.issues.length;
  const name = walk.text(prefix + "name", value.name, 1);
  const age = value.age;
  if (age !== undefined) {
    if (typeof age !== "number") walk.expected(prefix + "age", "number", age);
    else if (age < 0 || age > 150) walk.report(prefix + "age", "range", `${age} is not between 0 and 150`);
  }
  const role = value.role;
  if (role !== "admin" && role !== "member") walk.report(prefix + "role", "type", 'expected "admin" or "member"');
  const home = address(value.address, prefix + "address", walk);
  const tags: string[] = [];
  const given = value.tags;
  if (given !== undefined) {
    if (!Array.isArray(given)) walk.expected(prefix + "tags", "array", given);
    else {
      let index = 0;
      for (const item of given) {
        const tag = walk.text(`${prefix}tags[${index}]`, item, 0);
        if (tag !== undefined) tags.push(tag);
        index++;
      }
    }
  }
  if (walk.issues.length !== start || name === undefined || home === undefined ||
      (role !== "admin" && role !== "member")) return undefined;
  if (typeof age === "number") return { name, age, role, address: home, tags };
  return { name, role, address: home, tags };
}

export function signup(value: JsonObject, walk: Walk): Signup | undefined {
  const base = person(value, "", walk);
  const email = walk.text("email", value.email, 0);
  if (email !== undefined && !/^[^@\s]+@[^@\s]+$/.test(email)) walk.report("email", "format", "is not an address");
  const accepted = value.accepted;
  if (typeof accepted !== "boolean") walk.expected("accepted", "boolean", accepted);
  else if (!accepted) walk.report("accepted", "custom", "must be accepted");
  for (const key of Object.keys(value)) {
    if (!["name", "age", "role", "address", "tags", "email", "accepted"].includes(key))
      walk.report(key, "unknown_key", "is not known");
  }
  if (walk.issues.length > 0 || base === undefined || email === undefined || accepted !== true) return undefined;
  const { name, age, role, address, tags } = base;
  if (age === undefined) return { name, role, address, tags, email: email.toLowerCase(), accepted };
  return { name, age, role, address, tags, email: email.toLowerCase(), accepted };
}

export function people(values: JsonValue[]): Person[] {
  const walk = new Walk();
  const result: Person[] = [];
  let index = 0;
  for (const value of values) {
    const item = person(value, `[${index}]`, walk);
    if (item !== undefined) result.push(item);
    index++;
  }
  if (walk.issues.length > 0) throw new SchemaError(walk.issues);
  return result;
}
