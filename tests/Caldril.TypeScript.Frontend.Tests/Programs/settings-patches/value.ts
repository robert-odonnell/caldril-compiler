export type Json =
  | { kind: "null" }
  | { kind: "bool"; value: boolean }
  | { kind: "number"; value: number }
  | { kind: "string"; value: string }
  | { kind: "array"; items: Json[] }
  | { kind: "object"; fields: Field[] };

export interface Field {
  key: string;
  value: Json;
}

export const NULL: Json = { kind: "null" };

export function bool(value: boolean): Json {
  return { kind: "bool", value };
}

export function num(value: number): Json {
  return { kind: "number", value };
}

export function str(value: string): Json {
  return { kind: "string", value };
}

export function arr(...items: Json[]): Json {
  return { kind: "array", items };
}

export function obj(...fields: Field[]): Json {
  return { kind: "object", fields };
}

export function field(key: string, value: Json): Field {
  return { key, value };
}

export function get(value: Json, path: (string | number)[]): Json | undefined {
  let current: Json = value;
  for (const step of path) {
    if (typeof step === "number") {
      if (current.kind !== "array" || step >= current.items.length) {
        return undefined;
      }
      current = current.items[step];
    } else {
      if (current.kind !== "object") {
        return undefined;
      }
      const found = current.fields.find((f) => f.key === step);
      if (found === undefined) {
        return undefined;
      }
      current = found.value;
    }
  }
  return current;
}

export function equal(a: Json, b: Json): boolean {
  switch (a.kind) {
    case "null":
      return b.kind === "null";
    case "bool":
      return b.kind === "bool" && a.value === b.value;
    case "number":
      return b.kind === "number" && a.value === b.value;
    case "string":
      return b.kind === "string" && a.value === b.value;
    case "array":
      return (
        b.kind === "array" &&
        a.items.length === b.items.length &&
        a.items.every((item, i) => equal(item, b.items[i]))
      );
    case "object":
      return (
        b.kind === "object" &&
        a.fields.length === b.fields.length &&
        a.fields.every(
          (f, i) =>
            f.key === b.fields[i].key && equal(f.value, b.fields[i].value),
        )
      );
  }
}
