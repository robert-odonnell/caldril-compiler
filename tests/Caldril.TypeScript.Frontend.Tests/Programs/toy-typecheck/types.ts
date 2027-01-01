export type Type =
  | { readonly tag: "int" }
  | { readonly tag: "bool" }
  | { readonly tag: "text" }
  | { readonly tag: "unit" }
  | { readonly tag: "list"; readonly element: Type }
  | { readonly tag: "function"; readonly parameters: readonly Type[]; readonly result: Type }
  | { readonly tag: "record"; readonly fields: readonly Field[] };

export interface Field {
  readonly name: string;
  readonly type: Type;
}

export const INT: Type = { tag: "int" };
export const BOOL: Type = { tag: "bool" };
export const TEXT: Type = { tag: "text" };
export const UNIT: Type = { tag: "unit" };

export function listOf(element: Type): Type {
  return { tag: "list", element };
}

export function fn(parameters: readonly Type[], result: Type): Type {
  return { tag: "function", parameters, result };
}

export function record(fields: readonly Field[]): Type {
  const sorted = [...fields].sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
  return { tag: "record", fields: sorted };
}

export function sameType(a: Type, b: Type): boolean {
  if (a.tag === "list" && b.tag === "list") {
    return sameType(a.element, b.element);
  }
  if (a.tag === "function" && b.tag === "function") {
    if (a.parameters.length !== b.parameters.length) {
      return false;
    }
    for (let i = 0; i < a.parameters.length; i++) {
      if (!sameType(a.parameters[i], b.parameters[i])) {
        return false;
      }
    }
    return sameType(a.result, b.result);
  }
  if (a.tag === "record" && b.tag === "record") {
    if (a.fields.length !== b.fields.length) {
      return false;
    }
    for (let i = 0; i < a.fields.length; i++) {
      if (a.fields[i].name !== b.fields[i].name || !sameType(a.fields[i].type, b.fields[i].type)) {
        return false;
      }
    }
    return true;
  }
  return a.tag === b.tag;
}

// A record is usable where another record is expected when it has at least the
// expected fields, each at the same type.
export function assignable(from: Type, to: Type): boolean {
  if (from.tag === "record" && to.tag === "record") {
    for (const wanted of to.fields) {
      const found = from.fields.find((field) => field.name === wanted.name);
      if (found === undefined || !assignable(found.type, wanted.type)) {
        return false;
      }
    }
    return true;
  }
  if (from.tag === "function" && to.tag === "function") {
    if (from.parameters.length !== to.parameters.length) {
      return false;
    }
    for (let i = 0; i < from.parameters.length; i++) {
      if (!assignable(to.parameters[i], from.parameters[i])) {
        return false;
      }
    }
    return assignable(from.result, to.result);
  }
  return sameType(from, to);
}

export function show(type: Type): string {
  switch (type.tag) {
    case "int":
    case "bool":
    case "text":
    case "unit":
      return type.tag;
    case "list":
      return "[" + show(type.element) + "]";
    case "function":
      return "(" + type.parameters.map(show).join(", ") + ") -> " + show(type.result);
    case "record":
      return "{" + type.fields.map((field) => field.name + ": " + show(field.type)).join(", ") + "}";
  }
}
