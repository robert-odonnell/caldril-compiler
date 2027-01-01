export type Value =
  | { readonly kind: "null" }
  | { readonly kind: "boolean"; readonly value: boolean }
  | { readonly kind: "number"; readonly value: number }
  | { readonly kind: "string"; readonly value: string }
  | { readonly kind: "array"; readonly items: readonly Value[] }
  | { readonly kind: "object"; readonly members: readonly Member[] };

export interface Member {
  readonly key: string;
  readonly value: Value;
}

export function depth(value: Value): number {
  switch (value.kind) {
    case "array":
      return 1 + value.items.reduce((deepest, item) => Math.max(deepest, depth(item)), 0);
    case "object":
      return 1 + value.members.reduce((deepest, member) => Math.max(deepest, depth(member.value)), 0);
    default:
      return 0;
  }
}

export function countLeaves(value: Value): number {
  switch (value.kind) {
    case "array":
      return value.items.reduce((total, item) => total + countLeaves(item), 0);
    case "object":
      return value.members.reduce((total, member) => total + countLeaves(member.value), 0);
    default:
      return 1;
  }
}

export function lookup(value: Value, path: readonly (string | number)[]): Value | undefined {
  let current: Value | undefined = value;
  for (const step of path) {
    if (current === undefined) {
      return undefined;
    }
    if (typeof step === "number") {
      current = current.kind === "array" && step >= 0 && step < current.items.length ? current.items[step] : undefined;
    } else if (current.kind === "object") {
      const found: Member | undefined = current.members.find((member) => member.key === step);
      current = found === undefined ? undefined : found.value;
    } else {
      current = undefined;
    }
  }
  return current;
}
