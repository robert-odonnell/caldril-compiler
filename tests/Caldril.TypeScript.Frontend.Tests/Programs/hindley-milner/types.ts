/** A type is a variable, or a constructor applied to types: int, bool, a -> b, a * b, a list. */
export type Type =
  | { readonly kind: "var"; readonly id: number }
  | { readonly kind: "con"; readonly name: string; readonly args: readonly Type[] };

export const INT: Type = { kind: "con", name: "int", args: [] };
export const BOOL: Type = { kind: "con", name: "bool", args: [] };

export function fn(from: Type, to: Type): Type {
  return { kind: "con", name: "->", args: [from, to] };
}

export function pair(first: Type, second: Type): Type {
  return { kind: "con", name: "*", args: [first, second] };
}

export function list(element: Type): Type {
  return { kind: "con", name: "list", args: [element] };
}

/** Why two types could not be made equal. */
export type Failure =
  | { readonly kind: "mismatch" }
  | { readonly kind: "occurs"; readonly variable: Type; readonly inside: Type };

/** The substitution built up by unification: which type each solved variable stands for. */
export class Substitution {
  private readonly bindings = new Map<number, Type>();
  private created = 0;

  get variableCount(): number {
    return this.created;
  }

  fresh(): Type {
    this.created += 1;
    return { kind: "var", id: this.created };
  }

  /** Replaces a solved variable at the head of the type by what it stands for. */
  prune(type: Type): Type {
    let current = type;
    while (current.kind === "var") {
      const bound = this.bindings.get(current.id);
      if (bound === undefined) break;
      current = bound;
    }
    return current;
  }

  /** Applies the substitution all the way down. */
  resolve(type: Type): Type {
    const head = this.prune(type);
    if (head.kind === "var") return head;
    return { kind: "con", name: head.name, args: head.args.map((arg) => this.resolve(arg)) };
  }

  /** The unsolved variables of a type, in order of first appearance. */
  freeVariables(type: Type, found: Set<number> = new Set<number>()): Set<number> {
    const head = this.prune(type);
    if (head.kind === "var") found.add(head.id);
    else head.args.forEach((arg) => this.freeVariables(arg, found));
    return found;
  }

  /** Makes two types equal by solving variables. Returns the reason when that cannot be done. */
  unify(left: Type, right: Type): Failure | undefined {
    const a = this.prune(left);
    const b = this.prune(right);
    if (a.kind === "var") return this.bind(a.id, b);
    if (b.kind === "var") return this.bind(b.id, a);
    if (a.name !== b.name || a.args.length !== b.args.length) return { kind: "mismatch" };
    for (let i = 0; i < a.args.length; i++) {
      const failure = this.unify(a.args[i], b.args[i]);
      if (failure !== undefined) return failure;
    }
    return undefined;
  }

  private bind(id: number, type: Type): Failure | undefined {
    if (type.kind === "var" && type.id === id) return undefined;
    // The occurs check: 'a = 'a -> 'b has no finite solution.
    if (this.freeVariables(type).has(id)) return { kind: "occurs", variable: { kind: "var", id }, inside: type };
    this.bindings.set(id, type);
    return undefined;
  }
}

/** Binding strength of each type constructor, loosest first; an operand below the needed level gets parentheses. */
const LEVELS: readonly string[] = ["->", "*", "list"];

/** Prints types with their variables named 'a, 'b, ... in order of first appearance, shared by every type it prints. */
export class TypePrinter {
  private readonly names = new Map<number, string>();

  show(type: Type, level: number = 0): string {
    if (type.kind === "var") {
      const known = this.names.get(type.id);
      if (known !== undefined) return known;
      const index = this.names.size;
      const name = `'${String.fromCodePoint(97 + (index % 26))}${index < 26 ? "" : String(Math.floor(index / 26))}`;
      this.names.set(type.id, name);
      return name;
    }
    const own = LEVELS.indexOf(type.name);
    if (own < 0) return type.name;
    // -> associates to the right, so only its left operand needs the tighter level; * does not associate.
    const text = type.name === "list"
      ? `${this.show(type.args[0], 2)} list`
      : `${this.show(type.args[0], own + 1)} ${type.name} ${this.show(type.args[1], type.name === "->" ? 0 : 2)}`;
    return level > own ? `(${text})` : text;
  }
}
